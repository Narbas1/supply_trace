# Testavimas ir patikrinimo būklė

**2026-12-06 backend patikrinimas:** pilna dabartinė suite ir build sėkmingi (0 warnings, 0 errors). Fresh Compose DB + host API scenarijus, tikslūs visų raportų skaičiai, recall istorija ir legacy migracija – PASS. Pradinis paleidimas aptiko kultūrai jautrų decimal Range atributą; jis pataisytas į invariantinį. Ankstesnio nutraukto bandymo neapibrėžta būsena pakeista nauju patvirtintu rezultatu. Tai nėra visų galimų gedimų scenarijų aprėptis.

## Automatinė izoliuota aplinka

```bash
python scripts/test_backend.py
```

Reikia veikiančio Docker Desktop / Compose, .NET 10 ir Python 3. Skriptas generuoja atskirus slaptažodžius, laisvus DB prievadus ir unikalų Compose projektą, perrašo paveldėtą DB konfigūraciją ir nenaudoja vietinės `.env`. Sukuria naujus DB volumes, atlieka build, laukia DB healthchecks ir paleidžia visą suite su Redis bei ClickHouse privalomais. API naudoja host 5099; jis turi būti laisvas. `--keep-services` palieka testų DB konteinerius; įprastai jie sustabdomi, volumes išsaugomi. Testiniai duomenys nėra demo seed.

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

Helperių failai nėra savarankiški testų entry point. `TEST_EXPECT_CLICKHOUSE=1` įjungia completion analitikos patikrą (laukiama iki maždaug 60 s). Be jo ClickHouse rezultatų patikrinimas praleidžiamas. `TEST_EXPECT_REDIS=1` reikalauja veikiančio cache; `TEST_EXPECT_BYPASS=1` skirtas scenarijui be jo. `TEST_CACHE_TTL_SECONDS` naudoti kartu su atitinkamu `Redis__TtlSeconds`, kad būtų tikrinamas tikras TTL. Šių prieštaringų režimų neįjungti vienu metu.

## Diagnostiniai ir kontrakto skriptai

Repo dar yra `swagger_contract_checks.py`, `redis_cache_checks.py`, `auth_access_checks.py`, `inventory_consistency_checks.py`, `production_consistency_checks.py`, `shipment_consistency_checks.py`, `traceability_graph_checks.py`. Prieš naudojimą žiūrėti konkretaus skripto `--help` ir failo pradžios instrukciją; reikalingi parametrai skiriasi.

Jie naudoja standartinę Python biblioteką, dauguma tik skaito esamą API. `SUPPLYTRACE_TOKEN` leidžia perduoti JWT aplinka. Dalies patikrinimų imtis maža; trūkstant duomenų pateikiamas SKIP. Tuščios sistemos sėkminga diagnostika nėra pilno verslo scenarijaus įrodymas. Swagger skriptas tikrina pradinį workflow operacijų poaibį, ne visus naujus completion endpointus.

## Trūkstama aprėptis

- Pilnas API konteinerio HTTP scenarijus. Fresh Compose DB + host API regresija jau praėjo.
- A → B → C kokybės perspėjimas, ciklai, dedup, vėlyvas link, revoke/reapprove sutikimas, duomenų laukų nutekėjimo patikra.
- ClickHouse outage/recovery, dubliuotas įvykis, worker crash tarp INSERT ir Delivered, du worker, netinkamas payload.
- CSV tuščias / didelis / pavojingų simbolių atvejis. Raportų tikslūs skaičiai ir filtrai jau tikrinami.
- Pilnas naujų modulių permission matrix, pašalinta narystė, pasibaigęs / pakartotas kvietimas.
- Pervežimų konkurencija, cache invalidacija po kiekvienos svarbios operacijos, didesnio grafo apkrova. Gamybos / dispatch konkurencija, trace ribos ir bazinė invalidacija praėjo.
- Nėra xUnit projekto, CI pipeline ir nuolatinio testų rezultatų archyvo.

## Rezultato registravimas

Kiekvienam rimtam paleidimui užrašyti commit, datą, runtime / DB versijas, komandą, DB izoliavimo būdą, PASS/FAIL/SKIP ir logą be paslapčių. Nesėkmingą assertion atskirti nuo nepasiekiamos DB ir nutraukto paleidimo. Backend užbaigimo kriterijai – [BACKLOG](BACKLOG.md).

Dokumentavimo patikros: vietinės Markdown nuorodos patikrintos (trūkstamų taikinių nėra), visos 53 FR eilutės įtrauktos, Python testų failai sintaksiškai kompiliuojasi (nevykdyti), `git diff --check` be klaidų.
