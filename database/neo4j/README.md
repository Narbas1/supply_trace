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
