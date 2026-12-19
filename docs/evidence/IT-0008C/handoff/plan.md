# SG04-C01 · przekazanie z kilku projektów i zestawów dowodów

14:46 UTC. Stan bazowy to IT-0008 w docs/handoffs, wersja `b7eddee16ba716c6744a7e92dd876ae3902f3ce69a45729fc30960f87b42d4a0`. Ten manifest pilnuje 51 wejść i nowych plików C# w AL.PtyProbe. Nie wykryje dodanego źródła w AL.GroupCommitProbe. Nowe próby wymagają wiązania wejść z różnych katalogów i języków bez wprowadzania nazw projektów do silnika.

1. W kontrolowanym katalogu sprawdzić, czy wersja 1 pozostanie CURRENT po dodaniu pliku w innym projekcie. Zachować zachowanie tego formatu. Dodać jawny opis zakresu i deterministyczne `snapshot ROOT SPEC` zwracające manifest w wersji 2 na stdout. Wykrywać dodania, usunięcia i zmiany w nazwanych katalogach, bez wchodzenia do podkatalogów ani podążania za linkami. Zapisywać skrót opisu, notatki, START.MD i jawnych wejść. Nadal używać wspólnej kontroli w resume, publish i handoff.
2. Dwa identyczne odczyty mają dać takie same bajty. Plik spoza wybranego zakresu nie zmienia oceny. Zmiana zawartości, usunięcie, nowy pasujący plik lub zmiana opisu mają ukrywać instrukcję. Testować niejednoznaczne, puste lub nieprawidłowe wejścia, konflikt wersji i historię. Istniejące testy zachowują wynik.
3. Po recenzji opublikować wersję pośrednią IT-0008C. Sprawdzić zachowanie odczytu poprzednika i odmowę zastąpienia wersji przez spóźnionego autora. Do końcowej oceny zapisać osobne przekazanie po decyzji bramki. CLI nie wymaga indeksu ani komunikacji z siecią.

Przyjęcie funkcji nie zamyka SG06. Wiarygodność zależy od świadomego wyboru katalogów i zaufania do lokalnych plików. Lista ma znaczenie w chwili odczytu. Nie jest transakcją obejmującą całą pracę na dysku.
