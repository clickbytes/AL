# Reopen the last workspace by default · Windows x64

The [native snapshot probe](snapshot.txt) closes a clean workspace after writing a newer snapshot for a different workspace. The launcher must select the workspace closed last. It verifies both screen IDs, the 60/40 screen split, the nested pane split ratios, the theme, active tab and keyboard focus on the original running terminal. Four shell identities and write epochs must remain unchanged across five views. No user terminal is used.

The same startup path is exercised on an empty replacement host. Missing links remain visible without running commands. The [manager](manager.png) reflects the new default and the test checks that disabling and re-enabling the preference persists. Changing host generation does not simulate rebooting the OS itself.

- [Eight Native AOT probes](summary.json), [workspace interaction](workspace.txt) and [WindowRecovery](WindowRecovery.txt)
- [Unit, DesktopDpi, mockup and tooling checks](quick.txt)
- [Two compatible releases](upgrade.json), [before](first.json) and [after](return.json)

Normal launch restores a workspace without taking writer control. Explicitly opening another host or creating a new window does not trigger this startup behavior. See [the recovery guide](../../../plans/SESSION-CONTINUITY.md).
