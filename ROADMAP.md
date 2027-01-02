# AL’s Terminal roadmap

AL is a Windows x64 terminal that keeps your work alive. Shells run in a session host, so you can close the window, come back and find the same sessions, screens and panes. AL also runs AI agent CLIs on separate accounts.

Start with the [feature completion inventory](https://github.com/clickbytes/AL/issues/475) to find a tool or workflow, see what is available and open its acceptance checks. The [engineering checklist](https://github.com/clickbytes/AL/issues/460#issuecomment-8290779416) covers the underlying implementation and release trials.

GitHub Issues tracks priorities, ownership, dependencies and acceptance criteria. Each stage below is an epic.

## What works today

- **Sessions that outlive the window.** Tabs, splits and saved layouts. A reopened window reconnects to its running shells. When the host is gone, AL shows the saved layout and starts fresh shells in it after your review.
- **Shells.** PowerShell, cmd, Git Bash, WSL and a shell of your own. PowerShell, cmd and Git Bash mark their prompts, so you can move between commands.
- **Agents.** Claude Code and Codex on separate accounts side by side, the state that each agent reports, a history of runs, and resume on the account that started a conversation.
- **Everyday tools.** Command palette, Explorer, find, themes, keyboard settings, SSH in a pane and RDP in the Windows client.
- **Limits.** Ordinary shells start without a CPU cap. You can set limits for a terminal and share budgets across a screen or session.

## Stages

AL is treated as a large draft. The stages improve, simplify and ship what exists. New features wait.

| Stage | Goal |
|---|---|
| [0 · A clean base](https://github.com/clickbytes/AL/issues/420) | `main` holds all current work, and saved decisions cannot be lost by accident. |
| [1 · Everyday work](https://github.com/clickbytes/AL/issues/421) | Ordinary shells run without limits, more terminals fit, and the local CI guards the size of classes. |
| [2 · Large classes](https://github.com/clickbytes/AL/issues/422) | The largest classes get one responsibility each, and the UI kit becomes a project. |
| [3 · Foundation for modules](https://github.com/clickbytes/AL/issues/423) | Services have explicit owners, and commands and dock tools are contributions. |
| [4 · Features out of the window](https://github.com/clickbytes/AL/issues/424) | The main window is a frame, and features receive only what they use. |
| [5 · Projects and finishing work](https://github.com/clickbytes/AL/issues/425) | The compiler enforces boundaries, and optional features can be switched off. |

## How a stage is accepted

- A stage is accepted on a commit of `main` that passed `ci.ps1 -Full`: every test program in Debug and Release, the Native AOT publication and the Windows regression. The build machine runs these checks on `main` and posts the result on the commit. [Tests](tests/README.md#local-ci) describes them.
- An epic closes after a trial in the running application. The record of the trial is in its epic.
- The preview release follows the [candidate guide](docs/guides/preview-candidate.md), the [acceptance record](docs/guides/preview-acceptance.md) and the [release inputs](docs/guides/release-inputs.md).
