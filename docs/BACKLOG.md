# Kas tiksliai dar liko

Prioritetai paremti 2026-12-06 kodo auditu. **Patvirtinta spraga** reiškia matomą kodo elgesį; **patikrinimas** reiškia nepatvirtintą scenarijų, o ne jau įrodytą gedimą. Dabar prašyta dokumentuoti, todėl čia išvardyti pakeitimai nebuvo įgyvendinti.

## P0 – patvirtinti backend tinkamumą demonstracijai

| Darbas | Vieta / priežastis | Užbaigimo kriterijus |
| --- | --- | --- |
| Visa dabartinė integracija | `Tests/auth_integration_checks.py`, įskaitant `completion_checks.py`; paskutinis bandymas neturi rezultato | Izoliuotoje DB sėkmingas pilnas paleidimas su Redis ir `TEST_EXPECT_CLICKHOUSE=1`; išsaugota data, komanda ir rezultatas |
| Švarus Compose paleidimas | `docker-compose.yml`, API startup ir schema | Su naujais volumes `/health/ready` grąžina 200, Swagger pasiekiamas, galima pereiti priėmimą → gamybą → siuntą → incidentą → raportą |
| Įmonių izoliacijos regresija | Partneriai, link, invites, audit, analytics, notifications | Kitos įmonės UUID, neteisinga rolė ir atšaukta narystė neatskleidžia privačių duomenų; testai tikrina ir atsakymo laukus |
| Analitikos bazinis veikimas | `AnalyticsWorker.cs`, `AnalyticsClient.cs`, SQL | Įvykis patenka iš Pending į Delivered ir matomas tinkamos įmonės raporte; ClickHouse gedimas nestabdo operacinio įrašo |

## P1 – žinomos funkcinės ir kontrakto spragos

1. **Analitikos įvykių pilnumas.** Nėra `company_registered`, `warehouse_created`, `product_created`, `impact_analysis_requested` gamintojų; pastarojo ieško quality report. Partnerystės įvykis vadinamas `partnership_approve`, o ne specifikacijos `partner_request_approved`. Suvienodinti vardus ir aprašyti versijuotą payload. Priėmimo metadata yra masyvas, kitų įvykių – objektas; produktų / tiekėjų filtrai ne visur turi reikiamus laukus. Baigta, kai kiekvienai ataskaitai yra žinomų duomenų testas su tiksliais laukiamais skaičiais ir įmonių atskyrimu.
2. **Recall atsakymas ir istorija.** `WorkflowStore.Completion.cs`: AFFECTS ryšiai saugomi, bet detail negrąžina affected batch sąrašo. Veiksmo statuso pakeitimas į Pending ar Cancelled taip pat sukuria `recall_action_completed`. Grąžinti paveiktas partijas, įvykius atskirti pagal faktinį perėjimą ir saugoti pakeitimų istoriją. Testas turi patvirtinti, kad Pending nėra užbaigimas ir neištrinamos ankstesnės pastabos.
3. **CSV kontraktas.** `CompletionEndpoints.cs`: tuščio raporto CSV neturi stabilios antraštės; 10 000 eilučių riba eksportui neatskleidžiama. Apibrėžti kolonų schemą, aiškiai pranešti apie ribą arba įgyvendinti pilną eksportą. Patikrinti tuščią rezultatą, kabutes, kablelius ir formulėmis prasidedančius laukus.
4. **Vienodas kiekio formatas.** Pervežimų sąrašas pateikia `quantityMicros`, detail – normalų kiekį. Kai kuriuose projekcijų žemėlapiuose vidiniai `*Micros` laukai lieka null. Aprašyti vieną viešą kontraktą ir pritaikyti jį sąrašams bei detail; API vartotojui neturi reikėti atspėti mastelio.
5. **Analitinis dashboard.** Dabartinis `/dashboard` yra Neo4j operacinė agregacija. Jei laikomasi FR46, sujungti ClickHouse rodiklius per aiškų API kontraktą; atskirti operacinius ir vėluojančius analitinius skaičius.
6. **Kelių rolių reikalavimas.** Narystė turi vieną `role`; `/roles` keičia vieną reikšmę. Įgyvendinti rolių rinkinį su migracija ir testais arba aiškiai suderinti vienos rolės apribojimą projekto specifikacijoje.
7. **Auditas ir OpenAPI.** Papildyti svarbius katalogų / įmonių CRUD veiksmus auditu. Pakeisti laisvus dictionary atsakymus aiškiais response DTO arba schemas aprašančiais metaduomenimis. Swagger turi rodyti teisingus body, atsakymus ir klaidų kodus.

