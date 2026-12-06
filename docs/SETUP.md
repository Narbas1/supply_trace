# Paleidimas ir konfigūracija

Komandas vykdykite repo šaknyje. Reikia .NET 10 SDK; testams Python 3 (standartinė biblioteka). Compose variantui reikia Docker su Compose. Pilnas konteinerio ir host API patikrinimas bei demo paleidimas atlikti 2026-12-06; įrodymai [TEST_PLAN](TEST_PLAN.md).

## Greičiausia demonstracija

Paleiskite Docker Desktop, tada:

```bash
python scripts/demo.py
```

Šiai komandai reikia tik Python ir Docker; .NET build vyksta konteineryje. Swagger: `http://127.0.0.1:8500/swagger`. Sukuriamos 3 įmonės, 6 naudotojai, 6 sandėliai, 18 produktų, 22 partijos, A → B → C tiekimas, gamyba, pervežimas, incidentas ir recall. B turi 60 blokuotų PC, C gavo 40 PC ir perspėjimą. Prisijungimai saugomi tik `.local/demo/accounts.json`, scenarijaus UUID – `seed-manifest.json`. Tai vietiniai demonstraciniai naudotojai.

Demo turi atskirą workspace vardu pažymėtą `supplytrace-demo-<hash>` Compose projektą ir `.local/demo/compose.env` sugeneruotas DB paslaptis. Jis nenaudoja pagrindinės `.env` ar Neo4j Desktop duomenų. Prievadai: API 8500, Neo4j Bolt 17688 / Browser 17475, Redis 16380, ClickHouse 18124. Pakartotinė komanda tik patikrina jau sukurtus duomenis; naujų įrašų neprideda. `--events 3000` yra numatyta sintetinės 30 dienų istorijos apimtis; norint ją pakeisti jau užpildytoje demo reikia reset.

```bash
python scripts/demo.py --stop
# Tik sąmoningai ištrinti šios atskiros demo DB ir sukurti iš naujo:
python scripts/demo.py --reset
```

`--stop` išsaugo duomenis, `--reset` šalina tik nuosavybės žyma patikrinto demo projekto volumes. Dalinai nutrūkęs seed atsisako tęsti be reset. Sintetiniai įvykiai pažymėti `isSynthetic:true`; raportai juos įtraukia tik su `includeSynthetic=true`. Tikros atsargos ir operacijų įvykiai nesukuriami iš šios istorijos.

## A. Visa aplinka su Compose

```bash
cp .env.example .env
```

Redaktoriuje nustatykite `NEO4J_PASSWORD`, `JWT_SIGNING_KEY` (bent 32 UTF-8 baitų), `CLICKHOUSE_PASSWORD`. Necommitinkite `.env` ir tikrų paslapčių.

```bash
docker compose up -d --build
docker compose ps
docker compose logs --tail=100 api
curl http://localhost:5000/health/ready
```

| Paslauga | Image / adresas pagal numatytą konfigūraciją |
| --- | --- |
| API | .NET 10; `http://localhost:5000` |
| Swagger | `http://localhost:5000/swagger` tik Development |
| Neo4j | `neo4j:5.26.0-community`, Bolt 7687, Browser 7474, user `neo4j`, DB `neo4j` |
| Redis | `redis:7.4.2-alpine`, 6379 |
| ClickHouse | `clickhouse/clickhouse-server:25.8.4.13`, HTTP 8123, user `supplytrace`, DB `supplytrace` |

Host prievadus galima keisti `.env.example` nurodytais `*_PORT`. Compose API naudoja vidinius paslaugų vardus, todėl pakeitus host prievadą vidinės jungtys nesikeičia. Visos publikuojamos jungtys pririštos prie 127.0.0.1. API veikia Development; tai vietinio paleidimo, ne viešo deployment konfigūracija.

Neo4j ir ClickHouse turi volumes. `docker compose down` sustabdo aplinką ir išsaugo juos. `down -v` pašalintų duomenis, todėl jo nereikia įprastam sustabdymui. Redis cache neišsaugomas. Compose laukia visų trijų DB healthchecks, nors API vykdymo metu Redis gedimą toleruoja.

