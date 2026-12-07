# SupplyTrace frontend

React + TypeScript + Vite. Lietuviška sąsaja su tikru JWT API, kelių įmonių kontekstu ir rolėmis. Įgyvendinti backend palaikomos universiteto versijos ekranai; pasirinktinių backend neturinčių funkcijų ekranai nekuriami.

## Ekranai

| Sritis | Galimybės |
| --- | --- |
| Paskyra | Registracija, login, logout, sesijos atkūrimas ir pasibaigusios sesijos apdorojimas |
| Įmonės | Sukūrimas, pasirinkimas, kontaktų redagavimas, partneriui perduodamas įmonės ID |
| Katalogai | Produktai, sandėliai, tiekėjai / klientai; kūrimas, peržiūra, redagavimas, archyvavimas, paieška |
| Atsargos | Gavimai su eilutėmis ir patvirtinimu, partijos, likučiai, judėjimų istorija, pervežimai |
| Gamyba | Nekintamos BOM versijos, gamybos užsakymai, poreikio pagal BOM rodymas, konkrečių partijų sunaudojimas, užbaigimas ir atšaukimas |
| Siuntos | Partijų eilutės, gavėjas, išsiuntimas, pristatymas ir juodraščio atšaukimas |
| Atsekamumas | Upstream / downstream SVG grafas, gylio ir mazgų ribos, nepilno rezultato įspėjimas, paveiktos partijos, likučiai, siuntos / gavėjai ir blokavimas |
| Kokybė | Incidentai ir uždarymas, recall momentinė kopija, užduotys, jų būsenos / istorija, išsprendimas ir atblokavimas po patikros |
| Partneriai | Prašymas, approve / reject / revoke, siuntos ir partnerio priėmimo eilutės susiejimas, gavėjo sutikimas, ryšio peržiūra |
| Komanda | Kvietimų kodai, kvietimo priėmimas ir be įmonės, kelių rolių deriniai, nario pašalinimas |
| Pranešimai / auditas | Visi vartotojo pranešimai, perskaitymo žymėjimas, įmonės veiksmų žurnalas |
| Analitika | ClickHouse dashboard ir 7 raportai, UTC intervalas, diena / savaitė / mėnuo, produkto / tiekėjo / įvykio filtrai, diagramos, lentelės ir CSV |
| Įvykių perdavimas | Būsenų skaičiai, DeadLetter sąrašas ir administratoriaus taisymas / replay |

Sąrašai turi serverio puslapiavimą; filtrai pateikti ten, kur juos palaiko konkretus endpointas. Pasirinkimo laukai leidžia ieškoti ir pereiti tarp puslapių. Produktų, sandėlių ir partijų nuorodos rodo jų pavadinimus / kodus; originalus ID matomas užvedus pelę arba dokumento detalėse. Partnerio įmonės / priėmimo eilutės ir bendrinamo ryšio ID apsikeičiami tarp įmonių, nes backend sąmoningai neturi viešos svetimų duomenų paieškos.

## Paleidimas

Reikia Node.js 20.19+ arba 22.12+ ir veikiančio backend.

```bash
cd frontend
npm ci
npm run dev
```

Atidaryti **http://localhost:5173**. Vite persiunčia `/api` ir `/swagger` į `http://127.0.0.1:5000`. Backend paleidimas – [SETUP](../docs/SETUP.md).

Su demo backend iš repo šaknies:

```bash
python3 scripts/demo.py
API_PROXY_TARGET=http://127.0.0.1:8500 npm run dev --prefix frontend
```

Demo paskyros yra Git ignoruojamame `.local/demo/accounts.json`; failo neviešinti. Galima registruotis ir kurti savo įmonę. `API_PROXY_TARGET` pakeitus reikia perkrauti Vite. PowerShell: `$env:API_PROXY_TARGET="http://127.0.0.1:8500"`, tada `npm run dev --prefix frontend`.

Pasirinktinai `.env.local` nustatyti `VITE_API_BASE_URL=http://localhost:5000` tiesioginiam kreipimuisi be proxy. Tai serverio origin be `/api/v1`; backend turi leisti frontend origin per CORS. Visi `VITE_*` nustatymai yra vieši: slaptažodžių ir JWT pasirašymo rakto ten nedėti.

