"""Chronological accounting checks specific to the combined scenario."""
from continuity import require


def cross_check(data):
    checkpoints = data["session"]["checks"]
    terminal = data["points"][-2]
    for packet in data["packets"]:
        if packet["code"] == 10 and packet["stage"] in ("response", "grace"):
            require(terminal["responseUs"] <= packet["receiptUs"] <= terminal["endUs"],
                    "Memory notification outside port drain window")

    peak = 0
    differences = {}
    incomplete = False

    def observe(label, usage, private=None, minimum=0, standard_peak=None):
        nonlocal peak, incomplete
        if standard_peak is not None:
            require(peak <= standard_peak, "Regressing extended peak")
            peak = standard_peak
        current = usage["currentBytes"]
        if private is not None:
            require(private >= minimum and private > 0, "Private usage below committed extent")
        if not usage["available"] or usage["returned"] != 16 or usage["error"] != 0:
            incomplete = True
            return
        second = usage["peakBytes"]
        if type(second) is not int or type(current) is not int:
            incomplete = True
            return
        require(peak <= second, "Regressing class 28 peak")
        peak = second
        require(current >= minimum, "Job usage below committed extent")
        incomplete |= current <= 0 or current > peak
        if private is not None:
            differences[label] = current-private
            incomplete |= current != private

    def checkpoint(c):
        observe(c["stage"], c["usage"], c["rootPrivateUsage"] + c["childPrivateUsage"])

    observe("before", data["beforeUsage"], standard_peak=data["beforeResume"]["peakJobMemoryUsed"])
    for label in ("parentBefore", "parentAfter"):
        observe(label, data[label]["usage"], data[label]["privateBytes"])
    for c in checkpoints[:7]:
        checkpoint(c)
    for p in data["points"]:
        require(p["childPrivateUsage"] >= p["committed"], "Child private usage below committed extent")
        observe(str(p["sequence"]), p["usage"], p["rootPrivateUsage"] + p["childPrivateUsage"],
                p["committed"], p["peakJobMemoryUsed"])
    for c in checkpoints[7:]:
        checkpoint(c)
    final = data["afterWork"]["peakJobMemoryUsed"]
    observe("after", data["afterUsage"], standard_peak=final)
    require(peak == final, "Inconsistent final peaks")
    return incomplete, differences
