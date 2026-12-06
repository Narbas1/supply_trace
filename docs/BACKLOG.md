# Kas dar liko

Atnaujinta 2026-12-06 po backend 1–7 žingsnių. Pagrindas – tikras kodas ir [TEST_PLAN](TEST_PLAN.md) aprašyta integracija; PASS nereiškia visų galimų apkrovos / gedimų scenarijų aprėpties.

## Užbaigti žingsniai

| Žingsnis | Rezultatas |
| --- | --- |
| 1. Patikrinta bazė | Izoliuotos Compose DB, pilna suite, build ir išsaugoti logai |
| 2. Analitika | Payload v1, trūkstami įvykiai, 7 raportai ir ClickHouse dashboard, tikslūs skaičiai bei filtrai |
| 3. Recall | Paveiktų partijų snapshot, nekintama veiksmų istorija, teisingi įvykiai ir saugus release |
| 4. Partnerystės ir dalijimasis | Consent generation, nuolatinis senų link atšaukimas, naujas aiškus sutikimas, vėlyvi A → B → C perspėjimai, ciklų / dedup / laukų izoliacijos regresija |
| 5. API kontraktas | Kelių rolių narystės su migracija ir seno role formato palaikymu, normalūs kiekiai, filtrai, audit CRUD, Swagger atsakymų modeliai ir ProblemDetails |
| 6. CSV | Stabilios visų raportų antraštės, Unicode / kabučių / eilučių / formulių apsauga, aiškūs eksporto ribos ir nukirpimo headers |
| 7. Saugumas ir transakcijos | Visų ne Owner rolių matrica, kritiniai perėjimai, narystės / kvietimo atšaukimas, privačių laukų patikros, lygiagretūs pervežimai ir gamyba / dispatch / transfer prieš tą patį likutį |

## Likę backend patikimumo ir atkuriamumo darbai

| Darbas | Užbaigimo kriterijus |
| --- | --- |
| Pilnas Compose API konteinerio scenarijus | Fresh DB + host API jau PASS; patikrinti tą patį HTTP scenarijų su konteinerizuotu API |
| Outbox atsparumas | ClickHouse outage/recovery, worker restart po INSERT prieš Delivered, dubliuotas įvykis su FINAL, dviejų worker lease |
| Netinkami outbox duomenys | Vienas netinkamas payload neužlaiko paketo neribotai; dead-letter ar aiški taisymo / replay procedūra |
| Cache atsparumas ir efektyvumas | Gedimų / TTL režimai, invalidacija po kiekvieno svarbaus pakeitimo; write no-op vis dar gali pakelti graphVersion, nors admin GET jau naudoja read transakcijas |
| Demo seed | Viena dokumentuota komanda sukuria 3 įmones, narius, BOM grandinę, partijas, siuntas, partnerystes, kokybės scenarijų ir sintetinius analitinius įvykius; saugus pakartojimas |
| CI | Build, Swagger kontraktas ir visa suite su izoliuotomis DB kiekvienam pakeitimui; rezultatų archyvas |
| Didesnė apimtis | Išmatuoti trace ribas, nepaginavusius impact priedus ir raportų limitus; dokumentuoti bandymo dydį / trukmę |
| Migracijų valdymas | 007 / 008 ir visų migracijų pakartojimas patikrinti; bendras versijų / pritaikymo istorijos mechanizmas dar nesukurtas |
| Backup / restore | Aprašytas ir praktiškai patikrintas Neo4j / ClickHouse atkūrimas; Redis atkuriamas iš užklausų |

## Kiti sistemos komponentai ir apimties ribos

Frontend dar reikia sukurti: paskyra / įmonės pasirinkimas, katalogai, priėmimas, gamyba, siuntos, impact grafas, kokybė, partnerystės ir raportai. Verslo taisyklės lieka backend.

CSV yra sąmoningai ribotas eksportas: iki 10 000 duomenų eilučių, `X-Export-Truncated` aiškiai praneša apie likusius rezultatus. Didesniam rezultatui siaurinti filtrus / laikotarpį; pilnas neribotas streaming eksportas nepridėtas.

Seniems analitiniams įvykiams trūkstama metadata neatkuriama spėjant. Legacy recall istorija turi aiškų dabartinės būsenos baseline. Senų link atšaukimas nereiškia savo priėmimo / siuntos istorijos ištrynimo.

Pasirinktinės plėtros: PO ir daliniai gavimai (FR18–19), refresh token, slaptažodžio atkūrimas, email tikrinimas, MFA, laiškai / SMS, siuntų grąžinimai, rezervacijos, daliniai TransferLink, link reject/cancel ir automatiškai vykdomos recall užduotys. Domain/Application atskyrimas lieka architektūros refaktoringas. Jų nelaikyti bazinės kurso versijos blokatoriais be atskiro susitarimo.
