# Testy: co i jak

Ten dokument opisuje, jakie testy ma projekt, jak je uruchomić i jak ręcznie sprawdzić aplikację na Windows.

## Rodzaje testów

| Projekt | Co sprawdza | Gdzie działa |
| --- | --- | --- |
| `tests/ImmichWindowsWallpaper.Core.Tests` | Cała logika bez UI: harmonogram z udawanym zegarem, rotacja, bufor, ustawienia, logi, synchronizacja, klient Immich na udawanym serwerze (błędy, TOFU, stronicowanie, ponowienia), wybór adresu serwera według sieci (zmiana sieci na udawanym zegarze), tabela trybu offline i limit powiadomień (OFF-1/OFF-2), konflikty z pokazem slajdów i Spotlight (WP-9), sprawdzanie i pobieranie aktualizacji na udawanym GitHubie (UPD-1) | Windows i Linux |
| `tests/ImmichWindowsWallpaper.Tests` | Adaptery Windows: szyfrowanie DPAPI, dekodowanie obrazów (GDI+), konwersja do JPEG (WIC), odczyt i zmiana tapety przez `IDesktopWallpaper`, odcisk sieci i koszt połączenia (Network List Manager, ARP), kompletność tekstów PL/EN, tryb tła Windows i zasady grupy, podpis Authenticode, XML i wyświetlenie natywnego powiadomienia, rejestracja adresu `immich-wallpaper:` | Tylko Windows |
| `tests/ImmichWindowsWallpaper.IntegrationTests` | Klient aplikacji na prawdziwym serwerze Immich w Dockerze: logowanie i klucz API, uprawnienia, albumy własne i udostępnione, ulubione, filtrowanie, pobieranie, usuwanie z albumu, wybór działającego adresu spośród kilku | Linux z Dockerem (CI); bez serwera testy są pomijane |

Nazwy testów zaczynają się od ID wymagania z `docs/REQUIREMENTS.md`, np. `WP2_SleepForThreeDays_ChangesExactlyOnceAfterWake`.

### Testy z udawanym zegarem

Harmonogram nie używa prawdziwego czasu, tylko `TimeProvider`. W testach jest to `FakeTimeProvider`, który pozwala „przewinąć” czas o 3 dni w ułamku sekundy. Tak sprawdzamy uśpienie, hibernację, restart, zmianę strefy czasowej, czas letni i cofnięcie zegara bez czekania.

## Uruchamianie

