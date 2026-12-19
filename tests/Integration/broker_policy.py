"""Supervised owner, synthetic CLI input and a single pinned generation per case."""
from pathlib import Path
from queue import Queue
from subprocess import CREATE_NO_WINDOW, DEVNULL, PIPE, Popen, TimeoutExpired, run
from threading import Thread
from uuid import uuid4
import json
import sys

from broker_race import STATUS, guid, require
from broker_peers import call
from broker_series import sha


def supervised(exe, scenario):
    instance = str(uuid4())
    argv = [exe, "serve", instance, "--idle-ms", "4000", "--policy-stdin"]
    replies = Queue()
    cases, requests = [], set()
    with Popen(argv, stdin=PIPE, stdout=PIPE, stderr=PIPE, creationflags=CREATE_NO_WINDOW) as owner:
        def read():
            for line in owner.stdout:
                replies.put(line.decode("ascii").strip().split())
        reader = Thread(target=read, daemon=True)
        reader.start()
        try:
            generation, initial = replies.get(timeout=8)
            require(initial == "none" and guid(generation) == generation, "Initial restriction")

            def command(value, expected=None):
                if value is None:
                    owner.stdin.close()
                else:
                    owner.stdin.write(value.encode("ascii") + b"\r\n")
                    owner.stdin.flush()
                require(replies.get(timeout=4) == [generation, expected or value], "Acknowledgment")

            def check(mask):
                for operation in ("status", "measure"):
                    allowed = mask in (operation, "both")
                    result = call(exe, instance, operation, "--generation", generation,
                        data=b'{"columns":6,"rows":7}' if operation == "measure" else b"",
                        refusal=None if allowed else "access_denied")
                    if allowed:
                        require(result["generation"] == generation and result["instance"] == instance
                                and result["ownerPid"] == owner.pid, "Changed owner")
                        expected = STATUS if operation == "status" else dict(cells=42, displayed=42)
                        require(result["result"] == expected, "Result")
                        key = guid(result["requestId"])
                        require(key not in requests, "Duplicate request")
                        requests.add(key)
                    cases.append(dict(mask=mask, operation=operation,
                        reply=result if allowed else dict(error="access_denied")))

            check("none")
            for mode in (("both","status","none","measure","both") if scenario == "cycle" else ("both",)):
                command(mode)
                check(mode)
            if scenario != "cycle":
                command(dict(unknown="bad", long="x"*9, eof=None)[scenario], "closed")
                check("none")
            # In cycle, the input pipe stays open through idle expiry.
            require(owner.wait(timeout=10) == 0, "Owner failed")
            reader.join(2)
            require(not reader.is_alive() and replies.empty() and not owner.stderr.read(), "Unexpected output")
            print(json.dumps(dict(scenario=scenario, instance=instance, generation=generation,
                                  owner=owner.pid, cases=cases, ids=sorted(requests), exit=0)), flush=True)
        finally:
            if owner.poll() is None:
                try:
                    owner.stdin.close()
                except BrokenPipeError:
                    pass
                try:
                    owner.wait(timeout=12)
                except TimeoutExpired:
                    owner.kill()  # only this fixture, after a failed test
                    owner.wait(timeout=4)


if __name__ == "__main__":
    for name in sys.argv[1:]:
        exe = Path(name).resolve(strict=True)

        bad = run([exe, "serve", str(uuid4()), "--idle-ms", "1000", "--policy-stdin"],
                  stdin=DEVNULL, capture_output=True, timeout=6)
        require(bad.returncode == 2 and not bad.stdout and json.loads(bad.stderr) == {"error":"usage"},
                "Only a dedicated input pipe may control a generation")
        print(json.dumps(dict(exe=sha(exe), libraries={p.name:sha(p) for p in exe.parent.glob("*.dll")},
                              noPipe=json.loads(bad.stderr))))
        for scenario in ("cycle", "unknown", "long", "eof"):
            supervised(exe, scenario)
