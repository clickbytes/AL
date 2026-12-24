# R02 release tools

[Desktop guide](../../src/Apps/AL.Desktop/README.md) · [Build and run AL](../../docs/guides/build.md)

These scripts build a release, check it and install its session host for [run.ps1](../../run.ps1). The suite beside them runs with `rtk proxy python -B -m unittest discover -s tools/r02`.

## Keep build output small

`publish.py` builds in a work directory and deletes it when it finishes. A `--tests` stage shrinks from about 2.1 GiB to about 0.25 GiB. Pass `--keep-intermediates` to retain the work directory, or `--work-dir` (or `AL_BUILD_WORK`) to build under another drive. The isolated source, logs and manifests stay in the stage. `prune.py` applies the retention rules to existing output. Its plan lists every item with a reason, and `--apply` is required to delete. A launcher build counts as complete only with its mark, `run.ready` or `debug.ready`. An installed host is renamed under the installation lock before it is deleted, and the installer replaces a host folder that lacks files. `Maintenance/retention.py` holds the rules, and `test_retention.py` covers them.

## One installed host

`session_runtime.py` installs the host under `artifacts/session-runtime/<fingerprint>` and registers Desktop programs beside it. `Installation/host_fingerprint.py` decides what belongs to the fingerprint. When it changes, `Installation/replacement.py` ends the previous host, asking first if terminals run in it, and removes its folder. `--keep-hosts` does neither, and `--end-terminals` answers yes. Hosts outside this folder and test instances are not touched.

## Check a published build

Follow the [build instructions](../../docs/guides/build.md#build-from-source) including the dedicated ModuleApps checkout. Set $package to the specified Core package or DLL. Use a fresh directory for every run and an interactive Windows session. Test sessions use isolated random instance IDs.

~~~powershell
$stage = Join-Path $env:TEMP ("AL-R02-" + [guid]::NewGuid())
rtk proxy python -B tools/r02/publish.py $stage --core $package --tests
if ($LASTEXITCODE) { throw 'build' }
$lab = Join-Path $stage lab
rtk proxy python -B tools/r02/regression.py $stage "$stage/regression"
rtk proxy python -B tools/r02/desktop.py "$stage/app" "$stage/probe.json" probe
rtk proxy python -B tools/r02/probe.py $lab terminal
rtk proxy python -B tools/r02/probe.py $lab ownership
rtk proxy python -B tools/r02/probe.py $lab channels
rtk proxy python -B tools/r02/probe.py $lab continuity
rtk proxy python -B tests/Integration/WindowRecovery/run.py $lab
~~~

The app is the regular bundle. The lab permits additional clients and contains two distinct Desktop images. WindowRecovery builds a separate instrumented Desktop in a private copy and prints its stage directory. Keep that directory.
