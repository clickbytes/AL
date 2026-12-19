"""Validate response structure, identity, scope and freshness."""
from datetime import datetime
from pathlib import Path
from cli import ROOT, Unavailable


def require(condition, reason):
    if not condition:
        raise Unavailable(reason)


def timestamp(status):
    require(status["initialized"] is True and status["version"] == "1.6.7", "UNSUPPORTED")
    require(Path(status["projectPath"]).resolve() == ROOT
            and Path(status["indexPath"]).resolve() == ROOT / ".codegraph"
            and status["worktreeMismatch"] is None, "WRONG_ROOT")
    require(not status["rebuildInProgress"] and not status["unparsedLanguages"], "PARTIAL")
    require(all(status["pendingChanges"][k] == 0 for k in ("added", "removed", "modified")), "STALE")
    index = status["index"]
    require(index["state"] == "complete" and not index["reindexRecommended"]
            and all(index[k] == 0 for k in ("pendingRefs", "filesNeedingReindex",
                                          "filesWithParseErrors", "filesOverSizeLimit")), "PARTIAL")
    stamp = status["lastIndexed"]
    require(datetime.fromisoformat(stamp.replace("Z", "+00:00")).tzinfo is not None, "NO_TIMESTAMP")
    return stamp


def location(node):
    file = node["filePath"].replace("\\", "/")
    line = node["startLine"]
    require(file and not Path(file).is_absolute() and ".." not in file.split("/")
            and type(line) is int and line > 0 and node["kind"] and node["name"], "INVALID_LOCATION")
    return file, line, node["kind"], node["name"]


def complete(report, name, file):
    require(report["symbol"] == name and report["file"] == file and not report["filteredOut"], "WRONG_SCOPE")
    require(not report.get("changedOnDisk") and not report.get("truncated"), "INCOMPLETE")
    require(bool(report["targets"]), "NO_TARGET")
    for result in report["definitions"]:
        require(not result.get("truncated"), "TRUNCATED")


def group(report, source, direction):
    matches = [node for node in report["targets"] if location(node) == source]
    require(len(matches) == 1, f"MISSING_OR_AMBIGUOUS {source}")
    identity = matches[0]["id"]
    groups = [row for row in report["definitions"] if identity in row["roots"]]
    require(len(groups) == 1, "MISSING_GROUP")
    entry = groups[0]
    require(entry["total"] == len(entry[direction]), "PARTIAL")
    related = {node["id"]: location(node) for node in entry[direction]}
    require(len(related) == entry["total"], "DUPLICATE_ID")
    endpoint = "target" if direction == "callees" else "source"
    opposite = "source" if endpoint == "target" else "target"
    require({edge[endpoint] for edge in entry["edges"]} == set(related)
            and all(edge[opposite] in entry["roots"] for edge in entry["edges"]), "INCOMPLETE_EDGES")
    return identity, related, entry["edges"]
