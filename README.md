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
React ir pilnas visos aplikacijos Docker Compose dar neįgyvendinti. Redis turi atskirą pasirenkamą Compose failą. Neo4j migracijos yra `database/neo4j/migrations/`.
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
Įmonių ir sandėlių sąrašai, redagavimas ir sandėlių archyvavimas įgyvendinti.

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

## Papildomi įmonių ir sandėlių endpoint'ai

Visoms užklausoms reikia JWT. Sąrašus mato aktyvūs įmonės nariai;
redaguoti ir archyvuoti gali `Owner` arba `Admin`.

| Metodas | Kelias | Paskirtis |
|---|---|---|
| GET | `/api/v1/companies/mine` | Mano įmonių sąrašas su rolėmis |
| GET | `/api/v1/companies/{companyId}/warehouses` | Įmonės sandėlių sąrašas |
| PUT | `/api/v1/companies/{companyId}` | Atnaujinti įmonės profilį |
| PUT | `/api/v1/companies/{companyId}/warehouses/{warehouseId}` | Atnaujinti sandėlio pavadinimą ir adresą |
| DELETE | `/api/v1/companies/{companyId}/warehouses/{warehouseId}` | Archyvuoti sandėlį |

Sąrašai palaiko `page` (1–1000000) ir `pageSize` (1–100, numatyta 20).
Atsakymas: `{ "items": [], "page": 1, "pageSize": 20, "totalCount": 0 }`.
Rikiuojama pagal pavadinimą ir ID. Sandėlius galima filtruoti `search`
(pavadinimas / adresas, iki 200 simbolių) ir `status=Active` arba `Archived`.
Be status filtro rodomi abu statusai. Neteisingi filtrai grąžina `400`.

`PUT` priima tokius pačius laukus kaip atitinkamas sukūrimas ir grąžina `200`.
Tai viso redaguojamo profilio pakeitimas: neprivalomi įmonės laukai, jei nepateikti,
pašalinami. ID, savininkas ir sukūrimo data nesikeičia; sandėlio statusas per PUT
nekeičiamas. `DELETE` fiziškai netrina sandėlio ir jo istorijos, o pakeičia statusą į
`Archived`, grąžina `204`; pakartotinis archyvavimas grąžina tą patį rezultatą.
Svetimi objektai grąžina `404`, įmonės nariui be valdymo teisės rašymas grąžina `403`.
Naujų DB migracijų šiems endpoint'ams nereikia.

## Produktų ir išorinių partnerių katalogai

Visų kelių pradžia: `/api/v1/companies/{companyId}`. Reikalingas JWT ir aktyvi
narystė nurodytoje įmonėje. Skaityti gali visi aktyvūs nariai; kurti, redaguoti ir
archyvuoti šiame etape gali `Owner` ir `Admin`. Svetimi objektai grąžina `404`.

| Metodas | Kelio tęsinys | Paskirtis |
|---|---|---|
| POST | `/products` | Sukurti produktą, žaliavą ar komponentą |
| GET | `/products` | Produktų sąrašas |
| GET | `/products/{productId}` | Produkto detalės |
| PUT | `/products/{productId}` | Pakeisti produkto duomenis |
| DELETE | `/products/{productId}` | Archyvuoti produktą |
| POST | `/external-partners` | Sukurti privatų tiekėją arba klientą |
| GET | `/external-partners` | Partnerių sąrašas |
| GET | `/external-partners/{partnerId}` | Partnerio detalės |

Produkto POST ir PUT laukai:

```json
{
  "sku": "CPU-100",
  "name": "Procesorius",
  "productType": "Component",
  "unit": "pcs",
  "category": "Elektronika",
  "description": "Kompiuterių surinkimo komponentas"
}
```

