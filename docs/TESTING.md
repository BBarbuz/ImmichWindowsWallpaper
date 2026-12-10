# Testy: co i jak

Ten dokument opisuje, jakie testy ma projekt, jak je uruchomić i jak ręcznie sprawdzić aplikację na Windows.

## Rodzaje testów

| Projekt | Co sprawdza | Gdzie działa |
| --- | --- | --- |
| `tests/ImmichWindowsWallpaper.Core.Tests` | Cała logika bez UI: harmonogram z udawanym zegarem, rotacja, bufor, ustawienia, logi, synchronizacja, klient Immich na udawanym serwerze (błędy, TOFU, stronicowanie, ponowienia) | Windows i Linux |
| `tests/ImmichWindowsWallpaper.Tests` | Adaptery Windows: szyfrowanie DPAPI, dekodowanie obrazów (GDI+), konwersja do JPEG (WIC), odczyt i zmiana tapety przez `IDesktopWallpaper`, kompletność tekstów PL/EN | Tylko Windows |
| `tests/ImmichWindowsWallpaper.IntegrationTests` | Klient aplikacji na prawdziwym serwerze Immich w Dockerze: logowanie i klucz API, uprawnienia, albumy własne i udostępnione, ulubione, filtrowanie, pobieranie, usuwanie z albumu | Linux z Dockerem (CI); bez serwera testy są pomijane |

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

## Ręczne sprawdzenie M2 na Windows (połączenie z Immich)

Do czasu kreatora (M4) połączenie ustawia się w prostym, tymczasowym oknie.

1. Pobierz plik `.exe` z artefaktów CI (jak w punkcie 1 sekcji M1 poniżej) i uruchom go.
2. Prawy klik na ikonie w zasobniku → **Połącz z Immich…**
3. Wpisz adres serwera (np. `https://photos.example.com` albo `http://192.168.1.10:2283`).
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
| Adres `http://…` | Ostrzeżenie o połączeniu bez szyfrowania przed połączeniem |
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
