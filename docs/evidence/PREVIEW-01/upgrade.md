# REL-08 local compatible-client trial

| Item | Result |
|---|---|
| A | Native stage `native-delivery`, source `bb91752` |
| B | Native stage `candidate-stage`, source `efa41d0` |
| Host survives compatible install | PASS. Isolated host PID 1096 remained alive throughout installation and both client checks. |
| Original host, peer manifest, runtime marker and prior client bytes | PASS. All four SHA-256 values were identical before and after registration. |
| Both native clients work after B installation | PASS. B then A each completed the built-in PowerShell and CMD render probe using the installed A host image. |
| Reattach B to A's existing shell PID and writer epoch | NOT RUN. The native `--probe` entry point assigns a fresh test instance each time. |
| Clean Windows, DB downgrade and incompatible-generation upgrade | NOT RUN in this trial. |

The local driver ran as `rtk proxy python -B F:/Build/AL/preview-01/upgrade/trial.py`. It called each checkout's production `current_release.verified_release` against its staged app inventory and exact checkout production inputs. It passed each verified tuple to `Installation.runtime.install` with the same disposable destination. A test host launched under a fresh instance UUID before installing B. The driver stopped only its own host after observing the result. The ready-stage discovery wrapper and the user's checkout runtime were outside the trial.

The runtime directory was `F:/Build/AL/preview-01/upgrade/runtime/23366b932dd0dd0ce62d33c1`. Its two content-addressed clients remain in `session.clients`. The two native JSON probe reports are `after-b.json` and `rollback-a.json` under `F:/Build/AL/preview-01/upgrade`.

| Image or binding | SHA-256 |
|---|---|
| Host in A and installed before/after B | `42cfb5583cfd91b3a4b2f8f7c8b962add882262307fda8ecbabdb19f81e3d138` |
| Host in B stage | `1f229121599676e213a0a6dbcdb12d84965ed9e335a6dca2216829d6e0a07f80` |
| A client | `c269f24e72f34648704e9fd90da97d492c2dad45002ab95b0bd45fd4501e6a61` |
| B client | `99eed13351a2cc9344c7508061781176dcc91997a730e461135b0901173e3dfa` |
| Installed session.images | `cf7955c4c22fa653bc015a67bd541dadb679ce04acf826d0d2b2ca8af8b632af` |
| Installed session.runtime | `fbdda08248b75ef9d7019f9a7868394ee5e762e21c15b546bbf50ec8c34fa9ca` |

The portable ZIP starts from its extracted `app/` directory. The transport derives its pipe namespace from the Windows user/session, instance identifier and application directory; image pins bind peers there. Extracting B next to A selects a different namespace. The ZIP does not run the developer installer's compatible-client registration. Keep A's extracted directory to return to A's live terminals. A→B→A continuity of the same running shell and persisted data on a clean Windows installation remains an acceptance gate.
