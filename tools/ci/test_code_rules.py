import contextlib
import io
import unittest

from code_rules import RECORD, SIZES, NAMES, bare, load, main, outline, save
from scratch import folder

DESKTOP = "src/Apps/AL.Desktop"
KIT = "src/Desktop/AL.Desktop.Kit/K.csproj"
SERVICE = "namespace AL.Desktop;\nclass Rooms\n{\n    internal static Rooms Shared { get; } = new();\n}\n"


def lines(count, first="// line"):
    """Return a file of `count` physical lines that begins with `first`."""
    return first + "\n" + "// line\n" * (count - first.count("\n") - 1)


def part(count, name="Big", space="AL.Desktop"):
    return lines(count, f"namespace {space};\ninternal sealed partial class {name} {{ }}")


def project(*references):
    items = "".join(f'<ProjectReference Include="{reference}" />' for reference in references)
    return f'<Project Sdk="Microsoft.NET.Sdk"><ItemGroup>{items}</ItemGroup></Project>'


class Repository:
    def __init__(self, test, sources, **record):
        self.root = folder(test)
        self.write(f"{DESKTOP}/AL.Desktop.csproj", project())
        for path, text in sources.items():
            self.write(path, text)
        (self.root / RECORD).parent.mkdir(parents=True, exist_ok=True)
        save(self.root / RECORD, {section: record.get(section, {} if section in SIZES else [])
                                  for section in (*SIZES, *NAMES)})

    def write(self, path, text):
        target = self.root / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(text, encoding="utf-8")

    def check(self, *options):
        with contextlib.redirect_stdout(io.StringIO()) as output:
            code = main([str(self.root), *options])
        return code, output.getvalue()

    def record(self):
        return load(self.root / RECORD)


class SizeTests(unittest.TestCase):
    def test_a_new_large_file_is_refused(self):
        repository = Repository(self, {"tests/A.cs": lines(600)})
        self.assertEqual(repository.check()[0], 0)
        repository.write("tests/A.cs", lines(601))
        code, output = repository.check()
        self.assertEqual(code, 1)
        self.assertIn("tests/A.cs: 601 lines, limit 600. Split it.", output)
        self.assertIn('"tests/A.cs": 601,', output)

    def test_a_last_line_without_an_end_counts(self):
        repository = Repository(self, {"src/A.cs": lines(600) + "// last"})
        self.assertIn("src/A.cs: 601 lines", repository.check()[1])

    def test_an_exception_must_not_grow(self):
        repository = Repository(self, {"src/A.cs": lines(700)}, files={"src/A.cs": 700})
        self.assertEqual(repository.check()[0], 0)
        repository.write("src/A.cs", lines(701))
        for options in ((), ("--update",)):
            code, output = repository.check(*options)
            self.assertEqual(code, 1)
            self.assertIn("src/A.cs: 701 lines, limit 600, recorded 700. Move code out", output)
            self.assertEqual(repository.record()["files"], {"src/A.cs": 700})

    def test_a_smaller_exception_is_written_down(self):
        repository = Repository(self, {"src/A.cs": lines(650)}, files={"src/A.cs": 700})
        code, output = repository.check()
        self.assertEqual(code, 1)
        self.assertIn('It shrank: write this line in "files" of tools/ci/code_rules.json, or run with --update: '
                      '"src/A.cs": 650,', output)
        self.assertEqual(repository.check("--update")[0], 0)
        self.assertEqual(repository.record()["files"], {"src/A.cs": 650})

    def test_an_exception_that_is_no_longer_needed_is_removed(self):
        repository = Repository(self, {"src/A.cs": lines(600)}, files={"src/A.cs": 700, "src/Gone.cs": 800})
        code, output = repository.check()
        self.assertEqual(code, 1)
        self.assertIn('Remove this line from "files" of tools/ci/code_rules.json, or run with --update: '
                      '"src/A.cs": 700,', output)
        self.assertIn('src/Gone.cs: 0 lines, limit 600, recorded 800. Remove this line', output)
        self.assertEqual(repository.check("--update")[0], 0)
        self.assertEqual(repository.record()["files"], {})

    def test_a_large_type_split_over_partial_files_is_refused(self):
        repository = Repository(self, {f"{DESKTOP}/Big.cs": part(300), f"{DESKTOP}/Sub/Big.More.cs": part(301)})
        key = f"{DESKTOP}:AL.Desktop.Big"
        code, output = repository.check("--update")
        self.assertEqual(code, 1)
        self.assertIn(f"{key}: 601 lines in 2 files, limit 600. Split it.", output)
        self.assertIn(f'"{key}": 601,', output)
        self.assertEqual(repository.record()["types"], {}, "--update never adds")

    def test_one_more_line_in_any_part_fails(self):
        files = {f"{DESKTOP}/Big.cs": part(400), f"{DESKTOP}/Big.More.cs": part(400)}
        repository = Repository(self, files, types={f"{DESKTOP}:AL.Desktop.Big": 800})
        self.assertEqual(repository.check()[0], 0)
        for path in files:
            with self.subTest(path):
                repository.write(path, part(401))
                self.assertIn("801 lines in 2 files, limit 600, recorded 800", repository.check()[1])
                repository.write(path, part(400))

    def test_equal_names_of_other_projects_and_namespaces_are_other_types(self):
        repository = Repository(self, {
            f"{DESKTOP}/Big.cs": part(400), f"{DESKTOP}/Other.cs": part(400, space="AL.Other"),
            "tests/T/T.csproj": project(), "tests/T/Big.cs": part(400)})
        self.assertEqual(repository.check()[0], 0)

    def test_nested_types_belong_to_the_outer_type(self):
        text = "namespace N\n{\n    partial class Outer\n    {\n        partial class Inner { }\n    }\n}\n"
        self.assertEqual(outline(bare(text))[0], {"N.Outer"})
        self.assertEqual(outline(bare("partial record struct Pair<TKey, TValue>(TKey Key);"))[0], {"Pair`2"})
        self.assertEqual(outline(bare("class A<T> where T : class\n    where T : new() { }"))[0], set())
        self.assertEqual(outline(bare('var a = "partial class B {"; // partial class C'))[0], set())

    def test_build_output_and_generated_files_are_ignored(self):
        repository = Repository(self, {
            "src/P/obj/A.cs": lines(900), "src/P/bin/A.cs": lines(900), "src/P/A.g.cs": lines(900),
            "src/P/B.cs": lines(900, "// <auto-generated/>"), "src/P/C.cs": lines(1)})
        self.assertEqual(repository.check()[0], 0)


