# R02 verification and reproduction

[Desktop guide](../../src/Apps/AL.Desktop/README.md) · [RC06 report](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011/results.md) · [Current migration](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011B/refactor.md) · [Performance protocol](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011/perf/plan.md)

## Check the archived results

Run from the AL root on Windows x64 with PowerShell 7, Python 3.11+, psutil and RTK. Check $LASTEXITCODE after each command. These checks use files and temporary copies. They do not open the desktop app or a guest.

~~~powershell
rtk proxy python -B tools/r02/verify.py --archive
rtk proxy python -B tools/r02/verify.py --archive --app artifacts/IT-0011/app
rtk proxy python -B tools/r02/verify_endurance.py
rtk proxy python -B tools/r02/summarize.py
rtk proxy python -B tools/r02/echo_blocks.py
rtk proxy python -B tools/r02/test_verify_sessions.py
rtk proxy python -B tools/r02/test_replay.py
rtk proxy python -B tools/r02/test_detach_review.py
~~~

Archive mode checks consistency of the original evidence. Omit the flag only when verifying the exact RC06 source tree. The second command also requires the original app directory. The handoff includes evidence, while executables stay local. The functional subset skips long detachment and the final T10/P10 series. The endurance check includes auxiliary RC02 results and the quiet session. Invalid-input tests use copies.

## Keep build output small

`publish.py` builds in a work directory and deletes it when it finishes. A `--tests` stage shrinks from about 2.1 GiB to about 0.25 GiB. Pass `--keep-intermediates` to retain the work directory, or `--work-dir` (or `AL_BUILD_WORK`) to build under another drive. The isolated source, logs and manifests stay in the stage. `prune.py` applies the retention rules to existing output. Its plan lists every item with a reason, and `--apply` is required to delete. A launcher build counts as complete only with its mark, `run.ready` or `debug.ready`. An installed host is renamed under the installation lock before it is deleted, and the installer replaces a host folder that lacks files. `Maintenance/retention.py` holds the rules, and `test_retention.py` covers them.

## Run the current functional suite

Follow the [build instructions](../../docs/guides/build.md#build-from-source) including the dedicated ModuleApps checkout. Set $package to the specified Core package or DLL. Use a fresh directory for every run and an interactive Windows session. Test sessions use isolated random instance IDs. Crash and owner modes stop the test window and test owner respectively.

~~~powershell
$stage = Join-Path $env:TEMP ("AL-R02-" + [guid]::NewGuid())
rtk proxy python -B tools/r02/publish.py $stage --core $package --tests
if ($LASTEXITCODE) { throw 'build' }
$lab = Join-Path $stage lab
rtk proxy python -B tools/r02/regression.py $stage "$stage/regression"
rtk proxy python -B tools/r02/runtime_probe.py $stage "$stage/upgrade"
rtk proxy python -B tools/r02/desktop.py "$stage/app" "$stage/probe.json" probe
rtk proxy python -B tools/r02/probe.py $lab terminal
rtk proxy python -B tools/r02/probe.py $lab ownership
rtk proxy python -B tools/r02/probe.py $lab channels
rtk proxy python -B tools/r02/admission.py $lab
rtk proxy python -B tools/r02/two_windows.py $lab "$stage/pair"
rtk proxy python -B tests/Integration/WindowRecovery/run.py $lab
foreach ($mode in 'normal','crash','update','owner') {
    rtk proxy python -B tools/r02/lifecycle.py $lab "$stage/$mode" $mode
    if ($LASTEXITCODE) { throw $mode }
}
rtk proxy python -B tools/r02/isolation.py $lab "$stage/isolation"
rtk proxy python -B tools/r02/idle_race.py $lab "$stage/expiry"
# Optional one-hour endurance run
rtk proxy python -B tools/r02/lifecycle.py $lab "$stage/long" update --seconds 3600
~~~

The app is the regular bundle. The lab permits additional clients and contains two distinct Desktop images. Comparison is for controlled measurements without the CPU cap. WindowRecovery builds a separate instrumented Desktop in a private copy and prints its stage directory. Keep that directory. [Publication reproducibility](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011/build/reproduction.md) describes differences in binary hashes. Preserve historical manifests.

## Verify two independent builds

Use two completed Release stages built with --tests and a trusted copy of the previous checkout's tools/r02 directory. The old verifier must match the old stage. The test starts an isolated owner and live terminal, updates the desktop and compares process creation times, generation, epoch, counter and output offset. When backend compatibility changes, add --rotate to exercise a second owner and return through the original client. Never select scripts from an untrusted build.

~~~powershell
rtk proxy python -B tools/r02/runtime_probe.py $oldStage $freshReport --previous-tools $trustedOldTools --next-stage $stage
~~~

## Repeat performance measurements

Reading recorded results requires no binaries. Repeating the measurements requires the original stage with app.json, lab, comparison and their manifests, plus the pinned FrameWitness.exe at $witness. Check [the identifiers](../../docs/evidence/IT-0011/perf/protocol.json). Windows Sandbox and Windows Graphics Capture must already be available.

~~~powershell
$trial = Join-Path $env:TEMP ("AL-measure-" + [guid]::NewGuid())
rtk proxy python -B tools/r02/measure.py $stage $witness T10 --trial $trial
if ($LASTEXITCODE) { throw 'T10' }
rtk proxy python -B tools/r02/measure.py $stage $witness P10 --trial $trial
if ($LASTEXITCODE) { throw 'P10' }
rtk proxy python -B tools/r02/summarize.py --trial $trial --save
rtk proxy python -B tools/r02/echo_blocks.py --trial $trial --save
~~~

The trial option uses a fresh directory. The save option writes summary.json or blocks.json. Otherwise the tools recompute and compare the stored result. For example, run `rtk proxy python -B tools/r02/summarize.py --trial docs/evidence/IT-0011/calibration/windows-01`. The original IT-0011 series used reserved UTC intervals and write-once records. Use a new protocol, paths, candidate ID and tool hashes for a new build.
