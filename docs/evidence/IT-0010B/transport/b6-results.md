# IPC-01 · rozliczenie b6

[Plan modelu](model-plan.md) · [Dobór terminów](variants.md) · [Plan kolejki](flow-plan.md) · [Próba transportu](integration-plan.md) · [Niezależna kontrola](../review/repeat-flow.md)

## Trzy oddzielne warstwy

Na poziomie [managed](../build/b6-unit.log) i [AOT](../build/testaot-b6.log) widać 30 fal wirtualnego czasu na wariant. Pojedynczy przebieg modelu sprawdza 15 fal przy zajęciu 16 miejsc i 15 przy zajęciu 16 + 4. W pierwszej grupie dostęp do kontroli pozostaje w każdym z 375 kroków. W drugiej pierwszy dostęp następuje w 4000, 4000 lub 3250 ms zależnie od rozrzutu wejścia. Ostatnie zadanie kończy się zawsze w 4000 ms z definicji harmonogramu. Test sprawdza, czy kod ConnectionBudget odzyskuje miejsca, traktuje status niezależnie i nie przenosi pracy między falami. Nie mierzy Windows. [Pierwsza próba](../build/b6-dev1.log) sprawdzała przedwcześnie zbiorcze zakończenie, zanim dyspozytor wykonał asynchroniczną kontynuację. Po korekcie sprawdzamy poszczególne zadania i osobno czekamy na ukończenie całości z ograniczeniem. [Ponowienie](../build/b6-dev2.log).

Rzeczywista kolejka, kontrolowany handler i pomiar skutku w module. Każdy wiersz obejmuje trzy generacje po pięć fal. Liczba pomiarów zawiera piętnaście dodatkowych wywołań po opróżnieniu. W obu testach kontrola działa także podczas oczekiwania pomiarów. Przyjmujemy wynik pomiaru tylko z poprawnym identyfikatorem i zgodną wartością odczytaną z modułu. Czas opróżnienia obejmuje też końcowy pomiar i status. Wartość 0 ms oznacza krótszy czas od rozdzielczości zapisu.

| Ścieżka | Pomiary | Odmowy | Statusy | Maks. czas opróżnienia ms | Maks. uchwyty | Maks. commit B |
|---|---:|---:|---:|---:|---:|---:|
| [Sesja managed](flow-managed-b6.log) | 135 | 120 | 75 | 17 | 266 | 15 753 216 |
| [Sesja AOT](flow-aot-b6.log) | 135 | 120 | 75 | 0 | 153 | 8 425 472 |
| [Potoki managed](flow-managed-b6-pipe.log) | 45 | 0 | 75 | 20 | 295 | 19 464 192 |
| [Potoki AOT](flow-aot-b6-pipe.log) | 45 | 0 | 75 | 14 | 168 | 9 424 896 |

Pierwsze dwa wiersze wywołują BrokerSession bezpośrednio. Dwa ostatnie obejmują rzeczywiste połączenia, obsługę dwóch poprawnych pomiarów, cztery statusy podczas pracy, kontrolę po każdym powrocie i naturalne wyjścia nasłuchu. Liczniki dotyczą procesów testowych. Drugi zestaw używa oddzielnego buildu testów z nowym przełącznikiem, kod runtime pozostał zgodny z manifestem b6. Uruchomienie przez [verify.ps1](../../../../tools/r01/verify.ps1) z opcją `-Full`.

## Granica wnioskowania

Istniejąca jednorazowa regresja Windows w obu trybach potwierdza status przy 16 połączeniach pomiarowych i przyjęcie ośmiu poprawnych prac z odmową ośmiu następnych podczas zablokowania handlera. Po upływie budżetu nadawcy nadal zajęty jest aktywny slot, a zwolnienie bariery pozwala zakończyć obsługę. W teście 16 + 4 odmowa to owner_busy i po zamknięciu dwudziestu połączeń działają oba adresy w tej samej generacji. Od startu do końca oczekiwania zmierzono odpowiednio 4071 i 4066 ms. [Historyczna baza b4](../../IT-0010/pressure/recovery.md).

Wielokrotny przebieg dla niekompletnych ramek na żywym transporcie pozostaje bez pomiaru. Nie da się na tej podstawie wyliczyć rozkładu czasu powrotu po takich falach ani zagwarantować dostępności po zajęciu również kanału kontrolnego. Dla każdej rzeczywistej fali prawidłowych operacji kontrola i pomiar zadziałały w pierwotnej generacji.
