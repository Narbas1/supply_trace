# Testavimas ir patikrinimo būklė

**2026-12-06 backend patikrinimas:** pilna dabartinė suite ir build sėkmingi (0 warnings, 0 errors). Fresh Compose DB + host API scenarijus, tikslūs visų raportų skaičiai, recall istorija ir legacy migracija – PASS. Pradinis paleidimas aptiko kultūrai jautrų decimal Range atributą; jis pataisytas į invariantinį. Ankstesnio nutraukto bandymo neapibrėžta būsena pakeista nauju patvirtintu rezultatu. Tai nėra visų galimų gedimų scenarijų aprėptis.

**4–7 žingsnių galutinis patikrinimas:** `python scripts/test_backend.py`, run `20261206T151032Z-46c3b710`, 2026-12-06 17:10:32–17:11:55 Europe/Vilnius (15:10:32–15:11:55 UTC). Rezultatas **PASS**, build **0 warnings / 0 errors**, suite be SKIP. Bazinis commit `2451db7cd480faa288a2b7711576d77a9d9b33af` su šio darbo necommitintais pakeitimais; .NET SDK 10.0.401, Python 3.13.2, Neo4j 5.26.0-community, Redis 7.4.2-alpine, ClickHouse 25.8.4.13. Naudotos naujos atskiros DB volumes; konteineriai po testo sustabdyti. `backend/SupplyTrace.Api/obj/integration/20261206T151032Z-46c3b710/` saugo result.json ir build / compose / integration / API logus. Išplėsti scenarijai ir ankstesnė suite praėjo kartu, įskaitant 400 malformed ir 415 Content-Type patikras.

## Naujausias šios repo versijos patvirtinimas

2026-12-06 **19:55:06–19:58:13 Europe/Vilnius** (17:55:06–17:58:13 UTC), run `20261206T175506Z-0dc14060`: `python3 scripts/test_backend.py` (numatytas `--mode all`) **PASS**, be SKIP. Tikrintas švarus commit `775e95cb4b2d13950e4de49f2bd127a12e6e2bd1`; vykdymo pradžioje working tree tuščias. Host .NET SDK 10.0.302, Python 3.13.5; API ir testų harness build abu **0 warnings / 0 errors**.

Pilna HTTP suite praėjo atskirai prieš konteinerio ir host API; patikrinti seed bei jo pakartojimas, realūs Redis / ClickHouse sustabdymai ir atkūrimas, worker crash po INSERT, lease expiry, du worker, FINAL dedup, DeadLetter / replay ir migracijų checksum. Naujos izoliuotos DB naudojo Neo4j 5.26.0-community, Redis 7.4.2-alpine ir ClickHouse 25.8.4.13. Testų konteineriai po paleidimo pašalinti, jų volumes išsaugoti; Desktop ir demo duomenys neliesti.

Įrodymai lokaliai: `backend/SupplyTrace.Api/obj/integration/20261206T175506Z-0dc14060/` (`result.json`, build / container / host / seed / reliability logai). Šis katalogas Git ignoruojamas; `compose.env` ir paskyrų failų nepublikuoti. 252 mazgų grafo vienas matavimas: MISS **291.38 ms**, HIT **76.52 ms**; tai šios aplinkos imtis, ne našumo garantija. GitHub-hosted CI šio patvirtinimo metu nepaleistas.

## Automatinė izoliuota aplinka

**7–9 žingsnių galutinis patikrinimas:** run `20261206T154433Z-2a0bbc31`, 2026-12-06 **17:44:33–17:47:48 Europe/Vilnius** (15:44:33–15:47:48 UTC). `python scripts/test_backend.py` **PASS**, build **0 warnings / 0 errors**, be SKIP. Bazinis commit `bfce2d33329dc82b44736436962303e3b8e228c2` ir šio darbo pakeitimai. Host .NET SDK 10.0.401, Python 3.13.2; Docker SDK 10.0.302 / runtime 10.0.8; DB versijos kaip aukščiau. Pilna suite praėjo atskirai prieš konteinerio ir host API, taip pat tikras seed ir jo pakartojimas bei gedimų suite. Įrodymai: `backend/SupplyTrace.Api/obj/integration/20261206T154433Z-2a0bbc31/`.

252 mazgų impact imtyje (depth 10, limit 300) vienas matavimas: MISS **535.06 ms**, HIT **77.47 ms**; `cache-metrics.json`. Tai konkrečios aplinkos imtis, ne garantuotas našumo rodiklis. Mažesnės ribos / `truncated` ir nepilnos analizės blokavimas tikrinami atskirai.

```bash
python scripts/test_backend.py
```

