# Dziennik użycia AI

## 2026-12-16 — przygotowanie repozytorium

- Narzędzie użyte w tym etapie to OpenAI Codex (GPT-6).
- Polecenie użytkownika. „W zewnętrznym narzędziu przygotowałem specyfikacje produktu, który będziesz implementować. Przenalizuj ją i przygotuj repozytorium pod dalszą prace i podziel dalszą prace na kolejne etapy w osobnym dokumencie.”
- Analiza objęła `docs/PRODUCT_SPEC.md`, weryfikację dokumentacji dostawców i próbę ekstrakcji PdfPig w natywnym pliku wykonywalnym.
- Domyślne uruchomienie lokalnych poleceń zakończyło się błędem systemowym 32. Odczyty i weryfikację wykonano przez osobno zatwierdzane polecenia PowerShell.

## 2026-12-16 — kontrakt API, upload i ekstrakcja

- Narzędzie użyte w tym etapie to OpenAI Codex (GPT-6).
- Polecenie użytkownika. „Przejdź do etapu 1 z planu. Zaimplementuj kontrakt API, upload i ekstrakcję tekstu z PDF. Jak tylko będziesz miał jakieś wątpliwości - pytaj.”
- Użytkownik potwierdził 10 000 000 bajtów na plik i tymczasową odpowiedź HTTP 200 z metadanymi oraz tekstem stron.
- Test blokującego uploadu używał wspólnego serwera testowego i jego miejsce w limicie współbieżności pozostawało zajęte na początku następnego testu. Scenariusz 429 otrzymał własną instancję testową z limitem jednego żądania.

## 2026-12-16 — analiza przez OpenRouter

- Narzędzie użyte w tym etapie to OpenAI Codex (GPT-6).
- Polecenie użytkownika. „Przejdź do etapu 2 z planu.” Zakres obejmował użycie **OpenRouter API** oraz aktualizację planu i specyfikacji.
- Po porównaniu możliwości darmowej Gemmy z wymaganiami użytkownik wybrał tryb JSON ze schematem w prompcie, rygorystyczną walidację po stronie backendu i jedną próbę naprawczą.
- Próbę na żywo wykonano na natywnym API z syntetyczną fakturą. OpenRouter zwrócił HTTP 429, aplikacja zwróciła `rate_limit_exceeded`, a odczyt dziennego licznika konta wskazywał 50 pozostałych zapytań. Test deterministyczny z lokalnym zastępnikiem sprawdza poprawną odpowiedź i obsługę błędów.

## 2026-12-16 — frontend React

- Narzędzie użyte w tym etapie to OpenAI Codex (GPT-6).
- Polecenie użytkownika. „Przejdź do etapu 3 z planu. Zaimplementuj angielski frontend w React i podłącz go do istniejącego API.”
- Wprowadzono walidację po stronie klienta, monochromatyczny jasny i ciemny motyw oraz eksport zachowujący dokładną postać liczb z odpowiedzi API.
- Linter wykrył zbędny escape w wyrażeniu formatującym JSON. Po korekcie test sprawdził także zachowanie znaków specjalnych w wartościach tekstowych.

## 2026-12-16 — długie dokumenty i lokalna historia

- Narzędzie użyte w tym etapie to OpenAI Codex (GPT-6).
- Polecenie użytkownika. „Dodaj analizę długich dokumentów przez dzielenie tekstu i scalanie wyników oraz lokalną historię analiz z możliwością wyłączenia i wyczyszczenia.”
- Użytkownik potwierdził domyślnie włączoną historię przechowywaną w 100% lokalnie. Wyłączenie dotyczy tylko nowych zapisów, a istniejące wpisy usuwa osobna akcja.
- Przeglądarkowa próba z natywnym API wykazała, że asynchroniczne zapisanie ustawienia powinno natychmiast odzwierciedlać kliknięcie. Kontrolka aktualizuje się po akcji i przywraca zapisany stan, gdy zapis się nie powiedzie.

## 2026-12-17 — OCR skanów

- Narzędzie użyte w tym etapie to OpenAI Codex (GPT-6).
- Polecenie użytkownika. „Dodaj OCR dla skanów PDF przez lokalną Ollamę z modelem glm-ocr:q8_0 i połącz odczytany tekst z istniejącą analizą.”
- Użytkownik potwierdził częściowy wynik z ostrzeżeniem przy wyłączonym OCR i odłożył próbę rzeczywistej Ollamy.
- Publikacja NativeAOT zgłosiła ostrzeżenia dla metod klienta OllamaSharp. Backend używa typów żądania i odpowiedzi z biblioteki, klienta HTTP i serializacji generowanej podczas kompilacji.
- Po przeglądzie użytkownik poprosił o poprawę czterech usterek i testy regresji bez uruchamiania rzeczywistej Ollamy. Pięć nowych przypadków testowych odtworzyło usterki przed zmianami i przeszło po poprawkach.
- Po przeglądzie etapów 1–4 dodano limity na adres klienta, obsłużono błędne kodowanie odpowiedzi OpenRouter, zachowano precyzję kwot w widoku oraz skoordynowano lokalne zmiany historii w przeglądarkach bez Web Locks. Testy używają lokalnych atrap dostawców.
- Użytkownik zlecił trzy poprawki z audytu. Walidator wymaga jednoznacznego zakresu 3–5 zdań, ekstrakcja działa w procesie, który można zakończyć po timeoutie, a kwalifikacja OCR uwzględnia wspólną powierzchnię kafelków skanu. Testy używają syntetycznych dokumentów i atrap HTTP.
