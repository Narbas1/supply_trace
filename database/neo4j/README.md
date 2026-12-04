# Neo4j migracijos

## 001_initial.cypher

Sukuria:

- `Company.id` unikalumo apribojimą;
- `Warehouse.id` unikalumo apribojimą;
- `Warehouse.companyId` indeksą sandėlių filtravimui pagal įmonę.

ID unikalumo apribojimai kartu sukuria juos aptarnaujančius indeksus.
Unikalumas savaime nereikalauja, kad laukas egzistuotų: privalomus laukus
ir vieną sandėlio savininką turi tikrinti aplikacija.

### Rankinis paleidimas

1. Neo4j Desktop paleiskite instanciją ir atidarykite Query įrankį.
2. Pasirinkite tą pačią duomenų bazę, kuri nurodyta API `Neo4j:Database` nustatyme.
3. Vykdykite `migrations/001_initial.cypher` esančias tris komandas paeiliui.
4. Patikrinkite rezultatą:

   ```cypher
   SHOW CONSTRAINTS;
   SHOW INDEXES;
   ```

Tikėtini apribojimai: `company_id`, `warehouse_id`.
Tikėtinas papildomas indeksas: `warehouse_company_id` (būsena `ONLINE`).

Migracija nekeičia verslo duomenų. Dėl `IF NOT EXISTS` ją galima kartoti.
Jei esamuose duomenyse yra pasikartojančių ID, unikalumo apribojimo kūrimas
nepavyks; tokius duomenis reikia peržiūrėti prieš kartojant migraciją.

`001_initial.cypher` vykdoma rankiniu būdu.

## 002_auth.cypher

API paleidimo metu automatiškai pritaiko šią idempotentinę migraciją:
`User.id`, `User.normalizedEmail` ir `AuthSession.id` unikalumo apribojimus.
El. paštas normalizuojamas į didžiąsias raides aplikacijoje.
Migracija nedubliuoja ir nekeičia esamų įmonių ar jų nuosavybės.

## 003_catalogs.cypher

Automatiškai pritaikoma API paleidimo metu. Sukuria `Product.id`,
`Product.tenantKey`, `ExternalPartner.id` unikalumo apribojimus, produktų
`(companyId, status)` ir partnerių `(companyId, partnerType)` indeksus.
`tenantKey` sudaro įmonės UUID, `:` ir normalizuotas SKU. Archyvavimas SKU
neatlaisvina; tas pats SKU leidžiamas skirtingose įmonėse.

## 004_inventory.cypher

Automatiškai pritaikoma paleidžiant API. Sukuria `GoodsReceipt`,
`GoodsReceiptLine`, `Batch`, `StockBalance`, `StockMovement`, `AuditEntry`,
`OutboxEvent` identifikatorių / verslo raktų apribojimus ir sąrašų indeksus.
Partijos raktas yra `companyId:normalizedBatchCode`, likučio raktas –
`companyId:warehouseId:batchId`. Kiekiai saugomi sveikais mikrovienetais.

Ryšiai: `Company → HAS_GOODS_RECEIPT → GoodsReceipt → HAS_LINE → GoodsReceiptLine`,
`GoodsReceipt → RECEIVED_AT → Warehouse`, `GoodsReceipt → SUPPLIED_BY → ExternalPartner`,
`GoodsReceiptLine → FOR_PRODUCT → Product`, `GoodsReceiptLine → RECEIVED_BATCH → Batch`,
`Company → HAS_BATCH → Batch → OF_PRODUCT → Product`,
`Warehouse → HAS_BALANCE → StockBalance → FOR_BATCH → Batch`,
`GoodsReceipt → CREATED_MOVEMENT → StockMovement → FOR_BATCH → Batch`.

## 005_workflows.cypher

Automatiškai pritaikoma API paleidimo metu. Prideda `BomVersion` ID ir versijos
verslo rakto unikalumą, `ProductionOrder`, `Shipment`, `ShipmentLine`,
`QualityIncident` ID apribojimus ir sąrašų indeksus. `BomLine` saugo nekintamus
komponentų kiekius bei vienetus. Gamybos kilmę sudaro `CONSUMED`, `PRODUCED` ir
`DERIVED_FROM` ryšiai. Siuntų eilutės siejamos su konkrečiomis partijomis per
`FOR_BATCH`, incidentai – per `AFFECTS`. Bendra `Company.graphVersion` keičiama
operacinių transakcijų metu ir naudojama Redis raktų versijavimui.
