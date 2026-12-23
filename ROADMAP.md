# AL’s Terminal roadmap

The current product target is a Windows x64 terminal you can close at the end of the day and reopen in the same workspace. Sessions contain screens, screens contain panes, and a pane can reconnect to a terminal owned by the session host.

| Priority | What works today | Next milestone | How we will know |
|---|---|---|---|
| 1. Return to work | AL restores layouts and reconnects to surviving shells. A missing process can be started again after review. | Verify recovery through an actual Windows restart. | The same screens, splits and focused pane return. The user can distinguish a new process from a surviving one. |
| 2. Terminal responsiveness | History is paged. Long PowerShell listings have been measured in the client and the rendered Desktop. | Identify the largest avoidable delay under a reproducible workload. | Compare first output, final draw and concurrent typing latency before and after the change under the same CPU limit. |
| 3. Agent accounts and conversations | AL starts Claude Code and Codex on separate accounts, shows the state of each agent, records every run and resumes its conversation on the account that started it. | Accept the whole path with real accounts ([#11](https://github.com/clickbytes/AL/issues/11)). | Two accounts of each CLI run side by side without a sign-out, and every pane returns to its account after a Desktop restart and after a host replacement. |
| 4. Everyday navigation | Explorer, the command palette and session tabs expose workspace actions. SSH opens in a pane and RDP opens in the Windows client. | Make common session, screen and pane operations discoverable from the keyboard. | A user can find an action by name, see its target and understand why it is unavailable. |

The [ModuleApps integration](docs/MODULEAPPS.md) describes the boundary between session control and terminal I/O.

## Windows Preview release track

The [internal candidate guide](docs/guides/preview-candidate.md) covers installation and artifact verification. The [first iteration report](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/PREVIEW-01/results.md) records gate evidence and the outstanding owner decisions.

The proposed first public package is **0.1.0-preview.1** for Windows x64. Close a terminal window and its host can keep the processes alive. After host loss, the saved layout and available working-directory metadata help the user explicitly start replacements. The terminal must work offline without AI, an account, MCP, PULSE or SoftwareGraph.

The independent audit used `1cfd94f`. The Preview iteration starts at `bb91752`, which adds pane shortcuts and inherited CPU budgets. Earlier R, IT, SG and CG identifiers continue in the [research roadmap](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/ROADMAP.md). Package version, transport protocol, workspace schema and extension ABI each have their own compatibility rules.

| Priority | Candidate scope | Evidence required |
|---|---|---|
| P0 | Portable local terminal, tabs, splits, clipboard, find, themes, resource limits, live reconnect and reviewed recovery | All ten gates below on their applicable candidate artifacts |
| P1 | Windows OpenSSH session and external RDP launch | Include in advertised support only after platform and failure-path acceptance |
| P2 | Provider conversation resume, public worker SDK, automation, PULSE, Linux and remote hosts | Independently gated in later versions |

| Gate | Decision or acceptance |
|---|---|
| REL-01 Scope | Owner confirms package name, Windows editions/builds and advertised features. Proposed matrix is x64 Windows with ConPTY, clean installation, and physical 100/150/200% and mixed DPI checks. Record actual OS builds separately. |
| REL-02 Rights | Complete the [release input ledger](docs/guides/release-inputs.md) and obtain the owner's distribution and signing decisions. |
| REL-03 Package | Build the exact revision and assemble only the end-user app, quickstart, licensed notices and release manifest. Record the ZIP hash and SBOM. |
| REL-04 Recovery | Verify GUI close/crash, host loss, interrupted saves, 20 detach/reconnect cycles, one hour of use, and an actual Windows VM reboot with saved layout, focus and CWD. |
| REL-05 Daily use | Verify PowerShell and CMD, Unicode clipboard, substantial output, Vim, resize, cancellation, focus, splits, keyboard and mixed DPI on Windows. |
| REL-06 Performance | Record environment, grid, workload, shell, font and caps for 1/4/8 sessions. Proposed input-to-draw median ≤50 ms and p95 ≤100 ms. Compare 2048-file and 800-file listings separately; proposed ceiling is a 10% median regression on equivalent runs. Report sample size, median, p95 and max. |
| REL-07 Data and permissions | Confirm existing identity, writer and bounded-input enforcement, storage failure handling, and experimental worker availability against the declared scope. |
| REL-08 Install and upgrade | Start on a fresh supported machine without developer tools. Check compatible/incompatible running hosts, A/B upgrade, rollback and data retention on uninstall. |
| REL-09 Evidence | Record commit, tool versions, stage/ZIP hashes and outcomes. Run every console suite in Debug and Release, Python, Node, the AOT regression cases and lifecycle checks. Label unexecuted cases NOT RUN. |
| REL-10 Owner decision | Complete P0 and 3–5 independent usability trials, document known issues, obtain final GO and publish an immutable prerelease. Recheck the delivered artifact after signing or repackaging. |

REL-02 precedes public packaging. Recovery, daily use, resource and permissions work can proceed locally. Installation acceptance needs the candidate package. CI can start early; final evidence binds to the release inputs and delivered bytes. Open P0 gates keep the release on hold. Use the [Windows acceptance record](docs/guides/preview-acceptance.md) for clean-machine, recovery and upgrade trials.

| Proposed version | Delivery and exit condition |
|---|---|
| 0.2 Workspace | Stable workspace IDs, import/export without secrets and tested migrations across at least two workspaces. Optional history persistence requires consent and retention controls. |
| 0.3 AI Terminal | In `main`: one adapter per CLI, separate accounts, agent states, run history and resume. Open: acceptance with real accounts ([#11](https://github.com/clickbytes/AL/issues/11)) and the `al` command inside a terminal ([#14](https://github.com/clickbytes/AL/issues/14)). |
| 0.4 Resource Governor | Verify CPU, process and memory budgets at 1/4/8 terminals and preserve interactive responsiveness. Larger trials depend on changed admission policy. |
| 0.5 Connectivity | SSH reconnect and host-key decisions, verified transfers and cancellation, and external RDP. |
| 0.6 Extensions | Versioned worker permissions, quotas, install/upgrade and failure isolation before SDK publication. |
| 0.7 Automation | Read-only capabilities first; reviewed writes, audit, cancellation and idempotence before enabling automation. |
| 0.8 Research integration | Optional PULSE/LAB provider with an agreed lifecycle and data boundary. |
| 0.9 Cross-platform preview | Linux x64 PTY, IPC and display acceptance on its own matrix. |
| 1.0 Stable Windows | RC, upgrade and rollback, documented support, long-run and security acceptance; zero open P0/P1 in claimed scope. Research and Linux can ship independently. |
| 1.x | Compatible SDK, distribution and validated host integrations. |
| 2.x hypothesis | Distributed hosts require a separate trust model and authenticated transport. Revisit after 1.x. |

## Evidence for the next iteration

- [Workspace recovery](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/WORKSPACE-RETURN-01/results.md) records the host-replacement trial and the remaining Windows reboot check.
- [Terminal listing latency](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/TERMINAL-LISTING-01/results.md) gives the workload and timings for comparing rendering and input latency.
- [Provider resume](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/PROVIDER-RESUME-01/results.md) records what Codex and Claude confirmed and what still needs an interactive check.
