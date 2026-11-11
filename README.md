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

Kol kas sukurta tik aplankų struktūra. .NET ir React projektai, Docker Compose
konfigūracija bei duomenų bazių migracijos dar neįgyvendinti.
Tuščiuose aplankuose esantys `.gitkeep` failai leidžia juos išsaugoti Git.
