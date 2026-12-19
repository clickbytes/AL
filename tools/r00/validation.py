"""Recognize the specific, reproducible GOV-03 discrepancy. Reject unrelated failures."""


def check_refusal(trial):
    cap = 384 * 1024**2
    if not (trial["sameProcesses"] and trial["rootMemberBeforeResume"] and trial["childMember"]
            and trial["activeWithChild"] == 2 and trial["activeAfter"] == 0):
        raise ValueError("Memory trial lost its controlled tree")
    for settings in (trial["beforeResume"], trial["afterWork"]):
        if not (settings["commitBytes"] == cap and settings["cpuRate"] == 500
                and settings["hardCap"] and settings["killOnClose"]):
            raise ValueError("Inconsistent memory trial settings")
    m = trial.get("memory")
    if not m or not trial.get("diagnostic"):
        raise ValueError("Missing memory observations")
    n = m["successfulChunks"]
    points = trial["diagnostic"]["points"]
    if not (0 < n <= 51 and m["chunkBytes"] == 8 * 1024**2
            and m["requestedBytes"] == (n + 1) * m["chunkBytes"]
            and m["firstError"] == 1455 and len(points) == n + 2):
        raise ValueError("Expected a bounded sequence followed by error 1455")
    for i, point in enumerate(points):
        if point["attempt"] != i or point["error"] != (1455 if i == n + 1 else 0):
            raise ValueError("Invalid memory trial sequence")
    if not (points[-2]["peakJobMemoryUsed"] <= cap < points[-1]["peakJobMemoryUsed"]
            <= m["peakJobMemoryUsed"] <= trial["afterWork"]["peakJobMemoryUsed"]):
        raise ValueError("Expected a peak crossing at refusal")
    if trial["failure"] != "Memory refusal or peak does not establish a job boundary":
        raise ValueError("Unexpected failure in memory trial")
