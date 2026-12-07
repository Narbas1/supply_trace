# Įgyvendinimo būklė

Audito data: **2026-12-06**. Ši ataskaita aprašo repozitorijoje esantį kodą, o ne vien pradinį planą. Nuorodos į [specifikaciją](PROJECT_SPEC.md) reiškia reikalavimus, ne jų įgyvendinimo įrodymą.

## Ką patvirtina turimi įrodymai

| Įrodymas | Rezultatas ir ribos |
| --- | --- |
| Dabartinio API build, `dotnet build backend/SupplyTrace.Api --no-restore --nologo` | Šio audito metu sėkmingas: 0 warnings, 0 errors. DB veikimo nepatvirtina. |
| Ankstesni bazinių modulių integraciniai paleidimai | Buvo patikrinti JWT, katalogai, priėmimas, gamyba, siuntos, trace, pakartojimai, likučių konkurencija ir Redis scenarijai. Tai ankstesnės būsenos įrodymai, ne naujausios versijos regresijos rezultatas. |
| API konteinerio patikrinimas | Pilna HTTP suite ir pakartojamas demo seed prieš tikrą Dockerized API – PASS. |
| Naujausios versijos integracinis paleidimas | `python scripts/test_backend.py`, run `20261206T175506Z-0dc14060` PASS: fresh Compose API ir host API, visa suite, seed pakartojimas, realūs Redis / ClickHouse gedimai, worker crash / konkurencija / dead-letter ir migracijų checksum. Versijos, laikas ir logų vieta – TEST_PLAN. |
| Demo ir CI | `python scripts/demo.py` paleistas ir pakartotas be duomenų dubliavimo. GitHub Actions workflow pridėtas; GitHub vykdymas įvyks po push / PR ir šiame audite nevykdytas. |
| Ankstesnė klaida | Pradinis paleidimas aptiko lokalės veikiamą decimal Range validaciją; pataisyta invariantinė limitų / reikšmių interpretacija, pakartota suite PASS. |

## Modulių apžvalga

| Modulis | Kas jau yra | Kas lieka |
| --- | --- | --- |
| Autentifikacija | Registracija, password hash, JWT, sesijos tikrinimas, logout, auth rate limit; suite PASS | Refresh/reset/email patvirtinimas nėra įgyvendinti ir nėra bazinės užduoties sąlyga |
| Įmonės ir katalogai | Įmonė su Owner, katalogai ir archyvavimas; CRUD auditas bei partnerių PUT/DELETE regresija PASS | Platesnė apkrova |
| Narystės | Kelių rolių rinkinys, seno role formato palaikymas, kvietimų token hash, priėmimas ir pašalinimas; matrica / expiry / rotation PASS | Kvietimų el. laiškų siuntimas pasirinktinai |
| Atsargos | Priėmimas, partijos, likučiai, judėjimų žurnalas, vienodi vieši kiekiai; pervežimų ir mišrios konkurencijos suite PASS | Didesnė apkrova |
| Gamyba ir siuntos | BOM versijos, tikslus sunaudojimas, kilmė, išsiuntimas, pristatymas; konkurencijos / rollback suite PASS | Platesnė apkrova ir papildomi ribiniai scenarijai |
| Atsekamumas | Upstream/downstream, poveikis, blokavimas, Redis; 252 mazgų grafas, ribos ir nukirpimas patikrinti | Platesnė apkrova už patikrintos imties ribų |
| Kokybė ir recalls | Incidentų dedup, snapshot, istorija, tikslūs perėjimų įvykiai, saugus release ir partnerių grandinė; suite PASS | Didesni rizikos grafai |
| Partnerystės | Sutikimo generation, nuolatinis revoke, švieži link, A → B → C vėlyvi perspėjimai, ciklai / dedup ir privatumas; suite PASS | Didesnė apkrova |
| Analitika | Outbox, payload v1, 7 raportai / dashboard / CSV; lease recovery, retry, konkurencija, FINAL dedup ir DeadLetter / replay patikrinti; sintetinė istorija pagal nutylėjimą neįtraukiama | Production masto apkrova |
| Eksploatavimas | Compose / Dockerfile, pilna host ir konteinerio suite, pakartojamas demo seed, NuGet locks, migracijų checksum žurnalas, CI workflow ir logai | Viešas deployment, HA ir praktiškai patikrintas backup / restore – atskira produkcinė apimtis |
| Frontend | React/TypeScript: paskyra, katalogai, operacijos, grafas, kokybė / recall, partneriai, nariai, pranešimai, auditas, analitika ir CSV; [instrukcija](../frontend/README.md) | Viešas hosting ir pasirinktinių backend plėtrų ekranai |

