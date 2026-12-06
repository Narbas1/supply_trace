# API katalogas

Bazė: `http://localhost:5000/api/v1`. Swagger: `/swagger`, OpenAPI JSON: `/swagger/v1/swagger.json` (Development). Šis katalogas sudarytas iš endpoint registracijų 2026-12-06; tai nėra dabartinių integracinių testų PASS protokolas.

## Bendras kontraktas

Visi maršrutai, išskyrus register/login ir health, reikalauja `Authorization: Bearer <accessToken>`. Įmonę pasirenka `companyId` URL; `X-Company-Id` nenaudojamas. JSON laukų vardai camelCase. UUID pavyzdžiuose pakeisti realiais iš API atsakymų.

GET paprastai leidžiamas aktyviems įmonės nariams. Išimtys: members, invitations, partnerystės prašymų / partnerių sąrašai, audit ir outbox būsena – Owner/Admin. Įmonės kūrimui pakanka prisijungti. Įmonės / sandėlių / produktų / partnerių keitimas – Owner/Admin. Priėmimas: papildomai PurchasingManager ir WarehouseWorker; pervežimai: WarehouseWorker; gamyba ir BOM: ProductionWorker; siuntos: LogisticsWorker; kokybė ir recalls: QualityManager. Partnerystes / link valdo Owner/Admin. Globalių pranešimų ir kvietimo priėmimo teisės vertinamos pagal konkretų vartotoją.

Įprasti kodai: 200 skaitymui ir daliai veiksmų; 201 katalogų / operacinių dokumentų kūrimui; 204 logout, archyvavimui / pašalinimui ir pranešimo perskaitymui; 400 netinkamas JSON / body / query; 401 netinkamas JWT; 403 nepakankamos rolės; 404 neprieinamas / nerastas objektas; 409 konfliktas ar neleistina būsena; 415 netinkamas Content-Type; 422 verslo taisyklės; 429 auth limit; 503 nepasiekiama analitika. Klaidos – `application/problem+json` su status/title, validacijos atveju papildomai errors. Taip pat struktūrizuojami tušti 401/403/404 ir native body-binding klaidos. Visos API operacijos Swagger turi sėkmės ir klaidų schemas, sugeneruotas iš `Dtos/Responses.cs` per `ApiResponseOperationFilter`.

Sąrašai turi `{items,totalCount,page,pageSize}`; `page=1`, `pageSize=20`, ribos 1–1 000 000 ir 1–100. Produktai: search/status/productType; sandėliai: search/status; partneriai: search/status/partnerType; partijos: search/productId/warehouseId/status (Approved/Defective/Blocked); siuntos: status/search/productId/warehouseId/recipientId; gamyba: status/search/productId; incidentai: Open/Closed. Batch warehouse filtras reiškia balansą tame sandėlyje, net jei dabartinis kiekis nulinis. Nėra universalaus sort parametro; rikiavimas stabilus pagal lauką ir UUID.

Vieši kiekiai visur pateikiami normaliuose vienetuose, pvz. `quantity:7`, `availableQuantity:3`, `blockedChange:-2`; nėra vidinių `*Micros` laukų, net null. JSON analitikos skaitikliai yra skaičiai, ne ClickHouse UInt64 eilutės. `tenantKey`, lock / lease / hash / dedup raktai ir graphVersion negrąžinami. Tai galioja list, detail ir cache atsakymams.

Narystės `roles` rinkinys yra autoritetingas, teisės sudedamos. Legacy `role` laukas išlieka kaip prioritetinės rolės santrauka; JWT rolių nefiksuoja. `role` arba `roles` priimami kvietime ir rolių PATCH, bet ne abu kartu. `roles` turi turėti 1–7 skirtingas ne Owner roles. Owner negalima suteikti / pašalinti šiuo endpointu. Senos vienos rolės narystės migruojamos automatiškai; pašalinta narystė netenka visų įmonės teisių net su dar galiojančiu JWT.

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
| GET | `C/analytics/dead-letters` |
| POST | `C/analytics/outbox/{id}/replay` |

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
| Invitation POST | email ir roles: ["WarehouseWorker","ProductionWorker"]; legacy role: "Viewer" taip pat priimamas |
| Member roles PATCH | roles: ["WarehouseWorker","ProductionWorker"] pakeičia visą rinkinį; legacy role: "Viewer" priimamas |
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

Siuntėjas turi turėti dispatched/delivered eilutę, gavėjas – confirmed priėmimo eilutę. Gavėjo receiptLine UUID perduodamas tarp partnerių atskirai; endpointas jo automatiškai nesuranda. Gavėjas tvirtina link. Kiekis ir vienetas turi sutapti, sourceBatchCode turi sutapti su siuntėjo batchCode neatsižvelgiant į raidžių dydį. Abi eilutės validuojamos prieš pasiūlymo rezervaciją; svetimos trečios įmonės receipt UUID grąžina 404. Link apima pilnas eilutes; nėra dalinių paskirstymų ar reject/cancel API.

