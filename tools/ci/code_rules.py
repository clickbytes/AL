"""Check the size of files and types, ownership of desktop services and the project reference graph.

Size and .Shared exceptions in code_rules.json may only become smaller or disappear.
"""
import argparse
from graphlib import CycleError, TopologicalSorter
import json
import os
from pathlib import Path
import posixpath
import re
import sys
import xml.etree.ElementTree as ElementTree

from guide_controls import START, _literal

LIMIT = 600
RECORD = "tools/ci/code_rules.json"
DESKTOP = "src/Apps/AL.Desktop"
DESKTOP_TESTS = ("tests/Unit/Apps/AL.Desktop.Tests", "tests/Integration/Desktop")
# The folders whose code is the desktop: none of them gets a new .Shared service.
DESKTOP_SOURCES = (DESKTOP, "src/Desktop")
# The shared UI of the desktop. Every other project of the desktop is above it.
KIT = "src/Desktop/AL.Desktop.Kit"
# The desktop libraries share controls and the session protocol, keeping window and host ownership in the app.
DESKTOP_LIBRARY_INPUTS = (KIT, "src/Sessions/AL.Session.Contracts")
# Keep feature code independent of window composition and general-purpose service lookup.
WINDOW_TYPES = {"TerminalWindow", "WindowContext", "AppServices"}
BOUNDARY_NAMES = re.compile(
    r"\b(?:" + "|".join(sorted(WINDOW_TYPES)) + r"|IServiceProvider|ServiceLocator"
    r"|Get(?:Required)?Service(?:s)?(?=\s*[<(]))\b")
# The folder of a project and the folders that its project references may point into. Longest folder first wins.
LAYERS = {
    "src/Apps": ("src/Desktop", "src/Features", "src/Modules", "src/Sessions", "src/Terminal"),
    DESKTOP: ("src/Desktop", "src/Features", "src/Modules", "src/Sessions/AL.Session.Contracts",
              "src/Sessions/AL.Session.Client"),
    "src/Apps/AL.SessionHost": ("src/Features", "src/Modules", "src/Sessions", "src/Terminal"),
    "src/Desktop": DESKTOP_LIBRARY_INPUTS,
    KIT: ("src/Features/AL.FailureLog", "src/Sessions/AL.Session.Contracts"),
    "src/Desktop/AL.Desktop.Terminal": (*DESKTOP_LIBRARY_INPUTS, "src/Features/AL.Commands"),
    "src/Desktop/AL.Desktop.Tools": DESKTOP_LIBRARY_INPUTS,
    "src/Desktop/AL.Desktop.Agents": DESKTOP_LIBRARY_INPUTS,
    "src/Desktop/AL.Desktop.Assistant": (*DESKTOP_LIBRARY_INPUTS, "src/Features/AL.Memory"),
    "src/Desktop/AL.Desktop.Settings": (*DESKTOP_LIBRARY_INPUTS, "src/Features/AL.Discovery"),
    "src/Desktop/AL.Desktop.Voice": DESKTOP_LIBRARY_INPUTS,
    "src/Desktop/AL.Desktop.Workspace": (*DESKTOP_LIBRARY_INPUTS, "src/Features/AL.Workspaces", "src/Features/AL.Agents"),
    "src/Desktop/AL.Desktop.Resources": DESKTOP_LIBRARY_INPUTS,
    "src/Features": (),
    "src/Modules": (),
    "src/Sessions": ("src/Sessions",),
    "src/Terminal": ("src/Sessions",),
    "tests": ("src", "tests"),
    "tools": ("src/Features", "src/Modules", "src/Sessions", "src/Terminal"),
    "spikes": (),
}
SKIPPED_FOLDERS = {"bin", "obj", "artifacts", "node_modules"}
GENERATED = (".g.cs", ".g.i.cs", ".designer.cs", ".generated.cs")
SIZES = ("files", "types")
NAMES = ("shared", "users")
# What can open or end a scope, plus the static member that the rule forbids.
TOKEN = re.compile(
    r"\bnamespace\s+(?P<namespace>[\w.]+)"
    r"|(?P<partial>\bpartial\s+)?\b(?:class|struct|interface|enum|record(?:\s+(?:class|struct))?)\s+"
    r"(?!(?:where|is|in)\b)(?P<type>\w+)(?P<generic>\s*<[^<>(){};]*>)?"
    r"|(?P<shared>\bstatic\b[^;={}()]*?\bShared\s*(?=[{;=]))"
    r"|(?P<sign>[{};])")


