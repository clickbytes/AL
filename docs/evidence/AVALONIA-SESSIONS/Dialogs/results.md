# In-app dialogs on Windows x64

[Rename screenshot](rename.png) · [Native Session Manager screenshot](manager.png)

The [headless suite](quick.txt) checks all eight input colors, 15% dimming, name validation, Enter, Escape, outside click, focus restoration, independent windows and layout at scales from 100% to 200%. The Carbon screenshot captures the focused name field. The manager still has a repeated title in its existing content.

The [native regression](summary.json) passed all eight probes. The [snapshot probe](snapshot.txt) exercised session names, manager actions, confirmation, archives and recovery. [WindowRecovery](WindowRecovery.txt) passed. The first runs exposed timing assumptions in tests about child layout, asynchronously loaded host rows and completion after cancelling detach. The final probes wait for those states. The broker saturation check passed in the serial run with its original timeout.

Both launchers selected the new Desktop binary in the existing runtime directory. The modal opens directly without a transition animation.
