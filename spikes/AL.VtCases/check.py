"""Compare raw cell snapshots against IT-0008/vt/plan.md, independently of the parser."""
import json
from pathlib import Path
import sys
from unicodedata import normalize


EDGE = (12, ["abcde界fg"], 9, 0)
WRAP = (6, ["abcde", "界fg"], 4, 1)
EXPECTED = {
    "wide": [(12, ["A界B"], 4, 0)],
    "combining": [(12, ["AéB"], 3, 0)],
    "astral": [(12, ["a🐱Z"], 4, 0)],
    "ascii": [(12, ["abcdefghi"], 9, 0), (6, ["abcdef", "ghi"], 3, 1), (12, ["abcdefghi"], 9, 0)],
    "mark": [(12, ["abcdéfghi"], 9, 0), (6, ["abcdéf", "ghi"], 3, 1), (12, ["abcdéfghi"], 9, 0)],
    "edge": [EDGE, WRAP, EDGE],
    "wrap": [WRAP, EDGE],
    "hard": [(width, ["abc", "def"], 3, 1) for width in [12, 6, 12]],
}


def expected_cells(lines, width):
    cells = [("", None, False)] * (width * 5)
    for y, line in enumerate(lines):
        x = 0
        for letter in line:
            size = 2 if letter in "界🐱" else 1
            cells[y * width + x] = (letter, size, False)
            if size == 2:
                cells[y * width + x + 1] = ("", None, True)
            x += size
    return cells


def evaluate(snapshot, expected):
    cols, lines, x, y = expected
    errors = []
    if (snapshot["Cols"], snapshot["Rows"], len(snapshot["Cells"])) != (cols, 5, cols * 5):
        return ["dimensions"]
    if (snapshot["X"], snapshot["Y"]) != (x, y):
        errors.append(f"cursor={snapshot['X']},{snapshot['Y']} expected={x},{y}")
    for i, (cell, target) in enumerate(zip(snapshot["Cells"], expected_cells(lines, cols))):
        text = normalize("NFC", cell["Text"] or "")
        if text in (" ", "\x00"):
            text = ""
        actual = (text, cell["Width"] if target[1] else None, cell["Continuation"])
        if actual != target:
            errors.append(f"{i%cols},{i//cols}: {actual} expected={target}")
    return errors


def load(path):
    raw = path.read_text(encoding="utf-8-sig").splitlines()
    if not raw[-1].startswith("Exit 0 "):
        raise ValueError(f"{path}: nonzero exit")
    snapshots = {}
    for line in raw:
        if line.startswith("{"):
            row = json.loads(line)
            key = row["Case"], row["Step"], row.pop("Split")
            if key in snapshots:
                raise ValueError(f"{path}: duplicate {key}")
            snapshots[key] = row
    if len(snapshots) != 2 * sum(map(len, EXPECTED.values())):
        raise ValueError(f"{path}: incomplete sample")
    return snapshots


def summarize(first, second):
    differences = {}
    passed = []
    split_errors, mode_errors = [], []
    for case, steps in EXPECTED.items():
        failures = {}
        for index, expected in enumerate(steps):
            for mode, data in [("managed", first), ("aot", second)]:
                if data[case, index, False] != data[case, index, True]:
                    split_errors.append((case, index, mode))
                    failures[f"{index}-{mode}"] = "split"
                for split in (False, True):
                    key = case, index, split
                    if mode == "managed" and first[key] != second[key]:
                        mode_errors.append(key)
                        failures[f"{index}-{split}"] = "publish mode"
                    errors = evaluate(data[key], expected)
                    if errors:
                        failures[f"{index}-{mode}-{split}"] = errors
        if failures:
            differences[case] = failures
        else:
            passed.append(case)
    return dict(passed=passed, differences=differences, splitErrors=split_errors, modeErrors=mode_errors)


if __name__ == "__main__":
    root = Path(sys.argv[1])
    results = {}
    for engine, number in [("dev", 4), ("xt", 6)]:
        results[engine] = summarize(load(root / f"0{number}-{engine}-managed.log"),
                                    load(root / f"0{number+1}-{engine}-aot.log"))
    print(json.dumps(results, indent=2))
