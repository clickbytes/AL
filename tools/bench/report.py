"""Turn the measurements into a document, as JSON and as a Markdown table."""
import json

import live
from stats import compare


def scenario(name, title, samples, threshold=None):
    """`samples` are (side, counted, seconds, succeeded) in the order of the runs."""
    broken = [side for side, _, _, succeeded in samples if not succeeded]
    if broken:
        where = " and ".join(sorted({"in AL" if side == "al" else "in the plain console" for side in broken}))
        return failed(name, title, f"the command failed {where} ({len(broken)} of {len(samples)} runs)")
    al, plain = ([seconds for side, counted, seconds, _ in samples if counted and side == wanted]
                 for wanted in ("al", "plain"))
    return {"name": name, "title": title, **compare(al, plain, threshold)}


def skipped(name, title, reason):
    return {"name": name, "title": title, "skipped": reason}


def failed(name, title, reason):
    return {"name": name, "title": title, "failed": reason}


def exit_code(document):
    """0 for a comparison, 1 when AL is slower than the threshold accepts, 2 when a measurement failed."""
    if any("failed" in each for each in document["scenarios"]):
        return 2
    return 1 if any(each.get("withinThreshold") is False for each in document["scenarios"]) else 0


def markdown(document):
    threshold = document["threshold"]
    heading = (f"Commit `{document['commit']}`, {document['system']}, {document['processors']} logical processors. "
               f"Session host: {document['host']}.")
    if document["priority"] != "normal":
        heading += f" Every process ran at {document['priority']} priority, so the numbers depend on what else ran."
    if "hostSha256" in document:
        heading += f" Host image SHA-256 `{document['hostSha256']}`."
    if document.get("mode") == "live":
        return f"# Concurrent terminals in AL\n\n{heading}\n\n" + live.markdown(document["scenarios"])
    counts = {row["al"]["count"] for row in document["scenarios"] if "al" in row}
    if len(counts) == 1:
        heading += f" Counted runs on each side: {counts.pop()}."
    elif counts:
        heading += f" Counted runs on each side: {document['runs']} with a minimum of 30 for git status."
    columns = ["Scenario", "In AL, median", "range", "Plain console, median", "range", "Ratio"]
    if threshold is not None:
        columns.append(f"At most {threshold:g}")
    rows = [columns, ["---"] * len(columns)]
    for each in document["scenarios"]:
        note = next((f"{state}: {each[state]}" for state in ("skipped", "failed") if state in each), None)
        if note:
            row = [each["title"], note] + [""] * (len(columns) - 2)
        else:
            row = [each["title"]]
            for side in (each["al"], each["plain"]):
                row += [f"{side['median']:.3f} s", f"{side['min']:.3f} to {side['max']:.3f} s"]
            row.append(f"{each['ratio']:.3f}")
            if threshold is not None:
                row.append("yes" if each["withinThreshold"] else "**no**")
        rows.append(row)
    table = "\n".join("| " + " | ".join(row) + " |" for row in rows)
    return f"# AL against a plain console\n\n{heading}\n\n{table}\n"


def write(folder, stem, document):
    """Write both forms beside each other and return their paths."""
    paths = folder / f"{stem}.json", folder / f"{stem}.md"
    paths[0].write_text(json.dumps(document, indent=2) + "\n", encoding="utf-8")
    paths[1].write_text(markdown(document), encoding="utf-8")
    return paths
