# Runtime, handoff and evidence

## Runtime and earlier experiments

[AL.Runtime](../../src/Modules/AL.Runtime/) runs two statically linked modules and a local broker. Both managed and Native AOT builds support `status` and `measure`. Run `AL.Runtime.exe diagnose ipc` to check the R01 broker. Desktop and SessionHost use the same ModuleApps abstractions for list, attach, claim, take, detach and close. A static adapter preserves the authenticated v1 protocol. PTY frames and input stay on the terminal transport. See [the migration report](../../docs/evidence/IT-0011B/refactor.md). See the [runtime guide](../../src/Modules/AL.Runtime/README.md), [authorization and recovery tests on clean Windows](../../docs/evidence/IT-0010B/results.md) and [G1 scope](../../docs/evidence/IT-0010B/gate.md).

An earlier [ConPTY experiment](../../docs/evidence/IT-0008C/detach/results.md) kept a shell alive for 30 minutes across 31 client visits. After long gaps, clients recovered the screen even when some history bytes had expired. The [R00 decision](../../docs/evidence/IT-0008C/gate.md) records memory allocation denials separately from the historical peak threshold that remained above target.

## Resume development with SoftwareGraph

AL pilots [SoftwareGraph for ENTAGLE](../../docs/SOFTWAREGRAPH.md) to connect requirements, code and test evidence. Use PowerShell 7, .NET SDK 10 and RTK from the AL root. Reading the handoff does not require a CodeGraph index.

~~~powershell
$art = "$env:TEMP/AL-resume-$([guid]::NewGuid())"
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path $art
if ($LASTEXITCODE) { throw 'SoftwareGraph build failed' }
$cli = "$art/bin/SoftwareGraph/release/SoftwareGraph.dll"
$packet = rtk proxy dotnet $cli handoff . docs/handoffs
$code = $LASTEXITCODE
if ($code) { $packet; throw "Handoff failed with exit code $code" }
($packet | ConvertFrom-Json).brief
~~~

Capture `$LASTEXITCODE` immediately. In a wrapper script, print the result and use `exit $code` to preserve the native exit code. PowerShell can otherwise report 1 for an application exit code of 3.

`CURRENT` means the declared inputs match the recorded handoff. For `STALE` or `MISSING`, the tool lists differences and hides the brief. Follow the [manual recovery procedure](../../docs/evidence/IT-0011/results.md). Preserve line endings when copying files. The [local handoff store](https://github.com/clickbytes/SoftwareGraph#readme) is unsigned. The [IT-0011 review](../../docs/evidence/IT-0011/handoff/results.md) and [earlier blind review](../../docs/evidence/IT-0008C/handoff/results.md) show how to identify the right starting point without chat history.

## Verify the evidence

Use Python 3.11 or later with `psutil` on Windows x64. An audit exit code of 0 means the records are consistent, including records of failed experiments. Repeating a workload has separate prerequisites.

| Check | Command or procedure |
|---|---|
| [R02 evidence and delivery](../../tools/r02/README.md) | `rtk proxy python -B tools/r02/verify.py --archive` · add `--app artifacts/IT-0011/app` to compare the original RC06 files |
| R01 b9 publication, CLI and IPC comparison, memory and Sandbox | `rtk proxy python -B tools/r01/verify_it10b.py` |
| Archived runtime after source changes | b9 · `rtk proxy python -B tools/r01/verify_it10b.py --archive` · b4 · `rtk proxy python -B tools/r01/audit.py --archive` |
| Updated [R00 decision](../../docs/evidence/IT-0008C/gate.md) | `rtk proxy python -B docs/evidence/IT-0008C/review/combined-final.py` |
| Historical IT-0008 results, including OPEN and FAIL | `rtk proxy python -B tools/r00/audit.py` |
| Full SoftwareGraph suite, including controlled process tree startup | `rtk proxy python -B tools/SoftwareGraph/verify_all.py` · [Dependencies](../../docs/evidence/IT-0008/sg/results.md) |
| AL builds and new measurements | [Baseline](../../docs/evidence/IT-0008/al/results.md) · [Single session](../../docs/evidence/IT-0008/combined/results.md) · [Allocation retry](../../docs/evidence/IT-0008/retry/results.md) |
| Native executable without a shared .NET installation | `rtk proxy python -B tools/aot-offline/replay.py` · [Windows Sandbox](../../docs/evidence/IT-0008B/aot/results.md) |
| Live terminal with a paused reader | `rtk proxy python -B spikes/AL.LiveIpcProbe/replay.py` · [IPC results](../../docs/evidence/IT-0008B/ipc/results.md) |

## Further reading

- [R01 decisions](../../docs/adr/R01.md) cover the broker, limits, errors and trust boundaries.
- [Task reservations](https://github.com/clickbytes/SoftwareGraph/blob/main/Reservations/README.md) prevent an earlier task revision from submitting a result.
- [R00 decisions](../../docs/adr/R00.md) cover ConPTY, Job Objects, ownership, VT, transport and Native AOT.
- [CG07](../../docs/adr/CG07.md) explains the CodeGraph CLI choice and when to reconsider the SDK, a fork or a submodule.
- [Handoff comparison](../../docs/evidence/IT-0008/handoff/results.md) documents how to resume work without chat history.
- [Project rules](../../AGENTS.md) cover coordination. The [engineering rules](engineering.md) cover SOLID and single responsibility.