## P1 – partnerių ir kokybės scenarijų patikrinimai

- Trijų įmonių A → B → C grandinė: perspėjimas pasiekia tik susijusias įmones, dubliuojamas incidentas nesukuria dubliuotų pranešimų, iniciatorius negauna svetimo privataus grafo.
- Vėliau patvirtintas TransferLink: šaltinis jau Defective/Blocked. Kode yra tiesioginis pranešimas, bet nėra pilno downstream propagavimo šiame kelyje. Apibrėžti ir patikrinti, ar perspėjimas turi pasiekti jau egzistuojančius gavėjo gavėjus.
- Revoke → naujas request → approve: naudojamas tas pats partnership ID; seni link gali vėl tapti skaitomi. Sutarti, ar tai pageidaujamas sutikimo elgesys; jei ne, versijuoti leidimą. Pridėti regresiją.
- Pakartotas partnerystės approve/revoke dabar gali sukurti pakartotinius audit/outbox įrašus. Tikras no-op neturi dirbtinai didinti veiksmų skaičiaus.
- Patikrinti unblock, kai yra atviras upstream incidentas arba neišspręstas recall; vien uždaryti incidentą nepakanka automatiškai atlaisvinti atsargų.
- Patikrinti dvi lygiagrečias gamybos / dispatch / transfer operacijas su tuo pačiu likučiu ir pakartotą confirm. Rezultatas turi išlaikyti neneigiamus likučius ir vienkartinį ledger efektą.

## P2 – atkuriamas projektas ir eksploatavimas

| Darbas | Priėmimo kriterijus |
| --- | --- |
| Demonstracinių duomenų seed | Viena dokumentuota komanda sukuria bent 3 įmones, narius, BOM grandinę, partijas, siuntas, partnerystes ir kokybės scenarijų; pakartojimas kontroliuojamas; neliečia realių duomenų |
| CI | Build ir kontrakto patikra kiekvienam pakeitimui, integraciniai testai su izoliuotomis DB; jokie slaptažodžiai Git |
| Outbox atsparumas | Patikrintas worker restart po insert prieš Delivered, vieno įvykio dubliavimas su FINAL, dviejų worker lease, CH outage ir recovery |
| Blogi outbox duomenys | Vienas netinkamas metadata neužlaiko viso paketo neribotai; dead-letter ar aiški operatoriaus taisymo / replay procedūra |
| Cache efektyvumas | Admin GET nereikia write lock ir graphVersion didinimo; patikrinti HIT po skaitymo ir MISS po tikro pakeitimo |
| Didesnė apimtis | Išmatuoti trace ribas, nepaginavusius impact priedus ir ataskaitų limitus; dokumentuoti bandymo duomenų dydį bei trukmę |
| Migracijų valdymas | Dabartiniai idempotentiniai failai tinka indeksams; duomenų transformacijoms reikia versijų / pritaikymo istorijos ir testų |
| Atsarginės kopijos | Aprašytas ir praktiškai patikrintas Neo4j bei ClickHouse backup/restore; Redis cache galima atkurti iš užklausų |

## Sąmoningai nepadaryta / pasirinktinės plėtros

Pirkimo užsakymai ir dalinis jų priėmimas (FR18–19), refresh token, slaptažodžio atkūrimas, el. pašto tikrinimas, MFA, laiškų siuntimas, siuntų grąžinimai, rezervacijos, kelių dalių TransferLink, link atmetimas / atšaukimas, recall užduočių automatinis vykdymas. Jų būtinumą vertinti pagal sutartą apimtį, o ne automatiškai laikyti kurso blokatoriumi.

Frontend dar reikia sukurti. Minimalus variantas: login, įmonės pasirinkimas, katalogai, priėmimas, gamyba, siuntos, impact grafas, kokybė ir raportai. Verslo taisyklės turi likti backend.

## Kada galima sakyti „backend baigtas“

P0 scenarijai turi patvirtintus rezultatus; privalomiems FR nelieka nepaaiškintų dalinių funkcijų; P1 duomenų teisingumo ir sutikimo klausimai išspręsti; yra atkuriamas demonstracijos rinkinys; OpenAPI atitinka realų kontraktą. Pasirinktines išimtis aiškiai įrašyti, o ne žymėti įgyvendintomis.