class SharedTests(unittest.TestCase):
    def test_a_new_service_and_its_new_user_are_refused(self):
        repository = Repository(self, {f"{DESKTOP}/Rooms.cs": SERVICE,
                                       f"{DESKTOP}/Door.cs": 'class Door { string S => $"{Rooms.Shared}"; }'})
        code, output = repository.check("--update")
        self.assertEqual(code, 1)
        self.assertIn(f"{DESKTOP}/Rooms.cs: Rooms has a new static member Shared", output)
        self.assertIn(f"{DESKTOP}/Door.cs: uses Rooms.Shared, and no new file may.", output)
        self.assertIn(f'"{DESKTOP}/Door.cs",', output)
        self.assertEqual(repository.record()["shared"], [])

    def test_recorded_uses_pass_and_other_text_does_not_count(self):
        repository = Repository(self, {
            f"{DESKTOP}/Rooms.cs": SERVICE, f"{DESKTOP}/Door.cs": "class Door { object o = Rooms.Shared; }",
            f"{DESKTOP}/Other.cs": 'class Other { int a = Random.Shared.Next(); string s = "Rooms.Shared"; } '
                                   "// Rooms.Shared"},
            shared=["Rooms"], users=[f"{DESKTOP}/Door.cs"])
        self.assertEqual(repository.check(), (0, "Code rules hold for 3 files. Exceptions: 0 files, 0 types, "
                                                 "1 .Shared services in 1 files.\n"))

    def test_removed_uses_and_services_are_removed_from_the_record(self):
        repository = Repository(self, {f"{DESKTOP}/Door.cs": "class Door { }"},
                                shared=["Rooms"], users=[f"{DESKTOP}/Door.cs"])
        code, output = repository.check()
        self.assertEqual(code, 1)
        self.assertIn('Remove this line from "shared" of tools/ci/code_rules.json: "Rooms",', output)
        self.assertIn(f'Remove this line from "users" of tools/ci/code_rules.json: "{DESKTOP}/Door.cs",', output)
        self.assertEqual(repository.check("--update")[0], 0)
        self.assertEqual((repository.record()["shared"], repository.record()["users"]), ([], []))

    def test_the_rule_for_services_covers_the_shared_desktop_projects(self):
        repository = Repository(self, {"src/Desktop/Kit/Rooms.cs": SERVICE,
                                       "src/Desktop/Kit/Door.cs": "class Door { object o = Rooms.Shared; }"})
        code, output = repository.check()
        self.assertEqual(code, 1)
        self.assertIn("src/Desktop/Kit/Rooms.cs: Rooms has a new static member Shared", output)
        self.assertIn("src/Desktop/Kit/Door.cs: uses Rooms.Shared, and no new file may.", output)

    def test_kinds_of_declarations(self):
        for member in ("static Rooms Shared = new();", "public static Rooms Shared => new();",
                       "static readonly Lazy<Rooms> Shared;", "internal static Rooms Shared\n{ get; }"):
            with self.subTest(member):
                self.assertEqual(outline(bare(f"class Rooms {{ {member} }}"))[1], {"Rooms"})
        self.assertEqual(outline(bare("class Rooms { static void Shared() { } object Shared; }"))[1], set())


