"""Check that every bold phrase of the guides is a text of the desktop source, so the guides name real controls."""
import argparse
from pathlib import Path
import re
import sys

from doc_links import CODE, FENCE

GUIDES = ("docs/guides/workspace.md", "docs/guides/desktop-reference.md")
SOURCES = ("src/Apps/AL.Desktop", "src/Desktop")
# Bold phrases that are not names of controls. An entry that no guide uses is reported.
# The right dock puts this one together from the titles of two tools (WorkspaceToolDock.SplitCaption).
ALLOWED = frozenset({"Show AL above Problems"})
BOLD = re.compile(r"\*\*(.+?)\*\*")
START = re.compile(r'//[^\n]*|/\*.*?\*/|\'(?:\\.|[^\'\\\n])+\'|(?P<prefix>[$@]*)(?P<quotes>"{3,}|")', re.DOTALL)
JOINED = re.compile(r"\s*\+\s*")


def literals(code):
    """Yield the text of every string literal, with "…" + "…" as one text and the holes of $"…" as {}."""
    position, text = 0, None
    while found := START.search(code, position):
        if found["quotes"] is None:
            position = found.end()
            continue
        between = code[position:found.start()]
        parts, nested, position = _literal(code, found)
        if text is not None and JOINED.fullmatch(between):
            text += parts
        else:
            if text is not None:
                yield text
            text = parts
        for inner in nested:
            yield from literals(inner)
    if text is not None:
        yield text


def _literal(code, start):
    """Return the text of one literal, the code of its holes and where it ends."""
    prefix, quotes = start["prefix"], start["quotes"]
    raw, verbatim = len(quotes) > 2, "@" in prefix
    opening = "{" * max(1, prefix.count("$")) if "$" in prefix else None
    position, text, holes = start.end(), [], []
    while position < len(code):
        if code.startswith(quotes, position):
            if verbatim and code.startswith('""', position):
                text.append('"')
                position += 2
                continue
            return "".join(text), holes, position + len(quotes)
        if opening and code.startswith(opening, position):
            if not raw and code.startswith("{{", position):
                text.append("{")
                position += 2
                continue
            end = _hole(code, position + len(opening))
            holes.append(code[position + len(opening):end])
            text.append("{}")
            position = end + len(opening)
            continue
        if not raw and not verbatim and code[position] == "\\":
            escape = re.compile(r"\\u([0-9A-Fa-f]{4})").match(code, position)
            text.append(chr(int(escape[1], 16)) if escape else code[position + 1:position + 2])
            position = escape.end() if escape else position + 2
            continue
        text.append(code[position])
        position += 1
    return "".join(text), holes, position


def _hole(code, position):
    """Return where the expression in a hole ends."""
    depth = 0
    while position < len(code):
        found = START.match(code, position)
        if found and found["quotes"] is None:
            position = found.end()
        elif found:
            position = _literal(code, found)[2]
        elif code[position] == "}" and depth == 0:
            return position
        else:
            depth += {"{": 1, "}": -1}.get(code[position], 0)
            position += 1
    return position


def phrases(text):
    """Yield (line number, phrase) for each bold phrase outside code. "Settings → Keyboard" is two phrases."""
    fence = ""
    for number, line in enumerate(text.splitlines(), 1):
        found = FENCE.match(line)
        if fence:
            if found and found[1].startswith(fence) and not found[2].strip():
                fence = ""
            continue
        if found:
            fence = found[1]
            continue
        for bold in BOLD.findall(CODE.sub("`", line)):
            for phrase in bold.split("→"):
                yield number, phrase.strip().rstrip(".:,")


def missing(guides, texts, allowed=ALLOWED):
    """`guides` maps a path to its text. Return a line for each phrase without a text, and each unused exception."""
    joined = "\n".join(texts)
    found, used = [], set()
    for guide, text in guides.items():
        for number, phrase in phrases(text):
            if phrase in allowed:
                used.add(phrase)
            elif phrase not in joined:
                found.append(f"{guide}:{number}: {phrase}")
    return found + [f"unused exception: {phrase}" for phrase in sorted(allowed - used)]


def main():
    # The console of CI cannot write every character of a guide.
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    source = parser.parse_args().source
    files = sorted(path for folder in SOURCES for path in (source / folder).rglob("*.cs"))
    texts = [text for path in files
             if not {"bin", "obj", "Diagnostics"} & set(path.relative_to(source).parts)
             for text in literals(path.read_text(encoding="utf-8-sig"))]
    if not texts:
        print(f"No text found under {' or '.join(SOURCES)}.", file=sys.stderr)
        return 1
    found = missing({guide: (source / guide).read_text(encoding="utf-8-sig") for guide in GUIDES}, texts)
    for line in found:
        print(line)
    print(f"{len(found)} phrases of the guides are not in the interface." if found else "The guides name real controls.")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
