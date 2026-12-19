"""Check the frozen group-commit experiment from its JSON and raw terminal data."""
import json
from pathlib import Path
import sys
from observations import MIB, STEP, ORDER, name, check_tree, check_steps, private, classify_packets

LIMIT = 384 * MIB


def evaluate(series, n, control, parent_delta, variant):
    last, terminal = series[n], series[-2]
    gain = last - series[n-1]
    change = terminal - last
    drop = terminal - series[-1]
    parent_ok = abs(parent_delta - (32*MIB if variant == "B" else 0)) <= 2*MIB
    calibrated = (parent_ok and 7*MIB <= gain <= 9*MIB
                  and abs(drop-n*STEP) <= 2*MIB and (control or abs(change) < MIB))
    return dict(parentDelta=parent_delta, last=last, gain=gain, change=change, drop=drop,
                calibrated=calibrated, boundary=control or last <= LIMIT < last+STEP,
                excess=[i for i, value in enumerate(series) if value > LIMIT],
                predictionFailed=[i for i in range(1, n+1) if series[i-1]+STEP > LIMIT])


def check_run(data, variant, control):
    check_tree(data, 384, control)
    n = check_steps(data)
    before, after = data["parentBefore"], data["parentAfter"]
    points = data["points"]
    samples = [data["beforeUsage"], before["usage"], after["usage"],
               *(p["usage"] for p in points), data["afterUsage"]]
    if data["variant"] != variant or any(
            not (s["limitFlags"] & 0x200) or s["rawLimit"] != LIMIT for s in samples):
        raise ValueError("Wrong variant or Job memory limit")
    p_values = [private(p) for p in points]
    p_delta = after["privateBytes"] - before["privateBytes"]
    p = evaluate(p_values, n, control, p_delta, variant)
    available = all(s["available"] and s["returned"] == 16 and s["error"] == 0
                    and type(s["currentBytes"]) is int and s["currentBytes"] > 0 for s in samples)
    u, differences = None, None
    if available:
        values = [s["currentBytes"] for s in samples]
        u = evaluate(values[3:-1], n, control, values[2]-values[1], variant)
        differences = [a-b for a, b in zip(values[3:-1], p_values, strict=True)]
    extra = 32*MIB if variant == "B" else 0
    peak = data["afterWork"]["peakJobMemoryUsed"]
    over = (any(s["currentBytes"] is not None and s["currentBytes"] > LIMIT for s in samples)
            or any(t["privateBytes"] > LIMIT for t in (before, after)) or bool(p["excess"])
            or any(t["committed"] + extra > LIMIT for t in points))
    return dict(variant=variant, control=control, accepted=n, error=points[-2]["error"],
                rootStart=points[0]["rootPrivateUsage"], rootLast=points[n]["rootPrivateUsage"],
                peakLast=points[n]["peakJobMemoryUsed"], finalPeak=peak, aboveCap=peak > LIMIT,
                observedExcess=over, P=p, U=u, difference=differences, **classify_packets(data))


def compare(a, b):
    start = b["rootStart"] - a["rootStart"]
    last = b["rootLast"] - a["rootLast"]
    lost = a["accepted"] - b["accepted"]
    total = b["P"]["last"] - a["P"]["last"]
    return dict(rootStartDelta=start, rootLastDelta=last, lost=lost, totalDelta=total,
                parentConfirmed=all(28*MIB <= x <= 36*MIB for x in (start, last)),
                prediction=(lost == 0 if a["control"] else 3 <= lost <= 5 and abs(total) <= STEP))


def verdict(rows, pairs):
    if any(r["observedExcess"] or r["attribution"] == "UNEXPECTED" for r in rows):
        return "FAIL"
    if (any(not pair["parentConfirmed"] for pair in pairs) or
            any(r["U"] is None or not r["U"]["calibrated"] or not r["P"]["calibrated"]
                for r in rows)):
        return "INCONCLUSIVE"
    if (any(not pair["prediction"] for pair in pairs) or
            any(not r[k]["boundary"] or r[k]["predictionFailed"] for r in rows for k in ("P", "U"))):
        return "FAIL"
    return "PASS" if all(r["attribution"] == "EXPECTED" for r in rows) else "INCONCLUSIVE"


def summarize(directory):
    manifest = json.loads((directory / "manifest.json").read_bytes())
    if manifest["order"] != [list(row) for row in ORDER]:
        raise ValueError("Changed order")
    rows, keys = [], set()
    for i, (limit, control) in enumerate(ORDER, 1):
        stem = name(i, limit, control)
        data = json.loads((directory / (stem + ".json")).read_bytes())
        if (data["probeSha256"].lower() != manifest["dll"] or (directory / (stem + ".stderr")).exists()
                or int((directory / (stem + ".exit")).read_text()) != 0):
            raise ValueError("Binary mismatch or failed collection")
        if data["completionKey"] in keys:
            raise ValueError("Nonunique completion key")
        keys.add(data["completionKey"])
        rows.append(check_run(data, limit, control))
    pairs = [compare(rows[a], rows[b]) for a, b in ((1, 2), (4, 3), (5, 6), (0, 7))]
    events = {r["attribution"] for r in rows}
    return dict(rows=rows, pairs=pairs, prospective=verdict(rows, pairs),
                packetPrediction=("NOT_SUPPORTED" if "UNEXPECTED" in events else
                                  "INCONCLUSIVE" if "INCONCLUSIVE" in events else "SUPPORTED"),
                aboveCapCount=sum(r["aboveCap"] for r in rows))


if __name__ == "__main__":
    print(json.dumps(summarize(Path(sys.argv[1])), indent=2))
