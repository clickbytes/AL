# Session catalogs across Windows host upgrades

[Desktop checks](quick.txt) exercise real SQLite catalogs in a temporary directory. They verify that an untagged root is skipped, a mapped legacy installation can still read its own saved sessions, and a delayed write from that installation changes neither the next catalog nor its last-workspace marker. A third installation starts empty. This covers the storage boundary independently of shell attachment.

[Two independently published Desktop builds](upgrade.json) used one compatible host and one continuously running shell. The counter advanced during the upgrade. This isolated probe tests live continuity. It does not open the user's workspace.

[Native regression](summary.json) includes [workspace layouts](workspace.txt) and [startup and recovery](snapshot.txt). [Window recovery](WindowRecovery.txt) exercises the installed application in a test instance. GUID-isolated probes use temporary storage. A same-directory host restart can still produce a generation mismatch. No OS reboot or forced termination of existing shells was part of this test.

## Interactive CLI regression

The compatible upgrade test above used the previous Desktop and the catalog-only build. The subsequent Windows job change generated a different runtime directory. Both launchers selected the new binary in build-only mode. Its catalog and last-workspace marker were absent before first launch.

The previous two-process job reproduced Node's spawn UNKNOWN (-4094) in PowerShell. Raising only the process cap allowed both version checks to finish. A Claude startup also peaked above 384 MiB. The final job allows 16 processes and 1 GiB. Separate extension tests reject a third process and a memory grant over 384 MiB. The automated terminal test launches a nested command through PowerShell without requiring provider installations.

[Local smoke test](cli.txt) used a temporary pinned test client with an isolated copy of the published host. In separate PowerShell terminals in the reported project directory, each installed CLI printed its version and launched interactively. The client checked the visible screen and live process count after eight seconds, then closed each test terminal. No model request, project approval or conversation resume was tested.
