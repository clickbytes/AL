# IT-0010B · Kolejka lokalna

Test [WavesDispatch](../../../../tests/Unit/AL.Runtime.Tests/WavesDispatch.cs) przeszedł na Windows x64, SDK .NET 10.0.403. Wykonano [plan](plan.md) w tymczasowej kopii kodu i testów, bez katalogów bin i obj. Tymczasowy Program wywoływał wyłącznie `WavesDispatch.Run` z 15-sekundowym terminem anulowania. Użyto wskazanej niezależnej kopii ModuleApps.

| Wariant | Serie × partie | Wyniki | Anulowania | Odmowy | Outstanding po każdej partii | Kod |
|---|---:|---:|---:|---:|---:|---:|
| Managed | 3 × 5 | 45 | 30 | 15 | 0 | 0 |
| Native AOT | 3 × 5 | 45 | 30 | 15 | 0 | 0 |

W obu wykonaniach stdout był identyczny.

```text
PASS local queue series=1 batches=5 completed=15 canceled=10 refused=5 outstanding=0
PASS local queue series=2 batches=5 completed=15 canceled=10 refused=5 outstanding=0
PASS local queue series=3 batches=5 completed=15 canceled=10 refused=5 outstanding=0
```

```powershell
rtk proxy dotnet run --project tests/Unit/AL.Runtime.Tests -c Release -p:ModuleAppsRoot=$modules
rtk proxy dotnet publish tests/Unit/AL.Runtime.Tests -c Release -r win-x64 -p:PublishAot=true -p:ModuleAppsRoot=$modules
rtk proxy ./tests/Unit/AL.Runtime.Tests/bin/Release/net10.0/win-x64/publish/AL.Runtime.Tests.exe
```

| Plik | SHA-256 |
|---|---|
| LocalClient.cs | `31E36A42A5267A2F593D1F9A8116F79AEDCC394B9596D23F025D03AB874F166F` |
| WavesDispatch.cs | `7A160E8B018C9295E9B4BB46ACE5505FD5539690281FE19A8218E70FAE65C657` |
| AL.Runtime.Tests.dll (managed) | `131AA902FE0334110CBC6D4D888112298579477509ECBAD48A4F7D28AB9A3380` |
| AL.Runtime.Tests.exe (AOT) | `5E310679DC31425A4784E06922E8EE4844219A804852201BF5A9C87B4A064050` |

Wyniki potwierdzają bilans i powrót kolejki lokalnej do bezczynności. Niezależny przegląd i sprawdzenie zintegrowanego zestawu należą do prowadzącego. Dowód dostępności IPC przy falach pozostaje otwarty.