Reikia veikiančio Docker Desktop / Compose, .NET 10 ir Python 3. Skriptas generuoja atskirus slaptažodžius, laisvus DB prievadus ir unikalų Compose projektą, perrašo paveldėtą DB konfigūraciją ir nenaudoja vietinės `.env`. Sukuria naujus DB volumes, buildina API bei testinį .NET harness, laukia DB healthchecks. Numatytas `--mode all`: tikra konteinerio API suite → seed / pakartojimas → host API suite → kontroliuojami gedimai. `--mode container` arba `--mode host` leidžia pasirinkti dalį. Host API naudoja 5099; jis turi būti laisvas. HTTP testai naudoja 127.0.0.1, kad Windows localhost IPv6 fallback nelėtintų kiekvienos užklausos. `--keep-services` palieka testų konteinerius; įprastai jie pašalinami, volumes išsaugomi. Testai neliečia Desktop ar demo DB.

NuGet priklausomybės turi lock failus, Docker restore naudoja `--locked-mode`, CI įjungtas locked restore. `.github/workflows/backend.yml` vykdo pilną komandą push / PR metu ir išsaugo tik `.log`, `result.json`, `cache-metrics.json`; `compose.env` ir demo accounts nėra CI artefaktai. GitHub-hosted run dar nevykdytas; vietinis lygiavertis paleidimas PASS.

`obj/integration/<run-id>/result.json` turi laiką UTC, pradinį commit ir working tree failų sąrašą, versijas, projektą bei PASS/FAIL; šalia – build, Compose, integracijos ir API logai. `compose.env` turi tik to paleidimo testines paslaptis ir lieka Git ignoruojamame kataloge. Pirmas patvirtintas šio pakeitimo paleidimas: `20261206T142931Z-1ec1f526`, 2026-12-06 16:29–16:30 Europe/Vilnius, bazinis commit `e359432033b932dfeccf09328bb7d05b474b5b77` su necommitintais šio darbo pakeitimais; .NET SDK 10.0.401, Python 3.13.2, Neo4j 5.26.0-community, Redis 7.4.2-alpine, ClickHouse 25.8.4.13. Visi šio paleidimo scenarijai PASS, be SKIP.

Galutinis pakartojimas po PATCH pastabų išsaugojimo pataisos: `20261206T143549Z-d53934fe`, 2026-12-06 16:35–16:36 Europe/Vilnius, ta pati komanda ir versijos. Build 0 warnings / 0 errors; visa suite PASS, be SKIP. Tarpinis `20261206T143408Z-102d53d5` taip pat PASS su sąmoningai neteisingais paveldėtais Compose slaptažodžiais / prievadu: runner naudojo savo sugeneruotą izoliuotą konfigūraciją. Visi šių paleidimų testų konteineriai sustabdyti; volumes išsaugoti.

## Integracinė suite

Naudoti atskirą testinę Neo4j DB / izoliuotą Compose aplinką. Testai kuria ir palieka vartotojus, įmones, produktus, partijas ir kitus įrašus; automatinio cleanup nėra. Jie nėra atkuriamas demonstracinių duomenų seed.

```bash
dotnet build backend/SupplyTrace.Api
TEST_EXPECT_REDIS=1 TEST_EXPECT_CLICKHOUSE=1 python3 Tests/auth_integration_checks.py
```

Prieš komandą nustatyti tinkamą Neo4j, Redis ir ClickHouse konfigūraciją kaip [SETUP](SETUP.md). Testų API paveldi aplinką ir Development secrets; repo `.env` savaime neskaitomas. Dotnet numatytas ClickHouse user `default` skiriasi nuo Compose `supplytrace`.

Entry point pats paleidžia ir sustabdo API **5099** prievadu su laikinu JWT raktu ir `--no-build`. Build būtinas iš anksto. Logas: `backend/SupplyTrace.Api/obj/auth-integration.log`. Atskirai paleistas API 5000 šiai suite nenaudojamas; 5099 turi būti laisvas.

