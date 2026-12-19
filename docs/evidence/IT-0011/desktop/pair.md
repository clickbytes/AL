# IT-0011 two-window Desktop probe

The test bundle uses the lifecycle probe credentials and fixture. Both windows run with the same isolated `AL_SESSION_INSTANCE`. The first requires an empty host and starts the fixed synthetic CMD ticker. The second requires `AL_TEST_EXPECTED_SESSION` copied from the first report and verifies a progressing drawn ticker before taking control.

```powershell
rtk proxy .\AL.Desktop.exe --lifecycle watch .\first.json
rtk proxy .\AL.Desktop.exe --lifecycle takeover .\second.json
```

Launch the first window without waiting for it to exit. Once `first.json` is complete, start the second with the expected session ID. Use a fresh path for each report. The first window remains connected for up to 30 seconds. When its controller and terminal view both lose write access, it waits for a new frame with a later counter, writes `first.json.observer.json`, then closes the window normally. The second window leaves the ticker running for 1.2 seconds after taking control, then stops the fixture, checks the fixed return acknowledgment and ends the session.

Compare the three reports for the same generation, session, process ID and start time. The observer and takeover epochs should match and exceed the first epoch. The observer has `CanWrite: false`, the takeover has `CanWrite: true`, and the observer counter and frame offset should advance. This demonstrates that the live Desktop UI changes role and continues displaying output. A host test is required to establish rejection of a stale write request.
