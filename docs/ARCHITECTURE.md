# Faktinė architektūra

```mermaid
flowchart LR
    Client[Swagger / būsimas frontend] --> API[SupplyTrace.Api]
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

JWT turi user `sub` ir sesijos `jti`; tikrinama parašas, HS256, issuer, audience, galiojimas ir Neo4j sesijos būsena. Logout atšaukia dabartinę sesiją. Įmonė parenkama `/companies/{companyId}`. Narystė yra aktyvus MEMBER_OF su viena role, ne token viduje užfiksuotas visam laikui leidimų sąrašas.

Privačius objektus skaito jų įmonės nariai; nepasiekiami objektai slepiami 404, nepakankama teisė operacijai gali grąžinti 403. Partnerystė nesuteikia bendros prieigos prie kitos įmonės katalogų ar kilmės grafo. TransferLink atsakyme naudojamas ribotų laukų sąrašas. Šių ribų pilna dabartinė regresija dar būtina.

Owner/Admin valdo įmonę, katalogus, narius ir partnerystes. Priėmimą gali PurchasingManager/WarehouseWorker; pervežimus WarehouseWorker; gamybą ProductionWorker; siuntas LogisticsWorker; kokybę QualityManager. Owner/Admin turi ir šias operacines teises. Viewer skaito įmonės duomenis. Partnerių sąrašai, auditas ir outbox administracinė būsena skirti Owner/Admin.

## Transakcijos ir konkurencija

Neo4j operacinė transakcija apima dokumento būseną, likučių pakeitimus, ledger bei susijusį audit/outbox. `OperationsDb.LockCompanyAsync` didina `Company.graphVersion` ir įgyja įmonės mazgo rašymo užraktą. Tai serializuoja tos įmonės operacijas; skirtingos įmonės gali veikti atskirai. Tai nėra Redis distributed lock.

Draft nerezervuoja atsargų. Confirm/complete/dispatch iš naujo tikrina prieinamumą. Pakartotinai patvirtintas dokumentas turi grąžinti esamą rezultatą be dvigubo nurašymo. Dabartinę visų kelių konkurenciją dar reikia patvirtinti testais. Kai kurie nauji administraciniai GET taip pat naudoja write helper ir padidina graphVersion – nereikalingos invalidacijos spraga.

## Cache

`Redis/QueryCache.cs` įgyvendina cache-aside impact, upstream ir operaciniam dashboard. Prieš cache tikrinamos prieigos teisės. Raktas apima įmonę, graphVersion ir užklausos parametrus; pasikeitus grafui senos reikšmės nebeskaitomos ir pasibaigia pagal TTL. Numatyta 60 s, leidžiama 1–300 s.

Atsakymo `cache.status` ir `X-Cache` rodo HIT, MISS arba BYPASS. Neveikiant Redis skaičiuojama iš Neo4j. Tiesioginės Cypher modifikacijos už API ribų invalidacijos neužtikrina. `/dashboard` yra Neo4j operaciniai rodikliai, ne ClickHouse dashboard.

## Outbox ir analitika

Operacinis įvykis įrašomas Neo4j transakcijoje. Hosted worker paima iki 100 įrašų, skiria 30 s Processing lease ir siunčia į ClickHouse. Sėkmė žymi Delivered; klaida grąžina Pending ir atideda pakartojimą. Backoff pagal dabartinę formulę išauga iki 256 s; ciklas tikrina maždaug kas sekundę.

Tai **at-least-once**, ne paskirstyta exactly-once transakcija. Stabilus event ID ir ClickHouse ReplacingMergeTree su `FINAL` raportuose skirti dubliavimui suvaldyti. Gedimo po INSERT prieš Delivered scenarijus dar nepatvirtintas. Netinkama vieno įvykio metadata gali užlaikyti paketą; dead-letter nėra.

Analitika gali vėluoti, o ClickHouse gedimas neturi atšaukti priėmimo ar gamybos. `/health/ready` reikalauja ClickHouse ir gali inicijuoti jo schemą. Katalogų ir impact analizės įvykiai papildyti; metadata turi `schemaVersion:1`. Priėmimai naudoja objektą su `lines`, raportai skaito ir senus masyvus. Atskirame `/analytics/dashboard` ClickHouse skaičiuoja laikotarpio įvykių rodiklius; `/dashboard` lieka Neo4j operacinė suvestinė. Tikslių skaičių ir legacy duomenų scenarijai patikrinti, gedimų / dubliavimo atsparumo darbai lieka backlog.

## Partnerių perspėjimai

Incidento poveikis skaičiuojamas įmonės viduje, tada per patvirtintus TransferLink ir aktyvias partnerystes perduodamas į susijusias įmones. Vidinis propagavimas nesuteikia iniciatoriui svetimo grafo. Pranešimų dedup remiasi incidento ir link kombinacija; bendras žingsnių limitas 1000. Partnerio atsargos automatiškai neblokuojamos – jis gauna perspėjimą.

## Eksploatavimo ribos

Auth rate limit yra proceso atmintyje (20/min/IP), ne paskirstytas. Nėra paruošto viešo deployment, reverse proxy, HA, CI, backup/restore automatizacijos ar stebėsenos sistemos. Compose Development skirtas vietinei demonstracijai. Daugumos šių priemonių nereikia minimaliai kurso demonstracijai, bet jų buvimo dokumentacija neturi numanyti.