class OwnershipTests(unittest.TestCase):
    def test_features_take_specific_contracts_instead_of_the_window_or_services(self):
        for folder in (f"{DESKTOP}/Assistant", "src/Desktop/AL.Desktop.Tools", "src/Features/AL.Memory"):
            source = f"{folder}/Feature.cs"
            for name in ("TerminalWindow", "WindowContext", "AppServices", "IServiceProvider", "ServiceLocator"):
                with self.subTest(folder=folder, name=name):
                    repository = Repository(self, {source: f"class Feature({name} all) {{ }}"})
                    code, output = repository.check("--update")
                    self.assertEqual(code, 1)
                    self.assertIn(f"{source}: uses {name}", output)

    def test_resolution_through_a_locator_in_an_expression_is_refused(self):
        path = f"{DESKTOP}/Sessions/Room.cs"
        repository = Repository(self, {path: 'class Room { string Name => $"{all.GetRequiredService<User>()}"; }'})
        code, output = repository.check()
        self.assertEqual(code, 1)
        self.assertIn(f"{path}: uses GetRequiredService", output)

    def test_window_composition_probes_and_tests_are_allowed(self):
        repository = Repository(self, {
            f"{DESKTOP}/Program.cs": "class Program { TerminalWindow Open(AppServices services) => new(services); }",
            f"{DESKTOP}/Composition/Bindings/View.cs": "class View(TerminalWindow ui, WindowContext context) { }",
            f"{DESKTOP}/Diagnostics/Probe.cs": "class Probe(TerminalWindow owner) { }",
            f"{DESKTOP}/Abstractions/Open.cs": 'interface Open { string Name => "WindowContext"; } // AppServices',
            "src/Desktop/AL.Desktop.Tools/File.cs": "class File(IDialogs dialogs) { } /* IServiceProvider */",
            "tests/Integration/Desktop/Probe.cs": "class Probe(TerminalWindow owner) { }"})
        self.assertEqual(repository.check()[0], 0)


