# ImmichWindowsWallpaper – wymagania v1

Dec 10, 2026 · @Dagur Lindor

## Cel i zasady

ImmichWindowsWallpaper to mała aplikacja Windows w zasobniku systemowym. Co zadany czas ustawia jako tapetę pulpitu zdjęcie z wybranego albumu Immich, tak jak rozszerzenie Immich Wallpaper w GNOME.

Użytkownik docelowy ma własny serwer Immich, ale nie musi być technikiem. Znajduje projekt przez Google lub czat AI, pobiera z GitHuba, instaluje i po 2 minutach widzi swoje zdjęcia na pulpicie.

Zasady nadrzędne (w razie konfliktu wygrywa wyższa):

1. **Proste wdrożenie:** instalacja bez uprawnień administratora, bez dodatkowych środowisk, bez edycji plików.
2. **Niezawodność:** tapeta zmienia się zawsze, także bez sieci, po uśpieniu, hibernacji i restarcie. Aplikacja nigdy nie zostawia czarnego pulpitu ani nie zasypuje użytkownika błędami.
3. **Kompatybilność:** Windows 10 22H2 i Windows 11 (x64 i ARM64), Immich w wersjach z ostatnich \~12 miesięcy, serwer dostępny przez LAN, Tailscale lub internet.
4. **Funkcje:** tylko to, co służy pokazywaniu zdjęć jako tapety.

## Ustalone decyzje

Forma to aplikacja w zasobniku (wariant B), wydana jako open source na licencji MIT, podpisywana bezpłatnie przez SignPath Foundation.

| Obszar | Decyzja | Uzasadnienie |
| --- | --- | --- |
| Forma | Aplikacja w zasobniku, statyczna tapeta | Zero zależności, nie psuje się po aktualizacjach Windows |
| Język i UI | C#, .NET 10 (LTS), WinForms | Natywny tray i COM, łatwy CI na GitHub Actions |
| Publikacja | Self-contained, jeden plik .exe, x64 + ARM64 | Użytkownik nie instaluje środowiska .NET |
| Ustawianie tapety | `IDesktopWallpaper` (COM), awaryjnie `SystemParametersInfo` | Obsługa wielu monitorów i trybów dopasowania |
| Logowanie | E-mail + hasło tworzy ograniczony klucz API albo klucz wklejony ręcznie | Wygoda dla laików, klucz dla SSO/OAuth |
| Licencja | MIT | Warunek darmowego podpisu SignPath (licencja OSI) |
| Podpis | SignPath Foundation (darmowy dla OSS) | Azure Artifact Signing nie obsługuje osób prywatnych z UE |
| Dystrybucja | GitHub Releases + winget | Znalezienie w Google/AI i instalacja jednym poleceniem |
| Język UI | Polski i angielski, wybór automatyczny wg systemu | Projekt publiczny, autorzy z Polski |

Do weryfikacji przez Claude Code na starcie: czy .NET 10 wspiera Windows 10 22H2 bez problemów. Jeśli nie, cel to .NET 8 LTS.

## Połączenie z Immich i logowanie

Aplikacja uwierzytelnia się wyłącznie kluczem API z minimalnymi uprawnieniami. Hasło użytkownika nigdy nie jest zapisywane.

