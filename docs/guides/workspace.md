# Use AL’s Terminal

This guide says how to work with AL. Shortcuts, limits and the less common tools are in the [desktop reference](desktop-reference.md).

## Words

| Word | Means |
|---|---|
| Session | A named group of screens that AL saves and reopens |
| Screen | A tab of a session, with one pane or a split of panes |
| Pane | A part of a screen |
| Terminal | A running program that the session host keeps |
| Close | Remove a pane or a screen from its session |
| Move to background | Remove the pane and keep the terminal |
| In background | The state of a terminal that no pane shows |
| End terminal | Stop the program |
| Remove account | Make AL forget an agent account |
| Read-only | Shows a terminal and sends no input to it |
| Explorer, Details | The left sidebar and the right panel |
| Resources, Projects & budgets | The usage page and the budget window |
| Layout | A saved arrangement of screens and panes |
| Reconnect, Syncing | Connect again; catch up with the output |
| Limit group | A group whose limit new terminals count against |

The session host is the background process that owns the terminals.

## Find your way around

The title bar holds **AL** (Home), **Explorer**, the session tabs, the command search, **Settings**, **Details** and full screen. The row under it holds the screens of the current session. After the last screen are **+** and an arrow with more choices. The status bar at the bottom says where your keys go when that is not a terminal, shows the latest notice and the waiting agents, and counts the terminals in background. Starting AL again opens a new window in the running AL.

When an action takes longer than a moment, look for its name in the active tool or in the status bar. For example, the Sessions page can show that it is refreshing while the previous list stays visible. After a second, the label also shows the elapsed time. The status bar pauses that timer while a dialog waits for your answer. While files are copied or moved, the number shows how much of the data is done, out of 100, and **Cancel** stops the copy without leaving a partial file. Check the final message for the number transferred. Closing the window during a copy asks whether to wait or to cancel and close.

The keyboard focus marker follows the pane that receives input. When you focus the right dock, a stripe marks its focused group and the status bar names the tool. A pinned Problems view can still show output from a different terminal. Check the **Pinned** or **Following** label and process ID before opening a diagnostic. In **Watch**, you can stop a terminal watch and a TCP port watch separately.

If a window is doing several things, `+1` beside the current activity means one more operation is running. Click the activity or choose **Show notices** in the palette to see the list. A number beside **Notices** counts results that arrived behind a pinned failure. Opening the list clears that count and keeps the history.

Ctrl+Shift+P opens the command palette. It lists every command and the saved sessions. A command that cannot run now is dimmed and says why.

Ctrl+Shift+O opens **Explorer**, the tree of sessions, screens and panes. Use the chevrons to expand a branch and select a pane to focus it. F2 renames the focused row, and a right click opens the menu of the row. A terminal name belongs to its pane: it moves with the pane, and two panes of one terminal can have different names.

**All terminals** in Explorer lists every terminal of the session host; **Back to screens** returns to the tree. A row names the agent and account or the shell, or the pane when you named it. Under it are the folder when AL knows it, the session and screen or **In background**, and how long the terminal runs. **Read-only** and **Ended** are said first. **Show** focuses the pane that has the terminal or opens it, and **End…** asks before it ends the terminal. Enter shows and Delete asks to end.

The links at the bottom of Explorer open the pages: **Home**, **Sessions**, **Agent history**, **Resources**, **Connections** and **Settings**. Each page opens as a tab and has a heading, one line that says what it is for and, except **Settings**, its main button. Escape returns to the terminal and keeps the page open.

**Home** is the only start page (Ctrl+Shift+H), and a window without a screen always shows it. It offers **New terminal**, **Start agent…**, **Open session…** and **New connection…**. **Continue** lists the sessions with running terminals that no window shows, and **Recent sessions** the five used last.

For your first shell, choose **New terminal** and try `echo hello`. You can use **Choose shell…** first, or keep the default. Adding an agent account and configuring a project are optional.

