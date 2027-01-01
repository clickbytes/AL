"""The numbers of a scenario: medians, spread and the ratio of AL to the plain console."""
import statistics


def summary(samples):
    """Return the median, the extremes, and the spread as the distance of the extremes relative to the median."""
    median = statistics.median(samples)
    return {"median": median, "min": min(samples), "max": max(samples),
            "spread": (max(samples) - min(samples)) / median, "samples": list(samples)}


def compare(al, plain, threshold=None):
    """Summarise both sides. A ratio above the threshold means that AL is slower than is accepted."""
    result = {"al": summary(al), "plain": summary(plain)}
    result["ratio"] = result["al"]["median"] / result["plain"]["median"]
    result["withinThreshold"] = None if threshold is None else result["ratio"] <= threshold
    return result
