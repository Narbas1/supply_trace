# API katalogas

Bazė: `http://localhost:5000/api/v1`. Swagger: `/swagger`, OpenAPI JSON: `/swagger/v1/swagger.json` (Development). Šis katalogas sudarytas iš endpoint registracijų 2026-12-06; tai nėra dabartinių integracinių testų PASS protokolas.

## Bendras kontraktas

Visi maršrutai, išskyrus register/login ir health, reikalauja `Authorization: Bearer <accessToken>`. Įmonę pasirenka `companyId` URL; `X-Company-Id` nenaudojamas. JSON laukų vardai camelCase. UUID pavyzdžiuose pakeisti realiais iš API atsakymų.

GET paprastai leidžiamas aktyviems įmonės nariams. Išimtys: members, invitations, partnerystės prašymų / partnerių sąrašai, audit ir outbox būsena – Owner/Admin. Įmonės kūrimui pakanka prisijungti. Įmonės / sandėlių / produktų / partnerių keitimas – Owner/Admin. Priėmimas: papildomai PurchasingManager ir WarehouseWorker; pervežimai: WarehouseWorker; gamyba ir BOM: ProductionWorker; siuntos: LogisticsWorker; kokybė ir recalls: QualityManager. Partnerystes / link valdo Owner/Admin. Globalių pranešimų ir kvietimo priėmimo teisės vertinamos pagal konkretų vartotoją.

Įprasti kodai: 200 skaitymui ir daliai veiksmų; 201 senesniems kūrimo endpointams; 204 logout, archyvavimui / pašalinimui ir pranešimo perskaitymui; 400 netinkamas body/query; 401 netinkamas JWT; 403 nepakankama rolė; 404 neprieinamas / nerastas objektas; 409 konfliktas ar neleistina būsena; 422 daliai verslo validacijų; 429 auth limit; 503 nepasiekiama analitika. Klaidos daugiausia ProblemDetails / ValidationProblemDetails. Ne visi endpointai turi vienodus atsakymų DTO, todėl tikslią konkrečios operacijos formą tikrinti kode ir Swagger.

Sąrašų puslapiavimas, kur numatytas: `page=1`, `pageSize=20`, ribos 1–1 000 000 ir 1–100. Ne visi sąrašai turi vienodus filtrus. Produkto, sandėlio, partnerio ir partijos sąrašuose yra paieškos / srities filtrai; workflow sąrašuose – statusas. Nėra universalaus sort parametro. Filtrų tikslios signatūros pateiktos susietuose endpoint failuose.

## Maršrutai

Lentelėse `C` reiškia `/api/v1/companies/{companyId}`; UUID route constraint `:guid` praleistas tik skaitomumui. Metodai surašyti atskirai, kad būtų aiški faktinė aprėptis.

### Autentifikacija

Šaltinis: [AuthEndpoints.cs](../backend/SupplyTrace.Api/Endpoints/AuthEndpoints.cs).

| Metodas | Kelias |
| --- | --- |
| POST | `/api/v1/auth/register` |
| POST | `/api/v1/auth/login` |
| GET | `/api/v1/auth/me` |
| POST | `/api/v1/auth/logout` |

### Įmonės ir sandėliai

Šaltinis: [CompanyWarehouseEndpoints.cs](../backend/SupplyTrace.Api/Endpoints/CompanyWarehouseEndpoints.cs).

| Metodas | Kelias |
| --- | --- |
| GET | `/api/v1/companies/mine` |
| GET | `/api/v1/companies/{companyId}/warehouses` |
| PUT | `/api/v1/companies/{companyId}` |
| PUT | `/api/v1/companies/{companyId}/warehouses/{warehouseId}` |
| DELETE | `/api/v1/companies/{companyId}/warehouses/{warehouseId}` |
| POST | `/api/v1/companies` |
| GET | `/api/v1/companies/{companyId}` |
| POST | `/api/v1/companies/{companyId}/warehouses` |
| GET | `/api/v1/companies/{companyId}/warehouses/{warehouseId}` |

### Katalogai

Šaltinis: [CatalogEndpoints.cs](../backend/SupplyTrace.Api/Endpoints/CatalogEndpoints.cs).

| Metodas | Kelias |
| --- | --- |
| POST | `C/products` |
| GET | `C/products` |
| GET | `C/products/{productId}` |
| PUT | `C/products/{productId}` |
| DELETE | `C/products/{productId}` |
| POST | `C/external-partners` |
| GET | `C/external-partners` |
| GET | `C/external-partners/{partnerId}` |

### Priėmimas ir atsargos

Šaltinis: [InventoryEndpoints.cs](../backend/SupplyTrace.Api/Endpoints/InventoryEndpoints.cs).

