"""Two trusted builds on the same host must not attach to each other's pipe."""
import json
from pathlib import Path
import subprocess
import sys
import uuid


def call(exe, instance, *args, data=b"", refusal=None):
    cmd = [exe, "broker", instance, *args]
    p = subprocess.run(cmd, input=data, capture_output=True, timeout=9)
    if refusal is not None:
        if p.returncode != 2 or p.stdout or json.loads(p.stderr) != {"error": refusal}:
            raise ValueError((refusal,p.returncode,p.stdout,p.stderr))
        return
    if p.returncode or p.stderr:
        raise ValueError((p.returncode,p.stdout,p.stderr))
    return json.loads(p.stdout)


def verify(own, other):
    key, stale = str(uuid.uuid4()), str(uuid.uuid4())
    call(own, key, "status", "--generation", stale, refusal="owner_unavailable")
    status = call(own, key, "status")
    if status["instance"] != key:
        raise ValueError("Wrong instance")
    generation = status["generation"]
    call(other, key, "status", "--generation", generation, refusal="unknown_peer")
    call(own, key, "status", "--version", "2", refusal="protocol_mismatch")
    call(own, key, "status", "--generation", stale, refusal="stale_generation")
    call(own, key, "measure", data=b'{"columns":2,"rows":3,"owner":true}', refusal="invalid_json")
    call(own, key, "measure", data=b" " * 4097, refusal="input_too_large")
    final = call(own, key, "measure", "--generation", generation, data=b'{"columns":2,"rows":3}')
    if (any(final[k] != status[k] for k in ("instance", "generation", "ownerPid")) or
            final["requestId"] == status["requestId"] or final["result"] != {"cells":6, "displayed":6}):
        raise ValueError("Owner changed")
    print("PASS", key, generation, final["ownerPid"], "6 refusals and successful reuse")


if __name__ == "__main__":
    managed, native = map(Path, sys.argv[1:])
    verify(managed, native)
    verify(native, managed)
