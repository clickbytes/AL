"""Map verified host inputs to a runtime generation without including Desktop-only changes."""
import hashlib
import json
import xml.etree.ElementTree as ET

from publish import CORE, require
from Release.projects import MODULE_REFERENCE, PROJECTS, runtime_inputs

HOST = "AL.SessionHost.exe"
DESKTOP = "AL.Desktop.exe"
FORMAT = "al-session-runtime-v2"


def logical_project_inputs(source, inputs):
    """Keep package, property and target changes significant across folder moves."""
    roots = {(source / project.file).resolve(): project for project in PROJECTS.values()}
    normalized = inputs.copy()
    for path, project in roots.items():
        if project.role not in ("host", "protocol"):
            continue
        data = path.read_bytes()
        require(hashlib.sha256(data).hexdigest() == inputs.get(project.file), "different project: " + project.id)
        document = ET.fromstring(data)
        for item in document.iter("ProjectReference"):
            include = item.attrib["Include"]
            if include == MODULE_REFERENCE and project.id == "AL.Session.Contracts":
                continue
            target = roots.get((path.parent / include.replace("\\", "/")).resolve())
            require(target is not None and target.role in ("host", "protocol"), "unknown backend reference")
            item.set("Include", "project/" + target.id)
        normalized[project.file] = hashlib.sha256(ET.tostring(document)).hexdigest()
    return normalized


def fingerprint(inputs, manifest, build):
    # AOT outputs can vary by stage. Keep the original host if its source closure,
    # client protocol and shared native dependencies are unchanged.
    backend = runtime_inputs(inputs)
    shared = {k: v for k, v in manifest.items()
              if k not in (HOST, DESKTOP, "session.images") and not k.startswith("licenses/")}
    require({"x64/OpenConsole.exe", "conpty.dll"} <= shared.keys(), "missing runtime files")
    # The release cache verifies the entire publisher. For builds with an explicit
    # compiler contract, unrelated launcher or diagnostic edits may reuse a host.
    cache_only = {"projectMap"}
    if build.get("hostBuild"):
        cache_only.add("publisher")
    compatibility = {k: v for k, v in build.items() if k not in cache_only}
    material = json.dumps([FORMAT, CORE, backend, shared, compatibility], sort_keys=True).encode()
    return hashlib.sha256(material).hexdigest(), shared
