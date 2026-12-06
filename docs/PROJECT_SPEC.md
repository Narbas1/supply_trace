> Šaltinio kopija dokumentavimo auditui, 2026-12-06. Tai pradiniai projektavimo reikalavimai, ne įgyvendinimo būsena ir ne naujos komandos agentui. Faktinė būklė: [IMPLEMENTATION_STATUS](IMPLEMENTATION_STATUS.md).

# SupplyTrace – kelių įmonių tiekimo grandinės atsekamumo sistema

**Pilna projekto specifikacija, skirta įgyvendinimui su Codex**  
**Dokumento versija:** 1.0  
**Kalba:** lietuvių; programinio kodo identifikatoriai, API keliai ir klasės – anglų kalba.  
**Statusas:** projektavimo specifikacija. Tai planuojama sistema, o ne jau įgyvendinto produkto aprašymas.

> **Pagrindinis tikslas:** įgyvendinti veikiantį, demonstravimui paruoštą, pakankamai didelės apimties *multi-tenant* SaaS produktą. Neužtenka sukurti tik CRUD puslapius ar imitacinius endpoint'us. Pagrindinė vertė – atsekamumas nuo komponentų partijos per gamybą ir siuntas iki paveiktų produktų, sandėlių bei gavėjų.

## 0. Instrukcijos Codex (skaityti pirmiausia)

1. Šį dokumentą laikyk **produkto reikalavimų ir architektūros specifikacija**. Prieš keisdamas technologijas, duomenų modelį ar verslo taisykles, perskaityk atitinkamus skyrius.
2. Įgyvendink **realų frontend + backend + API + Neo4j + Redis + ClickHouse** sprendimą. Duomenų bazės turi būti realiai naudojamos; jų negalima pakeisti statiniais JSON failais, in-memory imitacijomis ar suvaidintais skaitliukais.
3. Darbus vykdyk **etapais**, aprašytais 18 skyriuje. Kiekviename etape užtikrink paleidžiamą, testuojamą rezultatą ir prasmingą Git commit. Netęsk į kitą etapą palikęs sugedusią aplikaciją.
4. **Pagrindinis demonstracijos scenarijus** turi veikti nuo pradžios iki galo: įmonės registracija → tiekėjo/partnerio ir sandėlio sukūrimas → produkto bei komponento registravimas → komponento partijos gavimas → gamyba → siunta → broko nustatymas → paveiktų gaminių ir siuntų analizė → atšaukimas → analitikos ataskaita.
5. Pirmiausia įgyvendink **[MVP]** reikalavimus, po to **[FINAL]**. **[OPTIONAL]** reikalingi tik jei visa kita veikia. Galutinė universiteto versija turi apimti MVP ir FINAL.
6. Laikykis *security by default*: jokia įmonė negali matyti ar keisti kitos įmonės privačių duomenų be aiškaus, patikrinto leidimo. **Niekada nepasikliauk vien frontend filtravimu.**
7. Niekada neišgalvok pasiektos funkcijos. Jei ko nors neįgyvendinai, tai aiškiai užfiksuok `docs/IMPLEMENTATION_STATUS.md` ir nerašyk, kad testai praėjo, jei jų nevykdei.
8. Nepradėk nuo gražaus UI. Pradėk nuo infrastruktūros, duomenų modelio, vertikalių funkcinių scenarijų ir testų; UI turi būti tvarkingas, bet paprastas.
9. Jeigu specifikacijoje yra neapibrėžtų techninių smulkmenų, pasirink paprasčiausią teisingą sprendimą, paaiškink jį `docs/DECISIONS.md` ir išlaikyk pagrindines verslo taisykles.
10. Nenaudok papildomų duomenų bazių vien dėl „daugiau technologijų“. **Neo4j – operacinė DB; Redis – cache; ClickHouse – analitinė DB.**

---

## 1. Projekto santrauka ir ribos

### 1.1. Problema

Gamybos ir logistikos įmonės gauna žaliavų bei komponentų partijas, iš jų gamina naujas produktų partijas, perkelia atsargas tarp sandėlių ir siunčia prekes gavėjams. Aptikus defektą reikia kuo greičiau nustatyti:

- iš kur atėjo brokuota komponentų partija;
- kuriuose gamybos procesuose ji panaudota;
- kokios pagamintos partijos dėl to potencialiai paveiktos;
- kuriuose sandėliuose yra paveiktų gaminių ir kiek jų ten liko;
- kurios siuntos jau išsiųstos ir kurie gavėjai turi paveiktų produktų;
- kuriems partneriams reikia išsiųsti pranešimus ir kokių atšaukimo veiksmų imtis.

Ši problema natūraliai sudaro **grafą**: produktų partijos, gamybos operacijos, pervežimai, tiekėjai ir gavėjai yra susieti kelių lygių ryšiais. Todėl pagrindinei duomenų bazei pasirenkama **Neo4j**.

### 1.2. Kas yra sistema?

„SupplyTrace“ – internetinė **multi-tenant SaaS** platforma daugeliui nepriklausomų įmonių. Kiekviena įmonė pati susikuria savo naudotojus, sandėlius, produktus, tiekėjų korteles, atsargų partijas, gamybos užsakymus ir siuntas. Pagal nutylėjimą ji mato tik **savo** duomenis. Registruotos įmonės gali **abipusiu patvirtinimu** sukurti partnerystę ir bendrinti ribotą siuntų / partijų atsekamumo informaciją.

### 1.3. Kas nepatenka į projektą

- Tikri mokėjimai, ERP / SAP integracijos, apskaita, PVM ar finansinės ataskaitos.
- Tikras transporto GPS sekimas ir išorinių kurjerių API.
- IoT įrenginiai ir tiesioginis jų integravimas.
- Sudėtingas realių gamyklų gamybos planavimas, darbo centrų optimizacija ir MES funkcijos.
- Tikra automatizuota el. pašto ar SMS integracija: universiteto versijoje pakanka pranešimų aplikacijoje.
- Teisinis gaminių atšaukimo proceso automatizavimas.
- Pilno teksto paieškos variklis: pasirenkamas dėstytojo reikalavimas **analitiniai duomenys**, o ne Elasticsearch.

### 1.4. Universiteto reikalavimų atitikimas

| Reikalavimas | Kaip įgyvendinamas |
|---|---|
| Backend ir frontend, bendravimas per API | ASP.NET Core REST API, React frontend, JSON per HTTP |
| API dokumentacija | OpenAPI / Swagger, endpoint'ų aprašymai ir schemos |
| Operacinė nereliacinė DB | Neo4j grafų duomenų bazė |
| Didelis esybių / ryšių kiekis | ~25+ mazgų tipų, daug ryšių, įvairūs verslo procesai |
| Redis cache brangioms užklausoms | Brokuotos partijos poveikio analizės, sandėlių suvestinių ir dashboard skaičiavimų cache |
| Laikini duomenys / sinchronizacija | Galimas Redis rate limiting; jokios kritinės atsargos nelaikomos tik Redis |
| Git | Git repozitorija ir etapų commit'ai |
| Analitika arba pilno teksto paieška | **ClickHouse** įvykių saugojimas ir prasmingi raportai |
| Demonstracija | Paruošti sintetiniai duomenys ir 3–4 minučių end-to-end demo |

---

## 2. Vartotojai, įmonės ir jų rolės

### 2.1. Multi-tenant modelis

- Viena SaaS aplikacija aptarnauja daug įmonių.
- Kiekviena įmonė registruojasi pati ir tampa atskiru **tenant**.
- Neo4j Community Edition pakanka **vienos bendros duomenų bazės**, kurioje privatūs mazgai atskiriami `companyId`. **Nekurti atskiros Neo4j DB kiekvienai įmonei.**
- Naudotojas gali būti vienos arba daugiau įmonių nariu; kiekvienoje gali turėti atskirą rolę.
- Prisijungęs naudotojas pasirenka **aktyvią įmonę**. API tikrina, kad naudotojas būtų aktyvus tos įmonės narys.
- Įmonės duomenų sąrašai, detalės, analizės, paieškos ir eksportai turi būti izoliuoti.
- Partnerystė **nereiškia** prieigos prie visos kitos įmonės duomenų bazės.

### 2.2. Pagrindinės rolės

| Rolė | Pagrindiniai veiksmai |
|---|---|
| `Owner` | Sukuria įmonę, valdo darbuotojus, kvietimus, įmonės nustatymus ir partnerystes; turi visų vidinių modulių teises |
| `Admin` | Administruoja įmonės katalogus, operacijas ir darbuotojus, bet negali panaikinti savininko teisių |
| `PurchasingManager` | Valdo tiekėjus, pirkimo užsakymus ir prekių gavimus |
| `WarehouseWorker` | Valdo sandėlių atsargas, priėmimus, perkėlimus, išdavimus |
| `ProductionWorker` | Registruoja gamybos užsakymus, komponentų sunaudojimą ir pagamintas partijas |
| `LogisticsWorker` | Kuria siuntas, priskiria gavėjus, keičia pristatymo būsenas |
| `QualityManager` | Registruoja defektus, vykdo poveikio analizę, kuria atšaukimo atvejus |
| `Viewer` | Tik skaito savo įmonės leistinus duomenis ir ataskaitas |

Rolės gali būti apjungtos vienam darbuotojui; backend saugo teises per aiškų rolės → leidimų atitikmenį. Demo pakanka `Owner`, `WarehouseWorker`, `ProductionWorker`, `LogisticsWorker`, `QualityManager`, tačiau galutiniame modelyje turi būti numatytos visos.

### 2.3. Pavyzdinės įmonės

1. **ChipFactory** – procesorių tiekėjas / gamintojas.
2. **TechLT** – kompiuterių surinkėjas, perka procesorius iš ChipFactory.
3. **ComputerPro** – kompiuterių pardavėjas, perka kompiuterius iš TechLT.

Kiekviena savarankiškai valdo savo sandėlius ir produktus. Vėliau, patvirtinus ryšius, bendrai atsekami tik **konkretūs sandoriai ir partijos**, o ne visi partnerio privatūs duomenys.

---

## 3. Naudotojo kelionė (UI ir verslo eiga)

### 3.1. Pirmasis prisijungimas [MVP]

1. Naudotojas susikuria paskyrą.
2. Sukuria įmonę: pavadinimas, įmonės kodas / identifikatorius (pasirenkamas), kontaktai.
3. Automatiškai tampa tos įmonės `Owner`.
4. Sukuria pirmą sandėlį.
5. Sukuria bent vieną produktą / komponentą ir tiekėjo kortelę.
6. Pakviečia darbuotojus.
7. Sistema atidaro dashboard, kuris naujai įmonei rodo realius nulinius rodiklius ir veiksmų nuorodas (ne netikrus testinius duomenis).

