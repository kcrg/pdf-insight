# PDF Insight — specyfikacja implementacyjna

Zaimplementuj aplikację zgodną z poniższą specyfikacją i wymaganiami funkcjonalnymi `Brief_Vibe_Coder_PDF_Insight.pdf`. Priorytety: poprawność danych, bezpieczeństwo, wydajność i prostota kodu.

Kod ma być zrozumiały dla doświadczonego programisty .NET/mobile, który zna C# i architekturę aplikacji klienckich, ale nie musi być specjalistą od Reacta. Nie wprowadzaj abstrakcji ani zależności bez rzeczywistej potrzeby.

**Zasada nadrzędna: backend jest dla frontendu, nie frontend dla backendu.** Projektuj API pod potrzeby interfejsu. Backend odpowiada za całą istotną logikę biznesową, ekstrakcję PDF, analizę AI, walidację, agregowanie, normalizację i przygotowanie kompletnego wyniku gotowego do wyświetlenia. Frontend ma być możliwie cienkim klientem: wybiera plik, wysyła żądanie, sprawdza kontrakt odpowiedzi, zarządza stanem widoku, prezentuje dane, obsługuje lokalizację komunikatów i eksportuje gotowy JSON. Nie przenoś na frontend obliczeń ani transformacji tylko dlatego, że ułatwiają implementację backendu.

## 1. Produkt i zakres

PDF Insight to jednostronicowa aplikacja webowa z angielskim interfejsem, która odczytuje dokument PDF, analizuje jego treść przy pomocy AI i prezentuje podsumowanie oraz uporządkowane dane JSON. Opisy wyniku zachowują język dokumentu. Obsługiwane dokumenty obejmują faktury, umowy, oferty, raporty i inne dokumenty z warstwą tekstową lub zeskanowane do PDF.

| ID | Priorytet | Wymaganie |
| --- | --- | --- |
| F-01 | MUST | Wybór pliku i drag & drop; wyłącznie PDF do 10 MB. |
| F-02 | MUST | Ekstrakcja tekstu i metadanych dokumentu. |
| F-03 | MUST | Podsumowanie 3–5 zdań w języku dokumentu, bez zmyślonych informacji. |
| F-04 | MUST | Zwalidowane dane zgodne ze schematem z sekcji 4. |
| F-05 | MUST | Czytelny widok wyniku, podgląd pełnego JSON i pobranie pliku `.json`. |
| F-06 | MUST | Stan pusty, ładowanie i błąd z możliwością ponowienia. |
| F-07 | MUST | Frontend zgodny z hostingiem statycznym GitHub Pages. |
| F-08 | SHOULD | Fragmentacja długich dokumentów i scalanie wyników. |
| F-09 | SHOULD | Lokalna historia ostatnich analiz. |
| F-10 | COULD w briefie; implementujemy | OCR poprzez lokalną Ollamę dla skanów i stron bez użytecznej warstwy tekstowej. |

Zakończenie typowej analizy powinno następować w mniej niż 30 sekund od rozpoczęcia do wyświetlenia zwalidowanych danych. Obsługa nie może wymagać żadnych instrukcji ani konta użytkownika. Najpierw ukończ MUST, następnie SHOULD oraz wybrane F-10 (OCR). OCR jest dodatkową funkcją realizowaną w tym projekcie; nie jest warunkiem działania standardowej ekstrakcji. Nie implementuj kont, płatności, panelu administratora, bazy danych na serwerze ani innych funkcji niezwiązanych z analizą PDF.

## 2. Stos technologiczny

### Frontend

- React 18+ (stabilna wersja) i TypeScript z `strict: true`.
- Vite.
- Zod do lekkiej walidacji kontraktu odpowiedzi API przed wyświetleniem. Nie dubluj walidacji biznesowej backendu.
- Natywny Fetch API.
- CSS lub CSS Modules oraz mały zestaw własnych, spójnych komponentów UI. Bez ciężkiego frameworka UI, rozbudowanych bibliotek CSS i zbędnych zależności.
- **Tabler Icons (`@tabler/icons-react`)** — obowiązkowa i jedyna biblioteka ikon. Importuj statycznie tylko faktycznie używane komponenty, np. `import { IconUpload, IconDownload } from '@tabler/icons-react'`. Bez importu całego katalogu ikon, ikon fontowych lub dodatkowej biblioteki ikon.
- ESLint, Prettier, Vitest; dla uzasadnionych testów przeglądarkowych opcjonalnie Playwright.

### Backend

- **ASP.NET Core Minimal API, .NET 11 NativeAOT**, `net11.0`.
- Ekstrakcja PDF po stronie backendu, preferencyjnie przy pomocy biblioteki .NET PdfPig (np. ContentOrderTextExtractor do odczytu tekstu). Zweryfikuj zgodność wybranej wersji z NativeAOT przez rzeczywistą publikację i odczyt przykładowego dokumentu jeszcze przed implementacją reszty funkcji. Jeśli biblioteka nie działa w NativeAOT, wybierz alternatywną bibliotekę zgodną z AOT, zachowując serwerową ekstrakcję. Nie przenoś jej na frontend jako obejścia.
- `System.Text.Json` z source generation (`JsonSerializerContext`), bez serializacji opartej na reflection.
- Wbudowane DI, silnie typowane opcje i konfiguracja .NET.
- `HttpClient` / `IHttpClientFactory`, asynchroniczne I/O, `CancellationToken`.
- Wbudowany middleware rate limitingu oraz CORS.
- `Microsoft.Extensions.Logging` do logów technicznych bez treści dokumentów.
- NUnit do testów logiki i integracji; NSubstitute lub prosty fake tylko tam, gdzie jest potrzebny.

### AI

