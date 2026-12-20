# Evidence

Records of experiments, acceptance runs and decisions. Folders are append-only history, so read them only when a document links to one. For the current design read [Architecture](../ARCHITECTURE.md).

Start with `results.md` in a folder. `gate.md` holds the decision where there is one. Older folders (IT-0001 to IT-0017, Avalonia) are written in Polish, the tasks of 20 Dec in English.

## Pilot and runtime decisions (18 Dec)

IT-0001 to IT-0008C: AL × SoftwareGraph/CodeGraph pilot, ConPTY and Job Object trials, the R00 decision.

| Folder | What it shows |
|---|---|
| [IT-0001](IT-0001/) | Reproduction and handoff. |
| [IT-0002](IT-0002/) | Review of results. |
| [IT-0003](IT-0003/) | Interaction, replay and dependencies. |
| [IT-0004](IT-0004/) | Controlled start and denial proof. |
| [IT-0005](IT-0005/) | Continuity confirmed, memory open. |
| [IT-0006](IT-0006/) | Control and test suggestions. |
| [IT-0007](IT-0007/) | Failure effects and result reliability. |
| [IT-0008](IT-0008/) | Phase A review and handoff. |
| [IT-0008B](IT-0008B/) | Separate AL and tool results. |
| [IT-0008C](IT-0008C/) | Combined result. AL/R00 accepted for feasibility on the tested Windows x64 setup (`gate.md`). |

## Headless runtime R01 and Avalonia terminal (18-19 Dec)

The static host, the broker and the first terminal window.

| Folder | What it shows |
|---|---|
| [IT-0009](IT-0009/) | Static headless host in managed and Native AOT. |
| [IT-0010](IT-0010/) | Single owner broker. |
| [IT-0010B](IT-0010B/) | Local broker for AL and SoftwareGraph. |
| [IT-0011](IT-0011/) | Terminal in an Avalonia window (RC06 reference build, PTY, lifecycle, performance). |

## Desktop capabilities (19 Dec)

One folder per iteration, each with `results.md`.

| Folder | What it shows |
|---|---|
| [IT-0011B](IT-0011B/) | Themes, window and ModuleApps session migration. |
| [IT-0011C](IT-0011C/) | Tabbed interface trial. |
| [IT-0011D](IT-0011D/) | Functional acceptance of IT-0011C and IT-0011D. |
| [IT-0012](IT-0012/) | Local AL Commands on Windows. |
| [IT-0012B](IT-0012B/) | AL Shell and real TUI routing. |
| [IT-0012C](IT-0012C/) | History and prompt trial. |
| [IT-0013](IT-0013/) | Windows adapter and resource operations. |
| [IT-0014](IT-0014/) | Four panes. |
| [IT-0015](IT-0015/) | Saving and restoring panes. |
| [IT-0016](IT-0016/) | Discovery, approval and GenericCLI. |
| [IT-0017](IT-0017/) | External Windows worker. |

## Avalonia migration (19 Dec)

Window frame, parity with the mockup and full sessions.

| Folder | What it shows |
|---|---|
| [AVALONIA-G1](AVALONIA-G1/) | Window frame and a real PowerShell tab. |
| [AVALONIA-G2](AVALONIA-G2/) | Main window, tabs, panes, Commands, settings and snapshots. |
| [AVALONIA-G2V](AVALONIA-G2V/) | Mockup appearance, stages V0 to V7. |
| [AVALONIA-SESSIONS](AVALONIA-SESSIONS/) | Full sessions S1 to S3 and per-area results (Budgets, Continuity, DailyTerminal, Dialogs, Explorer, Footer, Manager, Tree and more). |

## Tasks of 20 Dec

English, short, one `results.md` each.

| Folder | What it shows |
|---|---|
| [REPO-ARCHITECTURE](REPO-ARCHITECTURE/) | Reproduction of the architecture studies. |
| [CONNECTIONS-01](CONNECTIONS-01/) | Windows SSH and RDP. |
| [PROVIDER-RESUME-01](PROVIDER-RESUME-01/) | Provider conversation resume against a synthetic rollout. |
| [REVIEW-FIX-01](REVIEW-FIX-01/) | Fixes after the project review. |
| [SETTINGS-WORKBENCH-01](SETTINGS-WORKBENCH-01/) | Settings workbench acceptance. |
| [TERMINAL-LISTING-01](TERMINAL-LISTING-01/) | PowerShell listing responsiveness. |
| [UI-APPEARANCE-01](UI-APPEARANCE-01/) | Theme, typography and workspace markers. |
| [WORKSPACE-RETURN-01](WORKSPACE-RETURN-01/) | Returning to a workspace. |
| [DISK-HYGIENE-01](DISK-HYGIENE-01/) | Removing the causes of build output growth. |
| [UI-LAYOUT-REVIEW](UI-LAYOUT-REVIEW/) | Screenshots cited by the layout review (no text). |
