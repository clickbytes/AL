"""Validate captured controls against the live PTY transcript and the synthetic stream."""
import base64
import hashlib
import json
import math
from pathlib import Path
import sys

MODES = "flow resume abort resume abort flow abort flow resume".split()
PAYLOAD = 32 * 1024**2


def require(value, reason):
    if not value:
        raise ValueError(reason)


def expected(seed):
    # Avoid constructing the whole 32 MiB workload.
    chunk = seed * (65536 // len(seed) + 1)
    whole, rest = divmod(PAYLOAD, len(chunk))
    result = hashlib.sha256()
    for _ in range(whole):
        result.update(chunk)
    result.update(chunk[:rest])
    return result.hexdigest().upper()


def check_session(d, mode):
    require(d["OwnerExit"] == 0 and d["Mode"] == mode, "mode or owner")
    owner = d["Owner"]
    start = owner["Start"]
    identity = start["Process"]
    require(identity["AcceptedCurrent"] and identity["Reused"] == identity["RejectedPrior"], "guard")
    limits = start["Settings"]
    require(start["Active"] == limits["MaxProcesses"] == 1 and limits["KillOnClose"]
            and limits["CommitBytes"] == 384*1024**2 and limits["CpuRate"] == 500
            and limits["HardCap"], "job")
    seed = base64.b64decode(start["Seed"], validate=True)
    stream = base64.b64decode(owner["Transcript"], validate=True)
    require(f"LIVE-READY:{identity['Pid']}:90x24:GO".encode() in seed and stream.startswith(seed), "seed")
    require(len(stream) <= 65536, "capture bound")
    require(owner["Cancelled"] == (mode == "abort"), "wrong cancellation")
    trace = d["Client"]["Trace"]
    end = trace[-1]
    require(end["Response"]["Stop"] == {"Exit": 79, "ActiveAfter": 0, "SameIdentity": True}, "cleanup")
    require(end["Request"]["Op"] == ("abort" if mode == "abort" else "stop"), "stop type")
    transfer = d["Client"]["Transfer"]
    if mode == "abort":
        require(transfer is None and end["Response"]["Load"]["Sent"] < 2048, "abort")
    else:
        require(transfer["Received"] == 2048 and transfer["PayloadBytes"] == PAYLOAD
                and transfer["Sha256"] == expected(seed) and transfer["Milliseconds"] > 0, "payload")
        require([end["Response"]["Load"][k] for k in ("Accepted", "Depth", "Sent")] ==
                [2048, 0, 2048], "incomplete")
    return stream

def check_trace(d, mode, stream):
    seq = offset = 0
    times, states = [], []
    trace = d["Client"]["Trace"]
    expected_trace = [("startup", "status")] + [("warmup", "resize")] * 4 + [("start", "begin")]
    if mode == "flow":
        expected_trace.extend([("flow", "resize")] * 32)
    else:
        expected_trace.append(("stall", "status"))
        expected_trace.extend([("stall", "resize")] * 32)
        if mode == "resume":
            expected_trace.append(("resumed", "resize"))
    expected_trace.append(("end", "abort" if mode == "abort" else "stop"))
    require([(r["Phase"], r["Request"]["Op"]) for r in trace] == expected_trace, "wrong protocol")
    for i, row in enumerate(trace, 1):
        phase, req, ack = row["Phase"], row["Request"], row["Response"]
        require(req["Id"] == ack["Id"] == i, "id mismatch")
        ms = row["Milliseconds"]
        require(0 < ms <= {"startup": 10000, "end": 5000}.get(phase, 2000), "deadline")
        if req["Op"] != "resize":
            continue
        seq += 1
        require(ack["Seen"] == seq, "missing acknowledgement")
        require((req["Width"], req["Height"]) == (92 + seq % 23, 25 + seq % 7), "wrong size")
        marker = f"LIVE-SEEN:{seq}:{req['Width']}x{req['Height']}:OK".encode()
        # ConPTY can redraw an older row. The next unique sequence must still be present.
        offset = stream.index(marker, offset) + len(marker)
        if phase in ("flow", "stall"):
            times.append(ms)
            states.append(ack["Load"])
    require(seq == (37 if mode == "resume" else 36) and len(times) == 32, "sample count")
    if mode == "flow":
        require(states[0]["Sent"] < states[-1]["Sent"] < 2048, "no overlap")
    else:
        require(all(s == trace[6]["Response"]["Load"] and s["Depth"] == 4
                    and s["Accepted"] == 5 and s["Sent"] == 0 for s in states), "stall")
        if mode == "abort":
            require(trace[-1]["Response"]["Load"] == states[0], "unexpected abort state")
    if "CaptureMode" in d:
        end = trace[-1]["Response"]["Load"]
        require(end["PreflightRefusals"] == end["PreflightCancellations"] == 1, "admission")
        require(end["Waits"] > 0 and d["FinalizeMs"] >= 0 and d["OwnerCpuMs"] >= 0, "observations")
    times.sort()
    return dict(mode=mode, p50=times[15], p95=times[math.ceil(0.95 * len(times))-1],
                maximum=times[-1], stop=trace[-1]["Milliseconds"], sent=[states[0]["Sent"],states[-1]["Sent"]],
                pidReused=d["Owner"]["Start"]["Process"]["Reused"])


def verify(directory):
    result = []
    for num, mode in enumerate(MODES, 1):
        data = json.loads((directory / f"{num:02}-{mode}.json").read_bytes())
        result.append(check_trace(data, mode, check_session(data, mode)))
    return result


if __name__ == "__main__":
    print(json.dumps(verify(Path(sys.argv[1])), indent=2))
