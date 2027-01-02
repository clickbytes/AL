# Window recovery integration test

`run.py` publishes an instrumented `AL.Desktop` into a private copy of an existing lab and exercises Unicode input, window resize, recovery after an output gap and Ctrl+C. The recorded results of the original run are in [the IT-0011 evidence](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011/integration/window-recovery/README.md).

## Run

Create a lab with `tools/r02/publish.py --tests`, then pass its `lab` directory:

~~~powershell
rtk proxy python -B tests/Integration/WindowRecovery/run.py "<stage>/lab"
~~~

The script prints the stage directory, the image digests and the report. The exit code is the exit code of the test window.

The runner copies the Desktop sources unchanged and records their hashes in `desktop-inputs.json`. It adds the private entry points and probes under `PrivateProbes` in that copy, then records the full source inventory in `test-inputs.json`. The recovery image accepts `--window-recovery`, `--screens` and `--resurrection`. The endurance runner adds `--soak` and records its expanded inventory in `soak-inputs.json`. These switches are compiled only into the private images. Use the [Windows regression](../../../tools/r02/regression.py) to verify the published Desktop image.

The shells of the scenario get the folder `profile` in the stage as their user profile, so their history does not reach your own file. The published copy of Desktop holds every project that Desktop references.

## Disk use

The stage is created under the process temp directory with the prefix `AL-WR-` and takes about 0.55 GiB. Set `TEMP` and `TMP` to a directory on the build drive before running.

| Outcome | What stays in the stage |
|---|---|
| Pass (exit code 0 and `result.txt` written) | `result.txt`, `publish.log`, `desktop-inputs.json` and `test-inputs.json`. The `lab`, `desktop`, `source`, `build` and `profile` directories are removed. |
| Failure, or `AL_KEEP_TEST_TEMP` set to any value | Everything, so the failure can be diagnosed. |

Cleanup waits up to 20 seconds for the private executables to become available. A persistent lock preserves the stage and reports the affected file. Review kept stages with `rtk proxy python -B tools/r02/prune.py --temp`. It lists idle `AL-*` directories in the temp directory, and `--apply` deletes them.

## Endurance runs

Use the [soak runner](../../../tools/r02/soak.py) on a disposable Windows account with a resource budget for the full trial. Start with a published tests stage and keep its `lab.json` beside `lab`. Set `$Lab` to that lab directory, `$Output` to an existing private directory on the build drive and `TEMP` and `TMP` to a temporary directory on that drive. Each invocation publishes an instrumented Desktop into a new private copy. The session host, fixture and dependency inventory come from the supplied lab.

~~~powershell
rtk proxy python -B tools/r02/soak.py $Lab --output $Output --mode smoke
rtk proxy python -B tools/r02/soak.py $Lab --output $Output --mode smoke --shell powershell
rtk proxy python -B tools/r02/soak.py $Lab --output $Output --mode pilot
~~~

The smoke check uses two ten-second windows with two terminals. The pilot uses twelve five-minute windows with eight terminals. Inspect the pilot results, then set `$PilotReport` to its `result.json` before running 96 five-minute windows with sixteen terminals.

~~~powershell
rtk proxy python -B tools/r02/soak.py $Lab --output $Output --mode day --pilot-report $PilotReport
~~~

The workload durations exclude compilation, setup and shutdown. A day run requires a completed pilot with matching lab, source, runner hashes and foreground shell. Each cycle briefly splits and closes a pane. A fixture started in CMD or Windows PowerShell must survive abrupt Desktop exits with the same host generation, session ID, PIDs and process start times. A newly attached writer must advance the epoch and a concurrent observer must remain read-only. The other shells are created for each cycle and closed before the abrupt exit.

The runner sends one input per active terminal per second. It waits for the fixture response in a Desktop draw event and checks that every background shell echoes a matching marker. The last 30 seconds of each full cycle are idle. Leave the test window visible and avoid interacting with it. Its draw callback measures application rendering only. A recreated layout without the original running process fails the continuity check.

Each `cycle-*.txt` records draw times in milliseconds and process samples about every five seconds. Sample fields are UTC ticks, phase, role, PID, start ticks, private bytes, working set bytes, handles and threads. The process set covers Desktop, SessionHost and the root shells. `result.json` preserves completed cycles, observed survivors and missed inputs. After warm-up it compares the first and last three comparable intervals per role and phase. A positive change requires investigation before classifying a leak.

Successful runs retain reports, manifests and the publish log. On failure, keep the printed stage private for diagnosis. Run `run.py --resurrect` separately to test the stalled UI and saved layout. Host loss, logout, physical display behavior and reboot need their own [acceptance trials](../../../docs/guides/preview-acceptance.md).