## Patikrinimai

```bash
npm run build --prefix frontend
npm test --prefix frontend
npm run format:check --prefix frontend
```

12 Vitest / Testing Library testų: API / transporto klaidos, Bearer ir logout, login, pasibaigusi sesija, įmonių perjungimas ir Viewer, SKU konflikto forma, tikri dešimtainiai kelių eilučių kiekiai, kelių rolių rinkinys, veiksmų būsenų ribojimas ir CSV blob / truncation. Ši suite naudoja simuliuotus HTTP atsakymus.

Realaus backend naršyklės scenarijai:

```bash
cd frontend
npx playwright install chromium
API_PROXY_TARGET=http://127.0.0.1:8500 npm run test:e2e
```

Playwright paleidžia frontend 5173 prievadu. Reikia veikiančio backend ir DB. Jei frontend jau paleistas, naudojamas tas serveris; jo proxy turi atitikti pasirinktą backend. Testai KURIA ir PALIEKA atskirus testinius įrašus, todėl naudoti demo / testinę DB.

- `workspace.spec.ts`: registracija, įmonė, produktų CRUD / archyvas, sandėlis, perkrovimas, 390 px vaizdas ir logout.
- `operations.spec.ts`: gavimas → BOM → gamyba → pervežimas → siunta → incidentas → poveikio grafas / blokavimas → recall užduoties istorija → išsprendimas / release → ClickHouse / CSV ir administraciniai ekranai.
- `sharing.spec.ts`: antras vartotojas, kvietimo priėmimas, Viewer ir kelių rolių keitimas, A ↔ B partnerystė, siuntos / gavimo ryšys, gavėjo patvirtinimas, perspėjimas / perskaitymas, revoke ir nario pašalinimas.

Ekrano vaizdai bei failure traces – `frontend/test-results/` (Git ignoruojamas). `.github/workflows/frontend.yml` atlieka build, unit / component testus, format check ir atskirame darbe realaus backend naršyklės scenarijus su dedikuota demo aplinka. GitHub-hosted rezultatas patvirtinamas tik po push / PR; vietiniai rezultatai – [TEST_PLAN](../docs/TEST_PLAN.md).

## Svarbios elgesio ribos

- JWT saugomas `sessionStorage` (naršyklės tab); slaptažodis nesaugomas. Perkrovus tikrinamas `/auth/me`; 401 išvalo sesiją. Įmonės pasirinkimas saugomas tam pačiam vartotojui tame tab.
- Tikroji autorizacija vykdoma backend. Viewer nemato rašymo mygtukų; specializuotos rolės mato savo operacijas. Nariai / kvietimai / auditas ir outbox valdymas skirti Owner/Admin.
- Juodraštis nerezervuoja atsargų. Patvirtinimą gali atmesti backend, jei pasikeitė likučiai ar kokybės būsena. Klaida parodoma išsaugant formos įvestį.
- Recall užduoties pavadinimas pats nevykdo blokavimo, utilizavimo ar pranešimo siuntimo. Faktinius atsargų veiksmus atlikti per atitinkamus ekranus.
- Grafe vizualizuojama iki 100 partijų; užklausos ribos iki 1000. Likęs gautas rezultatas pateikiamas lentelėse. `truncated` aiškiai žymi nepilną serverio analizę; jos blokavimas draudžiamas.
- Analitika asinchroninė; CSV ribojamas 10 000 eilučių ir praneša apie nukirpimą. Skirtingų produktų / vienetų atsargos nėra sumuojamos į klaidinantį bendrą rodiklį.
- Refresh token, reset password, PO, daliniai TransferLink ir kitos backend neturinčios pasirinktinės plėtros neįtrauktos.
- `npm run build` sukuria `dist/`. Production hosting dar neparuoštas: reikės statinių failų pateikimo ir `/api` reverse proxy arba build metu nurodyto `VITE_API_BASE_URL`. `npm run preview` skirtas build peržiūrai.
- Google Fonts naudojami tik šriftams; jiems nepasiekiant veikia sisteminiai šriftai.
