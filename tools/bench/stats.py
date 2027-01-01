"""The numbers of a scenario: medians, spread and the ratio of AL to the plain console."""
import math
import statistics


def percentiles(samples):
    """Median and nearest-rank tails. Retain the count so a maximum of a short series is recognizable."""
    ordered = sorted(samples)
    if not ordered or not all(math.isfinite(value) and value >= 0 for value in ordered):
        raise ValueError("Expected finite non-negative timings.")
    return {"count": len(ordered), "p50": statistics.median(ordered),
            "p95": ordered[math.ceil(0.95 * len(ordered)) - 1], "p99": ordered[math.ceil(0.99 * len(ordered)) - 1]}


def summary(samples):
    """Return the median, the extremes, and the spread as the distance of the extremes relative to the median."""
    times = percentiles(samples)
    median = times["p50"]
    if median == 0:
        raise ValueError("A command had zero median duration.")
    return {**times, "median": median, "min": min(samples), "max": max(samples),
            "spread": (max(samples) - min(samples)) / median, "samples": list(samples)}


def paired(al, plain):
    """Signed AL-minus-console deltas and a two-sided sign interval for their median, in seconds."""
    deltas = [a - p for a, p in zip(al, plain, strict=True)]
    ordered = sorted(deltas)
    n = len(ordered)
    # Largest equal-tail cut with 2 * P(Binomial(n, 1/2) <= cut) <= 0.05.
    tail, cut = 0, -1
    for k in range(n // 2):
        tail += math.comb(n, k)
        if 40 * tail > 2 ** n:
            break
        cut = k
    interval = [ordered[cut], ordered[n - 1 - cut]] if cut >= 0 else None
    return {"median": statistics.median(deltas), "medianInterval95": interval, "samples": deltas}


def compare(al, plain, threshold=None):
    """Summarise both sides. A ratio above the threshold means that AL is slower than is accepted."""
    result = {"al": summary(al), "plain": summary(plain), "pairedSeconds": paired(al, plain)}
    result["ratio"] = result["al"]["median"] / result["plain"]["median"]
    result["withinThreshold"] = None if threshold is None else result["ratio"] <= threshold
    return result
