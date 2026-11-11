# SupplyTrace

Povilo Jurgulio ir Karolio Narbučio NoSQL grupinis darbas.

Kelių įmonių tiekimo grandinės ir produktų partijų atsekamumo sistema.

## Projekto struktūra

```text
backend/
├── SupplyTrace.Api/              # REST API, DTO, autorizacija ir konfigūracija
├── SupplyTrace.Application/      # Verslo procesai, sutartys ir validacija
├── SupplyTrace.Domain/           # Domeno modeliai, būsenos ir taisyklės
├── SupplyTrace.Infrastructure/   # Neo4j, Redis, ClickHouse, outbox ir seed
└── SupplyTrace.Tests/            # Vienetų ir integraciniai testai
frontend/
├── public/                      # Statiniai ištekliai
└── src/
    ├── api/                     # API klientas
    ├── auth/                    # Prisijungimas ir aktyvios įmonės kontekstas
    ├── components/              # Bendri sąsajos komponentai
    ├── features/                # Funkciniai moduliai
    ├── pages/                   # Puslapiai
    ├── routes/                  # Navigacija
    └── types/                   # TypeScript tipai
database/
├── neo4j/migrations/            # Neo4j schemos migracijos
└── clickhouse/migrations/       # ClickHouse schemos migracijos
scripts/                        # Paleidimo ir demonstracinių duomenų skriptai
docs/                           # Architektūros, API ir kita dokumentacija
```

Sukurti pradiniai .NET 10 API ir infrastruktūros projektai su Neo4j prijungimu.
React, Docker Compose ir duomenų bazių migracijos dar neįgyvendinti.
Tuščiuose aplankuose esantys `.gitkeep` failai leidžia juos išsaugoti Git.

## Neo4j prijungimas be Docker

1. Atskirai įdiekite ir paleiskite Neo4j Community, nustatykite naudotojo slaptažodį.
2. Faile `backend/SupplyTrace.Api/appsettings.json` nurodykite adresą, naudotoją ir
   duomenų bazės pavadinimą. Numatytasis adresas: `neo4j://localhost:7687`.
3. Iš projekto šakninio aplanko nustatykite slaptažodį lokaliems .NET user secrets:

   ```bash
   dotnet user-secrets set "Neo4j:Password" "JUSU_NEO4J_SLAPTAZODIS" --project backend/SupplyTrace.Api
   ```

4. Paleiskite API kūrimo režimu, kad būtų įkelti user secrets:

   ```bash
   dotnet run --project backend/SupplyTrace.Api -- --environment Development --urls http://localhost:5000
   ```

5. Patikrinkite ryšį:

   ```bash
   curl -i http://localhost:5000/health/neo4j
   ```

   `200 Healthy` reiškia, kad nurodytoje duomenų bazėje sėkmingai įvykdyta
   `RETURN 1` užklausa. `503 Unhealthy` reiškia ryšio, prisijungimo arba DB klaidą;
   priežastį žiūrėkite API loguose. `/health` tikrina tik API veikimą.

Slaptažodį galima perduoti ir aplinkos kintamuoju `Neo4j__Password`.
User secrets saugomi už repozitorijos ribų ir skirti vietiniam kūrimui.
Jei slaptažodis nenustatytas, API nepasileidžia ir pateikia konfigūracijos klaidą.

`Neo4jServiceExtensions.cs` registruoja vieną bendrą `IDriver`, o
`Neo4jHealthCheck.cs` patikrina realų skaitymą.
Pradinę schemos migraciją rasite `database/neo4j/migrations/001_initial.cypher`;
ji vykdoma rankiniu būdu pagal `database/neo4j/README.md` instrukcijas.

Oficiali dokumentacija: [Neo4j .NET prijungimas](https://neo4j.com/docs/dotnet-manual/current/connect/).

## Pradinis įmonių ir sandėlių API

Šie endpoint'ai registruojami tik `Development` režimu. Autentifikacija ir
narystės tikrinimas dar neįgyvendinti, todėl tai vietinio kūrimo etapas.
Įmonės ID užklausos kelyje nėra prieigos leidimas.

| Metodas | Kelias | Paskirtis |
|---|---|---|
| POST | `/api/v1/companies` | Sukurti įmonę |
| GET | `/api/v1/companies/{companyId}` | Gauti įmonę |
| POST | `/api/v1/companies/{companyId}/warehouses` | Sukurti įmonės sandėlį |
| GET | `/api/v1/companies/{companyId}/warehouses/{warehouseId}` | Gauti tos įmonės sandėlį |

Paleidus API, įmonę sukurkite:

```bash
curl -i -X POST http://localhost:5000/api/v1/companies \
  -H 'Content-Type: application/json' \
  -d '{"name":"TechLT","email":"info@example.com"}'
```

Grąžintą `id` naudokite vietoje `COMPANY_ID`:

```bash
curl -i -X POST http://localhost:5000/api/v1/companies/COMPANY_ID/warehouses \
  -H 'Content-Type: application/json' \
  -d '{"name":"Vilniaus sandėlis","address":"Vilnius"}'
```

Sukūrimas grąžina `201`, objektą ir `Location` antraštę peržiūrai.
Neteisingi laukai grąžina `400` su validacijos klaidomis, nerasta įmonė
ar jai nepriklausantis sandėlis – `404`. Sandėlis sukuriamas su `Active`
būsena ir `HAS_WAREHOUSE` ryšiu vienoje transakcijoje.
ID generuojami serveryje, datos saugomos Neo4j DateTime tipu UTC.
Sąrašai, redagavimas, archyvavimas ir OpenAPI dar neįgyvendinti.