- **CON-1 Logowanie e-mailem i hasłem:** aplikacja loguje się (`POST /api/auth/login`), tworzy klucz API (`POST /api/api-keys`) o nazwie `ImmichWindowsWallpaper – <nazwa komputera>`, wylogowuje sesję i zapomina hasło.
- **CON-2 Klucz wklejony ręcznie:** dla kont SSO/OAuth i ostrożnych użytkowników. Przycisk „Otwórz stronę kluczy API” otwiera w przeglądarce `<serwer>/user-settings?isOpen=api-keys` (adres do weryfikacji).
- **CON-3 Minimalne uprawnienia klucza:** `album.read`, `asset.read`, `asset.view`. Instrukcja w README wymienia je dla trybu ręcznego. Aplikacja nie wymaga uprawnień do zapisu ani usuwania.
- **CON-4 Walidacja:** po wpisaniu danych aplikacja sprawdza połączenie, wersję serwera i uprawnienia klucza. Komunikat błędu mówi, co poprawić: zły adres, złe hasło, brak uprawnienia, za stara wersja Immich.
- **CON-5 Zgodność wersji:** przy każdym połączeniu aplikacja odczytuje wersję serwera. Minimalna wspierana wersja = pierwsza z kluczami API z uprawnieniami (do ustalenia na podstawie changelogu Immich).
- **CON-6 Certyfikaty:** HTTPS z publicznym certyfikatem działa od razu. Certyfikat self-signed: aplikacja pokazuje odcisk i po akceptacji zapamiętuje go dla tego adresu (TOFU). HTTP dozwolony z ostrzeżeniem, że klucz leci otwartym tekstem.
- **CON-7 Przechowywanie klucza:** zaszyfrowany DPAPI (zakres bieżącego użytkownika), nigdy w logach.
- **CON-8 Jeden serwer, wiele adresów:** klucz API i identyfikatory zdjęć są wspólne dla wszystkich adresów tego samego serwera (patrz następna sekcja).

## Adresy serwera zależne od sieci

Użytkownik podaje kilka adresów tego samego serwera, a aplikacja sama wybiera działający. W domu używa LAN, poza domem Tailscale albo adresu publicznego, bez ciągłego włączania Tailscale.

Przykładowa konfiguracja:

| Kolejność | Nazwa | Adres | Warunek |
| --- | --- | --- | --- |
| 1 | Dom (LAN) | `http://192.168.1.10:2283` | Tylko w sieci „Dom” |
| 2 | Tailscale | `https://immich.tail1234.ts.net` | Zawsze |
| 3 | Publiczny | `https://zdjecia.example.com` | Zawsze |

