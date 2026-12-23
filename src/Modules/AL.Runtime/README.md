# AL.Runtime on Windows x64

This R01 program hosts the statically registered Grid and Display modules. A query counts grid cells and an event confirms delivery. Use it for broker and module tests. Desktop runs real shells through SessionHost, using [ModuleApps session contracts](../../Sessions/AL.Session.Contracts/Control/SessionOperations.cs) on the control channel.

## Build and verify

Use the [pinned ModuleApps checkout](../../../docs/guides/build.md#build-from-source), PowerShell 7, .NET SDK 10, Python 3.11+ x64, RTK and Visual Studio C++ with Native AOT support and the Windows SDK. Run from the AL root.

~~~powershell
$modules = (Resolve-Path artifacts/dsModuleApps).Path
rtk proxy pwsh -NoProfile -File tools/r01/verify.ps1 -ModuleAppsRoot $modules -Full
if ($LASTEXITCODE) { throw 'runtime checks' }
~~~

[Verification](../../../tools/r01/verify.ps1) checks the commit and Abstractions working tree, prints its temporary directory, builds both executables and compares their responses and cancellation. Omit `-Full` for a quick pass. The full run adds queue, receiver and deadline checks, authorization, startup races and over 160 seconds of idle measurements. Optional `-Sandbox` requires Windows Sandbox, starts a network-disabled guest, and refuses to start alongside an existing guest.

For a managed build and local IPC diagnostics, run

~~~powershell
$art = Join-Path $env:TEMP "AL-managed-$([guid]::NewGuid())"
rtk proxy dotnet build src/Modules/AL.Runtime -c Release "-p:ModuleAppsRoot=$modules" --artifacts-path $art
if ($LASTEXITCODE) { throw 'build' }
$exe = Join-Path $art 'bin/AL.Runtime/release/AL.Runtime.exe'
rtk proxy $exe status
rtk proxy $exe diagnose ipc
'{"columns":80,"rows":24}' | rtk proxy $exe measure
~~~

`diagnose ipc` takes no input or arguments. Both endpoints of each private pipe must belong to this process. Expect exit code 0, denials for `invalid_json`, `frame_size` and `unknown_peer`, identical `before` and `afterDenial`, and `afterControl` values 1, 2 and 3. The script separately checks cross-process access and owner lifetime.

## Use the same generation

~~~powershell
$id = [guid]::NewGuid().ToString()
$owner = rtk proxy $exe broker $id status | ConvertFrom-Json
if ($LASTEXITCODE) { throw 'owner' }
'{"columns":80,"rows":24}' | rtk proxy $exe broker $id measure --generation $owner.generation
if ($LASTEXITCODE) { throw 'measurement' }
~~~

Run the block together. The first call can elect an owner. Pinning the generation prevents an automatic replacement after the default idle interval of about three seconds. The reply identifies the instance, owner PID, generation, request and result. Both cells and displayed should equal 1920. For a longer session, start `serve ID --idle-ms 80000` in another console first. The supported interval is 1000–120000 ms.

## Client results

| Result | Meaning |
|---|---|
| `owner_unavailable` | Connection failed and the ownership marker was absent when checked. |
| `owner_busy` | A marker was present after the connection failed. It does not prove the owner is listening. |
| `owner_unverified` | The marker could not be verified. No replacement was launched. |
| `unknown_peer` | Peer identity could not be established. |
| `stale_generation` | The generation changed. |
| `access_denied` | The owner denied permission before execution. |
| `not_admitted` | The work budget is full. |
| `timeout` or `connection_lost` | The operation may have taken effect. Never retry automatically. |

## Optional owner supervision

A trusted parent can start `serve ID --idle-ms 8000 --policy-stdin` with a private stdin pipe and continuously drained stdout. The parent must restrict access. Handle type alone cannot authenticate a policy source. Keep PTY data, client commands and untrusted files out of this pipe. Wait for `GENERATION none` and pin that generation for all clients. Send one ASCII line with LF or CRLF and wait for `GENERATION MODE` before the next. Choose `none`, `status`, `measure` or `both`. A policy change invalidates queued work under the previous policy. Running handlers may finish.

Malformed input or EOF closes the channel and denies access for the remaining generation. The owner has one second to acknowledge `closed` if output is available. Missing acknowledgement leaves the result uncertain. Policy expires with the generation. Automatic startup without pinning may launch an unsupervised owner. See the [integration example](../../../tests/Integration/broker_policy.py).

## Protocol and limits

- Each SID, Windows session and instance GUID has one owner. Concurrent candidates may exist during election. Pipe access is restricted and both sides check PID, session and executable. Use the same executable and path. Running a DLL with dotnet does not give it a distinct process image.
- Version 1 accepts one frame per connection, a four-byte little-endian length and up to 4096 UTF-8 bytes. Other versions return `protocol_mismatch`. Duplicate or unknown fields fail. CLI measure reads to EOF. Each dimension ranges from 1 to 32767.
- Measurement and status endpoints have 16 and 4 connection slots respectively, including pending accepts. At most eight measurements enter the work budget. One handler runs, up to four requests queue in FIFO order and the rest wait for space. The server operation budget is 2000 ms with separate connection and frame deadlines. Disconnect signals cancellation. Timeout cannot undo effects.
- Exit codes are 0 for success, 2 for a JSON refusal on stderr, 3 for Ctrl+C and 1 for an internal failure. An in-process handler can block shutdown. This prototype provides neither untrusted-code isolation nor durable process restoration.

[IT-0010 results](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0010/results.md) · [R01 decisions](../../../docs/adr/R01.md) · [Migration and overload results](https://github.com/clickbytes/AL/blob/0421d2d70bd1d06bdb3c01d42e9ec2e479e40933/docs/evidence/IT-0011B/refactor.md)