def bare(code):
    """Return the code without comments and literals. The code in the holes of interpolated strings stays."""
    pieces, position = [], 0
    while found := START.search(code, position):
        pieces.append(code[position:found.start()])
        if found["quotes"] is None:
            position = found.end()
            pieces.append(" ")
        else:
            _, holes, position = _literal(code, found)
            pieces.append(' "" ')
            pieces.extend(bare(hole) + " " for hole in holes)
    pieces.append(code[position:])
    return "".join(pieces)


def outline(code):
    """Return the partial types outside other types, and the names of the types with a static member Shared.

    `code` has no comments and literals.
    """
    partials, shared = set(), set()
    # Each open brace is a namespace, a type or anything else. Types are only looked for in the first two.
    scopes, pending, file_namespace = [], None, ""
    for token in TOKEN.finditer(code):
        declares = all(kind != "block" for kind, _ in scopes)
        if token["namespace"]:
            pending = ("namespace", token["namespace"])
        elif token["type"] and declares:
            pending = ("type", token["type"])
            if token["partial"] and all(kind == "namespace" for kind, _ in scopes):
                names = [file_namespace, *(name for _, name in scopes)]
                arity = f"`{token['generic'].count(',') + 1}" if token["generic"] else ""
                partials.add(".".join(filter(None, [*names, token["type"] + arity])))
        elif token["shared"]:
            shared.update([name for kind, name in scopes if kind == "type"][-1:])
        elif token["sign"] == "{":
            scopes.append(pending or ("block", ""))
            pending = None
        elif token["sign"] == "}":
            if scopes:
                scopes.pop()
            pending = None
        elif token["sign"] == ";":
            if pending and pending[0] == "namespace":
                file_namespace = pending[1]
            pending = None
    return partials, shared


def under(path, folder):
    return path == folder or path.startswith(folder + "/")


def walk(root, top, suffix):
    """Yield the repository paths of the files under `top`, without build output and submodules."""
    for folder, folders, files in os.walk(Path(root) / top):
        folders[:] = sorted(name for name in folders if name.lower() not in SKIPPED_FOLDERS
                            and not os.path.exists(os.path.join(folder, name, ".git")))
        for name in sorted(files):
            if name.lower().endswith(suffix):
                yield Path(folder, name).relative_to(root).as_posix()


def project_files(root):
    return [path for top in sorted({layer.split("/")[0] for layer in LAYERS}) for path in walk(root, top, ".csproj")]


def physical_lines(data):
    return data.count(b"\n") + (1 if data and not data.endswith(b"\n") else 0)


def project_of(path, folders):
    """Return the folder of the project that compiles a file, so that equal type names stay apart."""
    folder = posixpath.dirname(path)
    while folder and folder not in folders:
        folder = posixpath.dirname(folder)
    return folder or posixpath.dirname(path)