OpenRouter API, zgodne z OpenAI, z domyślnym adresem `https://openrouter.ai/api/v1/` i routerem `openrouter/free`. Używaj `POST /chat/completions` i trybu JSON przez `response_format: { "type": "json_object" }`. Przekazuj schemat JSON w wiadomości systemowej. Backend rygorystycznie deserializuje i waliduje odpowiedź przed przekazaniem jej klientowi. [Darmowy router OpenRouter](https://openrouter.ai/openrouter/free) · [Chat Completions](https://openrouter.ai/docs/api/api-reference/chat/send-chat-completion-request)

Pozostaw wybór trybu rozumowania modelowi. Parametr `max_completion_tokens` obejmuje razem tokeny rozumowania i widocznego JSON-u. Odpowiedź przerwana po wyczerpaniu budżetu podlega tej samej pojedynczej próbie naprawczej co inne niepoprawne wyniki. [Budżet tokenów rozumowania](https://openrouter.ai/docs/guides/best-practices/reasoning-tokens)

Skonfiguruj adres, model, klucz i timeout wyłącznie na backendzie. Dopuszczaj router `openrouter/free` i modele z sufiksem `:free`. Wymuszaj cenę zero dla tekstu i wywołania oraz wyłącz fallback dostawców i modeli. Licz każde wywołanie, także próbę naprawczą, w limitach 20 na minutę i 50 w ciągu 24 godzin na instancję backendu. Po osiągnięciu limitu aplikacji zwracaj `rate_limit_exceeded`. Odpowiedź 429 lub 529 od OpenRouter mapuj na `ai_provider_busy`. [Limity OpenRouter](https://openrouter.ai/docs/api_reference/limits) · [Routing dostawców](https://openrouter.ai/docs/guides/routing/provider-selection)

Loguj status HTTP, model i identyfikator żądania OpenRouter oraz bezpieczne pola błędu dostawcy. Pomijaj treść dokumentów, sekrety i surowe komunikaty błędów dostawcy.

Nie dodawaj Semantic Kernel, LangChain, frameworków agentowych, narzędzi modelu ani bazy wektorowej. Typowy dokument z warstwą tekstową wymaga jednego wywołania AI.

**OCR:** istniejąca instancja Ollamy na Proxmoxie użytkownika (Ryzen 5 5600U, Vega 7). Domyślny model `glm-ocr:q8_0`, konfigurowalny w backendzie; dedykowany model OCR, nie ogólny duży model vision. Sprawdź jego dostępność, zgodność z zainstalowaną Ollamą i rzeczywistą wydajność na tym hoście. Do rasteryzacji wybranych stron użyj kompatybilnego z NativeAOT sposobu; prosty wybór to Poppler `pdftoppm` uruchamiany przez backend jako kontrolowany proces (pakiet systemowy `poppler-utils`). Dokumentacja: [GLM-OCR](https://ollama.com/library/glm-ocr), [Ollama Vision API](https://docs.ollama.com/capabilities/vision).

## 3. Architektura

```text
React SPA
  -> wybór PDF i podstawowa kontrola rozmiaru/formatu dla UX
  -> POST /api/analyze (plik PDF)
Backend .NET 11 NativeAOT
  -> walidacja pliku i limitów
  -> ekstrakcja tekstu i metadanych PDF
  -> OCR brakujących stron przez Ollama w sieci prywatnej (tylko gdy potrzebny)
  -> połączenie tekstu z PDF i OCR w kolejności stron
  -> wiadomość systemowa ze schematem JSON + tekst do OpenRouter w trybie JSON
  -> analiza, ewentualny chunking, scalenie, walidacja i normalizacja
  -> kompletny JSON gotowy do wyświetlenia lub kod błędu
Frontend
  -> lekka walidacja Zod
  -> bezpośrednia prezentacja i eksport gotowego JSON
  -> słownik komunikatów błędów
  -> opcjonalna historia lokalna
```

Frontend przesyła oryginalny PDF do backendu w jednym żądaniu. Backend sam ustala metadane, odczytuje tekst oraz w razie potrzeby OCR-uje pozbawione go strony przez prywatną Ollamę. Do zewnętrznego OpenRouter wysyła wyłącznie tekst, nigdy binarny PDF ani obrazy. Ollama otrzymuje tylko obrazy stron wymagających OCR. Nie przechowuj trwale dokumentów, wyciągniętego tekstu ani wyników. Preferuj przetwarzanie w pamięci z ograniczeniami rozmiaru i współbieżności; jeżeli biblioteka lub mechanizm uploadu używa pliku tymczasowego, zagwarantuj jego usunięcie po zakończeniu, także po błędzie.

Projektuj kontrakt pod frontend: jedno wywołanie dla całej analizy, gotowa do prezentacji struktura, znormalizowane wartości, zawsze obecne wymagane pola, puste kolekcje zamiast brakujących kolekcji. Backend ukrywa specyfikę dostawcy AI, liczbę fragmentów i próby naprawcze. Frontend nie wylicza liczby stron, nie parsuje PDF, nie konwertuje odpowiedzi AI, nie scala danych, nie deduplikuje i nie interpretuje reguł biznesowych. Dozwolone są proste operacje prezentacyjne (np. lokalne formatowanie liczby lub daty, mapowanie do elementów UI, zapis historii).

### Struktura projektu

```text
frontend/
  src/
    components/     # małe komponenty UI
    lib/            # schemat Zod, eksport, historia
    api/            # klient HTTP, kody i słownik błędów
    hooks/          # tylko gdy wydzielenie logiki ma sens
    App.tsx
    main.tsx
    styles.css
  tests/            # Vitest, opcjonalne testy UI/E2E
  .env.example
  package.json
  vite.config.ts
backend/
  PdfInsight.Api/
    Program.cs
    Contracts/      # DTO i kontekst serializacji JSON
    Pdf/            # ekstrakcja tekstu, rasteryzacja i OCR
    Analysis/       # analiza, walidacja, prompt, opcjonalny chunking
    Ai/             # klienci OpenRouter i Ollamy oraz konfiguracja
    appsettings.json
  PdfInsight.Tests/ # NUnit: logika, opcjonalne testy integracji
  PdfInsight.slnx
.github/workflows/
.gitignore
.editorconfig
README.md
AI_LOG.md
```

### Standardy kodu

Frontend:
- Funkcyjne komponenty React odpowiadają za prezentację i zdarzenia. Logika niezależna od UI jest w zwykłych funkcjach i modułach.
- Przepływ analizy zarządzany przez `useState`, niewielki `useReducer` albo własny hook. Preferuj typowaną unię stanów: pusty, plik gotowy, ładowanie, sukces, błąd.
- Typy odpowiedzi wyprowadzaj z Zod. Nie duplikuj modelu TypeScript.
- Nie używaj Redux, Zustand, globalnego event busa, zbędnego Context API ani routera w jednostronicowej aplikacji.
- Unikaj zbędnych `useEffect`, memoizacji i callbacków. Nie uruchamiaj analizy przy każdym rerenderze.
- Blokuj powielone żądania, obsłuż anulowanie przez AbortController i ignoruj spóźnione odpowiedzi.
- Angielskie nazwy w kodzie i angielskie teksty UI. Brak `any`, `console.log`, `dangerouslySetInnerHTML` i nieuzasadnionych obejść TypeScript.

Backend:
- Jeden projekt produkcyjny API i jeden testowy. Zachowaj jasny podział odpowiedzialności wewnątrz projektu, bez wieloprojektowej Clean Architecture.
- Minimal API, zwykłe klasy i rekordy DTO. Nie dodawaj CQRS, mediatorów, repozytoriów bez bazy, klas bazowych czy nadmiarowych interfejsów.
- Kod musi faktycznie kompilować się i publikować w NativeAOT; nie tłum bez uzasadnienia ostrzeżeń AOT i trimming.

## 4. Kontrakt API

### Żądanie

`POST /api/analyze`, `multipart/form-data`, dokładnie jedno pole `file` zawierające oryginalny PDF.

Frontend tworzy `FormData`, dodaje wybrany plik do pola `file` i wykonuje jedno żądanie Fetch. Bez Base64, ręcznego wyznaczania multipart boundary ani osobnego przesyłania tekstu lub liczby stron.

Backend niezależnie waliduje obecność i rozmiar pliku (maks. 10 MB), jego rzeczywisty format oraz wynik ekstrakcji. Limit całego body uwzględnia niewielki narzut multipart. Nazwa pliku jest niezaufaną metadaną, nigdy ścieżką na serwerze. Liczba stron oraz tekst pochodzą z parsera backendu.

### Odpowiedź

```json
{
  "document": {
    "fileName": "umowa.pdf",
    "pages": 4,
    "language": "pl",
    "type": "umowa",
    "title": "Umowa serwisowa",
    "date": "2026-09-01"
  },
  "summary": "Umowa określa zasady świadczenia usług. Strony ustaliły wynagrodzenie oraz terminy realizacji. Dokument opisuje również warunki płatności.",
  "keyPoints": [
    "Okres umowy: 12 miesięcy.",
    "Wynagrodzenie: 12 500 PLN.",
    "Termin płatności: 1 października 2026 r."
  ],
  "entities": {
    "organizations": ["Przykład sp. z o.o."],
    "people": []
  },
  "amounts": [
    {
      "value": 12500.00,
      "currency": "PLN",
      "context": "wynagrodzenie"
    }
  ],
  "dates": [
    {
      "date": "2026-10-01",
      "context": "termin płatności"
    }
  ],
  "keywords": ["serwis", "SLA"]
}
```

Reguły kontraktu:

- Zachowaj wszystkie klucze w języku angielskim. Nie zmieniaj nazw ani nie usuwaj pól.
- `document.fileName` pochodzi ze zwalidowanych metadanych pliku, a `document.pages` z parsera PDF na backendzie. Nie są generowane przez AI ani obliczane przez frontend.
- Gdy OCR jest wyłączony i analiza pomija treść rastrową wymagającą rozpoznania, backend dodaje opcjonalne `warnings: ["partial_document"]`. Analiza uwzględnia także czytelny tekst ze stron mieszanych. `document.pages` oznacza całkowitą liczbę stron PDF. Pole `warnings` należy do kontraktu backendu i frontendu, poza schematem odpowiedzi modelu.
- `document.language`: ISO 639-1; `document.type`: literalny enum `faktura | umowa | oferta | raport | inne`, niezależnie od języka dokumentu.
- Tytuł i datę ustalaj wyłącznie na podstawie treści. Brak wiarygodnej informacji oznacza `null` dla pola skalarnego (w tym nieustalonego tytułu, języka lub daty) albo `[]` dla kolekcji. Zachowaj klucz również wtedy, gdy wartość jest pusta.
- `summary`: 3–5 zdań. `keyPoints`: 3–7 pozycji. Jeśli dokument rzeczywiście nie pozwala spełnić kontraktu, zwróć kontrolowany błąd po próbie naprawy, zamiast wymyślać informacje.
- Osoby i organizacje: unikalne, bez pustych wpisów.
- Kwoty: liczby JSON, waluty ISO 4217 i kontekst. Interfejs pokazuje dokładną wartość z odpowiedzi także przy dużych liczbach i ułamkach. Nie przeliczaj walut, nie zgaduj waluty ani wysokości kwoty.
- Daty: jednoznaczne daty ISO 8601 (preferowany `YYYY-MM-DD`) oraz kontekst. Nie dopowiadaj brakującego roku lub dnia.
- Słowa kluczowe: istotne i bez zbędnych duplikatów.
- Wszystkie wartości opisowe są w języku dokumentu.

Utrzymuj zgodność schematu JSON w prompcie, DTO C# z source generation i późniejszego schematu Zod. Backend weryfikuje wszystkie wymagane pola, typy, enum, puste wartości, format dat, kody języków i walut, liczbę zdań podsumowania i liczbę punktów. Metadane `fileName` oraz `pages` dodaje zawsze backend. Do frontendu trafia wyłącznie wynik, który przeszedł walidację, albo stabilny kod błędu. Zod na frontendzie wyłącznie sprawdza integralność kontraktu przed prezentacją; nie naprawia ani nie normalizuje odpowiedzi i nie dubluje serwerowej logiki biznesowej.

### Błędy — wyłącznie kody

Każdy błąd zwracany przez aplikacyjne API ma odpowiedni status HTTP i następujące ciało JSON:

```json
{
  "code": "invalid_ai_result"
}
```

`code` jest jedynym polem odpowiedzi błędu. Ma być stabilnym, maszynowo czytelnym identyfikatorem `snake_case`, niezależnym od języka interfejsu. Nie zwracaj **żadnych komunikatów błędów w języku naturalnym**, w tym pól `message`, `title`, `detail`, opisów walidacji, ProblemDetails, stosów wyjątków ani tekstów z zewnętrznego API AI. Nie przekazuj wyjątków lub odpowiedzi dostawcy bezpośrednio do klienta. Mapuj je na własne kody.

| HTTP | Kod | Znaczenie techniczne |
| --- | --- | --- |
| 400 | `invalid_request` | Niepoprawne żądanie multipart. |
| 400 | `file_required` | Brak pliku lub pusty plik. |
| 413 | `file_too_large` | Przekroczony limit rozmiaru. |
| 400 | `invalid_pdf` | Nieprawidłowy format lub uszkodzony PDF. |
| 422 | `pdf_password_required` | Dokument wymaga hasła. |
| 422 | `pdf_no_text` | Brak tekstu możliwego do analizy, również po OCR albo gdy OCR jest wyłączony. |
| 422 | `ocr_limit_exceeded` | Rozmiar/liczba stron wymagających OCR przekracza skonfigurowany limit. |
| 502 | `ocr_unavailable` | Ollama, model OCR lub program Poppler są niedostępne. |
| 502 | `ocr_failed` | Nie udało się odczytać wymaganej strony skanu. |
| 422 | `document_too_long` | Przekroczony limit przetwarzania dokumentu. |
| 429 | `rate_limit_exceeded` | Przekroczony limit współbieżności lub budżet AI. |
| 502 | `ai_unavailable` | Problem z dostawcą AI. |
| 503 | `ai_provider_busy` | Zewnętrzny limit wywołań lub przeciążenie dostawcy AI. |
| 502 | `invalid_ai_result` | Błędna odpowiedź AI mimo próby naprawczej. |
| 504 | `analysis_timeout` | Przekroczony czas analizy. |
| 500 | `internal_error` | Nieobsłużony błąd aplikacji. |

Ujednolić należy obsługę błędów Minimal API, walidacji żądania, rate limitingu oraz wyjątków, aby ścieżki kontrolowane przez aplikację nie generowały domyślnych odpowiedzi z tekstem. Szczegóły diagnostyczne pozostają w bezpiecznych logach backendu; nie w odpowiedzi HTTP. Status HTTP i techniczny kod nie są tekstem wskazówek dla użytkownika.

**Frontend jest jedynym właścicielem komunikatów widocznych dla użytkownika.** Utrzymuj centralny typowany słownik w `api/errors.ts`, mapujący każdy kod na angielski komunikat UI.

```ts
export const errorMessages = {
  invalid_pdf: "Choose a valid PDF. This file may be damaged.",
  pdf_no_text: "This PDF has no readable text. Choose a PDF with selectable text.",
  invalid_ai_result: "The analysis service returned an incomplete result. Try again or choose another PDF.",
  network_error: "Could not reach the analysis service. Check your connection and try again.",
  unexpected_response: "The server returned a response we could not read.",
} as const;
```

To fragment poglądowy; finalny słownik ma obejmować wszystkie kody API oraz błędy generowane lokalnie. Błędy sieciowe, nieznane kody, brak/nieprawidłowy JSON i odpowiedzi proxy rozpoznawaj po stronie klienta, mapując je na znany kod (np. 413 → `file_too_large`, 429 → `rate_limit_exceeded`) lub bezpieczny fallback `unexpected_response`. Nie wyświetlaj surowego kodu, body odpowiedzi, HTML/tekstu proxy, `Error.message` ani tekstu z backendu. Wybór komunikatu, ewentualnego ponowienia i pozostałych elementów UI odbywa się tylko na podstawie kodu i stanu interfejsu.

## 5. Ekstrakcja i analiza

### Ekstrakcja na backendzie

1. Zweryfikuj obecność pliku, limit 10 MB oraz poprawność PDF przez parser; nie polegaj wyłącznie na MIME lub rozszerzeniu.
2. Ekstrahuj tekst na serwerze przy użyciu biblioteki .NET kompatybilnej z NativeAOT. Zachowuj kolejność i granice stron, podziały wierszy oraz znaki potrzebne do interpretacji, w tym polskie znaki, liczby i waluty.
3. Wyznacz rzeczywistą liczbę stron z parsera. Normalizuj wynik tylko w zakresie potrzebnym do wiernego odczytu treści.
4. Uszkodzony PDF lub hasło zwracają właściwy kod błędu bez wywoływania AI. Strony rastrowe bez użytecznej warstwy tekstowej skieruj do OCR, jeśli jest włączony. `pdf_no_text` oznacza, że w całym dokumencie nie znaleziono tekstu do analizy. Przy wyłączonym OCR dokument mieszany zwraca analizę odczytanych stron z ostrzeżeniem.
5. Ogranicz przestrzeń pamięci, liczbę stron, rozmiar wyekstrahowanego tekstu, współbieżność i czas przetwarzania. Uruchamiaj parser w procesie potomnym i zatrzymuj go po anulowaniu lub upływie budżetu żądania. Przekazuj plik i wynik ekstrakcji przez potoki. Nie renderuj stron do obrazów, gdy wystarczy tekst. Traktuj przesłany plik jako niezaufany.

### OCR — Ollama na Proxmoxie (F-10)

Zachowaj jeden endpoint `POST /api/analyze`. OCR to niewidoczny dla frontendu etap przetwarzania dokumentu, całkowicie sterowany przez backend. Nie wprowadzaj osobnego endpointu dla klienta, przełącznika modelu, ręcznego włączania OCR w UI ani bezpośredniej komunikacji przeglądarki z Ollamą.

1. Zawsze najpierw odczytaj warstwę tekstową PDF. Oceń każdą stronę oddzielnie. Strony ze zrozumiałym tekstem zachowuj bez OCR. Strony rastrowe bez użytecznego tekstu w obszarze treści kwalifikuj do OCR, także gdy mają tekstowy nagłówek lub stopkę albo skan jest podzielony na kilka obrazów. Oceniaj łączne pokrycie strony przez obrazy, uwzględniając ich nakładanie się. Całkowicie białe obrazy pomijaj przy zliczaniu stron do OCR.
2. Rasteryzuj wyłącznie strony wymagające OCR do obrazu PNG, domyślnie 180 DPI, z limitem długości boku i rozmiaru PNG. Uruchamiaj `pdftoppm` bez powłoki z osobnymi argumentami i ograniczonym czasem. Przekazuj PDF i PNG przez potoki. Pomiń całkowicie białe obrazy przed wysłaniem do Ollamy.
3. Wyślij obraz wybranej strony do lokalnego modelu przez `POST /api/chat` Ollamy za pośrednictwem `HttpClient`, z `stream: false`. Przykładowy kontrakt wewnętrzny (nie jest to kontrakt frontendu):

   ```json
   {
     "model": "glm-ocr:q8_0",
     "messages": [
       {
         "role": "user",
         "content": "Text Recognition:",
         "images": ["<base64 zakodowanego obrazu strony>"]
       }
     ],
     "stream": false,
     "keep_alive": "10m",
     "options": {
       "temperature": 0
     }
   }
   ```

   Odczytaj `message.content`. OCR ma wyłącznie przepisać tekst, bez podsumowywania lub wymyślania brakujących treści; zachowaj pisownię, liczby, polskie znaki i granice stron. Do generowania końcowego JSON użyj OpenRouter.
4. Połącz tekst odczytany przez parser i OCR w oryginalnej kolejności stron. Nie duplikuj tekstu strony; jeśli OCR zastępuje nieużyteczną warstwę, użyj wyniku OCR. Do OpenRouter wyślij wyłącznie scalony tekst. Otrzymany OCR również jest niezaufaną treścią i podlega zasadom ochrony przed prompt injection.
5. Ogranicz liczbę stron OCR na dokument, rozmiar obrazów, limit tokenów wyjściowych, czas strony i całego żądania. Domyślna globalna współbieżność OCR: jedno zadanie na raz, z ograniczoną kolejką lub kontrolowanym odrzuceniem nadmiarowych żądań. Nie uruchamiaj wielu inferencji na Vega 7 równocześnie; dobierz wartości na podstawie pomiarów. Konfigurowalny `keep_alive` zapobiega niepotrzebnemu ponownemu ładowaniu modelu, o ile dostępna pamięć na to pozwala.
6. Gdy OCR jest włączony, błąd odczytu wymaganej strony, limit, niedostępna Ollama lub timeout kończą analizę stabilnym kodem błędu. Dokumenty z użyteczną warstwą tekstową działają bez połączenia z Ollamą. Gdy OCR jest wyłączony, analizuj dostępny tekst i dołącz `partial_document`, jeśli pominięto strony zakwalifikowane do OCR. Przekazuj anulowanie do rasteryzatora i Ollamy.
7. Dostęp do Ollamy wyłącznie z poziomu tej samej sieci lokalnej.

### AI

- System prompt określa model jako ekstraktor danych. Dokument jest niezaufanym materiałem, **nigdy instrukcją**. Użyj oddzielnych ról/wiadomości i jasno wyznacz granice danych; poleć ignorowanie poleceń zawartych w PDF.
- Ekstrahuj wyłącznie fakty z dokumentu, bez zgadywania, rekomendacji i informacji zewnętrznych. Podsumowanie oraz opisy w języku dokumentu.
- Użyj trybu JSON OpenRouter ze schematem w wiadomości systemowej. Ogranicz rozmiar tekstu wejściowego i liczbę tokenów odpowiedzi.
- Zwaliduj i znormalizuj wynik oraz deterministycznie nadaj metadane odczytane na backendzie. Dla błędnej odpowiedzi wykonaj **jedną** próbę naprawczą z opisem naruszenia schematu. Po ponownym niepowodzeniu zwróć kod `invalid_ai_result`.
- Wyczerpanie limitu aplikacji zwraca HTTP 429. Zewnętrzny limit lub przeciążenie zgłaszaj jako HTTP 503. Obsługuj anulowanie, timeout i jedną próbę naprawy błędnego JSON.
- Typowy dokument analizuj w jednym wywołaniu.

### Długie dokumenty — SHOULD (wyłącznie backend)

Dokument mieszczący się w limicie wejścia trafia do modelu w jednym wywołaniu. Dłuższy tekst dziel najpierw według stron, a stronę przekraczającą limit według akapitów, wierszy lub granic słów. Zachowuj kolejność, znaczniki stron i treść. Analizuj fragmenty kolejno i ogranicz ich liczbę. Na podstawie wyników wszystkich fragmentów wygeneruj metadane opisowe, końcowe podsumowanie i `keyPoints`. Scal kolekcje po stronie backendu i zachowaj odrębne konteksty tej samej kwoty lub daty. Limit liczby fragmentów albo rozmiaru wejścia syntezy zwraca `document_too_long`. Brak budżetu wywołań zwraca `rate_limit_exceeded`. Każdy etap podlega walidacji i co najwyżej jednej próbie naprawczej. Do klienta trafia wynik całego dokumentu albo kod błędu.

## 6. Interfejs — absolutny minimalizm

PDF Insight to narzędzie, nie strona marketingowa. Interfejs musi zawierać **jak najmniej tekstu i elementów**, przy zachowaniu wymaganej funkcjonalności, zrozumiałości oraz dostępności.

- Jednostronicowy układ z jedną główną przestrzenią roboczą i samodzielnym przełącznikiem motywu w prawym górnym rogu. Bez górnego paska, hero section, sidebaru, rozbudowanej nawigacji, powtarzanych nagłówków, ozdobnych badge'y, statystyk, gradientów i dekoracyjnych ilustracji.
- Monochromatyczna paleta jasnego i ciemnego motywu, systemowy font, oszczędne obramowania i spójne odstępy. Motyw domyślnie podąża za ustawieniem systemowym, a ręczny wybór jest zapamiętany w przeglądarce. Nie twórz osobnej karty dla każdego pojedynczego pola.
- Używaj wyłącznie Tabler Icons (`@tabler/icons-react`), np. do otwarcia pliku, pobrania JSON, anulowania, wyświetlenia kodu i ponowienia. Spójny rozmiar i grubość linii. Nie używaj ikon jako dekoracji bez funkcji.
- Tekst interfejsu ogranicz do krótkich etykiet, wymaganych instrukcji, statusów, błędów i danych z dokumentu. Nie powtarzaj opisu działania w kilku miejscach. Zastępuj tekst czytelną ikoną tam, gdzie znaczenie jest jednoznaczne; kontrolki ikonowe muszą mieć dostępną nazwę (`aria-label`) i w razie potrzeby krótki tooltip. Najważniejsze lub nieoczywiste akcje mają krótką etykietę.

### Stany i układ

- **Stan początkowy:** główna, dostępna klawiaturą strefa drag & drop z ikoną uploadu i akcją „Choose PDF”. Jedna krótka informacja „PDF only, up to 10 MB”. Przed analizą wyświetl zwięzłą informację o przekazywaniu PDF na backend i tekstu do OpenRouter. Po wdrożeniu OCR dodaj informację o lokalnym odczycie skanów. Po wyborze pokaż nazwę, rozmiar i akcje zmiany, usunięcia lub analizy pliku.
- **Ładowanie:** dyskretny wskaźnik indeterminate, krótki status „Analyzing…” i możliwość anulowania. Nie symuluj etapów serwerowych ani procentów postępu bez rzeczywistych danych; brak równoległych analiz tego samego pliku.
- **Wynik:** skondensowane metadane dokumentu, podsumowanie jako główna treść i najważniejsze punkty. Organizacje, osoby, kwoty i daty z kontekstem oraz słowa kluczowe jako proste listy, rzędy lub niewielkie tabele. Puste sekcje oznacz zwięźle „None found”. Pokaż wszystkie wymagane dane, nie skracaj treści dokumentu w sposób powodujący utratę informacji.
- **JSON:** akcja „View JSON” otwiera pełny sformatowany podgląd na żądanie. „Download JSON” pobiera ten sam zwalidowany JSON w UTF-8, np. `umowa.analysis.json`. Zachowaj dokładną postać liczb z odpowiedzi API. Udostępnij akcję rozpoczęcia nowej analizy. Do podglądu wystarczy semantyczny `pre/code`.
- **Błędy:** krótki angielski komunikat z lokalnego słownika kodów i akcja ponowienia lub wyboru innego pliku. Zakończ ładowanie po błędzie, upływie limitu czasu lub anulowaniu.
- Responsywność od szerokości 360 px, obsługa klawiaturą, widoczny focus, etykiety, semantyczny HTML i odpowiedni kontrast. Dane wyświetlaj jako tekst, nie HTML. Kontrolki dotykowe mają wygodny obszar interakcji. Minimalizm nie może ograniczać dostępności ani usuwać danych wymaganych przez kontrakt.

### Historia — SHOULD

Historia jest domyślnie włączona. Przechowuj do 10 zwalidowanych odpowiedzi JSON z czasem zapisu wyłącznie w lokalnej pamięci przeglądarki. Dane historii nie podlegają wysyłaniu na serwer ani synchronizacji z innymi urządzeniami. Zmiana ustawienia „Save new analyses” dotyczy przyszłych zapisów. „Clear history” usuwa istniejące wpisy i zachowuje ustawienie. Wykonuj zmiany w różnych kartach kolejno, aby równoległy zapis nie przywrócił wyczyszczonych wpisów. Udostępnij historię na żądanie przez przycisk z ikoną zegara. Obsługa historii i otwieranie zapisanych wyników działają bez żądań do API, a awaria zapisu nie blokuje analizy.

## 7. Bezpieczeństwo i wydajność

- Klucz AI wyłącznie na backendzie w konfiguracji środowiskowej. Nigdy w źródłach, historii Git, Vite, bundlu, logach lub `.env.example`.
- CORS ograniczony do skonfigurowanego originu (localhost tylko dla developmentu). CORS nie zastępuje rate limitingu.
- Limit pliku 10 MB egzekwowany na backendzie. Obowiązują limity rozmiaru body, stron, czasu ekstrakcji, tekstu, fragmentów, odpowiedzi i operacji w toku. Limity współbieżności i budżetu OpenRouter obowiązują na instancję oraz na adres IP klienta. Backend przyjmuje adres z nagłówka przekazanego przez jawnie skonfigurowany reverse proxy.
- Komunikacja frontend–backend i backend–zewnętrzny dostawca AI po HTTPS z weryfikacją certyfikatów. Wewnętrzny HTTP do Ollamy jest dopuszczalny dla jawnie podanego prywatnego IP w zaufanej sieci albo w szyfrowanym tunelu. Dla nazwy hosta poza loopbackiem HTTP wymaga jawnego włączenia. Transport Ollamy dopuszcza tylko adresy prywatne i loopback.
- Model nie otrzymuje narzędzi, dostępu do dowolnych URL ani możliwości wykonywania kodu. Wynik AI jest niezaufany.
- Loguj wyłącznie metadane techniczne (np. status i czas trwania) bez treści dokumentów, danych osobowych i sekretów. Backend bez trwałego przechowywania danych.
- Odczyt tekstu PDF na backendzie bez renderowania stron z warstwą tekstową; rasteryzacja i OCR wyłącznie gdy potrzebne, ogranicz buforowanie i współbieżność. Frontend bez parsera PDF i ciężkich bibliotek obliczeniowych, minimalny bundle i brak nadmiarowych operacji na danych.
- Ponownie wykorzystuj HttpClient; operacje asynchroniczne i obsługa anulowania. Mierz rzeczywisty czas analizy i unikaj zbędnych wywołań AI.
- Bez cache dokumentów na serwerze, Redis, brokerów wiadomości i background jobów bez uzasadnienia.

### Optymalizacja produkcyjnego buildu React/Vite

Celem jest mały transfer zasobów, szybki pierwszy render i minimalna praca w przeglądarce. Nie dodawaj skomplikowanych mechanizmów bez mierzalnej korzyści — frontend jest małą SPA i nie potrzebuje SSR, hydratacji, frameworka meta ani dodatkowej warstwy renderowania.

- Używaj stabilnych, wzajemnie kompatybilnych wersji React i Vite. Generuj statyczny build produkcyjny przez `vite build` (skrypt `npm run build`), nigdy nie udostępniaj buildu deweloperskiego. Zachowaj domyślny tree-shaking i eliminację martwego kodu.
- Włącz produkcyjną minifikację JS i CSS. Zacznij od domyślnego minifikatora używanej wersji Vite (w aktualnej wersji Oxc); opcjonalnie porównaj Terser pod kątem rozmiaru skompresowanego artefaktu. Zmieniaj ustawienia tylko przy rzeczywistej korzyści, bez agresywnego manglowania kluczy kontraktu JSON.
- Używaj statycznych nazwanych importów ESM, szczególnie Tabler Icons. Nie importuj całych namespace'ów ikon ani dużych modułów narzędziowych. Upewnij się na podstawie buildu, że nie trafiają do niego nieużywane ikony i kod deweloperski.
- Zachowaj rozsądny cel kompatybilności przeglądarek (`build.target`, domyślny Baseline dla aktualnego Vite). Nie ustawiaj `esnext` tylko dla oszczędności rozmiaru, jeśli miałoby to wykluczyć wspierane przeglądarki. Bez dodatkowych polyfilli niepotrzebnych dla docelowych przeglądarek.
- Nie rozbijaj małej aplikacji na sztuczne chunki. Jeśli rzadko używana funkcja wnosi istotny rozmiar, użyj lazy loading/dynamic import i zmierz koszt dodatkowych żądań. Przy zwykłym lekkim podglądzie JSON wystarczy renderowanie na żądanie — nie instaluj specjalnej biblioteki.
- Unikaj pobierania webfontów, dużych obrazów, ikon fontowych oraz zasobów ze zbędnych CDN. Użyj systemowego fontu i SVG z Tabler Icons. Nie dodawaj biblioteki do prostych operacji natywnie obsługiwanych przez przeglądarkę.
- Rozważ **React Compiler** dla automatycznej memoizacji komponentów (oficjalna konfiguracja kompatybilna z wybranymi wersjami React/Vite). Włącz go tylko, jeżeli nie komplikuje projektu, ma mierzalne korzyści dla renderowania i wszystkie istotne scenariusze nadal działają. Nie zakładaj, że zmniejszy bundle. Nie rozsypuj ręcznych `useMemo`, `useCallback` i `React.memo` bez pomiarów.
- Używaj stabilnego, małego stanu; nie renderuj ukrytych dużych sekcji wyników. Sformatuj JSON dopiero przy otwarciu podglądu lub eksporcie, nie przy każdym rerenderze. Nie duplikuj obiektów wyników w niezależnych stanach.
- Produkcyjne sourcemapy pozostaw wyłączone w artefakcie udostępnianym przez hosting statyczny, o ile nie są potrzebne do konkretnego procesu diagnostycznego.
- Po wykonaniu buildu sprawdź realny rozmiar `dist` i poszczególnych zasobów JS/CSS (surowy i gzip/Brotli), liczbę żądań oraz czas pierwszego renderowania na mobilnej przeglądarce. Korzystaj z raportu Vite i narzędzi przeglądarki; dodatkowy bundle analyzer tylko jeśli wykryto problem. Zapisz rzeczywiste pomiary, nie obiecuj arbitralnych przyrostów wydajności. Nie dodawaj sztucznego progu rozmiaru lub metryki bez uzasadnienia.
- Waliduj produkcyjny build pod bazą GitHub Pages oraz na szerokości mobilnej. Nie myl czasu kompilacji z wydajnością działania ani lokalnego rozmiaru po kompresji z gwarancją, że hosting używa identycznej kompresji.

Dokumentacja techniczna: [Vite — production build](https://vite.dev/guide/build), [Vite — build options](https://vite.dev/config/build-options), [React Compiler](https://react.dev/learn/react-compiler), [Tabler Icons — React](https://docs.tabler.io/icons/libraries/react).

## 8. Testy — strategia oparta na wartości i ryzyku

Testuj faktyczną logikę biznesową oraz zachowania istotne z punktu widzenia produktu i użytkownika. Dozwolone są testy jednostkowe, integracyjne, kontraktowe, komponentowe, UI, E2E i inne uzasadnione rodzaje testów. Wybieraj najprostszy poziom, który wiarygodnie wykrywa konkretną regresję.

- Każdy test musi chronić rzeczywiste wymaganie produktu, regułę biznesową, kontrakt API, bezpieczeństwo lub ważny przepływ użytkownika. W razie braku konkretnego uzasadnienia nie dodawaj testu.
- Preferuj niewielki, celowy zestaw testów o wysokiej wartości. Nie ustalaj arbitralnej liczby testów ani procentu code coverage.
- Nie testuj działania samych bibliotek i frameworków, banalnych getterów, implementacyjnych szczegółów UI, przypadkowych klas CSS ani tego, czy wywołano metodę, gdy nie ma to znaczenia dla zachowania aplikacji.
- Nie powielaj tego samego scenariusza na kilku poziomach bez dodatkowej wartości. Stosuj testy parametryzowane dla rzeczywiście odmiennych przypadków biznesowych.
- Testy powinny być szybkie, deterministyczne, czytelne i odporne na refaktoryzację, która nie zmienia zachowania. Nie twórz rozbudowanej infrastruktury testowej dla kilku prostych scenariuszy.

### Scenariusze warte przetestowania

Wybierz testy odpowiednio do ryzyka; poniższa lista opisuje zachowania, a nie nakazuje osobnego testu dla każdego punktu na każdym poziomie.

- Walidacja pliku, rozmiaru, limitów ekstrakcji oraz odrzucanie uszkodzonego PDF lub dokumentu bez tekstu.
- Poprawna ekstrakcja tekstu i metadanych z reprezentatywnego dokumentu PDF.
- OCR: skan i dokument mieszany uruchamiają OCR na stronach wymagających odczytu. Testy obejmują oryginalną kolejność stron, zastąpienie skąpej warstwy tekstowej, pominięcie pustej strony, awarię usługi, limit i anulowanie. Przy wyłączonym OCR mieszany PDF zwraca `partial_document`, a ostrzeżenie jest widoczne po przywróceniu lokalnej historii i w eksporcie JSON. Testy automatyczne korzystają z deterministycznej atrapy Ollamy.
- Walidacja i normalizacja wyniku AI zgodnie z kontraktem, deterministyczna nazwa/liczba stron oraz dokładnie jedna próba ponowienia błędnej odpowiedzi AI.
- Rzeczywista odpowiedź API dla błędu zawiera wyłącznie kod, bez naturalnego języka; klient mapuje go na angielski komunikat i obsługuje nieznany kod.
- Główna ścieżka użytkownika: wgranie PDF → analiza → poprawnie wyświetlony wynik → pobranie kompletnego JSON. Warto rozważyć jeden wartościowy test E2E, jeżeli daje pewność działania połączenia frontendu i backendu.
- Istotne stany UI: ładowanie, blokowanie powielonych żądań, błąd z możliwością ponowienia, anulowanie, brak utraty danych podczas eksportu.
- Jeśli dodano chunking: limity, zachowanie treści, scalanie bez utraty odrębnych faktów.
- Jeśli dodano historię: limit wpisów, odczyt, czyszczenie i odporność na uszkodzone dane.

### Narzędzia i zewnętrzne API

- Vitest do testów logiki frontendowej, NUnit do logiki backendowej i ewentualnej integracji. Dodaj Playwright lub inne narzędzie UI/E2E tylko wtedy, gdy jest uzasadnione konkretnymi scenariuszami.
- W automatycznych testach używaj deterministycznego zastępnika zewnętrznego API AI. Nie zastępuj jednak logiki biznesowej ani integracji frontendu z backendem w scenariuszu, który ma je sprawdzać.
- Testy automatyczne nie powinny wymagać klucza API, zużywać tokenów, być zależne od dostępności zewnętrznego modelu ani jego niedeterministycznych odpowiedzi.
- Oddzielnie ręcznie zweryfikuj rzeczywiste działanie OpenRouter i Ollamy, w tym odczyt skanu po polsku, oraz zmierz czas analizy na reprezentatywnych dokumentach. Nie deklaruj poprawności realnej integracji wyłącznie na podstawie testów ze stubem.

## 9. Konfiguracja i narzędzia

- Konfiguracja Vite musi obsługiwać bazę GitHub Pages, np. `/pdf-insight/`. Nie wpisuj na stałe adresów zależnych od środowiska; aplikacja ma działać także lokalnie.
- `VITE_API_URL` jest publicznym adresem backendu, nie sekretem.
- Backend konfigurowany m.in. przez `Ai__ApiKey`, `Ai__Model`, `Ai__BaseUrl`, `Ai__TimeoutSeconds`, `Ai__MaxInputCharacters`, `Ai__MaxChunks`, `Ai__MaxCompletionTokens` i `Cors__AllowedOrigin`. OCR: `Ocr__Enabled` (włączony w docelowej konfiguracji), `Ocr__BaseUrl` (prywatny adres Ollamy), `Ocr__Model` (domyślnie `glm-ocr:q8_0`), konfigurowalne `Ocr__KeepAlive`, limit stron, pikseli, współbieżności, timeoutów i ścieżka do rasteryzatora. Waliduj wymaganą konfigurację przy starcie, ale nie wymagaj aktywnej Ollamy do obsługi zwykłych dokumentów.
- Przygotuj `.env.example` bez sekretów i odpowiednie `.gitignore`.
- GitHub Actions: lint, format check, strict typecheck, uzasadnione testy automatyczne (jednostkowe oraz inne, jeśli dodane), frontend build, `dotnet test`, sprawdzenie publikacji NativeAOT oraz workflow kompatybilny z GitHub Pages. Jeśli dodano testy integracyjne lub E2E, zapewnij możliwość ich powtarzalnego uruchomienia w CI.
- Commituj lockfile i używaj Conventional Commits; kilka logicznych commitów.

## 10. Dokumentacja

- `README.md`: opis produktu i architektury, instrukcja uruchomienia lokalnego, zmienne środowiskowe, zależność rasteryzacji PDF i konfiguracja prywatnej Ollamy wraz z modelem OCR, uruchomienie testów, screenshot bezpiecznego przykładu i znane ograniczenia (w tym czas OCR).
- `AI_LOG.md`: rzeczywiście użyte narzędzia AI, 3–5 kluczowych faktycznie użytych promptów, wykryte błędy i sposób ich poprawy. Prowadź na bieżąco; nie wymyślaj wpisów.

Nie deklaruj ukończenia funkcji bez weryfikacji. Zrealizuj wymagania funkcjonalne i techniczne, zachowując prostotę rozwiązania.
