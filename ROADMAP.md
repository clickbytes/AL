# AL’s Terminal roadmap

AL is a Windows x64 terminal that keeps your work alive. Shells run in a session host, so you can close the window, come back and find the same sessions, screens and panes. AL also runs AI agent CLIs on separate accounts.

GitHub Issues tracks priorities, ownership, dependencies and acceptance criteria. The [backlog index](https://github.com/clickbytes/AL/issues/127) links to the epics.

## What works today

- **Sessions that outlive the window.** Tabs, splits and saved layouts. A reopened window reconnects to its running shells. When the host is gone, AL shows the saved layout and starts fresh shells in it after your review.
- **Shells.** PowerShell, cmd, Git Bash, WSL and a shell of your own. PowerShell, cmd and Git Bash mark their prompts, so you can move between commands.
- **Agents.** Claude Code and Codex on separate accounts side by side, the state that each agent reports, a history of runs, and resume on the account that started a conversation.
- **Everyday tools.** Command palette, Explorer, find, themes, keyboard settings, SSH in a pane and RDP in the Windows client.
- **Limits.** A CPU limit for every terminal, with budgets that a screen or a session shares among its terminals.

## Milestones

| Milestone | Goal |
|---|---|
| [Foundation & Reliability](https://github.com/clickbytes/AL/milestone/1) | Verify terminal input, session recovery and resource limits under real workloads. |
| [User Experience](https://github.com/clickbytes/AL/milestone/2) | Make the interface predictable, accessible and usable in English and Polish. |
| [Developer Productivity](https://github.com/clickbytes/AL/milestone/3) | Coordinate agents, repositories, projects and repeatable terminal workflows. |
| [Product & Distribution](https://github.com/clickbytes/AL/milestone/4) | Deliver and validate the Windows package and define remote and extension capabilities. |

## How a milestone is accepted

- A milestone is accepted on a commit of `main` that passed `ci.ps1 -Full`: every test program in Debug and Release, the Native AOT publication and the Windows regression. The build machine runs these checks on `main` and posts the result on the commit. [Tests](tests/README.md#local-ci) describes them.
- A milestone closes after a trial in the running application. The record of the trial is in its epic.
- The preview release follows the [candidate guide](docs/guides/preview-candidate.md), the [acceptance record](docs/guides/preview-acceptance.md) and the [release inputs](docs/guides/release-inputs.md).
