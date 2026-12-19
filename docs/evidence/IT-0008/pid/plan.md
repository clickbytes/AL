# Powtórzenie warunku tożsamości GOV-02

2026-12-18 · Próba po obserwacji. We wcześniejszych raportach [odmowy](../../IT-0004/al/containment-01.json) oraz [alokacji](../memory/pairs/05-A.json) Windows przydzielił PID 4056 dwóm różnym procesom. Potwierdzono dwa czasy utworzenia i zakończenie obu procesów.

Przed wykonaniem kontroli wydzielić warunek używany w ProcessLease do wspólnego kodu kompilowanego także w oddzielnym teście. Założyć, że nowszy proces jest żywy. Przy starszej referencji nie wolno wykonać operacji, przy aktualnej ma się odbyć dokładnie raz. Inny PID z tym samym czasem oraz zakończony proces mają być odrzucone. Użyć licznika wywołań. Bez otwierania procesów po historycznym PID. Zachować próbę na żywych uchwytach po zmianie oraz test awarii. Oddzielić odtworzenie warunku od operacji na żywo podczas ponownego przydziału PID.
