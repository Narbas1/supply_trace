# Įgyvendinimo būklė

Audito data: **2026-12-06**. Ši ataskaita aprašo repozitorijoje esantį kodą, o ne vien pradinį planą. Nuorodos į [specifikaciją](PROJECT_SPEC.md) reiškia reikalavimus, ne jų įgyvendinimo įrodymą.

## Ką patvirtina turimi įrodymai

| Įrodymas | Rezultatas ir ribos |
| --- | --- |
| Dabartinio API build, `dotnet build backend/SupplyTrace.Api --no-restore --nologo` | Šio audito metu sėkmingas: 0 warnings, 0 errors. DB veikimo nepatvirtina. |
| Ankstesni bazinių modulių integraciniai paleidimai | Buvo patikrinti JWT, katalogai, priėmimas, gamyba, siuntos, trace, pakartojimai, likučių konkurencija ir Redis scenarijai. Tai ankstesnės būsenos įrodymai, ne naujausios versijos regresijos rezultatas. |
| Ankstesnis Compose paruošimas | Image build ir DB paslaugų healthchecks buvo sėkmingi; API konteineris startavo. Pilnas HTTP scenarijus nepatvirtintas. |
| Naujausios versijos integracinis paleidimas | `python scripts/test_backend.py` PASS: fresh Compose DB, host API, visa suite su Redis/ClickHouse, tikslūs raportų skaičiai, recall ir legacy scenarijai. Versijos, laikas ir logų vieta – TEST_PLAN. |
| Ankstesnė klaida | Pradinis paleidimas aptiko lokalės veikiamą decimal Range validaciją; pataisyta invariantinė limitų / reikšmių interpretacija, pakartota suite PASS. |

## Modulių apžvalga

| Modulis | Kas jau yra | Kas lieka |
| --- | --- | --- |
| Autentifikacija | Registracija, password hash, JWT, sesijos tikrinimas, logout, auth rate limit; suite PASS | Refresh/reset/email patvirtinimas nėra įgyvendinti ir nėra bazinės užduoties sąlyga |
| Įmonės ir katalogai | Įmonė su Owner, narystės, sandėliai, produktai, išoriniai partneriai, archyvavimas | CRUD audito aprėptis; naujo partnerių redagavimo regresija |
| Narystės | Kvietimų token hash, priėmimas, rolės keitimas, pašalinimas; suite PASS | Tik viena rolė narystei; pilna permission matrix ir kvietimų ribiniai atvejai; kvietimų el. laiškų siuntimo nėra |
| Atsargos | Priėmimas, partijos, likučiai, judėjimų žurnalas, idempotentiniai pervežimai; suite PASS | Pervežimų konkurencija ir vienodas kiekių API formatas |
| Gamyba ir siuntos | BOM versijos, tikslus sunaudojimas, kilmė, išsiuntimas, pristatymas; konkurencijos / rollback suite PASS | Platesnė apkrova ir papildomi ribiniai scenarijai |
| Atsekamumas | Upstream/downstream, poveikis likučiams ir siuntoms, blokavimas, Redis | Nukirpimo, didelio grafo ir duomenų apimties ribų testai |
| Kokybė ir recalls | Incidentai, affected-batch snapshot, užduočių istorija, tikslūs perėjimų įvykiai, uždarymas ir saugus release; suite PASS | Partnerių kelių įmonių ribiniai scenarijai |
| Partnerystės | Prašymai, patvirtinimas, atšaukimas, riboti TransferLink, perspėjimų propagavimas | Daugiažingsnė izoliacija, vėlyvi ryšiai, pakartotinis leidimas, pilnas scenarijus |
| Analitika | Outbox worker, payload v1, 7 raportai ir analitinis dashboard, filtrai / laiko grupavimas; tikslių skaičių suite PASS; CSV yra | Replay/gedimų testai, CSV ribos; frontend dar nėra |
| Eksploatavimas | Compose, Dockerfile, secrets konfigūracija, healthchecks; izoliuotas fresh DB testų runner ir logai | CI, demo seed, API konteinerio pilnas HTTP scenarijus ir atkūrimo procedūros |
| Frontend | Direktorijų vieta | Veikianti klientinė dalis neįgyvendinta |

## FR atitiktis

Žymėjimas: **K** – funkcija yra kode; **D** – dalinė; **N** – nėra. K savaime nereiškia visų galimų scenarijų aprėpties. Dabartinė suite praėjo; konkretūs patikrinti scenarijai ir likusi aprėptis nurodyti TEST_PLAN.