## FR atitiktis

Žymėjimas: **K** – funkcija yra kode; **D** – dalinė; **N** – nėra. K savaime nereiškia visų galimų scenarijų aprėpties. Dabartinė suite praėjo; konkretūs patikrinti scenarijai ir likusi aprėptis nurodyti TEST_PLAN.

| FR | Sritis | Būsena | Pastaba |
| --- | --- | --- | --- |
| FR-01 | Registracija | K | Unikalus normalizuotas el. paštas, hash |
| FR-02 | Login/logout/me | K | JWT ir atšaukiamos sesijos |
| FR-03 | Įmonės kūrimas | K | Kūrėjas tampa Owner |
| FR-04 | Aktyvi įmonė | K | Pasirenkama `companyId` maršrute, ne antrašte |
| FR-05 | Įmonės profilis | K | GET/PUT |
| FR-06 | Nariai ir rolės | K | roles rinkinys, legacy role, migracija ir teisių matrica patikrinti |
| FR-07 | Kelios įmonės vartotojui | K | Atskira narystė kiekvienai įmonei |
| FR-08 | Sandėliai | K | CRUD su archyvavimu |
| FR-09 | Produktai | K | SKU unikalumas įmonėje |
| FR-10 | Produktų tipai | K | RawMaterial, Component, FinishedProduct |
| FR-11 | Išoriniai partneriai | K | Supplier, Customer, Both; CRUD ir auditas patikrinti |
| FR-12 | BOM versijos | K | Nekintami komponentai ir vienetai |
| FR-13 | Priėmimas | K | Draft → Confirmed |
| FR-14 | Partijos | K | Vidinis kodas ir tiekėjo kodas |
| FR-15 | Likučiai | K | Pagal įmonę, sandėlį, partiją |
| FR-16 | Judėjimai ir neneigiami likučiai | K | Gamybos / dispatch / transfer konkurencija, rollback ir vienkartiniai ledger efektai patikrinti |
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
| FR-31 | Ribotas dalijimasis | K | Whitelist, nuolatinis link revoke, consent generation ir izoliacija patikrinti |
| FR-32 | Partnerių kokybės perspėjimai | K | A → B → C, vėlyvas link, nesusijusi įmonė, ciklai ir dedup patikrinti |
| FR-33 | Kokybės incidentas | K | Partija Defective, priežastis |
| FR-34 | Downstream analizė | K | Neo4j grafas su ribomis |
| FR-35 | Upstream ir downstream | K | Atskiri API |
| FR-36 | Paveikti likučiai, siuntos, gavėjai | K | Konservatyvus partijų poveikis, `truncated` |
| FR-37 | Atsargų blokavimas | K | Available → Blocked ir ledger |
| FR-38 | Recall byla | K | Detail grąžina affectedBatches; naujų bylų snapshot ir legacy žymėjimas patikrinti |
| FR-39 | Perspėjimų perdavimas | K | Trijų įmonių ir vėlyvo sutikimo scenarijai patikrinti, privatus kilmės grafas negrąžinamas |
| FR-40 | Recall veiksmų istorija | K | Nekintami HAS_CHANGE įrašai, teisingi įvykiai, no-op ir legacy baseline patikrinti |
| FR-41 | Redis impact cache | K | Cache-aside |
| FR-42 | Kitų agregacijų cache | K | Dashboard, upstream |
| FR-43 | TTL / hit / miss / invalidacija | K | graphVersion, tikras TTL, operacijų invalidacija, no-op stabilumas ir Redis outage / fresh recovery patikrinti |
| FR-44 | Outbox į ClickHouse | K | Delivery / legacy, ClickHouse gedimas, crash po INSERT, lease expiry, 2 worker, FINAL, DeadLetter izoliavimas ir autorizuotas replay patikrinti |
| FR-45 | Analitiniai raportai | K | 7 tipai, product/supplier/eventType ir day/week/month; tikslūs skaičiai bei legacy payload patikrinti |
| FR-46 | Analitinis dashboard | K | ClickHouse dashboard, raportų filtrai, diagramos, lentelės ir CSV frontend |
| FR-47 | Filtrai ir puslapiavimas | K | Produktai, sandėliai, partijos, siuntos; papildyti warehouse / quality / product / recipient / search filtrai ir regresija |
| FR-48 | API dokumentacija | K | Swagger response modeliai, puslapiai, analytics oneOf, CSV headers ir ProblemDetails; visų API operacijų schemos tikrinamos |
| FR-49 | Validacija ir klaidos | K | 400 malformed / shape, 401/403/404, 409 būsenos, 415 media ir 422 verslo taisyklės; struktūrizuotų atsakymų regresija |
| FR-50 | Auditas | K | Kritinės operacijos ir katalogų / įmonių create/update/archive; pakartotas archive nedubliuoja įrašo |
| FR-51 | Compose, README, seed | K | Vienos komandos demo, 3 įmonės / 6 naudotojai / 22 partijos, pakartojimas be dublikatų ir pilnas konteinerio HTTP scenarijus patikrinti |
| FR-52 | Pranešimai | K | Globalūs / įmonės, perskaitymo žymėjimas; naujas kodas |
| FR-53 | CSV | K | Stabilios antraštės, UTF-8 / quoting / formulės, autorizacija, aiškus 10000 limitas ir tikslus truncated; testuota ties 10000 ir 10001 |

