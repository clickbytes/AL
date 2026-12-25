# Use the terminal workspace

## Navigate the workspace

Press Ctrl+Shift+O to open **Explorer**. Sessions contain screens, and screens contain terminal panes. The active branch opens automatically. Use the chevrons to expand more branches. Select a pane to focus it. Hover over the row to see its PID and role. **RO** means read-only. Right-click a pane to open the same menu as the pane itself. Choose **All terminals** to browse the host or **Back to screens** to return to the tree.

A row of **All terminals** names the agent and account or the shell, or the pane when you named it. Under it are the folder when AL knows it, the session and screen or **In background**, and how long the terminal runs. **Read-only** and **Ended** are said first. The PID is in the tooltip. Point at a row or focus it for **Show**, which focuses the pane that has the terminal or opens it, and **End…**. Enter shows and Delete asks to end.

With an Explorer row focused, press F2 to rename it. You can also use its context menu. A terminal label belongs to its pane. A pane that moves to another screen or window takes its label, text size, SSH profile and saved settings with it. Two views of one process can have different names. The layout stores these labels in snapshot format v3. This build reads v1 and v2 as well. Older builds may skip v3 layouts.

The links at the bottom of Explorer are the tool tabs: **Home**, **Sessions**, **Agent history**, **Resources**, **Connections** and **Settings**. Each opens in a workspace tab. Escape returns to the terminal and keeps the tool available. Ctrl+Shift+W closes the active tool or pane, by the [close rule](#close-panes-and-screens). Check the keyboard destination in the footer before typing.

A setting takes effect as soon as you set it, in every open AL window, and is kept for the next launch. Text and number fields are saved when you press Enter or move to another field; Escape restores the saved value. A value that cannot be used is not saved, and the reason appears under the field. If the settings file cannot be written, AL says so and the page shows the stored values again. Leaving Settings or closing a window asks no question. Closing a window also saves what you typed in a field. A closed list changes only when you open it and choose: the wheel scrolls the page, and the arrow keys open the list.

Open **Settings → Appearance** to choose a theme, the interface font, a monospace terminal font, the terminal text size and **Shadows and fades** (**Theme default**, **Off** or **On**). **Use the theme's fonts** restores the fonts of the theme. The Contrast theme always turns shadows and fades off. Changing a color theme preserves your font choices. Every page of Settings except **Agent accounts** has **Reset this page**, which asks first and then returns the settings of that page to their defaults.

Choose a marker when creating or renaming a session, or use **Rename screen…** to mark a screen. Select **No marker** to clear it. Markers follow the session or screen across tabs, the workspace tree and saved layouts, even when two screens have the same name.

Ctrl+Shift+F searches the active terminal. Ctrl+Shift+I opens its resource inspector. Ctrl+Shift+Space opens the **AL command console**, where you can preview and execute registered AL operations.

Press Ctrl+Shift+P in a terminal and type **Find in terminal**, **Copy selection**, **Paste**, **Select all text** or **Scroll to bottom**. The palette explains why an action is unavailable. You can copy in a read-only pane. Pasting requires write access and a confirmation for multiple lines, including in split panes and pane windows. Ctrl+C still interrupts the shell when nothing is selected.

**Select all text** covers the current screen and the history already loaded in the view. The host retains up to 10,000 rows and sends older pages on demand as you scroll or use **Earlier** in Find. In a full-screen application using the alternate buffer, selection covers that buffer. Rows evicted from history are unavailable.

## Change text size in one pane

Press **Ctrl + Plus** (or **Ctrl + =**) to enlarge the focused terminal's text by one step. **Ctrl + Minus** reduces it. The numeric keypad works too. **Ctrl + 0** removes the pane override and follows the current default in Settings. Explicit sizes and inherited defaults are preserved in saved layouts. An observer can change the text in their own view.

Hold **Ctrl** and scroll over a different pane to resize its text while keeping the keyboard in the focused terminal. Disable **Zoom terminal text with Ctrl+wheel** in Settings if you prefer the ordinary scrolling behavior. The palette offers **Increase terminal text size**, **Decrease terminal text size** and **Reset terminal text size**. **Zoom pane** changes the space occupied by the pane.

Open **Settings > Keyboard** for the list of every action, where it works and its keys. **Find an action or keys** filters it, for example `split`, `ctrl+shift+d` or `not set`. Select the keys of an action, press the new ones and press Enter; Esc keeps the old ones. While a row records, **Remove** leaves the action without keys and **Reset** returns the default. Keys that another action uses can be moved with **Move to this action**. Each change is saved at once and reaches every window. The [desktop reference](desktop-reference.md) lists the defaults.

## Work with multiple screens

Choose **New session…** in the menu of the arrow after the screen tabs, or press Ctrl+Shift+P and choose **Open session…** → **+ New session**. Enter a name to open a separate window with one live terminal. Ctrl+Shift+T, or **+** after the last screen tab, adds a screen. The title bar shows the open sessions. The row under it shows the screens of the current window. Search the palette for **Hide session tabs** to hide the session tabs in this window, and use **Show session tabs** to bring them back. Selecting another session brings its window forward. Right-click a session tab for its actions, see [Screen and session tabs](#screen-and-session-tabs). Choose **Show screen to the right** for the other screen to see both at once. Each screen can contain several terminal panes. **Show read-only copy below** shows the same process in a second pane.

Use **Open** on the **Sessions** page to focus an open session or restore its latest saved layout. Unclaimed terminals accept input immediately. A pane that you closed or moved to background does not come back with it. After a host restart, the layout survives and **Start saved profile** starts a fresh shell in the selected pane.

### Screen and session tabs

The tabs of both rows work alike. The active tab, the tab under the pointer and the tab with the keyboard focus show a close button. Middle-click closes, double-click renames and right-click opens the menu of the tab. A drag along the screen row changes the order of the screens, which is saved with the session. A screen without a name is called by its place.

The menu of a screen tab has **Rename screen…**, **Move left**, **Move right**, **Move to new window**, **Close screen**, **Move to background** and **Reopen closed screen**. **Close session**, from the button or the menu of a session tab, closes the windows of that session. Its terminals keep running, and you can open the session again.

**Reopen closed screen**, also in the menu of the arrow after the screen tabs and in the command palette, brings back the screen that was closed last in this window, with its split, names and marker. A terminal that still runs is attached again. A shell that ended starts again from its saved profile, in the recovery folder of the session. An agent is not started: its pane offers **Start again**, **New conversation** and the recovery actions. A window remembers 10 closed screens until it closes.

## Ended terminals

A pane closes by itself when its shell ends with exit code 0, and when AL ended the terminal. Every other end keeps the pane, its last screen and a bar that says what happened. The same applies to screens that are not shown.

| What happened | The bar says | Buttons |
| --- | --- | --- |
| A shell ended with another code | "{name} ended with code {n}" | **Start again**, **Close pane** |
| An agent ended | "{name} ended" or "{name} ended with code {n}" | **Start again**, **New conversation**, **Close pane** |
| An agent ended within 5 seconds | that an older version may refuse options that AL uses | **Start again**, **New conversation**, **Close pane** |
| The SSH client exited with code 255 | "SSH connection lost (code 255)" | **Reconnect**, **Close pane** |
| The session host was restarted | "This terminal is gone: the session host was restarted" | **Start again**, **Close pane** |
| AL cannot tell how it ended | "This terminal is gone" | **Start again**, **Close pane** |

**Start again** starts the same profile in the same pane. For an agent it continues the conversation, or lets you choose one when AL does not know which it was. **Close pane** asks nothing, because nothing runs. A command that failed before you typed `exit` can leave a non-zero code in the shell, and the pane then stays. A command-line tool without a shell profile offers **Close pane** only. The pane workspace window cannot reconnect SSH.

## Close panes and screens

A terminal stays for as long as it has a pane in a session. **Close pane** (Ctrl+Shift+W) removes a pane, and **Close screen** removes every pane of a screen. When a closed pane was the last one that showed its terminal, the terminal ends:

- An idle shell ends without a question.
- When the shell may be running something, or AL cannot tell, AL asks: **End terminal**, **Move to background** or **Cancel**. Cancel is the default, and Esc cancels. A screen gets one question for all its panes.

A shell is idle only when both are true: it has no child process, and it waits at its prompt. At its prompt means that the cursor is on the row of the newest prompt, and that the prompt was drawn after the last line you sent. So a script, a loop, `Start-Sleep`, `pause`, `set /p` or `read` makes AL ask, although none of them starts a process. Text that you typed and did not send does not. After you sent several lines at once, or answered a program, AL also asks for the next five seconds, because the shell may still have a line to run.

AL also asks when it cannot see the prompt, although nothing may be running:

- agents, SSH, WSL and custom shells;
- shells that load your startup files, or whose prompt you replaced, without prompt marks (OSC 133);
- a prompt of more than one line, a typed line that wraps, or a continuation prompt such as `>>`;
- a full-screen program, and the half second after a new prompt appears.

Two limits of the rule:

- Work that runs inside the shell without a process of its own after the prompt has returned is not seen, such as `Start-ThreadJob`, a registered event or a timer in PowerShell. Such a terminal ends without a question.
- A helper process that stays after a command, such as an MSBuild node, the compiler server, `ssh-agent`, `gpg-agent` or the file monitor of Git, keeps the terminal busy. AL then asks about a shell that looks idle.

Closing a read-only pane, or one of several panes that show the same terminal, ends nothing. A pane in another window or in the saved layout of a session without a window counts too. A terminal that another window controls is not ended from this one. When another window takes control while the question is open, the pane stays. When another window opens the terminal meanwhile, only your pane closes.

When the session host is offline, **Close pane** and **Close screen** close the view and end nothing. AL says so, and lists the terminals that still run after you reconnect. **Move to background** waits for the host.

**Move to background** removes the pane or the screen and keeps the terminal running. The status bar counts terminals in background: those without a pane in any open window or saved session. **All terminals** in Explorer lists every terminal and says where one is: the session and screen, or **In background**. **End all terminals in background…**, in the command palette and above that list, asks once and ends those that no other window controls.

Closing a window ends nothing. When you close the last one while terminals run, AL says how many keep running. Select **Do not show again** to stop that notice. Losing the host connection, a crash of AL and a restart of AL end no terminal either.

**Remove session from project** and **Clear project folder** ask nothing. The notice that follows has **Undo**.

## Read a pane header

A header shows the agent state, a mark, the title, the CPU and memory readings, **Split right**, **Split down**, **More** and **Close pane**. The marks are **Read-only** with **Take control**, and **Zoomed**. The active pane always shows its buttons. Another pane shows them while the pointer is over its header or a button there has the keyboard focus.

A narrow header leaves out the charts, then the readings, then the text of the agent state, then the split buttons. **More** and **Close pane** stay. **More** then has **Terminal resources**, and **Take control** when the header has no room for it.

## Use the pane menu

Every pane has the same menu. Open it with a right-click in the pane, with the **More** button of its header, or with Shift+F10 or the Menu key while a button of the header has the keyboard focus.

A program that uses the mouse receives right-clicks itself. Hold Shift and right-click to open the pane menu in that case. **More** always opens it.

The entries, in order:

- **Open link** and **Copy link address**, when you right-clicked a link.
- **Copy**, **Paste**, **Select all** and **Find…**.
- **Split right**, **Split down**, **Split right with agent**, **Split down with agent** and, when you have saved SSH profiles, **Split with SSH connection**.
- **Zoom pane** (**Restore pane** while zoomed), **Move to another screen** and **Show read-only copy below**. You can move a pane to another screen, to a new screen or to a new window, and its terminal keeps running. The first pane of a window moves only to a new screen or a new window.
- **Rename…**, **Close pane**, **Move to background** and **End terminal…**.

Choosing an entry selects that pane first. An entry that cannot act now is disabled. A screen with four panes shows **No room**. The window that **Open pane workspace** opens has the entries that it supports.

## Choose a shell

AL offers PowerShell 7, Windows PowerShell, Command Prompt, Git Bash and WSL when they are installed. Git Bash has to be installed for all users. When it is installed only for your account, at its standard place, **Settings → Sessions & startup** says so and **Use as custom shell…** saves that file as the custom shell. The usual approval still applies. WSL opens your default distribution. Change the default in **Settings → Sessions & startup → Default shell**. The list needs the session host; without it, it shows the stored choice and offers **Reconnect**.

- **Load my shell startup files** is off by default, so shells start without your PowerShell profile, Command Prompt AutoRun or Bash startup files. Turn it on for new shells that should use your aliases and prompt. WSL always runs its own startup files. A shell with an agent account never loads yours, because they could replace the account.
- **Settings → Sessions & startup** takes one local `.exe` of your own as a custom shell, with one argument per line. **Remove** or an empty program path removes it. AL asks you to approve the file before it first runs and again when it changes.
- WSL and the custom shell cannot use an agent account. AL refuses to open them with one. CPU, memory and process limits do not cover programs inside WSL.
- A saved layout keeps the shell of each pane. If that shell is missing, the pane stays empty and AL names the shell. Nothing else starts in its place.

## Open an SSH or Remote Desktop connection on Windows

Select **New connection…** on **Home**, or open **Connections → Add connection**. Choose SSH or RDP and enter a display name and host. SSH also accepts an OpenSSH config alias and an optional remote username. Both protocols accept an optional port.

- Use **Connect** for a new SSH screen. **Split right** and **Split down** place an independent SSH terminal beside the active pane. The command palette can find a saved profile by name or host.
- Use **Open in Remote Desktop** to launch the Windows RDP client. Authentication takes place in that window. Opening the client does not confirm a successful remote sign-in.
- When the SSH client exits with code 255, the pane stays, keeps its last screen and offers **Reconnect**. That happens when the connection drops, and also when a first connection fails, so you can read why. A normal `exit` closes the pane.
- When a restored SSH pane has lost its process, choose **Reconnect** in that pane. If the saved host, port or username changed, review the destination first. Use **Choose connection…** in the pane menu to select a replacement for a deleted profile. If the pane goes away while SSH reconnects, AL closes the new session and says so.
- Profiles are shared by AL installations running under the same Windows account. AL stores them in `%LOCALAPPDATA%\AL\Connections\profiles.json`. OpenSSH and Remote Desktop handle credentials and trust prompts. Deleting a profile leaves its running clients open.

## Use several Claude Code or Codex accounts

Each agent account in AL is a name, an agent and its own configuration folder. AL starts the agent with that folder (`CLAUDE_CONFIG_DIR` for Claude Code, `CODEX_HOME` for Codex), so accounts stay signed in side by side and you never need to sign out to switch.

1. Open **Settings → Agent accounts**, or run **Manage agent accounts** from the command palette. **Found on this computer** lists account folders that the agents already use, such as `.claude`, `.claude-work` or `.codex` in your user profile. Choose **Add** next to the ones you want, or **Add all**. Under **Add another account**, choose **New account…**, or **Use another folder…** for a folder in another place.
2. Each account shows one state: **Signed in**, **Not signed in**, **Needs approval of the program**, **Not checked yet**, **Checking…** or **Folder missing**. AL runs an agent program only after you approve that exact file. Choose **Approve and check**, review the file and its fingerprint, then choose **Approve**. No terminal starts, and AL checks every account of that agent. AL asks again when the file changes.
3. Choose **Sign in** next to an account that is not signed in. The agent's own sign-in runs in a terminal. Then choose **More → Check again**.
4. Choose **Start** next to the account to start the agent on a new screen. **More** holds **Start in another folder…**, **Sign in** or **Sign in again**, **Check again**, **Open folder**, **Rename**, **Make default for** the agent, **Move up**, **Move down** and **Remove account…**. The first account of each agent is its default one, and the account lists follow this order. Without an account the **Start agent…** button on Home reads **Add agent account…** and opens the form for a new account.

**Start agent…** on Home, the **Agent accounts** section of the new screen menu and the split menus show the same account menu. A row names the agent and the account, says **signed in**, **not signed in**, **not checked** or **needs approval**, and shows below it the folder that a click uses, or **asks for a folder**. Click a row or press Enter to start the agent. That folder is the one of the current terminal when you chose it before, otherwise the folder of the newest run of the account. The submenu of a row (Right arrow, or the arrow of the row) holds **Start in another folder…**, **Resume a conversation…** and, outside the split menus, **Open shell with this account**. **Add agent account…** and **Manage accounts…** end the menu. The command palette has **Start** commands for each account, which show the sign-in state, and both of these entries.

When project settings of the folder can replace the account's login, AL asks first. After **Start anyway** it asks again for that agent and folder only when the settings change.

To start an agent beside the current terminal, right-click a split button in the pane header (or press Shift+F10 on it) and choose the account. You can also use **Split right with agent** and **Split down with agent** in the pane menu, or search the command palette for **Split right with** or **Split down with**. The usual questions about the CLI and the working folder come first. If you cancel, or change the screen before you answer, nothing starts. If the screen changes while the agent is starting, the agent keeps running and you find it in Overview. A screen holds up to four panes.

The pane header and terminal lists show the agent and the account, for example `Claude Code · Work`.

- A new agent starts in the folder of the current terminal only if you chose that folder for an agent before, or it is the project folder. Any program can print a prompt, so another folder is only suggested in the folder picker.
- AL never reads, copies or changes sign-in data, and never switches accounts by itself. **Remove account…** makes AL forget an account. The folder and its sign-in stay on disk.
- Several Claude Code processes can share an account. Two Codex processes that refresh one sign-in at the same time can both lose it, so AL asks before it starts a second one. Give parallel Codex sessions separate accounts when you can.
- Pane headers, tabs, Explorer and the terminal lists show whether an agent works, waits for you, has finished or has failed. This also works for an agent that you start by typing its name in a shell. Press Ctrl+Shift+A, or select the waiting count on the right of the status bar, to go to the next agent that waits. The same bar shows the latest notice, such as why an agent did not start, and **Notices** lists the earlier ones. The taskbar button flashes when an agent in a pane you are not looking at needs you, or finishes after longer work. Turn this off under **Settings → Terminal**.
- The state is what the program reports (OSC 7501). AL only displays it. A program that reports nothing shows no state. When a program ends inside a shell without cleaning up, AL forgets its unfinished state, keyboard mode and mouse mode once the shell runs nothing else. Shells in WSL and over SSH do not show AL when their programs end, so there the state stays until the program reports again.
- AL starts Codex with `--no-daemon`, so its work stays in the pane and within the pane's limits. An older Codex refuses this option with `unexpected argument` and ends. Update it with your package manager. When you type `codex` in a shell yourself, add the option if a Codex background server runs on this computer.
- Other settings can replace or restrict an account's sign-in, for example an API key. The accounts page warns about settings in the account folder and, for Claude Code, about settings managed on this computer, and **Details** names them. Before Claude Code starts in a folder whose project settings do the same, AL asks. It shows names of settings, never their values. It does not check project settings of Codex.
- Saved layouts remember the account of each pane. A restored agent pane offers **Choose a conversation** and **New conversation**, and the agent opens in that pane on the same account. In the pane workspace window, **Start saved profile** opens the agent's conversation picker and **New conversation** starts without one. When that agent ends, its pane stays with its last screen and can start it again, see [Ended terminals](#ended-terminals). If the account no longer exists, nothing starts.
- **Agent history** (Explorer, the command palette or Ctrl+Shift+Y) lists the agents that AL started with an account in the last 90 days, waiting ones first. You can go to a running agent, or resume a conversation of an ended one on its account, also after `/clear` or `/new`. **Search runs** narrows the list by account, agent, folder, project or state, and Escape clears it. **Delete ended runs…** deletes only the ended runs in the list. A conversation without a message is not offered. AL stores the account, folder, times and conversation IDs, encrypted for your Windows user, and no conversation text. Deleting a run removes only this record. Agents that you type into a shell yourself are not recorded.
- To follow conversations, AL asks the agent for the ID after a message. For this it starts Codex with its conversation ID as the terminal title. If an agent never answers about its first message, AL records the conversation it was started with.
- The search compares names of files and folders in your user profile, `CLAUDE_CONFIG_DIR` and `CODEX_HOME`. It opens no file and starts no agent. Nothing is added until you choose **Add**.
- A default folder (`.claude` or `.codex`) is also used by sessions outside AL. For Codex, avoid running such a session at the same time. Claude Code keeps some settings of its default account in `.claude.json` beside the folder, so it may ask its first questions again in AL.
- New accounts are suggested in `.al\accounts` in your user profile, which other users of the computer cannot read by default. Check the permissions if you choose another place.
- **Installed agents** shows the executable AL starts: the one on `PATH`, otherwise the newest one you chose and approved. If that chosen file is still there but can no longer run, the next start says so and lets you choose another one, which AL reviews like a first one. If the file is gone, AL asks for the executable as at a first start.
- Account names and folders are stored in `%LOCALAPPDATA%\AL\Agents\profiles.json`.

## Save and recover a session

AL reopens your last workspace by default. When you close the last nonempty workspace window, AL remembers that workspace even if a different session saved more recently. On startup, AL restores its latest saved layout, including the active screen, splits, focused pane and theme. You can type immediately when the terminal is free. If another client already controls it, choose **Take control** to transfer input. To start on Home instead, choose **Show Home** under **Settings → Sessions & startup → When AL starts**. The choice is saved at once; **Reopen the last session** turns it back. Unavailable panes stay visible for review. New windows skip this preference. After a reboot, open AL again and confirm fresh processes where needed.

Right-click a session tab or a missing pane and choose **After a restart…**. In Ctrl+Shift+P it is **Recover this session…**. **Save layout** on the **Sessions** page stores the layout under a name. AL also saves layouts automatically. An automatic save waits while the session host is disconnected, and closing a window waits a few seconds for a layout change to finish. A session can have at most 8 windows, counting empty ones; restoring a layout closes an empty window when it needs the room. **Open session… → Open** restores screens and panes. If several panes show the same terminal, only one can write at a time.

The **Sessions** page lists the saved sessions, the last used first, with a search by name. A row shows the number of screens, the number of running terminals and when the layout was last saved. For the selected session the page offers **Open**, **Rename** (Enter saves, Esc cancels) and **Delete**, lists its screens and terminals, and keeps its saved layouts under **Layouts**. Restore or delete a layout there, both the ones you saved and the automatic ones. **Delete** works once the windows of the session are closed, and **Save layout** while the session is open.

Saved sessions are in one database, `%LOCALAPPDATA%\AL\Workspaces\workspaces.db`. A database of another format is left unchanged and AL says why. A terminal ends with its host. Its saved pane then says **Not running here** and you can start a new shell. A pane says the same when another copy of AL, such as a Debug build, still runs its terminal.

### After a restart

The **Sessions** page shows **After a restart** for a session with an ended terminal, or when you open it from a menu or the palette. It says how many terminals still run and how many have ended.

**Start the ended terminals again** asks once and then starts them on every screen. Each starts in its saved folder with its saved profile. Earlier commands are not run again. For a session that is not open the button reads **Open and start the ended terminals**. Agent terminals are started one at a time and SSH terminals are reconnected, both from the pane menu. A pane whose profile is not available stays as it is. If another copy of AL still runs these terminals, they keep running there. On one screen, **Start the ended terminals on this screen…** does the same from the pane menu, and **Start saved profile** starts one pane.

Under **More**, for an open session:

- **Folder and tool to use after a restart…** saves an optional local recovery folder for the session. It overrides per-terminal suggestions. AL samples the active writer's standard single-line PowerShell or CMD prompt every two seconds and at save and close. A prompt can be forged, wrapped or customized. Review suggested folders before restarting. Windows user protection covers up to 128 local suggestions for 30 days from the last write.
- **Continue the saved conversation or connection…** resumes one Codex or Claude conversation on its saved account, or starts a new SSH connection to an alias. Leave the conversation UUID blank to choose one in the agent's own picker. If no account is saved, AL asks for one. If the conversation is already open, you can go to its pane or continue in a copy. A provider can still reject the reference. For SSH, check the configuration and approve the displayed launch. No automatic retry or command replay is enabled.
- **Keep the text of the current terminal…** asks before saving the active writable terminal's primary screen and recent history. It replaces the text kept earlier for the session with up to 500 rows and 64 KiB. Output can contain secrets. Windows user protection covers the kept text and the recovery settings. The text expires after 24 hours. AL checks expiry on access, on new saves and on normal startup, and keeps at most 32 sessions. Use **View the kept text** or **Delete the kept text…** to read or remove it.

[Recovery design and verification](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/plans/SESSION-CONTINUITY.md)

## Manage projects and CPU budgets

Set the processor limit for new shell terminals in **Settings → Sessions & startup**, under **Limits**. The initial setting is 5% of the local machine. To customize a workspace, open **Resources** from its terminal inspector or search for **Projects & budgets…** in the palette. The manager groups open and saved sessions by project. It accepts a shared CPU budget for the session, a shared budget for each screen, and a per-terminal override. Clear a field to inherit again.

Search by project or session name, or use **Open** and **Saved** to narrow the tree. Selecting a screen focuses its budget field. Unsaved fields stay with each session while you switch between entries. **Discard edits** resets the selected draft.

**Plan** shows the proposed cap for each linked terminal. **Host cap** shows the last confirmed limit, not CPU usage. Choose **Refresh** to read it again. Saved layouts have no live readings. An unavailable reading blocks applying changes to that terminal.

- **Save policy** stores the project and limits locally. It works for saved sessions too. Use **Open** on the **Sessions** page to reopen a saved layout.
- **Apply to live terminals** replaces the CPU limits of the listed processes. Review the PID preview first. You need write access to every affected terminal. If the host refuses a limit, the limits already changed are restored and the reason is shown. Other views of those terminals share the change. The two buttons act independently.
- A session budget of 8% split between two distinct terminals gives each 4%. If one is alone on a screen capped at 2%, its limit becomes 2%. Multiple views of the same terminal count once. Unused shares stay unused. Each terminal is capped at 5% of the machine.
- With no group budget, each terminal inherits the Settings value. A group budget supplies a share to its members. An explicit terminal value can request a smaller share. Every applicable group ceiling and the host ceiling still apply.
- Saved group policies are checked again after the workspace autosaves a changed screen or terminal membership. If a member is unavailable or has another writer, use **Refresh** and **Apply to live terminals** once control is available. The manager reports what the host verified. An individual override follows the running terminal across its views. A replacement process starts with inherited settings.
- The inspector shows current session usage and the selected terminal separately. Its live CPU adjustment is temporary. For SSH, the readings describe the local client process group. The reporting count shows how many terminals supplied a recent sample.

## In-app dialogs

Rename, setup and confirmation dialogs open inside the current AL window. The workspace stays visible with a 15% dark overlay. The dialog fields use a slightly lighter shade of the active theme, with the theme accent on focus. Escape cancels and returns focus to the previous control. Enter submits a valid name. Destructive confirmations open with Cancel focused. The main action of a dialog is filled, in the warning color when it destroys something; the other actions are outlined. Other AL windows remain interactive. File and folder selection uses the operating system picker.

## Terminal footer

In **Settings → Terminal**, under **Below each pane (footer)**, choose which of **Folder**, **Git branch**, **Processor use** and **Memory use** to show. A new installation shows the folder and the branch; processor and memory are in the pane header. **Small graphs beside processor and memory** adds an optional 60-second trend. **Resource readings** under **In the pane header** sets the header and leaves the footer as it is. Each change applies at once to every open window. If the settings file cannot be read, a new terminal starts with the defaults and says so; a custom shell does not start.

Double-click selects a word and triple-click selects one row of the screen. Words end at spaces and at ``( ) [ ] { } < > " ' ` , ; |``, so paths and web addresses stay whole. Dragging after a double or triple click extends by words or rows.

Drag to see a character or row count in that pane. Ctrl+C or Ctrl+Shift+C copies the selection. Escape clears it, so Ctrl+C can interrupt the running program again. Ctrl+Shift+V and Shift+Insert paste when you have input control. A confirmation appears for two seconds after a clipboard copy or an acknowledged paste. Narrow panes temporarily hide resource readings to make room. Hiding the entire footer also hides these messages.

Programs receive Shift+Enter, Ctrl+Enter, Alt with a letter, and cursor and function keys with modifiers. AltGr always types text. AL keeps its own shortcuts for itself.

Settings → **Terminal** → **Mouse and clipboard** has two habits of other terminals, both off at first. **Copy text when you select it** copies when you release the button, and a plain click leaves the clipboard. **Paste with a right click** pastes with the same questions and limits as Ctrl+Shift+V. Shift+right click, the Menu key and **More** then open the pane menu, and a read-only pane says **Read-only**.

When a program asks for the mouse, clicks, drags and the wheel go to it. Hold Shift to select text, also by double and triple click, scroll or open the [pane menu](#use-the-pane-menu) instead. In a full-screen program without mouse support, the wheel sends arrow keys.

Hold Ctrl over a link to see its address and Ctrl+click to open it. Only `http` and `https` addresses open, and AL asks first when the text of a link shows another address. The pane menu has **Open link** and **Copy link address**.

A paste can hold up to 1 MiB (1,048,576 UTF-16 units). Above 65,536 AL asks first and shows the size. A long paste shows its progress, and Escape cancels the rest. The part that was already written stays.

Scroll with the wheel or Shift+PageUp and Shift+PageDown. The up arrow shows the distance from the live view. A down arrow marks new history rows since you scrolled away. When older rows roll off a full history buffer, AL shows **NEW OUTPUT** instead of estimating a count.

CPU is the recent share of all logical processors on the host. **Memory commit** is committed job memory. When a host reports only the high-water mark, the footer labels it **Peak**. Click CPU or memory to open that terminal’s resource history. Choose **1 min** or **5 min**, or pin the terminal to the sidebar to monitor it while working in another pane. Gaps indicate missing samples. For SSH, the readings describe the local client.

Folder shows the last recognized local PowerShell or CMD prompt, and appears with the first prompt of a new pane. Custom prompts and full-screen programs may leave it blank or stale. Git reads local HEAD metadata. Hover over the folder to see the full path.

## Drop files on a terminal

Drop files or folders on a terminal to type their paths, separated by one space, in the order of the drop. AL never presses Enter. The terminal under the pointer gets focus.

| Shell of the pane | Form |
|---|---|
| PowerShell, PowerShell 7 | `'C:\a b\it''s.txt'` |
| Command Prompt, custom shell, agents and others | `"C:\a b\file.txt"`, quotes only when needed |
| Git Bash | `'C:/a b/it'\''s.txt'` |
| WSL | `'/mnt/c/a b/file.txt'` |

The pane says why nothing was typed when it is read-only, when a network path is dropped on WSL, when the terminal is an SSH terminal, and when a name holds a line break or control character. Command Prompt still expands `%NAME%` inside quotes. In a custom shell, an agent terminal and any other terminal that is not one of the shells above, a name with `$`, a backtick, `!` or curly double quotes is refused, because the program there can run a part of it as a command. A name with a character that changes the direction of text is refused in every terminal. While Find, the AL command console or the command palette is open, or the terminal is busy or has ended, the pane says so and focus stays where it is.

## Reconnect to a session

1. In the current build, select **New screen** or press Ctrl+Shift+T. Open the **command palette** (Ctrl+Shift+P) and search for **New screen with** to choose a specific shell. Ctrl+Tab switches tabs and F11 toggles full screen.
2. Run a command, then close the window, or choose **Move to background** from the screen menu. The shell keeps running.
3. Use the release launcher from the same checkout under the same Windows account and sign-in session. Open **Explorer** (Ctrl+Shift+O) and select the terminal under **All terminals**. This list opens automatically in an empty window. A second window can observe it while the first stays open.
4. Type directly in an unclaimed terminal. **Take control** is only needed to transfer input from an existing writer.
5. To stop the shell and its child processes, choose **End terminal** and confirm.

The shell process lives in memory. Losing the host, signing out or restarting Windows ends it. Interactive Windows terminals allow 16 processes per group, including the shell, with a 1 GiB memory ceiling and a 5% default CPU limit. This lets PowerShell launch the npm wrapper, the native Codex CLI and helper processes together. Agents started with an account allow 64 processes, 8 GiB and up to 40% CPU. Extensions retain their separate limits of at most two processes and 384 MiB. Existing terminals retain their original job limits until replaced.

If an exchange with the session host breaks off, the pane reconnects without repeating the request. A refused request or a local error keeps the connection.

[Desktop guide](../../src/Apps/AL.Desktop/README.md) · [Session recovery tests](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011/lifecycle/endurance.md)

## Large PowerShell directories

Use `ls -Name` when you only need names. For a buffered listing, use `[Console]::WriteLine((ls -Name) -join [Environment]::NewLine)`. Formatting and writing full tables still dominates [measured listing latency](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/AVALONIA-SESSIONS/Listing/results.md).

### Projects and terminal CPU

Use **New project** in Explorer to group sessions. Open the palette to create a session in a project, move the current session, or edit the project's default limit per terminal. Moving a session preserves the workspace and running processes. Projects can also be removed while keeping their sessions.

A project can have a folder: use **Set project folder…** in its Explorer menu or in the palette. AL then proposes that folder when it asks where to start an agent in the project, and **Agents in project…** (in the palette **Agent history of this project…**) also suggests the project for runs in or below the folder. The project you gave a session yourself always wins.

Select the readings in a pane header, or **Terminal resources** under **More**, for a quick reading or a temporary adjustment. The Windows host accepts up to 40% of host CPU per terminal when its global and domain reservations have room. The default remains 5%. The project default applies per terminal. Session and screen budgets continue to control their respective group shares.
