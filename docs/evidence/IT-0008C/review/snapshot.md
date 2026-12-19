# SG04-C01 — przegląd zakresu, 2026-12-18

**Zalecam poprawkę przed publikacją.** Build .NET 10 Release bez ostrzeżeń, [testy autora](../../../../tools/SoftwareGraph/verify_snapshot.py) 9/9, w tym zachowanie zakresu v1, historia i konflikt. [Dodatkowa próba](snapshot.py) w TEMP ujawniła dwie luki.

1. **Niezgodność z opisem zakresu.** [Snapshot.Create](../../../../tools/SoftwareGraph/Handoff/Snapshot.cs) umieszcza plik opisu w inputs, ale [ResumeManifest.Read i Resume.Check](../../../../tools/SoftwareGraph/Resume.cs) nie sprawdzają zgodności deklaracji z treścią tego pliku. Zmiana data.txt i dodanie app/Added.py poprawnie dały STALE. W kopii manifestu usunąłem data.txt z inputs i .py z watch, zostawiając ten sam plik scope.json i jego poprawny skrót. Resume zwróciło CURRENT z brief, publish przyjęło kopię, handoff ponownie zwróciło CURRENT. Wymaga to edycji manifestu przed publikacją. Nie narusza wcześniej zapisanego archiwum. Zalecam jednoznaczne pole ścieżki spec w v2, wymaganie jej w inputs oraz porównanie pól spec, watch i jawnych wejść po potwierdzeniu skrótu opisu. Zmiana samego pliku opisu powinna nadal dać STALE bez brief.
2. **Pusta instrukcja.** Przy notatce o rozmiarze zero snapshot tworzy manifest, resume zwraca CURRENT z pustym brief. Jeżeli przekazanie ma wymagać instrukcji, odrzucić też sam biały tekst w v2. Zachować zachowanie v1.

~~~powershell
rtk proxy dotnet build tools/SoftwareGraph -c Release --artifacts-path "$env:TEMP/AL-review-SG04C"
$cli = "$env:TEMP/AL-review-SG04C/bin/SoftwareGraph/release/SoftwareGraph.dll"
rtk proxy python tools/SoftwareGraph/verify_snapshot.py $cli
rtk proxy python docs/evidence/IT-0008C/review/snapshot.py $cli
~~~

Recenzent nie tworzył kodu nowego zakresu, ale jest autorem wcześniejszego mechanizmu Handoff. Próba dotyczy syntetycznych plików i publikacji lokalnej, bez dostępu do rzeczywistego magazynu.
