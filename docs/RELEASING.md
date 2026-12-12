# Wydanie nowej wersji

Wydania buduje GitHub Actions (`.github/workflows/release.yml`) z tagu `v<wersja>`. Nic nie jest budowane ani podpisywane lokalnie.

## Kroki

1. Upewnij się, że na `master` CI jest zielone i że zmiany do wydania są scalone.
2. Utwórz tag w formacie SemVer z literą `v` i wypchnij go (szkic wydania utworzony ręcznie na stronie Releases nie tworzy tagu, więc nie uruchomi workflow):

   ```bash
   git checkout master
   git pull
   git tag v0.1.0
   git push origin v0.1.0
   ```

3. Workflow **Release** (zakładka Actions) w kilkanaście minut:
   - uruchamia testy,
   - buduje `.exe` x64 i ARM64 z wersją z tagu,
   - buduje instalatory `ImmichWindowsWallpaper-Setup-<wersja>-x64.exe` i `-arm64.exe` oraz ZIP-y przenośne,
   - testuje instalator x64 (instalacja, aktualizacja, deinstalacja, wersja przenośna),
   - liczy `SHA256SUMS.txt` i dodaje atestację pochodzenia (`gh attestation verify`),
   - tworzy **szkic** wydania z automatycznymi notatkami.
4. Otwórz **Releases**, sprawdź szkic (pliki, notatki; możesz dopisać zmiany po polsku/angielsku) i kliknij **Publish release**.

Dopiero opublikowane wydanie widzą użytkownicy i sprawdzanie aktualizacji w aplikacji (UPD-1).

## Wersje próbne

Tag z przyrostkiem, np. `v0.2.0-beta.1`, tworzy wydanie oznaczone jako „pre-release”. Aplikacja nie proponuje takich wersji jako aktualizacji (UPD-1 pomija pre-release), więc można je dać do sprawdzenia wybranym osobom.

## Gdy coś pójdzie nie tak

- Workflow się nie powiódł: popraw błąd na `master`, usuń tag (`git push origin :refs/tags/v0.1.0` i `git tag -d v0.1.0`) i utwórz go ponownie.
- Szkic jest zły: usuń szkic na stronie Releases (tag zostaje) i uruchom workflow ponownie przez usunięcie i ponowne wypchnięcie tagu.
- Opublikowanego wydania nie zmieniaj: wydaj kolejną wersję (np. `v0.1.1`).

## Podpis

Wydania 0.x nie są podpisane (README, sekcja SmartScreen). Od 1.0 pliki podpisuje SignPath Foundation (M7–M8, `CODE_SIGNING.md`).
