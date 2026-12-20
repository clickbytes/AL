# REL-08 workspace catalog reopen and backup trial

The existing managed Release outputs for A (`bb91752`) and B (`efa41d0`) supplied their own AL.Workspaces and SQLite libraries to four separate PowerShell processes. Each process checked the path of its loaded AL.Workspaces assembly. All operations used a newly created database on F:.

| Phase | Observed result |
|---|---|
| A creates a named workspace | PASS. One entry named `A original` existed under the expected UUID. |
| B opens A's database and renames the entry | PASS. B read the original name and wrote `B edited`. |
| A reopens the same database after B | PASS. A read B's change and wrote `A reopened` under the same UUID. |
| A opens a restoration of the pre-B backup | PASS. A read `A original` in a separate restored database. The source backup's SHA-256 remained unchanged. |

SQLite reported schema 3 and `PRAGMA integrity_check = ok` at each step. Python's SQLite backup API made the pre-B backup and restored it to a new file. The shared database remained in place for the A→B→A sequence. This demonstrates same-schema catalog compatibility and recovery of that catalog entry from a backup. Schema downgrade, complete profile backup, ZIP-based GUI rollback, physical restart and clean-machine acceptance remain untested by this trial.

| Input | SHA-256 |
|---|---|
| A AL.Workspaces.dll | `fb2e3661dedfe778328d1b45e4a6e557401e50666cf9625b9c383eca78d2cde4` |
| B AL.Workspaces.dll | `1b21dae78721014ffb45903cea8a717fcad1c2318c3a9c3ebcdf498d21fa72ad` |
| Pre-B SQLite backup | `b4125b4fde19ce1a1e922c81e916ca21b89d3640296e0e27be7173032f28583e` |

Local command: `rtk proxy python -B F:/Build/AL/preview-01/database-rollback/trial.py`. The process IDs, assembly paths, UUID, names and hashes are recorded in `F:/Build/AL/preview-01/database-rollback/c5a742f1f1c34c02a5e531a91b91887e/results.json`.
