# Testy: co i jak

Ten dokument opisuje, jakie testy ma projekt, jak je uruchomić i jak ręcznie sprawdzić aplikację na Windows.

## Rodzaje testów

| Projekt | Co sprawdza | Gdzie działa |
| --- | --- | --- |
| `tests/ImmichWindowsWallpaper.Core.Tests` | Cała logika bez UI: harmonogram z udawanym zegarem, rotacja, bufor, ustawienia, logi, synchronizacja, klient Immich na udawanym serwerze (błędy, TOFU, stronicowanie, ponowienia), wybór adresu serwera według sieci (zmiana sieci na udawanym zegarze) | Windows i Linux |
| `tests/ImmichWindowsWallpaper.Tests` | Adaptery Windows: szyfrowanie DPAPI, dekodowanie obrazów (GDI+), konwersja do JPEG (WIC), odczyt i zmiana tapety przez `IDesktopWallpaper`, odcisk sieci i koszt połączenia (Network List Manager, ARP), kompletność tekstów PL/EN | Tylko Windows |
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

## CI (GitHub Actions)

Workflow `.github/workflows/ci.yml` uruchamia się przy każdym pushu i PR:

- **Build and test (Windows):** build i wszystkie testy na `windows-latest`. Wyniki w artefakcie `test-results-windows`.
- **Publish (win-x64 / win-arm64):** publikacja do jednego pliku `.exe` i test dymny (`--smoke-test`). Gotowe pliki są w artefaktach `ImmichWindowsWallpaper-win-x64` i `ImmichWindowsWallpaper-win-arm64` (7 dni).
- **Core tests (Linux):** testy logiki na `ubuntu-latest`. Pilnuje, żeby `.Core` działał bez Windows.
- **Integration (Immich v2.4.1 / v3.4.2):** testy integracyjne na prawdziwym Immich w Dockerze: najstarszej wersji z ostatnich ~12 miesięcy i najnowszej stabilnej. Przy błędzie w logu zadania są logi serwera.

## Ręczne sprawdzenie M3 na Windows (kilka adresów, sieci)

Potrzebny jest laptop z Wi-Fi i telefon z hotspotem. Serwer Immich powinien mieć adres w sieci domowej (np. `http://192.168.1.10:2283`) i drugi, osiągalny z Internetu (domena albo Tailscale).

1. Menu → **Połącz z Immich…**. W domowej sieci dodaj (**Dodaj…**) dwa adresy, najpierw LAN, potem domenę lub Tailscale.
2. Zaznacz adres LAN i kliknij **Dodaj bieżącą sieć**. W kolumnie „Sieć” pojawia się nazwa domowej sieci.
3. Połącz, wybierz albumy, zaznacz lub odznacz **Nie pobieraj nowych zdjęć na połączeniu taryfowym** i kliknij **Zapisz**.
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

Do czasu kreatora (M4) połączenie ustawia się w prostym, tymczasowym oknie.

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