| Metodas | Kelias |
| --- | --- |
| POST | `C/goods-receipts` |
| GET | `C/goods-receipts` |
| GET | `C/goods-receipts/{receiptId}` |
| POST | `C/goods-receipts/{receiptId}/confirm` |
| GET | `C/batches` |
| GET | `C/batches/{batchId}` |
| GET | `C/inventory/balances` |
| GET | `C/inventory/movements` |

### Gamyba, siuntos ir atsekamumas

Šaltinis: [WorkflowEndpoints.cs](../backend/SupplyTrace.Api/Endpoints/WorkflowEndpoints.cs).

| Metodas | Kelias |
| --- | --- |
| POST | `C/products/{productId}/bom-versions` |
| GET | `C/products/{productId}/bom-versions` |
| GET | `C/products/{productId}/bom-versions/{versionId}` |
| POST | `C/production-orders` |
| GET | `C/production-orders` |
| GET | `C/production-orders/{orderId}` |
| POST | `C/production-orders/{orderId}/complete` |
| POST | `C/production-orders/{orderId}/cancel` |
| POST | `C/shipments` |
| GET | `C/shipments` |
| GET | `C/shipments/{shipmentId}` |
| POST | `C/shipments/{shipmentId}/dispatch` |
| POST | `C/shipments/{shipmentId}/deliver` |
| POST | `C/shipments/{shipmentId}/cancel` |
| POST | `C/quality-incidents` |
| GET | `C/quality-incidents` |
| GET | `C/quality-incidents/{incidentId}` |
| GET | `C/batches/{batchId}/impact` |
| GET | `C/batches/{batchId}/upstream` |
| POST | `C/batches/{batchId}/block-impact` |
| GET | `C/dashboard` |

### Narystės, pervežimai, recalls, partnerystės ir analitika

Šaltinis: [CompletionEndpoints.cs](../backend/SupplyTrace.Api/Endpoints/CompletionEndpoints.cs).

| Metodas | Kelias |
| --- | --- |
| POST | `/api/v1/invitations/{token}/accept` |
| GET | `/api/v1/notifications` |
| POST | `/api/v1/notifications/{id}/read` |
| POST | `C/invitations` |
| GET | `C/invitations` |
| GET | `C/members` |
| PATCH | `C/members/{memberId}/roles` |
| DELETE | `C/members/{memberId}` |
| PUT | `C/external-partners/{partnerId}` |
| DELETE | `C/external-partners/{partnerId}` |
| POST | `C/inventory/transfers` |
| GET | `C/inventory/transfers` |
| GET | `C/inventory/transfers/{id}` |
| POST | `C/inventory/transfers/{id}/confirm` |
| POST | `C/recalls` |
| GET | `C/recalls` |
| GET | `C/recalls/{id}` |
| POST | `C/recalls/{id}/actions` |
| PATCH | `C/recalls/{id}/actions/{actionId}` |
| POST | `C/recalls/{id}/resolve` |
| POST | `C/quality-incidents/{id}/close` |
| POST | `C/batches/{id}/unblock` |
| POST | `C/partners/requests` |
| GET | `C/partners/requests` |
| GET | `C/partners` |
| POST | `C/partners/requests/{id}/approve` |
| POST | `C/partners/requests/{id}/reject` |
| POST | `C/partners/requests/{id}/revoke` |
| POST | `C/transfers/links` |
| POST | `C/transfers/links/{id}/approve` |
| GET | `C/transfers/links/{id}` |
| GET | `C/notifications` |
| GET | `C/audit-logs` |
| GET | `C/analytics/{report}` |
| GET | `C/analytics/export` |
| GET | `C/analytics/outbox` |

### Health

| Metodas | Kelias | Paskirtis |
| --- | --- | --- |
| GET | `/health` | Procesas gyvas |
| GET | `/health/neo4j` | Neo4j healthcheck |
| GET | `/health/ready` | Neo4j + ClickHouse readiness, Redis informacinė būsena |

Nėra specifikacijoje galimų alternatyvių `/company`, `/traceability/batches/...` ar `/partners/{id}/revoke` alias. Naudoti aukščiau esančius realius kelius. `analytics/export` ir `analytics/outbox` yra statiniai keliai, ne raportų pavadinimai.

## Pagrindiniai request body