### 3.2. Komponentų priėmimas [MVP]

Sandėlininkas pasirenka tiekėją, produktą (pvz., procesorių), gamintojo partijos kodą, kiekį, vienetą, gavimo datą ir sandėlį. Po patvirtinimo atsiranda `GoodsReceipt`, `Batch`, `StockBalance` ir `StockMovement`. Visi kiekiai atitinka vienas kitą.

### 3.3. Gamyba [MVP]

Gamybos darbuotojas pasirenka galutinį produktą (pvz., kompiuterio modelį), gamybos kiekį ir visas pagal BOM reikalingas komponentų partijas. Sistema tikrina BOM ir turimus likučius. Patvirtinus gamybą vienoje Neo4j transakcijoje:

- sumažinami komponentų likučiai;
- užregistruojamos sunaudotos partijos ir tikslūs kiekiai;
- sukuriama nauja pagaminto produkto partija;
- padidinamas pagamintų produktų likutis pasirinktame sandėlyje;
- išsaugomi grafų ryšiai nuo pagamintos partijos iki suvartotų partijų;
- įtraukiamas analitinis įvykis į patikimą perdavimo mechanizmą.

### 3.4. Siunta [MVP]

Logistikos darbuotojas sukuria siuntą iš konkretaus sandėlio konkrečiam gavėjui. Siuntos eilutėse nurodo **konkrečias partijas ir kiekius**, ne vien produkto pavadinimus. Patvirtinus išsiuntimą atsargos sumažėja, o išsiuntimas įrašomas istorijoje. Būsenos: `Draft` → `Dispatched` → `Delivered` arba `Cancelled` (atšaukimas leidžiamas tik pagal nustatytas taisykles).

### 3.5. Broko nustatymas ir poveikio analizė [MVP]

Kokybės vadybininkas pažymi konkrečią partiją brokuota, pateikia priežastį ir pasirenka **„Analizuoti poveikį“**. Backend per Neo4j seka **visas iš šios partijos gautas gamybos partijas (per kelis lygius)** ir nustato sandėlių likučius bei išsiuntimo faktus. Ekrane pateikiama:

- paveiktų gamybos partijų sąrašas;
- potencialiai paveiktų gaminių kiekiai;
- paveiktų sandėlių likučiai;
- išsiųsti / pristatyti kiekiai ir gavėjai;
- paaiškinamas atsekamumo kelias (grafas);
- veiksmai **„Blokuoti likučius“**, **„Sukurti atšaukimą“**.

### 3.6. Partnerystės [FINAL]

Registruotos įmonės gali inicijuoti partnerystę ir kita įmonė ją turi patvirtinti. Tik tada leidžiama susieti konkretų siuntos perdavimą su gavėjo gauta partija. Išorinis tiekėjas, kuris nesinaudoja sistema, lieka paprastu privačiu `ExternalPartner` įrašu.

### 3.7. Vadovo analitika [FINAL]

Vadovas pasirenka laikotarpį ir pamato, kiek gauta partijų, pagaminta vienetų, išsiųsta siuntų, suregistruota defektų; kokie tiekėjai turėjo daugiausiai probleminių partijų, kaip keitėsi pristatymo trukmė. Šios ataskaitos skaičiuojamos **ClickHouse**, o ne suvaidintu frontend JSON.

---

## 4. Funkciniai reikalavimai (FR)

### 4.1. Paskyros ir įmonės

- **FR-01 [MVP]** Registracija el. paštu ir slaptažodžiu; saugus slaptažodžio hash, ne plaintext.
- **FR-02 [MVP]** Prisijungimas, atsijungimas, dabartinio naudotojo profilis.
- **FR-03 [MVP]** Naujos įmonės sukūrimas ir automatinis `Owner` priskyrimas.
- **FR-04 [MVP]** Aktyvios įmonės pasirinkimas ir narystės patikrinimas kiekvienai tenant-scoped API užklausai.
- **FR-05 [MVP]** Įmonės profilis: pavadinimas, kontaktai, veiklos aprašymas.
- **FR-06 [MVP]** Darbuotojų kvietimai, rolės, aktyvavimo / pašalinimo operacijos.
- **FR-07 [FINAL]** Naudotojas gali būti kelių įmonių narys ir persijungti tarp jų.

### 4.2. Katalogai ir sandėliai

- **FR-08 [MVP]** Sandėlių CRUD, statusas ir adresas; su istorija susijusių sandėlių fizinis trynimas draudžiamas, naudoti archyvavimą.
- **FR-09 [MVP]** Produktų / komponentų katalogas: kodas (SKU), pavadinimas, tipas, matavimo vienetas, kategorija, aprašymas.
- **FR-10 [MVP]** Viena esybė `Product` naudojama ir žaliavai, ir komponentui, ir galutiniam produktui; `productType` nurodo paskirtį.
- **FR-11 [MVP]** Išorinių tiekėjų / klientų kortelės (gali egzistuoti be registruotos įmonės).
- **FR-12 [MVP]** Produkto gamybos specifikacija (BOM): kokių komponentų ir kokių kiekių reikia vienam gaminiui; panaudota BOM versija nebegali būti keičiama (kuriama nauja versija).

### 4.3. Pirkimai, partijos ir atsargos

- **FR-13 [MVP]** Gavimo dokumentas su tiekėju, sandėliu, gavimo data ir viena ar keliomis eilutėmis.
- **FR-14 [MVP]** Kiekviena gauta partija turi vidinį unikalų ID, tiekėjo partijos kodą (nebūtinai globaliai unikalų), produkto ID, kiekį ir matavimo vienetą.
- **FR-15 [MVP]** Peržiūrėti likučius pagal sandėlį, produktą ir partiją.
- **FR-16 [MVP]** Visi atsargų pokyčiai turi apskaitomą `StockMovement` istoriją; likučiai negali būti neigiami.
- **FR-17 [MVP]** Atsargų perkėlimas tarp tos pačios įmonės sandėlių išlaikant partijos kilmę.
- **FR-18 [OPTIONAL]** Pirkimo užsakymai su būsenomis ir gavimų susiejimu.
- **FR-19 [OPTIONAL]** Dalinis gavimas ir dalinis užsakymo įvykdymas.

### 4.4. Gamyba

- **FR-20 [MVP]** Gamybos užsakymo sukūrimas, galutinio produkto ir gamybos kiekio pasirinkimas.
- **FR-21 [MVP]** Pasirinkti tiksliai tas komponentų partijas ir kiekius, kurios bus sunaudotos.
- **FR-22 [MVP]** Patikrinti atsargas ir BOM; atmesti operacijas su nepakankamais ar blokuotais likučiais.
- **FR-23 [MVP]** Patvirtinus gamybą atlikti atominius atsargų pokyčius ir išvestinės partijos sukūrimą.
- **FR-24 [MVP]** Išsaugoti kilmės ryšius taip, kad būtų galima atsekti kelių lygių gamybą (komponentas → mazgas → galutinis gaminys).
- **FR-25 [MVP]** Gamybos užsakymo būsenos `Draft`, `Completed`, `Cancelled`, aiški draudžiamų perėjimų logika.

### 4.5. Siuntos ir partneriai

- **FR-26 [MVP]** Siuntos su gavėju, šaltinio sandėliu, būsenomis ir partijų / kiekių eilutėmis.
- **FR-27 [MVP]** Išsiuntimas sumažina atsargas vienoje transakcijoje, įrašo `StockMovement` ir siuntos istoriją.
- **FR-28 [MVP]** Siuntos pristatymo užfiksavimas; istorinis duomenų išsaugojimas.
- **FR-29 [FINAL]** Registruotos įmonės partnerystės užklausa, patvirtinimas, atmetimas, atšaukimas.
- **FR-30 [FINAL]** Dvi įmonės gali patvirtintai susieti išsiųstą partiją su gavėjo priimta partija per ribotą bendro perdavimo įrašą.
- **FR-31 [FINAL]** Partneriui prieinama tik konkreti leista bendro sandorio informacija; kiti tiekėjai, klientai, vidiniai sandėliai ir personalas nematomi.
- **FR-32 [FINAL]** Broko įspėjimai perduodami tik tiesiogiai susijusiems partneriams; detalesnė grandinės informacija pateikiama tik su atskiru leidimu.

### 4.6. Kokybės kontrolė ir atsekamumas

- **FR-33 [MVP]** Registruoti kokybės incidentą, nurodant priežastį, partijas, būseną ir laiką.
- **FR-34 [MVP]** Suskaičiuoti visus potencialiai paveiktus **tos pačios įmonės** išvestinių partijų mazgus, naudojant Neo4j grafą.
- **FR-35 [MVP]** Parodyti iš kur partija atsirado (upstream) ir į kokias partijas ji pateko (downstream).
- **FR-36 [MVP]** Prie poveikio analizės pateikti sandėlių likučius, siuntas, gavėjus, kiekius ir grafinių ryšių paaiškinimą.
- **FR-37 [MVP]** Blokuoti paveiktų partijų likučius, kad jų neleistų sunaudoti gamyboje ar išsiųsti.
- **FR-38 [MVP]** Sukurti atšaukimo bylą (`RecallCase`), pridėti paveiktas partijas, užduotis ir būsenas.
- **FR-39 [FINAL]** Per patvirtintus perdavimus atsekti poveikio pranešimus į kitą registruotą įmonę, neatskleidžiant neteisėtų duomenų.
- **FR-40 [FINAL]** Atšaukimo veiksmų ir rezultatų istorija.

### 4.7. Analitika, spartinimas ir paieška

- **FR-41 [MVP]** Redis cache taikyti poveikio analizei, kuri vykdo sudėtingą grafų perėjimą ir suvestinių skaičiavimą.
- **FR-42 [MVP]** Redis cache taikyti bent vienai papildomai dažnai naudojamai agregacijai (pvz., įmonės dashboard arba sandėlių suvestinei).
- **FR-43 [MVP]** Cache invaliduoti po duomenų pakeitimų, turėti TTL ir rodyti cache hit / miss techninėje demonstracijoje.
- **FR-44 [FINAL]** Perduoti domeno įvykius į ClickHouse, nesupainiojant jo su operacine DB.
- **FR-45 [FINAL]** Ataskaitos pagal laikotarpį, įmonę, tiekėją / produktą ir įvykio tipą.
- **FR-46 [FINAL]** Analitikos dashboard su tikrais iš ClickHouse grąžintais duomenimis.
- **FR-47 [MVP]** Produktų, partijų, sandėlių ir siuntų filtravimas ir puslapiavimas; tam nereikia Elasticsearch.