**Settings → Features** applies to all open windows. You can turn Files and Quick Look, Task review, STT, Ask AL, Port Explorer, Session recipes and Compare output on or off independently. Search Settings for the tool to bring it back. Turning it back on leaves old menu choices and pending confirmations invalid. Open the action again. Disabling STT leaves text questions available. Enabling STT requires the [local speech package](build.md#optional-offline-stt-for-windows-x64) to record.

### Right dock

Click **Details** or press Ctrl+Shift+I to show or hide the right dock. Ctrl+Shift+D opens it and focuses the current tab. Use Left and Right on the tab strip to change views. Tab reaches the controls in a view. Esc or Ctrl+Shift+D returns to the active terminal. In a narrow window the dock floats over the terminal and closes on return.

- **AL** opens [Ask AL](desktop-reference.md#ask-al). Ctrl+Win+R brings the same editor into a wide popup at the bottom of the window, keeping the dock layout intact. The live transcript expands into the full editor after recording. With STT installed, an empty popup starts listening by default. Use **Float** and **Panel** to move between the two views.
- **Details** shows resources for the active or pinned terminal.
- **Files** follows the local folder detected in the active terminal, with your home folder as fallback. **Pin folder** keeps that location when you change panes. Browsing to another folder also pins it. Choose **Follow pane** to resume following. Use Ctrl+L for a path, Enter to open, F3 to preview a file and Space to mark it. Use [Find](desktop-reference.md#find-names-or-text) or Ctrl+F to filter names, Alt+F7 to include subfolders and Alt+Shift+F7 to search text. **Open Files** takes the folder, cursor and marks to the two-panel popup. To bring the active panel back, use **Move active panel to right dock** in the popup.
- **Problems** lists diagnostics from recent output. Choose a row to return to its terminal and preview the source location. **Pin terminal** keeps the list on that terminal as you work elsewhere. **Follow active pane** releases the pin.
- **Sessions** lists running terminals. Select a row to show that terminal, or choose **All sessions…** to browse the catalog.
- **Watch** sets a notification for a terminal, takes you to the watched terminal or stops the watch.

Choose **Show AL above Problems** to split the dock. Drag the divider to adjust the heights or double-click to reset. Drag tabs to reorder them or use their context menus to move them between groups. Up and Down on the tab strip switch groups. **Join groups** restores a single strip. A narrow window temporarily shows just the active group.

Search for `right dock` in the command palette to open a view directly. Drag the left edge to resize the dock or double-click to reset its width. **Auto-hide** folds the dock into an icon strip when focus leaves it. Choose **Pin** to keep it open. The layout saves the groups, selected tabs, split, width and dock pin. Folder and terminal pins, folder selections and watches last for the current window only.

## Work with sessions and screens

**+** or Ctrl+Shift+T adds a screen with the default shell. The arrow beside it offers the other shells, the agent accounts, **Reopen closed screen**, **New session…**, read-only views of running terminals and **Open session…**. **New session…** asks for a name and adds a session tab with one terminal to this window.

**Sessions** lists the saved sessions, the last used first, with a search by name. **New session** starts one. A row shows the number of screens and of running terminals and when the layout was last saved. For the selected session you can **Open** it, **Rename** it and **Delete** it, and see its screens, terminals and **Layouts**. **Delete** works once the session is closed. **Open** shows an open session or restores its latest layout as a tab of this window. A saved session with several windows opens the others beside it. You then have control of each free terminal; a terminal in use elsewhere opens read-only until you choose **Take control**. A pane that you closed or moved to background does not come back.

A marker tells sessions or screens apart. Choose it when you create or rename a session, or with **Rename screen…**.

### Screen and session tabs

The tabs of both rows work alike. The active tab, the tab under the pointer and the tab with the keyboard focus show a close button. Middle-click closes, double-click renames and right-click opens the menu of the tab. A drag along the screen row changes the order of the screens, which is saved with the session. A screen without a name is called by its place.

The menu of a screen tab has **Rename screen…**, **Move left**, **Move right**, **Move to new window**, **Close screen**, **Move to background** and **Reopen closed screen**. With two screens, **Show screen to the right** and **Show screen below** put them side by side. One window can hold several sessions, and shows one of them: selecting a session tab shows that session in the same place. The terminals of the others keep running. **Close session**, from the button or the menu of a session tab, closes that session, also its other windows, and shows the one you used before it. Its terminals keep running, and you can open the session again. **Move to new window** in the same menu gives the session a window of its own. Closing the window closes all its sessions; at the next start AL reopens the one that was shown.

**Reopen closed screen** brings back the screen that was closed last in this window, with its split, names and marker. A terminal that still runs is attached again. A shell that ended starts again from its saved profile. An agent is not started: its pane offers **Start again** and **New conversation**. A window remembers 10 closed screens until it closes.

## Close panes and screens

A terminal stays for as long as it has a pane in a session. **Close pane** (Ctrl+Shift+W) removes a pane, and **Close screen** removes every pane of a screen. When a closed pane was the last one that showed its terminal, the terminal ends:

- An idle shell ends without a question.
- When the shell may be running something, or AL cannot tell, AL asks: **End terminal**, **Move to background** or **Cancel**. Cancel is the default, and Esc cancels. A screen gets one question for all its panes.

**Move to background** removes the pane or the screen and keeps the terminal running, for work that must go on while you do not look at it. The status bar counts such terminals, **All terminals** lists them, and **End all terminals in background…** ends those that no other window controls.

Closing a window ends nothing. When you close the last one while terminals run, AL says how many keep running. Losing the host connection, a crash of AL and a restart of AL end no terminal either.

Closing a read-only pane, or one of several panes that show the same terminal, ends nothing. A pane in another window or in the saved layout of a session without a window counts too. A terminal that another window controls is not ended from this one.

When the session host is offline, **Close pane** and **Close screen** close the view and end nothing. AL says so, and lists the terminals that still run after you reconnect. **Move to background** waits for the host.

A shell is idle only when both are true: it has no child process, and it waits at its prompt. At its prompt means that the cursor is on the row of the newest prompt, and that the prompt was drawn after the last line you sent. So a script, a loop, `Start-Sleep`, `pause`, `set /p` or `read` makes AL ask, although none of them starts a process. Text that you typed and did not send does not. After you sent several lines at once, or answered a program, AL also asks for the next five seconds. AL also asks when it cannot see the prompt:

- agents, SSH, WSL and custom shells;
- shells without prompt marks (OSC 133), for example when a startup file replaced the prompt variable;
- a prompt of more than one line, a typed line that wraps, or a continuation prompt such as `>>`;
- a full-screen program, and the half second after a new prompt appears.

Two limits of the rule:

- Work that runs inside the shell without a process of its own after the prompt has returned is not seen, such as `Start-ThreadJob`, a registered event or a timer in PowerShell. Such a terminal ends without a question.
- A helper process that stays after a command, such as an MSBuild node, the compiler server, `ssh-agent`, `gpg-agent` or the file monitor of Git, keeps the terminal busy. AL then asks about a shell that looks idle.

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

**Start again** starts the same profile in the same pane. For an agent it continues the conversation, or lets you choose one when AL does not know which it was. **Close pane** asks nothing, because nothing runs. A command that failed before you typed `exit` can leave a non-zero code in the shell, and the pane then stays.

## Work with panes

Press Alt+Right to type in the terminal to the right. Alt+Left, Alt+Up and Alt+Down work the same way, including across screens displayed side by side. Moving focus to another pane leaves zoom. Ctrl+PageDown and Ctrl+PageUp cycle through the visible layout in row order and wrap at either end. Tab still goes to the terminal program and Ctrl+Tab switches screens.

**Split right** and **Split down** are in the pane header, the pane menu and the shortcuts. A screen holds up to four panes. Right-click a split button (or press Shift+F10 on it) to choose an agent account. **Show read-only copy below** shows the same terminal in a second pane.

The header shows the agent state, the title, the CPU and memory readings, the split buttons, **More** and **Close pane**. It says **Read-only** with **Take control**, and **Zoomed**, when they apply. The active pane always shows its buttons; another pane shows them while the pointer is over its header or a button there has the keyboard focus. A narrow header leaves out the charts, the readings, the text of the agent state and the split buttons, in this order. **More** then has **Terminal resources**, and **Take control** when the header has no room for it.

### Use the pane menu

Open the pane menu with a right click in the pane, with **More** in its header, or with the Menu key while the terminal or a button of the header, such as **More**, has the keyboard focus. Shift+F10 opens it on a button of the header; in the terminal it goes to the program. A program that uses the mouse receives right clicks itself; hold Shift then. The entries, in order:

- **Open link** and **Copy link address**, when you right-clicked a link.
- **Copy**, **Paste**, **Select all** and **Find…**.
- **Split right**, **Split down**, the same two with an agent and, when you have saved SSH profiles, **Split with SSH connection**.
- **Zoom pane** (**Restore pane** while zoomed), **Move to another screen** and **Show read-only copy below**. A pane can move to another screen, a new screen or a new window, and its terminal keeps running. A screen whose only pane moves away closes, and that pane cannot move to a new screen.
- **Rename…**, **Close pane**, **Move to background** and **End terminal…**.

Choosing an entry selects that pane first. An entry that cannot act now is disabled. A screen with four panes shows **No room**.

## Change text size in one pane

Ctrl+Plus (or Ctrl+=) enlarges the text of the focused terminal by one step and Ctrl+Minus reduces it; the numeric keypad works too. Ctrl+0 returns to the size from Settings. A size set for a pane is kept in saved layouts, and also works in a read-only pane. Hold Ctrl and use the wheel over another pane to resize its text while the keyboard stays where it is; turn **Zoom terminal text with Ctrl+wheel** off under **Settings → Keyboard** if you prefer ordinary scrolling. **Zoom pane** changes the space of the pane instead.

## Select, copy and paste

When an application enables bracketed paste, AL preserves tabs. In other programs it expands tabs to four spaces to avoid shell completion. If the mode changes while you confirm a paste, AL cancels it. See [Privacy and data](desktop-reference.md#privacy-and-data) for the lifetime of scrollback and saved text.

Drag to select; the pane counts the characters or rows. Double-click selects a word and triple-click a row of the screen, and dragging then extends by words or rows. Words end at spaces and at ``( ) [ ] { } < > " ' ` , ; |``, so paths and web addresses stay whole. Ctrl+C or Ctrl+Shift+C copies the selection and Escape clears it. Without a selection Ctrl+C interrupts the program. Ctrl+Shift+V or Shift+Insert pastes when you have control of the terminal, and AL asks first for several lines. A paste can hold up to 1 MiB (1,048,576 UTF-16 units); above 65,536 AL asks and shows the size, and Escape cancels the rest of a long paste.

**Settings → Terminal → Mouse and clipboard** has two habits of other terminals, both off at first. **Copy text when you select it** copies when you release the button. **Paste with a right click** pastes with the same questions and limits as Ctrl+Shift+V; Shift+right click, the Menu key and **More** then open the pane menu.

When a program asks for the mouse, clicks, drags and the wheel go to it. Hold Shift to select, scroll or open the [pane menu](#use-the-pane-menu). In a full-screen program without mouse support, the wheel sends arrow keys. Programs also receive Shift+Enter, Ctrl+Enter, Alt with a letter, and cursor and function keys with modifiers. AltGr always types text.

Ctrl+Shift+F finds text in the terminal; **Earlier** loads older rows. The host keeps up to 10,000 rows. Scroll with the wheel or Shift+PageUp and Shift+PageDown. An arrow shows how far you are from the live view and marks new rows.

Hold Ctrl over a link to see its address and Ctrl+click to open it. Only `http` and `https` addresses open, and AL asks first when the text of a link shows another address.

## Drop files on a terminal

Drop files or folders on a terminal to type their paths, separated by one space, in the order of the drop. AL never presses Enter. The terminal under the pointer gets focus.

| Shell of the pane | Form |
|---|---|
| PowerShell, PowerShell 7 | `'C:\a b\it''s.txt'` |
| Command Prompt, custom shell, agents and others | `"C:\a b\file.txt"`, quotes only when needed |
| Git Bash | `'C:/a b/it'\''s.txt'` |
| WSL | `'/mnt/c/a b/file.txt'` |

The pane says why nothing was typed: it is read-only, busy or ended, it is an SSH terminal, a network path was dropped on WSL, or a name holds a line break or control character. Command Prompt still expands `%NAME%` inside quotes. In a custom shell, an agent terminal and any other terminal that is not one of the shells above, a name with `$`, a backtick, `!` or curly double quotes is refused, because the program there can run a part of it as a command. A name with a character that changes the direction of text is refused in every terminal.

## Terminal footer

**Settings → Terminal**, under **Below each pane (footer)**, sets which of **Folder**, **Git branch**, **Processor use** and **Memory use** the footer shows. A new installation shows the folder and the branch, because processor and memory are in the pane header. **Small graphs beside processor and memory** adds a 60-second trend, and **Resource readings** sets the header. A narrow pane hides readings to make room.

The folder is that of the last recognized PowerShell or Command Prompt prompt; custom prompts and full-screen programs can leave it blank or old. The branch is read from the local Git files. CPU is the recent share of all logical processors. Memory is committed job memory, or the peak when the host reports only that. Click a reading to open its history, over 1 or 5 minutes, and pin it to **Details** to watch it while you work in another pane. For SSH the readings describe the local client.

Click the detected folder to browse it in [Files](desktop-reference.md#files). Press `Ctrl+Shift+M` to switch between Files and the terminal. Right-click a folder or press **Shift+F10** to start a terminal, session or agent there. **Open both folders in split terminals** starts a new screen with one pane per folder. **Esc** returns from the menu to the list, then to the terminal.

## Choose a shell

AL offers PowerShell 7, Windows PowerShell, Command Prompt, Git Bash and WSL when they are installed. Git Bash has to be installed for all users. When it is installed only for your account, at its standard place, **Settings → Sessions & startup** says so and **Use as custom shell…** saves that file as the custom shell. WSL opens your default distribution. Change the default under **Default shell** on the same page. The list needs the session host; without it, it shows the stored choice and offers **Reconnect**.

- **Load my shell startup files** is on by default, so shells start with your PowerShell profile, Command Prompt AutoRun or Bash startup files, with your aliases and prompt. Turn it off for new shells that should start without them. WSL always runs its own startup files. A shell with an agent account never loads yours, because they could replace the account.
- The same page takes one local `.exe` of your own as a custom shell, with one argument per line. **Remove** removes it. AL asks you to approve the file before it first runs and again when it changes.
- WSL and the custom shell cannot use an agent account. CPU, memory and process limits do not cover programs inside WSL.
- A saved layout keeps the shell of each pane. If that shell is missing, the pane stays empty and AL names the shell.

## Settings and appearance

A setting takes effect as soon as you set it, in every open window, and is kept for the next start. Text and number fields are saved when you press Enter or move on; Escape restores the saved value. A value that cannot be used is not saved, and the reason appears under the field. A closed list changes only when you open it and choose.

**Settings → Appearance** has the theme, the interface font, the terminal font and text size, and **Shadows and fades**. **Use the theme's fonts** restores the fonts of the theme. The Contrast theme always turns shadows and fades off. **Reset this page** asks first and returns the settings of a page to their defaults; **Agent accounts** has none.

**Settings → Keyboard** lists every action, where it works and its keys. **Find an action or keys** filters it, for example `split`, `ctrl+shift+d` or `not set`. Select the keys of an action, press the new ones and press Enter; Esc keeps the old ones. While a row records, **Remove** leaves the action without keys and **Reset** returns the default. Keys that another action uses can be moved with **Move to this action**.

**Settings → Sessions & startup → When AL starts** chooses between **Reopen the last session** and **Show Home**.

## Use several Claude Code or Codex accounts

Each agent account in AL is a name, an agent and its own configuration folder. AL starts the agent with that folder (`CLAUDE_CONFIG_DIR` for Claude Code, `CODEX_HOME` for Codex), so accounts stay signed in side by side and you never sign out to switch.

1. Open **Settings → Agent accounts**, or choose **Manage accounts…** in the command palette. **Found on this computer** lists account folders that the agents already use, such as `.claude`, `.claude-work` or `.codex` in your user profile. Choose **Add** next to the ones you want, or **Add all**. Under **Add another account**, choose **New account…**, or **Use another folder…** for a folder in another place.
2. Each account shows one state: **Signed in**, **Not signed in**, **Needs approval of the program**, **Not checked yet**, **Checking…** or **Folder missing**. AL runs an agent program only after you approve that exact file. Choose **Approve and check**, review the file and its fingerprint, then choose **Approve**. AL checks every account of that agent, and asks again when the file changes.
3. Choose **Sign in** next to an account that is not signed in. The agent's own sign-in runs in a terminal. Then choose **More → Check again**.
4. Choose **Start** next to the account. **More** also holds **Start in another folder…**, **Open folder**, **Rename**, **Make default for** the agent, **Move up**, **Move down** and **Remove account…**. The first account of each agent is its default one, and the account lists follow this order.

**Start agent…** on Home, **Agent accounts** in the new screen menu and the split menus show the same account menu. A row names the agent and the account, says **signed in**, **not signed in**, **not checked** or **needs approval**, and shows below it the folder that a click uses, or **asks for a folder**. Click a row or press Enter to start. That folder is the one of the current terminal when you chose it for an agent before or it is the project folder, otherwise the folder of the newest run of the account. A program can print any prompt, so another folder is only suggested in the folder picker.

The submenu of a row (Right arrow, or the arrow of the row) holds **Start in another folder…**, **Resume a conversation…** and, outside the split menus, **Open shell with this account**. **Add agent account…** and **Manage accounts…** end the menu; without an account the Home button reads **Add agent account…**. The command palette has a start command for each account, with its sign-in state.

Before the start, AL asks you to review the program when it is new or changed. When project settings of the folder can replace the account's login, AL asks too; after **Start anyway** it asks again for that agent and folder only when the settings change. If you cancel, or change the screen before you answer, nothing starts.

- AL never reads, copies or changes sign-in data, and never switches accounts by itself. **Remove account…** makes AL forget an account. The folder and its sign-in stay on disk.
- Several Claude Code processes can share an account. Two Codex processes that refresh one sign-in at the same time can both lose it, so AL asks before it starts a second one. Give parallel Codex work separate accounts when you can.
- Pane headers, tabs, Explorer and the terminal lists show the account and whether an agent works, waits for you, has finished or has failed. This also works for an agent that you start by typing its name in a shell. Press Ctrl+Shift+A, or select the waiting count in the status bar, to go to the next agent that waits. The taskbar button flashes when an agent that you are not looking at needs you, or finishes after longer work; turn this off under **Settings → Terminal**.
- The state is what the program reports (OSC 7501). A program that reports nothing shows no state. When a program ends inside a shell without cleaning up, AL forgets its unfinished state, keyboard mode and mouse mode once the shell runs nothing else. Shells in WSL and over SSH do not tell AL when their programs end.
- AL starts Codex with `--no-daemon`, so its work stays in the pane and within the pane's limits. An older Codex refuses this option with `unexpected argument`; update it. When you type `codex` in a shell yourself, add the option if a Codex background server runs on this computer.
- Other settings can replace or restrict an account's sign-in, for example an API key. The accounts page warns about settings in the account folder and, for Claude Code, about managed settings of this computer, and **Details** names them. AL shows names of settings, never their values, and does not check project settings of Codex.
- A default folder (`.claude` or `.codex`) is also used by the CLI outside AL. For Codex, avoid running both at the same time. Claude Code keeps some settings of its default account in `.claude.json` beside the folder, so it may ask its first questions again in AL.
- The search for accounts compares names of files and folders in your user profile, `CLAUDE_CONFIG_DIR` and `CODEX_HOME`. It opens no file and starts no agent.
- New accounts are suggested in `.al\accounts` in your user profile, which other users of the computer cannot read by default. Account names and folders are stored in `%LOCALAPPDATA%\AL\Agents\profiles.json`.
- **Installed agents** shows the program AL starts: the one on `PATH`, otherwise the newest one you chose and approved. If that file can no longer run or is gone, the next start asks for another one.

## Agent history

**Agent history** (Ctrl+Shift+Y) lists the agents that AL started with an account in the last 90 days, waiting ones first. You can go to a running agent, or resume a conversation of an ended one on its account, also after `/clear` or `/new`. **Search runs** narrows the list by account, agent, folder, project or state, and **Clear filter** shows all again. **Delete ended runs…** deletes only the ended runs in the list. **Start agent…** opens the account menu.

A conversation without a message is not offered. AL stores the account, folder, times and conversation IDs, encrypted for your Windows user, and no conversation text. To follow conversations it asks the agent for the ID after a message, and starts Codex with its conversation ID as the terminal title. If an agent never answers about its first message, AL records the conversation it was started with. Agents that you type into a shell yourself are not recorded.

## Save and recover a session

AL reopens your last session at start, with its screens, splits, focused pane and theme. **Save layout** stores the current screens under a name; AL also saves layouts automatically and keeps the ten most recent automatic ones. Under **Layouts** of a session, **Restore** brings back a layout or one of its panes and **Delete** removes it. **Restore a layout…** and **Save layout…** are also in the command palette. A session can have at most 8 windows.

If the AL window stops responding or exits unexpectedly, the session host keeps running your terminals. Reopen the same copy of AL to reconnect. When you restore a session, layout or pane, the active copy gets input if the terminal is free. If another window still controls it, the pane stays read-only and offers **Take control**. A short connection loss also reconnects to the same live process. A pane that was read-only stays read-only on reconnect.

During restore, **Attaching…** means AL is connecting the pane to the live process. **Checking control…** means it is asking the host for input rights. Wait for the result before deciding whether to take control. The window reports panes that still need attention separately from usable terminals.

After a layout change, AL prepares a complete copy while the window can still respond. A background worker saves the first copy immediately and combines later edits over two seconds. It can finish a prepared save while the window is frozen. If the app exits before a write finishes, AL uses the most recent complete save.

Sessions are saved in one database, `%LOCALAPPDATA%\AL\Workspaces\workspaces.db`. A database of another format is left unchanged and AL says why. Signing out, restarting Windows or losing the session host ends the shells. A saved pane then says **Not running here**, also when another copy of AL, such as a Debug build, still runs its terminal. Layouts keep panes and profiles. Screen contents and scrollback stay with the live host. AL never runs earlier commands again.

### After a restart

**Sessions** shows **After a restart** for a session with an ended terminal, or when you choose **After a restart…** in the menu of a session tab or of a missing pane, or **Recover this session…** in the palette.

**Start the ended terminals again** asks once and then starts them on every screen, each in its saved folder with its saved profile. For a session that is not open the button reads **Open and start the ended terminals**. Agent terminals are started one at a time and SSH terminals are reconnected, both from the pane menu; a restored agent pane offers **Choose a conversation** and **New conversation** on the same account. On one screen, **Start the ended terminals on this screen…** does the same from the pane menu, and **Start saved profile** starts one pane.

Under **More**, for an open session:

- **Folder and tool to use after a restart…** saves a recovery folder for the session, which overrides the suggestions for single terminals. AL samples the prompt of PowerShell and Command Prompt terminals that you control. A prompt can be forged or customized, so check a suggested folder. Up to 128 suggestions are kept for 30 days, protected for your Windows user.
- **Continue the saved conversation or connection…** resumes one Codex or Claude conversation on its saved account, or starts a new SSH connection to an alias. Leave the conversation ID blank to choose one in the agent. For SSH, check the configuration and approve the launch.
- **Keep the text of the current terminal…** asks before it saves the screen and recent history, up to 500 rows and 64 KiB, in place of the text kept earlier. Output can contain secrets. The text is protected for your Windows user and expires after 24 hours; AL keeps it for at most 32 sessions. Use **View the kept text** or **Delete the kept text…**.

[Recovery design and verification](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/plans/SESSION-CONTINUITY.md) · [Session recovery tests](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011/lifecycle/endurance.md)

## Resources and limits

**Resources** shows **Running terminals**: name, session and screen, CPU, memory, processes and CPU limit, the busiest first. Under the table are the totals of all terminals. Enter or a double click shows the selected terminal. **Limits** says what it may use and changes it with **Apply**, until the terminal ends: **No limit**, **Economical** (5% of the processor, 1 GiB of memory, 16 processes) or **Custom**, where an empty field is no limit. A read-only terminal needs **Take control** first. **Details** has what was asked for, what is in force and what comes from the group, and **Capacity for new terminals**: AL runs up to 32 terminals, 16 of them at most in the Small group, and a limit reserves nothing. Without a connection the page says **The session host is offline.** and offers **Reconnect**.

**Details** in the [right dock](#right-dock) shows the same for the selected or pinned terminal, with its history chart, and **Open Resources** opens the page.

New shell terminals have no limit. **Settings → Sessions & startup → Limits** gives them the **Economical** or **Custom** limits instead. Terminals of an agent account and of extensions keep their own limits. The limit group for new terminals is there too, see [Limit groups](desktop-reference.md#limit-groups).

When a terminal reaches its process limit or comes close to its memory limit, a notice names the limit, and **Raise limit** opens that terminal’s limits. AL looks while its window is active.

### Projects & budgets

**New project** in Explorer groups sessions. From its menu or the palette you can start a session in a project, move the current one, edit the default CPU limit per terminal and remove the project; its sessions stay. The limit is **Same as Settings**, **Economical** or a percentage of your own. **Set project folder…** gives the project a folder, which AL proposes when it asks where to start an agent in one of its sessions.

**Projects & budgets…** opens the budget window. It lists the sessions by project, and takes a shared CPU budget for a session, one for each screen and an override for a terminal; clear a field to inherit. A screen offers the same three choices as a project. **Plan** shows the CPU limit each linked terminal would get, or **No limit** when nothing sets one, and **Host cap** the last confirmed limit, not the usage. **Save policy** stores the project and the limits. **Apply to live terminals** replaces the CPU limits of the listed terminals, and removes the limit of a terminal for which nothing sets one; you need control of each that it changes, and if the host refuses one, the changed limits are restored. A terminal of an agent account or of an extension keeps its own limit where nothing sets one, and **Plan** says so. Where something does, the budget sets the limit of an extension terminal to it, but never above what its package declares. **Discard edits** resets the draft.

A session budget of 8% over two terminals gives each 4%, and a screen capped at 2% with one of them lowers it to 2%. Unused shares stay unused. Saved group budgets are checked again when a screen or its terminals change.

## Open an SSH or Remote Desktop connection on Windows

Choose **New connection…** on **Home**, or **Add connection** on **Connections**. Choose SSH or RDP and enter a name and host; SSH also accepts an OpenSSH config alias and a remote user, and both accept a port.

- **Connect** opens an SSH screen. **Split right** and **Split down** place an SSH terminal beside the active pane. The command palette finds a saved profile by name or host.
- **Open in Remote Desktop** starts the Windows client, which does the sign-in. Opening it does not confirm that the sign-in succeeded.
- When the SSH client exits with code 255, the pane stays and offers **Reconnect**; a normal `exit` closes it. A restored SSH pane offers **Reconnect** too, and **Choose connection…** in its menu when its profile was deleted.
- AL stores profiles in `%LOCALAPPDATA%\AL\Connections\profiles.json`. OpenSSH and Remote Desktop handle credentials and trust prompts. Deleting a profile leaves its running clients open.

## Dialogs

Dialogs open inside the current window, and other AL windows stay usable. Escape cancels and returns focus to where it was. A question that destroys something starts on Cancel. File and folder selection uses the picker of Windows.

## Large PowerShell directories

Use `ls -Name` when you only need names. For a buffered listing, use `[Console]::WriteLine((ls -Name) -join [Environment]::NewLine)`. Formatting and writing full tables dominates the [measured listing latency](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/AVALONIA-SESSIONS/Listing/results.md).

[Desktop guide](../../src/Apps/AL.Desktop/README.md)
