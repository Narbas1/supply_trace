# Testavimas ir patikrinimo būklė

**2026-12-06 dokumentavimo auditas:** dabartinis build sėkmingas (0 warnings, 0 errors); dabartinė integracinė suite nepaleista. Ankstesnė bazinių funkcijų sėkmė nepatvirtina naujausių completion modulių. Paskutinis bandymas juos tikrinti buvo nutrauktas, rezultatas nežinomas.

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

Helperių failai nėra savarankiški testų entry point. `TEST_EXPECT_CLICKHOUSE=1` įjungia completion analitikos patikrą (laukiama iki maždaug 60 s). Be jo ClickHouse rezultatų patikrinimas praleidžiamas. `TEST_EXPECT_REDIS=1` reikalauja veikiančio cache; `TEST_EXPECT_BYPASS=1` skirtas scenarijui be jo. `TEST_CACHE_TTL_SECONDS` naudoti kartu su atitinkamu `Redis__TtlSeconds`, kad būtų tikrinamas tikras TTL. Šių prieštaringų režimų neįjungti vienu metu.

## Diagnostiniai ir kontrakto skriptai

Repo dar yra `swagger_contract_checks.py`, `redis_cache_checks.py`, `auth_access_checks.py`, `inventory_consistency_checks.py`, `production_consistency_checks.py`, `shipment_consistency_checks.py`, `traceability_graph_checks.py`. Prieš naudojimą žiūrėti konkretaus skripto `--help` ir failo pradžios instrukciją; reikalingi parametrai skiriasi.

Jie naudoja standartinę Python biblioteką, dauguma tik skaito esamą API. `SUPPLYTRACE_TOKEN` leidžia perduoti JWT aplinka. Dalies patikrinimų imtis maža; trūkstant duomenų pateikiamas SKIP. Tuščios sistemos sėkminga diagnostika nėra pilno verslo scenarijaus įrodymas. Swagger skriptas tikrina pradinį workflow operacijų poaibį, ne visus naujus completion endpointus.

## Trūkstama aprėptis

- Pilna dabartinės versijos regresija su visomis DB ir švarus Compose bootstrap.
- A → B → C kokybės perspėjimas, ciklai, dedup, vėlyvas link, revoke/reapprove sutikimas, duomenų laukų nutekėjimo patikra.
- ClickHouse outage/recovery, dubliuotas įvykis, worker crash tarp INSERT ir Delivered, du worker, netinkamas payload.
- CSV tuščias / didelis / pavojingų simbolių atvejis ir visų raportų tikslūs skaičiai.
- Pilnas naujų modulių permission matrix, pašalinta narystė, pasibaigęs / pakartotas kvietimas.
- Naujausia likučių konkurencija, cache invalidacija po kiekvienos svarbios operacijos, ribotas / per didelis grafas.
- Nėra xUnit projekto, CI pipeline ir nuolatinio testų rezultatų archyvo.

## Rezultato registravimas

Kiekvienam rimtam paleidimui užrašyti commit, datą, runtime / DB versijas, komandą, DB izoliavimo būdą, PASS/FAIL/SKIP ir logą be paslapčių. Nesėkmingą assertion atskirti nuo nepasiekiamos DB ir nutraukto paleidimo. Backend užbaigimo kriterijai – [BACKLOG](BACKLOG.md).

Dokumentavimo patikros: vietinės Markdown nuorodos patikrintos (trūkstamų taikinių nėra), visos 53 FR eilutės įtrauktos, Python testų failai sintaksiškai kompiliuojasi (nevykdyti), `git diff --check` be klaidų.
