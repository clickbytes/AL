# Windows x64 Preview candidate

The proposed product version is `0.1.0-preview.1`. This is a local acceptance build. The release manager records the source commit and SHA-256 for each candidate in the [iteration report](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/PREVIEW-01/results.md). Public distribution requires owner approval for the inputs and the completed Windows acceptance record.

## What to try

Open `app/AL.Desktop.exe` from the extracted directory. Start a shell, split the screen, run a command and close the window. Reopen the same copy and reconnect to the surviving process. After a host restart, review the saved layout and choose which processes to launch again. The host retains terminal history in memory.

Open the inspector to compare current usage, the applied CPU limit and the saved policy. Settings supplies the starting limit; session and screen budgets share capacity across their terminals. The command palette and Settings expose pane text size, keyboard shortcuts and workspace actions. [Workspace guide](workspace.md)

## Installation, upgrades and removal

Verify the archive against the candidate record, extract the entire ZIP into its own user-controlled directory, and keep the accompanying notices with the binaries. The ZIP is unsigned. Use an approved test environment and follow its software policy. The build host is Windows x64; support for specific Windows editions and builds awaits clean-machine acceptance.

Extract the next version alongside the previous one. Each extracted application directory has its own host namespace. To return to live terminals started by version A, reopen the original copy of A. Retain that directory and the workspace backup while testing B. The local developer installer has a separate path for registering compatible clients. Opening an older binary against modified user data requires the schema compatibility and rollback checks in the [acceptance record](preview-acceptance.md).

To remove an unused portable copy, finish its running terminals, close its windows and remove that extracted directory. User data is stored separately. Preserve it for migration or backup. Review data removal on a disposable account in the acceptance procedure.

## Report a problem

Provide the package SHA-256, Windows edition and build, shell and version, steps, expected behavior and observed result. For reconnect issues, record whether the Desktop window, session host or OS restarted. For a performance report include the grid, terminal count, CPU limits and whether the timing ends at a frame, a draw, or physical presentation. Use synthetic paths and terminal text for reproduction. Remove credentials, private hostnames, conversation identifiers and personal shell history from attachments.

## Maintainer verification

From the candidate source checkout, use an isolated build root and the pinned inputs in the [build guide](build.md). The following commands take an existing Release `--tests` stage, two new output directories and the full source commit. The packager produces a local ZIP and its checksum. The verifier extracts those exact application bytes and runs the two production probes there; six instrumented probes use the separately verified matching lab. Record both inventories and the actual outcomes.

```powershell
python -B tools/r02/Release/preview_package.py $Stage $Package --version 0.1.0-preview.1 --source-commit $Commit
$Zip = Join-Path $Package 'AL-0.1.0-preview.1-win-x64.zip'
$Sha = ((Get-Content (Join-Path $Package 'SHA256SUMS') -Raw) -split '\s+')[0]
python -B tools/r02/Release/preview_bom.py $Stage $Zip (Join-Path $Package 'bom.cdx.json') --nuget-cache $NugetCacheUsedForBuild
python -B tools/r02/verify_preview_zip.py $Zip $Sha $Stage $Acceptance --source-commit $Commit
```

Keep the source commit, tool revision, candidate archive, external SBOM, checksums and test reports together. Any change to distributed bytes creates a new candidate identity and requires verification of that artifact.
