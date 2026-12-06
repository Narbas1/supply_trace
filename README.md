# SupplyTrace

Tiekimo grandinės atsekamumo sistema kelioms įmonėms: prekių priėmimas, partijų likučiai, gamyba, siuntos, kokybės incidentai ir partnerių informavimas.

**Būsenos auditas: 2026-12-06.** Backend kodas apima daugumą suplanuotų modulių. Tai dar nėra patvirtinimas, kad visas backend užbaigtas: naujausių modulių integracinis patikrinimas liko nutrauktas. Dabartinis `dotnet build backend/SupplyTrace.Api --no-restore --nologo` praėjo su 0 klaidų ir 0 įspėjimų. Šio dokumentavimo metu integraciniai testai ir veikiančios paslaugos nebuvo tikrinami.

## Dokumentacija

| Dokumentas | Turinys |
| --- | --- |
| [Įgyvendinimo būklė](docs/IMPLEMENTATION_STATUS.md) | Moduliai, visų 53 FR atitiktis, patikrinimo įrodymai |
| [Likę darbai](docs/BACKLOG.md) | Prioritetai, konkrečios spragos ir užbaigimo kriterijai |
| [Paleidimas](docs/SETUP.md) | Neo4j Desktop, Docker Compose, konfigūracija ir diagnostika |
| [Architektūra](docs/ARCHITECTURE.md) | Realūs projektai, autorizacija, cache ir outbox |
| [Duomenų modelis](docs/DATA_MODEL.md) | Esybės, ryšiai, būsenos, kiekiai, migracijos |
| [API](docs/API.md) | Esamų maršrutų katalogas, teisės ir užklausų pavyzdžiai |
| [Testavimas](docs/TEST_PLAN.md) | Testų paleidimas, jų aprėptis ir trūkstami scenarijai |
| [Demonstracija](docs/DEMO_SCRIPT.md) | Siūlomas pristatymo scenarijus ir laukiami rezultatai |
| [Pradinė specifikacija](docs/PROJECT_SPEC.md) | Projektavimo reikalavimai; nėra atliktų darbų ataskaita |

## Technologijos ir struktūra

- ASP.NET Core / .NET 10, JWT ir Swagger/OpenAPI.
- Neo4j: operaciniai duomenys ir partijų kilmės grafas.
- Redis: impact/upstream ir operacinio dashboard užklausų cache.
- ClickHouse: asinchroniškai perduodami įvykiai ir analitinės ataskaitos.

```text
backend/
  SupplyTrace.Api/             HTTP, DTO, JWT, Swagger, paleidimas
  SupplyTrace.Infrastructure/  Neo4j saugyklos, Redis, ClickHouse, outbox worker
  SupplyTrace.Application/    kol kas struktūros vieta
  SupplyTrace.Domain/         kol kas struktūros vieta
frontend/                     klientinė dalis dar neįgyvendinta
Tests/                        Python integraciniai ir diagnostiniai patikrinimai
database/                     Neo4j ir ClickHouse migracijos
docs/                         projekto dokumentacija
```

Verslo logika šiuo metu daugiausia yra Infrastructure saugyklose; suplanuotas Domain/Application sluoksnių atskyrimas dar neatliktas. Pilno teksto paieškos nėra. Kurso alternatyva pasirinkta analitika su ClickHouse; jos viso scenarijaus veikimą dar reikia patvirtinti.

## Greitas paleidimas su Docker

```bash
cp .env.example .env
# .env faile nustatykite NEO4J_PASSWORD, JWT_SIGNING_KEY ir CLICKHOUSE_PASSWORD.
docker compose up -d --build
```

JWT raktas turi būti bent 32 UTF-8 baitų. Numatyti adresai: [Swagger](http://localhost:5000/swagger), [readiness](http://localhost:5000/health/ready), [Neo4j Browser](http://localhost:7474).

Compose naudoja savo Neo4j bazę `neo4j` ir atskirą volume. Tai nėra Neo4j Desktop bazė `supplychain`. Užimtiems prievadams pakeiskite `.env` reikšmes. Išsamūs žingsniai, paleidimas be Docker ir testų sąlygos pateikti [paleidimo instrukcijoje](docs/SETUP.md).

## Nuo ko tęsti

Pirmiausia patvirtinti visą dabartinį integracinį scenarijų izoliuotoje DB, sutvarkyti analitikos įvykių pilnumą bei atšaukimų ir dalijimosi ribinius atvejus. Tuomet pridėti atkuriamus demonstracinius duomenis ir automatinius CI patikrinimus. Konkretūs darbai yra [BACKLOG](docs/BACKLOG.md); frontend yra atskiras likęs sistemos komponentas.
