# SupplyTrace pristatymo diagramos

Paruošta 2026-12-07 pagal repo kodą, [architektūrą](../ARCHITECTURE.md) ir [duomenų modelį](../DATA_MODEL.md). Vienodas dizainas, lietuviški paaiškinimai ir 16:9 formatas.

**[Atsisiųsti visą rinkinį ZIP](SupplyTrace_diagramos.zip)** · **[Peržiūrėti visas 7 diagramas PDF](SupplyTrace_diagramos.pdf)**

## Diagramos ir ką apie jas pasakyti

| Nr. | Tema | PNG skaidrėms | Vektorinis SVG | Redaguojamas Mermaid |
| --- | --- | --- | --- | --- |
| 1 | Architektūra | [PNG](png/01-architektura.png) | [SVG](svg/01-architektura.svg) | [Šaltinis](sources/01-architektura.mmd) |
| 2 | Neo4j mazgai ir ryšiai | [PNG](png/02-neo4j-modelis.png) | [SVG](svg/02-neo4j-modelis.svg) | [Šaltinis](sources/02-neo4j-modelis.mmd) |
| 3 | Verslo scenarijus | [PNG](png/03-verslo-procesas.png) | [SVG](svg/03-verslo-procesas.svg) | [Šaltinis](sources/03-verslo-procesas.mmd) |
| 4 | Partijų atsekamumas | [PNG](png/04-partiju-atsekamumas.png) | [SVG](svg/04-partiju-atsekamumas.svg) | [Šaltinis](sources/04-partiju-atsekamumas.mmd) |
| 5 | Redis cache | [PNG](png/05-redis-cache.png) | [SVG](svg/05-redis-cache.svg) | [Šaltinis](sources/05-redis-cache.mmd) |
| 6 | Outbox ir analitika | [PNG](png/06-outbox-analitika.png) | [SVG](svg/06-outbox-analitika.svg) | [Šaltinis](sources/06-outbox-analitika.mmd) |
| 7 | Įmonių izoliacija | [PNG](png/07-imoniu-izoliacija.png) | [SVG](svg/07-imoniu-izoliacija.svg) | [Šaltinis](sources/07-imoniu-izoliacija.mmd) |

1. **Architektūra.** „Sistema turi React klientą ir ASP.NET Core serverį. Neo4j saugo operacinius duomenis bei kilmės grafą, Redis spartina brangias užklausas, ClickHouse naudojamas analitikai. Worker veikia backend viduje.“
2. **Modelis.** „Pagrindinis vienetas – partija. Ji susiejama su produktu, gavimo eilute, likučiais ir gamybos kilme. Gamybos užsakymas žino, ką sunaudojo ir ką pagamino.“ Schema yra sąmoningai supaprastinta; tai ne visas DB mazgų katalogas.
3. **Procesas.** „Parodome visą kelią: priėmimas, gamyba ir siunta. Atsiradus brokui sistema nustato poveikį ir padeda valdyti atšaukimą.“ Incidentas, blokavimas, recall užduotis ir atsargų atlaisvinimas yra atskiri veiksmai.
4. **Atsekamumas.** „Vienas brokuotas komponentas gali paveikti kelias gaminių ir gavėjų šakas. Grafas leidžia jas rasti.“ Partijų kodai šiame paveiksle iliustraciniai, ne realių DB įrašų eksportas. Rodyklės čia žymi proceso / poveikio kryptį; DB `DERIVED_FROM` saugomas priešinga kryptimi.
5. **Cache.** „Pirmiausia patikrinama narystė, tuomet ieškoma įmonės ir grafo versiją atitinkančio rezultato Redis. Neradus arba Redis neveikiant skaičiuojama iš Neo4j.“ Numatyta TTL reikšmė 60 s, o pakeitimai invaliduoja per rakto graphVersion.
6. **Outbox.** „Verslo duomenys ir įvykis įrašomi vienoje Neo4j transakcijoje. Worker įvykį perduoda į ClickHouse. Laikinos klaidos kartojamos, netinkami įvykiai izoliuojami.“ Perdavimas at-least-once; negalima teigti, kad tarp dviejų DB yra bendra exactly-once transakcija.
7. **Privatumas.** „Partnerystė nesuteikia bendros prieigos prie kitos įmonės duomenų. Dalijamasi tik konkrečiu perdavimu, gavėjui jį patvirtinus. Atšaukus sutikimą senas ryšys nebepasiekiamas.“ Partneris, gavęs kokybės perspėjimą, pats sprendžia dėl savo atsargų blokavimo.

Trumpam pristatymui rekomenduojama seka **1 → 3 → 4 → 5 → 6 → 7**; antrą diagramą galima laikyti išsamesniam klausimui apie duomenų modelį.

## Naudojimas ir redagavimas

- PNG yra **3840 × 2160**; įterpkite kaip paveikslą į tuščią 16:9 PowerPoint / Google Slides skaidrę, proporcijų nekeiskite.
- SVG yra vektorinis 1920 × 1080: tinka didinimui ir vektoriniams redaktoriams. Tekstas eksportuojamas kaip glifai, todėl paprasčiausia jo turinį keisti generatoriuje.
- PDF turi 7 to paties 16:9 santykio puslapius ir tinka peržiūrai arba tiesioginiam demonstravimui.
- `sources/*.mmd` aprašo logiką Mermaid formatu. Juos galima keisti Mermaid palaikančiame redaktoriuje; automatinis jo išdėstymas skirsis nuo paruoštų skaidrių.
- Tikslus PNG / SVG / PDF išdėstymas, tekstai ir spalvos aprašyti [generate_diagrams.py](generate_diagrams.py). Reikia Python 3 ir `pycairo`, naudotas DejaVu Sans šriftas.

```bash
python3 docs/presentation/generate_diagrams.py
```

Generatorius nenaudoja tinklo ar DB. Perkuria PNG, SVG, bendrą PDF ir ZIP; šaltinius bei šią instrukciją įtraukia į archyvą. Paveikslai yra sistemos paaiškinimas, o ne testų rezultatų, apkrovos matavimų ar viešo deployment įrodymas.