`sku`, `name`, `productType` ir `unit` privalomi. SKU apkarpomas ir normalizuojamas
į didžiąsias raides, DB `tenantKey` apribojimas užtikrina jo unikalumą įmonėje net
lygiagrečių užklausų metu. Dubliuotas SKU grąžina `409`; kitoje įmonėje toks pats
SKU leidžiamas. Archyvuoto produkto SKU lieka rezervuotas. PUT pakeičia visus
redaguojamus laukus, neprivalomi nepateikti laukai pašalinami; ID, companyId,
createdAt ir status išlieka. DELETE pakeičia status į `Archived`, nepašalina
mazgo ar ryšių; pakartojus grąžina `204` nekeisdamas datos.

Produktų tipai: `RawMaterial`, `Component`, `FinishedProduct`.
Matavimo vienetai: `pcs`, `kg`, `g`, `l`, `ml`, `m`; konvertavimas neįgyvendintas.
Produkto vienetas nebekeičiamas, kai produktas panaudotas gavimo dokumente.

Išorinio partnerio POST laukai:

```json
{
  "name": "ChipFactory",
  "partnerType": "Supplier",
  "email": "supplier@example.com",
  "phone": "+37060000000",
  "address": "Vilnius",
  "registrationCode": "TEST-001"
}
```

Privalomi `name` ir `partnerType` (`Supplier`, `Customer`, `Both`). Partnerio
įrašas yra privatus: jis nesukuria registruotos įmonės, narystės ar teisės
bendrinti duomenis su kita įmone.

Abu sąrašai palaiko `page` (1–1000000), `pageSize` (1–100, numatyta 20),
`search` (iki 200 simbolių), `status` (`Active`, `Archived`). Produkto paieška
vykdoma pagal pavadinimą arba SKU, partnerio – pavadinimą. Papildomi filtrai:
`productType` produktams ir `partnerType` partneriams. Be filtro grąžinami visi
statusai. Atsakymas `{items, page, pageSize, totalCount}`; rikiuojama pagal
pavadinimą ir ID, puslapiuojama DB užklausoje. Netinkami laukai / filtrai – `400`.

Neo4j modelis: `(Company)-[:HAS_PRODUCT]->(Product)` ir
`(Company)-[:HAS_EXTERNAL_PARTNER]->(ExternalPartner)`; privatūs mazgai turi
`companyId`. `003_catalogs.cypher` automatiškai pritaikoma paleidžiant API ir
sukuria produktų / partnerių indeksus bei unikalumo apribojimus. Migracija
nekuria demonstracinių duomenų. Endpoint'ai pateikiami Swagger grupėje `Catalogs`.
Integraciniai scenarijai: `Tests/catalog_checks.py`, vykdomi per
`python3 Tests/auth_integration_checks.py`.

## Prekių priėmimas, partijos ir atsargos

Visų kelių pradžia `/api/v1/companies/{companyId}`; reikia JWT ir aktyvios narystės.
Kurti ir patvirtinti gavimus gali `Owner`, `Admin`, `PurchasingManager`,
`WarehouseWorker`; skaityti – visi aktyvūs įmonės nariai.

| Metodas | Kelio tęsinys | Paskirtis |
|---|---|---|
| POST | `/goods-receipts` | Sukurti gavimo juodraštį su 1–100 eilučių |
| GET | `/goods-receipts` | Gavimo dokumentų sąrašas |
| GET | `/goods-receipts/{receiptId}` | Dokumentas, eilutės ir sukurtų partijų ID |
| POST | `/goods-receipts/{receiptId}/confirm` | Patvirtinti gavimą vienoje transakcijoje |
| GET | `/batches` | Partijų sąrašas |
| GET | `/batches/{batchId}` | Partijos duomenys ir sandėlių likučiai |
| GET | `/inventory/balances` | Laisvi ir blokuoti partijų likučiai |
| GET | `/inventory/movements` | Atsargų pokyčių istorija |

Pavyzdiniai POST duomenys (`warehouseId`, `supplierId`, `productId` pakeiskite
savo įmonės aktyvių objektų UUID):

