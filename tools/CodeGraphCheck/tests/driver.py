"""SIMULATION ONLY. No index reads. Controlled CLI packets for the SoftwareGraph process."""
import json
import os
from pathlib import Path
import sys

STAMP = "2026-12-18T00:00:00.000Z"
ROOT = Path(__file__).resolve().parents[3]
SOURCE = dict(name="CheckFailures", filePath="spikes/AL.IpcProbe/Frames.cs",
              kind="method", startLine=40, id="mock-source")
TEST = dict(name="RejectsInvalidLengths", filePath="tools/CodeGraphCheck/tests/FrameTests.cs",
            kind="method", startLine=8, id="mock-test")


def reply(op, scenario="match"):
    if op == "status":
        return dict(initialized=scenario != "missing", version="1.6.7", projectPath=str(ROOT),
                    indexPath=str(ROOT / ".codegraph"), lastIndexed=STAMP, worktreeMismatch=None,
                    rebuildInProgress=False, unparsedLanguages=[],
                    pendingChanges=dict(added=0, modified=int(scenario == "dirty"), removed=0),
                    index=dict(state="complete", pendingRefs=0, filesNeedingReindex=0,
                               filesWithParseErrors=0, filesOverSizeLimit=0, reindexRecommended=False))
    if op == "query":
        return [dict(node=SOURCE)]
    base = dict(symbol=SOURCE["name"], file=SOURCE["filePath"], filteredOut=False,
                ambiguous=False, targets=[SOURCE])
    if op == "callers":
        edge = dict(source=TEST["id"], target=SOURCE["id"], kind="calls", line=10)
        return dict(**base, definitions=[dict(roots=[SOURCE["id"]], callers=[TEST],
                                               total=1, edges=[edge], truncated=False)])
    if op == "impact":
        return dict(**base, nodeCount=1, affected=[TEST], definitions=[dict(roots=[SOURCE["id"]])])
    raise ValueError(op)


if __name__ == "__main__":
    print(json.dumps(reply(sys.argv[1], os.environ["CG_MOCK"])))
