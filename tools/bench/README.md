# Compare real work in AL with a plain console

One command runs the same work in a terminal of AL's session host and in a plain console, alternating, and reports the
median of each side, the range and the ratio.

```powershell
rtk proxy python -B tools/bench/bench.py F:\Build\AL\bench
rtk proxy python -B tools/bench/bench.py F:\Build\AL\bench --runs 5 --threshold 1.05
```

The argument is a folder on the build drive. Each call works in a fresh folder `bench-<time>` under it: the builds, the
fixtures, `TEMP` and the host. That folder is removed after a comparison and kept, with its logs, when a measurement
fails. When a command fails, the log of its scenario there shows what the terminal printed last. The report stays beside
the folder as `bench-<time>.json` and `bench-<time>.md`.

The exit code is 0 for a comparison, 1 when `--threshold` is given and a median in AL is more than that many times the
median of the plain console, and 2 when a measurement failed.

## What is compared

| Scenario | Command in `cmd` |
| --- | --- |
| `dotnet-build` | `dotnet build` of `AL.SessionHost` into a fresh artifacts folder, without build servers |
| `git-status` | `git status` in a repository of 20,000 files with a few changes, or in `--repository` |
| `output` | `type` of a file of 100 MB with lines of 100 bytes |
| `npm-install` | `npm install --offline` of 40 local packages with their own cache. Skipped without `npm` |

Choose some of them with `--scenario`, which can be repeated. Each side gets one run that is not counted, then `--runs`
counted runs. Git status always gets at least 30 counted pairs. Who starts a pair alternates. The time runs from the Enter that starts the command until the shell has
printed the line after it. Starting the terminal is not counted.

The JSON contains each side's timings and the difference in seconds for each pair (AL minus plain). The median
difference has a two-sided 95% sign interval for six or more pairs. This interval assumes independent pairs from a
stable workload. Do not rely on it when other work causes sustained stalls or the measurements drift over time.

**In AL** is a `cmd` terminal that the session host creates, with the limits that the host gives a shell. The runner
reads it as the desktop does, frame by frame. It draws nothing.

**The plain console** is the same `cmd.exe` with the same arguments and prompt, in a pseudo console of the same
`conpty.dll` and `OpenConsole.exe` that AL ships, without a job object. The runner only reads its output and looks for
the end of the command. A `conhost` window was not chosen: it draws the text on screen, which the host of AL does not,
so it would favour AL. A redirected process was not chosen: the programs would not see a console. The ratio therefore
shows what the host of AL adds to ConPTY: the job, its limits, and the screen and history that it keeps. The cost of
drawing in the desktop is not part of it.

## Profile simultaneous terminals

Use `--live` for one or more bounded, synthetic workloads. Each starts a separate host. The runner opens one client and
one 120 × 30 CMD session per pane. It waits for every shell to print its own ready marker and for an idle read on
every client before taking a sample.

```powershell
rtk proxy python -B tools/bench/bench.py F:\Build\AL\bench --host F:\Build\AL\stage\app `
    --live idle-1 --live idle-8 --live idle-16 --live idle-32 `
    --live output-8 --live agents-16 --live focus-32
```

| Workload | Three-second schedule |
| --- | --- |
| `idle-1`, `idle-8`, `idle-16`, `idle-32` | Read each session continuously, including host timeouts |
| `output-8` | Each of eight shells prints 16 lines every 100 ms |
| `agents-16` | Each of 16 shells prints four progress lines every 250 ms. No AI service is contacted |
| `focus-32` | Time a plain echo every 100 ms in the first shell while each of the other 31 prints 16 lines every 500 ms |

Commands keep their scheduled count even when the host falls behind. Each command includes a separate end marker.
The result includes the actual elapsed time and the time from each write until the runner reads the frame with its
marker. JSON keeps the raw timings, frame and read counts, UTF-8 bytes of screen text runs, per-pane time to readiness
including the client handshake, managed allocation in the runner, and two process snapshots. Each snapshot separates
the host, runner and sum of CMD processes. CPU is cumulative processor time in milliseconds. Private bytes, handles
and threads are point samples. Shell totals exclude ConPTY helpers. The report lists median and nearest-rank p95
and p99. With a small sample the tails can equal the maximum.

The focus row reports the first shell separately from worker latencies in JSON. All clients consume frames, with
no window or visibility state. Testing a hidden pane, measuring time to paint after bringing it forward, or measuring
Desktop allocations requires a separate Desktop run. Screen text excludes protocol overhead, styling and history.
Use a transport trace for actual wire bytes. For comparisons use the same host image SHA-256 and environment, or
record both image hashes when comparing revisions. The commit field identifies the runner checkout before the build.
The `+local` suffix means the benchmark tools or session projects contained local edits.

## The build under test

By default the host is a Release build of the checkout, which starts with a JIT. For numbers that count, pass the folder
of a published Native AOT host, for example the `app` folder of a [local CI](../../tests/README.md#local-ci) package:

```powershell
rtk proxy python -B tools/bench/bench.py F:\Build\AL\bench --host F:\Build\AL\stage\app
```

The build needs ModuleApps and the pinned terminal core, see [Build and run AL](../../docs/guides/build.md). They are
found under `artifacts` of the checkout, or pass `--modules` and `--core`.

The runner has its own `AL_SESSION_INSTANCE` and its own folder, so the host and the data that you use are not touched.
The host admits only client programs that it knows, so the runner is built as `AL.SessionProbe.exe` and listed in the
`session.images` of that folder.

Measure on a computer that does nothing else. Close other builds and AL windows, and compare several calls before you
trust a difference of a few percent. The measured processes inherit an idle or below normal priority from the shell that
starts the command. The command warns then, and the report names it.
