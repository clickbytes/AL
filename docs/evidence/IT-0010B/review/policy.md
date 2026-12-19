# IT-0010B · Niezależny przegląd polityki b5

Zakres obejmował kod produkcyjny od połączenia do wykonania oraz zapisane wyniki obu wariantów. Bez uruchamiania testów, kompilacji i pomiarów w tej recenzji. Podstawowy przepływ autoryzacji jest spójny z granicą decyzji zapisaną w kontrakcie. Operacyjny cykl nadawania praw i pełny zakres dowodów IPC-02 pozostają otwarte. [Kontrakt](../contract.md) · [Managed](../build/b5-unit.log) · [Native AOT](../build/testaot-b5.log)

## Granica wykonania

Kanał Windows stosuje `CurrentUserOnly`. Endpoint pobiera PID z systemowego uchwytu pipe, sprawdza sesję i ścieżkę obrazu, a rejestr wiąże PID z czasem utworzenia i zatrzymuje uchwyt procesu. Deklarowany PID żądania jest sprawdzany względem tej tożsamości. Uprawnienie i wersja pozostają wewnątrz brokera. [Endpoint](../../../../src/AL.Runtime/Broker/Endpoint.cs) · [PeerRegistry](../../../../src/AL.Runtime/Broker/PeerRegistry.cs) · [BrokerSession](../../../../src/AL.Runtime/Broker/BrokerSession.cs)

Pomiar dostaje dzierżawę przed kolejką. Po odczycie kolejki handler sprawdza wystawcę, aktualne prawo i wersję pod tą samą blokadą, co zmiana nadania. Uruchomiona praca może dobiec końca po zmianie praw. Status przechodzi przez ten sam mechanizm bez oczekiwania na handler pomiaru. Zmiana dowolnego uprawnienia danej tożsamości zwiększa jej jedną wspólną wersję, więc rozpoczęcie wcześniej przyjętego statusu również może wymagać świeżego odczytu prawa. [BrokerAuthorization](../../../../src/AL.Runtime/Authorization/BrokerAuthorization.cs) · [AuthorizedHandler](../../../../src/AL.Runtime/Broker/AuthorizedMeasurement.cs)

## Dowody w zapisanych testach

| Test | Co potwierdza |
|---|---|
| AuthorizationChecks | Rozdział statusu i pomiaru, niemożność użycia starej dzierżawy po zmianie prawa, odrzucenie innej generacji lub wystawcy, syntetyczny nowy czas startu dla tego samego PID i zwolnienie wpisu po zgłoszeniu końca procesu. Test kolejki sprawdza ukończenie rozpoczętej pracy po cofnięciu, odmowę oczekującej i powodzenie świeżego nadania. |
| BrokerPolicyChecks | Rzeczywiste połączenia pipe tej samej aplikacji i tego samego procesu. Status działa podczas wstrzymanego pomiaru. Cofnięcie w kolejce z następującym natychmiast nadaniem nie przywraca starej operacji. Po pełnym cofnięciu kolejne połączenia otrzymują odmowy, a nadanie samego statusu przywraca tylko status. W obu logach sześć odmów, efekty `[1, 4]` i opróżnienie kolejki. |
| BrokerChecks | Walidacja błędnej wersji, instancji, zadeklarowanego PID i generacji na bezpośrednim wywołaniu sesji. Granice ramek i ścisły schemat sprawdzane na strumieniu pamięci. To oddzielny dowód kontraktu parsera i sesji. |

[AuthorizationChecks](../../../../tests/Unit/AL.Runtime.Tests/AuthorizationChecks.cs) · [BrokerPolicyChecks](../../../../tests/Unit/AL.Runtime.Tests/BrokerPolicyChecks.cs) · [BrokerChecks](../../../../tests/Unit/AL.Runtime.Tests/BrokerChecks.cs)

## Otwarte punkty

1. Obecna kompozycja nadaje oba prawa każdemu nowemu procesowi zweryfikowanemu według domyślnej reguły endpointu. Testy zmieniają prawa bezpośrednio przez obiekt polityki. W kodzie produkcyjnym brak wywołania `Grant` lub `Revoke` przez właściciela cyklu operacyjnego, a wpisy należą do jednej generacji brokera. To wystarcza do dowodu mechanizmu b5. Przed wykorzystaniem polityki do właściwego zarządzania sesjami trzeba ustalić, kto inicjuje zmiany i czy mają przetrwać wymianę właściciela. [PeerRegistry](../../../../src/AL.Runtime/Broker/PeerRegistry.cs) · [BrokerAuthorization](../../../../src/AL.Runtime/Authorization/BrokerAuthorization.cs)
2. Przegląd logów jednostkowych potwierdza reconnect tego samego procesu. W tych logach nie ma samodzielnego dowodu, że po zwykłym wyjściu rzeczywistego procesu rejestr usuwa jego wpis, zwalnia uchwyt i przyjmuje kolejny proces. Metoda `Reap` działa przy rejestracji nowej tożsamości, a wcześniejszy wpis może pozostać do tego momentu lub do zamknięcia listenera. W logach jednostkowych weryfikacja obcego obrazu i odmowy na opublikowanych binariach również nie występują jako osobne wyniki. [PeerRegistry](../../../../src/AL.Runtime/Broker/PeerRegistry.cs) · [Managed](../build/b5-unit.log) · [Native AOT](../build/testaot-b5.log)
3. Blokada polityki obejmuje synchroniczny etap handlera przed pierwszym rzeczywistym zawieszeniem. Dziś licznik i publikacja do Display kończą się lokalnie i synchronicznie. Przyszły handler, który synchronicznie czeka na zasób, opóźni zarówno status, jak i zmianę nadania. Utrzymać szybki start handlera lub ustalić nową granicę decyzji przed dołączeniem dłuższych operacji. [BrokerAuthorization](../../../../src/AL.Runtime/Authorization/BrokerAuthorization.cs) · [Measurement](../../../../src/AL.Runtime/Dispatch/Measurement.cs) · [DisplayModule](../../../../src/AL.Runtime/Modules/DisplayModule.cs)

Ścieżka obrazu jest kryterium bieżącej kompozycji endpointu. Recenzja kodu i te logi nie dostarczają dowodu integralności załadowanych bibliotek managed. [Endpoint](../../../../src/AL.Runtime/Broker/Endpoint.cs) · [Plan R01](../../../plans/IT-0010B-IT-0011.md)