### 4.8. Sistemos administravimas ir dokumentacija

- **FR-48 [MVP]** OpenAPI / Swagger dokumentacija visiems API endpoint'ams.
- **FR-49 [MVP]** Validacija, struktūrizuotos klaidos, `401`, `403`, `404`, `409`, `422` semantika.
- **FR-50 [MVP]** Audit log kritiniams veiksmams (rolės pakeitimas, partijų blokavimas, gamybos patvirtinimas, siuntos išsiuntimas, partnerystės leidimas).
- **FR-51 [MVP]** Docker Compose, README ir testinių duomenų generatorius.
- **FR-52 [FINAL]** Pranešimų sąrašas aplikacijoje (kvietimai, broko įspėjimai, partnerystės užklausos).
- **FR-53 [FINAL]** Ataskaitų CSV eksportas su aktyvios įmonės autorizavimu.

---

## 5. Technologijos ir architektūra

### 5.1. Siūlomas stack

| Sluoksnis | Technologija | Konkretus tikslas |
|---|---|---|
| UI | React, TypeScript, Vite | Paprasta administravimo sąsaja |
| Vizualizacijos | React Flow (`@xyflow/react`) arba lygiavertis komponentas | Atsekamumo grafo peržiūra |
| API | ASP.NET Core Minimal APIs, C# | Verslo logika, REST, autentifikacija, OpenAPI |
| Pagrindinė operacinė DB | **Neo4j Community** | Įmonės, atsargos, gamyba, siuntos, ryšiai ir atsekamumas |
| Neo4j prieiga | Oficialus `Neo4j.Driver` .NET paketas | Parametrizuotos Cypher užklausos ir transakcijos |
| Cache | **Redis** | Grafų analizės ir agregacijų spartinimas |
| Analitinė DB | **ClickHouse** | Ilgalaikė analitinių įvykių istorija, raportai |
| Fono procesai | ASP.NET Core `BackgroundService` | Outbox įvykių pristatymas į ClickHouse, pranešimai |
| API dokumentacija | OpenAPI / Swagger UI | API schemos, užklausų bandymas |
| Infrastruktūra | Docker Compose | Vietinis kelių paslaugų paleidimas |
| Testavimas | xUnit + backend integraciniai testai; frontend testai | Verslo taisyklės ir tenant izoliacija |
| Versijų kontrolė | Git | Patikima projekto istorija |

**Versijos:** naudoti suderinamas, palaikomas versijas ir jas fiksuoti projektų / Compose failuose; vengti nekontroliuojamo `latest` naudojimo galutiniame sprendime. Įgyvendinant patikrinti oficialių paketų suderinamumą.

### 5.2. Komponentų komunikacija

```mermaid
flowchart TB
    User[Naudotojas naršyklėje] --> UI[React frontend]
    UI <-->|HTTPS / REST JSON| API[ASP.NET Core Web API]
    API <-->|Cypher Bolt / transakcijos| NEO[(Neo4j operacinė DB)]
    API <-->|cache-aside| REDIS[(Redis)]
    API -->|analitinės užklausos| CH[(ClickHouse)]
    NEO -->|patikima outbox eilė| WORKER[BackgroundService]
    WORKER -->|idempotentinis įvykių perdavimas| CH
```

**Svarbu:** browser tiesiogiai nepasiekia Neo4j, Redis ir ClickHouse. Tik backend bendrauja su DB. Įmonės teisių tikrinimas vykdomas backend.

### 5.3. Kodėl būtent šios DB?

**Neo4j:** pagrindinė vertė – daugiapakopės tiekimo grandinės. Norint surasti visus produktus, kilusius iš vienos brokuotos partijos, reikia pereiti per `Batch → ProductionOrder → Batch → ShipmentLine → Recipient` ryšius. Tai pagrindinis argumentas grafų DB. **Ne** dėl to, kad Neo4j „tiesiog NoSQL“.

**Redis:** pakartotinės grafų atsekamumo užklausos gali būti brangios. Spartinama paruošta poveikio analizė ar įmonės suvestinė. Kritinių atsargų, partijų ir siuntų **negalima saugoti tik Redis**.

**ClickHouse:** daugybė veiklos įvykių (`goods_received`, `production_completed`, `shipment_dispatched`, `quality_incident_created`, `recall_started`, taip pat peržiūrų įvykiai) ir periodiniai agreguoti raportai. ClickHouse **nevaldo** atsargų ar verslo transakcijų.

**Kodėl ne Elasticsearch?** Dėstytojo sąlyga leidžia pasirinkti analitiką arba pilno teksto paiešką. Pasirenkama analitika; bazinė filtrinė paieška įgyvendinama per Neo4j indeksus.

**Kodėl ne MongoDB ar Cassandra?** Jos galėtų saugoti dalį duomenų, bet projekto svarbiausia operacija yra ne laisva JSON struktūra ar telemetrijos rašymo srautas, o grafų keliai ir priklausomybės. Dėl to Neo4j suteikia konkrečią naudą.

---

## 6. Neo4j duomenų modelis

### 6.1. Bendros taisyklės

- Kiekvienas mazgas turi **stabilų UUID** `id`. Jis nenaudoja vidinių Neo4j elementų ID kaip viešojo API identifikatoriaus.
- Visi privatūs įmonės objektai turi `companyId`, `createdAt`, `updatedAt`; kitų organizacijų duomenys negrąžinami.
- Neaktyvūs katalogų objektai **archyvuojami**, o ne fiziškai naikinami, jeigu jie jau panaudoti istorijoje.
- `Company` ir `User` yra bendri identiteto mazgai; jų matomumas vis tiek ribojamas API leidimais.
- Kiekvienas prekių kiekis turi matavimo vienetą; P0 naudoti vienetus `pcs`, `kg`, `m`, kai keitimas tarp skirtingų vienetų nėra automatinis. Operacijose leisti tik suderinamus vienetus.
- Tiekėjo išorinis partijos kodas **nėra globaliai unikalus**. Tik vidinis sistemos UUID yra unikalus.
- Partijos kilmės ryšys išlieka ir perkėlus atsargas tarp sandėlių arba išsiuntus dalį kiekio.

### 6.2. Mazgų tipai

| Mazgas (label) | Pagrindiniai atributai ir paskirtis |
|---|---|
| `Company` | `id`, `name`, `registrationCode?`, `status`, `createdAt` |
| `User` | `id`, `email`, `passwordHash`, `displayName`, `createdAt` |
| `Membership` | `id`, `companyId`, `userId`, `roles[]`, `status` |
| `Invitation` | `id`, `companyId`, `email`, `role`, `expiresAt`, `status` |
| `PartnerRequest` | `id`, `fromCompanyId`, `toCompanyId`, `status`, `createdAt` |
| `PartnerRelationship` | `id`, `companyAId`, `companyBId`, `status`, `allowedScopes[]` |
| `ExternalPartner` | `id`, `companyId`, `name`, `kind`, `contactEmail?` |
| `Warehouse` | `id`, `companyId`, `code`, `name`, `address`, `isActive` |
| `Product` | `id`, `companyId`, `sku`, `name`, `productType`, `unit`, `isActive` |
| `BomVersion` | `id`, `companyId`, `productId`, `version`, `status` |
| `BomItem` | `id`, `companyId`, `requiredQuantity`, `unit` |
| `PurchaseOrder` | `id`, `companyId`, `number`, `status`, `supplierId` |
| `PurchaseOrderLine` | `id`, `companyId`, `productId`, `orderedQty`, `receivedQty` |
| `GoodsReceipt` | `id`, `companyId`, `supplierId`, `warehouseId`, `receivedAt`, `status` |
| `GoodsReceiptLine` | `id`, `companyId`, `productId`, `batchId`, `quantity` |
| `Batch` | `id`, `companyId`, `productId`, `batchCode`, `sourceBatchCode?`, `quantityCreated`, `qualityStatus`, `createdAt` |
| `StockBalance` | `id`, `companyId`, `warehouseId`, `batchId`, `availableQty`, `blockedQty` |
| `StockMovement` | `id`, `companyId`, `batchId`, `warehouseId`, `movementType`, `qty`, `occurredAt`, `referenceId` |
| `StockTransfer` | `id`, `companyId`, `fromWarehouseId`, `toWarehouseId`, `status` |
| `ProductionOrder` | `id`, `companyId`, `productId`, `qtyToProduce`, `qtyProduced`, `status`, `completedAt?` |
| `MaterialConsumption` | `id`, `companyId`, `sourceBatchId`, `quantity`, `unit` |
| `Shipment` | `id`, `companyId`, `warehouseId`, `recipientType`, `recipientId`, `status`, `dispatchedAt?` |
| `ShipmentLine` | `id`, `companyId`, `batchId`, `quantity`, `unit` |
| `TransferLink` | `id`, `senderCompanyId`, `receiverCompanyId`, `sourceShipmentLineId`, `recipientReceiptLineId`, `qty`, `status` |
| `QualityIncident` | `id`, `companyId`, `batchId`, `reason`, `severity`, `status`, `createdAt` |
| `RecallCase` | `id`, `companyId`, `reference`, `status`, `openedAt` |
| `RecallAction` | `id`, `companyId`, `recallId`, `actionType`, `status`, `performedAt?` |
| `Notification` | `id`, `companyId`, `recipientUserId`, `type`, `message`, `readAt?` |
| `AuditEntry` | `id`, `companyId`, `actorUserId`, `action`, `entityId`, `occurredAt` |
| `OutboxEvent` | `id`, `companyId`, `eventType`, `payloadJson`, `occurredAt`, `publishedAt?`, `attemptCount` |

**MVP būtini** pirmiausia: `Company`, `User`, `Membership`, `Invitation`, `ExternalPartner`, `Warehouse`, `Product`, `Batch`, `StockBalance`, `StockMovement`, `GoodsReceipt`, `GoodsReceiptLine`, `ProductionOrder`, `MaterialConsumption`, `Shipment`, `ShipmentLine`, `QualityIncident`, `RecallCase`, `AuditEntry`, `OutboxEvent`. Kiti išplečia galutinę sistemą.

### 6.3. Pagrindiniai ryšiai

