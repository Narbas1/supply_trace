# Neo4j schema ir migracijos

Visi `migrations/*.cypher` failai (001–006) dabar vykdomi automatiškai API startup metu per [SchemaMigrator](../../backend/SupplyTrace.Infrastructure/Neo4j/SchemaMigrator.cs). Tai apima ir `001_initial.cypher`; jos vykdyti rankiniu būdu atskirai nebereikia.

Failai kopijuojami į build rezultatą ir vykdomi vardų tvarka. Komandos su `IF NOT EXISTS` kartojamos kiekvieno starto metu; pritaikytų versijų istorijos lentelės nėra. Migracijos sukuria apribojimus ir indeksus, bet ne Neo4j bazę, vartotojus ar demonstracinius duomenis. Pasirinkta DB turi egzistuoti.

```cypher
SHOW CONSTRAINTS;
SHOW INDEXES;
```

Unikalumo apribojimai kartu sukuria juos aptarnaujančius indeksus. Jie savaime nereikalauja lauko egzistavimo; įmonės atitiktį, privalomus laukus ir kiekius tikrina programa. Esant dubliuotiems duomenims apribojimo kūrimas gali nepavykti ir sustabdyti API startą.

Detali informacija: [modelis](../../docs/DATA_MODEL.md), [paleidimas](../../docs/SETUP.md), [būklė](../../docs/IMPLEMENTATION_STATUS.md). Compose naudoja DB `neo4j`, vietinis appsettings – `supplychain`; tai skirtingos aplinkos.