## B. .NET API ir Neo4j Desktop, be Docker

1. Neo4j Desktop paleiskite instanciją, sukurkite / pasirinkite bazę `supplychain`, žinokite jos Bolt URI, vartotoją ir slaptažodį.
2. API `appsettings.json` pagal nutylėjimą naudoja `neo4j://localhost:7687`, user `neo4j`, DB `supplychain`. Jei jūsų nustatymai kiti, juos perrašykite secrets ar aplinkos kintamaisiais.
3. Nustatykite paslaptis:

```bash
dotnet user-secrets set "Neo4j:Password" "<jusu-slaptazodis>" --project backend/SupplyTrace.Api
dotnet user-secrets set "Jwt:SigningKey" "<bent-32-baitu-atsitiktinis-raktas>" --project backend/SupplyTrace.Api
dotnet user-secrets set "ClickHouse:Password" "<jusu-clickhouse-slaptazodis>" --project backend/SupplyTrace.Api
dotnet build backend/SupplyTrace.Api
dotnet run --project backend/SupplyTrace.Api -- --environment Development --urls http://localhost:5000
```

Vietiniam pilnam funkcionalumui Redis ir ClickHouse taip pat turi veikti – juos galima įdiegti atskirai be Docker. Ši repo neturi jų native diegimo automatizacijos. Vien Redis paleisti galima `docker compose -f docker-compose.redis.yml up -d`.

Jei norite tik operacinių funkcijų, galima laikinai nustatyti `Redis__Enabled=false` ir `ClickHouse__WorkerEnabled=false`. Tai nėra pilna projekto demonstracija: cache / analitika taip neveiks, o readiness be ClickHouse liks neigiamas.

**Desktop `supplychain` ir Compose `neo4j` yra atskiros bazės.** Pereidami tarp jų nematysite tų pačių įrašų. API migratorius kuria schemai reikalingus apribojimus, bet ne pačią Neo4j duomenų bazę.

## Konfigūracijos raktai

| Raktas | Numatyta reikšmė / paskirtis |
| --- | --- |
| `Neo4j:Uri`, `Username`, `Password`, `Database` | Desktop jungtis; Password neprivalo būti viešame JSON |
| `Jwt:Issuer`, `Audience` | `SupplyTrace`, `SupplyTrace.Client` |
| `Jwt:SigningKey` | Paslaptis, bent 32 UTF-8 baitų |
| `Jwt:LifetimeMinutes` | 30; leidžiama 1–120 |
| `Redis:Enabled`, `Configuration`, `TtlSeconds` | true, localhost:6379, 60; TTL 1–300 s |
| `ClickHouse:Url`, `Database`, `Username`, `Password` | http://localhost:8123, supplytrace, default, paslaptis |
| `ClickHouse:WorkerEnabled` | true |
| `ClickHouse:LeaseSeconds` | 30; 2–300 s, Processing lease |
| `ClickHouse:RetryMaxSeconds` | 300; 1–3600 s, didžiausias exponential backoff |
| `ClickHouse:PollMilliseconds` | 1000; 50–30000 ms, worker ciklas |
| `Cors:Origins` | http://localhost:5173 |
| `AllowedHosts` | localhost;127.0.0.1 |

Aplinkoje `:` pakeičiamas `__`, pvz. `Neo4j__Database`, `ClickHouse__Username`. Compose naudoja savo ClickHouse user `supplytrace`; paleisdami dotnet prieš Compose DB būtinai perrašykite numatytą `default` vartotoją ir prievadą, jei keitėte.

`.env` automatiškai perskaito Compose. **`dotnet run` šio failo automatiškai neperskaito.** User secrets skirti Development ir yra už repo ribų. Nenaudokite tikrų paslapčių dokumentų pavyzdžiuose.

## Migracijos ir diagnostika