| Failas | Paskirtis |
| --- | --- |
| `auth_integration_checks.py` | Entry point, JWT scenarijai ir kitų helperių kvietimas |
| `catalog_checks.py` | Katalogai ir rolės |
| `inventory_checks.py` | Priėmimas, partijos, atsargos |
| `workflow_checks.py` | BOM, gamyba, siuntos, trace, cache ir konkurencija |
| `completion_checks.py` | Kvietimai, narystės, pervežimai, partnerių link, recalls, pranešimai; pasirinktinai analitika |
| `analytics_recall_checks.py` | Tikslūs visų 7 raportų ir dashboard skaičiai, produktas+tiekėjas toje pačioje eilutėje, kg/pcs, cache HIT panaudojimas, recall snapshot / istorija / no-op / uždarymas / saugus release |
| `upgrade_checks.py` | Tik izoliuotame runner: senas receipt masyvas, UTC intervalo ribos, legacy recall baseline ir pakartotinas 007 vykdymas |
| `extended_checks.py` | 4–7 žingsnių entry point: trečias naudotojas ir toliau nurodyti scenarijai |
| `partnership_sharing_checks.py` | Vėlyvi A → B → C perspėjimai, nesusijusi D, įmonių ciklas, dedup, revoke / generation / naujas link, svetimos receipt rezervavimo draudimas, visų migracijų replay |
| `security_transaction_checks.py` | 7 ne Owner rolės, kelių rolių sąjunga, kritiniai perėjimai, owner apsauga, expired / rotated invitations, pašalinta narystė, 400/401/403/404/409/415/422, konkurencija ir CRUD auditas |
| `csv_contract_checks.py` | Visi 8 CSV formatai, tuščias rezultatas, Unicode / kabutės / kableliai / CRLF / formulės, autorizacija, tikslūs 10000 / 10001 ribos atvejai |
| `extended_support.py` | Sintetinės HTTP fixtures ir tik izoliuoto runner leidžiamos Neo4j / ClickHouse patikros |
| `reliability_checks.py` | TTL / mutacijų invalidacija / no-op / admin GET, Redis outage / fresh recovery, ClickHouse outage išlaikant operacijas, realus crash po INSERT, lease / 2 worker, poison izoliavimas / replay, 252 mazgų grafas, migracijų žurnalas / pakeisto checksum atmetimas |
| `SupplyTrace.Checks/` | Tik izoliuotai DB skirtas .NET worker / migracijų harness; crash režimas nutraukia procesą po INSERT prieš ack; nėra produkcinio debug endpointo |
| `seed_checks.py` | Tikras API seed ir pakartojimas: 3 įmonės, 6 naudotojai, 18 produktų, 22 partijos, 60 blokuotų PC / 40 gautų PC, tenant izoliacija ir 3000 istorinių įvykių opt-in |

Helperių failai nėra savarankiški testų entry point. `TEST_EXPECT_CLICKHOUSE=1` įjungia completion analitikos patikrą (laukiama iki maždaug 60 s). Be jo ClickHouse rezultatų patikrinimas praleidžiamas. `TEST_EXPECT_REDIS=1` reikalauja veikiančio cache; `TEST_EXPECT_BYPASS=1` skirtas scenarijui be jo. `TEST_CACHE_TTL_SECONDS` naudoti kartu su atitinkamu `Redis__TtlSeconds`, kad būtų tikrinamas tikras TTL. Šių prieštaringų režimų neįjungti vienu metu.

## Diagnostiniai ir kontrakto skriptai

Repo dar yra `swagger_contract_checks.py`, `redis_cache_checks.py`, `auth_access_checks.py`, `inventory_consistency_checks.py`, `production_consistency_checks.py`, `shipment_consistency_checks.py`, `traceability_graph_checks.py`. Prieš naudojimą žiūrėti konkretaus skripto `--help` ir failo pradžios instrukciją; reikalingi parametrai skiriasi.

Jie naudoja standartinę Python biblioteką, dauguma tik skaito esamą API. `SUPPLYTRACE_TOKEN` leidžia perduoti JWT aplinka. Dalies diagnostinių patikrinimų imtis maža; trūkstant duomenų pateikiamas SKIP. Tuščios sistemos diagnostika nėra pilno scenarijaus įrodymas. Swagger skriptas papildomai tikrina visų `/api/v1` operacijų sėkmės / klaidų schemas, kiekių tipą ir CSV kontraktą. Išplėsti rašantys testai vykdomi per izoliuotą runner; paprastas suite paleidimas be `TEST_ISOLATED_DATABASE=1` juos praleidžia.

## Aprėpties ribos

- Pilna HTTP suite, seed, cache / outbox gedimai ir migracijų journal patikrinti vietoje. GitHub-hosted workflow rezultatas atsiras po push / PR.
- 252 mazgų grafo ir lygiagrečių operacijų scenarijai nepakeičia ilgalaikio didelio apkrovimo testo.
- Produkcinis backup / restore, HA ir viešas deployment šioje universiteto backend apimtyje neįgyvendinti.
- Frontend bazinė backend apimtis įgyvendinta; jos atskiras patikrinimas aprašytas žemiau. Pasirinktiniai FR18–19 nėra priėmimo sąlyga.

## Rezultato registravimas

Kiekvienam rimtam paleidimui užrašyti commit, datą, runtime / DB versijas, komandą, DB izoliavimo būdą, PASS/FAIL/SKIP ir logą be paslapčių. Nesėkmingą assertion atskirti nuo nepasiekiamos DB ir nutraukto paleidimo. Backend užbaigimo kriterijai – [BACKLOG](BACKLOG.md).

