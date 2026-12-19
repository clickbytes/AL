"""One map for the physical source tree and stable runtime project identities."""
from dataclasses import dataclass
import json
from pathlib import Path, PureWindowsPath
import re


MAP = Path(__file__).with_name("projects.json")
HOST = "AL.SessionHost"
GUI = "AL.Desktop"
PROBE = "AL.SessionProbe"
FIXTURE = "TerminalFixture"
EXTERNAL = "ExternalWorkerFixture"


@dataclass(frozen=True)
class Project:
    id: str
    role: str
    path: str

    @property
    def file(self):
        return f"{self.path}/{self.id}.csproj"


RESERVED = re.compile(r"(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³])", re.I)


def canonical(path):
    p = PureWindowsPath(path)
    if (p.anchor or not p.parts or ".." in p.parts or p.as_posix() != path or
            any(RESERVED.fullmatch(part.partition(".")[0].rstrip()) for part in p.parts) or
            any(ord(c) < 32 for c in path) or
            any(part.endswith((".", " ")) or re.search(r'[<>:"|?*]', part) for part in p.parts)):
        raise ValueError(f"invalid publication path: {path}")
    return p


MODULE_PROJECT = "artifacts/dsModuleApps/platform/Abstractions/Abstractions.csproj"
MODULE_REFERENCE = "$(ModuleAppsRoot)/platform/Abstractions/Abstractions.csproj"


def read_map(content):
    data = json.loads(content)
    projects, roots, ids = {}, set(), set()
    for row in data["projects"]:
        project = Project(**row)
        if (not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]*", project.id)
                or project.id.casefold() in ids or project.role not in {"host", "protocol", "frontend", "fixture"}):
            raise ValueError(f"invalid project identity or role: {project}")
        canonical(project.file)
        folder = canonical(project.path)
        expected = "tests" if project.role == "fixture" else "src"
        if (folder.parts[0] != expected or len(folder.parts) < 2 or
                any(folder.is_relative_to(root) or root.is_relative_to(folder) for root in roots)):
            raise ValueError(f"invalid or overlapping project root: {folder}")
        projects[project.id] = project
        ids.add(project.id.casefold())
        roots.add(folder)
    for name, role in ((HOST, "host"), (GUI, "frontend"), ("AL.Session.Client", "protocol"),
                       (PROBE, "fixture"), (FIXTURE, "fixture"), (EXTERNAL, "fixture")):
        if name not in projects or projects[name].role != role:
            raise ValueError(f"missing or incorrect role for {name}")
    shared = (*data["sharedInputs"], *data["moduleApps"]["pins"])
    for path in shared:
        location = canonical(path)
        if any(location.is_relative_to(root) or root.is_relative_to(location) for root in roots):
            raise ValueError(f"overlapping shared input: {path}")
        roots.add(location)
    return projects, shared


MAP_CONTENT = MAP.read_bytes()
PROJECTS, SHARED = read_map(MAP_CONTENT)
MODULE_PINS = json.loads(MAP_CONTENT)["moduleApps"]["pins"]


def selected(tests):
    return [project for project in PROJECTS.values() if tests or project.role != "fixture"]


def source_directories(tests):
    return [project.path for project in selected(tests)]


def owner(path):
    return next((project for project in PROJECTS.values() if path.startswith(project.path + "/")), None)


def production_inputs(inputs):
    result = {}
    for path, digest in inputs.items():
        canonical(path)
        project = owner(path)
        if project is None or project.role != "fixture":
            result[path] = digest
    return result


def runtime_inputs(inputs):
    # Only known front-end projects and fixtures are outside the compatibility boundary.
    backend = {}
    found_host = False
    for name, pin in inputs.items():
        canonical(name)
        project = owner(name)
        if project is None:
            backend["shared/" + name] = pin
        elif project.role in ("host", "protocol"):
            found_host |= project.id == HOST
            backend["project/" + project.id + name[len(project.path):]] = pin
    if not found_host:
        raise ValueError("missing host inputs")
    return backend
