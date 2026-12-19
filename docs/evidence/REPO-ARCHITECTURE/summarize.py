"""Cross-part references and coupling after projecting the proposed file map."""
import csv
from collections import Counter
from pathlib import Path
import sys


def components(nodes, pairs):
    # At most 35 parts in this study. Compare reachability in both directions.
    reach = {node: {node} for node in nodes}
    for a, b in pairs:
        reach[a].add(b)
    for k in nodes:
        for i in nodes:
            if k in reach[i]:
                reach[i].update(reach[k])
    return {frozenset(j for j in reach[i] if i in reach[j]) for i in nodes}


def main():
    here = Path(__file__).resolve().parent
    with (here.parents[1] / "plans/REPO-TREE-MAP.csv").open(encoding="utf-8-sig") as file:
        mapping = {Path(src).name: Path(dst).parts[3] for src, dst, _ in csv.reader(file)
                   if src.startswith("src/AL.Desktop/TerminalWindow") and src.endswith(".cs")}
    with Path(sys.argv[1]).open(encoding="utf-8-sig") as file:
        reader = csv.reader(file)
        assert next(reader) == ["caller", "owner", "kind", "member"]
        edges = [tuple(row) for row in reader]
    assert len(set(edges)) == len(edges)
    assert {node for a, b, _, _ in edges for node in (a, b)} == set(mapping)
    colors = {"Surface", "Text", "Muted", "Accent", "ThemeSelected", "ThemeBorder", "ThemeBackground", "ThemeAlert"}
    for label, rows in [
        ("all", edges),
        ("without brushes", [e for e in edges if e[3] not in colors]),
        ("methods", [e for e in edges if e[2] == "Method"]),
        ("fields", [e for e in edges if e[2] == "Field"]),
    ]:
        pairs = {(a, b) for a, b, _, _ in rows}
        cross = sum(mapping[a] != mapping[b] for a, b, _, _ in rows)
        groups = components(mapping, pairs)
        print(label, "members", len(rows), "cross-feature", cross, "pairs", len(pairs),
              "components", len(groups), "largest", max(map(len, groups)))
    print("Shared fields", Counter(m for a, b, k, m in edges if k == "Field").most_common(15))
    with Path(sys.argv[2]).open("w", newline="", encoding="utf-8") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["part", "target_area", "in_parts", "out_parts", "references", "field_references",
                         "cross_area_references"])
        for node in sorted(mapping):
            rows = [e for e in edges if e[0] == node]
            writer.writerow([node, mapping[node], len({a for a, b, _, _ in edges if b == node}),
                             len({b for a, b, _, _ in rows}), len(rows),
                             sum(k == "Field" for a, b, k, m in rows),
                             sum(mapping[a] != mapping[b] for a, b, k, m in rows)])


if __name__ == "__main__":
    main()