Partnerystės sąraše `generation` nurodo dabartinį sutikimą. Revoke visam laikui panaikina senų link skaitomumą. Naujas request/approve padidina generation, bet senų link neatgaivina; reikia naujo link ir gavėjo patvirtinimo. Senas link po revoke grąžina 404, jo approve po renewal – 409. Eilučių rezervacija atlaisvinama revoke metu, todėl naujas aiškus susiejimas gali naudoti tas pačias istorines eilutes. Pakartotas approve/revoke nekeičia updatedAt ir nesukuria audit/outbox dublio.

Vėlyvas link tikrina jau žinomus upstream incidentus / gautus perspėjimus ir perduoda riziką toliau patvirtintais link. Pranešime yra tik gavėjo partija ir bendras rizikos tekstas, be svetimo privataus grafo / incidento UUID / dedupKey. Pakartotas tos pačios partijos / priežasties atviras incidentas grąžina tą patį incidentą, nedubliuodamas įvykių ar perspėjimų. Partnerio atsargos automatiškai neblokuojamos.

### Trace ir cache

Impact/upstream: `maxDepth=10`, `maxNodes=300`; maksimaliai 10 ir 1000. Atsakyme tikrinti `truncated`, `cache.status` ir `X-Cache`. Ribotas grafas nėra visas poveikis. Block-impact nepilnos analizės nevykdo. Redis neveikiant gali būti BYPASS.

### Analitika ir CSV

`GET C/analytics/{report}?from=<ISO8601>&to=<ISO8601>`; pasirinktinai `productId`, `supplierId`, `eventType`, `granularity=day|week|month` (numatyta `day`). Report: `overview`, `receipts`, `production`, `shipments`, `quality`, `delivery-times`, `recall-times`, `dashboard`. Laikotarpis nuo įskaitytinai iki neįskaitytinai, ne daugiau 366 dienų. Dienos ir savaitės skaičiuojamos UTC; savaitė prasideda pirmadienį. `granularity` keičia laiko eilučių grupavimą, ne overview / dashboard suvestines ar atskirų procesų trukmes.

`GET C/analytics/dashboard?from=...&to=...` grąžina vieną `items` įrašą su tikrais ClickHouse įvykių skaitikliais: `companiesRegistered`, `warehousesCreated`, `productsCreated`, `receipts`, `productionOrders`, `shipmentsDispatched`, `shipmentsDelivered`, `qualityIncidents`, `impactAnalyses`, `recallsStarted`, `recallsResolved`. Tuščiam intervalui – nuliai. Tai įvykių skaičiai pasirinktame intervale; esamas `C/dashboard` lieka Neo4j operacinės būsenos suvestinė. Atsakyme yra filtrai, `granularity` ir `isEventuallyConsistent=true`.

Gavimų raportas filtruoja konkrečias eilutes ir sumuoja tik sutampančių produktų kiekius, atskirai pagal vienetą. Siuntos / overview skaičiuoja dokumentą vieną kartą; kartu pateikti produktas ir tiekėjas turi sutapti toje pačioje eilutėje. Gamybos produkto filtras taikomas išvesties produktui. `supplierId` reiškia tiesioginio gavimo tiekėją, o ne gavėją ar numanomą tiekėją per visą gamybos kilmės grafą: gamybos partijai tiekėjas gali būti nežinomas. Tokie įvykiai į konkretų tiekėjo filtrą nepatenka. Senų įvykių trūkstama metadata neatkuriama spėjant.

`GET C/analytics/export?report=receipts&from=...&to=...` grąžina UTF-8 CSV ir priima tuos pačius filtrus. Kolonų tvarka fiksuota pagal report, antraštė yra ir tuščiam rezultatui. Laukai cituojami, kabutės dubliuojamos, išsaugomi kableliai / CRLF / Unicode. Formules galintys pradėti = + - @ (ir po pradinių tarpų), taip pat pradinis tab / CR / LF neutralizuojami apostrofu.

JSON turi `limit:10000` ir `truncated`; CSV turi `X-Export-Limit:10000`, `X-Export-Row-Count` ir `X-Export-Truncated:true|false`. Tiksliai 10 000 eilučių nėra nukirpimas; tikrinama papildoma 10 001-a eilutė. Tai ribotas eksportas, ne neribotas visos DB iškrovimas: esant true siaurinti filtrus / intervalą. Šie headers ir Content-Disposition matomi per CORS. Kiekvieno report kolonų tvarka apibrėžta `AnalyticsClient.Columns`; Swagger dokumentuoja CSV tipą ir ribos headers.

