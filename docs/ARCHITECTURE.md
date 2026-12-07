# Faktinė architektūra

```mermaid
flowchart LR
    Client[Swagger / React frontend] --> API[SupplyTrace.Api]
    API --> Stores[Infrastructure saugyklos]
    Stores --> Neo[(Neo4j)]
    API --> Cache[QueryCache]
    Cache --> Redis[(Redis)]
    Worker[AnalyticsWorker] --> Neo
    Worker --> CH[(ClickHouse)]
    API --> CH
```

API ir Infrastructure yra veikiantys .NET 10 projektai. Domain/Application direktorijos dar nėra savarankiški verslo sluoksniai. DTO, HTTP ir autentifikacijos registracija yra API; Cypher, taisyklės bei transakcijos daugiausia yra Infrastructure `*Store` klasėse. `WorkflowStore` padalinta į partial failus pagal sritis. Tai svarbu planuojant refaktoringą: katalogų struktūra pati savaime nereiškia įgyvendintos Clean Architecture.

## Užklausos ir izoliacija

JWT turi user `sub` ir sesijos `jti`; tikrinama parašas, HS256, issuer, audience, galiojimas ir Neo4j sesijos būsena. Logout atšaukia dabartinę sesiją. Įmonė parenkama `/companies/{companyId}`. Narystės MEMBER_OF `roles` rinkinys yra autoritetingas; senas `role` išlaikomas kaip prioritetinės rolės santrauka. Teisės sudedamos iš visų rolių ir tikrinamos DB, ne visam laikui užfiksuojamos JWT. Write autorizacija tikrinama jau įgijus įmonės užraktą.

Privačius objektus skaito jų įmonės nariai; nepasiekiami objektai slepiami 404, nepakankama teisė operacijai grąžina 403. Partnerystė nesuteikia bendros prieigos prie kitos įmonės katalogų ar kilmės grafo. TransferLink ir notifications naudoja ribotų laukų sąrašą; `dedupKey` negrąžinamas. Šių ribų, atšauktos narystės ir visų ne Owner rolių matrica patikrinta suite.

Owner/Admin valdo įmonę, katalogus, narius ir partnerystes. Priėmimą gali PurchasingManager/WarehouseWorker; pervežimus WarehouseWorker; gamybą ProductionWorker; siuntas LogisticsWorker; kokybę QualityManager. Owner/Admin turi ir šias operacines teises. Viewer skaito įmonės duomenis. Partnerių sąrašai, auditas ir outbox administracinė būsena skirti Owner/Admin.

## Transakcijos ir konkurencija

Neo4j operacinė transakcija apima dokumento būseną, likučių pakeitimus, ledger bei susijusį audit/outbox. `OperationsDb.LockCompanyAsync` įgyja įmonės mazgo rašymo užraktą laikina set/remove savybe. Tikras pakeitimas atskirai didina `Company.graphVersion` per `InvalidateAsync` / `EventAsync`; vien užrakto įgijimas cache neinvaliduoja. Tai serializuoja tos įmonės operacijas; skirtingos įmonės gali veikti atskirai. Tai nėra Redis distributed lock.

Draft nerezervuoja atsargų. Confirm/complete/dispatch iš naujo tikrina prieinamumą. Pakartotinai patvirtintas dokumentas grąžina esamą rezultatą be dvigubo nurašymo. Patikrinti du lygiagretūs pervežimai ir mišri production / dispatch / transfer konkurencija prieš tą patį likutį, rollback ir pakartojimas. Administraciniai GET naudoja read transakcijas; pakartoti confirm / complete / dispatch / deliver / block / unblock no-op išsaugo graphVersion ir cache HIT.

Viešą kiekių serializaciją tvarko `PublicDictionaryConverter`: mikrovienetai konvertuojami į decimal, vidiniai raktai ir `*Micros` negrąžinami. Tai taikoma ir cache įrašymui. Cache prefiksas `st:v2` atskiria seną formatą. OpenAPI atsakymų modeliai yra `Dtos/Responses.cs`; metodų / išteklių schemos ir ProblemDetails aprašomi `ApiResponseOperationFilter`. Katalogų / įmonių CRUD įrašo auditą toje pačioje transakcijoje.

## Cache

`Redis/QueryCache.cs` įgyvendina cache-aside impact, upstream ir operaciniam dashboard. Prieš cache tikrinamos prieigos teisės. Raktas apima įmonę, graphVersion ir užklausos parametrus; pasikeitus grafui senos reikšmės nebeskaitomos ir pasibaigia pagal TTL. Numatyta 60 s, leidžiama 1–300 s.

Atsakymo `cache.status` ir `X-Cache` rodo HIT, MISS arba BYPASS. Neveikiant Redis skaičiuojama iš Neo4j. Tiesioginės Cypher modifikacijos už API ribų invalidacijos neužtikrina. `/dashboard` yra Neo4j operaciniai rodikliai, ne ClickHouse dashboard.

## Outbox ir analitika

Operacinis įvykis įrašomas Neo4j transakcijoje. Hosted worker paima iki 100 įrašų, užrakina ir pakartotinai patikrina claim, skiria Processing lease ir siunčia į ClickHouse. Numatyta lease 30 s, ciklas 1000 ms, exponential retry riba 300 s; raktai `ClickHouse:LeaseSeconds`, `RetryMaxSeconds`, `PollMilliseconds`. Sėkmė žymi Delivered; laikina siuntimo klaida grąžina Pending su nextAttemptAt. Nutrūkus procesui Processing lease gali perimti kitas worker.