Dokumentavimo patikros: visos 53 FR eilutės išlaikytos, testų sintaksė ir `git diff --check` tikrinami kartu su realia integracija. README / BACKLOG aprašo atliktus 1–9 žingsnius; [BACKEND_ACCEPTANCE](BACKEND_ACCEPTANCE.md) nustato apimtį.

## Frontend testavimas: pirmo etapo istorija

Pirmo frontend etapo komandos: `npm run build --prefix frontend`, `npm test --prefix frontend`, `npm run format:check --prefix frontend`. Unit / component suite turi 8 testus; papildomas Playwright scenarijus dirba su realiu backend ir palieka atskirus testinius įrašus. Tikslus paleidimas ir aprėptis – [frontend README](../frontend/README.md). GitHub frontend workflow pridėtas; remote rezultatas dar nepatvirtintas.

2026-12-07 pirmo etapo rezultatas: `npm run build --prefix frontend` **PASS**, `npm test --prefix frontend` **8/8 PASS**, format check **PASS**, `API_PROXY_TARGET=http://127.0.0.1:8500 npm run test:e2e --prefix frontend` **1/1 PASS** prieš atskirą demo backend. Chromium scenarijus tikrino registraciją / automatinį login, įmonę, produkto create/update/archive, archyvo filtrą, sandėlį, sessionStorage sesijos atkūrimą, 390 px vaizdą be horizontalaus puslapio slinkimo ir logout; JavaScript pageerror neaptikta. Desktop ir mobile ekrano vaizdai peržiūrėti lokaliai. Pirmas naršyklės bandymas sustojo dėl netikslaus testo selektoriaus, jį patikslinus scenarijus praėjo. Šios frontend patikros backend kodo nekeitė ir visos ankstesnės backend suite nekartojo.

## Galutinis frontend patikrinimas, 2026-12-07

Tikrinant dabartinį darbo medį:

| Komanda | Rezultatas |
| --- | --- |
| `npm run build --prefix frontend` | PASS, TypeScript + Vite production build |
| `npm test --prefix frontend -- --reporter=dot` | PASS, **12/12**, 3 testų failai |
| `npm run format:check --prefix frontend` | PASS |
| `API_PROXY_TARGET=http://127.0.0.1:8500 npm run test:e2e --prefix frontend` | PASS, **3/3 Chromium scenarijai kartu**, 19,4 s, be SKIP |
| `git diff --check` | PASS |

Naršyklė dirbo su realiu atskiru demo API ir Neo4j / Redis / ClickHouse; testai naudojo naujas savo paskyras ir įmones. Patikrinta:

- Registracija / login / logout, įmonės sukūrimas, produktų kūrimas / keitimas / archyvas, sandėlis ir sesijos atkūrimas po reload.
- Priėmimas ir confirm, BOM sukūrimas, gamybos užsakymas ir complete su tikromis partijomis, pervežimas, siuntos dispatch / deliver.
- Incidentas, tikras SVG poveikio grafas / likučiai / gavėjai, blokavimas, recall užduotis / istorija / Completed / resolve, incidento close ir partijos release.
- ClickHouse skydelis, realaus CSV atsisiuntimas, outbox būsenų bei DeadLetter ekranų pasiekiamumas; visi pagrindiniai įmonės ekranai.
- Kito vartotojo kvietimas ir priėmimas, Viewer be kūrimo mygtukų, kelių rolių pakeitimas, nario pašalinimas ir narystės nebuvimas po reload.
- Dviejų įmonių partnerystė, savo siuntos eilutės pasirinkimas ir partnerio receiptLine susiejimas, gavėjo approve, kokybės perspėjimas / perskaitymas, partnerystės revoke ir atsisakymas skaityti seną link.
- 390 px vaizdas be horizontalaus viso puslapio slinkimo; desktop atsekamumo ir mobile analitikos vaizdai peržiūrėti.

Tarpiniai browser bandymai aptiko per plačius testo selektorius ir per anksti atliktą fixture GET; selektoriai susiaurinti, sukūrimo pabaigos laukiama. Kode taip pat sutvarkyta narių peržiūra be neegzistuojančio detail endpointo ir nebeaktualios būsenos uždarymas po veiksmų sąrašo įrašui.

Naršyklės įrodymai: Git ignoruojamas `frontend/test-results/` (`.last-run.json`, desktop / mobile PNG; failure traces tik nesėkmės atveju). Testai palieka atskirus įrašus tik demo DB. Šio frontend užbaigimo metu backend verslo kodas nekeistas; ankstesnė pilna backend gedimų suite nebuvo kartojama. Frontend GitHub workflow dabar apima ir browser darbą su atskira demo aplinka, bet GitHub-hosted run dar nepaleistas.

Šie scenarijai nėra visų galimų duomenų / rolių kombinacijų ar didelės apkrovos garantija. Pilna UI aprėptis ir sąmoningos ribos: [frontend README](../frontend/README.md).
