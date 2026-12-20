# Plans

Working plans and reviews. For the current structure read [Architecture](../ARCHITECTURE.md). For priorities read the [roadmap](../../ROADMAP.md).

Status is inferred from each plan's opening lines, the commits and the evidence on 2026-12-20. Check the plan itself before relying on it. Most plans are written in Polish.

## Open

Work or findings still open.

| Plan | What it covers |
|---|---|
| [PROJECT-REVIEW.md](PROJECT-REVIEW.md) | Project review of 20 Dec 2026: build, tests, architecture, UX/UI findings and decisions Q-1 to Q-4. |
| [UI-LAYOUT-REVIEW.md](UI-LAYOUT-REVIEW.md) | Layout and alignment review with findings LY-01 to LY-23 and decisions Q-L1 to Q-L3. |
| [RELEASE-BUILD-CACHE.md](RELEASE-BUILD-CACHE.md) | Faster Desktop builds (B0 to B6). Retention in B3 is done, partial cache reuse is still planned. |
| [TERMINAL-DAILY.md](TERMINAL-DAILY.md) | Goals and acceptance criteria D0 to D9 for AL as a daily Windows terminal. |
| [TERMINAL-DAILY-LUNA.md](TERMINAL-DAILY-LUNA.md) | Five assignments that implement TERMINAL-DAILY. |
| [UI-APPEARANCE-01.md](UI-APPEARANCE-01.md) | Theme, typography and workspace markers. Integration evidence and resume point are in the evidence folder. |
| [SETTINGS-WORKBENCH-01.md](SETTINGS-WORKBENCH-01.md) | Settings navigation, editing and preview. The first acceptance scenario passed, remaining pages follow. |
| [IT-0011C-IT-0024.md](IT-0011C-IT-0024.md) | Backlog graph from the tabbed version to release. The early items are done, the rest is open. |

## Delivered

Implemented. Kept as the record of intent.

| Plan | What it covers |
|---|---|
| [REVIEW-FIX-01.md](REVIEW-FIX-01.md) | Fixes after the 20 Dec review, executed in three threads. |
| [CONNECTIONS-01.md](CONNECTIONS-01.md) | Windows connection profiles, SSH panes and external RDP. |
| [DESKTOP-BUSY-FEEDBACK.md](DESKTOP-BUSY-FEEDBACK.md) | Busy-state feedback for Desktop operations. |
| [MODULEAPPS-SESSIONS.md](MODULEAPPS-SESSIONS.md) | Session control through ModuleApps, stages M1 to M4. The summary is docs/MODULEAPPS.md. |
| [RESOURCE-MANAGER.md](RESOURCE-MANAGER.md) | Resource manager and CPU budgets in Avalonia. |
| [SESSION-CONTINUITY.md](SESSION-CONTINUITY.md) | Saving, restoring and reconnecting sessions. |
| [AVALONIA-COMMAND-PALETTE.md](AVALONIA-COMMAND-PALETTE.md) | Command palette design. |
| [AVALONIA-HOME.md](AVALONIA-HOME.md) | AL Home design. |
| [AVALONIA-G2.md](AVALONIA-G2.md) | Execution plan M4 to M9 after G1. |
| [AVALONIA-G2V.md](AVALONIA-G2V.md) | Moving the mockup appearance into Avalonia. |
| [AVALONIA-G2V-V4-V7.md](AVALONIA-G2V-V4-V7.md) | Execution graph V4 to V7. Windows regression passed, hardware acceptance was left manual. |
| [AVALONIA-SESSIONS-S0-S4.md](AVALONIA-SESSIONS-S0-S4.md) | Full sessions S0 to S4 implementation graph. |
| [IT-0010B-IT-0011.md](IT-0010B-IT-0011.md) | Two iterations pairing AL with SoftwareGraph (also as HTML). |
| [IT-0011B-IT-0015.md](IT-0011B-IT-0015.md) | Execution plan IT-0011B to IT-0015: themes, ALC, panes and snapshots. |
| [IT-0011B.brief.md](IT-0011B.brief.md) | Brief for the IT-0011B desktop plan (scope in IT-0011B.scope.json). |
| [IT-0012-R1.md](IT-0012-R1.md) | Contract of style operations (capabilities in IT-0012-capabilities.json). |
| [IT-0015-P1.md](IT-0015-P1.md) | Workspace snapshot contract. |
| [IT-0017-R07.md](IT-0017-R07.md) | External extension on demand. |

## Reference

Studies and design notes. No pending work of their own.

| Plan | What it covers |
|---|---|
| [AVALONIA-MOCKUP-FLOW.md](AVALONIA-MOCKUP-FLOW.md) | How the mockup maps to Avalonia and what the native host decides. |
| [AVALONIA-SESSIONS.md](AVALONIA-SESSIONS.md) | Product model of a full session, agreed after V7. |
| [REPO-ARCHITECTURE-RESEARCH.md](REPO-ARCHITECTURE-RESEARCH.md) | Where to introduce MVVM and in what order to split code. |
| [REPO-DESKTOP-STUDY.md](REPO-DESKTOP-STUDY.md) | Preferences ownership and an MVVM pilot. The decision to approve is still open. |
| [REPO-RUNTIME-STUDY.md](REPO-RUNTIME-STUDY.md) | Moving projects without breaking session resume. |
| [REPO-STRUCTURE-REVIEW.md](REPO-STRUCTURE-REVIEW.md) | Repository structure and module boundaries. The proposed 35-project layout is now in AL.slnx. |
| [REPO-TREE.md](REPO-TREE.md) | Target tree for the 35-project layout. Implemented. REPO-TREE-FULL.txt and REPO-TREE-MAP.csv keep the pre-migration plan. |
