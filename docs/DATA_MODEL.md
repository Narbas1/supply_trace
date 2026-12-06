# Duomenų modelis ir būsenos

Neo4j yra pirminė operacinė saugykla. Toliau pateiktas esminių esybių ir ryšių žemėlapis, ne kiekvienos savybės formalioji schema. Tikslūs apribojimai – [Cypher migracijose](../database/neo4j/migrations/); rašymo taisyklės – [saugyklose](../backend/SupplyTrace.Infrastructure/Neo4j/).

| Mazgas | Esminiai duomenys ir paskirtis |
| --- | --- |
| User | id, email, normalizedEmail, name, passwordHash |
| AuthSession | id, user, galiojimas ir atšaukimas |
| Company | id, name, kontaktai, graphVersion |
| Warehouse | id, companyId, name, address, Active/Archived |
| Product | id, companyId, tenantKey, sku, name, productType, unit, status |
| ExternalPartner | id, companyId, name, partnerType, kontaktai, status |
| GoodsReceipt / GoodsReceiptLine | Sandėlis, tiekėjas, receivedAt, eilutės, kiekiai ir partijų kodai |
| Batch | id, companyId, tenantKey, batchCode, sourceBatchCode, produkto ir kokybės būsena |
| StockBalance | Įmonės / sandėlio / partijos raktas, availableMicros, blockedMicros |
| StockMovement | Likučio pokytis, šaltinis ir partija; operacijų ledger |
| BomVersion / BomLine | Produkto BOM versija, komponentai, kiekiai ir vienetų snapshot |
| ProductionOrder | Gaminys, BOM, kiekis, būsena ir rezultatas |
| Shipment / ShipmentLine | Sandėlis, gavėjas, partijos, kiekiai, statusas, laiko žymos |
| QualityIncident | Šakninė partija, priežastis, būsena |
| Invitation | Įmonė, normalizedEmail, roles, legacy role, tokenHash, galiojimas ir statusas |
| StockTransfer | Ta pati partija, source/destination sandėliai, kiekis, statusas |
| RecallCase / RecallAction | Poveikio snapshot, užduotys, jų būsenos ir pastabos |
| Partnership | Įmonių pora, unikalus pairKey, statusas, sutikimo generation |
| TransferLink | Partnerystė / generation, senderLineId, receiverLineId, aktyvūs reservation raktai ir būsena |
| QualityExposure | Privati rizikos kilmė vėlyviems perspėjimams; nėra partnerio API atsakymuose |
| Notification / NotificationRead | Pranešimas vartotojui / įmonei, dedup ir individualus perskaitymas |
| AuditEntry | Veikėjas, įmonė, operacija, objektas ir laikas |
| OutboxEvent | Stabilus event ID, tipas, payload, siuntimo būsena, attempts ir lease |
| SchemaMigration | Unikalus name, normalizuoto failo checksum (SHA-256), appliedAt; pritaikytų Neo4j migracijų žurnalas |

## Ryšių esmė

```mermaid
flowchart LR
    User -->|MEMBER_OF roles/active| Company
    Company -->|HAS_WAREHOUSE| Warehouse
    Company -->|HAS_GOODS_RECEIPT| Receipt[GoodsReceipt]
    Receipt -->|HAS_LINE| Line[GoodsReceiptLine]
    Line -->|RECEIVED_BATCH| Batch
    Batch -->|OF_PRODUCT| Product
    Warehouse -->|HAS_BALANCE| Balance[StockBalance]
    Balance -->|FOR_BATCH| Batch
    Output[Pagaminta Batch] -->|DERIVED_FROM| Input[Sunaudota Batch]
    Production[ProductionOrder] -->|PRODUCED| Output
    Production -->|CONSUMED| Input
```

Receipt taip pat RECEIVED_AT susietas su Warehouse, SUPPLIED_BY su ExternalPartner; eilutė FOR_PRODUCT su Product. ShipmentLine FOR_BATCH nurodo siunčiamą partiją. Incidentas ir RecallCase AFFECTS nurodo paveiktas partijas. Nurodyti ryšiai negarantuoja visų taisyklių savaime: teises, įmonės atitiktį, kiekius ir būsenų perėjimus tikrina programa.

ExternalPartner yra privatus tiekėjo / kliento įrašas. Partnership yra sutikimas tarp dviejų registruotų Company. Tai skirtingi objektai. TransferLink jungia siuntos ir priėmimo eilutes; nėra viešas ryšys, leidžiantis naršyti visą svetimą grafą.

## Raktai ir kiekiai

- IDs – UUID. Unikalumo apribojimas savaime nereikalauja, kad kiekvienas mazgas turėtų tą lauką.
- Produkto tenantKey: `companyId:normalizedSKU`; archyvuotas SKU lieka rezervuotas.
- Partijos tenantKey: `companyId:normalizedBatchCode`; tiekėjo sourceBatchCode gali kartotis.
- Likučio raktas: `companyId:warehouseId:batchId`.
- Kiekiai saugomi `long` mikrovienetais, mastelis **1 000 000**. Viešas kiekis turi būti teigiamas, iki 1e9, iki 6 dešimtainių vietų; `pcs` – sveikas.
- Vienetai: `pcs`, `kg`, `g`, `l`, `ml`, `m`. Automatinio vienetų konvertavimo nėra.
- Produktų tipai: RawMaterial, Component, FinishedProduct. Partnerių tipai: Supplier, Customer, Both.
- Produkto vieneto neleidžiama keisti po operacinių / BOM nuorodų atsiradimo.
- TransferLink unikaliai rezervuoja abi eilutes tik Pending/Confirmed būsenoje. Revoke atlaisvina reservation raktus, bet išsaugo istorinius line ID; naujam generation reikia naujo link. Daliniai atitikmenys nepalaikomi.

