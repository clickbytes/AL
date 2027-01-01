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
counted runs. Who starts a pair alternates. The time runs from the Enter that starts the command until the shell has
printed the line after it. Starting the terminal is not counted.

**In AL** is a `cmd` terminal that the session host creates, with the limits that the host gives a shell. The runner
reads it as the desktop does, frame by frame. It draws nothing.

**The plain console** is the same `cmd.exe` with the same arguments and prompt, in a pseudo console of the same
`conpty.dll` and `OpenConsole.exe` that AL ships, without a job object. The runner only reads its output and looks for
the end of the command. A `conhost` window was not chosen: it draws the text on screen, which the host of AL does not,
so it would favour AL. A redirected process was not chosen: the programs would not see a console. The ratio therefore
shows what the host of AL adds to ConPTY: the job, its limits, and the screen and history that it keeps. The cost of
drawing in the desktop is not part of it.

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
