# AL's Terminal mockup

A clickable mockup of the target window, written in plain HTML, CSS and JavaScript. Open `index.html` in a browser. There is nothing to install or build, and it makes no network requests.

**This is a proposal, not the product.** Every session, process, host, lab, figure and file name is made up. No shell runs, no limit is enforced and nothing connects to anything. The shell answers a few fixed commands, and Ask AL follows fixed rules instead of a model. Type `help` in a PowerShell pane to see what the shell understands.

## What to try

The light bar at the top belongs to the mockup. It is not part of AL. It switches between windows, and **Make it happen** triggers events that are hard to cause by hand.

| Action | What it shows |
| --- | --- |
| Type `stress` in PowerShell 7 | A session that wants more CPU than its limit and is held there |
| Click the Claude Code pane and wait four seconds | AL notices that the work changed from coding to research and offers matching limits |
| Press **Take control** on Codex | One writer, any number of observers |
| Drag a pane header onto another pane | Panes swap places and the sessions do not notice |
| Open **Resources** and drag a block edge | Domain limits as shares of the whole computer |
| `Ctrl+Shift+Space`, then `resources.domain("research").cpu.limit = 12%` | A typed command with a preview before it runs. Separate several with `;` |
| `Ctrl+Shift+A`, then `I need to focus now` | Ask AL proposes commands and waits for approval |
| `Ctrl+Shift+F`, then `passed` | Search in the lines a terminal keeps |
| Open **Connections** and connect to `lab01`, then `build-02` | A new host, and a host whose key has changed |

Events in **Make it happen**:

| Event | What it shows |
| --- | --- |
| **Second window takes over** | Losing control to another client |
| **Step away**, **Come back** | Rules run, and Adaptive and Idle burst limits change |
| **Agent asks for more**, **Laptop asks for control** | Requests that wait for your decision |
| **Runaway build** | Codex starts 32 compiler processes inside its limit |
| **Host stops answering**, **Host answers** | Unknown is shown as unknown. Nothing is started in its place |
| **PULSE goes away**, **PULSE comes back** | Running experiments continue. New ones cannot be offered |
| **Disk fills up**, **Free the disk** | Saving fails, and the last good copy stays |
| **Close the window** | Sessions keep running without a view. Only Ephemeral ones end |
| **Restart Windows** | The layout returns and the processes do not. Only AutoResume sessions continue |

## What you are working on

AL guesses whether a session is coding, research, writing or operations. The guess is shown beside the input target, with its reasons in the details panel and in **Activity**. **This is a new idea. It is not in [START.MD](../../START.MD) and nothing of it is built.**

| It looks at | It never looks at |
| --- | --- |
| Names of programs running in a session | Keys you press |
| Kind of project folder, such as a solution or `runs` | Text on the terminal screen |
| Types of changed files | Contents of files |
| Whether a session is remote or belongs to a lab | Anything outside sessions started by AL |

- The rules are a fixed list of weighted signs in `js/domain/activity.js`. There is no model.
- Weak or conflicting signs give **Not clear**, because a wrong label costs more than no label.
- A new answer counts only after it has held for a while. The mockup uses three seconds so that you can see it. A product would more likely need minutes.
- Your correction applies to the whole project and wins over every sign.
- Each kind of work can have a set of limits, written as ordinary commands. By default AL asks before using them. It acts alone only if you choose that, and **Undo** takes the change back.
- A set of limits cannot contain anything that ends work or needs a confirmation.

The weights are guesses made for this mockup. They have not been tested on real sessions.

## Built or proposed

**Show what is built** marks each area with its status and iteration. The marks were typed in by hand from [an earlier roadmap](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/ROADMAP.md), so check the code before relying on them.

| Area | Native AL | Mockup target |
| --- | --- | --- |
| Tabs, panes, themes, command palette | Windows builds include these foundations | Compact integrated window, consistent focus and complete keyboard navigation |
| Resources | Session job limits and telemetry, writer-only CPU changes, and domain slot admission | Global and domain CPU and committed-memory policies, adaptive sharing, host-capacity display |
| Saved layouts | SQLite snapshots and restore of layouts with live references or placeholders | Full reboot and policy flows, including AutoResume and checkpoint states |
| Agents | Local CLI discovery and approved launch; controlled resume is still in progress | Per-adapter resume, simulated verified adapter states |
| Extensions | Approved workers and terminal providers on Windows | The mockup provider opens its own simulated terminal tab in the default admission domain |
| Ask AL, Rules, Agent access, Event log | Planned in IT-0018 | Simulated planning and explicit approvals, rules, access requests and audit log |
| Labs | Planned in IT-0019 | Simulated PULSE jobs, progress, cancellation and result references |
| Connections and remote control | Planned in IT-0020 | Simulated host-key decisions, transfers and remote observer/control access |
| Activity | Proposed outside the current specification | Heuristics with explanations and optional activity-specific limits |

