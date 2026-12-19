"""Verify the independently published worker with the binary wire format."""

import argparse
import json
from pathlib import Path
import struct
import subprocess
import uuid


GENERATION = str(uuid.uuid4())
IDENTITY = {"id": "fixture.worker", "major": 1, "minor": 0, "generation": GENERATION}


def block(payload):
    return struct.pack("<i", len(payload)) + payload


def frame(kind, payload=b"", **fields):
    return block(json.dumps({"kind": kind, "binaryLength": len(payload), **IDENTITY, **fields}).encode()) + (
        block(payload) if payload else b""
    )


def parse(data):
    def read_block(offset):
        size = struct.unpack_from("<i", data, offset)[0]
        start = offset + 4
        end = start + size
        assert size > 0 and end <= len(data)
        return data[start:end], end

    frames = []
    offset = 0
    while offset < len(data):
        metadata, offset = read_block(offset)
        message = json.loads(metadata)
        payload = b""
        if message["binaryLength"]:
            payload, offset = read_block(offset)
            assert len(payload) == message["binaryLength"]
        frames.append((message, payload))
    return frames


def invoke(operation, payload=b""):
    return frame(2, payload, invocationId=str(uuid.uuid4()), operation=operation)


def main(executable):
    def run(data, *arguments):
        return subprocess.run([executable, *arguments], input=data, capture_output=True, timeout=5)

    sample = bytes([0, 255]) + bytes(range(8))
    good = run(frame(0) + invoke("fixture.echo@1", sample) + invoke("fixture.status@1") + frame(4))
    assert good.returncode == 0 and not good.stderr
    replies = parse(good.stdout)
    assert [message["kind"] for message, _ in replies] == [1, 3, 3, 5]
    assert [payload for _, payload in replies] == [b"", sample, b"ready", b""]
    assert all(message["generation"] == GENERATION for message, _ in replies)

    invalid = run(frame(0) + invoke("fixture.echo@1", bytes(1025)) + frame(4))
    assert invalid.returncode == 0 and parse(invalid.stdout)[1][0]["error"] == "fixture_invalid_request"

    malformed = [
        struct.pack("<i", 16 * 1024 + 1),
        frame(0)[:-1],
        block(json.dumps({"kind": 0, **IDENTITY, "unknown": True}).encode()),
        block((json.dumps({"kind": 0, **IDENTITY})[:-1] + ', "minor": 0}').encode()),
        frame(0) + invoke("fixture.echo@1", b"test")[:-1],
    ]
    assert all(run(data).returncode == 4 for data in malformed)

    crash = run(frame(0) + invoke("fixture.crash@1"))
    assert crash.returncode == 23 and [message["kind"] for message, _ in parse(crash.stdout)] == [1]
    incompatible = run(frame(0), "--bad-version")
    assert incompatible.returncode == 0 and parse(incompatible.stdout)[0][0]["major"] == 2
    print("PASS independent worker handshake, binary echo, status, drain, strict bounds, crash and incompatible version")


def incompatible_build(executable):
    with subprocess.Popen([executable], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          stderr=subprocess.PIPE) as runner:
        try:
            runner.communicate(input=frame(0), timeout=2)
            raise AssertionError("Incompatible fixture exited before host could reap it")
        except subprocess.TimeoutExpired:
            runner.kill()
            output, error = runner.communicate(timeout=5)
    assert not error
    replies = parse(output)
    assert replies == [({**IDENTITY, "major": 2, "kind": 1, "binaryLength": 0,
                        "invocationId": None, "operation": None, "error": None}, b"")]
    print("PASS separate incompatible worker sent version 2 HelloAck and stayed alive")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("executable", type=Path)
    parser.add_argument("--incompatible", type=Path)
    args = parser.parse_args()
    main(args.executable.resolve(strict=True))
    if args.incompatible:
        incompatible_build(args.incompatible.resolve(strict=True))
