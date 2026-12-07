# SupplyTrace – 7–8 minučių pristatymo tekstas

10 skaidrių. Siūlomas laikas – **7 min. 30 sek.**, be klausimų. Tai orientyras: prieš pristatymą vieną kartą parepetuokite su laikmačiu.

Dviejų asmenų komandoje: 1–5 skaidres pristato pirmas narys (3 min. 30 sek.), 6–10 – antras narys (4 min.). Vardus pasakykite žodžiu pirmoje skaidrėje.

## 1. SupplyTrace · 20 sek. · 0:00–0:20

Pristatome SupplyTrace – kelių įmonių tiekimo grandinės atsekamumo sistemą. Ji skirta žaliavų ir komponentų gavimui, gamybai ir siuntoms valdyti. Pagrindinė idėja: aptikus brokuotą partiją greitai nustatyti, kur ji panaudota ir kuriuos gavėjus reikia informuoti. Projektą rengėme dviejų asmenų komandoje.

## 2. Kokią problemą sprendžiame? · 35 sek. · 0:20–0:55

Gamyboje vienas komponentas gali patekti į kelis gaminius, o šie – į skirtingus sandėlius ir siuntas. Aptikus broką neužtenka žinoti pradinės partijos kodą. Reikia atsakyti į tris klausimus: kuri įvestis brokuota, kuriuose gaminiuose ji panaudota ir kas tuos gaminius gavo. SupplyTrace susieja operacinius dokumentus ir partijų kilmę, todėl atšaukimo sprendimą galima pagrįsti konkrečiais ryšiais. Poveikis vertinamas konservatyviai visai susijusiai partijai.

## 3. Sistemos architektūra · 50 sek. · 0:55–1:45

Sistema turi du programinius komponentus. React ir TypeScript klientas per JSON API bendrauja su ASP.NET Core serveriu. Serveris tikrina JWT sesiją, narystę pasirinktoje įmonėje ir roles. Trys duomenų bazės turi atskiras paskirtis. Neo4j yra pirminė operacinė saugykla ir partijų kilmės grafas. Redis saugo brangių užklausų rezultatus. ClickHouse kaupia analitinius įvykius ir leidžia rengti laikotarpio ataskaitas. Analitikos worker veikia backend viduje, todėl tai nėra trečias atskiras programos komponentas.

## 4. Nuo gavimo iki atšaukimo · 45 sek. · 1:45–2:30

Pagrindinis scenarijus prasideda prekių gavimu. Patvirtinus gavimą atsiranda konkrečios partijos ir likučiai sandėlyje. Gamybos užsakymas remiasi BOM versija ir sunaudoja aiškiai pasirinktas įvesties partijas. Produkcijos partija išsiunčiama gavėjui. Vėliau užregistravus incidentą atliekama poveikio analizė, galima užblokuoti atsargas ir pradėti atšaukimo bylą. Incidentas, blokavimas ir atšaukimo užduotys yra atskiri veiksmai. Tai leidžia išlaikyti aiškią atsakomybę ir veiksmų istoriją.

## 5. Partijų kilmė ir poveikis · 60 sek. · 2:30–3:30

Čia iliustracinė situacija: žaliavos partija RAW-001 panaudota dviejose komponentų partijose, iš kurių pagaminti du gaminiai ir išsiųstos dvi siuntos. Radę broką pradinėje partijoje galime eiti grafu į priekį ir surasti abu galimai paveiktus gaminius bei gavėjus. Atvirkštinė analizė leidžia nuo gaminio grįžti iki įvesčių. Tai pagrindinė priežastis rinktis Neo4j: ryšiai yra svarbi paties modelio dalis. Paveiksle rodyklės eina proceso kryptimi, tačiau bazėje DERIVED_FROM saugomas nuo pagamintos partijos į sunaudotą. Tai potencialus visos partijos poveikis, o ne išmatuota tiksli brokuotų vienetų dalis.

## 6. Redis ir užklausų spartinimas · 40 sek. · 3:30–4:10

