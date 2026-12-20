# Windows Preview iteration 01

**Public release decision: NO-GO.** Internal Windows x64 candidate. No release, tag or merge.

## Latest internal candidate: preview.2

The exposure review on preview.1 found default access to experimental workers and extension terminal providers. Commit `4087671` gated discovery in the Desktop and operations on the host. Normal local terminals still work. Regression deliberately opts in only for the extension fixture. See the [Desktop reference](../../guides/desktop-reference.md#external-extensions).

| Preview.2 evidence | Result |
|---|---|
| Identity | Binary inputs at `dd3d1b8`. ZIP `AL-0.1.0-preview.2-win-x64.zip`, SHA-256 `dc659f35bb85e331949f092956d975924f4bf4eddc053b243ac45bc721660295`. Location: `F:\Build\AL\preview-01\followup\package`. Extracted executable: `followup/acceptance/extracted/app/AL.Desktop.exe`. |
| Native AOT | **PASS 8/8 twice** on separate extractions: two production EXE cases and six matching-lab cases per extraction. [First](followup.json), [repeat](followup-repeat.json). The earlier workspace timeout remains unexplained. |
| Default settings | **PASS** separate native host probe. Valid shared-worker, session-worker and provider requests were refused. The existing CMD and reservation count survived (`followup/extensions-default.log`). Explicit opt-in was exercised by both native extension regressions. |
| Continuity | **PASS 20/20** on the matched lab (same shell PID/birth and host generation, final counter 20); separate normal/crash/owner/update checks **PASS 4/4**. See `followup/continuity/`. |
| Managed | The first suite failed its protocol-frame-count expectation after introducing a new request. An intermediate fixture issued it after the deliberate end-of-stream. Corrected fixture in `847233a` exercises the feature before the malformed message and keeps the original core frame count. Product source is identical at `dd3d1b8` and `847233a`. Final **Debug 14/14**. **Release 13/14**, then **14/14** on an isolated complete rerun at the same revision. The first run failed to find a visible Explorer pane at synthetic 150% scaling. Its diagnostic window had a synthetic connected inventory and a disconnected real controller; the log did not establish the failure mechanism. Preserve this intermittent result separately from the native workspace timeout. Per-program logs in `followup/final-logs/` and `followup/repeat-logs/`. |
| Tools | Python **79/79**, Node **6/6** on the follow-up checkout. The SBOM with cache-verified archive hashes passed the CycloneDX 1.5 schema; SHA-256 `502403d31702e5953c46f6f951a2f7e26673652c775a072f7fa1de4879179a88`. |
| Outstanding | Clean VM, reboot, workstation display matrix, signed or approved unsigned distribution, legal rights, independent users and hosted CI. The one-hour and performance measurements below used preview.1. Both portable ZIPs remain internal. |

## Preview.1 identity

| Input | Value |
|---|---|
| Audit / build reference | `1cfd94fd7e26bc63bdc7cfc0b3d1dae625560252` / `bb91752709b55ba2d77e457553d26db251f480d0` |
| Candidate source | `efa41d07486b84c6082edc22f34557ad130d8822`, detached checkout |
| Packaging / strengthened verifier | `98f6999` / `bdf7674` |
| Archive | `AL-0.1.0-preview.1-win-x64.zip` |
| ZIP SHA-256 | `681351b551c59867f7b65dbb8506d9bbbf888b1301cdb57ecb1b82600663e34b`; repeat packaging of the same stage produced identical bytes |
| App / lab inventory SHA-256 | `7b2617e685fe900ead7f68482c955452734da40582e9c1b07aa2a4995561f257` / `4fc9d47c0f2c7d155cc957fffbbb4f4aa1010458b7bc74ce11400c0252bced58` |
| Reviewed draft SBOM SHA-256 | `45f9a11ff04546f052c594a7a3495508f0df601e0f3a7cf58ae5a92c22ca51f5` (`package-candidate/bom-reviewed.cdx.json`); passed official CycloneDX 1.5 schema validation. Verified all 27 cached NuGet archive hashes, recorded 27 upstream license declarations and matched six native files to upstream assets. Restore content hashes are separate. Post-link attribution and rights remain pending. |
| Build metadata | .NET SDK 10.0.403. The two production EXEs report file version 0.2.0.0, product version 0.2.0. Stage verified pinned Core and seven ModuleApps files. |
| Workstation | Windows 10 IoT Enterprise LTSC build 19044, i5-12600K (10 cores / 16 threads), 137,186,381,824 bytes RAM, PowerShell 7.6.6, Revision â€“ Ultra Performance. |

Local root: `F:\Build\AL\preview-01`. ZIP and sidecars in `package-candidate\`, executable in `acceptance\zip\extracted\app\AL.Desktop.exe`, matched lab separate in `candidate-stage\lab\`. Logs in `candidate-logs\`, `logs\` and `acceptance\`.

## Verification

| Trial | Expected | Outcome |
|---|---|---|
| Managed | All 14 console suites run in each configuration | **PASS 14/14 Debug, 14/14 Release**, zero build warnings/errors |
| Python | All tools pass | **FAIL** at reference (inspector punctuation); candidate **PASS 73/73**; expanded tools **PASS 79/79**. See baseline and candidate `tools-r02.log`, then `logs/integration-tools.log`. |
| Node | All mockup cases execute | **PASS 6/6**, zero skipped |
| ZIP / AOT | Verify 20 app files and matching lab; run two app and six lab probes | First extraction **8/8**; independent repeat on identical ZIP **7/8 FAIL**. Workspace timed out waiting for `P3-BUILD`; three isolated workspace repeats passed. A separately instrumented Desktop passed 10/10; each send had focus, write permission, idle controllers and an empty pending-input queue. No failing-state trace. Cause unresolved. See [first](candidate.json), [repeat](candidate-repeat.json), local `acceptance/workspace-repeat-{1,2,3}`, `workspace-rca/summary.json`. |
| Session continuity | Preserve host, CMD PID/birth and shell-local state; advance writer epoch | **PASS 20/20** fresh clients; final counter 20, writer epoch 41 (`acceptance/continuity.log`) |
| Lifecycle | Survive GUI detach/crash and compatible client replacement; distinguish owner loss | **PASS 4/4** separate six-second cases; replacement owner had empty inventory (`acceptance/lifecycle-*/result.json`) |
| One hour with Desktop closed | Same owner and shell, original process tree, advancing counter | **PASS** after 3,600.001 seconds. Counter advanced by 11,468. Returned GUI verified identities and all owned processes exited on request. `acceptance/soak/result.json`. |
| WindowRecovery | Restore layout and expected process relationships | **PASS** in diagnostic Desktop; `candidate-logs/window-recovery.log` includes image identity and a temporary-lab cleanup warning. OS reboot **NOT RUN**. |
| SQLite failure recovery | Preserve prior budget transaction and allow retry | **PASS** managed real SQLite fixture. Late terminal override insert was aborted; original session/screen/terminal policies survived reopening, next save succeeded. Also exercised SQLite page-limit exhaustion and corrupted-record fallback (`storage/results.txt`). |
| Upgrade / DB | Retain compatible host and recover saved catalog | [Two-stage installer](upgrade.md) retained the old host and client. [Managed catalog Aâ†’Bâ†’A and backup restore](database-rollback.md) passed for schema 3. Separate portable extraction uses its own host identity. |

## Performance

The initial five-host series for 2,048 files measured reference/candidate completion medians of **624.95 / 701.92 ms** (+12.3%, over the proposed +10% bound). Maxima were **1,245.27 / 906.33 ms**. The separately preregistered alternating sequence measured **374.93 / 358.19 ms**. Direction changes with run order; repeat on an independent controlled machine. These figures measure arrival of the completed client frame.

All 65 synthetic echo markers were drawn. Median **20.59 ms**, p95 **24.88 ms**, maximum **351.31 ms** to Avalonia draw; multi-session latency and physical presentation are separate trials. The single-session idle run recorded 81 samples across GUI, host, CMD and console. Median aggregate private memory **123.17 MiB**, p95 **126.42 MiB**. [Sampling protocol](performance-method.md). Local evidence in `acceptance/{reference-listing,listing,listing-pairs,echo,idle}`.

For 800 files, each build used a 198×45 grid and six formatted PowerShell listings. First submit to final draw was 318.4/332.2 ms (reference/candidate). Across the next five it was **254.6/270.9 ms median**, with 313.2/299.4 ms maxima. Both configurations used the existing cap.

The idle 1/4/8 matrix used one GUI displaying one CMD; the additional shells had authenticated client writers. Each condition had ten one-second samples. Median private memory was **122.61/142.97/170.59 MiB** and working set **132.34/175.47/236.95 MiB**. Median CPU as a fraction of total host capacity was **0.2894/0/0.1950%**; a zero one-second delta is below the sampling resolution. The first runner stopped at an unclassified system console process. The corrected trial verified paths and parentage, included its consumption and left the failure evidence in place. The instrumented lab used verified candidate host and Desktop bytes. See [measurements](measurements.json).

## Release gates

| Gate | State and next action |
|---|---|
| REL-01 Scope | Proposed scope recorded. Owner to confirm product version, supported Windows builds and SSH/RDP scope. |
| REL-02 Redistribution | **BLOCKED** pending owner license and documented rights/notices for exact third-party inputs. [Input ledger](../../guides/release-inputs.md) |
| REL-03 Package | Internal ZIP verified. Choose version/signing policy, add approved notices and retest final bytes. |
| REL-04 Recovery | Local lifecycle and managed transaction tests passed. Exact-RC reboot, bounded physical-volume exhaustion and interrupted GUI save outstanding. |
| REL-05 Daily terminal | Repeat native workspace probe failed. Actual mixed DPI and independent usability **NOT RUN**. |
| REL-06 Resources | Listing threshold missed on first comparison. Independent controlled repeat, multi-session latency and interactive/background policy outstanding. |
| REL-07 Trust and storage | [Source review](feature-exposure.md) found ordinary launch could advertise and run experimental worker/provider actions. P0 for preview.1. Complete failure handling and permissions acceptance. |
| REL-08 Installation and rollback | Two existing managed versions reopened schema 3. Clean Windows, cross-schema downgrade and full GUI rollback **NOT RUN**. Hyper-V inventory access was denied. [VM trial record](../../guides/preview-acceptance.md) |
| REL-09 CI | Local suites and workflows available; protected GitHub run **NOT RUN**. Requires approved Core input and reviewers. |
| REL-10 Release | **NO-GO**. Review all P0s against the final checksum before requesting a separate publication decision. |

The [product roadmap](../../../ROADMAP.md) records v0.1.x and v0.2 priorities.
