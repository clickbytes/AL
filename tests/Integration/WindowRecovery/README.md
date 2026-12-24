# Window recovery integration test

`run.py` publishes an instrumented `AL.Desktop` into a private copy of an existing lab and exercises Unicode input, window resize, recovery after an output gap and Ctrl+C. The recorded results of the original run are in [the IT-0011 evidence](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011/integration/window-recovery/README.md).

## Run

Create a lab with `tools/r02/publish.py --tests`, then pass its `lab` directory:

~~~powershell
rtk proxy python -B tests/Integration/WindowRecovery/run.py "<stage>/lab"
~~~

The script prints the stage directory, the image digests and the report. The exit code is the exit code of the test window.

The shells of the scenario get the folder `profile` in the stage as their user profile, so their history does not reach your own file. The published copy of Desktop holds every project that Desktop references.

## Disk use

The stage is created under the process temp directory with the prefix `AL-WR-` and takes about 0.55 GiB. Set `TEMP` and `TMP` to a directory on the build drive before running.

| Outcome | What stays in the stage |
|---|---|
| Pass (exit code 0 and `result.txt` written) | `result.txt`, `publish.log`, `desktop-inputs.json` and `test-inputs.json`. The `lab`, `desktop`, `source` and `profile` directories are removed. |
| Failure, or `AL_KEEP_TEST_TEMP` set to any value | Everything, so the failure can be diagnosed. |

Remove kept stages with `rtk proxy python -B tools/r02/prune.py --temp`. It lists idle `AL-*` directories in the temp directory, and `--apply` deletes them.
