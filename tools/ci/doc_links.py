"""Check that every relative link and image in a tracked Markdown file points to a tracked file."""
import argparse
from pathlib import Path
import posixpath
import re
import sys
from urllib.parse import unquote

import commands

# Inputs of tools, which are not edited.
SKIPPED = ("docs/evidence/", "START.MD")
TARGET = r"(<[^<>]*>|(?:[^()\s]|\((?:[^()\s]|\([^()\s]*\))*\))+)"
INLINE = re.compile(r"\]\(\s*" + TARGET + r"""(?:\s+(?:"[^"]*"|'[^']*'|\([^()]*\)))?\s*\)""")
REFERENCE = re.compile(r"^ {0,3}\[(?!\^)[^\]]+\]:\s*(<[^<>]*>|\S+)")
FENCE = re.compile(r"^\s*(?:>\s*)*(`{3,}|~{3,})(.*)$")
CODE = re.compile(r"(`+)(?:(?!\1).)+\1")
SCHEME = re.compile(r"^(?:[A-Za-z][A-Za-z0-9+.-]+:|//)")


def links(text):
    """Yield (line number, target) outside fenced and inline code."""
    fence = ""
    for number, line in enumerate(text.splitlines(), 1):
        found = FENCE.match(line)
        if fence:
            if found and found[1].startswith(fence) and not found[2].strip():
                fence = ""
            continue
        if found and not (found[1][0] == "`" and "`" in found[2]):
            fence = found[1]
            continue
        line = CODE.sub("`", line)
        reference = REFERENCE.match(line)
        for target in ([reference[1]] if reference else INLINE.findall(line)):
            yield number, target.strip("<>")


def resolve(document, target):
    """Return the repository path a relative link means, or None for a URL or a pure anchor."""
    if SCHEME.match(target):
        return None
    path = unquote(target.split("#", 1)[0].split("?", 1)[0])
    if not path:
        return None
    base = "" if path.startswith("/") else posixpath.dirname(document)
    return posixpath.normpath(posixpath.join(base, path.lstrip("/")))


def broken(documents, tracked, submodules):
    """`documents` maps a path to its text. Return `file:line: target` for each link that leads nowhere."""
    existing = set(tracked) | {"."}
    for path in tracked:
        while path := posixpath.dirname(path):
            existing.add(path)
    found = []
    for document, text in sorted(documents.items()):
        if document.startswith(SKIPPED[0]) or document == SKIPPED[1]:
            continue
        for number, target in links(text):
            path = resolve(document, target)
            if path is None or path in existing:
                continue
            if any(path == module or path.startswith(module + "/") for module in submodules):
                continue
            found.append(f"{document}:{number}: {target}")
    return found


def index(source, run=commands.run):
    """Return the tracked files and the submodules of a checkout."""
    done = commands.git(run, source, "ls-files", "-s", "-z")
    if done.code:
        raise RuntimeError(done.error.strip())
    tracked, submodules = [], []
    for entry in filter(None, done.output.split("\0")):
        information, path = entry.split("\t", 1)
        (submodules if information.startswith("160000 ") else tracked).append(path)
    return tracked, submodules


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    source = parser.parse_args().source
    tracked, submodules = index(source)
    documents = {path: (source / path).read_text(encoding="utf-8-sig", errors="replace")
                 for path in tracked if path.lower().endswith(".md")}
    found = broken(documents, tracked, submodules)
    for line in found:
        print(line)
    print(f"{len(documents)} documents, {len(found)} broken links")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