| Ryšys | Reikšmė |
|---|---|
| `(Company)-[:HAS_MEMBERSHIP]->(Membership)-[:FOR_USER]->(User)` | Įmonės nariai |
| `(Company)-[:OWNS]->(Warehouse)` | Sandėlio savininkė |
| `(Company)-[:CATALOGS]->(Product)` | Produktas įmonės kataloge |
| `(Product)-[:HAS_BOM]->(BomVersion)` | Produkto gamybos specifikacija |
| `(BomVersion)-[:HAS_ITEM]->(BomItem)-[:REQUIRES_PRODUCT]->(Product)` | Kokio komponento reikia |
| `(Batch)-[:INSTANCE_OF]->(Product)` | Partijos produktas |
| `(GoodsReceipt)-[:HAS_LINE]->(GoodsReceiptLine)-[:CREATED_BATCH]->(Batch)` | Gavimas sukuria atsargų partiją |
| `(StockBalance)-[:FOR_BATCH]->(Batch)` | Konkrečios partijos likutis |
| `(StockBalance)-[:IN_WAREHOUSE]->(Warehouse)` | Kur saugomas likutis |
| `(ProductionOrder)-[:CONSUMED]->(MaterialConsumption)-[:FROM_BATCH]->(Batch)` | Tiksliai suvartotos partijos ir kiekiai |
| `(ProductionOrder)-[:PRODUCED]->(Batch)` | Iš gamybos gauta partija |
| `(Batch {output})-[:DERIVED_FROM]->(Batch {input})` | Tiesioginis atsekamumo ryšys (su referenciniais kiekiais) |
| `(Shipment)-[:HAS_LINE]->(ShipmentLine)-[:FROM_BATCH]->(Batch)` | Siuntos sudėtis |
| `(QualityIncident)-[:AFFECTS]->(Batch)` | Probleminė partija |
| `(RecallCase)-[:TRIGGERED_BY]->(QualityIncident)` | Atšaukimo priežastis |
| `(RecallCase)-[:HAS_ACTION]->(RecallAction)` | Atšaukimo veiksmai |
| `(PartnerRelationship)-[:CONNECTS]->(Company)` | Patvirtinta partnerystė |
| `(TransferLink)-[:SENDER_LINE]->(ShipmentLine)` | Išsiuntimo pusė |
| `(TransferLink)-[:RECEIVER_LINE]->(GoodsReceiptLine)` | Priėmimo pusė |

**Esminis kelias:**

```mermaid
flowchart LR
  S[Procesorių partija CPU-100] -->|suvartota gamyboje| P[Gamybos užsakymas]
  P -->|pagaminta| B[Kompiuterių partija PC-200]
  B --> W[Sandėlio likutis]
  B --> L[Siuntos eilutė]
  L --> R[Gavėjas / kitos įmonės priėmimas]
```

### 6.4. Pavyzdiniai duomenys

Komponento partija:

```json
{
  "id": "guid-batch-001",
  "companyId": "guid-techlt",
  "productId": "guid-cpu-product",
  "batchCode": "CPU-100",
  "sourceBatchCode": "CHIP-2026-1042",
  "quantityCreated": 500,
  "unit": "pcs",
  "qualityStatus": "Approved",
  "createdAt": "2026-11-11T10:00:00Z"
}
```

Gamybos įvesties ir išvesties pavyzdys:

- Į TechLT sandėlį priimta **500 CPU** iš partijos `CPU-100`.
- TechLT surenka **100 kompiuterių** ir sunaudoja **100 CPU** iš `CPU-100` bei kitas BOM nurodytas komponentų partijas (pvz., RAM, SSD ir korpusus).
- Sukuriama `PC-200` partija su **100 vnt.** ir ryšys `PC-200 -[:DERIVED_FROM]-> CPU-100`.
- TechLT išsiunčia ComputerPro **40 vnt.** iš `PC-200`.
- TechLT sandėlyje lieka **60 vnt. `PC-200`** ir **400 vnt. CPU-100**.
- Aptikus `CPU-100` defektą, potencialiai paveikta **100 kompiuterių**: 60 sandėlyje ir 40 išsiųsta. **400 nesunaudotų CPU taip pat turi būti blokuojami / rodomi kaip tiesiogiai paveikti.**

### 6.5. Tikslumo taisyklė dėl partijų maišymo

Jei vienai pagamintai partijai naudojamos kelios komponentų partijos ir sistema **nežino**, kuriame konkrečiame galutinio produkto vienete panaudotas kuris komponentas, poveikio analizė turi pateikti **konservatyvią potencialiai paveiktų vienetų ribą**, o ne apsimesti, kad žino konkrečius serijinius numerius. Pavyzdžiui, viename 100 vnt. gamybos užsakyme naudojant dvi tos pačios detalės partijas, visas išvesties 100 vnt. partijos kiekis gali būti *potencialiai* paveiktas, kol nėra tikslesnės serijinės apskaitos. UI žymėti **„potencialiai paveikti“**, ne „patvirtintai brokuoti“.

### 6.6. Indeksai ir apribojimai

- Unikalūs mazgų `id` indeksai svarbiausiems tipams.
- Composite indeksai `(companyId, sku)` produktų paieškai, `(companyId, batchCode)` partijoms, `(companyId, status)` aktyvių operacijų filtravimui.
- Verslo unikalumą (pvz., SKU vienos įmonės ribose, kvietimų dubliavimą) užtikrinti DB unikalumo constraint arba saugia transakcine patikra. Neo4j Community palaiko property uniqueness constraints, bet kai kurie advanced constraint tipai yra Enterprise-only – jų nenaudoti kaip privalomų.
- Laikyti papildomą bendrą unikalų `tenantKey = companyId + ':' + normalizedBusinessKey`, jei tai paprasčiausia techniškai patikima alternatyva.
- Visus Cypher parametrus perduoti **parametrizuotai**, o ne konkatenacijomis.
- Visose read/write užklausose patikrinti aktyvios įmonės nuosavybę, nepriklausomai nuo UI perduoto objekto ID.

Pavyzdinė schema:

```cypher
CREATE CONSTRAINT company_id IF NOT EXISTS
FOR (c:Company) REQUIRE c.id IS UNIQUE;

CREATE CONSTRAINT product_id IF NOT EXISTS
FOR (p:Product) REQUIRE p.id IS UNIQUE;

CREATE CONSTRAINT batch_id IF NOT EXISTS
FOR (b:Batch) REQUIRE b.id IS UNIQUE;

CREATE INDEX batch_company_code IF NOT EXISTS
FOR (b:Batch) ON (b.companyId, b.batchCode);
```

Indeksų migracijas laikyti versijuotais `.cypher` failais; vykdyti startuojant arba specialia `db-migrate` komanda, ne kiekvieną kartą atsitiktinai.

---

## 7. Įmonių izoliacija, partnerystės ir saugumas

### 7.1. Izoliacijos modelis

- Naudotojo JWT saugo **naudotojo** tapatybę; aktyvi įmonė perduodama `X-Company-Id` antrašte arba analogiškai valdomame kontekste. **Backend kiekvieną kartą patikrina narystę ir rolę**.
- Nė viena tenant-scoped operacija negali tiesiog vykdyti `MATCH (n {id:$id})` ir grąžinti rezultatą nepatikrinusi `n.companyId == activeCompanyId` (išskyrus aiškiai specializuotą partnerystės atsakymą).
- Neužtenka filtruoti tik pradinį grafo mazgą: **visi grąžinami mazgai ir ryšiai** turi būti autorizuoti; analizė negali nutekinti kitos įmonės klientų, sandėlių, darbuotojų ar siuntų.
- Neegzistuojantis ir neprieinamas privatus objektas iš išorės grąžinami kaip `404`, kad identifikatoriais nebūtų galima spėlioti apie kitos įmonės duomenis.
- Keičiant aktyvią įmonę UI išvalomas ankstesnės įmonės React query/cache kontekstas; Redis raktai taip pat atskirti `companyId`.
- Partneriui neleidžiama laisva Cypher grafo paieška ar nefiltruotas `export all`.

### 7.2. Partnerystės būsenos [FINAL]

`Pending` → `Approved` / `Rejected`; `Approved` → `Revoked`.

Partnerystę patvirtina tik įgalioti abiejų įmonių naudotojai. Viena įmonė negali vienašališkai paskelbti, kad turi prieigą prie kitos įmonės duomenų.

Registruotą partnerį susieti naudojant **patvirtintą pakvietimą** (pavyzdžiui, vienkartinį partnerystės kodą ar registruoto paskyros administratoriaus patvirtinimą), ne vien sutampančiu įmonės pavadinimu.

### 7.3. Išoriniai tiekėjai

Įmonė gali sukurti `ExternalPartner` net jei partneris nėra registruotas. Toks įrašas **priklauso tik sukūrusiai įmonei**. Tai nėra globalus `Company` mazgas ir nesuteikia jokio automatinio duomenų bendrinimo.

### 7.4. Patvirtinti perdavimai tarp įmonių [FINAL]

Scenarijus: TechLT išsiunčia `PC-200` 40 vnt. ComputerPro. ComputerPro priima šią siuntą ir savo sistemoje sukuria gavimo eilutę bei gavėjo partiją. Po abipusio patvirtinimo `TransferLink` susieja **konkrečią** TechLT `ShipmentLine` ir ComputerPro `GoodsReceiptLine`.

Svarbu:

- Kiekis ir vienetas abiejose pusėse turi sutapti arba būti suderinamai suderinti (daliniai perdavimai – atskiros eilutės / ryšiai).
- Kita įmonė negauna tiesioginės teisės skaityti siuntėjo `StockBalance`, kitų sandėlių ar kitų pirkėjų sąrašo.
- Leidžiama saugoti mažą **bendrą transfer metadata**: abiejų įmonių ID, jų patvirtinti bendri partijos / siuntos referenciniai kodai, kiekis ir būsenos.
- Jei siuntėjas paskelbia partiją brokuota, gavėjui siunčiamas pranešimas apie **jo priimtą partiją**, bet siuntėjas negauna visų gavėjo klientų duomenų.
- Tolesniam grandinės atsekimui sudaromas **ribotas partneriams siunčiamų pranešimų kelias**; pagal nutylėjimą kiekviena įmonė analizuoja savo dalį. Tiesiogiai įmonės naudotojui grąžinti visą svetimą grafą draudžiama.
- Atšaukus partnerystę naujas bendrinimas sustabdomas; audituoti, bet nesunaikinti jau užregistruotų istorinių verslo operacijų. Istorinis gavimo faktas išlieka vidiniame grafe, tačiau partnerio duomenų skaitymo teisės peržiūrimos.

### 7.5. Autentifikacija ir auditas

- Slaptažodžius saugoti naudojant patikimą password hasher (pvz., ASP.NET Core Identity `PasswordHasher` arba Argon2id biblioteka).
- HTTPS gamybinėje aplinkoje; local dev gali naudoti http su aiškiai apibrėžta konfigūracija.
- JWT galiojimas ribotas; jei įgyvendinami refresh token'ai, juos saugoti saugiai ir su atšaukimo galimybe.
- API naudoti validaciją, aiškius `ProblemDetails`, structured logging, negrąžinti stack trace vartotojui.
- Visi administraciniai, atsargų ir atšaukimo veiksmai audituojami nurodant `actorUserId`, `companyId`, `entityId`, laiką ir veiksmą.
- Negalima loguoti slaptažodžių, token'ų ar pilnų prisijungimo antraščių.