A session limit can change only while the host is reachable and the current client holds the writer lease. The inspector and Commands both use this rule. Dragging a resource limit previews the value; releasing applies it through the same operation as a command.

Blocking a device revokes its control and removes its outstanding requests. Approval checks the active device or tool policy, the session generation and writer lease again. A request bound to an earlier lease must be submitted again.

To try the terminal provider, select **External Terminal Provider Fixture** in **Extensions**, select its declared provider, then approve the requested permission and open the tab. Try `ping` or `unicode` in the new terminal. It uses its own admission slot and does not start a command worker.

## Opening a specific state

| Parameter | Values |
| --- | --- |
| `start` | `working` (default), `empty` |
| `view` | `activity`, `resources`, `agents`, `connections`, `labs`, `layouts`, `rules`, `access`, `extensions`, `log`, `settings` |
| `item` | An entry to select in that view, such as `build-02` in `connections` or `N12` in `labs` |
| `theme` | `Carbon`, `Midnight`, `Arctic`, `Forest`, `Ember`, `Paper`, `Contrast`, `OLED` |

Example: `index.html?view=connections&item=build-02&theme=Arctic`. In the browser console, `mockup.store.state` holds the current state and `mockup.ops` holds every operation.

## Visual rules

- Corners are square. Areas are separated by one-pixel lines and header strips, not cards.
- A list entry is one 22 px line. Secondary facts go to the details panel or a tooltip.
- Colours come from the eight themes in `TerminalTheme.cs`. The accent marks control and usage. Yellow marks anything held back, lost or unknown.
- Colour never carries a state alone. A word, a different mark or a tooltip goes with it.
- Commands and Ask AL open over the terminals, so opening them never resizes a session.
- A question to the user names every change in full, because that text is what the user agrees to.

Row height, bar height and fonts are set once, in `css/tokens.css`.

## Structure

```text
index.html        Page frame and script order
css/              tokens, shell, panes, composer, surfaces, activity, mockbar
js/core/          State store, DOM helpers and the refusal type
js/domain/        Pure rules: pane tree, limits, commands, registry, event rules, activity, styles, shortcuts
js/sim/           Stand-ins for the session host, the shell, remote hosts, labs and their data
js/app/           Operations by topic, the command catalogue, scenarios and startup
js/views/         One file per area of the window
```

Dependencies point one way: `views` → `app` → `sim` → `domain`. `core` and `domain` depend on no other folder. `js/app/main.js` is the only file that connects all of them. Views read state and call operations. They never change another view.

The command catalogue in `js/app/catalogue.js` defines registered actions. Commands, the palette, Ask AL, rules and activity limits all use it and share its checks, refusals and confirmations. The provider form submits its explicit selection through the same admission path as terminal tabs.

The files are classic scripts on one `AL` object, because browsers block JavaScript modules on pages opened from disk. Their order in `index.html` therefore matters.

| Mockup | Counterpart in AL |
| --- | --- |
| `domain/layout.js` | `WorkspaceLayout.cs` |
| `domain/themes.js` | `TerminalTheme.cs` |
| `domain/alc.js`, `domain/registry.js`, `app/catalogue.js` | Command language and capability registry, START.MD sections 6 and 7 |
| `domain/rules.js` | Event rules, START.MD section 7.5 |
| `domain/governor.js` | Resource Governor, START.MD section 8 |
| `domain/activity.js` | None |
| `sim/host.js` | `AL.SessionHost` |
| `app/sessions.js`, `app/windows.js` | `SessionController.cs` |
| `app/access.js` | MCP permissions, START.MD section 9.4 |
| `app/connections.js`, `app/labs.js` | Connections and AL.LAB, START.MD section 10 |

## Limits of the mockup

- The browser may keep some shortcuts for itself, such as `Ctrl+Shift+T`, `Ctrl+Shift+W` and `Ctrl+Tab`. The buttons do the same things.
- State is not saved. Reloading the page starts again.
- Automatic layouts are limited to ten. The age limit can be set but removes nothing.
- RDP is listed but refuses to connect. Its made-up extension asks for a newer protocol than the host accepts, which shows how such a failure looks.
- Text wraps like a web page, not like a terminal grid.
- It says nothing about speed, memory use or accessibility of the native window.

## Regression checks

Run `node --test docs/mockups/tests/regression.cjs` from the repository root. The tests cover stale access requests, writer checks, and provider permission and admission. No dependencies are required.
