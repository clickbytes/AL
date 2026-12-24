# Desktop dependencies

The [NuGet lock file](packages.lock.json) records exact resolved versions and hashes. The UI uses native Avalonia controls with a custom Skia terminal surface.

| Component | Version | License and provenance |
|---|---|---|
| Avalonia, Avalonia.Win32, Avalonia.Skia, Avalonia.Themes.Fluent and Avalonia.Remote.Protocol | 11.3.8 | MIT, per package manifests. |
| Avalonia.BuildServices | 11.3.1 | MIT, per the NuGet manifest. Build dependency. |
| ANGLE Windows natives | 2.1.25547.20250602 | BSD-style terms supplied as `LICENSE` in the NuGet package. The publication includes the original file under `licenses/ANGLE`. |
| SkiaSharp and SkiaSharp.NativeAssets.Win32 | 2.88.9 | MIT package metadata. Original license and third-party notices shipped under `licenses/SkiaSharp`. |
| HarfBuzzSharp and HarfBuzzSharp.NativeAssets.Win32 | 8.3.1.1 | MIT package metadata. Original license and third-party notices shipped under `licenses/HarfBuzzSharp`. |
| MicroCom.Runtime | 0.11.0 | MIT, per the NuGet manifest. |
| Microsoft.Data.Sqlite.Core | 10.0.8 | MIT, per the NuGet manifest. |
| SQLitePCLRaw core and provider | 3.0.5 | Apache-2.0, per the NuGet manifests. License shipped as `licenses/Apache-2.0.txt`. |
| SQLite | 3.53.4 | Public domain, package notice shipped under `licenses/SQLite`. |
| Tomlyn | 2.11.6 | BSD-2-Clause, per the NuGet manifest. Linked into Desktop and SessionHost; the notice is below. |


Consolas and fallback families come from the Windows font installation.

## Tomlyn notice

```text
Copyright (c) 2019-2026, Alexandre Mutel
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```
