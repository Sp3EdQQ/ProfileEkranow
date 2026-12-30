# Profile ekranów

<a href="README.md"><img src="zrzuty/jezyk/pl-wybrany.svg" alt="Polski (wybrany)" height="34"></a> <a href="README.en.md"><img src="zrzuty/jezyk/en.svg" alt="English" height="34"></a>

![Okno programu: lista profili po lewej, układ trzech monitorów po prawej](zrzuty/okno.png)

## Spis treści

- [Co robi ten program](#co-robi-ten-program)
- [Jak zainstalować](#jak-zainstalować)
- [Jak używać](#jak-używać)
- [Pomoc](#pomoc)
- [Technologia](#technologia)

## Co robi ten program

Masz kilka monitorów albo telewizor podłączony do komputera? Ten program zapamiętuje, jak są ustawione, i przywraca to jednym kliknięciem lub skrótem.

Ustawiasz ekrany w Windows tak, jak lubisz, i zapisujesz to jako profil, na przykład „Biurko” albo „Telewizor”. Profil pamięta, które ekrany są włączone, gdzie stoją i który jest obrócony. Przełącza też dźwięk i mikrofon.

Skrót Win+P w Windows umie tylko powielić lub rozszerzyć obraz albo zostawić jeden ekran. Tutaj sam decydujesz, które ekrany mają działać i jak. Jeśli nowy ekran się nie włączy, wraca poprzedni układ.

## Jak zainstalować

1. Pobierz **ProfileEkranow.exe** z [najnowszego wydania](https://github.com/Sp3EdQQ/ProfileEkranow/releases/latest).
2. Przenieś plik do osobnego folderu, na przykład `Dokumenty\Profile ekranów`. Program trzyma w nim swoje ustawienia.
3. Uruchom go. Jeśli Windows pokaże ostrzeżenie, kliknij **Więcej informacji**, a potem **Uruchom mimo to**. Pojawia się, bo program nie ma płatnego podpisu.

Potrzebny jest Windows 11. Niczego więcej nie trzeba instalować.

## Jak używać

1. Ustaw ekrany w Windows i kliknij w programie **Zapisz obecny układ**. Nazwij profil, na przykład „Biurko”.
2. Zmień ustawienie ekranów, na przykład zostaw sam telewizor, i zapisz drugi profil.
3. Kliknij pole **Skrót klawiszowy** i naciśnij klawisze, którymi chcesz włączać ten profil.
4. Zaznacz **Uruchamiaj z Windows**, jeśli program ma się włączać razem z komputerem.

Od teraz przełączasz ekrany skrótem albo przyciskiem **Włącz**. Po zamknięciu okna program zostaje przy zegarze, a prawy przycisk myszy na jego ikonie pokazuje profile.

## Pomoc

- **Telewizor się nie włącza:** włącz go najpierw pilotem, potem przełącz profil.
- **Coś nie działa:** [opisz problem](https://github.com/Sp3EdQQ/ProfileEkranow/issues) i dołącz plik `log.txt` z folderu programu.
- **Aktualizacja:** wybierz **Zakończ** w menu ikony i podmień plik exe. Profile zostają.
- **Usuwanie:** odznacz **Uruchamiaj z Windows**, wybierz **Zakończ** i usuń folder programu.

## Technologia

Program jest napisany w C# na .NET 10, z oknem w WPF. Ekrany przełącza bezpośrednio przez API Windows (`SetDisplayConfig`). To jeden plik exe, który nie łączy się z internetem.

### Rozpoznaje monitor, a nie jego numer

Windows nadaje ekranom numery `DISPLAY1`, `DISPLAY2` i tak dalej. Po restarcie albo włączeniu telewizora ten sam monitor może dostać inny numer. Profil oparty na numerach trafia wtedy na zły ekran albo kończy się błędem.

Ten program czyta z każdego monitora jego EDID, czyli dane zapisane przez producenta: model i numer seryjny. Numer `DISPLAY` sprawdza dopiero w chwili przełączania i nigdy go nie zapisuje.

| | Numer `DISPLAY` | Model i numer seryjny |
|---|---|---|
| Po restarcie | może się zmienić | zostaje |
| Po przełożeniu kabla | może się zmienić | zostaje |
| Po włączeniu telewizora | może się zmienić | zostaje |

Gdy dwa monitory mają identyczne dane, program rozróżnia je po gnieździe, do którego są podłączone.

### Przełącza tak, żeby nie zostawić Cię bez obrazu

- **Nie przenosi działających ekranów.** Włączony monitor zachowuje swoje wyjście karty graficznej, a nowy dostaje wolne. Przenoszenie działającego ekranu Windows potrafi odrzucić błędem 87.
- **Najpierw włącza, potem wyłącza.** Gdy zmieniasz monitory na sam telewizor, jeden monitor świeci, dopóki telewizor naprawdę się nie włączy.
- **Sprawdza wynik.** Po przełączeniu porównuje rozdzielczość, odświeżanie, obrót, pozycję, skalę i HDR z profilem. Gdy coś się nie zgadza, próbuje ponownie.
- **Umie się wycofać.** Jeśli ekran się nie włączy, przywraca poprzedni układ i mówi, który to ekran.

### Budowanie ze źródeł

Potrzebny jest [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
dotnet publish src -c Release
```

Gotowy plik pojawi się w `src\bin\Release\net10.0-windows\win-x64\publish`.