---

## 8. Kritinė verslo logika

### 8.1. Atsargų invariantai

1. `availableQty >= 0`, `blockedQty >= 0`.
2. Blokuotas kiekis negali būti panaudotas gamyboje ar išsiųstas.
3. Kiekviena su likučiu susijusi operacija sukuria audituojamą `StockMovement`.
4. Gavimai, gamyba, perkėlimai ir siuntų patvirtinimai turi būti **atominės operacijos** Neo4j transakcijose.
5. Vienos partijos skirtinguose sandėliuose likučiai atskiri. Unikalus `StockBalance` skaičiuojamas pagal `(companyId, warehouseId, batchId)`.
6. Neleidžiama sunaudoti / išsiųsti daugiau kiekio nei tuo metu yra laisvo likučio, net esant lygiagrečioms užklausoms.
7. `Draft` dokumentas nieko nejuda; atsargų pokytis vyksta tik patvirtinimo metu.
8. Pakartotinis to paties patvirtinimo HTTP request'as neturi pakartotinai nuskaityti atsargų; naudoti saugų statuso perėjimą / idempotency key.

### 8.2. Transakcijų pavyzdys

Gamybos patvirtinimas vienoje Neo4j write-transakcijoje:

1. Rasti aktyvios įmonės gamybos užsakymą su būsena `Draft`.
2. Patikrinti BOM, pasirinktų partijų ir sandėlių priklausomybę tai pačiai įmonei.
3. Patikrinti laisvus kiekius ir kokybės statusą.
4. Atimti sunaudotus kiekius ir sukurti judėjimus.
5. Sukurti pagamintą partiją, jos likutį, kilmės ryšius.
6. Užsakymui suteikti `Completed`, išsaugoti audit įrašą ir outbox įvykį.
7. Commit. Jei nors vienas žingsnis nepavyko – **rollback viskam**.

Redis atnaujinamas **tik po sėkmingo commit**, ne kaip tiesos šaltinis. ClickHouse įvykis bus pristatytas asinchroniškai iš outbox.

### 8.3. Atsekamumo algoritmas

**Downstream:** nuo brokuotos `Batch` surasti visus `Batch` mazgus, kurių (tiesioginė ar netiesioginė) kilmė rodo į pradinę partiją. Grafo ryšio kryptis `output -[:DERIVED_FROM]-> input`, todėl downstream paieška vyksta *atvirkštine* šio ryšio kryptimi. Toliau sujungti rastas partijas su sandėlių likučiais ir siuntų eilutėmis.

**Upstream:** nuo pagamintos partijos eiti `DERIVED_FROM` link jos įvesties komponentų ir jų kilmės.

**Rezultato modelis:**

```json
{
  "rootBatchId": "guid-batch-001",
  "scope": "CurrentCompany",
  "isPotentialImpact": true,
  "impactedBatches": [
    { "batchId": "guid-pc200", "productName": "Gaming PC X1", "potentiallyImpactedQuantity": 100 }
  ],
  "inventory": [
    { "warehouseId": "guid-vilnius", "batchId": "guid-pc200", "availableQuantity": 60 }
  ],
  "shipments": [
    { "shipmentId": "guid-shipment-001", "batchId": "guid-pc200", "quantity": 40, "status": "Dispatched" }
  ],
  "graph": { "nodes": [], "edges": [] },
  "cache": { "status": "MISS" }
}
```

- Pateikti ir **tiesiogiai paveiktą šakninę partiją** bei jos likutį, ne tik gaminius.
- Jei keli atsekamumo keliai veda į tą pačią partiją, jos vienetų skaičiaus **nedvigubinti**.
- Limitai: apsaugoti nuo ciklų, riboti maksimalų gylį (pvz., 10) ir grafinių elementų skaičių (pvz., 1 000), numatyti puslapiavimą ar `truncated=true`.
- Apribojimai dokumentuojami UI, kad ribotas skaičiavimas neatrodytų kaip visiškai išsami analizė.
- Poveikio analizė pagal nutylėjimą vykdoma **tik aktyvios įmonės privačiuose mazguose**; tarp įmonių einama tik per autorizuotus perdavimo ryšius, grąžinant ribotą informaciją.
- Sprendžiant prekių blokus, atlikti naują būsenos patikrą operacinėje DB; **nespręsti pagal galimai pasenusį Redis cache**.

### 8.4. Atšaukimo veiksmai

`RecallCase` turi `Open`, `InProgress`, `Resolved`, `Cancelled`. Galimi `RecallAction`: `BlockInventory`, `NotifyPartner`, `ContactRecipient`, `InspectBatch`, `ReleaseAfterInspection`, `DisposeBatch`. Pirmame variante pakanka registruoti / keisti veiksmų būsenas ir rodyti istoriją; nereikia tikro išorinio komunikacijos providerio.

---

## 9. Redis cache projektavimas

### 9.1. Būtini cache naudojimo atvejai

| Operacija | Redis rakto pavyzdys | Kodėl verta cache'inti |
|---|---|---|
| Broko poveikio analizė | `st:v1:company:{companyId}:impact:{batchId}:v{graphVersion}` | Kelių lygių grafų perėjimas ir suvestinių generavimas |
| Dashboard suvestinė | `st:v1:company:{companyId}:dashboard:{period}` | Pakartotinės kelių kolekcijų agregacijos |
| Sandėlių suvestinė | `st:v1:company:{companyId}:stock-summary:{warehouseId}` | Pasikartojanti grupavimo užklausa |

### 9.2. Cache-aside taisyklės

1. API tikrina įmonės narystę ir autorizaciją **prieš grąžindama Redis rezultatą**.
2. Cache hit – grąžina saugotą, teisingai apribotą rezultatą.
3. Cache miss – skaičiuoja Neo4j, įrašo į Redis su TTL, grąžina klientui.
4. Po duomenų pakeitimo invaliduoti susijusių suvestinių įrašus arba pakeisti jų versijos numerį.
5. Bandomasis TTL: poveikio analizė 60 s, dashboard 30–60 s, sandėlio suvestinė 30 s. Tai **konfigūracija**, ne nekintamos reikšmės.
6. Kai Redis neveikia, sistema toliau turi skaityti iš Neo4j (lėčiau, bet teisingai); Redis neprivalo būti vienintelis tiesos šaltinis.
7. Partnerių duomenų autorizacija gali keistis – pagal nutylėjimą partnerių grafų analizės necache'inti arba naudoti leidimų/partnerystės versijas rakto sudaryme.
8. API atskirame dev / demo diagnostikos režime grąžina `X-Cache: HIT|MISS|BYPASS`, kad galima būtų pademonstruoti realų cache veikimą; produkcijoje tokios diagnostikos nereikia rodyti visiems.

**Nenaudoti Redis kaip vienintelės atsargų registravimo vietos.**

---

## 10. ClickHouse analitika

### 10.1. Kam skirta?

Kaupti istorinius įvykius ir pagal juos skaičiuoti rodiklius. ClickHouse **nepakeičia Neo4j** ir nenaudojama operacinių dokumentų redagavimui.

### 10.2. Analitiniai įvykiai

- `company_registered`
- `warehouse_created`
- `product_created`
- `goods_received`
- `production_completed`
- `stock_transferred`
- `shipment_dispatched`
- `shipment_delivered`
- `quality_incident_created`
- `impact_analysis_requested`
- `recall_started`
- `recall_action_completed`
- `partner_request_approved`
- `dashboard_viewed` (nebūtinai kritinis)

Kiekvienam įvykiui išsaugoti `eventId`, `companyId`, `eventType`, `occurredAt`, `actorUserId?`, `entityType?`, `entityId?`, `quantity?`, `productId?`, `partnerId?`, `metadataJson`.

### 10.3. Įvykių patikimumas

Kadangi Neo4j ir ClickHouse **neturi bendros atominės transakcijos**, operacinio veiksmo metu Neo4j transakcijoje sukuriamas `OutboxEvent`. Po commit `BackgroundService` nuskaitys neperduotus įvykius, išsiųs į ClickHouse ir pažymės kaip perduotus.

- Pristatymas gali kartotis, todėl kiekvienas įvykis turi pastovų `eventId`.
- Analitikos pusėje numatyti idempotentiškumą arba raportų skaičiavimus pagal unikalius `eventId`; vien `INSERT` pakartojimo tikimybė nėra „exactly once“ garantija.
- Nesėkmingus perdavimus kartoti su backoff; parodyti worker būseną loguose.
- Nesėkmė analitikoje neturi atšaukti sėkmingos operacinės gamybos ar siuntos transakcijos.
- Analitikos ataskaitos gali nežymiai atsilikti nuo operacinės būsenos; UI tai nurodo.

### 10.4. Ataskaitos [FINAL]

1. Gauta komponentų / produktų vienetų per dieną, savaitę, mėnesį.
2. Pagamintų produktų kiekis per laikotarpį ir pagal produkto tipą.
3. Išsiųstų ir pristatytų siuntų skaičius per laikotarpį.
4. Vidutinė pristatymo trukmė (tik įvykiai su abiem laiko žymomis; pagal reikalingą įvykio koreliaciją).
5. Kokybės incidentų skaičius pagal tiekėją / produktą / mėnesį.
6. Atšaukimų skaičius ir jų uždarymo trukmė.
7. Poveikio analizių panaudojimo aktyvumas per laiką.

**Pastaba dėl procentų:** jei rodoma „broko procentas“, vardiklis turi atitikti analizuojamą vienetų / partijų visumą. Neskaičiuoti klaidinančio „incidentų / įvykių“ santykio kaip brokuotų vienetų dalies.

### 10.5. ClickHouse įgyvendinimas

Sukurti `analytics_events` lentelę su `MergeTree` šeimos varikliu, laiko skaidymu (pvz., pagal mėnesį) ir efektyvia tvarka (`company_id`, `event_type`, `occurred_at`). Analitinėse užklausose **visada** filtruoti `company_id` pagal patikrintą aktyvią įmonę. Kurti indeksus, materializuotas suvestines arba agreguojančias peržiūras tik jei realiai reikalinga.

---

## 11. API projektas

### 11.1. Konvencijos

