# Nawigacja po panelach w pasku bocznym

[Model sesji](../../../plans/AVALONIA-SESSIONS.md) · [Wcześniejszy sidebar](../UI/sidebar.png) · [Nowy sidebar](sidebar.png)

![Dwa ekrany i pięć paneli](tree.png)

## Zasady

- Ctrl+Shift+O otwiera przegląd. Nazwa sesji jest nagłówkiem. Pod każdym ekranem znajdują się jego panele. Licznik dotyczy paneli, także gdy obserwują ten sam proces.
- Nazwa powłoki jest nad PID-em i rolą. Wyróżnienie panelu pokazuje bieżący cel, a rola Writer lub Observer mówi o uprawnieniach. Kliknięcie panelu przenosi fokus bez przejmowania kontroli.
- All terminals wyświetla osobny spis terminali hosta. Back to screens wraca do drzewa. Przy braku ekranów spis pojawia się automatycznie.
- Drzewo przedstawia kolejność paneli na każdym ekranie. Proporcje podziałów widać w obszarze terminala.

## Punkty kontrolne

| Kod | Weryfikacja |
|---|---|
| TerminalWindow.Overview.cs, SessionOverviewView.cs | Powiązanie ze stabilnym ID panelu i ekranu. Zmiana zaznaczenia nie uruchamia nowej powłoki. |
| tests/Integration/DesktopDpi/Program.cs | [D1–D4, makieta i narzędzia](quick.txt). Przejście między drzewem a listą hosta w czterech skalach. |
| PaneWorkspaceProbe.Screens.cs | [Próba na Windows](workspace.txt). Dwa nagłówki ekranów i pięć paneli. Kliknięcie wpisu build na innym widocznym ekranie, fokus terminala i izolacja znaczników build oraz runner. [Mapa procesów po wznowieniu](bindings.txt). |
| PreviewProbe.cs | [Pełna regresja](summary.json). Odłączenie, ponowne otwarcie jako obserwator i przejęcie kontroli. [WindowRecovery](WindowRecovery.txt). |

Test używa zdarzenia kliknięcia kontrolki Avalonia. Nie mierzy fizycznego kliknięcia myszą na drugim monitorze. [Wcześniejszy problem odtwarzania kopii przy limicie połączeń](../UI/results.md) pozostaje otwarty.

