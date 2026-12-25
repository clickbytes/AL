# Desktop reference

Shortcuts, the AL command console, sessions and screens, panes, saved layouts, discovery, extensions, themes, text handling and limits of [AL.Desktop](../../src/Apps/AL.Desktop/). For task-oriented steps see [Use the terminal workspace](workspace.md). For how the pieces fit together see [Architecture](../ARCHITECTURE.md).

## Workspace

The app starts maximized with Explorer hidden. The title bar holds, from the left, **AL** (Home), **Explorer**, the session tabs, free space that moves the window, the command search, **Settings**, **Details**, full screen and the window buttons. Above 1100 px the search shows its text and shortcut, below that only its icon. When the session tabs do not fit, they scroll, also with the mouse wheel. The row under the title bar holds the screen tabs of the current session and is always shown. It ends with **+** (**New screen**, Ctrl+Shift+T), which opens the default shell, and an arrow, **New screen options**: shell profiles, agent accounts, **New session…**, read-only views of running terminals, the screen layout and saved sessions. Both stay in view when the screen tabs scroll. Open **Explorer** and select **All terminals** to attach to a running terminal. The status bar shows where keys go when that is not a terminal (the AL command console, Find, the palette, a tool page, **Read-only** or **No terminal**), then the latest notice, and on the right the waiting agents, the number of terminals in background (select it to open Explorer), **Session host offline** with **Reconnect**, and **Notices**, the last 50 notices of this window. A failure stays in the bar until you dismiss it or a newer failure arrives, information and success leave it after 10 seconds, and a warning stays until the next notice. Each window has its own list, which is not saved. Tab in a terminal goes to the program, so the command palette of the main window has **Show notices** and **Dismiss notice**. **Show notices** opens the list with the keyboard on the newest notice: the arrow keys move, Enter runs the action of a notice, and Esc closes the list. The pane window has no keyboard route to its notice list, to dismiss a failure or to **Reconnect**: use its status bar with the pointer. **Take control** is in the header of the pane. Check the working directory before running a command.

