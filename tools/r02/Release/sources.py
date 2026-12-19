"""Collect and check the same source closure before and after R02 isolation."""
import hashlib
import os
from pathlib import Path
import stat
from graphlib import CycleError, TopologicalSorter
import xml.etree.ElementTree as ET

from .projects import MODULE_PINS, MODULE_PROJECT, MODULE_REFERENCE, SHARED, owner, selected


IGNORED = ("obj", "bin", ".vs", "__pycache__", ".git")
IMPLICIT = {"directory.build.props", "directory.build.targets", "directory.packages.props",
            "directory.build.rsp", "global.json", "nuget.config"}


def check_path(path):
    info = path.lstat()
    if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise ValueError(f"redirected source path: {path}")


def files(root, tests):
    """Include shared files explicitly so parent build settings cannot silently disappear."""
    for path in SHARED:
        target = root / path
        for parent in target.relative_to(root).parents:
            if parent.parts:
                check_path(root / parent)
        check_path(target)
        yield target
    checked = set()
    for project in selected(tests):
        folder = root / project.path
        if not folder.is_dir():
            raise FileNotFoundError(folder)
        check_path(folder)
        parent = folder.parent
        while parent not in checked:
            if parent != root:
                check_path(parent)
            for path in parent.iterdir():
                if path.name.casefold() in IMPLICIT and path.relative_to(root).as_posix() not in SHARED:
                    raise ValueError(f"unlisted shared build input: {path}")
            checked.add(parent)
            if parent == root:
                break
            parent = parent.parent
        for directory, children, names in os.walk(folder, onerror=raise_walk_error):
            children[:] = [name for name in children if name not in IGNORED]
            for child in children:
                check_path(Path(directory) / child)
            for name in names:
                if name not in IGNORED:
                    path = Path(directory) / name
                    check_path(path)
                    yield path


def raise_walk_error(error):
    raise error


def check_references(root, inputs, tests):
    # R02 uses literal SDK project references. Unsupported indirection requires
    # a deliberate update to isolation rather than pulling from the checkout.
    expected = {p.file for p in selected(tests)} | {MODULE_PROJECT}
    actual = {name for name in inputs if name.casefold().endswith(".csproj")}
    if expected != actual:
        raise ValueError(f"unlisted or missing projects: {sorted(expected ^ actual)}")
    dependencies = TopologicalSorter()
    for name in inputs:
        if not name.casefold().endswith((".csproj", ".props", ".targets")):
            continue
        if name in MODULE_PINS:
            continue  # Verified upstream source, external to AL's project graph.
        file = root / name
        project = owner(name)
        for element in ET.parse(file).iter():
            tag = element.tag.rsplit("}", 1)[-1]
            if tag == "Import":
                raise ValueError(f"untracked MSBuild import in {name}")
            if tag == "Reference" and element.get("HintPath") != "$(CorePath)":
                raise ValueError(f"untracked assembly in {name}")
            if tag not in ("ProjectReference", "Compile", "Content", "EmbeddedResource", "AdditionalFiles", "None"):
                continue
            include = element.get("Include")
            if not include:
                continue
            if tag == "ProjectReference" and include == MODULE_REFERENCE and project and project.id == "AL.Session.Contracts":
                dependencies.add(project.id, "ModuleApps.Abstractions")
                continue
            if name not in expected or any(c in include for c in "$@%*?;") or Path(include).anchor:
                raise ValueError(f"unsupported {tag} in {name}: {include}")
            target = (file.parent / include.replace("\\", "/")).resolve().relative_to(root.resolve()).as_posix()
            dependency = owner(target)
            if target not in inputs or (tag == "ProjectReference" and
                                        (dependency is None or dependency.file != target)):
                raise ValueError(f"missing {tag} in {project.id}: {target}")
            if tag == "ProjectReference":
                dependencies.add(project.id, dependency.id)
            if dependency is None:
                continue  # Explicitly listed shared input.
            if ((project.role != "fixture" and dependency.role == "fixture") or
                    (project.role in ("host", "protocol") and dependency.role == "frontend")):
                raise ValueError(f"invalid role dependency: {project.id} -> {dependency.id}")

    try:
        dependencies.prepare()
    except CycleError as error:
        raise ValueError(f"cyclic project dependency: {' -> '.join(error.args[1])}") from error


def source_inventory(root, digest, tests=False):
    inputs = {path.relative_to(root).as_posix(): digest(path) for path in files(root, tests)}
    if len({name.casefold() for name in inputs}) != len(inputs):
        raise ValueError("ambiguous source names on Windows")
    for name, pin in MODULE_PINS.items():
        data = (root / name).read_bytes().replace(b"\r\n", b"\n")
        if hashlib.sha256(data).hexdigest() != pin:
            raise ValueError(f"expected unmodified ModuleApps 0.3.0 source: {name}")
    check_references(root, inputs, tests)
    return inputs
