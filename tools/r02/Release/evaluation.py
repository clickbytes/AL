"""Audit the evaluated R02 graph in the checkout and in its isolated copy."""
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import os
from pathlib import Path
import subprocess

from .build_contract import RID, VERSION, properties
from .projects import GUI, HOST, MODULE_PROJECT, owner, selected


ITEMS = ("Compile", "Content", "EmbeddedResource", "AdditionalFiles", "ProjectReference", "Analyzer",
         "PackageReference", "PackageVersion", "None", "Reference", "ResolvedFileToPublish")
PROPERTIES = ("Configuration", "RuntimeIdentifier", "TargetFramework", "PublishAot", "DefineConstants",
              "TreatWarningsAsErrors", "IlcTreatWarningsAsErrors", "AssemblyName", "MSBuildAllProjects")


def evaluate(project, root, inputs, core, configuration, work):
    # Use a fresh intermediate directory on both sides. Local obj/ may contain
    # restore results from a different RID or a developer's previous build.
    targets = "ResolvePackageAssets" + (";IncludeNativeNotices" if project.id == GUI else "")
    args = ["dotnet", "msbuild", project.file, "-nologo", "-verbosity:quiet", "-restore",
            "-target:" + targets, "-m:1", "-nr:false",
            *([] if project.id in (GUI, HOST) else ["-p:RestoreLockedMode=true"]),
            f"-p:Configuration={configuration}", f"-p:RuntimeIdentifier={RID}",
            f"-p:ArtifactsPath={work}", *properties(project.id, VERSION, core),
            "-getResultOutputFile:" + str(work / "evaluation.json"),
            "-getProperty:" + ",".join(PROPERTIES), "-getItem:" + ",".join(ITEMS)]
    work.mkdir(parents=True, exist_ok=True)
    result = subprocess.run(args, cwd=root, env=dict(os.environ, AVALONIA_TELEMETRY_OPTOUT="1"),
                            capture_output=True, timeout=180)
    if result.returncode:
        raise ValueError(f"{project.id} evaluation failed: " +
                         (result.stdout + result.stderr).decode("utf-8", "replace")[-2000:])
    document = json.loads((work / "evaluation.json").read_bytes().decode("utf-8-sig"))
    values = document["Properties"]
    data = {key: values[key] for key in PROPERTIES if key != "MSBuildAllProjects"}

    # Compare restored package identities, hashes and resolved asset lists. Absolute
    # paths in NuGet's project/restore section differ between the two roots.
    assets = json.loads((work / "obj" / project.id / "project.assets.json").read_bytes())
    data["Restored"] = {name: pin.get("sha512", "") for name, pin in assets["libraries"].items()}
    package_dirs = [Path(path).resolve() for path in assets["packageFolders"]]
    data["Targets"] = hashlib.sha256(json.dumps(assets["targets"], sort_keys=True).encode()).hexdigest()

    def relative(path, kind):
        target = Path(path).resolve()
        if target.is_relative_to(work):
            if kind not in ("Import", "Compile", "None", "Analyzer", "AdditionalFiles"):
                raise ValueError(f"{project.id} has an unexpected generated {kind}: {target}")
            return "<intermediate>/" + target.relative_to(work).as_posix()
        for folder in package_dirs:
            if target.is_relative_to(folder):
                name = target.relative_to(folder).as_posix()
                if kind == "ResolvedFileToPublish" and not target.is_file():
                    raise ValueError(f"missing published package file: {name}")
                return "<package>/" + name
        if not target.is_relative_to(root):
            if kind not in ("Analyzer", "Import"):
                raise ValueError(f"{project.id} has external {kind}: {target}")
            # External SDK and package files must resolve to the same location.
            return target.as_posix()
        name = target.relative_to(root).as_posix()
        if name not in inputs:
            raise ValueError(f"{project.id} uses an unlisted {kind}: {name}")
        if name == MODULE_PROJECT and kind == "ProjectReference" and project.id == "AL.Session.Contracts":
            return name
        dependency = owner(name)
        if kind == "ProjectReference" and (dependency is None or dependency.file != name):
            raise ValueError(f"{project.id} references an unknown project: {name}")
        if dependency is not None and (
                project.role != "fixture" and dependency.role == "fixture" or
                project.role in ("host", "protocol") and dependency.role == "frontend"):
            raise ValueError(f"invalid evaluated dependency: {project.id} -> {dependency.id}")
        return name

    imports = values.get("MSBuildAllProjects", "").split(";")
    # MSBuildAllProjects may mention only the most recently written NuGet
    # import. Both generated files participate in the build regardless of mtimes.
    generated = work / "obj" / project.id
    nuget = {generated / f"{project.id}.csproj.nuget.g.{suffix}" for suffix in ("props", "targets")}
    data["NuGetImports"] = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in nuget}
    data["Imports"] = sorted(relative(path, "Import") for path in imports
                             if path and Path(path).is_absolute() and Path(path) not in nuget)
    for kind in ITEMS:
        rows = document["Items"].get(kind, [])
        if kind in ("PackageReference", "PackageVersion"):
            data[kind] = sorted((row["Identity"], row.get("Version", "")) for row in rows)
        elif kind == "Reference":
            data[kind] = sorted((row["Identity"], "<core>" if row.get("HintPath") == str(core)
                                 else row.get("HintPath", "")) for row in rows)
        else:
            if kind == "None":
                rows = [r for r in rows if r.get("CopyToOutputDirectory") or r.get("CopyToPublishDirectory")]
            data[kind] = sorted((relative(row["FullPath"], kind), row.get("Link", ""),
                                 row.get("RelativePath", ""), row.get("CopyToPublishDirectory", ""),
                                 row.get("CopyToOutputDirectory", "")) for row in rows)
    return data


def compare_evaluations(checkout, source, inputs, core, debug, tests):
    configuration = "Debug" if debug else "Release"
    work = source.parent / "evaluation"
    print(f"Checking evaluated {configuration} project inputs before and after isolation...", flush=True)

    def compare(project):
        before = evaluate(project, checkout.resolve(), inputs, core, configuration, work / project.id / "checkout")
        after = evaluate(project, source.resolve(), inputs, core, configuration, work / project.id / "copy")
        changed = [key for key in before if before[key] != after[key]]
        if changed:
            raise ValueError(f"isolated {project.id} differs in {', '.join(changed)}")
        return project.id, after

    with ThreadPoolExecutor(max_workers=3) as pool:
        return dict(pool.map(compare, selected(tests)))
