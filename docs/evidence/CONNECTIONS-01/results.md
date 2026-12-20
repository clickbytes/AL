# CONNECTIONS-01 · Windows SSH and RDP

The Windows profile catalog, Desktop actions, SessionHost SSH route, external RDP launcher and workspace recovery were implemented in six work assignments. The project limit allowed three workers alongside the lead.

## What the checks exercise

- Catalog checks exercise simultaneous creation, stale edits, unsupported versions and corrupt JSON using temporary profile roots. RDP checks inspect the absolute Windows executable and destination argument, including IPv6 with a port.
- The fake terminal provider checks host admission, the SSH argument vector, cleanup and the final frame on exit code 255. Ordinary terminal reads retain the v1 response. OpenSSH can also return 255 for a remote command that explicitly exits with that code.
- Workspace checks exercise old payloads through schema v4 and the new v5 SSH metadata. Same-host reattachment and explicit reconnection are separate operations. The snapshot stores the destination presented to the user so a later catalog edit can be reviewed.
- The published loopback probe starts a fresh AL host and the Windows OpenSSH client. Its listener checks client identification before authentication. It does not exercise a remote user's shell.

## Acceptance boundaries

The final Windows Debug and Release builds passed. Thirteen managed Release runners passed together. After updating the fake terminal provider to implement the dedicated SSH launch method, the fourteenth runner (SessionHost) passed on its targeted rebuild. The 73 release-tool checks and the JavaScript mockup suite passed. The Windows Native AOT publish and the published OpenSSH loopback probe passed. The initial probe exposed an actual Windows startup dependency: adding the Windows common application data folder to the SSH process environment allowed the client to identify itself to the listener. The generic command environment retains its former variable set.

Ready-to-use application on the verification machine: `F:\Build\AL\connections-01-lead\native-delivery\app\AL.Desktop.exe`. The isolated lab is in the adjacent `lab` directory. Build, managed regression and loopback logs are in `F:\Build\AL\connections-01-lead\logs`.

Remote SSH and RDP sign-in, a physical Windows reboot and testing under a second Windows account require separate trials. The external RDP client owns its sign-in and connection status. The AL catalog contains profile metadata only.

WindowRecovery passed on the preceding build. The delivery package verified its app and lab manifests and passed seven of eight Native AOT regression scenarios. The preview probe now applies a staged color swatch correctly, then times out waiting for the former Terminal theme dialog. The current Change theme palette command opens Settings instead. The failure remains open in PreviewProbe.CheckThemesAsync.
