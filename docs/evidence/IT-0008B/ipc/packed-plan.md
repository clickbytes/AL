# Druga optymalizacja po pair-03

14:35 UTC. W pair-03 CPU właściciela przy wznowieniu przekroczyło granicę o 3,125 ms. Właściciel zleca dwa zapisy na ramkę, w tym osobne 4 bajty długości. Sprawdzamy wariant łączący sygnał i jeden zapis z krótkotrwałym buforem z ArrayPool. Odbiorca nadal wymusza odczyty po 4093 bajty. Nie zmieniamy generatora, rozmiaru łącza, oczekiwania na odbiorcę, rozmiaru kolejki ani walidacji.

Najpierw kontrola zgodności formatu i błędów. Następnie nowa seria packed-01 przeciw niezmienionemu polling z pair-03, z tą samą kolejnością i progami z [planu](optimization.md). Hipoteza dotyczy łącznie obu zmian względem bazowej wersji. Nie przypisujemy różnicy CPU jednej z nich bez osobnego porównania. Zapis łączny nie daje gwarancji atomowości. Dodatkowe miejsce to wynajęta tablica co najmniej długości ramki + 4 bajty na trwający zapis. Nie sumować wyników serii. W razie braku przewagi zachować decyzję o oddzielnych kanałach i odłożyć wybór optymalizacji.