```json
{
  "warehouseId": "WAREHOUSE_UUID",
  "supplierId": "SUPPLIER_UUID",
  "receivedAt": "2026-12-01T10:00:00Z",
  "notes": "CPU priėmimas",
  "lines": [
    {
      "productId": "PRODUCT_UUID",
      "batchCode": "CPU-100",
      "sourceBatchCode": "SUPPLIER-LOT-123",
      "quantity": 500
    }
  ]
}
```

Pirmiausia sukurkite įmonę, sandėlį, produktą ir `Supplier` arba `Both` tipo
partnerį. Sukūrus gavimą grąžinamas `201` ir `Draft` dokumentas – atsargų dar nėra.
Patvirtinimas grąžina `200` ir `Confirmed` dokumentą; kiekvienoje eilutėje atsiranda
`batchId`. Sukuriama atskira partija, jos likutis sandėlyje ir teigiamas
`GoodsReceipt` atsargų judėjimas. Kartu įrašomi auditas bei vienas `goods_received`
outbox įvykis su eilutėmis, tiekėju ir sandėliu būsimai analitikai. ClickHouse
perdavimo worker šiame etape dar neįgyvendintas.

Patvirtinimas užrakina gavimo dokumentą iki transakcijos pabaigos. Pakartotinė
ar lygiagreti užklausa grąžina tą patį patvirtintą dokumentą nesukurdama papildomų
partijų, likučių, judėjimų ar įvykių. Kiekvienas gavimas turi savo partijų likučius;
perkėlimai tarp sandėlių dar neįgyvendinti. Gamybą, siuntas ir blokavimą aprašo žemiau esantis skyrius.

Prieš gavimą ir jo patvirtinimą tikrinami aktyvūs tos pačios įmonės sandėlis,
tiekėjas ir produktai. Svetimi arba neegzistuojantys objektai grąžina `404`;
archyvuoti objektai ar ne tiekėjo tipo partneris – `409`. Partijos vidinis
`batchCode` normalizuojamas į didžiąsias raides ir yra unikalus įmonėje;
tiekėjo `sourceBatchCode` gali kartotis. Konfliktas patvirtinimo metu grąžina `409`
ir atšaukia visą operaciją: dokumentas lieka `Draft`, dalinių atsargų nelieka.

Kiekiai turi būti teigiami, ne didesni nei 1 000 000 000, iki šešių skaičių po
kablelio. `pcs` priima tik sveikus kiekius (`422`, jei trupmeninis). Viduje kiekiai
saugomi sveikais mikrovienetais (`quantityMicros`, `availableMicros`, `blockedMicros`),
kad apskaita nepatirtų slankiojo kablelio paklaidų. API grąžina įprastus
`quantity`, `quantityCreated`, `availableQuantity`, `blockedQuantity`.
Produkto matavimo vienetas nebekeičiamas nuo pirmo jo panaudojimo gavimo juodraštyje
(`409`); pavadinimą, kategoriją ir aprašymą vis dar galima redaguoti.

Sąrašai turi `page`, `pageSize` ir `{items, page, pageSize, totalCount}` atsakymą.
Gavimai filtruojami `warehouseId`, `status=Draft|Confirmed`; partijos – `productId`,
`search` pagal vidinį / tiekėjo partijos kodą; likučiai ir judėjimai – `warehouseId`,
`productId`. Paieška iki 200 simbolių; `page` 1–1000000, `pageSize` 1–100.

Schema automatiškai pritaikoma iš `004_inventory.cypher` paleidžiant API.
Swagger grupė: **Inventory & Goods Receipts**. Užklausų pavyzdžiai yra
`backend/SupplyTrace.Api/SupplyTrace.Api.http`. Integraciniai scenarijai
`Tests/inventory_checks.py` paleidžiami kartu su `Tests/auth_integration_checks.py`;
jie tikrina juodraštį be atsargų, lygiagretų patvirtinimą, rollback, kiekius,
archyvavimo patikrą ir įmonių izoliaciją.