def measure(root):
    """Measure files, partial types, desktop service use and feature dependencies."""
    folders = {posixpath.dirname(path) for path in project_files(root)}
    files, parts, desktop, shared, ownership = {}, {}, {}, {}, {}
    for path in [*walk(root, "src", ".cs"), *walk(root, "tests", ".cs")]:
        data = (Path(root) / path).read_bytes()
        if path.lower().endswith(GENERATED) or b"<auto-generated" in data[:1000]:
            continue
        files[path] = physical_lines(data)
        inside = any(under(path, folder) for folder in DESKTOP_SOURCES)
        # Reading the structure costs time, and only these words can matter.
        check_names = (inside or under(path, "src/Features")) and any(
            word in data for word in (b"TerminalWindow", b"WindowContext", b"Service"))
        if not check_names and b"partial" not in data and not (inside and b"Shared" in data):
            continue
        code = bare(data.decode("utf-8-sig", "replace"))
        if check_names:
            names = set(BOUNDARY_NAMES.findall(code))
            if under(path, f"{DESKTOP}/Composition") or path == f"{DESKTOP}/Program.cs":
                names -= WINDOW_TYPES
            elif under(path, f"{DESKTOP}/Diagnostics"):
                names.discard("TerminalWindow")
            if names:
                ownership[path] = sorted(names)
        partials, owners = outline(code)
        for name in partials:
            parts.setdefault(f"{project_of(path, folders)}:{name}", []).append(path)
        if inside:
            desktop[path] = code
            shared.update({owner: path for owner in owners})
    uses = re.compile(r"\b(?:%s)\s*\.\s*Shared\b" % "|".join(map(re.escape, sorted(shared)))) if shared else None
    return {
        "files": files,
        "ownership": ownership,
        # A type in one file is covered by the rule for files.
        "types": {name: sum(files[path] for path in paths) for name, paths in parts.items() if len(paths) > 1},
        "parts": {name: len(paths) for name, paths in parts.items()},
        "shared": shared,
        "users": {path: sorted(set(uses.findall(code))) for path, code in desktop.items()
                  if uses and uses.search(code)},
    }


def size_problems(section, found, record):
    sizes, recorded_sizes = found[section], record[section]
    for name in sorted(sizes.keys() | recorded_sizes.keys()):
        now, recorded = sizes.get(name, 0), recorded_sizes.get(name)
        if recorded == now and now > LIMIT or recorded is None and now <= LIMIT:
            continue
        what = f"{name}: {now} lines"
        if section == "types" and name in sizes:
            what += f" in {found['parts'][name]} files"
        what += f", limit {LIMIT}" + ("" if recorded is None else f", recorded {recorded}")
        place = f'"{section}" of {RECORD}'
        line = f'"{name}": {now},'
        if recorded is None:
            yield f"{what}. Split it. Only a reviewed exception adds this line to {place}: {line}"
        elif now <= LIMIT:
            yield f'{what}. Remove this line from {place}, or run with --update: "{name}": {recorded},'
        elif now < recorded:
            yield f"{what}. It shrank: write this line in {place}, or run with --update: {line}"
        else:
            yield (f"{what}. Move code out until it has at most {recorded}. Only a reviewed exception writes this "
                   f"line in {place}: {line}")


def shared_problems(found, record):
    for name in sorted(set(found["shared"]) - set(record["shared"])):
        yield (f"{found['shared'][name]}: {name} has a new static member Shared, and none may be added. Pass the "
               f'service in the constructor. Only a reviewed exception adds this line to "shared" of {RECORD}: '
               f'"{name}",')
    for name in sorted(set(record["shared"]) - set(found["shared"])):
        yield f'{name}: has no static member Shared now. Remove this line from "shared" of {RECORD}: "{name}",'
    for path in sorted(set(found["users"]) - set(record["users"])):
        yield (f"{path}: uses {', '.join(found['users'][path])}, and no new file may. Pass the service in the "
               f'constructor. Only a reviewed exception adds this line to "users" of {RECORD}: "{path}",')
    for path in sorted(set(record["users"]) - set(found["users"])):
        yield f'{path}: uses no .Shared service now. Remove this line from "users" of {RECORD}: "{path}",'


def ownership_problems(found):
    for path, names in sorted(found["ownership"].items()):
        yield (f"{path}: uses {', '.join(names)}. Pass the specific contracts the feature needs. "
               "Keep window and service wiring in Composition.")


