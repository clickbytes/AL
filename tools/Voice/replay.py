"""Replay local 16 kHz mono PCM16 recordings at speech rate. Never opens a microphone."""
import argparse
import json
import re
import statistics
import subprocess
import threading
import time
import wave
from pathlib import Path

import psutil


def words(text):
    return re.findall(r"\w+", text.casefold())


def edits(reference, hypothesis):
    costs = list(range(len(hypothesis) + 1))
    for i, word in enumerate(reference):
        row = [i + 1]
        for j, other in enumerate(hypothesis):
            row.append(min(row[-1] + 1, costs[j + 1] + 1, costs[j] + (word != other)))
        costs = row
    return costs[-1]


def feed(pipe, pcm, start):
    with pipe:
        for i in range(0, len(pcm), 640):
            chunk = pcm[i:i + 640]
            time.sleep(max(0, start + (i + len(chunk)) / 32000 - time.perf_counter()))
            pipe.write(chunk)
            pipe.flush()


def trial(args, path, reference):
    with wave.open(str(path), "rb") as wav:
        if (wav.getframerate(), wav.getnchannels(), wav.getsampwidth()) != (16000, 1, 2):
            raise ValueError(f"{path} requires 16 kHz mono PCM16")
        pcm = wav.readframes(wav.getnframes())
    duration = len(pcm) / 32000
    if not 0 < duration <= 30:
        raise ValueError("Provide up to 30 seconds of speech per recording")
    before = time.perf_counter()
    with subprocess.Popen([args.worker, "--replay", args.model, str(args.threads), args.provider],
                          stdin=subprocess.PIPE, stdout=subprocess.PIPE) as proc:
        watchdog = threading.Timer(duration + args.prepare + 30, proc.kill)
        watchdog.start()
        try:
            if proc.stdout.readline().strip() != f"ARMED {args.provider}".encode():
                raise RuntimeError("The recognizer failed to start")
            process = psutil.Process(proc.pid)
            armed = time.perf_counter()
            time.sleep(args.prepare)
            start = time.perf_counter()
            proc.stdin.write(b"R")
            proc.stdin.flush()
            writer = threading.Thread(target=feed, args=(proc.stdin, pcm, start))
            writer.start()
            timeline = []
            levels = []
            peak = 0
            captured = None
            for line in proc.stdout:
                elapsed = time.perf_counter() - start
                if line.strip() == b"CAPTURED":
                    if captured is not None:
                        raise RuntimeError("Duplicate capture boundary")
                    captured = elapsed
                    continue
                if line.startswith(b"LEVEL "):
                    level = int(line[6:])
                    if not 0 <= level <= 100 or captured is not None:
                        raise RuntimeError("Unexpected input level")
                    levels.append((elapsed, level))
                    continue
                kind, length, text = line.decode("utf8").rstrip("\r\n").split(" ", 2)
                if kind != ("PART" if captured is None else "FINAL") or timeline and timeline[-1][0] == "FINAL":
                    raise RuntimeError("Unexpected recognition event")
                timeline.append((kind, int(length), elapsed, words(text)))
                try:
                    memory = process.memory_info()
                    peak = max(peak, getattr(memory, "peak_wset", memory.rss))
                except psutil.NoSuchProcess:
                    pass
            writer.join()
            if len(levels) != len(pcm) // 2560:
                raise RuntimeError("Missing or repeated 80 ms levels")
            if proc.wait() or not timeline or timeline[-1][:2] != ("FINAL", len(pcm) // 2):
                raise RuntimeError(f"Missing final samples for {path.name}")
        finally:
            watchdog.cancel()
            if proc.poll() is None:
                proc.kill()
    final = timeline[-1]
    previews = [t for t in timeline[:-1] if t[3]]
    # Report the first word that matches the reference and remains through the final pass.
    stable = None
    if reference:
        for event in reversed(timeline):
            if event[3][:1] != reference[:1]:
                break
            stable = round(1000 * event[2])
    return dict(file=path.name, seconds=duration, startup_ms=round(1000 * (armed - before)),
                decode_after_capture_ms=round(1000 * (final[2] - captured)),
                complete_ms=round(1000 * (time.perf_counter() - start - duration)),
                first_ms=round(1000 * previews[0][2]) if previews else None,
                stable_first_ms=stable, previews=len(previews), levels=len(levels),
                meter_ms=round(1000 * levels[0][0]) if levels else None,
                max_level=max((v for _, v in levels), default=0),
                final_ms=round(1000 * (final[2] - duration)), peak_mib=round(peak / 2**20),
                words=len(reference), edits=edits(reference, final[3]) if reference else None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("worker", type=Path)
    parser.add_argument("model", type=Path)
    parser.add_argument("recordings", type=Path, nargs="+")
    parser.add_argument("--threads", type=int, default=6)
    parser.add_argument("--provider", choices=("cpu", "cuda"), default="cpu")
    parser.add_argument("--prepare", type=float, default=0, help="seconds the review window is open before Record")
    parser.add_argument("--fleurs", type=Path, help="FLEURS split TSV, WAV names must match column 2")
    args = parser.parse_args()
    refs = {}
    if args.fleurs:
        for line in args.fleurs.read_text(encoding="utf-8").splitlines():
            fields = line.split("\t")
            refs[fields[1]] = words(fields[3])
    rows = []
    for path in args.recordings:
        row = trial(args, path, refs[path.name] if args.fleurs else [])
        print(json.dumps(row), flush=True)
        rows.append(row)
    for name in ("startup_ms", "meter_ms", "first_ms", "stable_first_ms", "final_ms", "complete_ms", "peak_mib"):
        values = [row[name] for row in rows if row[name] is not None]
        if values:
            print(f"{name} n={len(values)} median={statistics.median(values)} max={max(values)}")
    if args.fleurs:
        print(f"word edits {sum(r['edits'] for r in rows)} / {sum(r['words'] for r in rows)}")


if __name__ == "__main__":
    main()
