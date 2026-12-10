# CLAUDE.md – ImmichWindowsWallpaper

## Czym jest projekt

ImmichWindowsWallpaper to aplikacja Windows działająca w zasobniku systemowym (tray). Co zadany czas ustawia tapetę pulpitu ze zdjęć wybranego albumu (lub albumów) Immich. Odpowiednik rozszerzenia „Immich Wallpaper” dla GNOME.

Pełne wymagania z identyfikatorami (CON-x, NET-x, ALB-x, DL-x, CACHE-x, WP-x, OFF-x, DIST-x, UPD-x) są w `docs/REQUIREMENTS.md`. To źródło prawdy: przeczytaj je przed każdym etapem.

## Priorytety (w razie konfliktu wygrywa wyższy)

1. Proste wdrożenie: instalacja bez admina, bez dodatkowych środowisk, kreator w 2 minuty.
2. Niezawodność: tapeta zmienia się zawsze, także offline, po uśpieniu, hibernacji i restarcie. Nigdy pusty pulpit, nigdy zasypywanie błędami.
3. Kompatybilność: Windows 10 22H2 i 11, x64 i ARM64, Immich z ostatnich ~12 miesięcy.
4. Funkcje: tylko to, co służy pokazywaniu zdjęć jako tapety.

## Stos i ustalenia (nie zmieniaj bez pytania)

- C#, .NET 10 (LTS), WinForms. Publikacja self-contained, single-file, x64 + ARM64. Jeśli .NET 10 nie wspiera dobrze Windows 10 22H2, to .NET 8 LTS, po konsultacji.
- Tapeta: `IDesktopWallpaper` (COM), awaryjnie `SystemParametersInfo(SPI_SETDESKWALLPAPER)`. Bez „żywych” tapet (WorkerW).
- Uwierzytelnianie: wyłącznie klucz API z minimalnymi uprawnieniami (`album.read`, `asset.read`, `asset.view`). Logowanie e-mailem i hasłem służy tylko do utworzenia klucza; hasło nie jest zapisywane. Klucz szyfrowany DPAPI.
- Rozpoznawanie sieci BEZ uprawnienia do lokalizacji (od Windows 11 24H2 API WLAN dla SSID go wymaga): profil sieci Windows + MAC bramy domyślnej.
- Bufor w `%LOCALAPPDATA%\ImmichWindowsWallpaper\cache` (nigdy `%TEMP%`), zapis atomowy, indeks odbudowywalny z plików.
- Harmonogram oparty na zapisanym czasie ostatniej zmiany i wstrzykiwanym zegarze (`TimeProvider`), nie na długo działającym timerze.
- Instalator: Inno Setup, per-user, bez UAC. Dystrybucja: GitHub Releases + winget. Podpis: SignPath Foundation (od 1.0). Licencja MIT.
- UI: polski i angielski (zasoby .resx), wybór wg języka systemu.

## Struktura repozytorium (docelowa)

```
src/ImmichWindowsWallpaper/        # WinForms: tray, kreator, ustawienia, powiadomienia
src/ImmichWindowsWallpaper.Core/   # cała logika bez UI: klient Immich, bufor, harmonogram, sieci, ustawienia
tests/ImmichWindowsWallpaper.Core.Tests/
tests/ImmichWindowsWallpaper.Tests/             # adaptery Windows (DPAPI, GDI+, IDesktopWallpaper, PL/EN); tylko Windows
tests/ImmichWindowsWallpaper.IntegrationTests/  # Immich w Dockerze
installer/                         # skrypt Inno Setup
docs/REQUIREMENTS.md
.github/workflows/                 # ci.yml, release.yml
CODE_SIGNING.md, LICENSE, README.md
```

Logika, którą da się przetestować, trafia do `.Core`. Projekt UI ma być cienki.

## Zasady pracy