def references(root, project):
    """Yield the projects of this repository that a project file references."""
    for item in ElementTree.parse(Path(root) / project).iter("ProjectReference"):
        for item_path in item.get("Include", "").split(";"):
            include = item_path.strip().replace("\\", "/")
            if not include or include.startswith("$(ModuleAppsRoot)/"):
                continue
            include = include.removeprefix("$(MSBuildThisFileDirectory)")
            yield posixpath.normpath(posixpath.join(posixpath.dirname(project), include))


def reference_problems(root):
    # The Windows filesystem treats case variants as the same project.
    projects = {path.casefold(): path for path in project_files(root)}
    graph = {}
    for project in projects.values():
        graph[project] = [projects.get(path.casefold(), path) for path in references(root, project)]
        layers = sorted((layer for layer in LAYERS if under(project, layer)), key=len, reverse=True)
        if not layers:
            yield f"{project}: is in no layer. Add its folder to LAYERS in tools/ci/code_rules.py."
            continue
        for target in graph[project]:
            if "$(" in target:
                yield f"{project}: references {target}. Use a repository-relative path so the layer can be checked."
            elif under(target, DESKTOP) and not any(under(project, tests) for tests in (DESKTOP, *DESKTOP_TESTS)):
                yield f"{project}: references {target}. Only the tests of the desktop may. Remove the reference."
            elif under(project, KIT) and (under(target, "src/Desktop") or under(target, "src/Apps")):
                yield (f"{project}: references {target}. The kit may reference no other project of src/Desktop or "
                       "src/Apps. Remove the reference or move the shared code into the kit.")
            elif not any(under(target, folder) for folder in LAYERS[layers[0]]):
                allowed = ", ".join(LAYERS[layers[0]]) or "no project"
                yield (f"{project}: references {target}. A project in {layers[0]} may reference {allowed}. Remove "
                       "the reference or move the shared code down.")


    try:
        TopologicalSorter(graph).prepare()
    except CycleError as cycle:
        yield "Project reference cycle: " + " -> ".join(cycle.args[1])


def problems(root, found, record):
    return [*size_problems("files", found, record), *size_problems("types", found, record),
            *shared_problems(found, record), *ownership_problems(found), *reference_problems(root)]


def lowered(found, record):
    """Return the record with smaller numbers and fewer entries. Nothing is raised or added."""
    result = {section: {name: min(size, found[section][name]) for name, size in record[section].items()
                        if found[section].get(name, 0) > LIMIT} for section in SIZES}
    result.update({section: [name for name in record[section] if name in found[section]] for section in NAMES})
    return result


def load(path):
    record = json.loads(path.read_text(encoding="utf-8-sig")) if path.is_file() else {}
    return {**{section: record.get(section, {}) for section in SIZES},
            **{section: record.get(section, []) for section in NAMES}}


def save(path, record):
    ordered = {section: dict(sorted(record[section].items())) for section in SIZES}
    ordered.update({section: sorted(record[section]) for section in NAMES})
    path.write_text(json.dumps(ordered, indent=2) + "\n", encoding="utf-8", newline="\n")


def main(arguments=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("--update", action="store_true", help="lower the numbers and remove entries of " + RECORD)
    options = parser.parse_args(arguments)
    found, record = measure(options.source), load(options.source / RECORD)
    if not found["files"]:
        print(f"No source file found under {options.source}.", file=sys.stderr)
        return 1
    if options.update and (options.source / RECORD).is_file():
        record = lowered(found, record)
        save(options.source / RECORD, record)
    broken = problems(options.source, found, record)
    for line in broken:
        print(line)
    print(f"Code rules: {len(broken)} to fix, listed above." if broken else
          f"Code rules hold for {len(found['files'])} files. Exceptions: {len(record['files'])} files, "
          f"{len(record['types'])} types, {len(record['shared'])} .Shared services in {len(record['users'])} files.")
    return 1 if broken else 0


if __name__ == "__main__":
    sys.exit(main())