Užrakinimo principas: [Neo4j concurrent data access](https://neo4j.com/docs/operations-manual/current/database-internals/concurrent-data-access/).

## BOM, gamyba, siuntos ir kokybės atsekamumas

Visų žemiau esančių kelių pradžia `/api/v1/companies/{companyId}`; reikia JWT ir
aktyvios narystės. Naudotojo pasirinktas ID nesuteikia prieigos prie kitos įmonės.
Swagger grupės: **BOM**, **Production**, **Shipments**, **Quality & Traceability**,
**Dashboard**. Pavyzdžiai pateikti `SupplyTrace.Api.http`.

| Metodas | Kelio tęsinys | Paskirtis |
|---|---|---|
| POST | `/products/{productId}/bom-versions` | Sukurti nekintamą BOM versiją |
| GET | `/products/{productId}/bom-versions` | BOM versijos su puslapiavimu |
| GET | `/products/{productId}/bom-versions/{versionId}` | BOM komponentai ir kiekiai |
| POST | `/production-orders` | Gamybos juodraštis |
| GET | `/production-orders` | Gamybos užsakymų sąrašas |
| GET | `/production-orders/{orderId}` | Užsakymas, panaudota BOM ir sunaudotos partijos |
| POST | `/production-orders/{orderId}/complete` | Atominis komponentų nurašymas ir gamybos rezultatas |
| POST | `/production-orders/{orderId}/cancel` | Atšaukti tik juodraštį |
| POST | `/shipments` | Siuntos juodraštis su konkrečiomis partijomis |
| GET | `/shipments` | Siuntų sąrašas |
| GET | `/shipments/{shipmentId}` | Siunta su eilutėmis |
| POST | `/shipments/{shipmentId}/dispatch` | Atomiškai išsiųsti ir nurašyti atsargas |
| POST | `/shipments/{shipmentId}/deliver` | Užregistruoti pristatymą |
| POST | `/shipments/{shipmentId}/cancel` | Atšaukti tik juodraštį |
| POST | `/quality-incidents` | Registruoti defektą ir pažymėti šakninę partiją `Defective` |
| GET | `/quality-incidents` | Incidentų sąrašas |
| GET | `/quality-incidents/{incidentId}` | Incidento duomenys |
| GET | `/batches/{batchId}/impact` | Kelių lygių downstream poveikio analizė |
| GET | `/batches/{batchId}/upstream` | Partijos kilmė |
| POST | `/batches/{batchId}/block-impact` | Iš naujo apskaičiuoti poveikį ir blokuoti likučius |
| GET | `/dashboard` | Spartinama įmonės suvestinė |

BOM ir gamybą valdo `Owner`, `Admin`, `ProductionWorker`; siuntas – `Owner`,
`Admin`, `LogisticsWorker`; incidentus ir blokavimą – `Owner`, `Admin`,
`QualityManager`. Skaityti leidžiama visiems aktyviems įmonės nariams.
Sąrašai turi `page`, `pageSize`, `{items, totalCount, page, pageSize}`; gamybos,
siuntų ir incidentų sąrašams galima perduoti atitinkamą `status` filtrą.

### Gamybos taisyklės

BOM kūrimo JSON: `{"components":[{"productId":"UUID","quantity":1}]}`.
Kiekis nurodo komponento vienetus vienam išvesties produkto vienetui.
Leidžiama 1–100 skirtingų komponentų; produktas negali naudoti pats savęs.
BOM versija nekintama nuo sukūrimo; pakeitimui kuriama kita versija.
Vienas produktas gali būti kelių kitų produktų komponentas. `RawMaterial`
produktui gamybos BOM nekuriama. BOM naudoja matavimo vienetų kopijas;
produktų, naudojamų BOM ar partijose, vienetai nebekeičiami.

Gamybos juodraščio JSON:

```json
{"productId":"OUTPUT_PRODUCT_UUID","bomVersionId":"BOM_UUID","quantity":100}
```

Užbaigimo JSON:

```json
{
  "destinationWarehouseId":"WAREHOUSE_UUID",
  "outputBatchCode":"PC-200",
  "consumptions":[
    {"batchId":"CPU_BATCH_UUID","warehouseId":"WAREHOUSE_UUID","quantity":100}
  ]
}
```

Jei BOM turi daugiau komponentų, būtina pateikti juos visus. Tos pačios rūšies
komponentą galima paimti iš kelių partijų / sandėlių, tačiau jų kiekių suma turi
**tiksliai** atitikti BOM ir užsakymo kiekį. Trūkstami / pertekliniai komponentai
atmetami (`422`), nepakankami arba blokuoti likučiai – `409`. Kiekiai apskaitomi
sveikais mikrovienetais; daugybos rezultatas turi būti tiksliai atvaizduojamas
šešių skaičių po kablelio tikslumu. `pcs` visada reikalauja sveikų kiekių.

Gamyba vienoje transakcijoje sumažina komponentų likučius, sukuria jų judėjimus,
naują partiją ir jos likutį, kilmės ryšius, auditą ir outbox įvykį. Ryšiai:
`(ProductionOrder)-[:USES_BOM]->(BomVersion)`,
`(ProductionOrder)-[:CONSUMED {quantityMicros, warehouseId}]->(Batch)`,
`(ProductionOrder)-[:PRODUCED]->(Batch)` ir
`(output:Batch)-[:DERIVED_FROM {quantityMicros}]->(input:Batch)`.
Klaida bet kuriame žingsnyje atšaukia viską. Pakartotas užbaigimas grąžina tą
patį `Completed` užsakymą ir papildomai nenurašo atsargų. Būsenos:
`Draft → Completed` arba `Draft → Cancelled`.

### Siuntų taisyklės

Siuntos kūrimo JSON:

```json
{
  "warehouseId":"WAREHOUSE_UUID",
  "recipientId":"CUSTOMER_UUID",
  "lines":[{"batchId":"PC_BATCH_UUID","quantity":40}]
}
```

Gavėjas turi būti aktyvus `Customer` arba `Both`. 1–100 eilučių turi nurodyti
skirtingas konkrečias partijas. Juodraštis atsargų nerezervuoja; jos tikrinamos
ir nurašomos išsiunčiant. Būsenos `Draft → Dispatched → Delivered` arba
`Draft → Cancelled`. Pristatymas nurašymo nekartoja. Išsiųstos siuntos atšaukimas
atmetamas (`409`): prekių grąžinimo procesas dar neįgyvendintas. Gavėjo pavadinimas
išsaugomas siuntoje kaip istorinis momentinis duomuo. Šiame etape gavėjas yra
privatus išorinis partneris, ne kitos registruotos įmonės perdavimas.

### Poveikio analizė ir blokavimas

Incidento JSON: `{"batchId":"CPU_BATCH_UUID","reason":"Defekto priežastis"}`.
Incidentas pažymi šakninę partiją `Defective`; jos nebegalima naudoti gamyboje ar
siųsti. Išvestinėms partijoms ir likučiams blokuoti kviečiamas `block-impact`.
Analizė grąžina šakninę partiją, unikalų potencialiai paveiktų partijų sąrašą,
laisvus / blokuotus sandėlių likučius, išsiųstas / pristatytas siuntas bei gavėjus,
ir `{nodes, edges}` grafą. Grįžtamojoje `upstream` analizėje pateikiami komponentų
kilmės mazgai. Visi mazgai ir ryšiai apriboti aktyvia įmone.

Tai **potencialus** poveikis: jei vienai gamybos partijai panaudotos kelios
komponentų partijos, visa išvesties partija laikoma potencialiai paveikta.
Partija, pasiekiama keliais keliais, rodoma vieną kartą. Skirtingų produktų ar
gamybos lygių kiekiai nesumuojami į klaidinantį bendrą vienetų skaičių.

Ribos: `maxDepth` 1–10 (numatyta 10), `maxNodes` 1–1000 (numatyta 300), iki 4000
ryšių. Ribos ar per didelis vieno žingsnio rezultatas pažymimi `truncated=true`;
tokios analizės negalima laikyti išsamia. Blokavimas iš naujo skaičiuojamas Neo4j
transakcijoje su 10 lygių / 1000 mazgų ribomis; jei rezultatas ribotas, grąžinamas
`409` ir niekas neblokuojama. Blokuojant laisvas kiekis perkeliamas į blokuotą,
partijos pažymimos `Blocked` (šakninė `Defective` būsena išlieka), kuriami judėjimai.
Pakartotas blokavimas tų pačių kiekių neperkelia antrą kartą. Blokavimo atšaukimas,
atšaukimų bylos ir pranešimai partneriams dar neįgyvendinti.

### Redis paleidimas ir cache

Jei Redis jau įdiegtas, paleiskite jo servisą arba `redis-server --port 6379`.
Pasirenkama Docker alternatyva, nepriklausanti nuo Neo4j Desktop:

```bash
docker compose -f docker-compose.redis.yml up -d
```

API nustatymai `appsettings.json`:

```json
"Redis": {"Enabled":true,"Configuration":"localhost:6379","TtlSeconds":60}
```

Nustatymus galima pakeisti aplinkos kintamaisiais `Redis__Configuration`,
`Redis__Enabled`, `Redis__TtlSeconds`. Slaptažodį turinti konfigūracija laikoma
user secrets arba aplinkoje, ne Git. Galiojimas konfigūruojamas 1–300 sekundžių.

Poveikio / kilmės analizė ir dashboard realiai saugomi Redis. Atsakyme ir
`X-Cache` antraštėje pateikiama `MISS`, `HIT` arba `BYPASS`. Redis sutrikimas
nesustabdo Neo4j skaitymo ar atsargų operacijų. Leidimai tikrinami prieš cache
skaitymą. Raktuose yra įmonės ID, partijos ID, kryptis, analizės ribos ir įmonės
`graphVersion`. Duomenų pakeitimai transakcijoje padidina versiją, todėl seni
rezultatai nebenaudojami; senus raktus pašalina TTL. Tiesioginiams pakeitimams per
Neo4j Query įrankį šis invalidavimas negalioja – tokiu atveju reikia sulaukti TTL
arba padidinti įmonės `graphVersion`.

Operaciniai pakeitimai serializuojami įmonės mazgo užraktu ir versijos atnaujinimu.
Tai paprastas teisingumą užtikrinantis sprendimas šio projekto apimčiai; labai
aktyvioms įmonėms vėliau galima pereiti prie smulkesnių atsargų užraktų. Skirtingų
įmonių operacijos naudoja skirtingus užraktus. Redis nėra atsargų tiesos šaltinis.

`005_workflows.cypher` automatiškai pritaikoma paleidžiant API. Frontend formos,
ClickHouse worker ir tarpįmoninis duomenų bendrinimas šiame etape dar neįgyvendinti.

### Visos eigos testai

`Tests/workflow_checks.py` automatiškai vykdomas per
`python3 Tests/auth_integration_checks.py`. Reikia Neo4j; Redis neprivalomas,
bet cache testams jis turi veikti. Su `TEST_EXPECT_REDIS=1` tikrinami realūs
`MISS/HIT`, su `TEST_EXPECT_BYPASS=1` – atsarginis skaitymas neveikiant Redis.
`TEST_CACHE_TTL_SECONDS` leidžia patikrinti galiojimo pabaigą (naudoti kartu su
tokios pačios reikšmės `Redis__TtlSeconds`). Testai sukuria sintetinius duomenis.
Tikrinami ir lygiagretūs patvirtinimai / siuntimai, neigiami likučiai, visos
transakcijos rollback, nekintamos BOM versijos, kelių lygių grafas su keliais
keliais į tą pačią partiją, įmonių izoliacija ir blokuotų partijų draudimai.
