# Tests

## Layout

| Folder | What it holds |
|---|---|
| `Unit/<layer>` | 13 console programs, one per feature or layer. Each returns a non-zero exit code on failure. There is no test framework. |
| `Integration/Desktop` | `DesktopDpi`, the Desktop interaction and visual consistency checks. It is the 14th program counted with the unit tests. |
| `Integration/Sessions`, `Terminal`, `Extensions` | Probes and fixtures that scenarios start as separate processes. |
| `Integration/*.py`, `WindowRecovery` | Python scenarios against published executables: broker races, runtime sandbox, window recovery. |
| `PublishedAot` | `cases.py` and `verify_runtime.py` for the published Native AOT bundle. |

Outside this folder: `tools/r02` has its own `unittest` suite and `docs/mockups/tests` has the Node tests for the mockups.

## Build and run

Put the output on the build drive. Use the pinned `Devolutions.Terminal.Core.dll` and the ModuleApps checkout from the [build instructions](../docs/guides/build.md).

~~~powershell
$out = 'F:\Build\AL\<job>\dotnet'
rtk proxy dotnet build AL.slnx -c Release --artifacts-path $out "-p:CorePath=$core" "-p:ModuleAppsRoot=$PWD\artifacts\dsModuleApps" --disable-build-servers -m:1 --nologo
Get-ChildItem "$out\bin" -Recurse -Include '*.Tests.exe', 'DesktopDpi.exe' | ForEach-Object {
    rtk proxy $_.FullName
    if ($LASTEXITCODE) { throw "$($_.Name) failed" }
}
rtk proxy python -B -m unittest discover -s tools/r02
rtk proxy node --test docs/mockups/tests/regression.cjs
~~~

Expect 14 programs. Published-bundle scenarios need a stage from `tools/r02/publish.py --tests`, and the Windows regression is `tools/r02/regression.py <stage> <results>`. See [tools/r02](../tools/r02/README.md).

## Disk use

Scenarios that create a temporary directory remove it after a pass and keep it after a failure. Set `TEMP` and `TMP` to the build drive. Clean up with `rtk proxy python -B tools/r02/prune.py --temp`.
