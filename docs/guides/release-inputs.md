# Preview distribution inputs

## Executable signing and package checks

The base archive has two first-party executables, `AL.Desktop.exe` and `AL.SessionHost.exe`. It has no installer. Preserve vendor binaries and their notices. The optional speech package has its own distribution and requires separate verification.

For a signed rehearsal use an isolated test identity and keep signing credentials outside the checkout and logs. Sign and timestamp both final binaries before sealing `session.images`. Verify the signer and timestamp before producing the manifest, ZIP, SHA-256 list and SBOM. Repeat the Windows regression on the resulting package. A change to either image requires rebuilding all of those records. The current packager and GitHub release notes describe an unsigned preview. Do not send signed candidates through that publication path.

For intake of a signed rehearsal replace `--unsigned-preview` in the [acceptance command](preview-acceptance.md) with `--certificate-sha256` followed by the reviewed lowercase SHA-256 of the signer certificate. Windows must report a valid signature and a timestamping certificate on both images. Repeat the identity and trust checks in the clean test environment. No private key is needed for intake.

## Distribution ledger

This ledger tracks the origin and terms of everything in the package for REL-02. On 2026-12-24 the owner decided to publish the unsigned preview on GitHub. Since 2026-12-31 AL itself is under the MIT license. Hash verification establishes the identity of an input; its terms are recorded separately.

| Input | Evidence available | Evidence needed for the candidate |
|---|---|---|
| AL source and executables | Repository revision and [architecture](../ARCHITECTURE.md) | None. MIT, in [LICENSE](../../LICENSE). The package carries it as `licenses/AL.txt` |
| Devolutions.Terminal.Control 2027.1.0 / Devolutions.Terminal.Core.dll | [Build instructions](build.md), explicit assembly reference in [AL.Terminal](../../src/Terminal/AL.Terminal/AL.Terminal.csproj) and digest checks in [publisher](../../tools/r02/publish.py) | None. The package manifest declares MIT, as does the `LICENSE` of the upstream repository at the packaged commit. The notice is in `licenses/MIT.txt` |
| ModuleApps.Abstractions 0.3.0 | Commit `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`, seven upstream file digests in [projects.json](../../tools/r02/Release/projects.json); linked into the product through session contracts | None for the preview: the upstream repository belongs to the owner of AL. It has no license text yet |
| Desktop UI, graphics and fonts | [Existing notices](../../src/Apps/AL.Desktop/THIRD-PARTY.md) cover Avalonia 11.3.8, BuildServices 11.3.1, ANGLE, SkiaSharp 2.88.9, HarfBuzzSharp 8.3.1.1 and MicroCom.Runtime 0.11.0. Fonts come from Windows. | Match retained native binaries, AOT-linked libraries and original third-party notices to exact app bytes |
| Workspace database | Microsoft.Data.Sqlite.Core 10.0.8, SQLitePCLRaw core/provider 3.0.5 and SQLite 3.53.4 | Verify native SQLite and provider notices in the ZIP |
| Terminal host | Microsoft.Windows.Console.ConPTY 1.25.261109001 in [central versions](../../src/Directory.Packages.props) and the [terminal AOT lock](../../src/Terminal/AL.Terminal/packages.aot.lock.json) | None. The package manifest declares MIT. The notice is in `licenses/MIT.txt` |
| TOML parser | Tomlyn 2.11.6 (BSD-2-Clause) in [central versions](../../src/Directory.Packages.props), linked into both executables; notice in the [Desktop notices](../../src/Apps/AL.Desktop/THIRD-PARTY.md) | Match the linked code to the exact app bytes |
| .NET and tools | .NET 10 SDK selection in [global.json](../../global.json); publish evaluates framework/runtime packs, Native AOT compiler and linker. Desktop restore includes Microsoft.Extensions.DependencyInjection.Abstractions 10.0.0. | Pin and record actual SDK, runtime packs, VC tools and Windows SDK; distinguish build-only tools from linked runtime code and any redistributable DLLs |

For each packaged Desktop and SessionHost, retain the locked restore graph and the evaluated win-x64 target. Record package ID/version, content hash, dependency edges and upstream notices. Relate each native file to the final file manifest. Include statically linked components in the candidate SBOM. Desktop restore also contains Linux, macOS and WebAssembly graphics assets for other targets; use the actual packaged target when assigning shipped status.

The owner records the decision date, reviewer, exact artifact or upstream revision, terms reference and notice location for each unresolved item. Keep private agreements outside the repository. If an input cannot be distributed, obtain permission or replace it and repeat affected build, compatibility and package checks. A local developer build can exercise the release tooling while these decisions remain open.
