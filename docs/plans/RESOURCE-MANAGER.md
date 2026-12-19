# Resource manager in Avalonia

Planning baseline at ee8cd94 · [Windows evidence](../evidence/AVALONIA-SESSIONS/Budgets/results.md) · [Current window](../evidence/AVALONIA-SESSIONS/Budgets/window.png)

The existing window groups sessions by a project label. It saves CPU policies in SQLite and applies them explicitly to linked live terminals. It does not automatically rebalance or enforce a project total.

## RM1–RM3 implementation checkpoint

The manager now retains per-session drafts in memory, loads selected snapshots on demand and displays a searchable project tree with Open and Saved filters. Screen rows focus their matching fields. The editor compares proposed caps with host readings, marks shared terminals and reports unused CPU. Host readings refresh on selection, explicit refresh and apply.

Project selection currently folds a branch. Project-wide summaries, a detailed per-share explanation and a full keyboard and theme audit remain open. Next implement RM4 with a review of cap increases and partial outcomes, then RM5. See [Windows checks and captures](../evidence/AVALONIA-SESSIONS/ResourceTree/results.md).

## Proposed interaction

Open the manager from Resources, the palette or the active session menu. The session menu selects the originating session, including when reusing an existing manager. Keep one window with two resizable columns.

~~~text
Projects & sessions                 Build · Open             Refresh
[Search projects or sessions]       Project   [AL             v]
All | Open | Saved                  CPU budget for session   [8   ] %
v AL                                Screen       Budget   Plan   Host
  v Build            Open           Editor       [    ]   4%     5%
    Editor           1 terminal     Tests        [2   ]   2%     5%
    Tests            1 terminal       pwsh 1428           2%     5%
  > Docs             Saved
> Unassigned                        Planned 6% of 8% · 2% unused
                                    [Save policy] [Review changes]
~~~

- Project selection lists its sessions, open state, last saved time and available CPU readings. A project is a grouping label in the first release. No project ceiling or filesystem ownership is implied.
- Session selection opens all screens. Screen selection focuses its row and expands terminal details. Show the terminal name first, PID second. Highlight repeated views of one terminal. Keep the summary and actions visible while scrolling.
- Saved sessions expose the last compatible layout, editable policy and Resume. Never show an old PID or cap as live. For a missing layout, show the reason and disable Resume. Resume as observer and require explicit control before applying.
- Distinguish saved, edited, planned and host-confirmed values. Blank means inherit or omit. Removing the last applicable budget leaves the current cap untouched. Explain this before saving. Offer an explicit reset separately. Warn before discarding edits on selection, refresh or close.
- Review lists only affected terminals, old and new caps, shared views and increases. Apply rechecks the reviewed layout and permissions. A failure shows confirmed, failed and unattempted terminals. Refresh before retry. Never acquire control automatically.

## Delivery graph

~~~mermaid
flowchart TD
    A[RM1 Selection and stable identities] --> B[RM2 Project and session tree]
    A --> C[RM3 Allocation and live readings]
    B --> D[RM4 Review and apply]
    C --> D
    D --> E[RM5 Resume and layout changes]
    E --> F{Windows acceptance}
    F --> G[Optional host-managed budgets]
    F --> H[Optional usage history and memory]
~~~

All desktop paths below are relative to src/AL.Desktop. Each stage ends with a runnable build.

| Stage | Files and responsibilities | Acceptance |
|---|---|---|
| RM1 | Extract BudgetSelection and BudgetDraft from BudgetWindow.cs. Use workspace and snapshot screen IDs from TerminalWindow.Budgets.cs LiveBudgets and TerminalWindow.Snapshots.cs CaptureMainWindow. Keep WorkspaceBudgetStore.cs in AL.Workspaces compatible with existing policies. | Duplicate names, renamed screens, reordering and two windows preserve the right draft. Saving one session leaves the other untouched. |
| RM2 | Extract BudgetNavigator.cs from BudgetWindow.LoadAsync and Select. Reuse catalog names and OpenCatalogEntryAsync. Wire preferred ID through TerminalWindow.SessionTabs.cs, TerminalWindow.Resources.cs and TerminalWindow.Commands.cs. Load saved details on demand, discard late responses. | Keyboard navigation, filtering, unassigned project, empty state, saved-only session, long names and 100 saved sessions. No shell starts on selection. |
| RM3 | Keep CpuBudgetPlanner.Plan pure. Add allocation reasons, unused budget and unique counts. Extract BudgetReadings.cs using SessionController.BudgetCpuAsync for authorized reads. Show missing or stale data explicitly. | 8% over two terminals with a 2% override gives 4% + 2%. Duplicated panes count once. Unlinked panes get no share. Enforce 0.01% precision and the current 5% terminal maximum. |
| RM4 | Extract BudgetReview.cs and typed per-terminal results from TerminalWindow.Budgets.cs ApplyBudgetAsync. Bind BudgetWindow.PerformAsync to the reviewed plan. Retain host checks in AL.SessionHost/OwnedSession.cs. | Reject changed identity, epoch, ownership, cap or layout before writing. Lower caps first. Inject disconnection after one success and show partial progress. Confirm final caps by reading the host. |
| RM5 | Compare saved policy and current membership on resume, split, close and reconnect. Invalidate outdated previews in TerminalWindow.Budgets.cs. Offer Recalculate and review. | No silent write on restore or ownership change. Adding a third process changes the preview. Only explicit confirmation changes the host. |

## Verification and handoff

1. Extend tests/Unit/AL.Desktop.Tests/BudgetChecks.cs and tests/Unit/AL.Workspaces.Tests/Program.cs for each stage. Cover stable IDs, rejected input, missing data and policy round trips.
2. Extend WorkspaceSnapshotProbe.Budgets.cs on an isolated host. Keep the eight-process and stale-writer cases. Add saved-only editing, split panes, shared views, two windows and a second client taking control.
3. Capture open, saved, denied and partial states at 720×480 and 1280×720, with light and dark themes and 100% and 150% scaling. Verify keyboard focus and that actions remain visible.
4. Run the existing Desktop, command, workspace, DPI, mockup and packaging checks. Run all eight Windows package probes and WindowRecovery. Record screenshots, results and the next step beside the existing evidence before updating the SoftwareGraph handoff.

RM2 and RM3 can run in parallel after RM1. The UI owner edits BudgetWindow.cs. The allocation owner delivers pure models and tests. The integrator owns host interaction and regression evidence. Start with RM1 and RM2 for the first visual review.

Dynamic aggregate caps require a host design for membership, overlapping groups, authority and failure recovery. Treat memory limits separately because enforcement can disrupt processes. Neither is required for the first visual release.