## Kurso bendrieji reikalavimai

Backend, API ir pagrindinė jų funkcionalumą dengianti frontend dalis yra. Neo4j atitinka operacinės nereliacinės DB reikalavimą; duomenų modelis apima daug esybių ir ryšių. Redis realiai naudojamas brangioms užklausoms. Git repozitorija yra. ClickHouse įvykių perdavimas ir raportų scenarijus patikrinti su tikromis DB; frontend turi atitinkamus ekranus ir demonstracijos scenarijus. Elasticsearch/OpenSearch/Solr nėra; abu alternatyvius reikalavimus įgyvendinti neprivaloma.

Sutarta universiteto backend apimtis užbaigta; [priėmimo ribos](BACKEND_ACCEPTANCE.md). Toliau – pristatymas; pasirinktiniai darbai [backlog](BACKLOG.md). Testų failų buvimas nėra jų sėkmingo vykdymo įrodymas.

2026-12-07 frontend papildymas: paskyra, įmonės ir pirmieji katalogų ekranai. Backend priėmimo įrodymai aukščiau nesikeičia; frontend aprėptis ir paleidimas – [frontend README](../frontend/README.md).

2026-12-07 frontend užbaigimas: papildyti visi bazinės backend apimties operaciniai ir administraciniai ekranai, SVG kilmės grafas, ClickHouse raportai / diagramos ir CSV. Realaus backend scenarijai aprašyti [frontend README](../frontend/README.md); patikrinimo rezultatai – TEST_PLAN. Pasirinktinės backend neturinčios funkcijos ir viešas deployment nėra šio užbaigimo dalis.
