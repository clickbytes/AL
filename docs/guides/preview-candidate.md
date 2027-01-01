# Windows x64 Preview candidate

Scheduled CI reports results. Publishing a preview to the [releases page](https://github.com/clickbytes/AL/releases) requires an explicit decision for the verified commit, tree and ZIP digest. See [local delivery](build.md#local-delivery) and the [acceptance record](preview-acceptance.md). Record the outcome for each trial against that exact package.

## What to try

Open `app/AL.Desktop.exe` from the extracted directory. Start a shell, split the screen, run a command and close the window. Reopen the same copy and reconnect to the surviving process. After a host restart, review the saved layout and choose which processes to launch again. The host retains terminal history in memory.

Open the inspector to compare current usage, the applied CPU limit and the saved policy. Settings supplies the starting limit; session and screen budgets share capacity across their terminals. The command palette and Settings expose pane text size, keyboard shortcuts and workspace actions. [Workspace guide](workspace.md)

## Installation, upgrades and removal

Verify the archive against the candidate record, extract the entire ZIP into its own user-controlled directory, and keep the accompanying notices with the binaries. The ZIP is unsigned. Use an approved test environment and follow its software policy. The build host is Windows x64; support for specific Windows editions and builds awaits clean-machine acceptance.

An extracted application directory has its own host namespace. Reopen the original copy of A to reconnect to its live terminals. Two installations under one Windows account still share saved data in `%LOCALAPPDATA%\AL`. In one Windows session a second launch can hand the request to the first Desktop process. Check the actual executable path and process ID before attributing a result to B.

Treat different ZIP digests, including development builds, as separate candidates. Use disposable Windows accounts or separate VM snapshots until the [two-version trial](preview-acceptance.md) proves that a specific pair can safely share data. Run both launch orders and A → B → A on synthetic data. This isolation is an operator procedure. Desktop does not enforce it. Keep the original ZIP and a verified offline backup for each candidate. There is no format migration.

To remove an unused portable copy, finish its running terminals, close its windows and remove that extracted directory. User data is stored separately. Keep it if you need a backup. Review data removal on a disposable account in the acceptance procedure.

### Offline backup and restore

Use the [backup tool](../../tools/backup/al_backup.py) from a source checkout with Python 3.11 or newer on Windows. The commands below use the original ZIP after checksum verification. Set `$Package` to that ZIP. Use a private local folder controlled by the original Windows user. Keep other users out of the parent directory. The inventory uses Windows DPAPI. Files retain their original protection, so some settings and metadata remain readable in the copy.

Finish all terminals and close Desktop and SessionHost before copying or restoring. Keep them closed throughout. The tool checks the standard executable names and detects source changes during copying. It cannot stop a renamed executable or a concurrent launch.

```powershell
$Data = Join-Path $env:LOCALAPPDATA 'AL'
$Backup = Join-Path $env:LOCALAPPDATA 'AL-backup-A'
python -B tools/backup/al_backup.py create --package $Package --data $Data --backup $Backup
python -B tools/backup/al_backup.py verify --package $Package --backup $Backup
```

The copy contains Workspaces, Desktop, Memory, Agents, Approvals, Connections and Recipes when present. SQLite journals are processed in staging. The tool checks database integrity, required columns, document headers, activity record sizes and access to the protected stores. It preserves and verifies the modification times in `Agents/runs` because AL uses them to expire and rank the history. Use NTFS for the backup and destination. Moving the backup through a service that rewrites timestamps can invalidate it.

Verification checks the protected inventory and file contents. Open the restored copy with the original build to confirm that AL can read the snapshots and encrypted decisions. Keep CLI login folders, repositories and external programs separately. Logs, developer artifacts and the optional Voice package are excluded. Running processes and their screen contents cannot be restored from this copy.

To restore, use the same Windows account and the exact ZIP recorded at creation. Review the saved permissions first. Restoring can reinstate previous approvals and sharing preferences. Choose a **new** destination with an existing parent directory.

```powershell
$Restored = Join-Path $env:LOCALAPPDATA 'AL-restored-A'
python -B tools/backup/al_backup.py restore --package $Package --backup $Backup --data $Restored --accept-saved-permissions
```

An existing destination is always refused. After a successful restore, keep the current data directory under a separate name and rename the verified restored directory to `AL` while the application is offline. Retain the previous directory until you verify the expected projects and decisions in the original build. If the second rename fails, put the previous directory back before launching AL. Never merge individual database files or start the application from a partial staging folder. See [the data compatibility issue](https://github.com/clickbytes/AL/issues/462).

## Report a problem

Provide the package SHA-256, Windows edition and build, shell and version, steps, expected behavior and observed result. For reconnect issues, record whether the Desktop window, session host or OS restarted. For a performance report include the grid, terminal count, CPU limits and whether the timing ends at a frame, a draw, or physical presentation. Use synthetic paths and terminal text for reproduction. Remove credentials, private hostnames, conversation identifiers and personal shell history from attachments.

## Maintainer verification

From the candidate source checkout, use an isolated build root and the pinned inputs in the [build guide](build.md). The following commands take an existing Release `--tests` stage, two new output directories and the full source commit. The packager produces a local ZIP and its checksum. The verifier extracts those exact application bytes and runs the two production probes there; six instrumented probes use the separately verified matching lab. Record both inventories and the actual outcomes.

```powershell
python -B tools/r02/Release/preview_package.py $Stage $Package --source-commit $Commit
$Zip = (Get-Item (Join-Path $Package 'AL-*-win-x64.zip')).FullName
$Sha = ((Get-Content (Join-Path $Package 'SHA256SUMS') -Raw) -split '\s+')[0]
python -B tools/r02/Release/preview_bom.py $Stage $Zip (Join-Path $Package 'bom.cdx.json') --nuget-cache $NugetCacheUsedForBuild
python -B tools/r02/verify_preview_zip.py $Zip $Sha $Stage $Acceptance --source-commit $Commit
```

Keep the source commit, tool revision, candidate archive, external SBOM, checksums and test reports together. Any change to distributed bytes creates a new candidate identity and requires verification of that artifact.
