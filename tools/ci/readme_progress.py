"""Recalculate the README workflow bars and refresh the separate GitHub roadmap counts."""
import argparse
import json
import re
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

README = Path(__file__).resolve().parents[2] / "README.md"
BEGIN = "<!-- epic-progress:start -->"
END = "<!-- epic-progress:end -->"
CHECKS_BEGIN = "<!-- workflows:start -->"
CHECKS_END = "<!-- workflows:end -->"
AREAS = {
    83: "Desktop navigation and controls",
    1: "AI agents and parallel accounts",
    258: "Everyday terminal tools",
    146: "Session persistence and recovery",
    155: "Resource monitoring and limits",
    59: "Windows builds and distribution",
}


def fetch():
    fields = " ".join(
        f"i{number}: issue(number: {number}) {{ subIssuesSummary {{ completed total }} }}"
        for number in AREAS
    )
    query = 'query { repository(owner: "clickbytes", name: "AL") { ' + fields + ' } }'
    response = subprocess.run(
        ["rtk", "proxy", "gh", "api", "graphql", "-f", "query=" + query],
        check=True, capture_output=True, encoding="utf-8",
    )
    payload = json.loads(response.stdout)
    if payload.get("errors"):
        raise ValueError(payload["errors"])
    repository = payload["data"]["repository"]
    return {n: repository[f"i{n}"]["subIssuesSummary"] for n in AREAS}


def section(text, begin, end):
    if text.count(begin) != 1 or text.count(end) != 1 or text.index(begin) >= text.index(end):
        raise ValueError(f"Expected one ordered pair of {begin} and {end} in README.md")
    return text.index(begin) + len(begin), text.index(end)


def workflow_counts(text):
    start, stop = section(text, CHECKS_BEGIN, CHECKS_END)
    checks = {}
    area = None
    for line in text[start:stop].splitlines():
        if not line.strip():
            continue
        if line.startswith("### "):
            area = line[4:].strip()
            if area not in AREAS.values() or area in checks:
                raise ValueError(f"Unknown or duplicate workflow area: {area}")
            checks[area] = {}
            continue
        item = re.fullmatch(r"- \[([ xX])\] \[([^\]]+)\]\((\S+)\)\.?", line)
        if area is None or not item or item[2] in checks[area]:
            raise ValueError(f"Expected a unique linked workflow under a heading: {line}")
        checks[area][item[2]] = item[1] != " "
    if missing := [name for name in AREAS.values() if not checks.get(name)]:
        raise ValueError(f"Missing workflow checks for {missing}")
    return {n: (sum(checks[name].values()), len(checks[name])) for n, name in AREAS.items()}


def bar(passed, total):
    if not 0 <= passed <= total or total == 0:
        raise ValueError("Invalid workflow counts")
    ratio = passed / total
    units = round(80 * ratio)
    percent = f"{ratio:.0%}"
    if 0 < passed < total:
        units = min(79, max(1, units))
        percent = {"0%": "<1%", "100%": ">99%"}.get(percent, percent)
    # Each of the ten cells can show eighths, so 2/3 and 7/10 have distinct bars.
    full, part = divmod(units, 8)
    fill = "█" * full + ("▏▎▍▌▋▊▉"[part - 1] if part else "")
    return f"`{fill.ljust(10, '░')}` {percent} ({passed}/{total})"


def render(workflows, counts, date):
    rows = ["| Area | Verified workflows | Roadmap · closed tasks |", "| --- | --- | ---: |"]
    for number, name in AREAS.items():
        done, total = (counts[number][key] for key in ("completed", "total"))
        if not 0 <= done <= total:
            raise ValueError(f"Invalid issue counts for #{number}")
        roadmap = f"{done} / {total}" if total else "No sub-issues"
        link = f"https://github.com/clickbytes/AL/issues/{number}"
        rows.append(f"| {name} | {bar(*workflows[number])} | [{roadmap}]({link}) |")
    rows.extend(["", f"Roadmap counts from GitHub Issues · {date} UTC"])
    return "\n".join(rows)


def replace_table(text, block):
    start, stop = section(text, BEGIN, END)
    if CHECKS_BEGIN in text[start:stop] or CHECKS_END in text[start:stop]:
        raise ValueError("The generated table must not contain the workflow checklist")
    newline = "\r\n" if "\r\n" in text else "\n"
    return text[:start] + newline + block.replace("\n", newline) + newline + text[stop:]


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true", help="Update the table in README.md")
    args = parser.parse_args()
    text = README.read_bytes().decode("utf-8")
    block = render(workflow_counts(text), fetch(), datetime.now(timezone.utc).date())
    if args.write:
        updated = replace_table(text, block)
        if updated != text:
            README.write_bytes(updated.encode("utf-8"))
    print(block)


if __name__ == "__main__":
    main()
