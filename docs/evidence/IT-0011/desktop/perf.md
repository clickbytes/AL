# IT-0011 Desktop measurement hooks

The Native AOT Desktop supports two fixed diagnostics in the isolated test bundle with `AL.SessionProbe.exe`, `TerminalFixture.exe`, a pinned session host installation and a nonempty GUID in `AL_SESSION_INSTANCE`. Start with an empty host and use a new report path on each run.

```powershell
rtk proxy .\AL.Desktop.exe --perf start .\startup-sample.json
rtk proxy .\AL.Desktop.exe --perf echo .\echo-sample.json
```

The hooks use the production window, terminal view, input handler and session controller. The window opens without activating. Both modes explicitly close the session they create. Start mode uses the first drawn CMD prompt as readiness and requires the input lease. The process stays alive for one second after readiness for external sampling.

Echo mode starts fixture A, requests the fixed background workload and lets it stabilize for two seconds. It sends `paint 0` through `paint 64` in order with deterministic intervals of 130–170 ms. Each sample waits for its own painted marker. The render operation reads one background pixel from its Skia surface after drawing the marker. It maps the cell-local coordinate through the frame's transform to account for window position and DPI. The check requires the expected ANSI red or green channel to dominate, and the pixel's RGB to equal the host frame's background RGB.

All `Tick` fields use `Stopwatch.GetTimestamp()`, with ticks per second in `Frequency`. On this Windows setup the Python harness can compare its `perf_counter_ns()` origin to `ReadyTick × 1e9 / Frequency`. `MainTick` marks the first statement in the Desktop entry point. `FrameReadyTick` marks the matching controller update and `DrawTick` marks the end of painting, before readback. `ReadbackTick` records when the one-pixel Skia operation returns. Echo samples also record control-call completion, pending inputs before and after the submission, and distinct frame offsets delivered, drawn or skipped during the sample. On timeout, the final sample retains available measurements, with zero ticks for missing stages.

Skia readback can synchronize GPU work. Its separate timestamp measures that cost. The probe does not call DWM. The markers establish when the application's render surface contains an expected pixel and cannot establish when the display presents that pixel.

The Desktop JSON excludes terminal contents. External process-launch timestamps, memory, cold/warm policy and protection-mode controls belong to the harness. Compare `DrawTick - SubmitTick` and `ReadbackTick - SubmitTick` as separate metrics, and retain mismatches and timeouts with the raw samples.

The instrumented candidate published as Win-x64 Native AOT with Desktop SHA-256 `d85cbe72788ef33e5887dacbba56e831d0c54043fccde90fc1b1cea27a69f779`. Its Desktop unit executable passed, and the separate synthetic renderer check passed all three sampled pixels with an 8.4212 ms draw callback. The perf harness measures the workload on a paired Host and fixture publication.

## RC06

Idle mode holds one CMD for 120 s. Start mode creates an empty .ready marker only after recording the readiness tick. The launcher checks the marker before sampling memory, even if a launch takes longer than the initial 600 ms delay on the host or 850 ms in a guest. Readiness requires a rendered prompt and permission to send input. The report now includes prompt time, owner PID, process creation ticks, generation and instance. Use the same GUID for the warm primer and each subsequent window in the warm series.

The echo command draws a monotonic seven-bit marker in the third row beside the original ANSI band. After the last observation the diagnostic waits 250 ms before closing. The independent [compositor observer](../compositor/method.md) uses each unique marker to verify the composed image. The test does not send physical keystrokes or measure the display panel.
