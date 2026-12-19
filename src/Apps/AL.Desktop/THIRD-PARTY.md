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
| SQLitePCLRaw core and provider | 3.0.5 | Apache-2.0, per the NuGet manifests. |
| SQLite | 3.53.4 | Public domain, package notice shipped under `licenses/SQLite`. |


Consolas and fallback families come from the Windows font installation.
