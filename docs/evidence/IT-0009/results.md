# IT-0009 · statyczny host headless

**Próba kontraktów AL w managed i Native AOT przeszła. R01 pozostaje otwarte.** [Plan](plan.md), [decyzja poprzedniego etapu](../IT-0008C/gate.md), [recenzja](review.md) i [reakcja](correction.md). Użyto .NET SDK 10.0.403 win-x64 i projektowego odwołania do Abstractions z czystego ModuleApps 0.3.0 na 287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e. Hosting upstream bez zmian.

| Obszar | Wynik |
|---|---|
| Graf i cykl życia | [32 przypadki](composition-01.log) powtórzone przez prowadzącego, [opis](composition/README.md). Walidacja przed uruchomieniem, pojedyncza instancja, wycofanie w odwrotnej kolejności także po błędzie częściowego startu. |
| Wywołania lokalne | [Managed](unit-02.log) i [Native AOT](testaot-02.log). Cztery miejsca oczekujące, jeden aktywny handler. W próbie równoległej 4/64 przyjęte do kolejki, 60 jawnie odrzuconych. Sprawdzono anulowanie, brak efektu po anulowaniu w kolejce, błędy przekazania zdarzenia i zakończenie pracy. |
| Pierwsza publikacja | [47 par](run-01.log) na zamkniętym wejściu. [Test otwartego stdin](interrupt-before.log) obalił poprawność Ctrl+C. |
| Poprawione programy | [Managed](managed-02-publish.log) i [AOT](aot-02-publish.log). [47 par](run-02.log), [dokładne wyniki](run-02/output.jsonl), [skróty](run-02/manifest.json). Identyczne stdout, stderr i kody wyjść. Bez ostrzeżeń IL. Natywny EXE uruchamiano oddzielnie z pustym DOTNET_ROOT poza samym EXE. Test Sandbox wcześniejszego prototypu nie jest dowodem dla nowego programu. |
| Ctrl+C bez EOF | [Managed](managed-02-interrupt.log) i [AOT](aot-02-interrupt.log). Puste lub częściowe wejście, wyjście 3 i cancelled. Odczyt konsolowy należy do wątku tła w jednorazowym CLI. Wyjście procesu zamyka zablokowany uchwyt. Nie stosować do wielokrotnego odczytu w serwerze. |

Odczyt statusu zwraca rzeczywiste moduły al.grid i al.display w wersji 1.0.0 oraz pojemność. Dispatcher wykonuje typowane zapytanie i jednym torem dostarcza zdarzenie. Liczba wyświetlona w odpowiedzi pochodzi od subskrybenta. To diagnostyka modelu terminala bez GUI. Źródłowo wygenerowany JSON, walidacja przed startem i bezpośrednio w handlerze. Reguła backpressure odrzuca nadmiar. Anulowanie oczekującej operacji natychmiast kończy oczekiwanie klienta, a miejsce wraca po odebraniu elementu przez czytelnika. Aktywna praca ma własny token i pozostaje rozliczana do zakończenia.

**Granice.** Statyczne fabryki i jawna kompozycja są lokalną adaptacją kontraktów ModuleApps. Brak przeniesienia całego webowego hosta i obsługi wielu odbiorców. Nie potwierdzono zachowania niekooperującego procesu, wyboru jednego właściciela ani równoważności z IPC. Następna iteracja dotyczy brokera. SG07 oczekuje na SG06.

Weryfikacja historyczna `rtk proxy python -B tests/PublishedAot/verify_runtime.py docs/evidence/IT-0009/run-02` sprawdza poprzednią migawkę i raport. Nie uruchamia nowego EXE. Podczas dalszych zmian wykonać nową publikację i użyć osobnego katalogu prób.

## Powtórzenie istniejącego hostingu

Z osobnego lokalnego klonu bez współdzielenia plików roboczych, z HEAD 287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e, wykonano w PowerShell 7 `rtk proxy pwsh -NoProfile -File tests/Verify.ps1`. [Log powtórki](upstream-01.log) obejmuje przykłady Stockroom i NeoWatch, testy awarii i ponownego połączenia, 9 testów Python oraz walidację pięciu modułów i dziewięciu operacji. Po wygenerowaniu plików git status pokazywał zmiany w katalogach próbek. Kontrola `git diff --quiet --ignore-cr-at-eol HEAD` zwróciła 0. Lokalny klon do kompilacji AL pozostał czysty. Nie modyfikowano zewnętrznego repozytorium i nie włączano opcjonalnych testów Live.
