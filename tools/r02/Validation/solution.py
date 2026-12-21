"""Check solution boundaries before accepting a new publication."""
from graphlib import TopologicalSorter
import xml.etree.ElementTree as ET

from Release.projects import PROJECTS, canonical


def validate_architecture_dependency(root, source, target, name, dependency):
    if source.is_relative_to(root / "src/Features") and target.is_relative_to(root / "src/Sessions"):
        raise ValueError(f"invalid architecture dependency: {name} -> {dependency}")
    if name == "AL.Desktop" and dependency == "AL.Session.Transport":
        raise ValueError(f"invalid architecture dependency: {name} -> {dependency}")


def verify_solution(root):
    root = root.resolve()
    projects = {}
    ids = set()
    for element in ET.parse(root / "AL.slnx").iter("Project"):
        relative = element.attrib["Path"].replace("\\", "/")
        canonical(relative)
        path = (root / relative).resolve(strict=True)
        if (path.suffix != ".csproj" or path.stem.casefold() in ids or
                path.relative_to(root).parts[0] not in ("src", "tests")):
            raise ValueError(f"invalid or ambiguous solution project: {relative}")
        ids.add(path.stem.casefold())
        projects[path] = path.stem
    for project in PROJECTS.values():
        if projects.get(root / project.file) != project.id:
            raise ValueError(f"publication map differs from solution: {project.id}")

    graph = TopologicalSorter()
    for path, name in projects.items():
        graph.add(name)
        production = path.is_relative_to(root / "src")
        for item in ET.parse(path).iter():
            tag = item.tag.rsplit("}", 1)[-1]
            include = item.get("Include", "").replace("\\", "/")
            if tag == "PackageReference" and production and item.get("Version") is not None:
                raise ValueError(f"{name} bypasses central package versions: {include}")
            if tag not in ("ProjectReference", "Compile") or not include:
                continue
            if name in ("AL.Contracts", "AL.Session.Contracts") and tag == "ProjectReference" and include == (
                    "$(ModuleAppsRoot)/platform/Abstractions/Abstractions.csproj"):
                continue
            target = (path.parent / include).resolve(strict=True)
            if not target.is_relative_to(root) or (production and not target.is_relative_to(root / "src")):
                raise ValueError(f"invalid source dependency: {name} -> {include}")
            if tag == "Compile":
                if production and not target.is_relative_to(path.parent):
                    raise ValueError(f"{name} compiles a different project's source: {include}")
                continue
            if target not in projects:
                raise ValueError(f"{name} references an unlisted project: {include}")
            dependency = projects[target]
            validate_architecture_dependency(root, path, target, name, dependency)
            if production and (dependency in ("AL.Desktop", "AL.SessionHost") or
                               name in ("AL.Modules.Core", "AL.Session.Contracts", "AL.Contracts")):
                raise ValueError(f"invalid architecture dependency: {name} -> {dependency}")
            graph.add(name, dependency)
    graph.prepare()  # raises CycleError with the dependency chain
