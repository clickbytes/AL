# Windows PowerShell listing responsiveness

The Native AOT lab ran PowerShell 7 `ls` against 2,048 generated empty files in a temporary working directory. Five fresh AL host instances ran sequentially. Other build work overlapped some samples. The command clock starts before the input write. The first result checks for a file name in an AL client frame. The completion result waits for a distinct output marker after the listing and the simultaneous sibling echo check. The sibling uses a second live CMD terminal on the same host.

| Metric (ms) | Minimum | Median | Maximum |
|---|---:|---:|---:|
| First listing frame | 48.0 | 94.3 | 133.5 |
| Listing completion observed | 453.1 | 2788.8 | 6456.0 |
| Sibling input to acknowledged echo | 12.7 | 14.1 | 15.8 |
| Fetch 40 scrollback rows | 7.6 | 12.5 | 20.4 |

A separate native Desktop `--perf echo` run measured the Avalonia rendering path under fixture CPU load. All 65 rendered pixel markers matched and the median from input submission to draw was 44.3 ms. This measures echo rendering; the listing numbers stop at the session client. Neither measurement timestamps physical monitor presentation.

The reported three-second delay is reproducible. These observations do not isolate shell formatting, filesystem latency, CPU throttling or host throughput as the cause. The default CPU policy was retained. A performance improvement requires a controlled before/after comparison. Run `python -B tools/r02/probe.py <published-lab> listing` to repeat the listing trial with a fresh host.

## Avalonia listing completion

The existing native Desktop `--perf listing` probe additionally ran in the capped and uncapped comparison labs. Each test used 800 files, a 198 × 45 grid and the same workload sequence. The last-draw measurement ends when Avalonia draws the completion marker; the shell clock covers command execution and output production.

| Workload | Capped median draw / shell (ms) | Uncapped median draw / shell (ms) |
|---|---:|---:|
| PowerShell formatted listing | 1114.8 / 961.5 | 518.4 / 474.5 |
| Names only | 240.2 / 185 | 128 / 82 |
| Buffered names | 90.9 / 16 | 51.3 / 4 |
| Plain synthetic output | 147 / 14 | 70.2 / 10 |
| Enumerate without output (single sample) | 115.7 / 16 | 50.8 / 10 |

Most of the formatted listing interval elapsed before PowerShell returned from the command. That interval includes output backpressure. Buffered names change the displayed result and cannot substitute for normal `ls`. The two host runs were sequential and background machine load varied. They demonstrate an observable difference, without attributing the entire difference to the resource cap.