Poveikio grafą skaičiuoti pakartotinai gali būti brangu, todėl taikome cache-aside strategiją. Pirmiausia patikrinama narystė ir paruošiamas raktas su įmonės ID, grafo versija ir parametrais. Jei Redis rezultatas galioja, grąžinamas HIT. Jei jo nėra, skaičiuojama iš Neo4j ir rezultatas išsaugomas su TTL. Numatyta reikšmė – šešiasdešimt sekundžių. Operacinis pakeitimas padidina graphVersion, todėl senas raktas nebeskaitomas. Redis sutrikus užklausa vis tiek apskaičiuojama iš Neo4j.

## 7. Outbox ir ClickHouse analitika · 50 sek. · 4:10–5:00

Operacinis pakeitimas ir jam skirtas outbox įvykis įrašomi vienoje Neo4j transakcijoje. Worker paima įvykius, perduoda juos į ClickHouse ir tik po sėkmingo siuntimo pažymi pristatymą. ClickHouse sutrikus verslo operacija išlieka, o pristatymas vėliau kartojamas. Netinkamo formato įvykiai izoliuojami DeadLetter, kad nestabdytų kitų. Perdavimas yra at-least-once, todėl galimas pakartojimas: jį valdome stabiliu įvykio ID ir FINAL analitinėse užklausose. Naudotojas gali rinktis laikotarpį, produktą ir tiekėją, peržiūrėti rodiklius arba parsisiųsti CSV.

## 8. Saugus dalijimasis tarp įmonių · 45 sek. · 5:00–5:45

Naudotojas gali priklausyti kelioms įmonėms, tačiau visos privačios užklausos tikrinamos pasirinktos įmonės kontekste. Bendradarbiavimui pirmiausia patvirtinama partnerystė, o tada konkretus siuntos ir priėmimo eilučių ryšys. Gavėjas turi jį patvirtinti. Partneris negauna bendros prieigos prie mūsų katalogų ar privataus kilmės grafo. Kokybės perspėjimas gali būti perduodamas susijusiai įmonei, tačiau ji pati sprendžia dėl savo atsargų blokavimo. Atšaukus partnerystę senas ryšys nebeatgaivinamas vien nauju partnerystės patvirtinimu.

## 9. Veikianti sistema · 50 sek. · 5:45–6:35

Sąsaja apima paskyrą ir įmonių pasirinkimą, produktus bei sandėlius, prekių gavimą, likučius, gamybą, siuntas, atsekamumą ir kokybę. Taip pat yra komandos, partnerių ir analitikos ekranai. Paveiksle – tikra veikianti sąsaja su testinės įmonės duomenimis. Svarbu, kad tai nėra statiniai maketai: formos kreipiasi į backend, o būsenų perėjimus ir atsargų teisingumą tikrina serveris. Sąsaja pritaikyta ir mažam ekranui. Jei lieka laiko, po skaidrių galime parodyti trumpą partijos poveikio analizę pačioje sistemoje.

## 10. Rezultatas ir patikrinimas · 55 sek. · 6:35–7:30

Pagrindinė universiteto projekto apimtis įgyvendinta. Frontend turi dvylika komponentų ir transporto testų; trys realios Chromium naršyklės scenarijai tikrina katalogus, pilną operacinę grandinę bei dviejų įmonių bendradarbiavimą. Backend tikrintas su tikromis Neo4j, Redis ir ClickHouse bazėmis, įskaitant atsargų konkurenciją ir gedimų atkūrimą. Tai vietinių testų rezultatai, ne visų galimų apkrovų garantija. Mūsų pagrindinis rezultatas – galime nuo brokuotos partijos pereiti iki paveiktų gaminių, likučių ir gavėjų bei užregistruoti valdymo veiksmus. Viešas hosting ir automatizuotos atsarginės kopijos liktų tolesni darbai. Ačiū – laukiame klausimų.

## Praktiniai patarimai

- Diagramose pateiktas atsekamumo pavyzdys yra iliustracija; UI ekrano vaizdas yra tikras, su testiniais duomenimis.
- Rezultatų teiginiai paremti repo TEST_PLAN; GitHub-hosted CI rezultato ir production apkrovos garantijų nepristatykite kaip patvirtintų.
- Jei privaloma gyva demonstracija į tas pačias 8 minutes, jai skirkite iki 40 sekundžių sutrumpinę 9–10 skaidrių kalbėjimą. Pasiruoškite partiją iš anksto.
- PDF neturi kalbėtojo pastabų. Jos yra šiame faile ir PowerPoint Notes dalyje.
