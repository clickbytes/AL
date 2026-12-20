# Preview distribution inputs

The candidate starts at `bb91752`. This ledger tracks provenance and outstanding evidence for REL-02. Public binary distribution remains on hold pending the owner’s license decision and review of the exact shipped inputs. Hash verification establishes the identity of an input; distribution approval is recorded separately.

| Input | Evidence available | Evidence needed for the candidate |
|---|---|---|
| AL source and executables | Repository revision and [architecture](../ARCHITECTURE.md) | Owner-selected license, copyright and approved text shipped with the ZIP |
| Devolutions.Terminal.Control 2027.1.0 / Devolutions.Terminal.Core.dll | [Build instructions](build.md), explicit assembly reference in [AL.Terminal](../../src/Terminal/AL.Terminal/AL.Terminal.csproj) and digest checks in [publisher](../../tools/r02/publish.py) | Document the authorized source, applicable terms for compiling and redistributing this exact Core in the AOT host, required notices and decision reference |
| ModuleApps.Abstractions 0.3.0 | Commit `287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e`, seven upstream file digests in [projects.json](../../tools/r02/Release/projects.json); linked into the product through session contracts | Capture upstream terms at the pinned revision, obligations, attribution and owner's decision |
| Desktop UI, graphics and fonts | [Existing notices](../../src/Apps/AL.Desktop/THIRD-PARTY.md) cover Avalonia 11.3.8, BuildServices 11.3.1, ANGLE, SkiaSharp 2.88.9, HarfBuzzSharp 8.3.1.1 and MicroCom.Runtime 0.11.0. Fonts come from Windows. | Match retained native binaries, AOT-linked libraries and original third-party notices to exact app bytes |
| Workspace database | Microsoft.Data.Sqlite.Core 10.0.8, SQLitePCLRaw core/provider 3.0.5 and SQLite 3.53.4 | Verify native SQLite and provider notices in the ZIP |
| Terminal host | Microsoft.Windows.Console.ConPTY 1.25.261109001 in [central versions](../../src/Directory.Packages.props) and the [terminal AOT lock](../../src/Terminal/AL.Terminal/packages.aot.lock.json) | Match console native assets to their origin, terms and notices |
| .NET and tools | .NET 10 SDK selection in [global.json](../../global.json); publish evaluates framework/runtime packs, Native AOT compiler and linker. Desktop restore includes Microsoft.Extensions.DependencyInjection.Abstractions 10.0.0. | Pin and record actual SDK, runtime packs, VC tools and Windows SDK; distinguish build-only tools from linked runtime code and any redistributable DLLs |

For each packaged Desktop and SessionHost, retain the locked restore graph and the evaluated win-x64 target. Record package ID/version, content hash, dependency edges and upstream notices. Relate each native file to the final file manifest. Include statically linked components in the candidate SBOM. Desktop restore also contains Linux, macOS and WebAssembly graphics assets for other targets; use the actual packaged target when assigning shipped status.

At the pinned ModuleApps commit, a recursive tracked filename inventory returned zero license, licence, copying or notice filenames. A case-insensitive check of its root README, platform README and Abstractions project file found no license or copyright declaration. This records the locations inspected and leaves upstream terms for the owner to supply or confirm.

The owner records the decision date, reviewer, exact artifact or upstream revision, terms reference and notice location for each unresolved item. Keep private agreements outside the repository. If an input cannot be distributed, obtain permission or replace it and repeat affected build, compatibility and package checks. A local developer build can exercise the release tooling while these decisions remain open.