class ReferenceTests(unittest.TestCase):
    def check(self, source, target):
        repository = Repository(self, {"src/A.cs": lines(1), source: project(target)})
        return repository.check()

    def test_allowed_directions(self):
        for source, target in (
                ("src/Apps/AL.Host/H.csproj", r"..\..\Features\F\F.csproj"),
                ("src/Terminal/T/T.csproj", r"..\..\Sessions\S\S.csproj"),
                ("src/Sessions/C/C.csproj", "$(ModuleAppsRoot)/platform/A.csproj"),
                ("tests/Unit/Apps/AL.Desktop.Tests/T.csproj", r"..\..\..\..\src\Apps\AL.Desktop\AL.Desktop.csproj"),
                ("tests/Integration/Desktop/D/D.csproj", r"..\..\..\..\src\Apps\AL.Desktop\AL.Desktop.csproj"),
                ("tools/bench/B.csproj", r"..\..\src\Sessions\S\S.csproj"),
                ("src/Apps/AL.Host/H.csproj", r"..\..\Desktop\AL.Desktop.Kit\K.csproj"),
                (KIT, r"..\..\Features\AL.FailureLog\F.csproj"),
                (KIT, r"..\..\Sessions\AL.Session.Contracts\S.csproj"),
                ("src/Desktop/Other/O.csproj", r"..\AL.Desktop.Kit\K.csproj")):
            with self.subTest(source):
                self.assertEqual(self.check(source, target)[0], 0)

    def test_desktop_libraries_have_no_back_or_sibling_edges(self):
        for area in ("Agents", "Assistant", "Resources", "Settings", "Terminal", "Tools", "Voice", "Workspace"):
            folder = f"src/Desktop/AL.Desktop.{area}"
            source = f"{folder}/AL.Desktop.{area}.csproj"
            with self.subTest(area=area):
                self.assertEqual(self.check(source, "../AL.Desktop.Kit/K.csproj")[0], 0)
                self.assertEqual(self.check(source, "../../Sessions/AL.Session.Contracts/C.csproj")[0], 0)
                commands = "../../Features/AL.Commands/C.csproj"
                self.assertEqual(self.check(source, commands)[0], 0 if area == "Terminal" else 1)
                for feature, consumer in (("Memory", "Assistant"), ("Discovery", "Settings"),
                                          ("Workspaces", "Workspace"), ("Agents", "Workspace")):
                    dependency = f"../../Features/AL.{feature}/F.csproj"
                    self.assertEqual(self.check(source, dependency)[0], 0 if area == consumer else 1)
                sibling = "Resources" if area == "Terminal" else "Terminal"
                for target in (f"../AL.Desktop.{sibling}/S.csproj", "../../Sessions/AL.Session.Client/C.csproj",
                               "../../Apps/AL.Desktop/AL.Desktop.csproj"):
                    code, output = self.check(source, target)
                    self.assertEqual(code, 1)
                    self.assertIn(f"{source}: references ", output)
                self.assertIn("The kit may reference no other project",
                              self.check(KIT, f"../AL.Desktop.{area}/P.csproj")[1])

    def test_wrong_directions(self):
        for source, target, message in (
                ("src/Features/F/F.csproj", r"..\..\Apps\AL.Host\H.csproj",
                 "A project in src/Features may reference no project."),
                ("src/Sessions/C/C.csproj", r"..\..\Features\F\F.csproj",
                 "A project in src/Sessions may reference src/Sessions."),
                ("src/Apps/AL.Host/H.csproj", r"..\AL.Desktop\AL.Desktop.csproj",
                 "Only the tests of the desktop may."),
                ("tests/Unit/Apps/AL.SessionHost.Tests/T.csproj",
                 r"..\..\..\..\src\Apps\AL.Desktop\AL.Desktop.csproj", "Only the tests of the desktop may."),
                ("tools/bench/B.csproj", r"..\..\src\Apps\AL.Host\H.csproj", "A project in tools may reference"),
                (KIT, r"..\Other\O.csproj", "The kit may reference no other project"),
                (KIT, r"..\..\Apps\AL.Host\H.csproj", "The kit may reference no other project"),
                ("src/Desktop/Other/O.csproj", r"..\..\Apps\AL.Host\H.csproj",
                 "A project in src/Desktop may reference"),
                ("src/Features/F/F.csproj", r"..\..\Desktop\AL.Desktop.Kit\K.csproj",
                 "A project in src/Features may reference no project.")):
            with self.subTest(source):
                code, output = self.check(source, target)
                self.assertEqual(code, 1)
                self.assertIn(f"{source}: references ", output)
                self.assertIn(message, output)

    def test_kit_new_libraries_and_processes_cannot_cross_their_boundary(self):
        for source, target in (
                (KIT, "../../Sessions/AL.Session.Client/C.csproj"),
                (KIT, "../../Features/AL.Agents/A.csproj"),
                ("src/Desktop/Other/O.csproj", "../AL.Desktop.Assistant/A.csproj"),
                ("src/Desktop/Other/O.csproj", "../../Sessions/AL.Session.Transport/T.csproj"),
                (f"{DESKTOP}/AL.Desktop.csproj", "../../Terminal/AL.Terminal/T.csproj"),
                ("src/Apps/AL.SessionHost/H.csproj", "../../Desktop/AL.Desktop.Kit/K.csproj"),
                ("src/Desktop/AL.Desktop.Tools/T.csproj", r"$(MSBuildThisFileDirectory)..\AL.Desktop.Voice\V.csproj")):
            with self.subTest(source=source, target=target):
                code, output = self.check(source, target)
                self.assertEqual(code, 1)
                self.assertIn(f"{source}: references ", output)

    def test_a_cycle_of_otherwise_allowed_references_is_refused(self):
        first, second = "src/Sessions/A/A.csproj", "src/Sessions/B/B.csproj"
        repository = Repository(self, {"src/A.cs": lines(1), first: project("../B/B.csproj"),
                                       second: project("../a/a.csproj")})
        code, output = repository.check()
        self.assertEqual(code, 1)
        self.assertIn("Project reference cycle", output)
        self.assertIn(first, output)
        self.assertIn(second, output)
        repository.write(second, project())
        self.assertEqual(repository.check()[0], 0)
        repository.write(second, project("./B.csproj"))
        self.assertIn("Project reference cycle", repository.check()[1])

    def test_a_project_outside_the_layers(self):
        self.assertIn("src/New/N/N.csproj: is in no layer.", self.check("src/New/N/N.csproj", "x.csproj")[1])


if __name__ == "__main__":
    unittest.main()
