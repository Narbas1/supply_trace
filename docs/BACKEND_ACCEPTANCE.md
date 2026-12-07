# Backend priėmimas

**2026-12-06: sutarta universiteto backend apimtis įgyvendinta (1–9 žingsniai).** Tai 2026-12-06 backend priėmimas. 2026-12-07 pridėtas ir patikrintas pagrindinę backend apimtį dengiantis frontend; jo aprėptis ir ribos – [frontend README](../frontend/README.md). Galutinis pristatymas lieka atskiras darbas. Pasirinktiniai FR18–19 nėra bazinės versijos sąlyga.

| Kriterijus | Patikrinimas |
| --- | --- |
| Saugumas / multi-tenant | Visų rolių matrica, kelių rolių sąjunga, owner apsauga, sesijos / narystės / kvietimai, svetimi UUID ir response laukai |
| Atsargų teisingumas | Priėmimas, BOM, gamyba, dispatch, pervežimas, konkurencija, rollback, idempotentiniai pakartojimai ir ledger |
| Atsekamumas / kokybė | Kelių lygių grafas, ribos / truncated, blokavimas, recall snapshot / istorija ir saugus release |
| Partneriai | A → B → C, vėlyvas link, ciklai / dedup, consent generation ir nuolatinis revoke |
| Analitika / CSV | Tikslūs 7 raportų / dashboard skaičiai, filtrai, legacy payload, normalūs kiekiai, schemos ir eksporto ribos |
| Cache / outbox gedimai | Redis / ClickHouse stop/start, fresh recovery, TTL / invalidacija, crash po INSERT, 2 worker, lease expiry, FINAL ir individualus DeadLetter / replay |
| Atkūrimas naujoje aplinkoje | Dockerfile / Compose, reali konteinerio API suite ir po jos host suite; native .NET / Docker migracijų checksum suderinamumas |
| Demonstraciniai duomenys | 3 įmonės, 6 naudotojai, 6 sandėliai, 18 produktų, 22 partijos, gamyba / pervežimas / siuntos / partneriai / incidentas / recall |
| Pakartojimas | Seed pakartotas be naujų įrašų; 3 000 istorinių įvykių pažymėti isSynthetic ir pagal nutylėjimą neįtraukiami į tikrus raportus |
| Eksploatacinis atkuriamumas | NuGet lock failai, migracijų SchemaMigration žurnalas, CI workflow ir įrodymų archyvavimas |

Pilna komanda iš repo šaknies:

```bash
python scripts/test_backend.py
```

Paskutinis pilnas run: `20261206T175506Z-0dc14060`, **PASS**, build **0 warnings / 0 errors**, be SKIP. Komanda patikrino fresh Compose API, host API, seed pakartojimą ir realius gedimų scenarijus. Įrodymai – `backend/SupplyTrace.Api/obj/integration/<run-id>/` ir [TEST_PLAN](TEST_PLAN.md).

Demonstracija:

```bash
python scripts/demo.py
```

Swagger: `http://127.0.0.1:8500/swagger`; vietinės paskyros – `.local/demo/accounts.json`. Scriptas naudoja atskirą šios workspace demo Compose projektą ir ports; nepakeičia įprastų projekto / Neo4j Desktop duomenų. Pakartojimas tik patikrina esamą seed. `--stop` išsaugo duomenis; `--reset` sąmoningai ištrina tik dedikuotą demo ir jį atkuria.

Backend paruoštas frontend integracijai ir kurso demonstracijai. CI workflow pridėtas; GitHub vykdymas įvyks po push / PR ir šiame pokalbyje nebuvo vykdytas. Production hosting, HA, automatizuotas backup / restore ir didelės apkrovos garantijos nebuvo šio priėmimo dalis. Konkrečios ribos – [BACKLOG](BACKLOG.md).
