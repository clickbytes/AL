using System.Text;
using AL.Extensions;

internal static class ManifestChecks
{
    private const string fixture = """
        {
          "manifestVersion":1,"id":"al.fixture","name":"Fixture","version":"0.1.0","hostApi":">=1.0 <2.0",
          "protocol":{"major":1,"minimumMinor":1,"maximumMinor":7},
          "entrypoints":{"win-x64":"bin/Fixture.exe","linux-x64":"bin/Fixture"},
          "placement":{"preferred":"shared-worker","activation":"on-demand","stateless":true},
          "capabilities":[{"id":"fixture.inspect","kind":"command","operation":"al.fixture.inspect@1",
            "schema":"schemas/inspect.json","permission":"fixture.read","aiExposure":"confirm"}],
          "requestedPermissions":["fixture.read"],"dependencies":[],
          "limits":{"cpuBasisPoints":200,"memoryBytes":67108864,"processes":1}
        }
        """;

    internal static void Run()
    {
        var policy = new ExtensionHostPolicy(new Version(1, 2), new ExtensionProtocolRange(1, 2, 4), new ExtensionLimits(500, 256 * 1048576, 2));
        var root = TestFolder.Create("al-extension-test-");
        {
            var package = root.CreateSubdirectory("package").FullName;
            Directory.CreateDirectory(Path.Combine(package, "bin"));
            Directory.CreateDirectory(Path.Combine(package, "schemas"));
            File.WriteAllText(Path.Combine(package, "bin", "Fixture.exe"), "not an executable; metadata fixture only");
            File.WriteAllText(Path.Combine(package, "bin", "Fixture"), "metadata fixture only");
            File.WriteAllText(Path.Combine(package, "schemas", "inspect.json"), "{}");

            ExtensionRegistration Read(string json, string rid = "win-x64", string? candidateRoot = null) =>
                ExtensionManifestReader.Read(Encoding.UTF8.GetBytes(json), candidateRoot ?? package, rid, policy);

            void Reject(string json, ExtensionManifestError error, string label, string rid = "win-x64", string? candidateRoot = null)
            {
                try { _ = Read(json, rid, candidateRoot); }
                catch (ExtensionManifestException exception) when (exception.Error == error) { return; }
                throw new InvalidOperationException(label);
            }

            var registration = Read(fixture);
            if (registration is not { Id: "al.fixture", State: ExtensionState.Dormant, ProtocolMajor: 1, ProtocolMinor: 4, Stateless: true } ||
                registration.Version != new Version(0, 1, 0) || registration.ExecutablePath != Path.Combine(package, "bin", "Fixture.exe") ||
                registration.Capabilities.Single().SchemaPath != Path.Combine(package, "schemas", "inspect.json") ||
                registration.Capabilities.Single().AiExposure != ExtensionAiExposure.Confirm ||
                Read(fixture, "linux-x64").ExecutablePath != Path.Combine(package, "bin", "Fixture"))
                throw new InvalidOperationException("registration is not a dormant and normalized description");

            Reject(fixture.Replace("\"manifestVersion\":1", "\"manifestVersion\":2"), ExtensionManifestError.UnsupportedSchema, "future schema");
            Reject(fixture.Replace("0.1.0", "00.1.0"), ExtensionManifestError.InvalidMetadata, "malformed version");
            Reject(fixture.Replace(">=1.0 <2.0", ">=2.0 <3.0"), ExtensionManifestError.IncompatibleHost, "host API range");
            Reject(fixture.Replace(">=1.0 <2.0", ">=1.0 "), ExtensionManifestError.IncompatibleHost, "missing host range upper bound");
            Reject(fixture.Replace("\"major\":1", "\"major\":2"), ExtensionManifestError.IncompatibleProtocol, "incompatible major");
            Reject(fixture.Replace("\"minimumMinor\":1", "\"minimumMinor\":5"), ExtensionManifestError.IncompatibleProtocol, "incompatible minor");
            Reject(fixture.Replace("on-demand", "automatic"), ExtensionManifestError.InvalidPlacement, "cannot request activation during import");
            Reject(fixture.Replace("\"cpuBasisPoints\":200", "\"cpuBasisPoints\":501"), ExtensionManifestError.InvalidLimits, "limit exceeds host policy");
            Reject(fixture.Replace("67108864", "67108863"), ExtensionManifestError.InvalidLimits, "less memory than a job can keep");
            Reject(fixture.Replace("\"requestedPermissions\":[\"fixture.read\"]", "\"requestedPermissions\":[]"), ExtensionManifestError.InvalidPermission, "undeclared request");
            Reject(fixture.Replace("[\"fixture.read\"]", "[\"fixture.read\",\"fixture.read\"]"), ExtensionManifestError.InvalidPermission, "duplicate permissions");
            Reject(fixture.Replace("\"dependencies\":[]", "\"dependencies\":[\"al.other\"]"), ExtensionManifestError.UnsupportedDependency, "unresolved dependency");
            Reject(fixture.Replace("\"manifestVersion\":1", "\"manifestVersion\":1,\"name\":\"A second name\""), ExtensionManifestError.Malformed, "duplicate JSON key");
            Reject(fixture.Replace("\"manifestVersion\":1", "\"manifestVersion\":1,\"activate\":true"), ExtensionManifestError.Malformed, "unknown activation metadata");
            Reject(new string(' ', ExtensionManifestReader.MaximumManifestBytes + 1), ExtensionManifestError.Malformed, "bounded input");
            Reject(fixture.Replace("\"aiExposure\":\"confirm\"}", "\"aiExposure\":\"confirm\"},{\"id\":\"fixture.inspect\",\"kind\":\"query\"}"),
                ExtensionManifestError.InvalidCapability, "duplicate capability");
            Reject(fixture.Replace("\"aiExposure\":\"confirm\"}", "\"aiExposure\":\"confirm\"},{\"id\":\"fixture.other\",\"kind\":\"query\",\"operation\":\"al.fixture.inspect@1\"}"),
                ExtensionManifestError.InvalidCapability, "duplicate operation");

            Reject(fixture, ExtensionManifestError.MissingEntrypoint, "missing runtime", "osx-x64");
            Reject(fixture.Replace("bin/Fixture.exe", "../outside.exe"), ExtensionManifestError.InvalidPath, "executable traversal");
            Reject(fixture.Replace("bin/Fixture.exe", "C:/outside.exe"), ExtensionManifestError.InvalidPath, "absolute executable");
            Reject(fixture.Replace("bin/Fixture.exe", "bin/Fixture.cmd"), ExtensionManifestError.InvalidPath, "script entrypoint");
            Reject(fixture.Replace("schemas/inspect.json", "schemas/../outside.json"), ExtensionManifestError.InvalidPath, "schema traversal");
            Reject(fixture.Replace("bin/Fixture.exe", "bin/NUL.exe"), ExtensionManifestError.InvalidPath, "device filename");

            var outside = root.CreateSubdirectory("outside").FullName;
            File.WriteAllText(Path.Combine(outside, "fixture.exe"), "outside package");
            var link = Path.Combine(package, "link");
            var alias = Path.Combine(root.FullName, "alias");
            Junction.Create(link, outside);
            Junction.Create(alias, package);
            Reject(fixture.Replace("bin/Fixture.exe", "link/fixture.exe"), ExtensionManifestError.InvalidPath, "linked directory cannot escape package");
            Reject(fixture, ExtensionManifestError.InvalidPath, "linked package root rejected", candidateRoot: alias);
            Console.WriteLine("PASS links rejected");
            // Removed here, so that removing the test folder never meets a link.
            Directory.Delete(link);
            Directory.Delete(alias);
            Console.WriteLine("PASS bounded source-generated external manifest, dormant registration, protocol and metadata validation");
        }
        root.Remove();
    }
}