Trukmių raportai poruoja įvykius, patekusius į pasirinktą intervalą – tai nėra visų kada nors pradėtų procesų vidurkis. `average_duration_seconds` apskaičiuojamas visoms sutapusioms poroms prieš limitą. `eventType` filtras taikomas įvesties įvykiams, todėl palikus tik vieną poros tipą trukmės nebus.

`GET C/analytics/outbox` skirtas Owner/Admin būsenų skaičiams. `GET C/analytics/dead-letters?page=1&pageSize=50` grąžina puslapį su `id`, `companyId`, `entityId`, `eventType`, `status`, `attempts`, `lastError`, `occurredAt`, `deadLetteredAt`; payload ir lease neskelbiami. `lastError` yra klaidos klasė, ne nefiltruotas exception tekstas. Netinkamas vienas įvykis nesustabdo kitų įvykių pristatymo.

Owner/Admin gali `POST C/analytics/outbox/{id}/replay` su `{}` (tas pats payload) arba `{"metadata":{"schemaVersion":1}}` (pataisytas payload; turi atitikti eventType reikalaujamus laukus). Leidžiamas objektas arba legacy receipt masyvas. Tik savo įmonės DeadLetter gali tapti Pending; attempts ir lease / klaidos išvalomi, veiksmas audituojamas. Kita būsena grąžina 409, svetimas UUID – 404. Rankinio worker pump endpointo nėra. Raportai gali atsilikti nuo operacinių duomenų.

Visi JSON raportai ir CSV taip pat priima `includeSynthetic=false` (numatyta). Demo istorija su `metadata.isSynthetic:true` įtraukiama tik aiškiai pasirinkus `includeSynthetic=true`; JSON atsakyme grąžinama filtro reikšmė. Tai apsaugo tikrų operacijų skaitiklius nuo demonstracinių istorinių įvykių.

### Recall detalės ir veiksmų istorija

`GET C/recalls/{id}` papildomai grąžina `affectedBatches` ir `actions[].history`. Paveiktų partijų narystė fiksuojama sukuriant bylą; naujai pagamintos išvestinės partijos į esamą bylą automatiškai neįtraukiamos. Nauji snapshot įrašai turi `id`, `batchCode`, `productId`, `unit`, `potentiallyImpactedQuantity`, `isSnapshot=true`. Senų bylų išsaugoti AFFECTS ryšiai grąžinami su dabartiniais partijos laukais ir `isSnapshot=false`.

Kiekvienas veiksmo sukūrimas ar tikras statuso / pastabų pakeitimas prideda nekintamą istorijos įrašą: `sequence`, `previousStatus`, `status`, `previousNotes`, `notes`, `actorUserId`, `createdAt`, `isBaseline`. Senoms užduotims migracija išsaugo tik turimą dabartinę būseną su `isBaseline=true`; ankstesni pakeitimai neišgalvojami. Vienodas pakartotas PATCH neprideda istorijos ar įvykio. PATCH praleistas arba null `notes` išsaugo esamas pastabas; aiškus `""` jas išvalo, palikdamas istoriją. Uždarytos bylos keisti negalima. Perėjimas į Completed sukuria `recall_action_completed`; pastabų redagavimas jau Completed būsenoje sukuria `recall_action_updated`.

### Analitinių įvykių payload v1

Naujas `metadataJson` visada yra objektas su `schemaVersion:1`. Priėmimas: `{schemaVersion,supplierId,warehouseId,lines:[{productId,quantityMicros,unit,...}]}`; gamyba: `{schemaVersion,outputBatchId,productId,quantityMicros,unit,consumptions:[...]}`; siunta: `{schemaVersion,shipmentId,warehouseId,recipientId,lines:[{batchId,productId,supplierId,quantityMicros,unit,...}]}`. Kokybės, recall ir poveikio įvykiai turi šakninės partijos `batchId`, `productId`, `supplierId`, `unit`. Kiekiai – sveiki mikrovienetai; skirtingi vienetai nesumuojami.

Įvykių pavadinimai: `company_registered`, `warehouse_created`, `product_created`, `goods_received`, `production_completed`, `stock_transferred`, `shipment_dispatched`, `shipment_delivered`, `quality_incident_created`, `impact_analysis_requested`, `recall_started`, `recall_resolved`, `recall_action_created`, `recall_action_updated`, `recall_action_reopened`, `recall_action_cancelled`, `recall_action_completed`, `partner_request_approved`. Kiti administraciniai įvykiai išlaiko savo vardus. Senas `partnership_approve` lieka istorinis vardas, nauji patvirtinimai jo nebegamina. Raportai supranta ir senus receipt masyvus be `schemaVersion`.

`impact_analysis_requested` registruoja kiekvieną sėkmingą viešą downstream GET, įskaitant Redis HIT / BYPASS ir ribotą atsakymą. Upstream bei vidiniai blokavimo / recall skaičiavimai šio naudojimo skaitiklio nedidina. Įvykio rašymas nekeičia `graphVersion`, todėl cache HIT gali kartotis.
