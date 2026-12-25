# AL’s Terminal roadmap

AL is a Windows x64 terminal that keeps your work alive. Shells run in a session host, so you can close the window, come back and find the same sessions, screens and panes. AL also runs AI agent CLIs on separate accounts.

This page says what is done and what comes next. A plan is an epic on GitHub with acceptance criteria and a way to verify each task.

## What works today

- **Sessions that outlive the window.** Tabs, splits and saved layouts. A reopened window reconnects to its running shells. When the host is gone, AL shows the saved layout and starts fresh shells in it after your review.
- **Shells.** PowerShell, cmd, Git Bash, WSL and a shell of your own. PowerShell, cmd and Git Bash mark their prompts, so you can move between commands.
- **Agents.** Claude Code and Codex on separate accounts side by side, the state that each agent reports, a history of runs, and resume on the account that started a conversation.
- **Everyday tools.** Command palette, Explorer, find, themes, keyboard settings, SSH in a pane and RDP in the Windows client.
- **Limits.** A CPU limit for every terminal, with budgets that a screen or a session shares among its terminals.

## Milestones

| | Milestone | Goal | State | Plan |
|---|---|---|---|---|
| 1 | Clear interface | One name for each thing, one way to each action, and pages that look alike. | Done. | [#83](https://github.com/clickbytes/AL/issues/83) |
| 2 | Agents accepted | Two accounts of each CLI work side by side in the running application, through sign-in, restart and resume. | Built. The trial with real accounts is open. | No open plan |
| 3 | Daily use | AL is installed, updated and used every day without the source checkout, and a failure leaves a record. | Next. | No open plan |
| 4 | First public preview | A preview for Windows x64 is published and passes its ten release gates. | The build machine publishes the package. The trials on a clean machine, signing and a license are open. | No open plan |
| 5 | AL Shell | The `al` command controls AL from inside a terminal, and scripting is decided. | Shell adapters and prompt marks are built. The command and the decision are open. | No open plan |

The milestones are worked in this order. A defect found in an earlier one comes first.

Open issues outside the milestones: suggestions of AL ([#113](https://github.com/clickbytes/AL/issues/113)) and Git Bash after Ctrl+C ([#116](https://github.com/clickbytes/AL/issues/116)).

## Later

These have no plan yet. Each gets an epic when it becomes the next milestone.

- SSH reconnect, host keys and file transfer.
- A public SDK for extension workers, with permissions and quotas.
- Automation, with read-only capabilities first.
- Linux.

## How a milestone is accepted

- A milestone is accepted on a commit of `main` that passed `ci.ps1 -Full`: every test program in Debug and Release, the Native AOT publication and the Windows regression. The build machine runs these checks on `main` and posts the result on the commit. [Tests](tests/README.md#local-ci) describes them.
- A milestone closes after a trial in the running application. The record of the trial is in its epic.
- The preview release follows the [candidate guide](docs/guides/preview-candidate.md), the [acceptance record](docs/guides/preview-acceptance.md) and the [release inputs](docs/guides/release-inputs.md).
