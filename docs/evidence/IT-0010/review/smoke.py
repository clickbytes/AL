"""Verify per-instance ownership and responses on a fresh instance."""

import concurrent.futures
import json
import subprocess
import sys
import time
import uuid


def call(instance, *args, data=b"", error=None):
    p = subprocess.run([sys.argv[1], "broker", instance, *args], input=data,
                       capture_output=True, timeout=14)
    if error is not None:
        assert p.returncode == 2 and not p.stdout and json.loads(p.stderr) == {"error": error}, p
        return
    assert not p.returncode and not p.stderr, p
    result = json.loads(p.stdout)
    assert result["instance"] == instance and "error" not in result, result
    return result


def run():
    instance = str(uuid.uuid4())
    print("instance", instance)
    call(instance, "status", "--generation", str(uuid.uuid4()), error="owner_unavailable")

    def measure(index):
        body = json.dumps({"columns": 80 + index, "rows": 24}).encode()
        answer = call(instance, "measure", data=body)
        expected = (80 + index) * 24
        assert answer["result"] == {"cells": expected, "displayed": expected}, answer
        return answer

    with concurrent.futures.ThreadPoolExecutor(8) as pool:
        answers = list(pool.map(measure, range(8)))
    owner = answers[0]["ownerPid"]
    generation = answers[0]["generation"]
    assert all(x["ownerPid"] == owner and x["generation"] == generation for x in answers)
    assert len({x["requestId"] for x in answers}) == 8
    print("8/8", owner, generation)
    call(instance, "status", "--version", "2", error="protocol_mismatch")
    call(instance, "status", "--generation", str(uuid.uuid4()), error="stale_generation")
    assert call(instance, "status", "--generation", generation)["ownerPid"] == owner
    time.sleep(4)
    call(instance, "status", "--generation", generation, error="owner_unavailable")
    next_owner = call(instance, "status")
    assert next_owner["generation"] != generation
    print("restart", next_owner["ownerPid"], next_owner["generation"])


if __name__ == "__main__":
    run()
