# PDF Insight

PDF Insight to aplikacja webowa do analizy PDF z angielskim interfejsem i jasnym oraz ciemnym motywem. Po przesłaniu dokumentu backend odczytuje tekst, analizuje go w OpenRouter i zwraca podsumowanie oraz dane do eksportu jako JSON. Treść analizy zachowuje język dokumentu. Zeskanowane strony może odczytać prywatna Ollama.

[Specyfikacja produktu](docs/PRODUCT_SPEC.md) · [Plan implementacji](docs/IMPLEMENTATION_PLAN.md) · [Dziennik użycia AI](AI_LOG.md)

## Stan projektu

Frontend React/TypeScript/Vite w `src/frontend` obsługuje wybór i przeciąganie PDF, anulowanie, ponowienie, eksport JSON i historię lokalną. Backend ASP.NET Core .NET 11 NativeAOT w `src/backend` udostępnia `GET /health` (HTTP 204) i `POST /api/analyze`, w tym analizę długich PDF-ów i opcjonalny OCR.

## Uruchomienie lokalne

Użyj SDK .NET z [global.json](global.json) oraz Node.js 24 LTS z [.nvmrc](.nvmrc). Do publikacji NativeAOT potrzebny jest kompilator natywny dla bieżącego systemu. [Wymagania narzędziowe NativeAOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/#prerequisites)

W pierwszym terminalu ustaw `Ai__ApiKey` z kluczem OpenRouter w środowisku backendu. W PowerShell możesz wprowadzić go z maskowaniem, a następnie uruchomić API z katalogu głównego.

```powershell
$secret = Read-Host "Klucz OpenRouter" -AsSecureString
$env:Ai__ApiKey = [System.Net.NetworkCredential]::new("", $secret).Password
dotnet run --project src/backend/Pdf.Insight.Api -- --urls http://localhost:5080
```

W drugim terminalu uruchom frontend.

```sh
cd src/frontend
npm ci
npm run dev
```

Domyślne adresy to [frontend](http://localhost:5173) i [health check](http://localhost:5080/health). Lokalnie pozostaw `VITE_API_URL` puste. Vite przekazuje żądania `/api` do backendu na porcie 5080. [Plik przykładowej konfiguracji frontendu](src/frontend/.env.example)

## Analiza PDF

Prześlij PDF jako jedyną część `file` w żądaniu `multipart/form-data`. W Windows PowerShell użyj `curl.exe`.

```sh
curl -F "file=@src/backend/Pdf.Insight.Tests/Fixtures/ordered-text.pdf" http://localhost:5080/api/analyze
```

HTTP 200 zwraca zwalidowane dane analizy z `Cache-Control: no-store`. Backend wysyła do OpenRouter tekst z granicami stron i instrukcję ze schematem JSON w trybie `json_object`. Domyślny router `openrouter/free` wybiera spośród darmowych modeli. Przy niezgodności wyniku ze schematem backend podejmuje jedną próbę naprawczą. [Przykład odpowiedzi](docs/examples/analysis-response.json) · [Darmowy router OpenRouter](https://openrouter.ai/openrouter/free)

Błędy zawierają wyłącznie pole `code`, np. `{"code":"pdf_password_required"}`. Plik może mieć maks. 10 000 000 bajtów. Limit całego żądania wynosi 10 065 536 bajtów.

| Zmienna środowiskowa | Domyślnie | Znaczenie |
| --- | ---: | --- |
| `Ai__ApiKey` | wymagany | Klucz OpenRouter wyłącznie w konfiguracji backendu |
| `Ai__BaseUrl` | `https://openrouter.ai/api/v1/` | Adres OpenRouter Chat Completions, z HTTPS poza lokalnym zastępnikiem |
| `Ai__Model` | `openrouter/free` | Oficjalny darmowy router albo konkretny model z końcówką `:free` |
| `Ai__TimeoutSeconds` | 25 | Limit czasu pojedynczego wywołania OpenRouter |
| `Ai__MaxInputCharacters` | 60 000 | Budżet wejścia pojedynczego wywołania w jednostkach UTF-16, także dla fragmentu lub syntezy |
| `Ai__MaxChunks` | 4 | Maksymalna liczba fragmentów na dokument, w zakresie 1–9 |
| `Ai__MaxCompletionTokens` | 8192 | Wspólny limit tokenów rozumowania i odpowiedzi JSON |
| `Extraction__MaxPages` | 100 | Limit stron PDF |
| `Extraction__MaxTextCharacters` | 1 000 000 | Łączny limit jednostek UTF-16 w tekście |
| `Extraction__MaxConcurrentRequests` | 2 | Limit trwających żądań analizy na instancję, z HTTP 429 po jego zajęciu |
| `Extraction__MaxConcurrentRequestsPerClient` | 1 | Limit trwających analiz dla jednego adresu IP |
| `Extraction__TrustedProxy` | brak | Dokładny adres IP reverse proxy, od którego backend przyjmie jeden adres klienta z `X-Forwarded-For` |
| `Extraction__RequestTimeoutSeconds` | 30 | Budżet czasu żądania, łącznie z uploadem |
| `Cors__AllowedOrigin` | brak | Dokładny origin frontendu dla wywołań cross-origin |

Limit aplikacji to 20 wywołań OpenRouter w przesuwnej minucie i 50 w przesuwnych 24 godzinach na instancję. Jeden adres IP może wykorzystać do 15 wywołań na minutę i 35 na 24 godziny. Fragmenty dokumentu, synteza i próby naprawcze zużywają oba budżety. Domyślnie backend używa adresu połączenia. Za reverse proxy skonfiguruj jego dokładny adres w `Extraction__TrustedProxy` i przekazuj adres klienta w `X-Forwarded-For`. Klienci współdzielący adres IP korzystają ze wspólnego limitu. OpenRouter egzekwuje limity konta poza procesem aplikacji. Backend wymusza cenę zero za tekst i wywołanie oraz wyłącza fallback. [Limity OpenRouter](https://openrouter.ai/docs/api_reference/limits) · [Konfiguracja reverse proxy](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-11.0)

Własne limity aplikacji zwracają HTTP 429 i kod `rate_limit_exceeded`. Gdy OpenRouter zwróci 429 lub 529, API zwraca HTTP 503 z kodem `ai_provider_busy`. Frontend pokazuje osobny komunikat o zajętości dostawcy. [Błędy OpenRouter](https://learn.openrouter.ai/courses/first-request/when-a-request-fails)

Model określa tryb rozumowania. W `z-ai/glm-5.3:free` rozumowanie jest zawsze aktywne i zużywa część budżetu `Ai__MaxCompletionTokens`. Dla dłuższych analiz modelami rozumującymi uwzględnij też `Ai__TimeoutSeconds` na pojedyncze wywołanie oraz `Extraction__RequestTimeoutSeconds` na całe żądanie. [GLM 5.3 w OpenRouter](https://openrouter.ai/z-ai/glm-5.3%3Afree) · [Budżet tokenów rozumowania](https://openrouter.ai/docs/guides/best-practices/reasoning-tokens)

Ostrzeżenia klienta OpenRouter obejmują status HTTP, model, identyfikator generacji lub śladu oraz wybrane metadane dostawcy (`provider_name`, `error_type`, `limit_source`, liczbowy kod błędu). Treść dokumentu, klucz API i surowy komunikat dostawcy są pomijane.

Anulowanie działa podczas uploadu, ekstrakcji, rasteryzacji, żądania OCR i wywołania OpenRouter. PdfPig działa w procesie potomnym uruchamianym z tego samego pliku programu. Backend zatrzymuje proces przy anulowaniu lub przekroczeniu budżetu żądania. PDF i odczytany tekst przechodzą przez potoki.

### OCR skanów

Zainstaluj Popplera na hoście backendu. Na Debianie lub Ubuntu użyj pakietu `poppler-utils`. Umieść `pdftoppm` w `PATH` albo ustaw pełną ścieżkę w `Ocr__RasterizerPath`. Na prywatnym hoście Ollamy przygotuj model poleceniem `ollama pull glm-ocr:q8_0` i ustaw `OLLAMA_NO_CLOUD=1` w środowisku usługi Ollama. [Poppler](https://manpages.debian.org/trixie/poppler-utils/pdftoppm.1.en.html) · [GLM-OCR](https://ollama.com/library/glm-ocr:q8_0) · [Tryb lokalny Ollamy](https://docs.ollama.com/faq#how-do-i-disable-ollamas-cloud-features)

Backend na tym samym hoście może użyć ustawień poniżej. Dla Ollamy pod jawnie podanym prywatnym adresem IP, np. `http://192.168.2.125:11434/`, domyślna polityka dopuszcza HTTP. Używaj takiego połączenia w zaufanej sieci lub szyfrowanym tunelu. Dla nazwy hosta poza loopbackiem wymagane jest HTTPS lub jawne `Ocr__AllowPrivateHttp=true`. Backend sprawdza adres docelowy także po rozwiązaniu nazwy DNS.

```powershell
$env:Ocr__Enabled = "true"
$env:Ocr__BaseUrl = "http://127.0.0.1:11434/"
```

| Zmienna środowiskowa | Domyślnie | Znaczenie |
| --- | ---: | --- |
| `Ocr__Enabled` | `false` | Włącza OCR po stronie backendu |
| `Ocr__BaseUrl` | `http://127.0.0.1:11434/` | Adres prywatnej Ollamy. Backend akceptuje także adresy zakończone `/api`, `/api/tags` lub `/api/chat` |
| `Ocr__AllowPrivateHttp` | automatycznie dla prywatnego IP | `true` dopuszcza także nazwę hosta rozwiązywaną na prywatny adres. `false` dopuszcza HTTP wyłącznie na loopbackie |
| `Ocr__Model` | `glm-ocr:q8_0` | Lokalny model do rozpoznawania tekstu |
| `Ocr__KeepAlive` | `10m` | Czas pozostawienia modelu w pamięci |
| `Ocr__RasterizerPath` | `pdftoppm` | Nazwa lub ścieżka do programu Poppler |
| `Ocr__Dpi` | 180 | Docelowa rozdzielczość rasteryzacji |
| `Ocr__MaxImageSide` | 2048 | Limit długości boku obrazu w pikselach |
| `Ocr__MaxImageBytes` | 8 388 608 | Limit bajtów pojedynczego PNG |
| `Ocr__MaxPages` | 4 | Limit niepustych stron przekazywanych do Ollamy na dokument |
| `Ocr__MaxConcurrentRequests` | 1 | Limit równoległych analiz z OCR na instancję |
| `Ocr__PageTimeoutSeconds` | 20 | Wspólny budżet Popplera i Ollamy na stronę |
| `Ocr__MaxOutputTokens` | 4096 | Limit tokenów OCR na stronę |

Ollama otrzymuje po jednym obrazie strony z nieużyteczną warstwą tekstową. Poppler przesyła obrazy przez potoki. Backend zachowuje numerację stron i wysyła do OpenRouter wyłącznie scalony tekst. Kwalifikacja do OCR uwzględnia położenie tekstu i obszar strony pokryty przez wszystkie osadzone obrazy. Nakładające się obszary są liczone raz, a całkowicie białe obrazy są pomijane przed wysłaniem do Ollamy. Gdy liczba stron podejrzanych o skan początkowo przekracza limit, backend sprawdza ich obrazy przed pierwszym wywołaniem Ollamy i ponownie rasteruje niepuste strony dopuszczone do OCR. Grafikę wektorową pozbawioną tekstu może pominąć. Czas odczytu i jakość na docelowym sprzęcie czekają na pomiar, a globalny limit czasu obejmuje także OCR i późniejszą analizę.

Przy wyłączonym OCR mieszany PDF zwraca analizę odczytanego tekstu, w tym dostępnej warstwy tekstowej na stronach ze skanem, z `warnings: ["partial_document"]`. `document.pages` nadal zawiera całkowitą liczbę stron PDF. Ostrzeżenie jest widoczne w aplikacji, w historii i w eksporcie JSON. Całkowity brak tekstu zwraca `pdf_no_text`. Awaria włączonego OCR zwraca kod błędu dla całej analizy.

![Wynik analizy syntetycznego PDF z ostrzeżeniem o pominiętych stronach](docs/examples/partial-document.png)

### Długie dokumenty

Dokument mieszczący się w limicie wejścia jest analizowany w jednym wywołaniu. Dłuższy PDF jest dzielony po stronie API, z zachowaniem kolejności i numerów stron. Backend analizuje fragmenty kolejno i wykonuje jedno dodatkowe wywołanie syntezy. Identyczne kwoty i daty z tym samym kontekstem są deduplikowane. Różne konteksty pozostają w wyniku.

Wszystkie wywołania, w tym synteza i ewentualne naprawy, zużywają ten sam budżet OpenRouter. `Extraction__RequestTimeoutSeconds` obejmuje upload, ekstrakcję i całą analizę. Przekroczenie budżetu lub błąd fragmentu kończy analizę kodem błędu.

### Lokalna historia

Przycisk **History** otwiera do 10 ostatnich wyników z tej przeglądarki. Historia jest domyślnie włączona. Przechowuje zwalidowane JSON-y i daty zapisu w `localStorage`, do 1 000 000 jednostek UTF-16 na listę. Przywrócenie wyniku działa także offline. [Pamięć lokalna przeglądarki](https://developer.mozilla.org/en-US/docs/Web/API/Window/localStorage)

Wyłącz **Save new analyses**, aby zatrzymać kolejne zapisy. **Clear history** usuwa zapisane wyniki niezależnie od ustawienia. Zmiany w różnych kartach są wykonywane kolejno za pomocą Web Locks lub transakcji IndexedDB. Dane wyników pozostają w `localStorage`. Jeśli obie metody koordynacji są niedostępne, zapisane wyniki można odczytać, a operacje zmieniające historię wymagają dostępnej blokady. PDF-y i surowy tekst nie są zapisywane w historii.

## Weryfikacja

Polecenia dla backendu uruchamiaj w katalogu głównym. Testy OCR wymagają `pdftoppm` w `PATH`. Alternatywnie ustaw `PDF_INSIGHT_PDFTOPPM` na pełną ścieżkę instalacji Popplera.

```sh
dotnet test src/backend/Pdf.Insight.Api/Pdf.Insight.Api.slnx -c Release --collect "XPlat Code Coverage"
dotnet publish src/backend/Pdf.Insight.Api/Pdf.Insight.Api.csproj -c Release -o artifacts/api
```

Polecenia dla frontendu uruchamiaj w `src/frontend`. Build obejmuje sprawdzenie typów, a Vitest sprawdza kontrakt odpowiedzi, obsługę błędów, limit pliku i integralność eksportu.

```sh
npm run lint
npm run format:check
npm test
npm run build
```

[CI](.github/workflows/ci.yml) uruchamia kontrole i testy frontendu, testy NUnit z raportem pokrycia oraz publikację Linux x64 NativeAOT. Próby OCR wykorzystują rzeczywisty Poppler, syntetyczne PDF-y i lokalne atrapy HTTP Ollamy oraz OpenRouter.

## Publikacja backendu Linux x64 z ReadyToRun

Aby zbudować pojedynczy plik self-contained z ReadyToRun, uruchom polecenie z katalogu głównego. Plik zawiera środowisko .NET. Włączenie OCR wymaga dostępnego programu `pdftoppm`. [Publikowanie pojedynczego pliku .NET](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/)

```sh
dotnet publish src/backend/Pdf.Insight.Api/Pdf.Insight.Api.csproj -c Release -r linux-x64 --self-contained true -p:PublishAot=false -p:PublishReadyToRun=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:StaticWebAssetsEnabled=false -p:DebugType=None -o artifacts/linux-x64-r2r
```

## GitHub Pages

Produkcyjny frontend jest budowany pod `/pdf-insight/`. Workflow ustawia `VITE_API_URL=https://api.pdf.tryniecki.eu`. Po stronie backendu ustaw `Cors__AllowedOrigin=https://kcrg.github.io`. [Strona produkcyjna](https://kcrg.github.io/pdf-insight/) · [Dokumentacja CORS w ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/security/cors)

W ustawieniach repozytorium wybierz **Settings → Pages → Source → GitHub Actions**. [Workflow wdrożenia](.github/workflows/pages.yml) wykonuje lint, testy i produkcyjny build po każdym pushu do `main`, a następnie publikuje zawartość `dist` jako artefakt Pages. Ręczne wdrożenie z `main` jest dostępne w **Actions → Deploy frontend to GitHub Pages → Run workflow**. [Konfiguracja źródła GitHub Pages](https://docs.github.com/en/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site)
