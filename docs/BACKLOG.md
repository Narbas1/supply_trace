# Kas dar liko

Atnaujinta 2026-12-06 po backend 1–9 žingsnių. Sutarta universiteto backend apimtis įgyvendinta ir patikrinta. Priėmimas ir ribos – [BACKEND_ACCEPTANCE](BACKEND_ACCEPTANCE.md); įrodymai – [TEST_PLAN](TEST_PLAN.md).

## Užbaigti žingsniai

| Žingsnis | Rezultatas |
| --- | --- |
| 1. Patikrinta bazė | Izoliuotos Compose DB, pilna suite, build ir išsaugoti logai |
| 2. Analitika | Payload v1, trūkstami įvykiai, 7 raportai ir ClickHouse dashboard, tikslūs skaičiai bei filtrai |
| 3. Recall | Paveiktų partijų snapshot, nekintama veiksmų istorija, teisingi įvykiai ir saugus release |
| 4. Partnerystės ir dalijimasis | Consent generation, nuolatinis senų link atšaukimas, naujas aiškus sutikimas, vėlyvi A → B → C perspėjimai, ciklų / dedup / laukų izoliacijos regresija |
| 5. API kontraktas | Kelių rolių narystės su migracija ir seno role formato palaikymu, normalūs kiekiai, filtrai, audit CRUD, Swagger atsakymų modeliai ir ProblemDetails |
| 6. CSV | Stabilios visų raportų antraštės, Unicode / kabučių / eilučių / formulių apsauga, aiškūs eksporto ribos ir nukirpimo headers |
| 7. Saugumas ir transakcijos | Visų ne Owner rolių matrica, kritiniai perėjimai, narystės / kvietimo atšaukimas, privačių laukų patikros, lygiagretūs pervežimai ir gamyba / dispatch / transfer prieš tą patį likutį |
| 8. Cache ir įvykių atsparumas | Redis / ClickHouse outage ir recovery, TTL / invalidacija / no-op, tikras worker crash po INSERT, lease expiry / restart, FINAL dedup, 2 worker, individualūs DeadLetter ir taisymo / replay kelias |
| 9. Atkuriamumas | Pilna konteinerio ir host API suite, pakartojamas demo seed / launcher, sintetinės istorijos atskyrimas, NuGet lock failai, CI workflow, migracijų checksum / istorija ir patikrinimo logai |

## Papildomas production lygio grūdinimas (už sutartos kurso apimties)

| Darbas | Užbaigimo kriterijus |
| --- | --- |
| Backup / restore | Automatizuotos atsarginės kopijos ir realus atkūrimo bandymas šiame darbe neatlikti; būtini prieš laikant sistemą production sprendimu |
| Didelė apkrova | Patikrintas ribotas 252 mazgų grafas ir užrašyti MISS/HIT matavimai; didesnių duomenų / ilgo veikimo testai ir pajėgumų garantijos neįtraukti |
| Viešas hosting / HA | Reverse proxy, TLS eksploatacija, observability, kelių instancijų rate limit ir incidentų procesai neįtraukti |

CI konfigūracija pridėta, jos lokali komanda praėjo. GitHub-hosted run dar nebuvo paleistas šiame pokalbyje; workflow pasileis įkėlus commit / PR.

## Kiti sistemos komponentai ir apimties ribos

Frontend pagrindinė backend apimtis įgyvendinta: paskyra, įmonės, visi katalogai, priėmimas / atsargos / pervežimai, BOM / gamyba, siuntos, atsekamumo grafas, kokybė / recall, partnerystės ir bendrinimas, kvietimai / nariai, pranešimai, auditas, ClickHouse raportai ir CSV. Įgyvendintas ir administracinis outbox / DeadLetter kelias. [Frontend instrukcija ir ribos](../frontend/README.md). Verslo taisyklės lieka backend.

Likę produkto pristatymo darbai: pasirinkti galutinės demonstracijos duomenis, paruošti dviejų komandos narių pristatymą ir surinkti kurso vertinimui reikalingus artefaktus. Viešas hosting nėra atliktas.

CSV yra sąmoningai ribotas eksportas: iki 10 000 duomenų eilučių, `X-Export-Truncated` aiškiai praneša apie likusius rezultatus. Didesniam rezultatui siaurinti filtrus / laikotarpį; pilnas neribotas streaming eksportas nepridėtas.

Seniems analitiniams įvykiams trūkstama metadata neatkuriama spėjant. Legacy recall istorija turi aiškų dabartinės būsenos baseline. Senų link atšaukimas nereiškia savo priėmimo / siuntos istorijos ištrynimo.

Pasirinktinės plėtros: PO ir daliniai gavimai (FR18–19), refresh token, slaptažodžio atkūrimas, email tikrinimas, MFA, laiškai / SMS, siuntų grąžinimai, rezervacijos, daliniai TransferLink, link reject/cancel ir automatiškai vykdomos recall užduotys. Domain/Application atskyrimas lieka architektūros refaktoringas. Jų nelaikyti bazinės kurso versijos blokatoriais be atskiro susitarimo.