Visi `database/neo4j/migrations/*.cypher` nukopijuojami į build rezultatą ir tikrinami failų vardų tvarka API starto metu. Šiuo metu 001–009. `SchemaMigration` žurnalas saugo failo vardą, SHA-256 ir appliedAt. Jau pritaikyti failai praleidžiami, pakeistas jų turinys stabdo startup: atkurkite originalą ir pridėkite naują migraciją. Eilučių pabaigos normalizuojamos, todėl Windows ir Linux checksum sutampa. Esama schema be žurnalo pirmą kartą pritaiko idempotentinius failus ir užregistruoja juos; appliedAt nėra istorinės pirmojo diegimo datos atkūrimas.

Neo4j schema DDL vykdoma atskirai, nes negali dalytis transakcija su duomenų pakeitimais; duomenų dalis ir žurnalo įrašas vykdomi atomiškai, su pakartotine konkurencijos patikra. 007 kuria legacy recall istorijos baseline, 008 tvarko roles / consent / rezervacijas, 009 prideda dead-letter paieškos indeksą. Per Neo4j Query:

```cypher
SHOW CONSTRAINTS;
SHOW INDEXES;
MATCH (m:SchemaMigration) RETURN m ORDER BY m.name;
```

ClickHouse schema ruošiama per AnalyticsClient; worker ir readiness gali inicijuoti jos sukūrimą. SQL yra `database/clickhouse/migrations/001_events.sql`.

## Nepavykusių įvykių taisymas

ClickHouse ryšio gedimai grąžina įvykius į Pending su retry laiku; lease pasibaigimas leidžia kitam worker atkurti Processing įvykį. Netinkamas payload atskirai perkeliamas į DeadLetter ir nesustabdo kitų. Owner/Admin gali peržiūrėti `GET /api/v1/companies/{companyId}/analytics/dead-letters?page=1&pageSize=50`. API negrąžina payload ar lease; išsaugotą metadata prireikus patikrina DB administratorius.

`POST /api/v1/companies/{companyId}/analytics/outbox/{id}/replay` su `{}` pakartoja tą patį payload; `metadata` lauke galima pateikti pataisytą objektą (ar legacy receipt masyvą). Objektas turi atitikti konkretaus eventType kontraktą, įskaitant schemaVersion ir privalomus eilutės / kiekio laukus. Leidžiama tik savo įmonės DeadLetter, sukuriamas auditas; būsena Pending, attempts 0. Jei payload tebėra netinkamas, worker vėl pažymi DeadLetter. Raportų dedup remiasi tuo pačiu event ID ir FINAL.

Pilna izoliuota patikra: `python scripts/test_backend.py`. Ji naudoja kitą projektą ir neliečia demo; plačiau [TEST_PLAN](TEST_PLAN.md).

| Simptomas | Ką patikrinti |
| --- | --- |
| API neprasideda | Neo4j pasiekiamumą, DB vardą, slaptažodį, migracijų klaidas, JWT rakto ilgį |
| `/health` 200, `/health/ready` 503 | `/health` tik procesas; readiness reikalauja Neo4j ir ClickHouse |
| Redis BYPASS | Redis Enabled, jungtį, paslaugos būklę; API gali veikti be cache |
| Raportai tušti | Laikotarpį, įmonę, filtrus, įvykių buvimą, worker ir `/analytics/outbox`; senų įvykių trūkstama metadata automatiškai neatkuriama |
| Swagger 404 | ASPNETCORE_ENVIRONMENT turi būti Development |
| Po pakeitimo Query įrankyje cache senas | Tiesioginis DB rašymas nekeičia graphVersion; palaukti TTL arba naudoti API |
| 401 | Bearer token galiojimą ir sesiją; po logout senas token atšauktas |
| 403 / 404 | Rolę ir narystę pasirinkto companyId kontekste |

`/health/ready` grąžina Redis būklę, bet Redis gedimas vienas pats nedaro atsakymo 503. Viešas readiness nėra pilno verslo scenarijaus testas. Toliau – [testavimo instrukcija](TEST_PLAN.md).
