# Listing performance on Windows

PowerShell 7 NoProfile, 198×46, 16 logical CPUs. A = previous renderer, B = batched ASCII and output-only refresh, Release AOT. Order a1 b1 b2 a2, then aSmall bSmall. Medians in ms. The probe submits ls | Out-Default and draws through Skia until the final file marker is present. This includes scheduling, excludes physical display latency and does not reproduce a specific user directory. Shell time includes formatting and console writes. Process CPU counters have coarse resolution.

| Files | Build | n | Submit to draw | Shell wall | Desktop CPU |
|---|---|---:|---:|---:|---:|
|8000|A|12|1509.8|1462.5|867.2|
|8000|B|12|1551.7|1516.0|257.8|
|800|A|6|186.7|152|78.1|
|800|B|6|165.7|138.5|23.4|

Desktop CPU fell about 70%. No demonstrated end-to-end speedup for large formatted listings. At 8000 files B took 114.9 ms to enumerate and discard, 98 ms for prebuilt output, 654.5 ms for ls -Name and 116.2 ms for buffered names. Exploratory lsBase8 / lsOpt8 measured 1560.3 / 1795.8 ms. The separate test-only uncapped baseline lsUncapped8 measured 912.5 ms. Production retains the R02 CPU ceiling. No command rewriting.

Use the isolated desktop lab with --perf listing and AL_PROBE_LISTING_SIZE=8000 (default 800). See raw CSV files, quick checks, packaged Windows summary and WindowRecovery.
