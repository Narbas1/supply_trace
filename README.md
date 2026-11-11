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
React ir Docker Compose dar neįgyvendinti. Neo4j migracijos yra `database/neo4j/migrations/`.
Tuščiuose aplankuose esantys `.gitkeep` failai leidžia juos išsaugoti Git.

## Neo4j prijungimas be Docker

1. Atskirai įdiekite ir paleiskite Neo4j Community, nustatykite naudotojo slaptažodį.
2. Faile `backend/SupplyTrace.Api/appsettings.json` nurodykite adresą, naudotoją ir
   duomenų bazės pavadinimą. Numatytasis adresas: `neo4j://localhost:7687`.
3. Iš projekto šakninio aplanko nustatykite slaptažodį lokaliems .NET user secrets:

   ```bash
   dotnet user-secrets set "Neo4j:Password" "JUSU_NEO4J_SLAPTAZODIS" --project backend/SupplyTrace.Api
   ```

4. Nustatykite atsitiktinį JWT pasirašymo raktą (bent 32 baitai, rekomenduojama 64
   atsitiktiniai simboliai). Naudokite savo sugeneruotą reikšmę, ne pavyzdžio tekstą:

   ```bash
   dotnet user-secrets set "Jwt:SigningKey" "JUSU_ILGAS_ATSITIKTINIS_RAKTAS" --project backend/SupplyTrace.Api
   ```

   Kitose aplinkose galima naudoti `Jwt__SigningKey`. Rakto nekelkite į Git.
   `Jwt` skyriuje `appsettings.json` nustatomi issuer, audience ir galiojimas
   (numatyta 30 minučių). Be tinkamo rakto API nepasileis.

5. Paleiskite API kūrimo režimu, kad būtų įkelti user secrets:

   ```bash
   dotnet run --project backend/SupplyTrace.Api -- --environment Development --urls http://localhost:5000
   ```

6. Patikrinkite ryšį:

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

Visi šie endpoint'ai reikalauja JWT. Sukūręs įmonę naudotojas vienoje
transakcijoje tampa jos `Owner` per `MEMBER_OF` ryšį. Svetimos įmonės ir sandėliai
nepasiekiami (`404`). Sandėlį kurti gali `Owner` arba `Admin`.
Anksčiau be naudotojo sukurtos testinės įmonės automatiškai niekam nepriskiriamos.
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
  -H 'Authorization: Bearer YOUR_ACCESS_TOKEN' \
  -d '{"name":"TechLT","email":"info@example.com"}'
```

Grąžintą `id` naudokite vietoje `COMPANY_ID`:

```bash
curl -i -X POST http://localhost:5000/api/v1/companies/COMPANY_ID/warehouses \
  -H 'Content-Type: application/json' \
  -H 'Authorization: Bearer YOUR_ACCESS_TOKEN' \
  -d '{"name":"Vilniaus sandėlis","address":"Vilnius"}'
```

Sukūrimas grąžina `201`, objektą ir `Location` antraštę peržiūrai.
Neteisingi laukai grąžina `400` su validacijos klaidomis, nerasta įmonė
ar jai nepriklausantis sandėlis – `404`. Sandėlis sukuriamas su `Active`
būsena ir `HAS_WAREHOUSE` ryšiu vienoje transakcijoje.
ID generuojami serveryje, datos saugomos Neo4j DateTime tipu UTC.
Sąrašai, redagavimas ir archyvavimas dar neįgyvendinti.

## Registracija ir JWT prisijungimas

| Metodas | Kelias | Prieiga / rezultatas |
|---|---|---|
| POST | `/api/v1/auth/register` | Vieša, sukuria naudotoją (`201`) |
| POST | `/api/v1/auth/login` | Vieša, grąžina `accessToken`, `tokenType`, `expiresAt` |
| GET | `/api/v1/auth/me` | JWT, profilis ir įmonių narystės |
| POST | `/api/v1/auth/logout` | JWT, atšaukia dabartinę sesiją (`204`) |

Registracijos JSON:

```json
{"email":"user@example.com","password":"YOUR_PASSWORD_12_OR_MORE_CHARS","name":"Karolis"}
```

Prisijungimo JSON:

```json
{"email":"user@example.com","password":"YOUR_PASSWORD_12_OR_MORE_CHARS"}
```

Slaptažodis: 12–128 simbolių; vardas privalomas (iki 200 simbolių).
El. pašto unikalumas tikrinamas nepriklausomai nuo raidžių dydžio ir užtikrinamas
Neo4j apribojimu. Pasikartojantis el. paštas grąžina `409`, netinkami duomenys
`400`, netinkamas prisijungimas `401`. Abiem viešiems auth endpoint'ams taikomas
bendras 20 užklausų per minutę limitas vienam IP (`429`); limitas laikomas API
proceso atmintyje, ne Redis. Už reverse proxy reikia atskirai konfigūruoti patikimas
forwarded headers ir paskirstytą limitą, jei naudojamos kelios API instancijos.

Slaptažodžius hash'ina ASP.NET Core `PasswordHasher` su individualia salt;
slaptažodžiai ir jų hash negrąžinami API atsakymuose. JWT tikrinamas parašas,
algoritmas, issuer, audience, galiojimas ir aktyvi sesija Neo4j. Sesijos identifikatorius
yra JWT `jti`; `sub` identifikuoja naudotoją. Atsijungus tas pats token nebeveikia.
Kitos naudotojo sesijos lieka aktyvios. Pasibaigus token reikia prisijungti iš naujo.
API nenaudoja slapukų; klientas turi perduoti `Authorization: Bearer <accessToken>`.
Ne Development aplinkoje įjungtas HTTPS peradresavimas, diegiant reikia HTTPS adreso.

`002_auth.cypher` automatiškai pritaikoma API paleidimo metu prieš priimant
registracijas. Naudojami `User`, `AuthSession`, `HAS_SESSION`, `MEMBER_OF`.
Pavyzdines užklausas rasite `backend/SupplyTrace.Api/SupplyTrace.Api.http`.
Frontend prisijungimo formos, refresh token, el. pašto patvirtinimas, slaptažodžio
atkūrimas ir darbuotojų kvietimai šiame etape neįgyvendinti.

### Integraciniai testai

```bash
dotnet build backend/SupplyTrace.Api
python3 Tests/auth_integration_checks.py
```

Reikia veikiančios vietinės Neo4j ir nustatyto `Neo4j:Password`. Testas pats paleidžia
API `5099` prievade su laikinu JWT raktu ir po testų sustabdo. Tikrina registraciją,
dubliuotą el. paštą, validaciją, prisijungimą, neteisingus / pasibaigusius JWT,
profilį, įmonės savininko narystę, svetimų įmonių neprieinamumą ir atsijungimą.
Testas palieka aiškiai pažymėtus sintetinius įrašus peržiūrai Neo4j.

JWT validavimo pagrindas: [Microsoft dokumentacija](https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0).

## Swagger

Paleidus API `Development` režimu adresu `http://localhost:5000`:

- Swagger UI: http://localhost:5000/swagger
- OpenAPI JSON: http://localhost:5000/swagger/v1/swagger.json

Registruokitės per `/api/v1/auth/register`, prisijunkite per `/api/v1/auth/login`.
Nukopijuokite grąžintą `accessToken`, spauskite **Authorize** ir įklijuokite token
be `Bearer` prefikso. Tada galima vykdyti apsaugotus endpoint'us.
Registracijos ir prisijungimo endpoint'ams token nereikia. Swagger įjungtas tik
`Development` režimu; JWT duomenys naršyklėje tarp perkrovimų neišsaugomi.
