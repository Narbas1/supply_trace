# Siūlomas demonstracijos scenarijus

Atkuriamas demo jau patikrintas: paleisti Docker Desktop ir `python scripts/demo.py`. Swagger `http://127.0.0.1:8500/swagger`, naudotojai `.local/demo/accounts.json`, realūs scenarijaus UUID ir santrauka `.local/demo/seed-manifest.json`. Pakartojimas neprideda duomenų; sustabdymas `python scripts/demo.py --stop`. Išsamiau [SETUP](SETUP.md).

Paruoštame scenarijuje ChipFactory → TechLT → ComputerPro turi suderintas partnerystes / link, gamybą ir siuntas. TechLT lieka 60 blokuotų PC (40 + 20 per du sandėlius), ComputerPro gavo 40 PC ir perspėjimą; partnerio stock automatiškai neblokuojamas. Parodyti A defektą, B recall / Pending užduotį ir kiekvieno vartotojo ribotą matomumą. 3000 istorinių įvykių analitikai rodoma su `includeSynthetic=true`; be šio filtro matomos tik realios operacijos.

Toliau – pasirinktinis rankinis planas naujai tuščiai įmonei. Jis nėra automatinio testo protokolas; patikrinimo rezultatai – [TEST_PLAN](TEST_PLAN.md).

1. Atidaryti Swagger, užregistruoti vartotoją, prisijungti ir įvesti Bearer token. Sukurti įmonę A; kūrėjas gauna Owner.
2. Sukurti du sandėlius, Supplier/Both tiekėją, Customer/Both gavėją ir tris produktus: žaliavą, komponentą, gatavą gaminį. Visų kiekiai ir BOM turi naudoti suderinamus vienetus.
3. Sukurti ir patvirtinti priėmimą su pakankamu žaliavos kiekiu. Parodyti partiją, available likutį ir vieną ledger efektą. Pakartoti confirm: likutis neturi padidėti antrą kartą.
4. Sukurti komponento BOM iš žaliavos ir gaminio BOM iš komponento. Užbaigti abi gamybas, nurodant konkrečias partijas ir sandėlius. Parodyti dviejų lygių DERIVED_FROM kilmę.
5. Patvirtinti dalies tos pačios partijos pervežimą į antrą sandėlį. Bendras kiekis nepasikeičia; sandėlių likučiai ir ledger pasikeičia.
6. Sukurti siuntą, dispatch ir deliver. Parodyti, kad deliver nenurašo kiekio dar kartą.
7. Dukart paleisti impact ir dashboard: MISS → HIT, parodyti `X-Cache`. Atlikti operacinį pakeitimą ir vėl tikėtis MISS. Patikrinti upstream.
8. Įvesties partijai sukurti incidentą. Parodyti paveiktus gaminius, likučius, siuntas ir gavėjus. Atlikti block-impact ir patikrinti, kad blokuoto kiekio negalima sunaudoti / išsiųsti.
9. Sukurti recall, pridėti veiksmų užduotis, keisti būsenas; su Pending resolve turi būti atmestas. Užbaigti užduotis ir bylą, uždaryti incidentą, tik tada atskirai bandyti unblock. Užduoties tipas nėra automatiškai vykdoma atsargų operacija.
10. Su antru vartotoju sukurti įmonę B, abipusiai patvirtinti partnerystę, B priimti A siuntos prekes. Eilučių UUID apsikeičiami rankiniu būdu; gavėjo kiekis, vienetas ir sourceBatchCode turi sutapti. A pasiūlo TransferLink, B patvirtina. Parodyti ribotą link atsakymą ir privačių B duomenų nepasiekiamumą A.
11. Nauju incidentu patikrinti partnerio perspėjimą. Pilnai grandinei pridėti įmonę C ir B → C siuntimą / priėmimą. Partneris gauna įspėjimą, jo likučiai automatiškai neužblokuojami.
12. Palaukti outbox pristatymo; parodyti įmonės laikotarpio ClickHouse raportą ir CSV. Raportų skaičiai turi sutapti su sukurtomis operacijomis. Parodyti atskirą audito įrašų sąrašą.

Kiekvieno žingsnio grąžintus UUID išsisaugoti: company, warehouse, product, receiptLine, batch, BOM, production, shipmentLine, partnership, link, incident, recall. Specifikacijos pavyzdinių ID nenaudoti kaip realių DB įrašų. Tikri endpointai yra [API kataloge](API.md).