Tai **at-least-once**, ne paskirstyta exactly-once transakcija. Stabilus event ID ir ClickHouse ReplacingMergeTree su `FINAL` raportuose valdo pakartotinį INSERT. Tikras proceso nutraukimas po INSERT prieš Delivered, lease expiry / recovery ir du konkuruojantys worker patikrinti. Testinis atskiras .NET harness paveldi worker ir nutraukia tik savo procesą; produkciniame API nėra fault konfigūracijos ar pump endpointo.

Payload parsinamas ir validuojamas kiekvienam įvykiui atskirai. Netinkama JSON / schema / quantity / UUID / laiko reikšmė tampa DeadLetter su klaidos klasės lastError ir išsaugota originalia metadata. Kiti geri paketo įvykiai pristatomi. Owner/Admin gali peržiūrėti savo įmonės santrauką ir audituojamai replay su tuo pačiu arba pataisytu payload; replay nekuria rekursinio outbox įvykio. Payload ir lease per santraukos API neskelbiami.

Analitika gali vėluoti, o ClickHouse gedimas neatšaukia priėmimo ar gamybos; tai patikrinta realiai sustabdžius ClickHouse. `/health/ready` reikalauja ClickHouse ir gali inicijuoti jo schemą. Metadata turi `schemaVersion:1`. Priėmimai naudoja objektą su `lines`, raportai skaito ir senus masyvus. Atskirame `/analytics/dashboard` ClickHouse skaičiuoja laikotarpio įvykių rodiklius; `/dashboard` lieka Neo4j operacinė suvestinė. Demo istorija turi `isSynthetic:true`; JSON ir CSV raportai ją atmeta, nebent pateiktas `includeSynthetic=true`.

## Migracijos ir atkuriamumas

Starto migratorius tikrina `SchemaMigration` žurnalą ir normalizuoto failo SHA-256. Ta pati migracija nebevykdoma; pakeistas pritaikytas failas stabdo startą. Schema DDL atskirta nuo duomenų transakcijos, o duomenų dalis ir žurnalo įrašas atliekami atomiškai su konkurencijos patikra. Windows / Linux checksum suderinamumas, idempotencija ir pakeisto failo atmetimas patikrinti. NuGet lock failai bei Docker locked restore stabilizuoja priklausomybes. Vienos komandos demo ir pilna konteinerio / host suite naudoja atskirus Compose projektus.

## Partnerių perspėjimai

Incidento poveikis skaičiuojamas įmonės viduje, tada per patvirtintus TransferLink ir aktyvios sutikimo versijos partnerystes perduodamas į susijusias įmones. Vidinis `QualityExposure` saugo rizikos kilmę vėlyvam perskaičiavimui; jo nėra partnerio API atsakymuose. Tvirtinant vėlyvą link ieškoma aktyvių upstream incidentų ir gautų rizikų, tada perspėjimas sklinda ir jau egzistuojančiais downstream link. Vidinis propagavimas nesuteikia iniciatoriui svetimo grafo. Dedup remiasi rizikos ir link kombinacija; žingsnių limitas 1000. Pakartotas atviras tos pačios partijos / priežasties incidentas grąžina esamą įrašą. Partnerio atsargos automatiškai neblokuojamos.

Kiekvienas naujas partnership prašymas padidina `generation`. Link saugo `partnershipGeneration`. Revoke visam laikui pažymi ankstesnius link Revoked ir atlaisvina aktyvių eilučių reservation raktus; naujas approve jų neatgaivina. Reikia naujo pasiūlymo ir gavėjo patvirtinimo. Abi eilutės validuojamos prieš rezervuojant – negalima rezervuoti svetimos trečios įmonės receipt UUID. Seni line ID lieka istorijoje, unikalūs yra tik aktyvių rezervacijų raktai.

## Eksploatavimo ribos

Auth rate limit yra proceso atmintyje (20/min/IP), ne paskirstytas. CI workflow vykdo pilną patikrą ir išsaugo atrinktus logus push / PR metu; šiame darbe patvirtintas vietinis lygiavertis paleidimas, ne GitHub-hosted run. Viešas deployment, reverse proxy, HA, backup/restore automatizacija ir stebėsenos sistema yra už sutartos universiteto backend apimties. Compose Development skirtas vietinei demonstracijai.

## Frontend

`frontend/` turi Vite + React + TypeScript aplikaciją. SessionProvider tvarko tab sesiją, Bearer užklausas ir 401; API client išskleidžia ProblemDetails. App parenka aktyvią įmonę ir hash navigaciją, DashboardPage skaito operacinį dashboard, CatalogPage tvarko produktus / sandėlius. Vite development proxy persiunčia API į pasirinktą backend. Klientinis rolių rodymas nekeičia serverio autorizacijos. Detalės – [frontend README](../frontend/README.md).

Pilna operacinė dalis naudoja `OperationsPage` ir deklaratyvų `features/operations.ts` veiksmų / formų aprašą. `Workspace` turi puslapiuojamus pasirinkimus, eilutes ir dokumentų peržiūras. `References` įmonės kontekste išsprendžia privačių nuorodų pavadinimus ir vienodų užklausų Promise cache; jis neišlieka tarp įmonės ekranų ar sesijų. `TracePage` braižo tikrą SVG grafą, `AnalyticsPage` skaito ClickHouse ir atsisiunčia CSV blob, `SharingPage` valdo sutikimą bei kvietimo priėmimą. Statuso perėjimus ir atsargų teisingumą visais atvejais patikrina backend.
