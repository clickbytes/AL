"""R02 source boundaries, project references and runtime compatibility."""
from dataclasses import replace
import hashlib
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import publish
from Installation.host_fingerprint import DESKTOP, HOST, fingerprint, logical_project_inputs
from Release import build_contract, projects, sources


class ProjectMapChecks(unittest.TestCase):
    def test_windows_paths(self):
        for name in ("src/../../x", "src/a/../x", "src/./x", "src//x", "C:/src/x",
                     "//server/share/src/x", "src\\x", "src/name.", "src/name /x",
                     "src/file:stream", "src/NUL", "src/con.cs", "src/AuX/x",
                     "src/PRN.props", "src/COM1.cs", "src/Lpt9/x", "src/LPT².cs",
                     "src/CONOUT$.cs", "src/NUL .cs", "src/control\x01.cs"):
            with self.subTest(path=name), self.assertRaises(ValueError):
                projects.canonical(name)
        name = "src/COM10/Console.cs"
        self.assertEqual(projects.canonical(name).as_posix(), name)

    def test_invalid_inputs_cannot_hide_behind_frontend_exclusion(self):
        host = projects.PROJECTS[projects.HOST]
        desktop = projects.PROJECTS[projects.GUI]
        for suffix in ("../../x", "NUL.cs"):
            inputs = {host.file: "host", f"{desktop.path}/{suffix}": "bad"}
            for select in (projects.runtime_inputs, projects.production_inputs):
                with self.subTest(suffix=suffix, selection=select.__name__), self.assertRaises(ValueError):
                    select(inputs)
        with self.assertRaises(ValueError):
            projects.runtime_inputs({desktop.file: "frontend"})

    def test_ambiguous_or_invalid_map(self):
        host = projects.PROJECTS[projects.HOST]
        for row in (
            dict(id="Other", role="host", path=host.path.lower()),
            dict(id="Other", role="host", path=host.path + "/Nested"),
            dict(id=host.id.lower(), role="host", path="src/Other"),
            dict(id="NUL", role="host", path="src/Other"),
            dict(id="Other", role="host", path="src/../../x"),
            dict(id="Other", role="fixture", path="src/Other"),
        ):
            data = json.loads(projects.MAP_CONTENT)
            data["projects"].append(row)
            with self.subTest(row=row), self.assertRaises(ValueError):
                projects.read_map(json.dumps(data))
        for path in (host.file, projects.SHARED[0].upper(), "src/NUL.props"):
            data = json.loads(projects.MAP_CONTENT)
            data["sharedInputs"].append(path)
            with self.subTest(shared=path), self.assertRaises(ValueError):
                projects.read_map(json.dumps(data))

    def test_ambiguous_windows_inventory(self):
        # A normal Windows directory cannot represent this checkout. Supply both
        # spellings to the inventory boundary without creating files on disk.
        root = Path("checkout")
        aliases = [root / "src/X/Sample.cs", root / "src/X/sample.cs"]
        with patch.object(sources, "files", return_value=aliases):
            with self.assertRaisesRegex(ValueError, "ambiguous"):
                sources.source_inventory(root, lambda _: "same")

    def test_client_protocol_cannot_be_reclassified_as_frontend(self):
        data = json.loads(projects.MAP_CONTENT)
        client = next(row for row in data["projects"] if row["id"] == "AL.Session.Client")
        client["role"] = "frontend"
        with self.assertRaises(ValueError):
            projects.read_map(json.dumps(data))