Wymagany jest [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

Wszystkie testy (na Windows):

```bash
dotnet test
```

Tylko testy logiki (działa też na Linuksie i macOS):

```bash
dotnet test --project tests/ImmichWindowsWallpaper.Core.Tests
```

Tylko testy Windows:

```bash
dotnet test --project tests/ImmichWindowsWallpaper.Tests
```

Jeden test lub grupa testów (filtr po nazwie metody):

```bash
dotnet test --project tests/ImmichWindowsWallpaper.Core.Tests -- --filter-method "*WP2_*"
```

Raport TRX (taki jak w CI):

```bash
dotnet test -c Release --report-xunit-trx --results-directory TestResults
```

### Testy integracyjne z Immich w Dockerze

Wymagają Dockera z Compose (Linux, macOS albo Windows z Docker Desktop). Plik `tests/ImmichWindowsWallpaper.IntegrationTests/docker/compose.yml` uruchamia Immich bez uczenia maszynowego i bez trwałych danych (wszystko znika po `down`). Wersję serwera wybiera zmienna `IMMICH_VERSION`.

```bash
IMMICH_VERSION=v3.4.2 docker compose -f tests/ImmichWindowsWallpaper.IntegrationTests/docker/compose.yml up -d
```

Gdy `http://localhost:2283/api/server/ping` odpowiada `{"res":"pong"}` (zwykle po 20–60 s), uruchom testy:

```bash
IWW_IMMICH_URL=http://localhost:2283 dotnet test --project tests/ImmichWindowsWallpaper.IntegrationTests
```

Testy zakładają konto administratora `admin@example.com` (hasło w `ImmichEnvironment.cs`), więc uruchamiaj je tylko na tym testowym serwerze, nigdy na swoim. Każde uruchomienie tworzy nowego użytkownika, więc można je powtarzać na tym samym serwerze. Sprzątanie:

```bash
docker compose -f tests/ImmichWindowsWallpaper.IntegrationTests/docker/compose.yml down -v
```

W PowerShell zamiast `IWW_IMMICH_URL=... dotnet test ...` ustaw najpierw `$env:IWW_IMMICH_URL = "http://localhost:2283"`.

### Test, który zmienia tapetę

`WP5_SetWallpaper_ChangesDesktopWallpaper` naprawdę ustawia tapetę pulpitu, więc domyślnie jest pomijany (wynik „skipped”). W CI jest włączony zmienną środowiskową. Żeby uruchomić go lokalnie w PowerShell (zmieni tapetę na fioletowy prostokąt; potem przywróć swoją ręcznie):

```powershell
$env:IWW_TEST_ALLOW_WALLPAPER_CHANGE = "1"
dotnet test --project tests/ImmichWindowsWallpaper.Tests
Remove-Item Env:IWW_TEST_ALLOW_WALLPAPER_CHANGE
```

### Test, który pokazuje powiadomienie

`OFF4_Toast_IsAcceptedByWindows` pokazuje prawdziwe powiadomienie Windows (sprawdza własny interop WinRT), więc domyślnie jest pomijany. W CI włącza go `IWW_TEST_ALLOW_NOTIFICATIONS=1`. Lokalnie:

```powershell
$env:IWW_TEST_ALLOW_NOTIFICATIONS = "1"
dotnet test --project tests/ImmichWindowsWallpaper.Tests -- --filter-method "*OFF4_*"
Remove-Item Env:IWW_TEST_ALLOW_NOTIFICATIONS
```

Test rejestruje na chwilę identyfikator `BBarbuz.ImmichWindowsWallpaper.Tests` w `HKCU\Software\Classes\AppUserModelId` i potem go usuwa.

## CI (GitHub Actions)

Workflow `.github/workflows/ci.yml` uruchamia się przy każdym pushu i PR:

- **Build and test (Windows):** build i wszystkie testy na `windows-latest`. Wyniki w artefakcie `test-results-windows`.
- **Publish (win-x64 / win-arm64):** publikacja do jednego pliku `.exe`, instalator Inno Setup i ZIP przenośny (`build/Build-Package.ps1`), test dymny (`--smoke-test`) i test instalatora x64 (`installer/tests/Test-Installer.ps1`). Gotowe pliki są w artefaktach `ImmichWindowsWallpaper-win-*` (sam `.exe`) i `packages-win-*` (instalator i ZIP), 7 dni.
- **Core tests (Linux):** testy logiki na `ubuntu-latest`. Pilnuje, żeby `.Core` działał bez Windows.
- **Integration (Immich v2.4.1 / v3.4.2):** testy integracyjne na prawdziwym Immich w Dockerze: najstarszej wersji z ostatnich ~12 miesięcy i najnowszej stabilnej. Przy błędzie w logu zadania są logi serwera.

Workflow `.github/workflows/release.yml` uruchamia tag `v*` i tworzy szkic wydania (szczegóły w `docs/RELEASING.md`).

## Sprawdzenie M6 na Windows (instalator, deinstalacja, wersja przenośna)

`installer/tests/Test-Installer.ps1` sprawdza automatycznie:

- czystą instalację: pliki, skrót w menu Start z identyfikatorem aplikacji, wpis w „Aplikacje zainstalowane”, autostart, link `immich-wallpaper:`;
- aktualizację na działającą kopię: zamknięcie, ponowne uruchomienie, zachowane ustawienia i wyłączony autostart;
- cichą deinstalację: usunięte pliki, skrót i wpisy w rejestrze, zachowane dane;
- wersję przenośną: dane w folderze `data` obok programu i `--exit`.

Ten sam test działa w CI (Windows Server) i w **Windows Sandbox**, czyli na czystym Windows 10 albo 11 (M6 „Gotowe, gdy”). Sandbox wymaga Windows Pro, Enterprise albo Education z włączoną funkcją „Piaskownica systemu Windows” (Włącz lub wyłącz funkcje systemu Windows). Pobierz artefakt `packages-win-x64` z CI (albo pliki z wydania), rozpakuj i uruchom w PowerShell z katalogu repozytorium:

```powershell
./installer/sandbox/Start-SandboxTest.ps1 -Installer .\ImmichWindowsWallpaper-Setup-<wersja>-x64.exe -Portable .\ImmichWindowsWallpaper-<wersja>-portable-x64.zip
```

Sandbox otwiera się, test rusza sam, a na końcu jest „All installer checks passed.” (wynik także w `%USERPROFILE%\ImmichWindowsWallpaper-SandboxTest\result.txt`). Sandbox nie ma sieci, więc kreator pokaże błąd połączenia: to oczekiwane. Powtórz na Windows 10 22H2 i Windows 11.

Ręcznie (najlepiej w tym samym Sandboxie, po teście, albo na zwykłym komputerze):

| Sprawdzenie | Oczekiwany wynik |
| --- | --- |
| Dwuklik na instalatorze | Bez okna UAC; język kreatora instalacji zgodny z Windows (PL/EN); jedna strona z polem „Uruchamiaj … razem z Windows” (zaznaczone) |
| Koniec instalacji z zaznaczonym „Uruchom ImmichWindowsWallpaper” | Ikona w zasobniku, kreator aplikacji |
| Menu Start → ImmichWindowsWallpaper | Uruchamia aplikację (albo otwiera ustawienia działającej) |
| Instalator ponownie, gdy aplikacja działa | Bez pytań o zamknięcie programu; po instalacji aplikacja działa dalej z tymi samymi ustawieniami |
| Ustawienia → Aplikacje → Zainstalowane aplikacje → ImmichWindowsWallpaper → Odinstaluj | Pytanie „Usunąć także ustawienia i zdjęcia z bufora?” z domyślnym „Nie”; tapeta wraca do tej sprzed pierwszego uruchomienia |
| „Tak” w tym pytaniu | `%LOCALAPPDATA%\ImmichWindowsWallpaper` znika |
| Instalator ARM64 na komputerze x64 | Komunikat, że ta wersja wymaga innej architektury |
| ZIP przenośny w folderze bez prawa zapisu (np. `C:\Program Files`) | Komunikat o błędzie startu z opisem problemu |

## Ręczne sprawdzenie M5 na Windows (offline, konflikty, aktualizacje)

Scenariusze z tabeli trybu offline są przetestowane automatycznie z udawanym zegarem (`OfflineAlertTests`, `WallpaperConflictTests`, `UpdateTests`). Ręcznie sprawdzamy to, czego udawany zegar nie pokaże: wygląd powiadomień, ikony i działanie przycisków.

Natywne powiadomienia Windows (z przyciskami) działają w wersji zainstalowanej, bo potrzebują skrótu w menu Start z identyfikatorem aplikacji (instalator z M6). Wersja przenośna (sam `.exe` z artefaktów CI) pokazuje te same treści jako dymek przy ikonie w zasobniku: bez przycisków, kliknięcie otwiera diagnostykę (OFF-3) albo stronę wydania.

Długi brak połączenia bez czekania tygodnia: zamknij aplikację, w `%LOCALAPPDATA%\ImmichWindowsWallpaper\state.json` zmień `lastServerContactUtc` na datę sprzed 8 dni, odłącz sieć (albo wyłącz serwer) i uruchom aplikację.

| Sprawdzenie | Oczekiwany wynik |
| --- | --- |
| Brak połączenia krócej niż 24 h | Żadnego powiadomienia; podpowiedź ikony „Offline – zdjęcia z bufora” |
| Brak połączenia ≥ 24 h (data w `state.json` sprzed 2 dni) | Szara kropka na ikonie; podpowiedź „Offline od … – zdjęcia z bufora” |
| Brak połączenia ≥ 7 dni | Jedno powiadomienie „Brak połączenia z Immich” z liczbą dni i zdjęć w buforze; ponowne uruchomienie aplikacji nie pokazuje go drugi raz; przycisk **Nie przypominaj** wycisza do następnego braku połączenia |
| Ustawienia → Zaawansowane → próg 1–30 dni albo wyłączone | Powiadomienie po zadanej liczbie dni albo wcale |
| Kliknięcie dymka lub powiadomienia | Otwiera się okno diagnostyki z wpisem „Server problem” i „Last server contact” |
| Klucz API usunięty w Immich, potem 2 × **Odśwież teraz** | Jedno powiadomienie „Immich odrzuca klucz API”, przycisk **Zaloguj ponownie** otwiera kreator; tapeta dalej zmienia się z bufora |
| Wybrany album usunięty w Immich | Powiadomienie „Album niedostępny”, przycisk **Wybierz album** otwiera Ustawienia → Albumy |
| Windows: Personalizacja → Tło → **Pokaz slajdów** (albo **Windows Spotlight**) | Przy najbliższej zmianie aplikacja nie nadpisuje tła, pokazuje jedno powiadomienie; w menu i powiadomieniu **Wróć do zdjęć z Immich** przywraca zmienianie |
| **Następne zdjęcie** w trakcie pokazu slajdów | Działa (polecenie użytkownika wygrywa) i kończy wstrzymanie |
| Zasada grupy „Uniemożliwiaj zmianę tła pulpitu” (`gpedit.msc`) albo `HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\System` `Wallpaper` | Powiadomienie „Tapeta jest zablokowana”, aplikacja nie próbuje co chwilę |
| Nieaktywowany Windows | Powiadomienie, że Windows nie przyjął tapety, z podpowiedzią o aktywacji |
| Ustawienia → Zaawansowane → **Sprawdzaj raz dziennie, czy jest nowa wersja** włączone, starsza wersja aplikacji | Po kilku minutach od startu powiadomienie o nowej wersji i pozycja w menu; wersja zainstalowana: **Zainstaluj** pobiera instalator, sprawdza SHA-256 i uruchamia go po cichu; wersja przenośna: otwiera stronę wydania |
| Sprawdzanie aktualizacji wyłączone | Żadnych połączeń z `api.github.com` (np. w Monitorze zasobów → Sieć) |

## Ręczne sprawdzenie M4 na Windows (od instalacji do tapety w 2 minuty)

Cel etapu: nowy użytkownik przechodzi od pobrania aplikacji do tapety ze swojego albumu w 2 minuty. Najlepiej na czystym koncie Windows (albo po usunięciu `%LOCALAPPDATA%\ImmichWindowsWallpaper`). Włącz stoper.

1. Pobierz `.exe` z artefaktów CI (jak w punkcie 1 sekcji M1) i uruchom. Kreator otwiera się sam.
2. **Krok 1:** wpisz adres serwera i kliknij **Dalej**. Pod polem pojawia się „Znaleziono Immich x.y.z”.
3. **Krok 2:** e-mail i hasło (albo **Mam klucz API**), **Dalej**.
4. **Krok 3:** zaznacz album (okładki dochodzą po chwili) albo **Ulubione zdjęcia**, **Dalej**.
5. **Krok 4:** kliknij **Pomiń** albo wybierz interwał i dopasowanie, **Zakończ**.
6. **Krok 5:** w kilka sekund tapeta się zmienia, a kreator mówi, gdzie jest ikona. Zatrzymaj stoper: oczekiwany czas poniżej 2 minut.

Lista kontrolna:

| Sprawdzenie | Oczekiwany wynik |
| --- | --- |
| Czas od uruchomienia `.exe` do pierwszej tapety | Poniżej 2 minut |
| Zły adres w kroku 1 | Komunikat mówi, co sprawdzić; **Dalej** nie przechodzi dalej |
| Adres `http://…` w kroku 1 | Ostrzeżenie o połączeniu bez szyfrowania (CON-6) |
| Złe hasło w kroku 2 | „Nieprawidłowy e-mail lub hasło.” |
| Konto bez albumów | Komunikat w kroku 3; można wybrać ulubione |
| Kreator bez sieci (odłącz kabel/Wi-Fi przed krokiem 5, np. po wyborze albumów) | Krok 5: „Serwer jest teraz nieosiągalny…”, tapeta Windows bez zmian |
| Po kreatorze: `regedit` → `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | Wpis `ImmichWindowsWallpaper` ze ścieżką do `.exe` |
| Menu → **Poprzednie zdjęcie** po kilku **Następne zdjęcie** | Wracają poprzednie zdjęcia w odwrotnej kolejności; **Następne** idzie znów naprzód |
| Menu → **Otwórz to zdjęcie w Immich** | Przeglądarka otwiera stronę bieżącego zdjęcia w Immich |
| Menu → **Pomiń to zdjęcie** | Tapeta zmienia się od razu; zdjęcie jest w Ustawienia → Albumy → „Pominięte zdjęcia” i już nie wraca; **Przywróć** zwraca je po synchronizacji |
| Menu → status (adres, ostatnia synchronizacja, liczba zdjęć) | Dane aktualne; kliknięcie otwiera okno diagnostyki |
| Menu → **Zamknij i przywróć poprzednią tapetę** | Wraca tapeta sprzed pierwszego uruchomienia, aplikacja się zamyka |
| Ustawienia: zmiana interwału, dopasowania, koloru tła | Działa od razu, bez „Zastosuj”; na dole okna „Zapisano.” |
| Ustawienia → Połączenie: przeciągnij adres myszą na górę; zaznacz adres i Alt+↑/↓ | Kolejność się zmienia i jest zapisana |
| Ustawienia → Połączenie → **Testuj** | W kolumnie „Wynik testu” wersja serwera i czas odpowiedzi albo opis błędu |
| Ustawienia → Połączenie → **Wyloguj** | Klucz znika z `settings.json`; okno podaje nazwę klucza do usunięcia w Immich i otwiera stronę kluczy; tapeta dalej zmienia się z bufora |
| Ustawienia → Zaawansowane → **Uruchamiaj razem z Windows** wyłączone | Wpis w `Run` znika |
| Ustawienia → Zaawansowane → język English → **Uruchom ponownie teraz** | Aplikacja wraca po angielsku |
| Ustawienia → Zaawansowane → **Eksportuj logi…** | ZIP z `diagnostics.txt`, `settings.json` (bez `protectedApiKey`) i `logs\` |
| Drugie uruchomienie `.exe`, gdy aplikacja działa | Otwiera się okno ustawień działającej kopii, nowa kopia się zamyka |
| Ciemny motyw Windows (Ustawienia → Personalizacja → Kolory → Ciemny), restart aplikacji | Okna są ciemne |
| Skalowanie 150% i 200% (Ustawienia → System → Ekran) | Teksty i przyciski nie są obcięte |
| Tylko klawiatura: Tab, strzałki, Spacja, Enter, Esc, Ctrl+Tab między zakładkami | Wszystko da się ustawić bez myszy |

Zrzuty okien (jasny i ciemny motyw, 100% i 200%, PL i EN) są w artefakcie CI `window-screenshots`. Lokalnie: `dotnet test --project tests/ImmichWindowsWallpaper.Tests`, pliki w `tests/ImmichWindowsWallpaper.Tests/bin/Release/net10.0-windows/TestResults/screenshots` (albo w katalogu ze zmiennej `IWW_SCREENSHOTS_DIR`).

## Ręczne sprawdzenie M3 na Windows (kilka adresów, sieci)

Potrzebny jest laptop z Wi-Fi i telefon z hotspotem. Serwer Immich powinien mieć adres w sieci domowej (np. `http://192.168.1.10:2283`) i drugi, osiągalny z Internetu (domena albo Tailscale).

Od M4 adresy ustawia się w oknie **Ustawienia… → Połączenie** (zmiany zapisują się od razu).

1. Menu → **Ustawienia…** → **Połączenie**. W domowej sieci dodaj (**Dodaj…**) dwa adresy, najpierw LAN, potem domenę lub Tailscale.
2. Zaznacz adres LAN i kliknij **Dodaj bieżącą sieć**. W kolumnie „Sieć” pojawia się nazwa domowej sieci.
3. Na zakładce **Zaawansowane** zaznacz lub odznacz **Nie pobieraj nowych zdjęć na połączeniu taryfowym**.
4. Najedź na ikonę w zasobniku: podpowiedź pokazuje np. „Połączono: Dom (LAN)”.

Lista kontrolna:

| Sprawdzenie | Oczekiwany wynik |
| --- | --- |
| Przełącz Wi-Fi z domowej sieci na hotspot telefonu | W mniej niż 10 s podpowiedź ikony pokazuje drugi adres, np. „Połączono: Domena”; w logu linia `Server address (network change, …)` |
| Wróć do domowej sieci | Podpowiedź wraca do adresu LAN |
| Na hotspocie wyłącz Tailscale (jeśli drugi adres to Tailscale) | Podpowiedź „Offline – zdjęcia z bufora”, tapeta dalej się zmienia |
| Włącz Tailscale z powrotem | Po kilku sekundach „Połączono: …”, a nieudana wcześniej synchronizacja rusza od razu |
| Adres `http://192.168.…` bez przypisanej sieci | Pod listą adresów pomarańczowe ostrzeżenie z propozycją **Dodaj bieżącą sieć** (NET-5) |
| Uśpij laptopa w domu, wybudź na hotspocie | Po wybudzeniu podpowiedź pokazuje adres dla hotspotu |
| Uruchom aplikację ponownie | Podpowiedź od razu pokazuje „Łączenie: <ostatni adres w tej sieci>…”, po chwili „Połączono: …” |
| Hotspot oznaczony w Windows jako połączenie taryfowe (Ustawienia → Sieć → Wi-Fi → właściwości → Połączenie taryfowe), menu → **Odśwież teraz** | Nowe zdjęcia się nie pobierają (log: `Sync stopped (metered connection)`), rotacja z bufora działa; po powrocie do sieci bez limitu pobieranie rusza |
| `settings.json` z M2 (pole `serverUrl`) | Po aktualizacji aplikacji adres jest pierwszym na liście, bez warunku sieci; połączenie działa bez ponownego logowania |
| Profil sieci i aplikacja bez zgody na lokalizację (Ustawienia → Prywatność → Lokalizacja wyłączona) | **Dodaj bieżącą sieć** i przełączanie adresów działają tak samo |

## Ręczne sprawdzenie M2 na Windows (połączenie z Immich)

Od M4 tymczasowe okno „Połącz z Immich…” zastępuje kreator (pierwsze uruchomienie) i okno **Ustawienia…**; poniższe kroki dotyczą wersji z M2–M3.

1. Pobierz plik `.exe` z artefaktów CI (jak w punkcie 1 sekcji M1 poniżej) i uruchom go.
2. Prawy klik na ikonie w zasobniku → **Połącz z Immich…**
3. Kliknij **Dodaj…** i wpisz adres serwera (np. `https://photos.example.com` albo `http://192.168.1.10:2283`).
4. Wybierz **E-mail i hasło** albo **Klucz API**, wpisz dane i kliknij **Połącz**.
5. Zaznacz albumy i/lub **Ulubione zdjęcia**, wybierz jakość i kliknij **Zapisz**. Pierwsze zdjęcie powinno pojawić się na pulpicie w ciągu kilku sekund.

Lista kontrolna:

| Sprawdzenie | Oczekiwany wynik |
| --- | --- |
| Logowanie e-mailem i hasłem | W Immich (Ustawienia konta → Klucze API) pojawia się klucz `ImmichWindowsWallpaper – <nazwa komputera>` z uprawnieniami `album.read`, `asset.read`, `asset.view`; w `settings.json` nie ma hasła, a klucz jest zaszyfrowany (`protectedApiKey`) |
| Złe hasło | Komunikat „Nieprawidłowy e-mail lub hasło.” |
| Zły adres albo wyłączony serwer | Komunikat „Serwer nie odpowiada…” albo „Pod tym adresem nie odpowiada serwer Immich…” |
| Klucz API tylko z `album.read` | Komunikat z nazwami brakujących uprawnień |
| **Otwórz stronę kluczy API** | Przeglądarka otwiera stronę kluczy API w Immich (CON-2) |
| Adres `http://…` | Ostrzeżenie o połączeniu bez szyfrowania przy dodawaniu adresu |
| Serwer z certyfikatem self-signed (`https://…`) | Okno z odciskiem SHA-256; po akceptacji połączenie działa, a odcisk jest w `trustedCertificates` |
| Album udostępniony Ci przez innego użytkownika | Jest na liście z dopiskiem „udostępnia …”; jego zdjęcia trafiają na pulpit |
| Tylko **Ulubione zdjęcia** | Na pulpicie pojawiają się wyłącznie Twoje ulubione |
| W albumie: film, zdjęcie w koszu, zdjęcie ukryte | Nie pojawiają się na pulpicie |
| Usuń zdjęcie z albumu w Immich, potem menu → **Odśwież teraz** | Zdjęcie znika z bufora (`cache\`), a jeśli było tapetą, przy najbliższej zmianie |
| Zmień wybór na inny album | Stare zdjęcia zmieniają się dalej, dopóki nie pobierze się pierwsze nowe; potem tapeta przechodzi na nowy album |
| Odłącz sieć i odczekaj interwał | Tapeta dalej się zmienia ze zdjęć w buforze |
| Laptop na baterii poniżej 20% | Nowe zdjęcia się nie pobierają (log: `on battery`), rotacja z bufora działa |

## Ręczne sprawdzenie M1 na Windows

Źródłem zdjęć może być też lokalny folder (do testów, bez serwera).

1. Pobierz plik `.exe`: w zakładce **Actions** repozytorium otwórz ostatnie uruchomienie CI dla gałęzi, na dole strony w **Artifacts** pobierz `ImmichWindowsWallpaper-win-x64` (albo `-win-arm64` na komputerze ARM) i rozpakuj.
2. Przygotuj folder z kilkunastoma zdjęciami JPG lub PNG, np. `C:\Users\<Ty>\Pictures\Test`.
3. Uruchom `ImmichWindowsWallpaper.exe` raz i zamknij go (prawy klik na ikonie w zasobniku → **Zamknij**). Windows może pokazać ostrzeżenie SmartScreen: **Więcej informacji → Uruchom mimo to**.
4. Otwórz w Notatniku `%LOCALAPPDATA%\ImmichWindowsWallpaper\settings.json` i ustaw folder oraz krótki interwał (ukośniki w ścieżce podwójne):

   ```json
   "intervalMinutes": 1,
   "localFolderPath": "C:\\Users\\<Ty>\\Pictures\\Test",
   ```

5. Uruchom aplikację ponownie. W ciągu kilku sekund tapeta powinna się zmienić na zdjęcie z folderu.

Lista kontrolna:

| Sprawdzenie | Oczekiwany wynik |
| --- | --- |
| Odczekaj 1–2 minuty | Tapeta zmienia się co minutę |
| Podwójne kliknięcie ikony | Następne zdjęcie od razu |
| Menu → Wstrzymaj → Na 1 godzinę, odczekaj 2 minuty | Tapeta się nie zmienia; w menu jest **Wznów** |
| Menu → Wznów | Tapeta zmienia się od razu (termin minął w czasie pauzy) |
| Uśpij komputer na 5 minut i wybudź | Po odblokowaniu tapeta zmienia się raz, nie 5 razy |
| Uruchom ponownie Windows i uruchom aplikację | Rotacja trwa dalej, zdjęcia się nie powtarzają, dopóki nie pokaże wszystkich |
| Zmień nazwę folderu ze zdjęciami (źródło „znika”) i odczekaj | Rotacja trwa, bufor nie jest czyszczony |
| Ustaw `"fit": "Fit"` i `"backgroundColor": "#203040"`, uruchom ponownie | Całe zdjęcie widoczne, pasy w ciemnoniebieskim kolorze |
| Uruchom drugą kopię `.exe` | Druga kopia nie startuje (jedna ikona w zasobniku) |
| Podłącz lub odłącz monitor | Tapeta jest ustawiona ponownie na wszystkich monitorach |

Pliki aplikacji, przydatne przy zgłaszaniu błędów:

- `%LOCALAPPDATA%\ImmichWindowsWallpaper\logs\`: logi (klucze i hasła są maskowane),
- `%LOCALAPPDATA%\ImmichWindowsWallpaper\state.json`: stan harmonogramu i rotacji,
- `%LOCALAPPDATA%\ImmichWindowsWallpaper\cache\`: bufor zdjęć,
- `%LOCALAPPDATA%\ImmichWindowsWallpaper\original\`: kopia Twojej tapety sprzed pierwszego uruchomienia.

Żeby zacząć od zera, zamknij aplikację i usuń folder `%LOCALAPPDATA%\ImmichWindowsWallpaper`. Poprzednią tapetę przywrócisz ręcznie z folderu `original` (przycisk przywracania dojdzie w M4).