- Bazinis kelias: `/api/v1`.
- JSON formatu; datos ISO 8601 UTC.
- Autorizacija: `Authorization: Bearer <jwt>`.
- Aktyvi įmonė: `X-Company-Id: <uuid>` visiems tenant-scoped endpoint'ams; narystė tikrinama serveryje.
- Objektų ID – UUID, ne Neo4j vidiniai identifikatoriai.
- List endpoint'ai: `?page=1&pageSize=20&search=...&sort=...` (limitai, filtrai, stabilus rikiavimas).
- Atsako modelis: `{ "items": [...], "page": 1, "pageSize": 20, "totalCount": 57 }`.
- Klaidų modelis: `application/problem+json` su `type`, `title`, `status`, `detail`, `traceId` ir lauko validavimo klaidomis.
- Statusai: `200`/`201` sėkmei, `204` be turinio, `400` blogas formatas, `401` neprisijungęs, `403` nepakanka rolių, `404` nerastas / neprieinamas privatus objektas, `409` verslo būsenų konfliktas, `422` netinkama semantika.
- Kritiniams patvirtinimo veiksmams naudoti `Idempotency-Key` arba unikalų transakcinį statuso perėjimą.
- Dokumentuoti request / response DTO, pavyzdžius ir roles Swagger / OpenAPI.

### 11.2. Endpoint'ų katalogas

#### Auth / įmonės / darbuotojai

| Method | Path | Paskirtis |
|---|---|---|
| POST | `/auth/register` | Registruoti naudotoją |
| POST | `/auth/login` | Prisijungti |
| GET | `/auth/me` | Mano profilis ir narystės |
| POST | `/companies` | Sukurti įmonę |
| GET | `/companies/mine` | Mano įmonių sąrašas |
| GET | `/company` | Aktyvios įmonės profilis |
| PATCH | `/company` | Redaguoti aktyvią įmonę |
| GET | `/company/members` | Įmonės darbuotojai |
| POST | `/company/invitations` | Pakviesti darbuotoją |
| POST | `/invitations/{token}/accept` | Priimti kvietimą |
| PATCH | `/company/members/{id}/roles` | Keisti roles |
| DELETE | `/company/members/{id}` | Išjungti narystę |

#### Sandėliai, katalogas, tiekėjai

| Method | Path | Paskirtis |
|---|---|---|
| GET/POST | `/warehouses` | Sąrašas / kurti |
| GET/PATCH/DELETE | `/warehouses/{id}` | Detalė / redaguoti / archyvuoti |
| GET/POST | `/products` | Sąrašas / kurti |
| GET/PATCH/DELETE | `/products/{id}` | Detalė / redaguoti / archyvuoti |
| GET/POST | `/external-partners` | Išoriniai tiekėjai ir klientai |
| GET/PATCH/DELETE | `/external-partners/{id}` | Detalė / redaguoti / archyvuoti |
| GET/POST | `/products/{id}/bom-versions` | Gamybos specifikacijos |
| GET | `/products/{id}/bom-versions/{versionId}` | BOM detalė |

#### Gavimai, partijos ir atsargos

| Method | Path | Paskirtis |
|---|---|---|
| GET/POST | `/goods-receipts` | Gavimų sąrašas / naujas draft |
| GET | `/goods-receipts/{id}` | Gavimas su eilutėmis |
| POST | `/goods-receipts/{id}/confirm` | Patvirtinti gavimą ir sukurti partijas |
| GET | `/batches` | Partijų sąrašas, filtrai |
| GET | `/batches/{id}` | Partijos detalės, kilmė, likučiai |
| GET | `/inventory/balances` | Likučiai pagal sandėlį / partiją |
| GET | `/inventory/movements` | Atsargų judėjimų istorija |
| POST | `/inventory/transfers` | Sukurti sandėlių perkėlimą |
| POST | `/inventory/transfers/{id}/confirm` | Patvirtinti perkėlimą |

#### Gamyba

| Method | Path | Paskirtis |
|---|---|---|
| GET/POST | `/production-orders` | Sąrašas / gamybos užsakymas |
| GET | `/production-orders/{id}` | Detalė ir sunaudojimo įrašai |
| POST | `/production-orders/{id}/complete` | Patvirtinti gamybą, sunaudoti partijas, pagaminti naują |
| POST | `/production-orders/{id}/cancel` | Atšaukti draft |

#### Siuntos

| Method | Path | Paskirtis |
|---|---|---|
| GET/POST | `/shipments` | Sąrašas / nauja siunta |
| GET | `/shipments/{id}` | Siuntos detalės |
| POST | `/shipments/{id}/dispatch` | Išsiųsti ir nurašyti likučius |
| POST | `/shipments/{id}/deliver` | Pažymėti pristatytą |
| POST | `/shipments/{id}/cancel` | Atšaukti leidžiamą siuntą |

#### Kokybė, atsekamumas, atšaukimai

| Method | Path | Paskirtis |
|---|---|---|
| GET/POST | `/quality-incidents` | Incidentai / naujas defektas |
| GET | `/quality-incidents/{id}` | Incidento detalė |
| POST | `/quality-incidents/{id}/close` | Užbaigti incidentą su priežasties pastaba |
| GET | `/traceability/batches/{id}/upstream` | Partijos kilmės grafas |
| GET | `/traceability/batches/{id}/downstream` | Paveiktų išvestinių partijų grafas |
| GET | `/traceability/batches/{id}/impact` | Pilna poveikio analizė, Redis cache |
| POST | `/batches/{id}/block` | Blokuoti partijos likučius |
| POST | `/batches/{id}/unblock` | Atblokuoti pagal teises ir patikras |
| GET/POST | `/recalls` | Atšaukimų sąrašas / kurti |
| GET | `/recalls/{id}` | Atšaukimo detalė |
| POST | `/recalls/{id}/actions` | Pridėti veiksmą |
| PATCH | `/recalls/{id}/actions/{actionId}` | Keisti veiksmo statusą |
| POST | `/recalls/{id}/resolve` | Užbaigti atšaukimą |

#### Partnerystės [FINAL]

| Method | Path | Paskirtis |
|---|---|---|
| GET/POST | `/partners/requests` | Gautos / išsiųstos užklausos, sukurti |
| POST | `/partners/requests/{id}/approve` | Patvirtinti |
| POST | `/partners/requests/{id}/reject` | Atmesti |
| GET | `/partners` | Patvirtinti partneriai |
| POST | `/partners/{id}/revoke` | Atšaukti partnerystę |
| POST | `/transfers/links` | Susieti abi konkretaus sandorio puses |
| GET | `/transfers/links/{id}` | Tik leistos bendro perdavimo detalės |

#### Suvestinės, raportai, pranešimai, diagnostika

| Method | Path | Paskirtis |
|---|---|---|
| GET | `/dashboard/summary` | Suvestinė, Redis cache |
| GET | `/analytics/overview?from=&to=` | Bendri ClickHouse rodikliai |
| GET | `/analytics/receipts?from=&to=` | Gavimų analitika |
| GET | `/analytics/production?from=&to=` | Gamybos analitika |
| GET | `/analytics/shipments?from=&to=` | Siuntų analitika |
| GET | `/analytics/quality?from=&to=` | Kokybės analitika |
| GET | `/analytics/export?report=&from=&to=` | CSV eksportas |
| GET | `/notifications` | Įmonės / naudotojo pranešimai |
| POST | `/notifications/{id}/read` | Pažymėti perskaitytu |
| GET | `/audit-logs` | Autorizuota veiksmų istorija |
| GET | `/health` | API procesas veikia |
| GET | `/health/ready` | DB / Redis / ClickHouse priklausomybių būsena |

**API apimtis:** maždaug 70 operacijų, priklausomai nuo galutinio GET/POST/PATCH padalijimo. Tai planas, o ne teiginys, kad visos operacijos jau egzistuoja. Codex turi sukurti realius handler'ius, validaciją ir DB operacijas.

### 11.3. Pavyzdiniai DTO

**Pavyzdys: `POST /api/v1/goods-receipts`**

```json
{
  "supplierId": "uuid-external-partner",
  "warehouseId": "uuid-warehouse",
  "receivedAt": "2026-11-11T10:00:00Z",
  "lines": [
    {
      "productId": "uuid-cpu-product",
      "batchCode": "CPU-100",
      "supplierBatchCode": "CHIP-2026-1042",
      "quantity": 500,
      "unit": "pcs"
    }
  ]
}
```

**Pavyzdys: `POST /api/v1/production-orders/{id}/complete`**

```json
{
  "destinationWarehouseId": "uuid-warehouse",
  "outputBatchCode": "PC-200",
  "outputQuantity": 100,
  "consumptions": [
    { "batchId": "uuid-cpu-batch", "warehouseId": "uuid-warehouse", "quantity": 100 },
    { "batchId": "uuid-ram-batch", "warehouseId": "uuid-warehouse", "quantity": 200 },
    { "batchId": "uuid-ssd-batch", "warehouseId": "uuid-warehouse", "quantity": 100 },
    { "batchId": "uuid-case-batch", "warehouseId": "uuid-warehouse", "quantity": 100 }
  ]
}
```

Antras pavyzdys rodo supaprastintą kompiuterio BOM: 1 CPU, 2 RAM moduliai, 1 SSD ir 1 korpusas vienam kompiuteriui. Realus produkto BOM turi būti patikrintas; endpoint'as privalo reikalauti **visų** būtinų komponentų ir jų kiekių.

---

## 12. Frontend / ekranų struktūra

Frontend neturi būti sudėtingas, bet pagrindinės operacijos turi būti **realiai atliekamos per API**.

### 12.1. Navigacija

1. **Login / Register** – paskyros valdymas.
2. **Company onboarding** – sukurti įmonę arba pasirinkti esamą.
3. **Dashboard** – aktyvūs sandėliai, gautos partijos, gamybos užsakymai, siuntos, incidentai, perspėjimai.
4. **Employees** – kvietimai, narystės, rolės.
5. **Warehouses** – sandėlių sąrašas, forma, likučiai.
6. **Products / BOM** – produktai ir receptūros.
7. **Suppliers / Customers** – išoriniai partneriai.
8. **Goods Receipts / Batches** – partijų gavimas ir peržiūra.
9. **Inventory** – likučiai, judėjimai, perkėlimai.
10. **Production** – užsakymai, komponentų parinkimas, patvirtinimas.
11. **Shipments** – išsiuntimas, pristatymas ir istorija.
12. **Quality & Traceability** – incidentai, broko analizė, grafo vizualizacija.
13. **Recalls** – atšaukimų bylos ir veiksmai.
14. **Partners** – užklausos, patvirtinimai, perdavimai [FINAL].
15. **Analytics** – ClickHouse raportai ir grafikai [FINAL].
16. **Notifications / Audit** – pranešimai ir auditas.

