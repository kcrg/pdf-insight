# Plan implementacji PDF Insight

## Zakres i stan wyjściowy

[Specyfikacja implementacyjna](PRODUCT_SPEC.md) przewiduje aplikację z angielskim interfejsem, bez kont użytkowników i bez serwerowej bazy danych. React/Vite odpowiada za wybór pliku, stan widoku, prezentację i eksport. ASP.NET Core .NET 11 NativeAOT odbiera oryginalny PDF, rozpoznaje strony i przygotowuje gotowy do wyświetlenia wynik. OpenRouter otrzymuje tekst, a prywatna Ollama otrzymuje obrazy wybranych stron przy włączonym OCR.

W repozytorium jest specyfikacja Markdown. Przywołanego w niej `Brief_Vibe_Coder_PDF_Insight.pdf` nie było w repozytorium podczas przygotowania planu. Przed zamknięciem odbioru MVP porównaj brief ze specyfikacją, gdy będzie dostępny. Funkcjonalne etapy poniżej odnoszą się do identyfikatorów wymagań z sekcji 1 specyfikacji.

## Etap 0 — fundament repozytorium

- [x] Uruchamialny frontend React z TypeScript strict, Vite ze względną bazą, ESLint, Prettier, skrypt Vitest i lockfile npm.
- [x] Uruchamialne Minimal API z NativeAOT, health checkiem i serializacją błędów przez source generation oraz testem NUnit sprawdzającym kształt błędu.
- [x] Konfiguracja kontroli CI, raportu pokrycia NUnit, publikacji Linux NativeAOT z testem startu i wdrożenia GitHub Pages po pushu do `main` lub uruchomieniu ręcznym.
- [x] Próba PdfPig 0.1.16 na .NET SDK 11.0.101. Publikacja `win-x64` bez ostrzeżeń AOT i uruchomienie natywnego programu zwróciły jedną stronę z tekstem `PDF Insight AOT` dla syntetycznego PDF-a. To wynik dla pojedynczej ścieżki ekstrakcji. [PdfPig 0.1.16](https://www.nuget.org/packages/PdfPig/0.1.16)

## Etap 1 — kontrakt API, upload i ekstrakcja tekstu (F-02)

Zdefiniuj odpowiedź sukcesu i wspólny przykład kontraktowy dla DTO, schematu AI i późniejszego Zod. Dodaj `POST /api/analyze` z pojedynczym polem multipart `file`. Waliduj format przez parser, ogranicz rozmiar i liczbę części, liczbę stron, wielkość tekstu, pamięć, równoległość i czas. Rozróżnij PDF uszkodzony, zabezpieczony hasłem i bez tekstu. Zachowuj kolejność i granice stron, a nazwę oraz liczbę stron wyznaczaj na backendzie. Zwracaj wyłącznie `code` w odpowiedziach na błędy aplikacji, w tym 413/429 i nieobsłużone wyjątki.

**Odbiór.** Natywny artefakt `linux-x64` odczytuje syntetyczny wielostronicowy PDF z polskimi znakami i zachowuje kolejność stron. Testy deterministyczne sprawdzają poprawny PDF, plik uszkodzony, zaszyfrowany, pusty i granicę limitu uploadu. Potwierdź zgodność PdfPig przed uzależnieniem kolejnych etapów od wybranej biblioteki.

**Wynik.** Testy NUnit sprawdzają HTTP, właściwy kształt błędów i ekstrakcję przez rzeczywisty Kestrel. Lokalna publikacja `linux-x64` w kontenerze .NET uruchomiła natywne API i odczytała trzy strony z polskimi znakami, w tym pustą stronę pośrodku. Uzgodniony tymczasowy HTTP 200 zawiera metadane i tekst stron. [Docelowy przykład sukcesu](examples/analysis-response.json) jest objęty testem serializacji i służy jako wzorzec etapów 2 i 3.

## Etap 2 — analiza tekstu przez OpenRouter (F-03, F-04)

Połącz ekstrakcję z OpenRouter Chat Completions w trybie JSON (`json_object`). Domyślny router to `openrouter/free`. Przekazuj schemat JSON w wiadomości systemowej i treść PDF w osobnej wiadomości. Akceptuj wyłącznie darmowy router lub wariant `:free`, wymuś cenę zero i wyłącz automatyczny fallback. Ogranicz rozmiary wejścia i wyjścia oraz obsłuż anulowanie i timeout. Limit aplikacji zwraca `rate_limit_exceeded`, a limit lub przeciążenie dostawcy zwraca `ai_provider_busy`. Zweryfikuj pola, typy, wartości null, enum, formaty i liczebność, znormalizuj wynik i dołącz metadane z backendu. Jedna próba naprawcza po niezgodnej odpowiedzi. Etap 4 wykorzystuje limit wejścia modelu jako budżet tekstu na fragment lub syntezę.

**Odbiór.** Rzeczywisty endpoint z deterministycznym zastępnikiem OpenRouter zwraca kompletny wynik dla PDF, wykonuje pojedyncze wywołanie dla typowego przypadku i dopuszcza dokładnie jedną naprawę. Także naprawa zużywa wspólny dla instancji budżet 20 wywołań w przesuwnej minucie i 50 w przesuwnych 24 godzinach. Natywne API ma przejść próbę całej ścieżki z lokalnym zastępnikiem. Udane wywołanie rzeczywistego modelu należy zweryfikować osobno na syntetycznych danych. [Darmowy router OpenRouter](https://openrouter.ai/openrouter/free) · [Limity OpenRouter](https://openrouter.ai/docs/api_reference/limits)

**Próba rzeczywista z pierwotnym modelem Gemma.** OpenRouter zwrócił HTTP 429 dla jednego syntetycznego PDF-a, a backend użył ówczesnego wspólnego kodu `rate_limit_exceeded`. Odczyt licznika konta po próbie wskazywał 50 pozostałych zapytań dziennych. Żądanie nie dostarczyło wyniku Gemmy do weryfikacji.

**Weryfikacja lokalna.** Testy NUnit przeszły na Windows i Linuksie. Publikacja `linux-x64` NativeAOT przeszła próbę HTTP z wielostronicowym PDF-em i deterministycznym zastępnikiem OpenRouter. API zwróciło kompletny wynik zgodny z przykładem kontraktu.

## Etap 3 — kompletna ścieżka użytkownika i odbiór MUST (F-01 do F-07)

Dodaj dostępny wybór pliku klawiaturą i drag & drop, angielskie komunikaty, widoczną informację o przepływie danych, stan ładowania, anulowanie, ponowienie i ochronę przed powielonymi żądaniami oraz spóźnionymi odpowiedziami. Zastosuj monochromatyczną paletę w jasnym i ciemnym motywie. Użyj natywnego Fetch, Zod do kontroli kontraktu i nazwanych importów Tabler Icons. Pokaż wymagane pola, pełny podgląd JSON na żądanie i eksport tego samego wyniku do UTF-8. Uruchamiaj testy Vitest w CI.

**Odbiór.** W kompilacji produkcyjnej serwowanej spod `/pdf-insight/` użytkownik może wgrać przykładowy PDF, odczytać wynik i pobrać kompletny JSON. Sprawdź klawiaturę, focus, widok od 360 px, anulowanie, błędy API i odpowiedzi proxy. Przed publicznym wdrożeniem sprawdź HTTPS, CORS konkretnego originu, zaufane proxy, globalny budżet AI i limit per klient. Zmierz czas od rozpoczęcia analizy do wyniku na reprezentatywnych PDF-ach z warstwą tekstową. Celem dla typowego dokumentu jest poniżej 30 s.

**Weryfikacja lokalna.** Produkcyjny build pod `/pdf-insight/` przeszedł próbę w Edge z natywnym backendem i lokalnym zastępnikiem OpenRouter. Sprawdzono cross-origin, wybór pliku klawiaturą, drag & drop, anulowanie, ponowienie po błędzie, zgodność podglądu z pobranym JSON oraz oba motywy i widok od 360 px. Pomiar rzeczywistej analizy i sprawdzenie publicznego wdrożenia pozostają do wykonania.

## Etap 4 — długie dokumenty i lokalna historia (F-08, F-09)

- **Fragmentacja.** Backend zachowuje pojedyncze wywołanie dla typowych dokumentów. Dłuższy PDF dzieli według stron i akapitów, analizuje kolejno do czterech fragmentów domyślnie i syntezuje jeden końcowy wynik. Kolekcje są scalane deterministycznie, z zachowaniem różnych kontekstów tych samych kwot i dat. Brak któregokolwiek fragmentu albo syntezy kończy całą analizę kontrolowanym błędem.
- **Historia.** Domyślnie włączona i wyłącznie lokalna. Przeglądarka zachowuje do 10 zwalidowanych odpowiedzi JSON w granicach budżetu pamięci. Przywracanie działa bez API. Wyłączenie zatrzymuje nowe zapisy, a „Clear history” usuwa istniejące wpisy osobno. Awaria historii nie blokuje analizy.

**Weryfikacja.** Testy obejmują kolejność i granice fragmentów, scalanie bez utraty kontekstów, brak częściowej odpowiedzi po awarii, limit wywołań i odporność historii na uszkodzone lub niedostępne dane. Pełny przepływ z natywnym API sprawdza syntetyczny PDF, lokalny zastępnik OpenRouter i przeglądarkę.

## Etap 5 — OCR i odbiór końcowy (F-10)

PdfPig kwalifikuje strony do OCR. Poppler rasteruje wybrane strony przez potoki, a prywatna Ollama z modelem `glm-ocr:q8_0` odczytuje tekst. Obowiązują limity obrazu, stron, czasu i współbieżności. Backend składa tekst w kolejności stron i przekazuje go do analizy przez OpenRouter. [Model GLM-OCR](https://ollama.com/library/glm-ocr:q8_0) · [Ollama Vision API](https://docs.ollama.com/capabilities/vision)

**Weryfikacja.** Testy używają rzeczywistego Popplera i lokalnej atrapy Ollamy. Obejmują syntetyczny skan po polsku, dokument mieszany i tekstowy, pustą stronę rastrową, błędy, limit i anulowanie. [README](../README.md) opisuje ustawienia prywatnego połączenia i limity. Weryfikacja wersji Ollamy, jakości odczytu oraz pomiary zimnego i rozgrzanego modelu na docelowym Proxmoxie są odłożone na osobny odbiór.

**Próba lokalna.** Windows x64 NativeAOT przetworzył syntetyczny PDF z rzeczywistym Popplerem i atrapami obu dostawców. Microsoft Edge potwierdził ostrzeżenie, podgląd i pobieranie JSON oraz przywrócenie wyniku offline. Produkcyjny JavaScript ważył 81,69 kB po gzip, a pierwsze wyrenderowanie treści w pojedynczej próbie lokalnej zajęło 1,04 s. [Zrzut syntetycznego wyniku](examples/partial-document.png)

**Regresje po przeglądzie.** Testy obejmują obraz z tekstowym nagłówkiem, zachowanie dostępnego tekstu nad rastrem przy wyłączonym OCR, pominięcie białej strony przy liczeniu limitu oraz odpowiedź z błędnym kodowaniem. Wynik częściowy zachowuje oryginalną numerację stron.

## Decyzje do potwierdzenia przed odpowiednimi etapami

| Temat | Propozycja lub brakujące potwierdzenie | Przed etapem |
| --- | --- | --- |
| Limit `10 MB` | Potwierdzono 10 000 000 bajtów dla pliku. API ma limit body 10 065 536 bajtów i klient ma stosować ten sam limit pliku. Przy wdrożeniu sprawdź konfigurację proxy. | 1 i 3 |
| Limity OpenRouter | Backend stosuje 20 wywołań na minutę i 50 na 24 godziny na instancję. OpenRouter egzekwuje limity konta także po restarcie i przy wielu instancjach backendu. | 2 |
| Hosting API | Potwierdzić host i RID, publiczny adres HTTPS dla Pages oraz połączenie backendu z prywatną Ollamą. CI przyjmuje `linux-x64` jako pierwszy cel. | 3 |
| PDF mieszany przy wyłączonym OCR | HTTP 200 z analizą odczytanych stron i `warnings: ["partial_document"]`. Liczba stron obejmuje pełny PDF. | 5 |

W testach automatycznych zastępuj usługi AI deterministycznie i używaj syntetycznych dokumentów. Zapisuj wyniki prób z rzeczywistymi dostawcami wraz z pomiarami. Uzupełniaj `AI_LOG.md` w trakcie pracy rzeczywistymi promptami i poprawkami. Grupuj zmiany w Conventional Commits.
