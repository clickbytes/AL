"""Compare all serialized public observations, leaving both inputs intact."""
import hashlib
import json
from pathlib import Path
import sys


def diff(left, right, path=""):
    if type(left) is type(right) is dict and left.keys() == right.keys():
        for key in left:
            yield from diff(left[key], right[key], f"{path}/{key}")
    elif type(left) is type(right) is list and len(left) == len(right):
        for index, (a, b) in enumerate(zip(left, right)):
            yield from diff(a, b, f"{path}/{index}")
    elif type(left) is not type(right) or left != right:
        yield {"property": path, "without": left, "with": right}


def digest(state):
    encoded = json.dumps(state, sort_keys=True, separators=(",", ":")).encode()
    return hashlib.sha256(encoded).hexdigest()


def compare(path):
    records = [json.loads(line) for line in path.read_bytes().splitlines() if line.startswith(b"{")]
    data = {(r["text"], r["step"]): r["state"] for r in records}
    if len(records) != 6 or len(data) != 6:
        raise ValueError("Expected three states for each input")
    for r in records:
        if bytes.fromhex(r["hex"]) != r["text"].encode("utf-8"):
            raise ValueError("Unexpected input encoding")
    for step in ("original", "narrow", "restored"):
        states = [data[text, step] for text in ("abcde界fg", "abcde 界fg")]
        cells = [s["snapshot"]["Buffer"]["Lines"][0]["Cells"][5] for s in states]
        yield {"step": step, "stateHashes": list(map(digest, states)),
               "column5": cells, "differences": list(diff(*states))}


if __name__ == "__main__":
    print(json.dumps(list(compare(Path(sys.argv[1]))), indent=2))
