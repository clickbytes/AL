# IT-0011 Desktop

Owner P. Dependencies K6, K7 and T8. Tested on Windows x64 with .NET SDK 10.0.403. The implementation uses Avalonia 11.3.8 and renders the grid with an Avalonia custom draw operation and Skia. See the [dependency and license record](../../../../src/AL.Desktop/THIRD-PARTY.md).

## Reproduction

```powershell
rtk dotnet run --project tests/Unit/AL.Desktop.Tests -c Release
rtk dotnet restore src/AL.Desktop --locked-mode
rtk dotnet publish src/AL.Desktop -c Release --no-restore -o "$env:TEMP/al-it0011-desktop-final"
rtk proxy "$env:TEMP/al-it0011-desktop-final/AL.Desktop.exe" --self-test "$env:TEMP/al-it0011-synthetic.json"
rtk proxy "$env:TEMP/al-it0011-desktop-final/AL.Desktop.exe" --probe "$env:TEMP/al-it0011-live.json"
```

Choose new report paths on reruns. The live probe expects `AL.SessionHost.exe` and a matching `session.images` alongside the Desktop executable. It uses a fresh process-local instance identifier and creates two new sessions, each with a fixed input and an output marker checked in the actual Skia draw operation. It closes the sessions it creates. Both diagnostics open an inactive window and avoid capturing any other application.

| Task | Result | Evidence |
|---|---|---|
| P6 | Native AOT publish completed without build warnings. | Build command above and candidate evidence below. |
| P7 | Input encoding, paste sanitation and bounds, cell width and selection regression checks passed. | Desktop unit executable. |
| P7 | Synthetic frame produces the expected canvas background, cell background and cursor pixels through Avalonia's render target. | `--self-test` verifies the three locations and separately waits for the real window's draw callback. |
| P8 | Desktop enables writes and resize only for the current controlling attachment. Each queued edit carries its captured session ID and epoch. | Host retains final authority. Verify the cross-client sequence using SESS-02. |
| P9 | Window close disposes the client connection. Detach leaves the shell running. End session requires confirmation and a current write lease. | Crash survival and owner-loss results require separate SESS-01 runs. |
| P10 | The live probe measures from submit to Skia draw callback for both fixed markers. | Window composition and display presentation timestamps, multiple samples and protection-variant comparisons remain outside this probe. |

## AOT candidate 01

Desktop SHA-256 `ab2c0ea09abf766449dbe7afda9276aff70334cd24159b26a36dffc764a25426`.
Session Host SHA-256 `f3997de8bc6e00a5bb7b4e8ba22fff90d5b112cbb3445b84a743a2e1ad5d3cc1`.

- Synthetic fixture PASS, 3.9708 ms to first matching draw callback and three matching pixel samples. [Raw output](synthetic-01.json)
- Live probe PASS. PowerShell 178.8615 ms and CMD 18.4748 ms from submitting fixed input to drawing the expected marker. The two shells had distinct session IDs and shared the same host generation. Both sessions were explicitly closed by the probe. [Raw output](live-01.json)

The first live staging attempt never opened a host because manifest creation failed in the Windows PowerShell child. The successful attempt wrote the two hashed manifest entries using Python and reused the same two executables. No p95 can be inferred from these single samples.

## Lifecycle fixture

`--lifecycle create|hold|return <new-report.json>` runs through the production TerminalWindow and SessionController. The isolated test bundle requires `AL.SessionProbe.exe`, `TerminalFixture.exe`, and a nonempty GUID in `AL_SESSION_INSTANCE`. Create and hold require an empty host and launch a fixed CMD fixture, then wait for its synthetic counter in the drawn frame. Create closes normally. Hold keeps the diagnostic window available for a harness to terminate. Return additionally requires the original session ID in `AL_TEST_EXPECTED_SESSION` and verifies a progressing drawn counter before taking control and sending the fixed stop and return commands. Reports contain metadata and synthetic counter values.

The lifecycle candidate Desktop SHA-256 is `98373bc53781fe6aab56b331bc198e69351427d9b266cc918bd7f3f09551a7fa`. Its independent synthetic rerun passed with all three pixels matching and a draw callback after 11.8053 ms. [Raw output](synthetic-02.json)

The subsequent Desktop build adds status handling for a missing session and unavailable shell. Its SHA-256 is `73f8d77bac5d362c4fbd5f76ec3d22cfbb550d2a96a27e495f3f83a51ed97a0d`. Native AOT publication, the unit executable and the synthetic rerun passed. The draw callback arrived after 8.6789 ms. [Raw output](synthetic-03.json)