class ProjectReferenceChecks(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.inputs = {}
        for project in projects.selected(tests=True):
            self.write(project.file, "<Project />")
        for shared in projects.SHARED:
            self.write(shared, "<Project />" if shared.endswith((".props", ".targets", ".csproj")) else "{}")

    def write(self, name, content):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(content, encoding="utf-8")
        self.inputs[name] = "present"

    def link(self, source, target):
        project = projects.PROJECTS[source]
        include = os.path.relpath(self.root / projects.PROJECTS[target].file, self.root / project.path)
        self.write(project.file,
                   f'<Project><ItemGroup><ProjectReference Include="{include}" /></ItemGroup></Project>')

    def test_closed_graph_and_cycle(self):
        self.link(projects.GUI, "AL.Session.Client")
        self.link("AL.Session.Client", "AL.Session.Contracts")
        self.link(projects.HOST, "AL.Session.Contracts")
        self.link(projects.PROBE, projects.HOST)
        sources.check_references(self.root, self.inputs, tests=True)
        sources.check_references(self.root, projects.production_inputs(self.inputs), tests=False)
        self.link("AL.Session.Contracts", "AL.Session.Client")
        with self.assertRaisesRegex(ValueError, "cyclic project dependency"):
            sources.check_references(self.root, self.inputs, tests=True)

    def test_role_boundaries(self):
        for source, target in ((projects.HOST, projects.GUI), ("AL.Session.Client", projects.GUI),
                               (projects.GUI, projects.FIXTURE)):
            self.link(source, target)
            with self.subTest(source=source, target=target), self.assertRaises(ValueError):
                sources.check_references(self.root, self.inputs, tests=True)
            self.write(projects.PROJECTS[source].file, "<Project />")

    def test_untracked_build_inputs(self):
        host = projects.PROJECTS[projects.HOST]
        for item in ('<Import Project="external.props" />', '<Compile Include="Missing.cs" />',
                     '<ProjectReference Include="$(Other)/External.csproj" />'):
            self.write(host.file, f"<Project>{item}</Project>")
            with self.subTest(item=item), self.assertRaises(ValueError):
                sources.check_references(self.root, self.inputs, tests=True)

    def test_unknown_parent_settings_do_not_disappear_during_isolation(self):
        self.write("Directory.Build.targets", "<Project />")
        with self.assertRaisesRegex(ValueError, "unlisted shared build input"):
            sources.source_inventory(self.root, lambda _: "present")


class LogicalReferenceChecks(unittest.TestCase):
    def normalized(self, folder, dependency="Contracts", flag="true", stale=False):
        host = projects.Project(projects.HOST, "host", folder)
        contract = projects.Project("Contracts", "protocol", "src/Contracts")
        other = projects.Project("Other", "protocol", "src/Other")
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            inputs = {}
            entries = {item.id: item for item in (host, contract, other)}
            for item in entries.values():
                path = root / item.file
                path.parent.mkdir(parents=True)
                data = "<Project/>"
                if item == host:
                    target = root / "src" / dependency / (dependency + ".csproj")
                    reference = os.path.relpath(target, path.parent)
                    data = (f'<Project><PropertyGroup><Flag>{flag}</Flag></PropertyGroup>'
                            f'<ItemGroup><ProjectReference Include="{reference}" /></ItemGroup></Project>')
                path.write_bytes(data.encode())
                inputs[item.file] = hashlib.sha256(path.read_bytes()).hexdigest()
            if stale:
                inputs[host.file] = "stale"
            with patch.dict(projects.PROJECTS, entries, clear=True):
                return projects.runtime_inputs(logical_project_inputs(root, inputs))

    def test_move_preserves_only_equivalent_references(self):
        before = self.normalized("src/Host")
        self.assertEqual(before, self.normalized("src/Apps/Host"))
        self.assertNotEqual(before, self.normalized("src/Apps/Host", dependency="Other"))
        self.assertNotEqual(before, self.normalized("src/Apps/Host", flag="false"))

    def test_unverified_or_unknown_dependency_fails_closed(self):
        with self.assertRaises(ValueError):
            self.normalized("src/Host", stale=True)
        with self.assertRaises(ValueError):
            self.normalized("src/Host", dependency="Unknown")


class RuntimeCompatibilityChecks(unittest.TestCase):
    def setUp(self):
        self.inputs = {p.file: "original" for p in projects.selected(tests=True)}
        self.manifest = {DESKTOP: "desktop", HOST: "host", "conpty.dll": "pty", "x64/OpenConsole.exe": "console"}
        self.build = dict(sdk="10", hostBuild=build_contract.host_contract(), publisher="one", projectMap="one")

    def key(self, *, inputs=None, manifest=None, build=None):
        return fingerprint(self.inputs if inputs is None else inputs,
                           self.manifest if manifest is None else manifest,
                           self.build if build is None else build)[0]

    def test_only_frontend_and_fixtures_are_excluded(self):
        original = self.key()
        for project in projects.selected(tests=True):
            with self.subTest(project=project.id):
                changed = self.key(inputs={**self.inputs, project.file: "edited"})
                if project.role in ("frontend", "fixture"):
                    self.assertEqual(original, changed)
                else:
                    self.assertNotEqual(original, changed)
        for name in (*projects.SHARED, "src/Unlisted/New.cs"):
            with self.subTest(path=name):
                self.assertNotEqual(original, self.key(inputs={**self.inputs, name: "added"}))
        self.assertEqual(original, self.key(manifest={**self.manifest, DESKTOP: "v2", "session.images": "new"}))
        for native in ("conpty.dll", "x64/OpenConsole.exe"):
            with self.subTest(native=native):
                self.assertNotEqual(original, self.key(manifest={**self.manifest, native: "v2"}))
                with self.assertRaises(ValueError):
                    self.key(manifest={k: v for k, v in self.manifest.items() if k != native})

    def test_project_identity_survives_root_move(self):
        original = self.key()
        host = projects.PROJECTS[projects.HOST]
        moved = replace(host, path=f"src/Relocated/{host.id}")
        inputs = self.inputs.copy()
        inputs[moved.file] = inputs.pop(host.file)
        with patch.dict(projects.PROJECTS, {host.id: moved}):
            self.assertEqual(original, self.key(inputs=inputs, build=dict(self.build, projectMap="moved")))
            self.assertNotEqual(original, self.key(inputs={**inputs, moved.file: "changed"}))

    def test_explicit_compiler_contract(self):
        original = self.key()
        self.assertEqual(original, self.key(build=dict(self.build, projectMap="two", publisher="two")))
        with patch.object(build_contract, "RID", "win-arm64"):
            changed = build_contract.host_contract()
            self.assertNotEqual(self.build["hostBuild"], changed)
            self.assertNotEqual(original, self.key(build=dict(self.build, hostBuild=changed)))

    def test_a_new_version_alone_keeps_the_host(self):
        def built(version):
            with tempfile.TemporaryDirectory(prefix="al-version-") as work:
                assets = Path(work) / f"{projects.HOST}-{version}" / "obj" / projects.HOST / "project.assets.json"
                assets.parent.mkdir(parents=True)
                assets.write_text(json.dumps(dict(libraries={
                    f"AL.Session.Contracts/{version}": dict(type="project"),
                    "Tomlyn/2.11.6": dict(type="package", sha512="pin")})), encoding="utf-8")
                with patch.object(publish, "VERSION", version), patch.object(build_contract, "VERSION", version), \
                        patch.object(publish.subprocess, "check_output", return_value="10"):
                    return publish.runtime_build(Path(work), Path(work), False)

        first, second = built("1.0.0-preview.1"), built("1.0.0-preview.2")
        self.assertEqual(first["packages"], {"Tomlyn/2.11.6": "pin"})
        self.assertEqual(self.key(build=first), self.key(build=second))