### 12.2. Grafinės poveikio analizės ekranas

Kairėje: partijos paieška ir incidento duomenys. Viduryje: interaktyvus grafas su mazgais (partijos, gamybos užsakymai, siuntos). Dešinėje: paveiktų partijų skaičius, likučiai sandėliuose, išsiųsti kiekiai ir galimi atšaukimo veiksmai. Paspaudus mazgą, rodoma **tik autorizuota** informacija. Vienam grafui nustatyti protingą maksimalų atvaizduojamų mazgų skaičių.

### 12.3. UX principai

- Šoninis meniu ir aiškiai nurodyta aktyvi įmonė.
- Lentelės su filtravimu, puslapiavimu, būsenomis ir detalės mygtuku.
- Klaidų ir sėkmės pranešimai, įkėlimo būsenos, tušti sąrašai.
- Prie pavojingų veiksmų (gamybos užbaigimas, išsiuntimas, blokavimas, atšaukimas) – aiškus patvirtinimas.
- Žymėti „potencialiai paveikti“, o ne teigti garantuotą defektą.
- UI rodomos tik aktyviai rolei leidžiamos funkcijos, bet **backend autorizacija privaloma nepriklausomai nuo UI**.

---

## 13. Testavimas ir priėmimo kriterijai

### 13.1. Svarbiausi automatiniai testai

**Autorizacija ir įmonių izoliacija:**

1. TechLT naudotojas negali gauti ComputerPro privataus sandėlio pagal žinomą UUID (`404`).
2. TechLT naudotojas negali pakeisti ComputerPro siuntos ar sandėlio (`404` / `403` pagal kontraktą).
3. Keičiant `X-Company-Id` į įmonę, kurios nariu naudotojas nėra, API neleidžia užklausos.
4. `Viewer` negali patvirtinti gamybos ar blokuoti partijos.
5. Poveikio grafo atsakyme nėra svetimų privačių mazgų be patvirtinto leidimo.
6. Partnerystės užklausa pati savaime nesuteikia prieigos – tik abipusis patvirtinimas.
7. Atšaukus partnerystę nauji duomenų skaitiniai nebeveikia, išskyrus leidžiamą savo operacijų istoriją.

**Atsargos ir gamyba:**

8. Neleidžiamas neigiamas likutis.
9. Dvigubas vieno dokumento patvirtinimas nenurašo atsargų du kartus.
10. Lygiagrečiai bandant išsiųsti daugiau nei yra sandėlyje, tik leistinos operacijos pavyksta.
11. Neteisingas BOM / matavimo vienetas neleidžia užbaigti gamybos.
12. Gamybos klaidos metu nelieka dalinai sukurtos pagamintos partijos.
13. Sandėlių perkėlimas nepraranda kilmės ir išsaugo bendrą kiekį.

**Atsekamumas:**

14. CPU partijos brokas parodo visus iš jos pagamintus kompiuterius.
15. Dviejų ar trijų gamybos lygių grafo analizė veikia.
16. Daugiau nei vienas kelias į tą pačią partiją jos kiekio nedvigubina.
17. Aptinkami šakninės partijos likučiai ir jau išsiųsti išvestiniai gaminiai.
18. Poveikio analizės ribos / `truncated` pažymimos teisingai.
19. Blokuotos atsargos neišsiunčiamos ir nesunaudojamos.

**Redis ir ClickHouse:**

20. Pirmas poveikio analizės kvietimas yra MISS, antras – HIT (kai konfigūracija leidžia).
21. Po gamybos / siuntos / blokavimo pakeitimo susijęs cache invaliduojamas; gaunami švieži skaičiai.
22. Esant išjungtam Redis, pagrindinis skaitymas veikia per Neo4j.
23. Gamybos ar siuntos patvirtinimas sukuria outbox įvykį.
24. Worker įrašo įvykį į ClickHouse, o raportas grąžina atitinkamą rodiklį.
25. Pakartotinis įvykio pristatymas nesukuria dvigubo skaičiavimo.

### 13.2. Kas laikoma įgyvendintu projektu?

- `docker compose up --build` paleidžia servisus be rankinio duomenų „taisymo“.
- Galima prisijungti, sukurti įmonę, sandėlį, produktą, gauti partiją, pagaminti, išsiųsti, užregistruoti broką, analizuoti poveikį ir inicijuoti atšaukimą per **frontend**.
- Ne mažiau kaip trys testinės įmonės turi atskirus duomenis ir bent vieną ribotą partnerių perdavimą.
- Poveikio analizė naudoja **Neo4j grafų užklausas**, o ne iš anksto įrašytą rezultatų sąrašą.
- Redis yra prijungtas ir realiai naudojamas brangioms užklausoms, demonstruojami cache hit/miss bei invalidavimas.
- ClickHouse turi tikrus testinių operacijų / sugeneruotų įvykių duomenis, o grafikai skaito iš jo API.
- API turi Swagger / OpenAPI, aiškius DTO, validaciją ir HTTP statusus.
- Yra README, Git istorija, seed generatorius ir automatiniai testai.
- Neegzistuoja API endpoint'ų, kurie grąžina „demo“ kietai užkoduotus rezultatus vietoj DB.

---

## 14. Sintetiniai testiniai duomenys

Sukurti pakartotinai paleidžiamą `seed` komandą su stabilia logika, kuri:

- sukuria 3 registruotas įmones: `ChipFactory`, `TechLT`, `ComputerPro`;
- sukuria 2–3 naudotojus kiekvienai įmonei su keliais vaidmenimis (slaptažodžius seed režime dokumentuoti kaip **tik lokaliai naudojamus**);
- sukuria bent 5 sandėlius, 15–30 produktų / komponentų ir 20+ partijų;
- sukuria tiekėjų, gavimų, kelis gamybos užsakymus, atsargų perkėlimus ir siuntas;
- iš anksto paruošia CPU-100 → PC-200 → ComputerPro pavyzdį;
- sukuria vieną broko incidentą, vieną atšaukimo bylą;
- sukuria patvirtintą partnerystę ir bent vieną patvirtintą `TransferLink`;
- į ClickHouse sugeneruoja kelis tūkstančius ar dešimtis tūkstančių **aiškiai sintetinių** istorinių įvykių per skirtingas dienas, kad grafikai turėtų prasmingus skaičius;
- leidžia pakartotinį seed paleidimą be dubliavimo arba turi aiškų `reset-demo` režimą, naikinantį **tik demonstracinę** aplinką.

Seed scenarijuje atskirti operacinius duomenis (Neo4j) nuo imitacinių analitinių įvykių (ClickHouse), kad suvestinės netvirtintų klaidingo duomenų tikslumo. Analitinėse kortelėse galima rodyti „Demo data“ žymą.

---

## 15. Atsiskaitymo demonstracijos scenarijus (3–4 min.)

**Prieš demo:** paleisti visą Docker Compose aplinką, paruošti seed duomenis ir naršyklės langus; patikrinti health endpoint'us.

| Laikas | Veiksmas | Ką parodome |
|---|---|---|
| 0:00–0:30 | Prisijungiame kaip TechLT, peržiūrime dashboard ir sandėlius | SaaS, rolės, duomenys priklauso konkrečiai įmonei |
| 0:30–1:10 | Parodome gavimo dokumentą su CPU-100 ir gamybą PC-200 | Operaciniai duomenys bei Neo4j kilmės ryšiai |
| 1:10–1:40 | Parodome PC-200 siuntą ComputerPro ir patvirtintą partnerystę | Sandėliai, siuntos, ribotas tarpįmoninis bendrinimas |
| 1:40–2:35 | Užregistruojame CPU-100 broką ir spaudžiame „Analizuoti poveikį“ | Neo4j downstream grafas: 100 potencialiai paveiktų PC, 60 sandėlyje, 40 išsiųsta; taip pat likę 400 CPU |
| 2:35–3:00 | Pakartotinai kviečiame analizę ir pakeičiame duomenis | Redis MISS → HIT → invalidavimas po pakeitimo |
| 3:00–3:35 | Atidarome atšaukimo bylą ir ClickHouse analitiką | Atšaukimo veiksmai, tikros ataskaitos |
| 3:35–4:00 | Prisijungiame kaip ComputerPro ir tikriname matomumą | Izoliuoti įmonių duomenys ir ribotas partnerio įspėjimas |

**Papildomas paaiškinimas ginimui:** Neo4j pasirinkta dėl kelių lygių partijų kilmės, Redis – dėl brangios poveikio analizės ir suvestinių cache, ClickHouse – dėl atskiros istorinių įvykių analitikos. Kiekviena DB turi skirtingą, patikrinamą paskirtį.

---

## 16. Ne funkciniai reikalavimai (NFR)

- **NFR-01:** visi komponentai vietinėje aplinkoje paleidžiami per Docker Compose.
- **NFR-02:** konfigūracija ir slaptažodžiai perduodami per environment variables / `.env`, neįkeliami į Git (`.env.example` turi būti repozitorijoje).
- **NFR-03:** datos saugomos UTC; UI gali rodyti lokalią laiko zoną.
- **NFR-04:** verslo operacijos nuoseklios, transakcinės ir atsparios kartotinėms užklausoms.
- **NFR-05:** list endpoint'ai turi puslapiavimą; grafų analizės – gylio / rezultatų ribas.
- **NFR-06:** visas CRUD ir grafo funkcionalumas autorizuojamas aktyvios įmonės kontekste.
- **NFR-07:** API turi centralizuotą klaidų apdorojimą, validaciją ir struktūrizuotus logus.
- **NFR-08:** ClickHouse sutrikimas nesustabdo operacinių DB transakcijų; Redis sutrikimas gali lėtinti skaitymą, bet nekeičia teisingumo.
- **NFR-09:** failai ir pagrindiniai prisijungimo duomenys nenaudojami kaip būtina aplikacijos funkcija; jokios priklausomybės nuo išorinių mokamų servisų.
- **NFR-10:** testiniai duomenys sintetiniai; jokių realių klientų ar jautrių duomenų.
- **NFR-11:** jei daromas rezultatų cache matavimas, fiksuoti laiko skirtumus tik toje pačioje aplinkoje; neteigti universalaus greitumo pagerėjimo be matavimo.
- **NFR-12:** aplikacija veikia įprastame kūrėjo kompiuteryje su dokumentuotais sistemos reikalavimais; seed įvykių kiekis konfigūruojamas.

---

## 17. Siūloma repozitorijos struktūra

