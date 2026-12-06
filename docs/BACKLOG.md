# Kas tiksliai dar liko

Prioritetai atnaujinti po 2026-12-06 backend pataisų ir pilnos integracijos. **Patvirtinta spraga** reiškia matomą kodo elgesį; **patikrinimas** reiškia nepatvirtintą scenarijų, o ne jau įrodytą gedimą.

Užbaigta: pilna suite izoliuotose Compose DB, trūkstami analitiniai įvykiai ir payload v1, tikslūs 7 raportų / analitinio dashboard skaičiai, filtrai, recall affected-batch snapshot ir nekintama veiksmų istorija, teisingi completion įvykiai, saugaus release regresija, legacy receipt / recall migracijos suderinamumas. Atkūrimas ir patikrinimo ribos – [TEST_PLAN](TEST_PLAN.md).

## P0 – patvirtinti backend tinkamumą demonstracijai

| Darbas | Vieta / priežastis | Užbaigimo kriterijus |
| --- | --- | --- |
| Pilnas Compose API konteinerio paleidimas | Fresh DB + host API jau PASS; liko tas pats scenarijus konteinerizuotam API | Su naujais volumes ir API image `/health/ready` grąžina 200, Swagger pasiekiamas, galima pereiti priėmimą → gamybą → siuntą → incidentą → raportą |
| Įmonių izoliacijos regresija | Partneriai, link, invites, audit, analytics, notifications | Kitos įmonės UUID, neteisinga rolė ir atšaukta narystė neatskleidžia privačių duomenų; testai tikrina ir atsakymo laukus |
| Analitikos gedimo scenarijus | Delivery ir tikslūs raportai jau PASS; gedimo injekcija dar nepatikrinta | ClickHouse gedimas nestabdo operacinio įrašo; po atkūrimo perduodamas įvykis |

## P1 – žinomos funkcinės ir kontrakto spragos

1. **CSV kontraktas.** `CompletionEndpoints.cs`: tuščio raporto CSV neturi stabilios antraštės; 10 000 eilučių riba eksportui neatskleidžiama. Apibrėžti kolonų schemą, aiškiai pranešti apie ribą arba įgyvendinti pilną eksportą. Patikrinti tuščią rezultatą, kabutes, kablelius ir formulėmis prasidedančius laukus.
2. **Vienodas kiekio formatas.** Pervežimų sąrašas pateikia `quantityMicros`, detail – normalų kiekį. Kai kuriuose projekcijų žemėlapiuose vidiniai `*Micros` laukai lieka null. Aprašyti vieną viešą kontraktą ir pritaikyti jį sąrašams bei detail; API vartotojui neturi reikėti atspėti mastelio.
3. **Kelių rolių reikalavimas.** Narystė turi vieną `role`; `/roles` keičia vieną reikšmę. Įgyvendinti rolių rinkinį su migracija ir testais arba aiškiai suderinti vienos rolės apribojimą projekto specifikacijoje.
4. **Auditas ir OpenAPI.** Papildyti svarbius katalogų / įmonių CRUD veiksmus auditu. Pakeisti laisvus dictionary atsakymus aiškiais response DTO arba schemas aprašančiais metaduomenimis. Swagger turi rodyti teisingus body, atsakymus ir klaidų kodus.

## P1 – partnerių ir kokybės scenarijų patikrinimai

- Trijų įmonių A → B → C grandinė: perspėjimas pasiekia tik susijusias įmones, dubliuojamas incidentas nesukuria dubliuotų pranešimų, iniciatorius negauna svetimo privataus grafo.
- Vėliau patvirtintas TransferLink: šaltinis jau Defective/Blocked. Kode yra tiesioginis pranešimas, bet nėra pilno downstream propagavimo šiame kelyje. Apibrėžti ir patikrinti, ar perspėjimas turi pasiekti jau egzistuojančius gavėjo gavėjus.
- Revoke → naujas request → approve: naudojamas tas pats partnership ID; seni link gali vėl tapti skaitomi. Sutarti, ar tai pageidaujamas sutikimo elgesys; jei ne, versijuoti leidimą. Pridėti regresiją.
- Partnerystės pakartotinių approve/revoke įvykių dubliavimas pataisytas; papildyti pakartojimo regresiją ir įvertinti nereikalingą updatedAt / graphVersion keitimą no-op kelyje.
- Lygiagrečios gamybos / dispatch ir pakartoti confirm patikrinti; papildyti dviejų pervežimų su tuo pačiu likučiu konkurencijos testą.

## P2 – atkuriamas projektas ir eksploatavimas

| Darbas | Priėmimo kriterijus |
| --- | --- |
| Demonstracinių duomenų seed | Viena dokumentuota komanda sukuria bent 3 įmones, narius, BOM grandinę, partijas, siuntas, partnerystes ir kokybės scenarijų; pakartojimas kontroliuojamas; neliečia realių duomenų |
| CI | Build ir kontrakto patikra kiekvienam pakeitimui, integraciniai testai su izoliuotomis DB; jokie slaptažodžiai Git |
| Outbox atsparumas | Patikrintas worker restart po insert prieš Delivered, vieno įvykio dubliavimas su FINAL, dviejų worker lease, CH outage ir recovery |
| Blogi outbox duomenys | Vienas netinkamas metadata neužlaiko viso paketo neribotai; dead-letter ar aiški operatoriaus taisymo / replay procedūra |
| Cache efektyvumas | Admin GET nereikia write lock ir graphVersion didinimo; patikrinti HIT po skaitymo ir MISS po tikro pakeitimo |
| Didesnė apimtis | Išmatuoti trace ribas, nepaginavusius impact priedus ir ataskaitų limitus; dokumentuoti bandymo duomenų dydį bei trukmę |
| Migracijų valdymas | 007 backfill pakartojimas patikrintas; vis dar reikia bendro versijų / pritaikymo istorijos mechanizmo |
| Atsarginės kopijos | Aprašytas ir praktiškai patikrintas Neo4j bei ClickHouse backup/restore; Redis cache galima atkurti iš užklausų |

## Sąmoningai nepadaryta / pasirinktinės plėtros

Pirkimo užsakymai ir dalinis jų priėmimas (FR18–19), refresh token, slaptažodžio atkūrimas, el. pašto tikrinimas, MFA, laiškų siuntimas, siuntų grąžinimai, rezervacijos, kelių dalių TransferLink, link atmetimas / atšaukimas, recall užduočių automatinis vykdymas. Jų būtinumą vertinti pagal sutartą apimtį, o ne automatiškai laikyti kurso blokatoriumi.

Frontend dar reikia sukurti. Minimalus variantas: login, įmonės pasirinkimas, katalogai, priėmimas, gamyba, siuntos, impact grafas, kokybė ir raportai. Verslo taisyklės turi likti backend.

## Kada galima sakyti „backend baigtas“

P0 scenarijai turi patvirtintus rezultatus; privalomiems FR nelieka nepaaiškintų dalinių funkcijų; P1 duomenų teisingumo ir sutikimo klausimai išspręsti; yra atkuriamas demonstracijos rinkinys; OpenAPI atitinka realų kontraktą. Pasirinktines išimtis aiškiai įrašyti, o ne žymėti įgyvendintomis.
