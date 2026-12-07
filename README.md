# SupplyTrace

Tiekimo grandinės atsekamumo sistema kelioms įmonėms: prekių priėmimas, partijų likučiai, gamyba, siuntos, kokybės incidentai ir partnerių informavimas.

**Būsenos atnaujinimas: 2026-12-07.** Sutarta universiteto backend apimtis (1–9 žingsniai) įgyvendinta. Pilna konteinerio ir host API suite, cache / outbox gedimų patikros ir demo seed pakartojimas praėjo su tikromis Neo4j, Redis ir ClickHouse DB. Build – 0 klaidų, 0 įspėjimų. [Backend priėmimas](docs/BACKEND_ACCEPTANCE.md) aprašo įrodymus ir ribas. Frontend apima paskyrą, katalogus, visas pagrindines operacijas, atsekamumą, kokybę, komandos / partnerių valdymą ir analitiką; production grūdinimas atskirtas [BACKLOG](docs/BACKLOG.md).

## Dokumentacija

| Dokumentas | Turinys |
| --- | --- |
| [Įgyvendinimo būklė](docs/IMPLEMENTATION_STATUS.md) | Moduliai, visų 53 FR atitiktis, patikrinimo įrodymai |
| [Backend priėmimas](docs/BACKEND_ACCEPTANCE.md) | Užbaigti 1–9 žingsniai, demo komanda ir apimties ribos |
| [Likę darbai](docs/BACKLOG.md) | Prioritetai, konkrečios spragos ir užbaigimo kriterijai |
| [Paleidimas](docs/SETUP.md) | Neo4j Desktop, Docker Compose, konfigūracija ir diagnostika |
| [Architektūra](docs/ARCHITECTURE.md) | Realūs projektai, autorizacija, cache ir outbox |
| [Duomenų modelis](docs/DATA_MODEL.md) | Esybės, ryšiai, būsenos, kiekiai, migracijos |
| [API](docs/API.md) | Esamų maršrutų katalogas, teisės ir užklausų pavyzdžiai |
| [Testavimas](docs/TEST_PLAN.md) | Testų paleidimas, jų aprėptis ir trūkstami scenarijai |
| [Demonstracija](docs/DEMO_SCRIPT.md) | Siūlomas pristatymo scenarijus ir laukiami rezultatai |
| [Pristatymo diagramos](docs/presentation/README.md) | 7 diagramos: 4K PNG, SVG, bendras PDF ir redaguojami šaltiniai |
| [Pradinė specifikacija](docs/PROJECT_SPEC.md) | Projektavimo reikalavimai; nėra atliktų darbų ataskaita |

## Frontend paleidimas

```bash
cd frontend
npm ci
npm run dev
```

Atidaryti **http://localhost:5173**; backend turi veikti 5000 prievadu. Demo backend (8500) atveju: `API_PROXY_TARGET=http://127.0.0.1:8500 npm run dev`. Paskyra / JWT, katalogai, atsargos, BOM / gamyba, siuntos, atsekamumas, incidentai / atšaukimai, partnerystės, nariai, pranešimai, auditas ir analitika su CSV sujungti su tikru API. Detalės ir testai – [frontend instrukcijoje](frontend/README.md).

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
frontend/                     React + TypeScript + Vite, operaciniai ir analitiniai ekranai
Tests/                        Python integraciniai testai ir .NET worker / migracijų harness
database/                     Neo4j ir ClickHouse migracijos
docs/                         projekto dokumentacija
```

Verslo logika šiuo metu daugiausia yra Infrastructure saugyklose; suplanuotas Domain/Application sluoksnių atskyrimas dar neatliktas. Pilno teksto paieškos nėra. Kurso alternatyva pasirinkta analitika su ClickHouse; jos įvykių perdavimas ir raportai patikrinti integracinėje suite. Frontend turi analitinį skydelį, ataskaitų diagramas ir partijų kilmės grafą.

## Greitas paleidimas su Docker

```bash
cp .env.example .env
# .env faile nustatykite NEO4J_PASSWORD, JWT_SIGNING_KEY ir CLICKHOUSE_PASSWORD.
docker compose up -d --build
```

JWT raktas turi būti bent 32 UTF-8 baitų. Numatyti adresai: [Swagger](http://localhost:5000/swagger), [readiness](http://localhost:5000/health/ready), [Neo4j Browser](http://localhost:7474).

Compose naudoja savo Neo4j bazę `neo4j` ir atskirą volume. Tai nėra Neo4j Desktop bazė `supplychain`. Užimtiems prievadams pakeiskite `.env` reikšmes. Išsamūs žingsniai, paleidimas be Docker ir testų sąlygos pateikti [paleidimo instrukcijoje](docs/SETUP.md).

## Nuo ko tęsti

Patikrintą backend bazę galima atkurti komanda `python scripts/test_backend.py` (veikiantis Docker Desktop, .NET 10, Python 3). Ji sukuria atskirą Compose projektą su laisvais prievadais ir naujais DB volumes, paleidžia build bei visą suite, išsaugo įrodymus `backend/SupplyTrace.Api/obj/integration/<run-id>/` ir sustabdo testų konteinerius. DB volumes išlieka; vietinė `.env` ir Desktop DB nenaudojamos. Testai nėra demonstracinis seed.

Pilnas testų runner taip pat tikrina konteinerizuotą API, pakartotinį demo seed ir gedimus; `--mode host` arba `--mode container` leidžia pasirinkti trumpesnį paleidimą. NuGet priklausomybės turi lock failus, CI naudoja locked restore. GitHub workflow paleidžia tą pačią pilną komandą ir archyvuoja tik logus / rezultatus, ne paslaptis.

Paruoštai demonstracijai: `python scripts/demo.py`. Atskirame demo Compose projekte sukuriami 3 tenant, 6 paskyros, 18 produktų, 22 partijos ir CPU-100 → PC-200 → ComputerPro scenarijus. Swagger: `http://127.0.0.1:8500/swagger`, vietinės paskyros `.local/demo/accounts.json`. `--stop` išsaugo duomenis; `--reset` sąmoningai ištrina tik demo. 3 000 istorinių įvykių rodomi tik su `includeSynthetic=true`, kad nesumaišytų realių operacijų raportų.

Toliau – galutinė demonstracija / pristatymas; pasirinktinės plėtros ir production darbai atskirti nuo bazinės sistemos. Production plėtros atskirtos [BACKLOG](docs/BACKLOG.md).
