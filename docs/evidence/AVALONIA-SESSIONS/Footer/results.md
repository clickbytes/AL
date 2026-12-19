# Automatic terminal input and pane footers · Windows x64

[Restored workspace](resumed.png) · [Pane footer](footer.png) · [Settings](settings.png) · [Occupied terminal](observer.png)

## Input

The [startup and recovery probe](snapshot.txt) reopens a workspace twice. First all four terminals already have writers. Their PIDs and writer epochs must remain unchanged. The test then releases the focused terminal, restores again and sends an echo command through the newly granted writer. The test requires the exact output line without an explicit takeover. A replacement generation must still start no unsolicited shells. A manually started saved profile gets input when available.

The [workspace test](workspace.txt) closes a two-screen, five-pane workspace. Restore reuses all four original terminals with one writer per process and one duplicate observer. [Pane identities](bindings.txt) record the actual roles. The preview test reconnects to an unclaimed terminal, then transfers input to a second client. The first client must lose write access, including CPU controls. Explicit takeover must still work.

Two first-run UI tests timed out waiting for the old observer-only behavior. Their assertions now check the new writer assignment and exercise observer restrictions with an actual competing writer. The previous host build uses a different runtime key. The [compatible upgrade check](upgrade.json) covers two builds using the new host protocol, with [initial](first.json) and [return](return.json) process identities.

## Display and persistence

A live PowerShell or CMD prompt changes to the drive root. The test waits for the footer to show the directory, CPU percentage and job peak memory. A separate local fixture checks branch lookup in a nested directory. The [managed and tooling tests](quick.txt) cover field persistence, actual pointer clicks, host membership, simultaneous claims, stale leases and CPU normalization. The memory reading is the peak for the job. A custom prompt may leave the last detected path on screen.

[Native package checks](summary.json) · [Window recovery](WindowRecovery.txt) · [Behavior and limitations](../../../plans/SESSION-CONTINUITY.md)