## Būsenų perėjimai

| Objektas | Perėjimai / svarbi reikšmė |
| --- | --- |
| Priėmimas | Draft → Confirmed; nėra edit/cancel API |
| Pervežimas | Draft → Confirmed; nėra edit/cancel API |
| Gamyba | Draft → Completed arba Cancelled |
| Siunta | Draft → Dispatched → Delivered; tik Draft galima Cancelled |
| Partijos kokybė | Approved, Defective, Blocked; incidentas ir blokavimas atskiri veiksmai |
| Incidentas | Atviras → Closed; uždarymas savaime negrąžina likučių |
| Recall | Open → InProgress → Resolved; negalima resolve su Pending užduotimis |
| RecallAction | Pending, Completed, Cancelled; tai registruojama užduotis, ne automatinė komanda |
| Partnership | Pending → Approved / Rejected; Approved → Revoked; galima prašyti iš naujo |
| Outbox | Pending → Processing → Delivered; laikina klaida / lease expiry leidžia retry; netinkamas payload → DeadLetter; Owner/Admin replay → Pending |

Patvirtinimas sukuria teigiamą ledger ir likutį. Gamyba nurašo įvestis ir sukuria išvestį; siuntos dispatch nurašo, deliver antrą kartą nenurašo. Block-impact perkelia available į blocked, o unblock – atgal tik jei nėra draudžiančių incidentų / recall. Recall veiksmas `DisposeBatch` ar `NotifyPartner` savaime neatlieka fizinio nurašymo ar išsiuntimo.

## Grafo ribos

Upstream/downstream numatytos ribos: depth 10, nodes 300; maksimaliai depth 10 ir nodes 1000, briaunų limitas 4000. Root įtraukiamas. `truncated=true` reiškia nepilną rezultatą. Blokavimas perskaičiuoja poveikį transakcijoje ir atsisako vykdyti nepilną analizę (409). Sumaišius įvestis poveikis konservatyviai taikomas visai išvesties partijai. Skirtingų produktų ar vienetų kiekiai nėra prasmingai sumuojami tarpusavyje.

## Schemos failai

001 – Company/Warehouse; 002 – User/AuthSession; 003 – Product/ExternalPartner; 004 – receipts/batches/balances/movements/audit/outbox; 005 – BOM/production/shipments/incidents; 006 – invitations/transfers/recalls/partnerships/links/notifications; 007 – RecallActionChange / legacy baseline; 008 – roles backfill, consent generation, aktyvios link rezervacijos ir QualityExposure; 009 – OutboxEvent(companyId,status,deadLetteredAt) indeksas. Visi automatiškai tikrinami starto metu; pritaikyti failai praleidžiami pagal SchemaMigration, pakeistas jų checksum atmetamas. Žurnalo unikalumo constraint sukuriamas prieš failus.

OutboxEvent papildomai turi nextAttemptAt, leaseUntil, lastError (klaidos klasę), deadLetteredAt ir replayedAt. DeadLetter išsaugo metadataJson, replay atstato attempts=0 bei pašalina lease / retry / klaidos laukus; auditas išsaugo administratoriaus veiksmą.

008 panaikina senus transfer_sender_line / transfer_receiver_line constraints; 006 jų nebekuria, kad visas migracijų replay nesulūžtų nuo sąmoningai išsaugotų istorinių eilučių ID po renewal. Aktyvių senderReservationKey / receiverReservationKey unikalumas išlieka. Roles ir generation backfill yra idempotentinis; naujas startup neatgaivina revoked link.

`RecallCase-[:AFFECTS]->Batch` naujose bylose saugo partijos kodo, produkto, vieneto ir pradinio kiekio snapshot. `RecallAction-[:HAS_CHANGE]->RecallActionChange` saugo ankstesnį / naują statusą ir pastabas, veikėją bei monotonišką sekos numerį vienai užduočiai. Atnaujinimas ir istorija įrašomi vienoje transakcijoje, įgijus įmonės užraktą. Ankstesnė istorija neperrašoma. Legacy įrašai aiškiai pažymėti `isBaseline`; istorijos nebuvimas nelaikomas įrodymu, kad nebuvo pakeitimų.

ClickHouse `001_events.sql` kuria analitinių įvykių ReplacingMergeTree lentelę: event/company UUID, event_type, UTC laikas, entity/actor/supplier/product, quantity_micros, unit, metadata_json. Mėnesiniai partitions, rikiavimas company/event ID. Raportai naudoja FINAL. Tai atskira analitinė projekcija, ne operacinių atsargų tiesos šaltinis.
