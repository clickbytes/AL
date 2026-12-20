# Terminal

[AL.Terminal](AL.Terminal/) is the Windows terminal backend used by the session host. It references only `AL.Session.Contracts`, plus the pinned `Devolutions.Terminal.Core` assembly through `CorePath` and the ConPTY package.

| Folder | What it holds |
|---|---|
| `Windows/ConPty` | Pseudo console backend and input pipes |
| `Windows/Jobs` | Windows job limits and counters for CPU, commit and processes |
| `Sessions` | VT screen, change window, history pages and the terminal provider |
| `Launch` | Shell catalog and command launch |
| `ExtensionWorkers` | Worker process for approved extensions, in its own job |

Tests: `tests/Unit/Terminal` and the fixtures in `tests/Integration/Terminal`.