| Operacija | Laukai |
| --- | --- |
| Company POST/PUT | name, email; registrationCode, phone, description pasirenkami |
| Warehouse POST/PUT | name, address |
| Product POST/PUT | sku, name, productType, unit; category, description pasirenkami |
| ExternalPartner POST/PUT | name, partnerType; email, phone, address, registrationCode pasirenkami |
| GoodsReceipt POST | warehouseId, supplierId, receivedAt, lines: [{productId,batchCode,sourceBatchCode,quantity}]; notes pasirenkamas |
| BOM POST | components: [{productId,quantity}] |
| Production POST | productId, bomVersionId, quantity |
| Production complete | destinationWarehouseId, outputBatchCode, consumptions: [{batchId,warehouseId,quantity}] |
| Shipment POST | warehouseId, recipientId, lines: [{batchId,quantity}] |
| QualityIncident / Recall POST | batchId, reason |
| Invitation POST | email, role |
| Member roles PATCH | role (viena reikšmė, nepaisant kelio daugiskaitos) |
| StockTransfer POST | sourceWarehouseId, destinationWarehouseId, batchId, quantity |
| Recall action POST | type, notes |
| Recall action PATCH | status, notes |
| Incident close / batch unblock | notes |
| Partnership request | targetCompanyId |
| TransferLink POST | partnershipId, shipmentLineId, receiptLineId |

PUT naudojamas kaip pilnas redaguojamų laukų pakeitimas; praleisti pasirenkami laukai gali būti pašalinti. DELETE kataloguose paprastai archyvuoja. Member DELETE išjungia narystę. Draft priėmimai / pervežimai neturi edit/cancel endpointų.

### Registracija ir prisijungimas

```json
{"email":"owner@example.test","password":"DemoPassword123!","name":"Demo Owner"}
```

Register grąžina 201 su id/email/name, bet token neišduoda. Login body turi tik email/password, atsakymas:

```json
{"accessToken":"<jwt>","tokenType":"Bearer","expiresAt":"<UTC-laikas>"}
```

Slaptažodis registracijai 12–128 simbolių. Dubliuotas normalizuotas email – 409. Netinkamas login – 401. Logout atšaukia tik dabartinę sesiją. Refresh token endpointo nėra.

### Priėmimo pavyzdys

```json
{
  "warehouseId":"<warehouse UUID>",
  "supplierId":"<external partner UUID>",
  "receivedAt":"2026-12-06T10:00:00Z",
  "lines":[{
    "productId":"<product UUID>",
    "batchCode":"RAW-001",
    "sourceBatchCode":"SUPPLIER-001",
    "quantity":100
  }]
}
```

Pavyzdžio placeholderiai nėra validūs UUID: pakeisti realiais. Priėmimas pirmiausia Draft; atskiras confirm sukuria partijas ir atsargas. Eilučių įprasta riba 1–100. Kiekiai ir vienetai aprašyti [duomenų modelyje](DATA_MODEL.md).

### Partnerio ryšys

Siuntėjas turi turėti dispatched/delivered eilutę, gavėjas – confirmed priėmimo eilutę. Gavėjo receiptLine UUID perduodamas tarp partnerių atskirai; endpointas jo automatiškai nesuranda. Gavėjas tvirtina link. Kiekis ir vienetas turi sutapti, sourceBatchCode turi sutapti su siuntėjo batchCode neatsižvelgiant į raidžių dydį. Link apima pilnas eilutes; nėra dalinių paskirstymų ar reject/cancel API.

### Trace ir cache

Impact/upstream: `maxDepth=10`, `maxNodes=300`; maksimaliai 10 ir 1000. Atsakyme tikrinti `truncated`, `cache.status` ir `X-Cache`. Ribotas grafas nėra visas poveikis. Block-impact nepilnos analizės nevykdo. Redis neveikiant gali būti BYPASS.

### Analitika ir CSV

`GET C/analytics/{report}?from=<ISO8601>&to=<ISO8601>`; pasirinktinai `productId`, `supplierId`, `eventType`, `granularity=day|week|month` (numatyta `day`). Report: `overview`, `receipts`, `production`, `shipments`, `quality`, `delivery-times`, `recall-times`, `dashboard`. Laikotarpis nuo įskaitytinai iki neįskaitytinai, ne daugiau 366 dienų. Dienos ir savaitės skaičiuojamos UTC; savaitė prasideda pirmadienį. `granularity` keičia laiko eilučių grupavimą, ne overview / dashboard suvestines ar atskirų procesų trukmes.

`GET C/analytics/dashboard?from=...&to=...` grąžina vieną `items` įrašą su tikrais ClickHouse įvykių skaitikliais: `companiesRegistered`, `warehousesCreated`, `productsCreated`, `receipts`, `productionOrders`, `shipmentsDispatched`, `shipmentsDelivered`, `qualityIncidents`, `impactAnalyses`, `recallsStarted`, `recallsResolved`. Tuščiam intervalui – nuliai. Tai įvykių skaičiai pasirinktame intervale; esamas `C/dashboard` lieka Neo4j operacinės būsenos suvestinė. Atsakyme yra filtrai, `granularity` ir `isEventuallyConsistent=true`.