| Action | Default shortcut |
| --- | --- |
| Split right or down | Alt+Shift+Plus or Alt+Shift+Minus |
| Close the active tool or pane ([close rule](workspace.md#close-panes-and-screens)) | Ctrl+Shift+W |
| Focus the pane to the left, right, above or below | Alt+Arrow |
| Resize the pane toward that side by 5%, within 10% to 90% | Alt+Shift+Arrow |
| Zoom the pane | Ctrl+Shift+Z |
| Make panes equal, scroll to bottom | none, assignable |
| Select screen 1 to 9 | Ctrl+Alt+1 to Ctrl+Alt+9 |
| New screen using the default shell, or the first available of PowerShell 7, Windows PowerShell, Command Prompt, Git Bash and WSL | Ctrl+Shift+T |
| New session | Ctrl+Shift+N |
| Settings | Ctrl+Comma |
| Show or hide Explorer | Ctrl+Shift+O |
| Show or hide Details | Ctrl+Shift+I |
| Full screen | F11 |
| Open the AL command console | Ctrl+Shift+Space |
| Open or dismiss the command palette | Ctrl+Shift+P |
| Go to the next waiting agent | Ctrl+Shift+A |
| Open Agent history | Ctrl+Shift+Y |
| Bigger, smaller and default terminal text | Ctrl+Plus, Ctrl+Minus, Ctrl+0 |

These shortcuts can be changed or removed under **Settings → Keyboard**: record any chord with Ctrl or Alt, or a function key. The following are fixed:

| Action | Shortcut |
| --- | --- |
| Next or previous tab | Ctrl+Tab or Ctrl+Shift+Tab |
| Home | Ctrl+Shift+H |
| Find in the active terminal | Ctrl+Shift+F |
| Copy the selection | Ctrl+Shift+C, or Ctrl+C while text is selected |
| Paste | Ctrl+Shift+V or Shift+Insert |
| Previous or next prompt | Ctrl+Shift+Up or Ctrl+Shift+Down |

Alt+Arrow without a pane on that side and Alt+Shift+Arrow without a split in that direction go to the program. Ctrl+Alt is AltGr: when the keyboard layout types a character with AltGr and a digit, the program gets that character and the screen shortcut does nothing.

Explorer groups open sessions, screens and terminal panes. Use the arrows to expand or collapse branches. Focus a row and press F2 to rename it. A terminal name belongs to its pane, so two views of the same process can have different names. The command palette can hide or show the session tabs of this window. The screen row cannot be hidden.

The links at the bottom of Explorer open the tool pages as workspace tabs, with the same names, order and icons: **Home**, **Sessions**, **Agent history**, **Resources**, **Connections** and **Settings**. Escape returns to the terminal without closing the tool. Use Ctrl+Tab to return to an open tool. In Settings, a theme swatch changes the current window. Choose **Use … for new windows** to save that theme as the default. In Find, Enter moves to the previous match and Shift+Enter moves to the next one. A match above the live screen stays in view while output arrives. Scrolling to the bottom or typing releases it.

Search the **command palette** by keyword or process ID. Use the arrow keys and Enter, click a result or press Escape to cancel. Choose a specific shell via **Open profile** results. These commands operate on the desktop. They do not execute shell text.

The palette always lists every command. One that cannot run is dimmed, says why, for example **No terminal in this window**, and comes after those that can. Without a query it lists the five commands of this window that ran last, then the groups Terminal, Pane, Screen, Session, Project, Window and App. **Open session · name** opens a saved session.

Search **New window** in the palette to open another independent view. Use the screen menu to **Close screen** or **Move to background**. **End terminal** targets one shell and its children.

Search **Choose default shell** to open the **Default shell** list in Settings. The choice applies to new tabs in every window. Automatic uses the supported shell preference. A selected profile that becomes unavailable needs a new choice before **New screen** can start a shell. Existing tabs retain their shell. See [Choose a shell](workspace.md#choose-a-shell).

A session groups screens across one or more windows. Each screen can contain several terminal panes. Switching screens keeps the other terminals attached. The **All terminals** list includes terminals in background and terminals in other windows. Select one to open a tab. An observer can use **Take control** to acquire input and resize rights. The previous writer loses those rights. To stop the shell and its children, choose **End terminal** and confirm. Save your work first.

Click **AL** or press **Ctrl+Shift+H** to open **Home**, the only start page. It offers **New terminal**, **Start agent…**, **Open session…** and **New connection…**. **Continue** lists sessions with running terminals that no window shows, **Recent sessions** lists the five saved sessions used last, and the last line says whether the session host is connected and how many terminals run. Select **Back to terminal** or press **Esc** to return to the active screen. A window without a screen always shows Home, so there it has no **Back to terminal**; **New terminal** is disabled, with the reason beside it, while the host is offline. A CPU bar on a session or screen tab appears once the app can sample all its terminals. It shows usage against the sum of their known CPU limits.

In **All terminals**, **Show** focuses the pane that already shows a terminal, also in another window, and otherwise opens it here. **End…** asks for confirmation before ending the shell and its children. **In background** means that no pane holds the terminal. If another window controls it, **End…** leaves it running. **Preview terminal** in the command palette shows a read-only snapshot.

Closing the window leaves shells running. Reopen the same installation under the same Windows account and sign-in session. The host expires after about five seconds with no clients or sessions. **Host failure, sign-out or reboot ends the processes.** There is no durable session archive. `run.ps1` keeps one installed host and asks before an update ends its terminals.

## AL command console

The AL command console changes a window or pane setting, or runs a pane action, from a typed line. Open **AL command console** from the palette or press Ctrl+Shift+Space. The heading shows its target. Type a command and select **Preview** or press Enter. Choose **Execute** to apply that preview. Escape returns focus to the workspace. Use **Change keyboard shortcuts…** in the palette to change or remove either shortcut.

```text
terminal.style.font.size = 16
terminal.style.font.size
terminal.style.theme = "Midnight"
terminal.style.theme
terminal.view.split
```

Font size applies to the selected tab. A theme applies to the current window. The split shows a read-only preview of the same session. Run the split command again to close it. The console accepts registered AL operations. Shell programs receive input from the terminal surface.

## History and terminal resources

Use Up and Down in the console input to recall up to 50 successful property reads and writes for this window. Tab-scoped entries are offered in their tab. Recall fills the input so you can review it again. **Clear history** clears the window history. The history lives in memory and accepts typed AL plans.

Choose **Show or hide Details** in the palette to see the request, local Windows job limits, ancestor ceilings and job counters. Unknown readings are labelled. The current writer can read or adjust the local CPU limit through the AL command console or by selecting **Apply** in the inspector. The limit ranges from 1 to 4,000 basis points (0.01% to 40%) subject to host admission. The Resources tab shows the limits of the groups separately from terminal limits.

Select the CPU or memory reading in a pane footer, or the readings in its header (**Terminal resources** under **More** when they do not fit), to open a compact history flyout. Switch between **CPU** and **Mem** and between **1m** and **5m** with the text toggles. The chart fills the area under the line and marks its scale. A dashed line shows the applied CPU limit. **Pin to sidebar** keeps the same view in the inspector. The footer shows a one-minute sparkline beside each reading when **Small graphs beside processor and memory** is on in Settings (it is off by default) and the pane is at least 240 px wide. Narrower panes keep the sparkline and shorten the text to the value.

Lists that can scroll show a soft shadow on each edge that still has hidden content: the top edge once you have scrolled away from the start, the bottom edge until you reach the end. Menus, the resources flyout and the command palette share one square outline and a raised-surface shadow. Turning **Shadows and fades** off, which the Contrast theme always does, removes the shadows. Scrollable lists then mark each scrollable edge with a 1 px line.

```text
terminal.resources.cpu.limit
terminal.resources.cpu.limit = 350
```

The example requests 3.5% in host CPU basis points. The permitted range is 1–500 basis points. This setting stays with the running terminal when no pane shows it. The inspector reports the local job limit. Ancestor limits may further constrain CPU use.

## Limit groups

Search **Limit group…** in the palette to choose the group for new terminals, in every window, in Settings: **Standard (up to 8 terminals)** or **Small (up to 4 terminals)**. **Group limits…** beside the list adjusts the limits. Both groups share room for eight terminals. A full group rejects a new session and leaves existing sessions running.

An active writer can adjust the limit of its own group within policy. The host rejects reductions below existing reservations. Each reservation covers the session’s full CPU, commit and process allowance through cleanup, including while its local CPU cap is temporarily reduced. Group limits account for admission. The Windows job for each running session enforces that session’s limits.

## Sessions and screens

- **Session** is a named group of screens in AL.
- **Screen** is a tab in a session. It holds one pane or a split layout of panes.
- **Pane** is a view in a screen that can attach to a terminal.
- **Terminal** is a shell or approved command-line process owned by the session host. Closing its last pane ends it by the [close rule](workspace.md#close-panes-and-screens), and **Move to background** leaves it running.

Open **Open session…** from Ctrl+Shift+P or the arrow beside **New screen**. Choose **New session…** and give it a name. The new window starts one terminal using the default profile. Ctrl+Shift+T adds a screen to the current session. Each screen keeps its own pane layout.

The top row groups open sessions in this desktop process. Selecting another session activates its window and preserves its writer. Multiple windows of the same session share one session tab. Right-click a session tab to rename or close that session, or to browse or create sessions. With a single screen the menu of the current session also offers **Close screen** and **Move to background**. See [screen and session tabs](workspace.md#screen-and-session-tabs).

The row under the title bar is always shown, also with one screen or none. It lists all screens of the window, including hidden ones. Screens that do not fit scroll with the mouse wheel, and the active one stays in view. Tool tabs stay in the title bar.

With two screens open, choose **Show screen to the right** or **Show screen below** for the other screen. **Show read-only copy below** adds a second view of an existing terminal. Choose **Maximize screen** and **Restore screen split** to zoom in and return. **Move screen to new window** keeps the screen in the same session. Use **Take control** to write from the moved view.

Closing the last screen leaves the session open without screens, and its saved layout has none. Closing a window ends no terminal and attempts to flush any pending automatic save. **Open** on the **Sessions** page reuses an open workspace or restores its latest saved layout. Live terminals reconnect as observers. Use **Retry connection** on a placeholder to try the same terminal again as an observer. If the host has restarted, open a placeholder's context menu and choose **Start saved profile** to start a fresh process, or use **After a restart** on the **Sessions** page to start all ended terminals of the session after one confirmation. Previously typed commands are never replayed.

## Pane workspace

With a live session selected, search **Open this terminal in a pane window** in the palette. Pick an existing session for **Split right** or **Split down**, or use **New shell + split**. Up to four panes can share the window. To make a 2×2 grid, split right, then split down in each column.

Select a pane with the mouse or Alt+Arrow. Drag the divider or press Alt+Shift+Arrow to resize. Each pane opens as an observer. **Take control** grants writing in that pane and revokes writing from the previous client for that terminal. **Resources** shows the selected pane's job. **Close pane** and **Move to background** follow the [close rule](workspace.md#close-panes-and-screens). Closing or moving the last pane closes the pane window. All terminal panes use the same paste behavior, including the confirmation for multiline paste.

## Sessions and saved layouts

**Open session…** in the palette opens the **Sessions** page. The list on the left has a search by name and shows for each session its screens, its running terminals (**state unknown** while the host is offline) and the local time of its newest saved layout. The last used comes first. For the selected session the page has **Open**, **Rename** (Enter saves, Esc cancels) and **Delete**, which works once the windows of the session are closed. **Screens and terminals** lists each pane with its program, its folder when AL knows it, and **Running**, **Ended**, **In background** or **Empty**. **Restore a layout…** in the palette opens the same page at its layouts.

Under **Layouts**, **Save layout** stores the screens of an open session under a name, prefilled with the date and time. The list shows the layouts that you saved and the ones saved automatically. AL keeps the ten most recent automatic ones in a per-user SQLite database. **Restore** brings back a layout or one of its panes, also for a session that is not open, and **Delete** removes it. **Open saved workspace layout** in the palette opens this section for the current session.

Live sessions on the matching owner reopen as observers. For an unavailable session, the restored pane shows a placeholder. **Start saved profile** explicitly creates a new shell in that pane. A layout contains panes and profile metadata and can reference a running session.

## Discover and launch a CLI

Open **Find installed command-line tools…** from the palette. Select a native executable or browse for one. The review dialog shows the executable path and identity. Enter an explicit working directory and a JSON array of arguments, then select **Approve and launch**. For example, `["--version"]` passes one argument.

Discovery reads file metadata. The host checks the approved identity again before launching the program under ConPTY and the session job. Wrapper scripts and filesystem aliases are listed as unavailable for direct launch. The child receives a minimal environment, so tools that depend on the user’s usual PATH or environment may require a separate profile strategy.

## External extensions

Experimental extensions are hidden on a normal launch. For an isolated development run, set `AL_ENABLE_EXPERIMENTAL_EXTENSIONS=1` in the environment that starts both Desktop and its test host. An already-running host keeps its original setting. Each package still requires its declared permissions and explicit approval. The standard terminal works with extensions disabled.

Open **Manage external extensions** from the palette and use **Register folder…** to review a local package. Registration shows its permissions and operations while the package is Dormant. Approve an extension you trust and select **Approve and start**. AL checks the manifest and executable against their registered identities before starting the worker. Use **Run operation**, **Stop**, or **Remove** to manage it from this window. After a worker failure, review the result before explicitly starting it again. Consecutive failures can delay the next start by up to two seconds for this client.

A package can also declare a terminal provider. Choose it under **Session providers**, review the requested permissions and limit group, then select **Approve and open provider tab**. The tab belongs to a new terminal session. It supports the usual attach, take control, resize and end actions, and can survive closing the window.

A package with per-session placement uses the selected writable tab. Review the shell and process shown in the approval dialog. Changing tabs pauses access to the previously approved operations. Closing the terminal session, losing its writer lease, or disconnecting retires its worker. Approve a new activation to work against a different session.

The Windows prototype runs the worker as the signed-in user and uses a separate Windows job for CPU, memory, process count and teardown. Only install packages you trust with that account's access. The demonstration worker is included in the test lab, and regular app packages ship without it.

## Built-in themes

Choose a theme in **Settings → Appearance** (search **Change theme**) to use it in every window. To give one window another theme, select **Theme** or search **Theme for this window…**: the list previews eight themes, **Apply** keeps the selection for that window and **Cancel** or Escape restores the previous theme. Its first row, **Use the theme from Settings**, and the button of the same name in Settings make the window follow the setting again. A window's own theme is kept in saved layouts, and a theme set by an AL command is the window's own. Choosing a theme tile in Settings also drops the own theme of the window you choose it in. The preview keeps the current tab and input lease. The terminal keeps application-specified colors.

## Keyboard and text

- Drag to select. Double-click selects a word and triple-click selects a row of the screen; dragging then extends by words or rows. Ctrl+C with a selection or Ctrl+Shift+C copies. Ctrl+C without a selection sends an interrupt. **Copy on select** and **right-click paste** are options of [Settings](workspace.md#terminal-footer).
- Settings → Terminal sets the **Cursor shape** (**Bar**, **Block** or **Underline**) and **Blinking cursor**. A program that asks for its own cursor wins until it restores the default. A pane without focus does not blink, and neither does any pane with reduced effects.
- **When a program rings the bell** AL marks the screen tab that is not shown with a dot, until you open it, and flashes the taskbar of an inactive window. **Mark the tab and play a sound** also plays the system sound, at most once a second. **Do nothing** ignores the bell.
- **Lines kept above the screen** (1,000, 5,000 or 10,000) applies to new terminals.
- Dropping files or folders on a terminal types their paths in the form of its shell, without Enter. See [the pane terminal](workspace.md#drop-files-on-a-terminal).
- Use the wheel or Shift+PageUp and Shift+PageDown to browse the main screen history. The host retains up to 10,000 rows, with up to 100 supplied in each live frame. Scroll back or use **Earlier** in Find to request older pages. The host can restore the current screen after a gap and report “Some output was missed”.
- Ctrl+Shift+Up and Ctrl+Shift+Down jump to the previous and next prompt. PowerShell, cmd and Git Bash that AL starts without your startup files mark their prompts (OSC 133) and report their folder (OSC 9;9). Other shells can send the same marks. AL uses a reported folder only to open the folder picker there, because any program can send one. Full-screen programs and terminals without marks get every press of these keys, also the first. Only when the session host is busy for longer than about half a second is that first press dropped, so that what you type is not delayed. The palette commands **Previous prompt** and **Next prompt** only move the view and never send a key.
- Ctrl or Alt with a punctuation key goes to the program: Ctrl+[, Ctrl+\, Ctrl+], Ctrl+6, Ctrl+/ and Ctrl+2 send their control codes, and Alt sends Esc and the character. The character comes from the active keyboard layout. Ctrl+Alt is AltGr and types text, and the text size shortcuts keep priority.
- Ctrl+Shift+V or Shift+Insert pastes up to 1,048,576 UTF-16 units in parts. The app removes control characters, expands tabs to four spaces and asks for confirmation when pasted line breaks could execute commands.
- The terminal supports arrows, Home, End, Insert, Delete, PageUp, PageDown, Tab, Shift+Tab and function keys, except a key that is the shortcut of an AL action. The grid is limited to 240 × 100.

## Limits and troubleshooting

Shells run as the signed-in user. Use a trusted build in a protected directory. The client and host verify peer processes and image hashes. Anyone able to change the installation can also change the admission list. Screen history stays in memory. Shells and applications can maintain their own logs.

- The host supports eight terminals and 64 client connections, one for each open window and pane. The next one is refused with a message. Each interactive Windows terminal job allows 16 processes including the shell, 1 GiB committed memory and a 5% default CPU limit. The terminal ceiling is 40% of host CPU, subject to resource admission. Extension jobs remain capped at two processes and 384 MiB or their lower approved limits. Complex tools and pipelines can exceed these limits.
- If disconnected, verify the installation and select **Reconnect**. After a write timeout check the shell before retrying because the outcome may be unknown.
- Desktop writes failures of its interface to `%LOCALAPPDATA%\AL\Logs\desktop.log` and the session host writes its own to `host.log` beside it; **Open log folder** in the command palette shows it. An entry holds the time, build, process number, operation, exception types and stacks. It never holds exception messages, terminal or clipboard text, or your paths. At 1 MiB the file moves to `desktop.log.old`, which replaces the previous one.
- For backend errors check conpty.dll and x64/OpenConsole.exe from the same publication.
- The build script validates the Devolutions package and Core assembly hashes. It uses only Core. The optional `--tests` flag adds an isolated lab directory. Use only `app` for normal work.

## Developer mode

Developer mode is hidden. Type `al mighty`, `Al ma kota` or `hold my beer` in the command palette (any case) and run **Enable developer mode**. The command is not listed for any other query. The mode lasts for the session, or start AL with `AL_DEV=1` to begin with it on. The window title shows `· DEV` while it is on. Run **Dev · Disable developer mode** to leave it.

Generated files go to `%LOCALAPPDATA%\AL\dev` (override with `AL_DEV_DIR`). **Dev · Open dev folder** opens it.

| Command group | What it does |
|---|---|
| **Stress** | CPU (25, 50 and 80% for 30 s), memory (256 MiB, 1 GiB) and process (32) load that runs inside the focused terminal, so the pane's job counters and CPU limit see it. Ceilings: 80% CPU, 60 s, 1 GiB, 64 processes. The result (PASS or FAIL with numbers) appears in the pane footer. **Dev · Stop stress** ends a run. Needs PowerShell or cmd; SSH and other shells are greyed out with the reason. |
| **Benchmark** | **Dev · Benchmark…** measures the focused terminal or every terminal on the screen, one after another or all at once, with a 10 s, 30 s or 60 s profile. It covers output throughput (plain, ANSI, wide Unicode), typing echo latency, command round trip, UI stalls, resource use, application leaks, search and resize. The report is printed as text in each terminal or in one chosen terminal, saved under `bench\reports`, and compared with the previous run of the same shell and profile. |
| **Tools** | Copy resource snapshot (JSON), copy diagnostics, application self-usage, a palette with 500 commands, screenshots of every theme, a theme tour and a temporary shadows and fades toggle. |
| **Chaos** | Flood output (100k and 1M lines), pane and session churn with a leak verdict, simulated host loss and resource-reading outage, and a frame-time HUD. |

Benchmarks, stress tests and floods type commands into the terminal, so run them in a shell that is idle.