| FR | Sritis | Būsena | Pastaba |
| --- | --- | --- | --- |
| FR-01 | Registracija | K | Unikalus normalizuotas el. paštas, hash |
| FR-02 | Login/logout/me | K | JWT ir atšaukiamos sesijos |
| FR-03 | Įmonės kūrimas | K | Kūrėjas tampa Owner |
| FR-04 | Aktyvi įmonė | K | Pasirenkama `companyId` maršrute, ne antrašte |
| FR-05 | Įmonės profilis | K | GET/PUT |
| FR-06 | Nariai ir rolės | D | Kvietimai ir keitimas yra; kelios rolės vienai narystei nepalaikomos |
| FR-07 | Kelios įmonės vartotojui | K | Atskira narystė kiekvienai įmonei |
| FR-08 | Sandėliai | K | CRUD su archyvavimu |
| FR-09 | Produktai | K | SKU unikalumas įmonėje |
| FR-10 | Produktų tipai | K | RawMaterial, Component, FinishedProduct |
| FR-11 | Išoriniai partneriai | K | Supplier, Customer, Both; nauji PUT/DELETE nepatvirtinti |
| FR-12 | BOM versijos | K | Nekintami komponentai ir vienetai |
| FR-13 | Priėmimas | K | Draft → Confirmed |
| FR-14 | Partijos | K | Vidinis kodas ir tiekėjo kodas |
| FR-15 | Likučiai | K | Pagal įmonę, sandėlį, partiją |
| FR-16 | Judėjimai ir neneigiami likučiai | K | Gamybos / dispatch konkurencija ir rollback patikrinti; pervežimų konkurencija dar papildytina |
| FR-17 | Pervežimas tarp sandėlių | K | Naujas Draft → Confirmed kelias |
| FR-18 | Pirkimo užsakymai | N | Pasirenkama plėtra; priėmimas veikia be PO |
| FR-19 | Dalinis PO priėmimas | N | Pasirenkama plėtra, priklauso nuo FR-18 |
| FR-20 | Gamybos užsakymas | K | Draft |
| FR-21 | Konkrečių partijų sunaudojimas | K | Nurodomi batchId, warehouseId, quantity |
| FR-22 | BOM ir likučių tikrinimas | K | Tikslūs kiekiai, aktyvumas, kokybės statusas |
| FR-23 | Atominė gamyba | K | Nurašymas ir išvesties sukūrimas vienoje transakcijoje |
| FR-24 | Kelių lygių kilmė | K | DERIVED_FROM |
| FR-25 | Gamybos būsenos | K | Draft, Completed, Cancelled |
| FR-26 | Siuntų eilutės | K | Konkrečios partijos |
| FR-27 | Išsiuntimas | K | Atominis nurašymas |
| FR-28 | Pristatymas ir istorija | K | Delivered, judėjimai, audit/outbox |
| FR-29 | Partnerystės | K | Pending, Approved, Rejected, Revoked; naujas kodas |
| FR-30 | TransferLink | K | Viena pilna siuntos eilutė ↔ viena priėmimo eilutė |
| FR-31 | Ribotas dalijimasis | D | Atsakymo laukų whitelist yra; revoke/reapprove ir izoliacijos regresija nebaigta |
| FR-32 | Partnerių kokybės perspėjimai | D | Propagavimas yra; vėlyvo link ir kelių įmonių scenarijai nepatvirtinti |
| FR-33 | Kokybės incidentas | K | Partija Defective, priežastis |
| FR-34 | Downstream analizė | K | Neo4j grafas su ribomis |
| FR-35 | Upstream ir downstream | K | Atskiri API |
| FR-36 | Paveikti likučiai, siuntos, gavėjai | K | Konservatyvus partijų poveikis, `truncated` |
| FR-37 | Atsargų blokavimas | K | Available → Blocked ir ledger |
| FR-38 | Recall byla | K | Detail grąžina affectedBatches; naujų bylų snapshot ir legacy žymėjimas patikrinti |
| FR-39 | Perspėjimų perdavimas | D | Yra eilė ir dedup; 3 įmonių grandinė nepatvirtinta |
| FR-40 | Recall veiksmų istorija | K | Nekintami HAS_CHANGE įrašai, teisingi įvykiai, no-op ir legacy baseline patikrinti |
| FR-41 | Redis impact cache | K | Cache-aside |
| FR-42 | Kitų agregacijų cache | K | Dashboard, upstream |
| FR-43 | TTL / hit / miss / invalidacija | K | graphVersion raktai; HIT/MISS ir bazinė invalidacija praėjo; platesni gedimų / TTL režimai atskiri |
| FR-44 | Outbox į ClickHouse | D | Realus delivery ir legacy payload patikrinti; gedimų / retry / replay scenarijai dar nepatvirtinti |
| FR-45 | Analitiniai raportai | K | 7 tipai, product/supplier/eventType ir day/week/month; tikslūs skaičiai bei legacy payload patikrinti |
| FR-46 | Analitinis dashboard | D | ClickHouse `/analytics/dashboard` API ir tikslūs skaičiai yra; frontend dar neįgyvendintas |
| FR-47 | Filtrai ir puslapiavimas | D | Dauguma sąrašų puslapiuojami; nevienodas paieškos/filtrų padengimas |
| FR-48 | API dokumentacija | D | Swagger ir maršrutų katalogas yra; dictionary atsakymų OpenAPI schemos silpnos |
| FR-49 | Validacija ir klaidos | D | DTO validacija ir ProblemDetails; 400/422 bei atsakymų kontraktai nevienodi |
| FR-50 | Auditas | D | Kritinės operacijos; ne visų CRUD veiksmų istorija |
| FR-51 | Compose, README, seed | D | Compose ir instrukcija yra; atkuriamo seed nėra |
| FR-52 | Pranešimai | K | Globalūs / įmonės, perskaitymo žymėjimas; naujas kodas |
| FR-53 | CSV | D | Eksportas yra; tuščio rezultato antraštės ir apimties riba neužbaigtos |

## Kurso bendrieji reikalavimai

Backend ir API yra, frontend dar reikia. Neo4j atitinka operacinės nereliacinės DB reikalavimą; duomenų modelis apima daug esybių ir ryšių. Redis realiai naudojamas brangioms užklausoms. Git repozitorija yra. ClickHouse įvykių perdavimas ir raportų scenarijus patikrinti su tikromis DB; frontend demonstracijai dar reikia. Elasticsearch/OpenSearch/Solr nėra; abu alternatyvius reikalavimus įgyvendinti neprivaloma.

Kitas darbas: [prioritetinis backlog](BACKLOG.md). Testų failų buvimas nėra jų sėkmingo vykdymo įrodymas.