```text
supplytrace/
├── README.md
├── docker-compose.yml
├── .env.example
├── .gitignore
├── SupplyTrace.sln
├── backend/
│   ├── SupplyTrace.Api/
│   │   ├── Program.cs
│   │   ├── Endpoints/                # Auth, Companies, Warehouses, ...
│   │   ├── Dtos/
│   │   ├── Authorization/
│   │   ├── Middleware/
│   │   └── Configuration/
│   ├── SupplyTrace.Application/
│   │   ├── Services/                 # Business workflows
│   │   ├── Contracts/
│   │   └── Validation/
│   ├── SupplyTrace.Domain/
│   │   ├── Models/
│   │   ├── Enums/
│   │   └── Rules/
│   ├── SupplyTrace.Infrastructure/
│   │   ├── Neo4j/
│   │   ├── Redis/
│   │   ├── ClickHouse/
│   │   ├── Outbox/
│   │   └── Seed/
│   └── SupplyTrace.Tests/
├── frontend/
│   ├── src/
│   │   ├── api/
│   │   ├── auth/
│   │   ├── components/
│   │   ├── features/
│   │   ├── pages/
│   │   ├── routes/
│   │   └── types/
│   └── package.json
├── database/
│   ├── neo4j/migrations/
│   └── clickhouse/migrations/
├── scripts/
│   ├── seed-demo.*
│   └── reset-demo.*
└── docs/
    ├── PROJECT_SPEC.md              # Šis dokumentas
    ├── ARCHITECTURE.md
    ├── DATA_MODEL.md
    ├── API.md
    ├── DECISIONS.md
    ├── IMPLEMENTATION_STATUS.md
    ├── TEST_PLAN.md
    └── DEMO_SCRIPT.md
```

Struktūrą galima šiek tiek supaprastinti, jei neprarandama modulių atskirtis. Projektų vardai / namespace'ai turi būti nuoseklūs.

---

## 18. Codex darbų planas ir kontroliniai punktai

### Etapas 0 – repo ir infrastruktūra [MVP]

- Sukurti Git repo, .NET solution ir React projektą.
- Sukurti Compose: Neo4j, Redis, ClickHouse, API, UI.
- Aplinkos konfigūracija, `health`, `ready`, Swagger, logavimas, migracijos.
- Patikrinti DB jungtis tikrais health check'ais.

**Baigta, kai:** viena komanda paleidžia servisus, Swagger matomas, DB jungtys veikia. Git commit.

### Etapas 1 – autentifikacija ir įmonių izoliacija [MVP]

- Paskyra, login, įmonės sukūrimas, narystės, aktyvios įmonės pasirinkimas, vaidmenų teisės.
- Centralizuotas `TenantContext`, kuriuo privalo naudotis visi privatūs endpoint'ai.
- Integraciniai testai tarp dviejų įmonių.

**Baigta, kai:** TechLT nemato ComputerPro sandėlio net žinodama jo ID. Git commit.

### Etapas 2 – katalogai ir atsargos [MVP]

- Sandėliai, produktai, išoriniai tiekėjai, gavimai, partijos, sandėlių likučiai, stock movements, perkėlimai.
- Transakcijos, neigiamos atsargos draudimas, validacija, testai.

**Baigta, kai:** iš UI galima gauti 500 CPU ir aiškiai matyti likutį bei judėjimą. Git commit.

### Etapas 3 – gamyba, siuntos ir kilmės grafas [MVP]

- BOM sudarymas ir versijos, gamybos užsakymai, komponentų sunaudojimas, išvestinės partijos, `DERIVED_FROM` ryšiai.
- Siuntos, išsiuntimas, pristatymas, gamybos bei siuntų idempotentiškumas.
- Kelių lygių kilmės API.

**Baigta, kai:** iš 500 CPU (ir kitų BOM komponentų) pagaminami 100 PC, 40 išsiunčiama, 60 lieka sandėlyje ir ryšiai matomi grafe. Git commit.

### Etapas 4 – kokybė ir Redis [MVP]

- Incidentai, upstream / downstream analizė, likučiai / siuntos / gavėjai, grafų vizualizacija.
- Atšaukimo bylos, blokavimai, audit.
- Tikras Redis cache su hit/miss ir invalidavimu; testai.

**Baigta, kai:** pažymėjus CPU-100 broką matome 100 potencialiai paveiktų PC ir likusius 400 CPU; cache veikia ir atsinaujina. Git commit.

### Etapas 5 – partnerystės ir pilna kelių įmonių grandinė [FINAL]

- Partnerystės užklausa / patvirtinimas / atšaukimas.
- Patvirtintas perdavimo susiejimas tarp siuntėjo ir gavėjo partijų.
- Riboti pranešimai apie broką partneriui, jokių svetimų privačių duomenų nutekėjimų.
- Izoliacijos ir partnerystės testai.

**Baigta, kai:** ComputerPro mato savo TechLT gautos partijos rizikos įspėjimą, tačiau nemato kitų TechLT sandėlių ar klientų. Git commit.

### Etapas 6 – ClickHouse, demo ir užbaigimas [FINAL]

- Outbox worker, ClickHouse įvykių lentelė ir raportai.
- Dashboard, laiko filtrai, CSV eksportas, patikima pakartotinio pristatymo logika.
- Sintetinių duomenų generatorius, pilni testai, README ir dokumentacija.
- Paruošti demonstracijos scenarijų; patikrinti švarią `docker compose up --build` paleidimo seką.

**Baigta, kai:** veikia visos privalomos DB, atliekama pilna demonstracija ir dokumentacijoje nėra neįgyvendintų funkcijų pateikimo kaip veikiančių. Git commit.

### Papildomi darbai [OPTIONAL]

- Detalesnis pirkimo užsakymų ir dalinių gavimų procesas.
- Specializuotos ilgų grafų optimizacijos.
- Serijinių numerių lygmens atsekamumas.
- Importas iš CSV, pažangūs grafų filtrai, automatinis pranešimų siuntimas el. paštu.
- Detalesnė produkto BOM versijų ir keitimų istorija.

---

## 19. Svarbiausios rizikos ir projektavimo sprendimai

| Rizika | Sprendimas |
|---|---|
| Neo4j Community nėra enterprise-level multi-database / fine-grained subgraph permissions | Viena DB, privačių mazgų `companyId`, privaloma **aplikacijos lygio autorizacija**, integraciniai IDOR testai |
| Neteisingas Neo4j modelis tampa „reliacinėmis lentelėmis kaip mazgais“ | `DERIVED_FROM`, `CONSUMED`, `PRODUCED`, `SENDER_LINE`, `RECEIVER_LINE` tikriems grafų keliams |
| Nepatikima atsargų apskaita | Transakcijos, invariantai, stock movements, concurrent write testai |
| Partnerystė praleidžia svetimus duomenis | Ribotas TransferLink DTO, aiškios dalinimosi teisės, izoliacijos testai |
| Redis grąžina pasenusį rezultatą | TTL + invalidacija + operacinių sprendimų perskaičiavimas Neo4j |
| ClickHouse event dubliavimas | Outbox `eventId`, pakartotinio pristatymo atpažinimas / deduplikacija |
| Neteisingas „paveiktų vienetų“ skaičius | Skirti partijos kiekį nuo likučio ir siuntų; potencialų poveikį nuo patvirtinto |
| Didelis scope ir nespėjimas | Aiški etapų tvarka ir MVP → FINAL prioritetai |
| Demo sudėtinga paruošti | Deterministinis seed, paruošti 3 vartotojai / 3 įmonės, DEMO_SCRIPT |

---

## 20. Ką reikia pateikti dėstytojui

1. **Git repozitoriją** su veikiančiu kodu, Compose ir README.
2. **API dokumentaciją** (OpenAPI / Swagger UI).
3. **Duomenų modelio schemą:** Neo4j mazgų/ryšių schema ir paaiškinimai, kam Redis ir ClickHouse.
4. **Iki 10 min. prezentaciją**: architektūra, DB modelis, API, 3–4 min. demo, išvados.
5. **Testinius duomenis**, kurie parodo pagrindinius procesus.
6. **Demonstraciją**, kur matyti Neo4j atsekamumas, Redis cache ir ClickHouse analitika.

Siūloma prezentacijos struktūra:

1. Problema ir produkto tikslas (1 min).
2. Architektūra ir komponentų komunikacija (1,5 min).
3. Neo4j grafas, Redis ir ClickHouse paskirtys (1,5 min).
4. API ir autentifikacijos/tenant izoliacijos esmė (1 min).
5. Demo (3–4 min).
6. Svarbiausi techniniai sprendimai ir ribos (~1 min).

---

## 21. Galutinė Codex priėmimo instrukcija

Codex turi kurti **veikiančią aplikaciją**, o ne tik gražų aprašymą. Kiekviename etape:

- įgyvendinti realias funkcijas backend ir frontend;
- pridėti DB migracijas / indeksus;
- pridėti automatinius testus bent svarbiausioms verslo taisyklėms;
- leisti paleisti projektą nurodytomis komandomis;
- vykdyti kompiliavimą ir testus, o nesėkmės atveju jas taisyti;
- užfiksuoti, kas padaryta ir ko dar trūksta;
- vykdyti Git commit po stabilaus kontrolinio punkto;
- nepakeisti tikros autorizacijos ir transakcijų „demo“ trumpiniais.

Jeigu funkcionalumo neįmanoma įgyvendinti vienu žingsniu, sukurti mažesnę, bet teisingą versiją ir nuosekliai ją išplėsti pagal etapų planą. **Pirmiausia turi veikti visas vienos įmonės gamybos ir broko atsekamumo scenarijus; po jo – patvirtintos partnerystės ir analitika.**

---

## 22. Techninių sprendimų šaltiniai

Oficiali dokumentacija, kurią naudoti įgyvendinant ir tikrinant suderinamumą:

- Neo4j .NET Driver: https://neo4j.com/docs/dotnet-manual/current/
- Neo4j transakcijos: https://neo4j.com/docs/dotnet-manual/current/transactions/
- Neo4j constraints: https://neo4j.com/docs/cypher-manual/current/constraints/
- Neo4j Community database apribojimai: https://neo4j.com/docs/operations-manual/current/database-administration/
- Redis cache-aside: https://redis.io/docs/latest/develop/use-cases/cache-aside/
- Redis dokumentacija: https://redis.io/docs/latest/
- ClickHouse dokumentacija: https://clickhouse.com/docs/
- ASP.NET Core dokumentacija: https://learn.microsoft.com/aspnet/core/
- OpenAPI Specification: https://spec.openapis.org/oas/latest.html

**Pastaba:** pavyzdinės architektūros, endpoint'ų ir duomenų modelių detalės šiame dokumente yra projektavimo sprendimai, o ne pažodinės oficialių dokumentacijų rekomendacijos.
