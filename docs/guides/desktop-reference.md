# Desktop reference

Shortcuts, the command palette, the AL command console, limits, discovery, extensions and developer mode of [AL.Desktop](../../src/Apps/AL.Desktop/). The words and the tasks are in [Use AL’s Terminal](workspace.md). For how the pieces fit together see [Architecture](../ARCHITECTURE.md).

## Shortcuts

| Action | Default shortcut |
| --- | --- |
| Split right or down | Alt+Shift+Plus or Alt+Shift+Minus |
| Close the active page or pane ([close rule](workspace.md#close-panes-and-screens)) | Ctrl+Shift+W |
| Focus a neighboring pane, including across visible screens | Alt+Arrow |
| Focus the next or previous pane, wrapping at either end | Ctrl+PageDown or Ctrl+PageUp |
| Resize the pane toward that side by 5%, within 10% to 90% | Alt+Shift+Arrow |
| Zoom the pane | Ctrl+Shift+Z |
| Make panes equal, scroll to bottom | none, assignable |
| Select screen 1 to 9 | Ctrl+Alt+1 to Ctrl+Alt+9 |
| New screen with the default shell | Ctrl+Shift+T |
| New session | Ctrl+Shift+N |
| Settings | Ctrl+Comma |
| Show or hide Explorer | Ctrl+Shift+O |
| Show or hide the [right dock](workspace.md#right-dock) | Ctrl+Shift+I |
| Focus the right dock or return to the terminal | Ctrl+Shift+D |
| Start [STT](#speech-to-text-stt) with the optional voice tools | Ctrl+Shift+R |
| Switch views on the dock tab strip, return to the terminal | Left or Right, then Esc |
| Full screen | F11 |
| Open the AL command console | Ctrl+Shift+Space |
| Open or dismiss the command palette | Ctrl+Shift+P |
| Go to the next waiting agent | Ctrl+Shift+A |
| Open Agent history | Ctrl+Shift+Y |
| Open Ask AL or focus it in the dock, hold to speak or double-tap for hands-free STT | Ctrl+Win+R |
| Show Files or return to the terminal | Ctrl+Shift+M |
| Bigger, smaller and default terminal text | Ctrl+Plus, Ctrl+Minus, Ctrl+0 |

These can be changed or removed under **Settings → Keyboard**: record any chord with Ctrl or Alt, or a function key. The following are fixed:

| Action | Shortcut |
| --- | --- |
| Next or previous tab | Ctrl+Tab or Ctrl+Shift+Tab |
| Home | Ctrl+Shift+H |
| Close an overlay or return from a page | Escape |
| Rename the selected item in Explorer | F2 |
| Find in the active terminal | Ctrl+Shift+F |
| Copy the selection | Ctrl+Shift+C, or Ctrl+C while text is selected |
| Paste | Ctrl+Shift+V or Shift+Insert |
| Scroll history | Shift+PageUp or Shift+PageDown |
| Previous or next prompt | Ctrl+Shift+Up or Ctrl+Shift+Down |
| Show context actions in a terminal or Files | Ctrl+. |

Alt+Arrow without a pane on that side and Alt+Shift+Arrow without a split in that direction go to the program. Ctrl+Alt is AltGr: when the keyboard layout types a character with AltGr and a digit, the program gets that character and the screen shortcut does nothing.

## Window, status bar and command palette

The app starts maximized with Explorer hidden. Above 1100 px the command search shows its text and shortcut, below that only its icon. Session tabs and screen tabs that do not fit scroll, also with the mouse wheel. The command palette can hide or show the session tabs of a window; the screen row is always shown.

The status bar shows where keys go when that is not a terminal (the AL command console, Find, the palette, a page, **Read-only** or **No terminal**), then the latest notice, and on the right the waiting agents, the terminals in background, **Session host offline** with **Reconnect**, and **Notices**, the last 50 notices of this window. A failure stays until you dismiss it or a newer failure arrives, information and success leave after 10 seconds, and a warning stays until the next notice. **Show notices** opens the list with the keyboard on the newest one: arrow keys move, Enter runs the action of a notice and Esc closes it. The list is not saved.

Search the command palette by keyword or process ID, and use the arrow keys and Enter, or click. An empty query shows the most recent commands in this window, then the groups Terminal, Pane, Screen, Session, Project, Window and App. While Files is open, its actions appear first. A command that cannot run is dimmed, says why and comes after those that can. These commands act on the application without running shell text. **New window** opens another independent view, and **Choose default shell…** opens the **Default shell** list in Settings (see [Choose a shell](workspace.md#choose-a-shell)). **Preview terminal** shows a read-only picture of a terminal.

## Ask AL

Press Ctrl+Win+R while AL has focus, click **Ask AL** on the status bar or choose **Ask AL** from the palette. Ask AL slides up from the lower center of the window, even when the editor was in the dock. Reduced effects skip the slide. With STT installed, an empty popup starts listening by default. Existing drafts and answers stay quiet. Choose the scope above your question. One account and model apply across scopes and windows.

The expanded AL window uses about 90% of the terminal height. The header identifies the assistant and active account. Scroll the transcript to read a long answer while the input stays below it.

| Input | Result |
|---|---|
| Enter | Review the question and any attached sources. Choose **Allow and send** to continue, or Esc to cancel. |
| Ctrl+Enter or **Send** | Send the current Global question directly, including the previous question if **Follow up** is checked. Project questions still require approval for new projects and saved decisions. |
| Shift+Enter while typing | Insert a line break. |

A direct send applies only to the current request. Local settings commands always ask before applying a change. **Local only** keeps project summaries on this computer.

| Scope | What AL uses |
|---|---|
| **Global** | Your question and, if **Follow up** is checked, the previous question in this conversation. AL attaches no project history, decisions or terminal output. This is the default when no project is enabled. |
| **All enabled projects** | Recorded activity from the projects enabled in **Settings → Global & projects**. The initial range is 12 hours. |
| The name of an enabled project | Activity for that project in the selected time range. If there are no matching sources, AL explains why and keeps the question local. |

For a general question, choose **Global**, select an account in **Settings** and press Enter to review. Local settings commands also work without an account. Try `/sounds off`, `/volume 40` or `/stt cpu`. Supported device choices are `auto`, `cpu` and `gpu`. You can also say “Wyłącz dźwięki”, “Ustaw głośność na 40” or “Ustaw STT na GPU”. Review the change and choose **Apply**. AL only interprets these commands in your own Global draft. A reply cannot change settings.

### Ask about a project

The project list comes from AL Explorer. To register another project, open the command palette with Ctrl+Shift+P and choose **New project…**. Opening a local repository alone does not add it. The checkboxes under **Projects in AL Explorer** enable memory. Choose the active question scope in Ask AL after saving.

1. Select **Set up projects…** in Ask AL. If you have no projects, AL asks for a project name first. Select the projects AL should remember and save. Choosing a model alone leaves project memory off. Use **Assign session to project…** in the command palette to include a session. Collection starts after you enable the project.
2. Optionally select a trusted local Git root or a folder of local CI results for each project. AL reads up to 200 commits reachable from HEAD and checks the 200 newest JSON files directly in the reports folder. A report contains `mode` (`fast` or `full`), full hexadecimal `commit` and `tree` IDs, a Boolean `passed` and an ISO 8601 `finished` timestamp. Keep reports for different working trees separate. **Refresh** requests a new import.
3. Keep **Local only** for an offline summary. For a written answer, choose an existing Claude Code or Codex account and optionally enter a model ID. Use **Check sign-in** to verify the program and account. One selection applies to all AL windows. If the provider fails, the local sources remain available. AL never switches providers automatically.
4. Type a question such as “Co zmieniło się w projektach przez ostatnie 12 godzin?” and press Enter. In the popup, **What changed?** asks about the selected range. **What's waiting?** checks panes currently waiting for input. These buttons are available when the draft is empty.
5. To speak, use [Ask AL voice](#ask-al-voice). Esc cancels a recording or a pending question. When idle, Esc closes the popup and restores focus.
6. Choose **Open source** to inspect the first reference or **Sources** to see the list in the dock. A live link checks the original session, host generation, account and pane. An unavailable pane stays closed. You can inspect a commit summary or open Agent history for an ended run.

After a model answers, **Follow up** includes your previous question with the next one. Project questions use fresh evidence. AL leaves the generated answer out of every request. Clear the checkbox to ask independently, or use **New question** to clear the answer. Changing the project or time range also clears the answer.

Choose **Panel** to move the same draft, pending request or answer into the right dock. **Float** brings it back to the popup. To go straight to the dock, choose **Open Ask AL in right dock** from the palette. Once a question is sent, close the popup with × or click the terminal to work while the answer arrives. Use **View** on the notice to return. Esc cancels the pending request.

### Ask AL voice

Install the [Windows STT package](build.md#optional-offline-stt-for-windows-x64). Use the microphone inside Ask AL for a question. The title bar STT button targets the terminal.

| Action | How to use it |
|---|---|
| Type a question | Press Esc to cancel recording and type, or turn off **Start listening when I open an empty Ask AL popup**. |
| Talk while holding | Hold Ctrl+Win+R or the STT button for 500 ms. Wait for REC or the rising tone. Release to keep a draft. |
| Talk hands-free | Tap Ctrl+Win+R once or click **Ask AL** to open an empty popup. With listening on open disabled, double-tap within 350 ms or click **STT**. |
| Keep a draft manually | Click Stop, press Shift+Enter or press the shortcut again while listening. |
| Ask now | Press Enter to review or use Ctrl+Enter or **Send** to submit. During hands-free recording, AL waits for the final transcript and applies the same project and sharing checks as for a typed question. |
| Discard a recording | Press Esc to restore the previous draft. |

While you speak, a wide strip shows **REC**, the elapsed time and a live transcript. Wait for **REC** before speaking. The preview can change as AL recognizes more words. The strip expands into the full question editor when the microphone closes. After a pause, the default is to keep an editable draft. Press Enter to review or Ctrl+Enter to send directly in Global. Without an account, the draft stays in the editor. Saving your initial settings preserves the draft without sending it. After selecting a project, press Enter to review the question and sources.

If recognition ends without a final transcript, AL keeps any visible preview as an incomplete draft for review. It never submits that preview automatically. If there are no recognized words, use **STT** to try again or type your question. AL uses the local input level and recognized words to detect pauses. A loud room can affect detection. The recording limit is 30 seconds.

Watch the **STT** control inside Ask AL. While the microphone starts, you can cancel. The ring around **■ Stop** pulses during capture. **REC** stays visible through the stop request until the worker releases the microphone. The next label tells you whether the final text will become a draft or continue as a question. Reduced effects and the Contrast theme keep the cue still. The STT control in the title bar targets the terminal.

If you release the key before the microphone is ready, AL says **The speech model is still loading. Hold the key again in a moment.** and goes on loading the model.

If you close the popup while AL is answering, look at the **Ask AL** button in the status bar. An ellipsis indicates a pending question, a check mark indicates a ready answer and an exclamation mark calls for review. Choose **View** on the notice to return to the result. The progress label follows a question between the popup and the dock.

Open **Settings** in Ask AL and choose **Ask AL voice**. You can change the hold time (300–1,500 ms), mute the ready, captured, answer and error cues, or adjust their volume. [Device settings](#stt-device) apply to the terminal too. Preparing a model leaves the microphone closed.

Hands-free pause detection defaults to 1,500 ms. Disable it for long pauses or choose a delay from 800 to 3,000 ms. By default a pause leaves an editable draft. **Start listening when I open an empty Ask AL popup** and automatic submission are independent. AL respects saved preferences. Automatic submission requires a recognized preview, a nonempty final transcript, an empty starting draft and continued focus. Automatic submission in Global always opens a review. For a project, the selected provider can receive the question after project approval. Leaving the editor during recognition prevents automatic submission.

### Privacy and data

Open **Ask AL → Settings → Privacy & data** to see the saved retention period, local storage limits and what an AI provider can receive. The tab is read-only. Edit retention in **Global & projects** and automatic submission in **Ask AL voice**.

| What AL keeps | When it goes away |
|---|---|
| Current screen and up to 10,000 scrollback rows in SessionHost memory | Older rows roll off. Ending the terminal releases the live screen. Closing the window alone can leave it running. |
| Text you explicitly save in `Workspaces\Archives` | Each archive holds up to 500 rows or 64 KiB, whichever comes first. Copies expire after 24 hours. AL keeps up to 32 and removes the oldest first. |
| Remembered terminal folders in `Workspaces\Folders` | Up to 128 entries for 30 days. These are separate from saved text. |
| Agent history in `Agents\runs` | Cleanup removes runs after 90 days of inactivity or beyond the 500 most recent entries. It protects running agents. Deleting a run in AL leaves the provider's conversation alone. |
| Activity and decisions in `Memory\memory.db` | Activity expires after 1–365 days, 90 by default. Decisions stay until deleted. Clearing or deleting a project removes both after confirmation. |
| Speech samples in memory | STT releases audio when recognition finishes, fails or is cancelled. Choosing to record does not grant permission to share a project. |

These folders are under `%LOCALAPPDATA%\AL`. Cleanup happens when AL accesses or maintains a store. A provider may keep its own copy of questions and evidence under its own policy.

### Review activity and decisions

- **Activity** searches recorded metadata and saved decisions. The time selector includes today in local time, rolling ranges and **Since review**. Read the last page of an unfiltered catch-up, then choose **Mark reviewed**. Later imports stay unread even if their timestamps are earlier.
- **Attention** shows current waits and up to 256 unresolved failures. A later result for the same operation can resolve a failure. The earlier event stays in Activity. Optional waiting hints appear in Ask between 08:00 and 22:00 local time. Snooze one project for 30 minutes or mute it until AL closes.
- **Memory** stores decisions you enter yourself. Choose **Save decision…** in Activity to link a note to a displayed source. In Memory you can link a new decision to the one it supersedes. Both remain available until deleted. Open a decision to inspect its source or delete the note. **Include saved decisions** adds eligible decisions to the evidence selection for a question and requires review. A handoff can include visible decisions.
- **Handoff…** opens an editable draft with up to 32 sources. Remove sensitive details and choose a destination. Review the final text before terminal insertion. AL leaves submission to you.

### Data and sharing

AL records session and agent metadata, selected commit subjects and CI outcomes. This history excludes shell output, command lines, conversation bodies and audio. Collection can have gaps when AL is closed or a run has no recorded project. The default activity retention is 90 days, adjustable from 1 to 365. Decisions remain until deleted. Clearing a project in the settings or deleting it deletes its activity and decisions, and AL asks first. If AL cannot read its settings or the project list, it stops using the memory and keeps it on disk. Changing a trusted folder removes the previous folder's evidence.

The selected CLI may use a cloud service. The first request for a project shows the question and selected evidence. Approval lasts until you save the project or model settings, switch on submitting after a pause, or close AL. Each request includes up to 32 sources within a 12 KiB evidence budget. Project names, commit subjects and notes may contain sensitive text. A source ID links an answer to a record, so you can check the claim yourself. CLI login, network access and retention depend on the provider.

## STT device

Press Ctrl+Shift+P, choose **STT settings…** and select a device. Save your changes. The device choice applies to new recordings in both the terminal and Ask AL. The recording status shows CPU, CUDA or CPU fallback.

| Choice | Behavior |
|---|---|
| Auto | With the optional GPU package, the first recording uses the CPU when there is no previous result. AL then benchmarks both engines. It prefers CUDA when the median inference time is more than 5% lower. |
| CPU | Use the local INT8 model and leave the graphics card free. |
| GPU | Use the [NVIDIA package](build.md#optional-nvidia-acceleration). CPU fallback is on by default. Switch it off to require CUDA. |

Use **Run benchmark** to measure both engines before the first recording or after changing the driver. This compares the median of three warm inference runs on a three-second synthetic signal. The times exclude model loading, microphone capture and recognition accuracy. A cold GPU model may take several seconds to load. Wait for REC.

**Keep the model ready between recordings** retains one idle worker for 30 seconds by default. Select a timeout from 15 to 600 seconds or turn it off. AL requires 3.5 GiB of free GPU memory to start CUDA and releases an idle GPU model below 1 GiB free. A model that is still loading is kept too, even with this setting off.

A failure after the microphone starts does not lose the recording. If CUDA fails, for example for lack of memory, the worker goes on with the CPU model. If the worker stops, AL sends the audio it received to a CPU worker and shows that text. A recording that had not ended stays a draft, and AL says that it ended early. After such a GPU failure **Auto** uses the CPU until you change the device, run the benchmark again or restart AL, and the settings say why. With **GPU** and CPU fallback off, AL shows the failure instead. A GPU that cannot start at all is left alone for a minute.

## Speech to text (STT)

With the [optional Windows voice tools](build.md#optional-offline-stt-for-windows-x64) installed, select a writable terminal. Click **STT** next to command search or tap Ctrl+Shift+R to start. To check the shell and process ID first, choose **STT…** in the palette and press **Record**.

If you release the key before the microphone is ready, AL says that the speech model is still loading. Hold the key again in a moment.

Speak when **REC** appears. A red outline surrounds the destination pane, including its header and footer. It gets brighter as the microphone level rises and fades to a softer red during pauses. Other panes keep their usual borders. The outline disappears as soon as recording stops. Reduced effects and the Contrast theme keep the outline and recording dot steady. Wider panes also show a level meter and timer.

The microphone follows the cursor. If the cursor is hidden or you are reading earlier output, look near the bottom of the pane. The muted preview shows the latest lines of the current clip. Any word can still change. This preview stays out of the terminal buffer.

Press Enter once to stop and insert. AL waits for the final words and key release, then pastes a single line without sending Enter to the program. Continue editing in the terminal. The stop button and a second tap of Ctrl+Shift+R do the same. For push-to-talk, hold the shortcut for at least 400 ms and release R to stop and insert.

Choose **Edit** or press Shift+Enter while recording to review the full text first. Use **Add more** to append another clip in the editor. Choose **Insert** or press Ctrl+Enter when ready. Esc discards the draft, including while recognition is finishing.

At the 30-second limit, if the window loses focus or if the recording ended early, AL keeps a **Draft** in the pane. Press Enter to insert it, Shift+Enter to edit it or Esc to discard it. Losing the destination or control of the terminal prevents insertion.

Recognition runs on the selected local [STT device](#stt-device) with automatic language selection, including Polish. AL and the tool keep the audio of the current recording in memory only. Inserting a prompt gives the text to the selected program, which may send it to a remote service.

## Files

Press `Ctrl+Shift+M`, choose **Open Files** in the palette, or click the folder in a terminal footer. Files floats over the terminal. Output stays visible around the edges while the lists take keyboard input. Drag the title bar to reveal another part of the terminal. Double-click it or click **Expand** for more room. Repeat to restore the previous size. **Esc** closes a preview or question first. From the lists, press **Esc** or click outside the popup to return to the terminal.

The footer opens the last detected folder in the left panel. Check the path, especially after changing directories or running a full-screen program. The shortcut and palette keep both folders, the cursor and marked files in this window. Browsing leaves the shell's working directory alone.

Click the magnifying glass above either list to search that panel. Try `*.cs` to show C# files or `test?` for names with one character after “test”. The eye toggles hidden entries. Select a column heading to change the sort order. Click part of the address to go up, or use the pencil to type a path. **+** opens another folder tab in the same panel. Each side can have up to eight tabs.

Hover over a toolbar icon to see its action and available shortcut. The bookmark opens **Locations** with favorites, recent folders, local drives, project folders and detected terminal folders. Choose a terminal once or use **Follow** to track its folder. The opposing arrows swap sides. The grid opens **View**, the basket opens collected files and the three dots open **Actions**. Drag the divider to resize them and double-click to reset it.

### Find names or text

- **Ctrl+F** filters names as you type. Press Down to return to the list.
- **Alt+F7** includes subfolders. **Alt+Shift+F7** also searches file contents. For example, enter `Timeout` and use `*.cs` as the file name mask. Press Enter or click **Search**. Content results show the first matching line number.
- **Options** includes case matching, regular expressions, exclusions such as `bin;obj;*.log`, size in KiB and age in days. **Skip build folders** excludes `bin`, `obj`, `node_modules`, `.git`, `.vs`, `target` and `dist`. Reuse or pin queries here for the life of this window.
- **Stop** keeps partial results. **Show in folder** selects a result in its parent folder. **Alt+Left** brings back the results. Leave subfolder results before editing or transferring items. **Esc** first stops an active search, then closes the search controls.

Searches run independently. A scan stops at 1,000 matches, 50,000 entries or the 20-second check between entries. It searches up to 32 levels deep. Text search reads UTF-8 files of up to 1 MiB each, with a 64 MiB total read budget. A limit or skipped files can leave results incomplete.

### Actions and shortcuts

Right-click a row or press **Shift+F10** or `Ctrl+.` for its actions. `Ctrl+Shift+P` shows the same actions with their paths in the full palette. **Esc** closes the menu and returns to the list.

“Here” means the highlighted folder or the actual parent of a highlighted file, including a subfolder search result. For an empty area or the `..` row, it means the folder shown in the active panel. **Open terminal here** starts a new screen. **Split terminal here** adds a pane to the right of the active terminal. **New session here** suggests a session name and starts its first terminal in the folder. **Start agent here** lets you choose an account. **Open in Windows Explorer** opens the folder. **Copy path** copies the highlighted file or folder path. File rows also offer preview and editing.

**Open both folders in split terminals** opens a new screen with the two folders shown in the address bars, in left-to-right order. Check both paths in the confirmation before starting.

Use **Actions → Git** to inspect status, changed files, a diff or history. Approve local Git access only in a repository you trust. Status and changed files add indicators to the list. Run the action again for fresh data. A question mark indicates a new file, an exclamation mark a conflict and an ellipsis a folder with changes.

**Ask AL** can prepare a Global draft from selected paths, a file excerpt, a folder listing or a Git change summary. Review the text before opening the draft. Opening it does not send anything to a model. For supported .NET projects, build and test actions prepare commands for review. Inserting a command leaves execution to you.

| Action in a file list | Keys |
| --- | --- |
| Switch panels or move the cursor | Tab or Up and Down |
| Open a folder, or review opening a file with Windows | Enter or double-click |
| Go to the parent folder | Backspace |
| Go to a folder | Ctrl+L, type a path and press Enter, or click the folder icon |
| Back or forward | Alt+Left or Alt+Right |
| Locations for the left or right panel | Alt+F1 or Alt+F2 |
| Open a location in the other panel | Ctrl+Left or Ctrl+Right |
| Compact list or details | Ctrl+1 or Ctrl+2 |
| Preview the current file or show the folder tree on the other side | Ctrl+3 or Ctrl+4 |
| Compare the two open folders | Ctrl+O |
| Refresh both panels | Ctrl+R |
| Mark or unmark a file or folder | Space |
| Rename or inspect properties | F2 or Alt+P |
| Quick Look or edit in Notepad | F3 or F4 |
| Copy or move files and folders into the other panel | F5 or F6 |
| Create a folder in the active panel | F7 |
| Review deletion of one file | F8 |
| Insert paths into the original terminal and return | Ctrl+Enter |
| Start a terminal in the highlighted folder or the current file's folder | Alt+Enter |

Turning off **Settings → Features → Files and Quick Look** applies to all windows. AL cancels pending transfers, skips stale previews and ignores earlier copy confirmations. A cancellation can leave individual files that have already finished. Check the transfer result before retrying. Ordinary terminal links and folder actions such as opening a shell do not depend on the Files browser.

### Review and transfer items

Hover over a row or select it to show the checkbox. Press Space to toggle a mark. Copy, move and insert use marked items or the cursor row when nothing is marked. Clear a filter that hides marks before acting on the selection. **Compare folders** checks relative names, types, sizes and modification times recursively. It does not compare contents or change files.

The destination is the folder open in the opposite panel. When the side preview or tree is open, press Esc to bring back the destination and the copy and move buttons. Drag items across the divider to review a copy, or hold Shift on release to review a move. Check the full destination and skipped names in the confirmation. When all names conflict, the transfer stops before confirmation. Accepted transfers run in order. **Cancel** stops the current transfer and lets the next one start. Disabling Files also cancels queued transfers. Check which items finished before retrying.

Files works with local fixed drives. Panels skip system entries and links. Copying a folder includes its contents. AL skips an existing destination of the same name without merging or overwriting. **Delete** accepts a single file, requires confirmation and asks Windows to use the Recycle Bin. If Windows cannot recycle the file, deletion may be permanent.

Insert also accepts a folder and follows the [file drop rules](workspace.md#drop-files-on-a-terminal), including quoting for the shell. AL sends no Enter.

### Collect files and revisit folders

Mark files with Space, then choose **Add to file basket** from the row menu. Add files from another folder the same way. Open **File basket** to inspect or remove individual entries, copy all files to a chosen folder, or send their paths. Copy skips existing names. Clearing the basket leaves the files on disk. A basket holds up to 256 file paths.

Use **Recent folders** to reopen a folder from Files or a detected shell prompt. The active Files panel opens the folder. Outside Files, this opens the left panel. The window remembers up to 30 folders per session. The basket, recent list and scratchpad stay in memory.

### Quick Look and logs

Press F3 in Files or preview a path from terminal output. AL shows local images, simple static SVG graphics, Markdown, code, a JSON tree, CSV or TSV tables and ZIP contents. It does not extract archives or run scripts. A diagnostic with a line number opens a numbered source excerpt.

For a log or text file, press Ctrl+F to filter and use **Follow** to see changes. Page Up pauses following. The viewer samples the file once a second. Logs show the tail. Regular text previews show the beginning. The preview limits include 64K characters of text, 16 MiB and 12 megapixels per image, 200 rows and 24 columns per table, and 400 JSON nodes. Large or unsupported files may show a message or the source text.

## Context actions

Select terminal text or point at a value and press Ctrl+period. Right-click also shows applicable actions. Hold Shift while right-clicking if the program handles the mouse or right-click pastes. Full-screen programs and programs requesting exact key events keep the shortcut. You can also search for **Context actions…** in the palette. The palette offers actions for the current selection.

- Use **Find locations on screen** to filter paths and links. Review the base folder for relative paths. SSH and WSL paths are available for copying. Select a local source position to see an excerpt, review the line with an agent or inspect Git blame at HEAD.
- Select a Git hash, confirm the repository folder and inspect the commit and diff. This action uses Git for Windows installed in Program Files. Only approve folders you trust.
- Select JSON to explore a tree or an HTTP response to read its headers and body. A hex color or RGB value opens a swatch. A Unix timestamp of 10 or 13 digits shows local time and UTC. Select a drive path to see its Windows, WSL and Git Bash forms. The conversion assumes the default drive mounts.
- Choose **Send to…** to review text for another terminal, a new shell, a new agent or the scratchpad. AL replaces line breaks and control keys with spaces when inserting text into a terminal. It sends no Enter. Sending file paths from Files uses the destination shell's quoting rules.
- Use **Scratchpad** to collect temporary notes, pasted text and dropped file paths. Select a fragment to insert or send just that part. With no selection, the whole note is used. Escape closes the popup and keeps the note until the window closes.

### Task review

Open **Task review** in the palette or with Ctrl+period. The popup brings together Git changes, compiler problems and the material you want to send to another terminal or an agent. The list shows the first 2,000 changes and counts up to 100,000. The original shell stays in place. Press Esc to return to it.

1. Choose **New task…** and name the task. Use the list at the top to switch tasks. Each task has its own folder and collected items. They stay in memory for this session in this window. Closing the window discards them.
2. In Changes, choose **Choose folder…** and confirm that you trust the repository. A subfolder resolves to its Git working tree. Select a path to inspect the staged and unstaged patches, a rename, a conflict or a new file. Use F5 to refresh. AL uses Git for Windows in Program Files, skips submodules and makes no edits.
3. In Problems, choose **Collect from screen** to take a snapshot of compiler diagnostics from the current screen's panes. The snapshot replaces the previous problem list for this task. Collecting again leaves items already saved in Context unchanged.
4. Choose **Add to context** to keep an item or just the excerpt selected in its preview. You can also select output in the terminal and choose **Add to task context**. This adds the selection to the current task. The basket holds up to 40 items and 64K characters.
5. In Context, select an item to read or remove it. Select **Review all** to see how the text will be inserted on a single line. Check for credentials and unrelated output before choosing **Send to…**. Pick a destination and review the insertion. AL sends no Enter.

The Git view reports the state of the selected working tree at refresh time. A preview is read when you select a file. Refresh after changing branches or editing files. AL does not assign authorship to individual agents. A task does not create a branch, worktree or new terminal.

### Port Explorer

Choose **Port Explorer** to search the local TCP listener list by port, address, process or PID. Select a listener to copy its endpoint, inspect its process or go to a terminal when the process tree identifies one. For a loopback or wildcard listener you can open a local HTTP URL. AL does not test whether the program speaks HTTP.

A local URL or an `EADDRINUSE` message offers a filtered view. Use **Watch port** to get one notice when the selected listener disappears or changes owner. If a requested port has no listener, watch for it to open. This window can watch one port at a time.

### Watch and compare terminal output

Choose **Watch this terminal…** for a one-time notice. You can follow one terminal per window while using other screens. Choose an exact string, a period of silence, completion, failure or a request for input. A sampled string can be missed if a program erases it between observations. A busy shell returning to its marked prompt indicates completion without an exit status. Failure requires a reported failure or a nonzero terminal exit code. Input requests require a program that reports its state. The notice can take you back to the terminal.

Use **Compare output…** for the last two completed command ranges or a comparison with another pane. Command comparison needs three retained prompt marks. It excludes the prompt rows. Wrapped input can appear in the result. Pane comparison uses up to 500 loaded rows per pane. **Compiler diagnostics** lists recognized messages with file positions and lets you review the source.

### Session recipes

Arrange your screens and panes and choose **Save session recipe…**. Name the recipe and check its project folder, pane profiles, agent accounts and folders. A relative folder follows the project when you change the root. A full drive path stays fixed. The recipe keeps explicit CPU limits. It does not copy terminal output, live process identities or connection credentials.

Choose **Start session recipe…**, review the new locations and replace unavailable profiles before opening a fresh session. Enter optional commands yourself when saving. Each command needs an explicit choice at launch and a separate confirmation at the target prompt. AL inserts the command without pressing Enter.

## Themes

Choose a theme in **Settings → Appearance** (search **Change theme…**) to use it in every window. To give one window another theme, search **Theme for this window…**: the list previews eight themes, **Apply** keeps the selection for that window and **Cancel** or Escape restores the previous one. **Use the theme from Settings**, in that list and in Settings, makes the window follow the setting again. A window's own theme is kept in saved layouts, and a theme set by an AL command is the window's own. The terminal keeps the colors that programs set.

## AL command console

The AL command console changes a window or pane setting, or runs a pane action, from a typed line. Open it with Ctrl+Shift+Space. The heading shows its target. Type a command and select **Preview** or press Enter, then **Execute** applies that preview. Escape returns to the terminal.

```text
terminal.style.font.size = 16
terminal.style.font.size
terminal.style.theme = "Midnight"
terminal.style.theme
terminal.view.split
terminal.resources.cpu.limit
terminal.resources.cpu.limit = 350
```

A font size applies to the selected screen and a theme to the current window. The split command shows a read-only view of the same terminal; run it again to close it. The last line sets 3.5% of the computer in basis points; the range is 1 to 4000 (0.01% to 40%), and 0 removes the limit. Reading a terminal without a CPU limit answers 0. A saved group budget can refuse a value, and an extension terminal takes no more than its package declares. The console accepts registered AL operations only. Up and Down recall up to 50 successful reads and writes of this window, and **Clear history** forgets them.

## Keyboard and text

The mouse, copy, paste and drop rules are in [Select, copy and paste](workspace.md#select-copy-and-paste) and [Drop files on a terminal](workspace.md#drop-files-on-a-terminal).

- **Settings → Terminal** sets the **Cursor shape** (**Bar**, **Block** or **Underline**) and **Blinking cursor**. A program that asks for its own cursor wins until it restores the default. A pane without focus does not blink.
- **When a program rings the bell**, AL marks the screen tab that is not shown with a dot and flashes the taskbar of an inactive window. **Mark the tab and play a sound** also plays the system sound, at most once a second. **Do nothing** ignores the bell.
- **Lines kept above the screen** (1,000, 5,000 or 10,000) applies to new terminals. Each live frame brings up to 100 rows; scrolling back or **Earlier** in Find requests older ones. After a gap the host restores the current screen and says “Some output was missed”.
- Ctrl+Shift+Up and Ctrl+Shift+Down jump between prompts. PowerShell, cmd and Git Bash mark their prompts (OSC 133), also with your startup files, and report their folder (OSC 9;9). Other shells can send the same marks. AL uses a reported folder only to open the folder picker there. Full-screen programs and terminals without marks get these keys. The palette commands **Previous prompt** and **Next prompt** only move the view.
- Ctrl or Alt with a punctuation key goes to the program: Ctrl+[, Ctrl+\, Ctrl+], Ctrl+6, Ctrl+/ and Ctrl+2 send their control codes, and Alt sends Esc and the character of the active keyboard layout. Ctrl+Alt is AltGr and types text; the text size shortcuts come first.
- When a program enables bracketed paste, AL preserves tabs in pasted text, including Makefile recipes and TSV rows. Otherwise AL expands each tab to four spaces to avoid triggering shell completion. AL strips other control sequences' escape characters and cancels a pending paste if the program changes paste mode during confirmation.
- The terminal supports arrows, Home, End, Insert, Delete, PageUp, PageDown, Tab, Shift+Tab and function keys, except a key that is the shortcut of an AL action. The grid is limited to 240 × 100.

## Limit groups

**Limit group…** in the palette opens the choice of the group for new terminals, in every window: **Standard (up to 32 terminals)** or **Small (up to 16 terminals)**. **Group limits…** beside it adjusts how many terminals each takes. The host runs 32 terminals in both together, and the Small group takes up to 16 of them. A full group refuses a new terminal and leaves running ones alone.

A terminal that you control can change the limit of its own group within policy; the host refuses a limit below the number of terminals that already run in the group.

## Limits and troubleshooting

- The host runs 32 terminals and accepts 128 client connections, one for each open window and pane. A shell terminal has no limit of processes, memory or processor unless you set one; **Economical** is 16 processes including the shell, 1 GiB of committed memory and 5% of the processor. A terminal of an agent account allows 64 processes, 8 GiB and up to 40%. The highest CPU limit that you can set is 40% of the processor. Extensions are limited to two processes and 384 MiB or their lower approved limits. You can change or remove the limits of a running terminal in **Resources**.
- Shells run as the signed-in user. Use a trusted build in a protected directory. The client and host verify each other's process and image hash. Anyone who can change the installation can also change the list of admitted files.
- The host ends about five seconds after it has no clients and no terminals. A host failure, signing out or restarting Windows ends every shell. `run.ps1` keeps one installed host and asks before an update ends its terminals.
- If the connection is lost, choose **Reconnect**. A request that may have reached the host is not repeated; check the shell before you try again.
- AL writes failures of its interface to `%LOCALAPPDATA%\AL\Logs\desktop.log` and the session host to `host.log` beside it; **Open log folder** in the palette shows them. An entry holds the time, build, process number, operation, exception types and stacks, never messages, terminal or clipboard text, or your paths. At 1 MiB the file moves to `desktop.log.old`.
- For backend errors check conpty.dll and x64/OpenConsole.exe from the same publication.
- The build script validates the Devolutions package and Core assembly hashes and uses only Core. The optional `--tests` flag adds an isolated lab directory. Use only `app` for normal work.

## Discover and launch a CLI

Open **Find installed command-line tools…** from the palette. Select a native executable or browse for one. The review dialog shows its path and identity. Enter a working directory and a JSON array of arguments, for example `["--version"]`, then select **Approve and launch**.

Discovery reads file metadata only. The host checks the approved identity again before it starts the program under ConPTY and the job of the terminal. Wrapper scripts and filesystem aliases are listed as unavailable. The program receives a minimal environment, so a tool that depends on your `PATH` or environment may need another way.

## External extensions

Experimental extensions are hidden on a normal start. For an isolated development run, set `AL_ENABLE_EXPERIMENTAL_EXTENSIONS=1` in the environment that starts both the desktop and its test host. A running host keeps the setting it started with. If the desktop offers registration but the host refuses, start the desktop and host together in a fresh, isolated test instance with matching opt-in. Leave active work in its existing host. Each package needs its declared permissions and your approval.

**Manage external extensions** in the palette has **Register folder…** to review a local package, which stays Dormant until you choose **Approve and start**. AL checks the manifest and executable against their registered identities before it starts the worker. **Run operation**, **Stop** and **Remove** manage it. After a failure, review the result before you start it again; repeated failures can delay the next start by up to two seconds.

Registrations belong to one AL window. Closing the management dialog retains its list. Closing the window discards the list. Other windows keep their own registrations. Each window can run one managed worker at a time. Stop the active worker before starting another. If an executable or manifest changes, remove the old registration, register the folder again and review the new permissions before approving it.

A package can also declare a terminal provider. Choose it under **Terminal providers**, review the permissions and limit group, then select **Approve and open provider screen**. The new terminal can be taken over, resized and ended like any other, and can survive closing the window.

A package that works per terminal uses the one you control on the selected screen. Changing screens pauses access to the approved operations. Ending the terminal, losing control of it or disconnecting retires the worker.

The Windows prototype runs the worker as the signed-in user in a separate job for CPU, memory, process count and teardown. Install only packages that you trust with that access.

## Developer mode

Developer mode is hidden. Type `al mighty`, `Al ma kota` or `hold my beer` in the command palette (any case) and run **Enable developer mode**. The command is not listed for any other query. The mode lasts until AL closes, or start AL with `AL_DEV=1`. The window title shows `· DEV` while it is on. **Dev · Disable developer mode** leaves it.

Generated files go to `%LOCALAPPDATA%\AL\dev` (override with `AL_DEV_DIR`). **Dev · Open dev folder** opens it.

| Command group | What it does |
|---|---|
| Stress | CPU (25, 50 and 80% for 30 s), memory (256 MiB, 1 GiB) and process (32) load inside the focused terminal, so its counters and CPU limit see it. Ceilings: 80% CPU, 60 s, 1 GiB, 64 processes. The result (PASS or FAIL with numbers) appears in the pane footer. **Dev · Stop stress** ends a run. Needs PowerShell or cmd. |
| Benchmark | **Dev · Benchmark…** measures the focused terminal or every terminal of the screen, one after another or at once, over 10, 30 or 60 s: output throughput, typing echo, command round trip, UI stalls, resource use, leaks, search and resize. The report is printed, saved under `bench\reports` and compared with the previous run of the same shell and profile. |
| Tools | Copy a resource snapshot (JSON) or diagnostics, application self-usage, a palette with 500 commands, screenshots of every theme, a theme tour and a shadows and fades toggle. |
| Chaos | Flood output (100k and 1M lines), pane and terminal churn with a leak verdict, simulated host loss and reading outage, and a frame-time display. |

Benchmarks, stress tests and floods type commands into the terminal, so run them in a shell that is idle.
