"""Verify installed Windows provider clients against synthetic conversations without starting a turn."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import uuid


def lines(records):
    return "".join(json.dumps(record) + "\n" for record in records)


def invoke(args, messages, cwd, env):
    result = subprocess.run(args, cwd=cwd, env=env, input=lines(messages), capture_output=True,
                            encoding="utf-8", timeout=20)
    return result.returncode, [json.loads(line) for line in result.stdout.splitlines() if line.strip()]


def codex(executable, cwd, env, sid, missing):
    stamp = "2026-12-20T08:00:00"
    folder = Path(env["CODEX_HOME"]) / "sessions/2026/12/20"
    folder.mkdir(parents=True)
    meta = dict(id=sid, timestamp=stamp + "Z", cwd=str(cwd), originator="codex_cli_rs",
                cli_version="0.1.0", source="cli", model_provider="openai")
    message = dict(type="message", role="user", content=[dict(type="input_text", text="AL offline fixture")])
    (folder / f"rollout-2026-12-20T08-00-00-{sid}.jsonl").write_text(lines([
        dict(timestamp=stamp+"Z", type="session_meta", payload=meta),
        dict(timestamp=stamp+"Z", type="response_item", payload=message)]), encoding="utf-8")
    # Keep stdin open until each response arrives. EOF shuts down the app server.
    proc = subprocess.Popen([executable, "app-server"], cwd=cwd, env=env, stdin=subprocess.PIPE,
                            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, encoding="utf-8")
    from threading import Timer
    deadline = Timer(20, proc.kill)
    deadline.start()
    try:
        def send(record):
            proc.stdin.write(lines([record]))
            proc.stdin.flush()

        def rpc(seq, method, params):
            send(dict(id=seq, method=method, params=params))
            for line in proc.stdout:
                reply = json.loads(line)
                if reply.get("id") == seq:
                    return reply
            raise RuntimeError("Codex exited without replying")

        initialized = rpc(1, "initialize", dict(clientInfo=dict(name="al_probe", version="1")))
        if Path(initialized["result"]["codexHome"]) != Path(env["CODEX_HOME"]):
            raise RuntimeError("Unexpected Codex home")
        send(dict(method="initialized"))
        for i, method in enumerate(["thread/read", "thread/resume"], start=2):
            if rpc(i, method, dict(threadId=sid))["result"]["thread"]["id"] != sid:
                raise RuntimeError(f"Unexpected identity for {method}")
        if "error" not in rpc(4, "thread/resume", dict(threadId=missing)):
            raise RuntimeError("Codex accepted a missing conversation")
    finally:
        deadline.cancel()
        proc.kill()
        proc.wait()


def claude(executable, cwd, env, sid, missing):
    folder = Path(env["CLAUDE_CONFIG_DIR"]) / "projects" / re.sub(r"[^a-zA-Z0-9]", "-", str(cwd))
    folder.mkdir(parents=True)
    (folder / f"{sid}.jsonl").write_text(lines([dict(type="user", sessionId=sid, uuid=str(uuid.uuid4()),
        parentUuid=None, cwd=str(cwd), timestamp="2026-12-20T08:00:00Z",
        message=dict(role="user", content="AL offline fixture"))]), encoding="utf-8")
    for reference in (sid, missing):
        code, replies = invoke([executable, "-p", "--resume", reference, "--input-format", "stream-json",
                                "--output-format", "stream-json", "--verbose"],
                               [dict(type="control_request", request_id="al-probe", request=dict(subtype="initialize"))],
                               cwd, env)
        if reference == sid:
            if code or not any(r.get("response", {}).get("request_id") == "al-probe" and
                               r["response"].get("subtype") == "success" for r in replies):
                raise RuntimeError("Claude did not accept the saved conversation")
        elif not code or not any(r.get("is_error") and r.get("session_id") == missing for r in replies):
            raise RuntimeError("Claude did not reject the missing conversation")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ("codex", "claude", "root"):
        parser.add_argument("--"+key, required=True, type=Path)
    args = parser.parse_args()
    args.root.mkdir(parents=True, exist_ok=True)
    cwd = Path(tempfile.mkdtemp(dir=args.root, prefix="provider-"))
    env = {k:v for k,v in os.environ.items() if k.upper() in
           {"SYSTEMROOT", "PROGRAMDATA", "WINDIR", "SYSTEMDRIVE", "COMSPEC", "PATH"}}
    loopback = "http://127.0.0.1:1"
    env.update(HOME=str(cwd), USERPROFILE=str(cwd), TEMP=str(cwd), TMP=str(cwd),
               CODEX_HOME=str(cwd/"codex"), CLAUDE_CONFIG_DIR=str(cwd/"claude"),
               CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC="1", HTTP_PROXY=loopback, HTTPS_PROXY=loopback,
               ALL_PROXY=loopback, OPENAI_BASE_URL=loopback+"/v1", ANTHROPIC_BASE_URL=loopback)
    try:
        for check, executable in ((codex, args.codex), (claude, args.claude)):
            check(executable.resolve(strict=True), cwd, env, str(uuid.uuid4()), str(uuid.uuid4()))
            print("PASS", check.__name__, "saved and missing conversation")
    except Exception:
        print("Failed fixture retained at", cwd)
        raise
    shutil.rmtree(cwd)


if __name__ == "__main__":
    main()