Gavimų raportas filtruoja konkrečias eilutes ir sumuoja tik sutampančių produktų kiekius, atskirai pagal vienetą. Siuntos / overview skaičiuoja dokumentą vieną kartą; kartu pateikti produktas ir tiekėjas turi sutapti toje pačioje eilutėje. Gamybos produkto filtras taikomas išvesties produktui. `supplierId` reiškia tiesioginio gavimo tiekėją, o ne gavėją ar numanomą tiekėją per visą gamybos kilmės grafą: gamybos partijai tiekėjas gali būti nežinomas. Tokie įvykiai į konkretų tiekėjo filtrą nepatenka. Senų įvykių trūkstama metadata neatkuriama spėjant.

`GET C/analytics/export?report=receipts&from=...&to=...` grąžina CSV ir priima tuos pačius filtrus. JSON rezultatų riba 10 000, yra `truncated`; CSV šios ribos aiškiai neperduoda. Tuščio CSV antraštė dar nesutvarkyta. Trukmių raportai poruoja įvykius, patekusius į pasirinktą intervalą – tai nėra visų kada nors pradėtų procesų vidurkis. Kiekvienoje eilutėje papildomai pateikiamas `average_duration_seconds`, apskaičiuotas visoms sutapusioms poroms prieš rezultatų limitą. `eventType` filtras taikomas įvesties įvykiams, todėl palikus tik vieną poros tipą trukmės nebus.

`GET C/analytics/outbox` skirtas Owner/Admin būsenų skaičiams; rankinio worker pump / replay endpointo nėra. Raportai gali atsilikti nuo operacinių duomenų.

### Recall detalės ir veiksmų istorija

`GET C/recalls/{id}` papildomai grąžina `affectedBatches` ir `actions[].history`. Paveiktų partijų narystė fiksuojama sukuriant bylą; naujai pagamintos išvestinės partijos į esamą bylą automatiškai neįtraukiamos. Nauji snapshot įrašai turi `id`, `batchCode`, `productId`, `unit`, `potentiallyImpactedQuantity`, `isSnapshot=true`. Senų bylų išsaugoti AFFECTS ryšiai grąžinami su dabartiniais partijos laukais ir `isSnapshot=false`.

Kiekvienas veiksmo sukūrimas ar tikras statuso / pastabų pakeitimas prideda nekintamą istorijos įrašą: `sequence`, `previousStatus`, `status`, `previousNotes`, `notes`, `actorUserId`, `createdAt`, `isBaseline`. Senoms užduotims migracija išsaugo tik turimą dabartinę būseną su `isBaseline=true`; ankstesni pakeitimai neišgalvojami. Vienodas pakartotas PATCH neprideda istorijos ar įvykio. PATCH praleistas arba null `notes` išsaugo esamas pastabas; aiškus `""` jas išvalo, palikdamas istoriją. Uždarytos bylos keisti negalima. Perėjimas į Completed sukuria `recall_action_completed`; pastabų redagavimas jau Completed būsenoje sukuria `recall_action_updated`.

### Analitinių įvykių payload v1

Naujas `metadataJson` visada yra objektas su `schemaVersion:1`. Priėmimas: `{schemaVersion,supplierId,warehouseId,lines:[{productId,quantityMicros,unit,...}]}`; gamyba: `{schemaVersion,outputBatchId,productId,quantityMicros,unit,consumptions:[...]}`; siunta: `{schemaVersion,shipmentId,warehouseId,recipientId,lines:[{batchId,productId,supplierId,quantityMicros,unit,...}]}`. Kokybės, recall ir poveikio įvykiai turi šakninės partijos `batchId`, `productId`, `supplierId`, `unit`. Kiekiai – sveiki mikrovienetai; skirtingi vienetai nesumuojami.

Įvykių pavadinimai: `company_registered`, `warehouse_created`, `product_created`, `goods_received`, `production_completed`, `stock_transferred`, `shipment_dispatched`, `shipment_delivered`, `quality_incident_created`, `impact_analysis_requested`, `recall_started`, `recall_resolved`, `recall_action_created`, `recall_action_updated`, `recall_action_reopened`, `recall_action_cancelled`, `recall_action_completed`, `partner_request_approved`. Kiti administraciniai įvykiai išlaiko savo vardus. Senas `partnership_approve` lieka istorinis vardas, nauji patvirtinimai jo nebegamina. Raportai supranta ir senus receipt masyvus be `schemaVersion`.

`impact_analysis_requested` registruoja kiekvieną sėkmingą viešą downstream GET, įskaitant Redis HIT / BYPASS ir ribotą atsakymą. Upstream bei vidiniai blokavimo / recall skaičiavimai šio naudojimo skaitiklio nedidina. Įvykio rašymas nekeičia `graphVersion`, todėl cache HIT gali kartotis.
