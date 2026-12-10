# Testy: co i jak

Ten dokument opisuje, jakie testy ma projekt, jak je uruchomić i jak ręcznie sprawdzić aplikację na Windows.

## Rodzaje testów

| Projekt | Co sprawdza | Gdzie działa |
| --- | --- | --- |
| `tests/ImmichWindowsWallpaper.Core.Tests` | Cała logika bez UI: harmonogram z udawanym zegarem, rotacja, bufor, ustawienia, logi, synchronizacja z lokalnym folderem | Windows i Linux |
| `tests/ImmichWindowsWallpaper.Tests` | Adaptery Windows: szyfrowanie DPAPI, dekodowanie obrazów (GDI+), odczyt i zmiana tapety przez `IDesktopWallpaper`, kompletność tekstów PL/EN | Tylko Windows |
| `tests/ImmichWindowsWallpaper.IntegrationTests` (od M2) | Prawdziwy serwer Immich w Dockerze | Linux (CI) |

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

## Ręczne sprawdzenie M1 na Windows

Do czasu klienta Immich (M2) źródłem zdjęć jest lokalny folder.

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