- **NET-1 Lista adresów:** dowolna liczba adresów z nazwą i kolejnością (przeciąganie). Minimum jeden.
- **NET-2 Warunek sieci (opcjonalny):** adres używany tylko w określonej sieci. Przycisk „Dodaj bieżącą sieć” zapisuje jej odcisk: nazwę profilu sieci Windows i adres MAC bramy domyślnej. Działa dla Wi-Fi i kabla.
- **NET-3 Bez uprawnienia do lokalizacji:** od Windows 11 24H2 odczyt SSID przez API WLAN wymaga zgody na lokalizację ([Microsoft](https://learn.microsoft.com/windows/win32/nativewifi/wi-fi-access-location-changes)). Aplikacja nie może tego wymagać. Rozpoznaje sieć po profilu i bramie, a SSID jest tylko dodatkiem, jeśli dostępny bez zgody.
- **NET-4 Wybór adresu:** po starcie, zmianie sieci, wybudzeniu i błędzie połączenia aplikacja sprawdza adresy pasujące do bieżącej sieci, równolegle, zapytaniem `GET /api/server/ping` (bez klucza) z limitem 3 s. Wygrywa najwyższy w kolejności, który odpowiedział. Wynik jest zapamiętany dla tej sieci, a kolejne starty zaczynają od niego.
- **NET-5 Ochrona klucza:** klucz API jest wysyłany tylko pod adres, który przeszedł ping. Adres HTTP w sieci prywatnej bez warunku sieci dostaje w UI ostrzeżenie i propozycję powiązania z siecią, bo w obcej sieci pod tym IP może być inne urządzenie.
- **NET-6 Tailscale bez integracji:** aplikacja nie steruje Tailscale. Adres Tailscale po prostu nie odpowiada, gdy VPN jest wyłączony, i aplikacja przechodzi dalej.
- **NET-7 Połączenie taryfowe:** opcja „Nie pobieraj nowych zdjęć na połączeniu taryfowym”, domyślnie włączona. Rotacja z bufora działa dalej.
- **NET-8 Widoczność:** podpowiedź ikony w zasobniku pokazuje aktywny adres, np. „Połączono: Dom (LAN)” albo „Offline – zdjęcia z bufora”.

## Albumy, pobieranie i trwały bufor

Bufor na dysku jest źródłem każdej tapety. Serwer tylko go uzupełnia, więc brak sieci, uśpienie ani restart nie przerywają pokazu.

### Albumy

- **ALB-1 Wybór:** jeden lub wiele albumów z listy, włącznie z albumami udostępnionymi użytkownikowi przez innych.
- **ALB-2 Zawartość:** tylko zdjęcia (bez filmów), bez elementów z kosza, ukrytych i zablokowanych. Lista pobierana stronicowo, żeby album z 50 000 zdjęć nie zawieszał aplikacji. Konkretne endpointy Claude Code dobiera wg specyfikacji OpenAPI Immich (np. wyszukiwanie metadanych z filtrem `albumIds`).
- **ALB-3 Synchronizacja:** przy starcie, co 6 h i na żądanie („Odśwież teraz”). Pobierana jest tylko różnica.
- **ALB-4 Usunięte zdjęcia:** zdjęcie usunięte z albumu znika z bufora i rotacji przy najbliższej udanej synchronizacji. Ważne dla prywatności.
- **ALB-5 Zmiana albumu:** stary bufor działa, dopóki nowy nie ma pierwszych zdjęć. Pulpit nigdy nie jest pusty.

### Pobieranie

- **DL-1 Jakość:** „Standardowa” (podgląd serwera, ok. 1440 px) lub „Wysoka” (pełny rozmiar, jeśli serwer go generuje; w przeciwnym razie powrót do podglądu). Domyślnie „Wysoka”, gdy któryś monitor ma szerokość powyżej 2560 px.
- **DL-2 Format:** plik sprawdzany po nagłówku. JPEG/PNG trafia do bufora bez zmian. Inny format (np. WebP) jest konwertowany do JPEG wbudowanym w Windows WIC, bez ciężkich bibliotek. Czego nie da się zdekodować, jest pomijane i logowane.
- **DL-3 Orientacja:** używane są obrazy wygenerowane przez serwer, które mają już poprawny obrót z EXIF.
- **DL-4 Delikatność:** maks. 2 pobrania równolegle, ponawianie z rosnącym odstępem, wstrzymanie na baterii poniżej 20% i na połączeniu taryfowym (NET-7).

### Bufor

- **CACHE-1 Miejsce:** `%LOCALAPPDATA%\ImmichWindowsWallpaper\cache`, nigdy `%TEMP%`, bo ten folder czyszczą Czujnik pamięci i Oczyszczanie dysku.
- **CACHE-2 Rozmiar:** domyślnie do 300 zdjęć lub 1 GB (co pierwsze), ustawiane w UI.
- **CACHE-3 Zapas:** aplikacja stale trzyma co najmniej 30 zdjęć jeszcze niepokazanych w bieżącym cyklu, żeby dłuższa przerwa w sieci nie oznaczała powtarzania kilku zdjęć.
- **CACHE-4 Zapis atomowy:** zdjęcie pobierane do pliku `.part`, sprawdzane (rozmiar, dekodowanie), dopiero potem przemianowane. Indeks bufora (JSON) zapisywany przez plik tymczasowy i podmianę. Uszkodzony indeks jest odbudowywany z plików, a nie kasowany.
- **CACHE-5 Usuwanie:** stare zdjęcia znikają tylko wtedy, gdy na ich miejsce są już nowe. Offline nic nie jest usuwane. Aktualna tapeta nigdy nie jest usuwana.
- **CACHE-6 Trwałość:** bufor, indeks i stan rotacji przetrwają uśpienie, hibernację, restart, nagłe wyłączenie prądu i aktualizację aplikacji. Deinstalator pyta, czy usunąć bufor.

## Zmiana tapety i harmonogram

Harmonogram opiera się na zapisanym czasie ostatniej zmiany, a nie na działającym liczniku. Dzięki temu po uśpieniu, hibernacji i restarcie zachowuje się przewidywalnie.

- **WP-1 Interwał:** od 1 min do 24 h, domyślnie 30 min. Opcje dodatkowe: „Zmień przy uruchomieniu” i „Zmień po odblokowaniu komputera”.
- **WP-2 Termin po przerwie:** po wybudzeniu, odblokowaniu lub restarcie aplikacja sprawdza, czy minął termin. Jeśli tak, zmienia tapetę raz, bez nadrabiania zaległych zmian.
- **WP-3 Szybki start:** po zalogowaniu do Windows aplikacja startuje w mniej niż 2 s i nie czeka na sieć. Bieżąca tapeta zostaje albo jest brana z bufora.
- **WP-4 Kolejność:** losowa bez powtórzeń, dopóki nie pokaże wszystkich zdjęć z bufora. Stan cyklu zapisany na dysku.
- **WP-5 Dopasowanie:** Wypełnij (domyślnie), Dopasuj, Rozciągnij, Wyśrodkuj, Rozciągnij na wszystkie monitory, plus kolor tła wokół zdjęcia.
- **WP-6 Wiele monitorów (MVP):** to samo zdjęcie na wszystkich monitorach albo jedno rozciągnięte. Osobne zdjęcie na każdy monitor jest na roadmapie.
- **WP-7 Zdarzenia systemowe:** obsługa wybudzenia, odblokowania sesji, podłączenia/odłączenia monitora (ponowne ustawienie tapety) i zmiany sieci (NET-4).
- **WP-8 Pauza:** z menu zasobnika na 1 h, do jutra lub do odwołania. Stan pauzy przetrwa restart.
- **WP-9 Konflikty:** aplikacja wykrywa i jasno komunikuje: włączony pokaz slajdów lub Windows Spotlight jako tło, tapetę zablokowaną zasadami (komputery firmowe) oraz Windows bez aktywacji, gdzie zmiana tła bywa zablokowana.
- **WP-10 Poprzednia tapeta:** przy pierwszym uruchomieniu aplikacja zapamiętuje oryginalną tapetę. Opcja „Przywróć poprzednią tapetę” w menu i w deinstalatorze.
- **WP-11 Akcje ręczne:** „Następne zdjęcie”, „Poprzednie zdjęcie”, „Otwórz w Immich” (strona zdjęcia w przeglądarce), „Pomiń to zdjęcie na zawsze” (lokalna lista wykluczeń).

## Tryb offline i powiadomienia

Krótki brak serwera jest normalny i niewidoczny. Użytkownik dostaje powiadomienie dopiero po kilku dniach bez kontaktu albo przy błędzie, który sam się nie naprawi.

| Sytuacja | Reakcja aplikacji |
| --- | --- |
| Brak połączenia < 24 h | Tylko podpowiedź ikony: „Offline – zdjęcia z bufora” |
| Brak połączenia ≥ 24 h | Ikona w zasobniku z szarą kropką, bez powiadomienia |
| Brak połączenia ≥ 7 dni (ustawiane 1–30 dni lub wył.) | Powiadomienie: „Od 7 dni nie mam połączenia z serwerem Immich. Pokazuję 312 zdjęć z bufora.” Przyciski: „Sprawdź ustawienia”, „Nie przypominaj” |
| Klucz API odrzucony (2 razy z rzędu) | Powiadomienie od razu: klucz unieważniony lub bez uprawnień, przycisk „Zaloguj ponownie” |
| Album usunięty lub niedostępny | Powiadomienie od razu z propozycją wyboru innego albumu |
| Niezgodna wersja serwera | Powiadomienie od razu, z informacją o wymaganej wersji aplikacji lub serwera |
| Bufor pusty (pierwsze uruchomienie bez sieci) | Komunikat w kreatorze, tapeta Windows bez zmian |

- **OFF-1 Licznik:** czas ostatniej udanej synchronizacji jest zapisany na dysku, więc restarty nie zerują licznika dni.
- **OFF-2 Bez spamu:** to samo powiadomienie najwyżej raz na 7 dni, a po „Nie przypominaj” dopiero po odzyskaniu i ponownej utracie połączenia.
- **OFF-3 Wyjaśnienie:** kliknięcie powiadomienia otwiera okno diagnostyki: które adresy sprawdzono, wynik każdego, bieżąca sieć, data ostatniej synchronizacji.
- **OFF-4 Forma powiadomień:** natywne powiadomienia Windows (wymagają skrótu w menu Start z identyfikatorem aplikacji, tworzonego przez instalator). Wersja przenośna używa dymku ikony zasobnika.

## Interfejs

Cała aplikacja to ikona w zasobniku, kreator pierwszego uruchomienia i jedno okno ustawień. Nie ma głównego okna.

### Kreator pierwszego uruchomienia

1. Adres serwera (jeden; kolejne można dodać później). Aplikacja od razu sprawdza ping i wersję.
2. Logowanie: e-mail + hasło albo „Mam klucz API”.
3. Wybór albumu lub albumów, z liczbą zdjęć i miniaturą okładki.
4. Interwał i dopasowanie (z sensownymi domyślnymi, można pominąć).
5. Gotowe: aplikacja pobiera pierwsze zdjęcia i ustawia tapetę w ciągu kilku sekund. Kreator podpowiada, gdzie jest ikona w zasobniku.

### Menu ikony w zasobniku

- Następne zdjęcie / Poprzednie zdjęcie
- Otwórz to zdjęcie w Immich
- Pomiń to zdjęcie
- Pauza (1 h / do jutra / do odwołania) albo Wznów
- Odśwież teraz
- Status: aktywny adres, ostatnia synchronizacja, liczba zdjęć w buforze
- Ustawienia…
- Zamknij (z opcją przywrócenia poprzedniej tapety)

Podwójne kliknięcie ikony = następne zdjęcie.

### Okno ustawień (zakładki)

- **Połączenie:** lista adresów z kolejnością i warunkami sieci, „Testuj” przy każdym, konto i wylogowanie.
- **Albumy:** wybór albumów, jakość pobierania, lista pominiętych zdjęć.
- **Wyświetlanie:** interwał, dopasowanie, kolor tła, zmiana przy starcie/odblokowaniu.
- **Zaawansowane:** rozmiar bufora, próg powiadomienia offline, połączenia taryfowe, autostart, język, eksport logów do zgłoszenia błędu.

### Wymagania ogólne UI

- Zmiany zapisywane od razu, bez przycisku „Zastosuj”.
- Ciemny i jasny motyw wg ustawień Windows, poprawne skalowanie High-DPI (100–300%), pełna obsługa klawiaturą.
- Teksty błędów mówią, co zrobić, a nie tylko co się stało.

## Dystrybucja, podpis i aktualizacje

Użytkownik instaluje aplikację jednym poleceniem `winget install ImmichWindowsWallpaper` albo instalatorem z GitHub Releases, bez uprawnień administratora. Każde wydanie buduje i podpisuje GitHub Actions.

### Pliki każdego wydania

- `ImmichWindowsWallpaper-Setup-<wersja>.exe`: instalator dla jednego użytkownika (Inno Setup), x64 i ARM64 w jednym pliku albo dwa osobne.
- `ImmichWindowsWallpaper-<wersja>-portable-<arch>.zip`: wersja przenośna (ustawienia obok pliku .exe).
- `SHA256SUMS.txt` i atestacja pochodzenia buildu z GitHub (artifact attestation).

### Instalator

- **DIST-1** Instalacja do `%LOCALAPPDATA%\Programs\ImmichWindowsWallpaper`, bez UAC.
- **DIST-2** Tworzy skrót w menu Start (z identyfikatorem aplikacji dla powiadomień), autostart przez `HKCU\...\Run` (domyślnie włączony) i wpis w „Aplikacje zainstalowane”.
- **DIST-3** Tryb cichy (`/VERYSILENT`) dla winget i aktualizacji. Instalacja na działającą wersję zamyka ją i uruchamia ponownie.
- **DIST-4** Deinstalator: przywrócenie poprzedniej tapety, pytanie o usunięcie bufora i ustawień.

### Podpis kodu: plan etapowy

1. **Wydania 0.x bez podpisu.** README ma sekcję „Windows pokazuje ostrzeżenie SmartScreen” z instrukcją „Więcej informacji → Uruchom mimo to” i weryfikacją sumy SHA256. Instalacja przez winget omija ostrzeżenie przeglądarki.
2. **Wniosek do SignPath Foundation** po pierwszym wydaniu. [SignPath](https://signpath.org/terms) wymaga m.in. licencji OSI, buildów w pełni automatycznych z publicznego repo, MFA na GitHubie i w SignPath oraz opublikowanej polityki podpisu (`CODE_SIGNING.md`).
3. **Wydania 1.0+ podpisane.** Podpisywane są aplikacja .exe, instalator i deinstalator. Wydawcą w certyfikacie jest „SignPath Foundation”, a README zawiera wymaganą informację o darmowym podpisie.

Alternatywa odrzucona: Azure Artifact Signing (ok. 10 USD/mies.) dla osób prywatnych działa tylko w USA i Kanadzie; w UE wymaga zarejestrowanej organizacji ([Microsoft Q&A](<https://learn.microsoft.com/en-us/answers/questions/5915697/can-an-irish-sole-trader-(non-incorporated)-qualif>)).

### Aktualizacje

- **UPD-1** Aplikacja raz dziennie sprawdza GitHub Releases (wyłączalne). Nowa wersja = dyskretne powiadomienie „Zainstaluj”, które pobiera instalator, sprawdza podpis/sumę i instaluje w trybie cichym.
- **UPD-2** Manifest winget aktualizowany automatycznie przez GitHub Action przy każdym wydaniu.
- **UPD-3** Ustawienia i bufor przetrwają aktualizację. Migracje formatu ustawień są wersjonowane.

### Znajdowalność (Google i czaty AI)

- README po angielsku, pierwsze zdanie mówi wprost: „Set your Windows desktop wallpaper from an Immich album”. Sekcja Install na samej górze (winget + link do instalatora), potem zrzut ekranu lub GIF.
- Sekcje: minimalne uprawnienia klucza API, LAN/Tailscale/publiczny adres, tryb offline, SmartScreen, FAQ, rozwiązywanie problemów.
- Tematy repozytorium: `immich`, `wallpaper`, `windows`, `desktop-background`, `system-tray`, `self-hosted`.
- Zgłoszenie do listy awesome-immich i do strony projektów społeczności Immich.
- Dopisek „Not affiliated with the Immich project” oraz sprawdzenie zasad używania nazwy Immich przed 1.0.

## Wymagania niefunkcjonalne

Aplikacja ma być niewidoczna w zużyciu zasobów i przewidywalna przy błędach.

| Obszar | Wymaganie |
| --- | --- |
| Pamięć | Poniżej 60 MB RAM w spoczynku |
| CPU | Praktycznie 0% między zmianami; tylko timery i zdarzenia systemowe, bez pętli odpytujących |
| Start | Ikona i tapeta z bufora w mniej niż 2 s od uruchomienia |
| Jedna instancja | Druga kopia nie startuje, tylko otwiera ustawienia pierwszej |
| Prywatność | Zero telemetrii. Jedyne połączenia: serwer Immich użytkownika i (wyłączalnie) GitHub Releases |
| Sekrety | Klucz API zaszyfrowany DPAPI; logi i eksport diagnostyki maskują klucze, hasła i tokeny |
| Logi | Pliki rotowane w `%LOCALAPPDATA%\ImmichWindowsWallpaper\logs`, maks. 7 dni i 5 MB |
| Odporność | Nieobsłużony wyjątek jest logowany, a aplikacja wraca do pracy; uszkodzony plik ustawień jest kopiowany jako `.bak` i zastępowany domyślnymi z komunikatem |
| Kompatybilność | Windows 10 22H2, Windows 11 23H2 i nowsze; x64 i ARM64; DPI 100–300%; 1–4 monitory |
| Antywirusy | Bez pakowania i zaciemniania kodu. Każdy build przed wydaniem sprawdzany w VirusTotal; fałszywe alarmy zgłaszane do Microsoft Defender |

### Testy

- **Jednostkowe:** harmonogram (z udawanym zegarem: uśpienie 3 dni, restart, zmiana strefy czasu), wybór adresu wg sieci, bufor (zapis atomowy, odbudowa indeksu, usuwanie offline), parsowanie odpowiedzi API.
- **Integracyjne w CI:** prawdziwy serwer Immich w Dockerze na GitHub Actions z albumem testowym (logowanie, tworzenie klucza, synchronizacja, usunięcie zdjęcia z albumu).
- **Ręczna lista kontrolna przed wydaniem:** czysta instalacja na Windows 10 i 11 (maszyna wirtualna lub Windows Sandbox), uśpienie i hibernacja, przełączenie LAN → hotspot z telefonu, odłączenie monitora, aktualizacja z poprzedniej wersji, deinstalacja.

## Poza MVP

Poniższe funkcje nie blokują wydania 1.0 i wchodzą w kolejnych wersjach, jeśli będzie zapotrzebowanie.

| Funkcja | Wersja | Uwagi |
| --- | --- | --- |
| Osobne zdjęcie na każdym monitorze, dopasowanie orientacji (pionowe na pionowy) | 1.1 | `IDesktopWallpaper` to umożliwia |
| Lokalizacja i data zdjęcia w powiadomieniu lub podpowiedzi, link do mapy | 1.1 | Jak w wersji GNOME |
| Inne źródła: ulubione, osoby, „Wspomnienia” (ten dzień w poprzednich latach), tagi | 1.2 | Wymaga dodatkowych uprawnień klucza |
| Skrót klawiszowy „Następne zdjęcie” | 1.2 |  |
| Tryb synchronizacji folderu dla pokazu slajdów Windows (płynne przejścia) | 1.3 | Wariant D z wcześniejszej analizy |
| Ekran blokady | Do oceny | API wymaga pakietu MSIX |
| Kilka serwerów lub kont Immich naraz | Do oceny |  |
| Pakiet MSIX / Microsoft Store | Do oceny | Alternatywny kanał z wbudowanym podpisem Store |

## Plan pracy dla Claude Code

Pracę dzielimy na 9 etapów. Każdy kończy się działającym buildem i zielonymi testami w CI. Kolejność celowo zaczyna od działania offline, bo to rdzeń niezawodności.

1. **M0 Szkielet repo:** solution z projektami `ImmichWindowsWallpaper` (WinForms, UI i zasobnik), `ImmichWindowsWallpaper.Core` (cała logika, bez UI, testowalna), `*.Tests`. Plus LICENSE (MIT), README (szkic), `CODE_SIGNING.md`, workflow CI (build + testy na `windows-latest`). Weryfikacja wsparcia .NET 10 dla Windows 10 22H2. *Gotowe, gdy:* CI zielone.
2. **M1 Rdzeń offline:** ustawienia (JSON + DPAPI), bufor (CACHE-1–6), harmonogram z wstrzykiwanym zegarem (WP-1–4, WP-8), ustawianie tapety (WP-5, WP-6), ikona z „Następne zdjęcie”, źródło zdjęć = lokalny folder testowy. *Gotowe, gdy:* tapety zmieniają się po uśpieniu i restarcie, testy harmonogramu przechodzą.
3. **M2 Klient Immich:** typowany klient tylko dla potrzebnych endpointów, na podstawie oficjalnej specyfikacji OpenAPI z repozytorium immich-app/immich. Logowanie → klucz API (CON-1–7), lista albumów, synchronizacja różnicowa (ALB-1–5), pobieranie (DL-1–4). Test integracyjny z Immich w Dockerze. *Gotowe, gdy:* test integracyjny przechodzi w CI.
4. **M3 Sieci:** lista adresów, odcisk sieci bez uprawnienia do lokalizacji, wybór adresu i reakcja na zmianę sieci (NET-1–8). *Gotowe, gdy:* przełączenie Wi-Fi dom → hotspot zmienia adres w mniej niż 10 s.
5. **M4 Interfejs:** kreator, okno ustawień, menu zasobnika, diagnostyka, PL/EN. *Gotowe, gdy:* nowy użytkownik przechodzi od instalacji do tapety w 2 minuty.
6. **M5 Offline i aktualizacje:** stany i powiadomienia (OFF-1–4), konflikty (WP-9), sprawdzanie aktualizacji (UPD-1). *Gotowe, gdy:* scenariusze z tabeli offline są przetestowane z udawanym zegarem.
7. **M6 Pakowanie:** instalator Inno Setup (DIST-1–4), ZIP przenośny, workflow wydania uruchamiany tagiem `v*` z sumami SHA256 i atestacją. Wydanie 0.1.0 bez podpisu. *Gotowe, gdy:* czysta instalacja i deinstalacja przechodzą na Windows 10 i 11 w Sandbox.
8. **M7 Publikacja:** README końcowe, manifest winget z automatyczną aktualizacją (UPD-2), wniosek do SignPath Foundation, zgłoszenie do awesome-immich. *Gotowe, gdy:* `winget install` działa.
9. **M8 Wydanie 1.0:** podpisane wydanie przez SignPath, pełna lista kontrolna przed wydaniem. *Gotowe, gdy:* instalator nie pokazuje „Nieznany wydawca”.

### Zasady pracy dla Claude Code

- Ten dokument jest źródłem wymagań. Identyfikatory (np. NET-4) przywoływać w commitach i testach.
- Jeden etap = osobna gałąź i PR. Na końcu etapu krótkie podsumowanie: co zrobione, co odbiega od wymagań i dlaczego.
- Przed decyzją zmieniającą wymagania (np. inny stos, inny instalator) zatrzymać się i zapytać.
- Endpointy i pola API Immich zawsze sprawdzać w aktualnej specyfikacji OpenAPI, nie z pamięci.
- Minimum zależności NuGet; każda nowa zależność z uzasadnieniem i licencją zgodną z MIT.

### Prompt startowy (wklej do Claude Code w pustym repo)

```text
Budujemy ImmichWindowsWallpaper: aplikację Windows w zasobniku, która ustawia tapetę pulpitu ze zdjęć wybranego albumu Immich. Wymagania są w docs/REQUIREMENTS.md, zasady pracy w CLAUDE.md. Przeczytaj oba pliki w całości.

Zacznij od etapu M0: zaproponuj strukturę solution i workflow CI, sprawdź wsparcie .NET 10 dla Windows 10 22H2 i pokaż plan, zanim zaczniesz pisać kod. Po mojej akceptacji zrób M0 na osobnej gałęzi.
```

## Źródła

- [Immich Wallpaper dla GNOME (wzorzec funkcji)](https://github.com/nokichan/immich-gnome-wallpaper)
- [Microsoft: zmiany dostępu do Wi-Fi a lokalizacja (Windows 11 24H2)](https://learn.microsoft.com/windows/win32/nativewifi/wi-fi-access-location-changes)
- [SignPath Foundation: warunki dla projektów open source](https://signpath.org/terms)
- [Microsoft Q&A: Artifact Signing a osoby prywatne poza USA/Kanadą](<https://learn.microsoft.com/en-us/answers/questions/5915697/can-an-irish-sole-trader-(non-incorporated)-qualif>)
- [Uprawnienia kluczy API Immich (przykład pymmich)](https://malemburg.github.io/pymmich/api-permissions/)
- [WallpaperSlideshow: brak API dla przejść tapety](https://lesferch.github.io/WallpaperSlideshow)
