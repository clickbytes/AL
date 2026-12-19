"""Offline replay of the IT-0010B supervised-owner matrix."""
from pathlib import Path
import sys
import json

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tests" / "Integration"))
from broker_race import STATUS, decode, guid, require


STEPS = {"cycle": ("none","both","status","none","measure","both"),
         **dict.fromkeys(("unknown","long","eof"), ("none","both","none"))}
PERMITTED = {"none": (), "status": ("status",), "measure": ("measure",), "both": ("status","measure")}


def check(events, manifest):
    seen = set()
    allowed = denied = 0

    def unique(value):
        key = guid(value)
        require(key not in seen, "Repeated identity")
        seen.add(key)

    for mode in ("managed", "aot"):
        files = manifest["managed"] if mode == "managed" else {"AL.Runtime.exe":manifest["aot"]}
        require(next(events) == dict(exe=files["AL.Runtime.exe"], noPipe={"error":"usage"},
            libraries={k:v for k,v in files.items() if k.endswith(".dll")}), "Unexpected publication")
        for scenario, masks in STEPS.items():
            row = next(events)
            require(row["scenario"] == scenario and row["owner"] > 0 and row["exit"] == 0, "Owner")
            unique(row["instance"])
            unique(row["generation"])
            ids = []
            commands = ((mask, op) for mask in masks for op in ("status", "measure"))
            for item, (mask, op) in zip(row["cases"], commands, strict=True):
                require((item["mask"], item["operation"]) == (mask, op), "Command order")
                reply = item["reply"]
                if op in PERMITTED[mask]:
                    expected = STATUS if op == "status" else dict(cells=42, displayed=42)
                    unique(reply["requestId"])
                    ids.append(reply["requestId"])
                    require(reply == dict(ownerPid=row["owner"], instance=row["instance"],
                        generation=row["generation"], requestId=reply["requestId"], result=expected),
                        "Wrong result or correlation")
                    allowed += 1
                else:
                    require(reply == {"error":"access_denied"}, "Missing refusal")
                    denied += 1
            require(sorted(ids) == row["ids"], "Reply ledger")
    require((allowed, denied) == (24, 36) and next(events, None) is None, "Missing or extra results")
    return dict(owners=8, accepted=allowed, denied=denied, unpiped=2)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("verify_policy.py MANIFEST POLICY_JSONL")
    manifest = decode(Path(sys.argv[1]).read_bytes())
    events = map(decode, Path(sys.argv[2]).read_bytes().splitlines())
    print(json.dumps(check(events, manifest)))
