# IT-0010B · S3–S4 · Niezależna kontrola zakresu

Zestaw `tools/SoftwareGraph/verify_recursive.py` uruchamia rzeczywiste CLI na odrębnych katalogach tymczasowych. Każdy wariant CLI zbudowano w Release z kopii źródeł bez `bin` i `obj` na Windows x64, SDK .NET 10.0.403. Wszystkie trzy kompilacje przeszły bez ostrzeżeń. Zatwierdzona baza dla porównania pochodzi z `Iteration10B/b4`.

| Wariant | Wynik |
|---|---|
| b4 | Obie kontrole starszego formatu przeszły. Test rekurencji zakończył się kodem 1, parser zgłasza nieznane pole `recursive`. |
| Pierwsza implementacja | 8/12 i kod 1. Cztery kontrprzykłady poniżej. |
| Po poprawce | 12/12 i kod 0. Dotychczasowy `verify_snapshot.py` również 12/12 i kod 0. |

| Kontrprzykład | Pierwsza implementacja | Po poprawce |
|---|---|---|
| Usunięty cały obserwowany katalog | Kod 1 zamiast MISSING | MISSING, kod 3, wykaz braków |
| Junction w ignorowanym `obj` | Kod 1 i odmowa łącza | CURRENT, kod 0 |
| Wygenerowany plik dopisany ręcznie do manifestu z poprawnym SHA-256 | CURRENT, kod 0, zwrócona notatka | Odmowa resume i publish, kod 1 |
| Serializacja domyślnego zasięgu | Dodatkowe pole `"recursive": false` | Zapis bez pola, zachowanie zgodne z b4 |

Pozostałe próby obejmują nowy projekt i zagnieżdżone źródło z rozszerzeniem o innej wielkości liter, STALE po dodaniu, MISSING po usunięciu przy jednoczesnej zmianie projektu, ignorowanie `bin` i `obj` na wielu poziomach, odrzucenie junction i twardego dowiązania w obserwowanych źródłach, dwie odmiany podwójnego zakresu, manipulację flagą oraz odczyt, publikację i handoff manifestu bez flagi.

```powershell
rtk proxy dotnet build -c Release <temp>/SoftwareGraph/SoftwareGraph.csproj -o <temp>/release
rtk proxy python -B tools/SoftwareGraph/verify_recursive.py <temp>/release/SoftwareGraph.dll -v
rtk proxy python -B tools/SoftwareGraph/verify_snapshot.py <temp>/release/SoftwareGraph.dll
```

W b4 uruchomiono tylko przypadki `test_serialized_legacy_scope_defaults_to_direct_only`, `test_default_scope_serializes_without_recursive_flag` oraz `test_new_modules_and_mixed_drift`.

| Artefakt | SHA-256 |
|---|---|
| SoftwareGraph.dll b4 | `949238bc86301e1588c38f59b4184d7d35583b41904484df3a67f2220028a51c` |
| SoftwareGraph.dll przed poprawką | `8ee3f4d4cf844e319ab0e71ec9bb0aca6580e5aa72549690e07ae62aca9ba33a` |
| SoftwareGraph.dll po poprawce | `529332d17ac9feee76aeacc0cb88e15187ef689bc0c9221eb18a63209257447d` |
| verify_recursive.py | `82f42e4e9bf0c7cbdf93d167a37d0696819e7a9c73e86cf8d3875be2d3be683a` |

Otwarty przypadek raportowania odtworzono osobno. Przy nadrzędnym zakresie rekurencyjnym `src/*.cs` i bezpośrednim zakresie potomnym `src/Module` z rozszerzeniami `.cs` i `.csproj` pierwszy snapshot zawierał `src/Main.cs` i `src/Module/Module.csproj`. Po dodaniu `src/Module/Worker.cs` resume zwróciło prawidłowe STALE bez notatki z dwoma identycznymi wpisami `added`. Ponowny snapshot odrzucił niejednoznaczny zakres. Dalsza korekta może ustalić pojedynczy wpis diagnostyczny na ścieżkę, zachowując odmowę snapshotu.

Aktualizacja prowadzącego po tym przeglądzie. Diagnostyka zbieżnych zakresów zwraca jedną zmianę na nową ścieżkę, a tworzenie niejednoznacznego snapshotu nadal kończy się odmową. Zestaw rozszerzony o trzynasty test przeszedł w [łącznym przebiegu](../sg-integrated-01.log). Skróty powyżej dotyczą wcześniejszego etapu.
