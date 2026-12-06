# Paleidimas ir konfigūracija

Komandas vykdykite repo šaknyje. Reikia .NET 10 SDK; testams Python 3 (standartinė biblioteka). Compose variantui reikia Docker su Compose. Šio audito metu pilnas dabartinis paleidimas nebuvo kartotas.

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
| `Cors:Origins` | http://localhost:5173 |
| `AllowedHosts` | localhost;127.0.0.1 |

Aplinkoje `:` pakeičiamas `__`, pvz. `Neo4j__Database`, `ClickHouse__Username`. Compose naudoja savo ClickHouse user `supplytrace`; paleisdami dotnet prieš Compose DB būtinai perrašykite numatytą `default` vartotoją ir prievadą, jei keitėte.

`.env` automatiškai perskaito Compose. **`dotnet run` šio failo automatiškai neperskaito.** User secrets skirti Development ir yra už repo ribų. Nenaudokite tikrų paslapčių dokumentų pavyzdžiuose.

## Migracijos ir diagnostika

Visi `database/neo4j/migrations/*.cypher` nukopijuojami į build rezultatą ir vykdomi failų vardų tvarka API starto metu. Šiuo metu 001–008; nėra pritaikytų versijų žurnalo, todėl schema remiasi `IF NOT EXISTS`, 007 – istorijos nebuvimo patikra, 008 – roles/generation backfill ir aktyvių rezervacijų migracija. Viso rinkinio replay patikrintas ir po partnerystės revoke / renewal. Klaida startup metu gali neleisti API startuoti. Per Neo4j Query:

```cypher
SHOW CONSTRAINTS;
SHOW INDEXES;
```

ClickHouse schema ruošiama per AnalyticsClient; worker ir readiness gali inicijuoti jos sukūrimą. SQL yra `database/clickhouse/migrations/001_events.sql`.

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