- Pracuj etapami M0–M8 z `docs/REQUIREMENTS.md` (sekcja „Plan pracy dla Claude Code”). Jeden etap = jedna gałąź i jeden PR.
- Przed kodem każdego etapu pokaż krótki plan i poczekaj na akceptację.
- Na końcu etapu napisz podsumowanie: co zrobione, które wymagania (ID) pokryte, co odbiega od wymagań i dlaczego, co zostało.
- Przywołuj ID wymagań w nazwach testów i opisach commitów (np. `NET-4: wybór adresu po zmianie sieci`).
- Endpointy i pola API Immich sprawdzaj w aktualnej specyfikacji OpenAPI z repozytorium immich-app/immich, nigdy z pamięci. API Immich często się zmienia.
- Minimum zależności NuGet. Każda nowa zależność wymaga uzasadnienia i licencji zgodnej z MIT. Bez pakowania i zaciemniania binarek (fałszywe alarmy antywirusów).
- Nigdy nie loguj kluczy API, haseł ani tokenów. Logi maskują sekrety.
- Zero telemetrii. Jedyne połączenia sieciowe: serwer Immich użytkownika i (wyłączalnie) GitHub Releases.
- Zatrzymaj się i zapytaj przed: zmianą stosu, instalatora lub sposobu podpisu, dodaniem uprawnień klucza API, zmianą domyślnych zachowań opisanych w wymaganiach.

## Testy

- Jednostkowe dla `.Core`, zwłaszcza harmonogram (udawany zegar: uśpienie na wiele dni, restart, zmiana strefy czasu), wybór adresu wg sieci, bufor (atomowość, odbudowa, brak usuwania offline).
- Integracyjne: prawdziwy Immich w Dockerze w GitHub Actions.
- CI musi być zielone przed zakończeniem etapu.

## Polecenia

- Build: `dotnet build -c Release`
- Testy: `dotnet test` (xUnit v3 przez Microsoft.Testing.Platform, ustawione w `global.json`)
- Testy z raportem TRX: `dotnet test -c Release --report-xunit-trx --results-directory TestResults`
- Tylko testy `.Core` (działa też na Linuksie): `dotnet test --project tests/ImmichWindowsWallpaper.Core.Tests`
- Tylko testy adapterów Windows: `dotnet test --project tests/ImmichWindowsWallpaper.Tests` (test zmieniający tapetę wymaga `IWW_TEST_ALLOW_WALLPAPER_CHANGE=1`, test pokazujący powiadomienie Windows `IWW_TEST_ALLOW_NOTIFICATIONS=1`; szczegóły w `docs/TESTING.md`)
- Publikacja: `dotnet publish src/ImmichWindowsWallpaper -c Release -r win-x64` (albo `win-arm64`); self-contained i single-file są ustawione w pliku projektu dla publikacji z RID
- Test dymny opublikowanego pliku: `ImmichWindowsWallpaper.exe --smoke-test` (kod wyjścia 0 = start OK)
- Paczki (exe, instalator Inno Setup, ZIP przenośny) dla jednej architektury, tylko Windows z Inno Setup 6: `./build/Build-Package.ps1 -Rid win-x64 -Version 0.1.0` (wynik w `dist`; Inno Setup instaluje `./build/Install-InnoSetup.ps1`)
- Test instalatora (instalacja, aktualizacja, deinstalacja, wersja przenośna): `./installer/tests/Test-Installer.ps1 -Installer dist/<instalator> -Portable dist/<zip> -ExpectedVersion <wersja>`; na czystym Windows: `./installer/sandbox/Start-SandboxTest.ps1` (Windows Sandbox)
- Polecenia dla instalatora: `ImmichWindowsWallpaper.exe --exit` (zamyka działającą kopię), `--uninstall` (zamyka i przywraca poprzednią tapetę)
- Wydanie: tag `v<wersja>` uruchamia `.github/workflows/release.yml` i tworzy szkic wydania; opis w `docs/RELEASING.md`
- Zrzuty okien (jasny/ciemny, 100%/200%, PL/EN): uruchamiają się z testami adapterów Windows; katalog wyjściowy ze zmiennej `IWW_SCREENSHOTS_DIR` (w CI artefakt `window-screenshots`)
- Testy integracyjne z Immich w Dockerze: `IMMICH_VERSION=v3.4.2 docker compose -f tests/ImmichWindowsWallpaper.IntegrationTests/docker/compose.yml up -d`, potem `IWW_IMMICH_URL=http://localhost:2283 dotnet test --project tests/ImmichWindowsWallpaper.IntegrationTests` (bez zmiennej testy są pomijane)

Uzupełniaj tę sekcję, gdy pojawią się nowe skrypty.
