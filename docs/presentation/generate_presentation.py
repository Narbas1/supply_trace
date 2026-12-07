"""Create a 10-slide editable ODP and speaker script; LibreOffice exports PPTX/PDF.
Requires Python 3 + pycairo. No API, databases or external services are used.
"""
from pathlib import Path
from xml.sax.saxutils import escape
import zipfile
import cairo
import generate_diagrams as diagrams

ROOT=Path(__file__).resolve().parent
ASSETS=ROOT/'deck-assets'
ASSETS.mkdir(exist_ok=True)
W,H=1920,1080
SPECS=[
('SupplyTrace',20,'Pristatome SupplyTrace – kelių įmonių tiekimo grandinės atsekamumo sistemą. Ji skirta žaliavų ir komponentų gavimui, gamybai ir siuntoms valdyti. Pagrindinė idėja: aptikus brokuotą partiją greitai nustatyti, kur ji panaudota ir kuriuos gavėjus reikia informuoti. Projektą rengėme dviejų asmenų komandoje.'),
('Kokią problemą sprendžiame?',35,'Gamyboje vienas komponentas gali patekti į kelis gaminius, o šie – į skirtingus sandėlius ir siuntas. Aptikus broką neužtenka žinoti pradinės partijos kodą. Reikia atsakyti į tris klausimus: kuri įvestis brokuota, kuriuose gaminiuose ji panaudota ir kas tuos gaminius gavo. SupplyTrace susieja operacinius dokumentus ir partijų kilmę, todėl atšaukimo sprendimą galima pagrįsti konkrečiais ryšiais. Poveikis vertinamas konservatyviai visai susijusiai partijai.'),
('Sistemos architektūra',50,'Sistema turi du programinius komponentus. React ir TypeScript klientas per JSON API bendrauja su ASP.NET Core serveriu. Serveris tikrina JWT sesiją, narystę pasirinktoje įmonėje ir roles. Trys duomenų bazės turi atskiras paskirtis. Neo4j yra pirminė operacinė saugykla ir partijų kilmės grafas. Redis saugo brangių užklausų rezultatus. ClickHouse kaupia analitinius įvykius ir leidžia rengti laikotarpio ataskaitas. Analitikos worker veikia backend viduje, todėl tai nėra trečias atskiras programos komponentas.'),
('Nuo gavimo iki atšaukimo',45,'Pagrindinis scenarijus prasideda prekių gavimu. Patvirtinus gavimą atsiranda konkrečios partijos ir likučiai sandėlyje. Gamybos užsakymas remiasi BOM versija ir sunaudoja aiškiai pasirinktas įvesties partijas. Produkcijos partija išsiunčiama gavėjui. Vėliau užregistravus incidentą atliekama poveikio analizė, galima užblokuoti atsargas ir pradėti atšaukimo bylą. Incidentas, blokavimas ir atšaukimo užduotys yra atskiri veiksmai. Tai leidžia išlaikyti aiškią atsakomybę ir veiksmų istoriją.'),
('Partijų kilmė ir poveikis',60,'Čia iliustracinė situacija: žaliavos partija RAW-001 panaudota dviejose komponentų partijose, iš kurių pagaminti du gaminiai ir išsiųstos dvi siuntos. Radę broką pradinėje partijoje galime eiti grafu į priekį ir surasti abu galimai paveiktus gaminius bei gavėjus. Atvirkštinė analizė leidžia nuo gaminio grįžti iki įvesčių. Tai pagrindinė priežastis rinktis Neo4j: ryšiai yra svarbi paties modelio dalis. Paveiksle rodyklės eina proceso kryptimi, tačiau bazėje DERIVED_FROM saugomas nuo pagamintos partijos į sunaudotą. Tai potencialus visos partijos poveikis, o ne išmatuota tiksli brokuotų vienetų dalis.'),
('Redis ir užklausų spartinimas',40,'Poveikio grafą skaičiuoti pakartotinai gali būti brangu, todėl taikome cache-aside strategiją. Pirmiausia patikrinama narystė ir paruošiamas raktas su įmonės ID, grafo versija ir parametrais. Jei Redis rezultatas galioja, grąžinamas HIT. Jei jo nėra, skaičiuojama iš Neo4j ir rezultatas išsaugomas su TTL. Numatyta reikšmė – šešiasdešimt sekundžių. Operacinis pakeitimas padidina graphVersion, todėl senas raktas nebeskaitomas. Redis sutrikus užklausa vis tiek apskaičiuojama iš Neo4j.'),
('Outbox ir ClickHouse analitika',50,'Operacinis pakeitimas ir jam skirtas outbox įvykis įrašomi vienoje Neo4j transakcijoje. Worker paima įvykius, perduoda juos į ClickHouse ir tik po sėkmingo siuntimo pažymi pristatymą. ClickHouse sutrikus verslo operacija išlieka, o pristatymas vėliau kartojamas. Netinkamo formato įvykiai izoliuojami DeadLetter, kad nestabdytų kitų. Perdavimas yra at-least-once, todėl galimas pakartojimas: jį valdome stabiliu įvykio ID ir FINAL analitinėse užklausose. Naudotojas gali rinktis laikotarpį, produktą ir tiekėją, peržiūrėti rodiklius arba parsisiųsti CSV.'),
('Saugus dalijimasis tarp įmonių',45,'Naudotojas gali priklausyti kelioms įmonėms, tačiau visos privačios užklausos tikrinamos pasirinktos įmonės kontekste. Bendradarbiavimui pirmiausia patvirtinama partnerystė, o tada konkretus siuntos ir priėmimo eilučių ryšys. Gavėjas turi jį patvirtinti. Partneris negauna bendros prieigos prie mūsų katalogų ar privataus kilmės grafo. Kokybės perspėjimas gali būti perduodamas susijusiai įmonei, tačiau ji pati sprendžia dėl savo atsargų blokavimo. Atšaukus partnerystę senas ryšys nebeatgaivinamas vien nauju partnerystės patvirtinimu.'),
('Veikianti sistema',50,'Sąsaja apima paskyrą ir įmonių pasirinkimą, produktus bei sandėlius, prekių gavimą, likučius, gamybą, siuntas, atsekamumą ir kokybę. Taip pat yra komandos, partnerių ir analitikos ekranai. Paveiksle – tikra veikianti sąsaja su testinės įmonės duomenimis. Svarbu, kad tai nėra statiniai maketai: formos kreipiasi į backend, o būsenų perėjimus ir atsargų teisingumą tikrina serveris. Sąsaja pritaikyta ir mažam ekranui. Jei lieka laiko, po skaidrių galime parodyti trumpą partijos poveikio analizę pačioje sistemoje.'),
('Rezultatas ir patikrinimas',55,'Pagrindinė universiteto projekto apimtis įgyvendinta. Frontend turi dvylika komponentų ir transporto testų; trys realios Chromium naršyklės scenarijai tikrina katalogus, pilną operacinę grandinę bei dviejų įmonių bendradarbiavimą. Backend tikrintas su tikromis Neo4j, Redis ir ClickHouse bazėmis, įskaitant atsargų konkurenciją ir gedimų atkūrimą. Tai vietinių testų rezultatai, ne visų galimų apkrovų garantija. Mūsų pagrindinis rezultatas – galime nuo brokuotos partijos pereiti iki paveiktų gaminių, likučių ir gavėjų bei užregistruoti valdymo veiksmus. Viešas hosting ir automatizuotos atsarginės kopijos liktų tolesni darbai. Ačiū – laukiame klausimų.'),
]
assert sum(t for _,t,_ in SPECS)==450

NS='''xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0" xmlns:draw="urn:oasis:names:tc:opendocument:xmlns:drawing:1.0" xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0" xmlns:xlink="http://www.w3.org/1999/xlink" xmlns:svg="urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0" xmlns:presentation="urn:oasis:names:tc:opendocument:xmlns:presentation:1.0"'''

def cm(value):return f'{value*33.8666667/W:.5f}cm'
def attrs(x,y,w,h):return f'svg:x="{cm(x)}" svg:y="{cm(y)}" svg:width="{cm(w)}" svg:height="{cm(h)}"'
styles=['<style:style style:name="dp1" style:family="drawing-page"><style:drawing-page-properties presentation:background-visible="true" presentation:background-objects-visible="true"/></style:style>']
def paragraph_style(name,size,ink,bold=False):
 return f'<style:style style:name="{name}" style:family="paragraph"><style:paragraph-properties fo:margin-top="0cm" fo:margin-bottom="0.16cm" fo:line-height="115%"/><style:text-properties style:font-name="DejaVu Sans" fo:font-family="DejaVu Sans" fo:font-size="{size}pt" fo:color="{ink}" fo:font-weight="{"bold" if bold else "normal"}"/></style:style>'
for args in [('Title',32,'#20372B',True),('Hero',62,'#FFFFFF',True),('HeroSub',24,'#D6E6C7',False),('Sub',17,'#6C7D6D',False),('Body',18,'#354C3B',False),('CardTitle',18,'#20372B',True),('Small',11,'#6C7D6D',False),('WhiteSmall',14,'#B2C7AF',False),('Metric',52,'#26513D',True),('Brand',8,'#FFFFFF',True),('Notes',13,'#20372B',False)]:styles.append(paragraph_style(*args))
for name,fill in [('Plain','#FFFFFF'),('Page','#F6F8F5'),('Dark','#172D26'),('Mint','#E5F0DC'),('Purple','#ECE8F5'),('Blue','#E7EFF7'),('Sand','#FAF0DA')]:
 styles.append(f'<style:style style:name="{name}" style:family="graphic"><style:graphic-properties draw:fill="solid" draw:fill-color="{fill}" draw:stroke="none" fo:padding="0cm"/></style:style>')
styles.append('<style:style style:name="Text" style:family="graphic"><style:graphic-properties draw:fill="none" draw:stroke="none" fo:padding="0cm" draw:textarea-vertical-align="top"/></style:style>')

def box(x,y,w,h,style='Plain'):
 return f'<draw:rect draw:style-name="{style}" draw:corner-radius="0.25cm" {attrs(x,y,w,h)}/>'
def textbox(x,y,w,h,content,style='Body'):
 lines=content if isinstance(content,list) else [content]
 return f'<draw:frame draw:style-name="Text" {attrs(x,y,w,h)}><draw:text-box>'+''.join(f'<text:p text:style-name="{style}">{escape(line)}</text:p>' for line in lines)+'</draw:text-box></draw:frame>'
def header(number,title,subtitle):
 return box(0,0,W,H,'Page')+box(70,53,185,40,'Dark')+textbox(88,58,170,35,'SUPPLYTRACE','Brand')+textbox(290,57,1250,35,f'{number:02d} / SISTEMOS PRISTATYMAS','Small')+textbox(70,116,1780,95,title,'Title')+textbox(73,210,1780,70,subtitle,'Sub')+textbox(73,1000,1500,45,'SupplyTrace  /  Neo4j · Redis · ClickHouse','Small')+textbox(1805,1000,60,45,f'{number:02d}','Small')

def render_custom(index):
 if index==1:
  return box(0,0,W,H,'Dark')+textbox(95,85,1300,50,'SUPPLYTRACE  /  DVIEJŲ ASMENŲ PROJEKTAS','WhiteSmall')+textbox(90,255,1700,170,'SupplyTrace','Hero')+textbox(95,440,1650,180,['Tiekimo grandinės atsekamumas','Nuo brokuotos partijos iki paveikto gavėjo.'],'HeroSub')+''.join(box(x,745,470,140,kind)+textbox(x+30,778,420,70,label,'CardTitle') for x,kind,label in [(95,'Mint','Neo4j · kilmės grafas'),(635,'Purple','Redis · cache'),(1175,'Blue','ClickHouse · analitika')])+textbox(95,970,1650,50,'Universiteto projektas  •  sistema, duomenų modelis ir praktiniai scenarijai','WhiteSmall')
 if index==2:
  s=header(2,'Kokią problemą sprendžiame?','Aptikta brokuota partija. Reikia greitai nustatyti visą jos kelią.')
  for x,title,body,kind in [(80,'01  Kas brokuota?',['Konkreti įvesties partija','Tiekėjas ir gavimo dokumentas'],'Mint'),(690,'02  Kur panaudota?',['Komponentai ir gaminiai','Sandėliuose likusios atsargos'],'Sand'),(1300,'03  Kas gavo?',['Išsiųstos partijos','Susijusios siuntos ir gavėjai'],'Blue')]:
   s+=box(x,350,530,350,kind)+textbox(x+30,390,470,70,title,'CardTitle')+textbox(x+30,500,470,150,body,'Body')
  return s+box(80,790,1750,130,'Plain')+textbox(110,823,1690,85,'Sprendimas: sujungti dokumentus ir partijų kilmę į vieną atsekamumo grafą.','Body')
 if index==9:
  s=header(9,'Veikianti sistema','React sąsaja dirba su tikru API ir įmonės duomenimis.')
  s+=textbox(80,330,490,370,['• Įmonės ir katalogai','• Atsargos ir gamyba','• Siuntos ir kokybė','• Grafas ir atšaukimai','• Komanda ir partneriai','• Raportai ir CSV'],'Body')
  s+=box(610,290,1220,690,'Plain')
  s+=image('dashboard.png',625,303,1190,670)
  s+=textbox(80,825,475,115,'Ekrano vaizdas iš realaus testinio scenarijaus.','Small')
  return s
 if index==10:
  s=header(10,'Rezultatas ir patikrinimas','Pagrindinė universiteto projekto apimtis įgyvendinta ir patikrinta vietoje.')
  for x,value,title,body,kind in [(80,'12','Frontend testų','Komponentai, sesija, rolės ir API transportas','Mint'),(690,'3','Naršyklės scenarijai','Katalogai, operacijų grandinė ir partnerystės','Blue'),(1300,'3 DB','Realios duomenų bazės','Neo4j, Redis ir ClickHouse integracija','Purple')]:
   s+=box(x,315,530,320,kind)+textbox(x+30,345,470,120,value,'Metric')+textbox(x+30,475,470,65,title,'CardTitle')+textbox(x+30,552,470,75,body,'Small')
  s+=textbox(85,705,1740,120,'Nuo brokuotos partijos – iki paveiktų gaminių, likučių ir gavėjų.','Title')
  s+=textbox(85,842,1740,70,'Toliau: viešas hosting, atsarginės kopijos ir platesni apkrovos bandymai.','Sub')
  s+=textbox(85,930,1740,55,'Ačiū! Klausimai?','CardTitle')
  return s
 raise ValueError(index)

pictures={}
def image(filename,x,y,w,h):
 pictures[filename]=(ASSETS/filename).read_bytes()
 return f'<draw:frame draw:style-name="Text" {attrs(x,y,w,h)}><draw:image xlink:href="Pictures/{filename}" xlink:type="simple" xlink:show="embed" xlink:actuate="onLoad"/></draw:frame>'

# Crop the existing real screenshot to a readable desktop viewport.
screenshot=ROOT.parents[1]/'frontend/test-results/dashboard-desktop.png'
if screenshot.exists():
 original=cairo.ImageSurface.create_from_png(str(screenshot))
 crop=cairo.ImageSurface(cairo.FORMAT_ARGB32,1280,720)
 ctx=cairo.Context(crop)
 ctx.scale(1280/original.get_width(),1280/original.get_width())
 ctx.set_source_surface(original,0,0)
 ctx.paint()
 crop.write_to_png(str(ASSETS/'dashboard.png'))
if not (ASSETS/'dashboard.png').exists():raise RuntimeError('Missing actual frontend screenshot for slide 9.')

mapping={3:diagrams.architecture,4:diagrams.process,5:diagrams.trace,6:diagrams.cache,7:diagrams.outbox,8:diagrams.privacy}
original_frame=diagrams.frame
pages=[]
for number,(heading,seconds,notes) in enumerate(SPECS,1):
 if number in mapping:
  diagrams.frame=lambda ctx,_n,t,s,n=number:original_frame(ctx,n,t,s)
  surface=cairo.ImageSurface(cairo.FORMAT_ARGB32,W*2,H*2)
  ctx=cairo.Context(surface);ctx.scale(2,2);mapping[number](ctx)
  filename=f'slide-{number:02d}.png'
  surface.write_to_png(str(ASSETS/filename))
  body=image(filename,0,0,W,H)
 else:body=render_custom(number)
 note=f'{seconds} sek. | '+notes
 notes_xml=f'<presentation:notes><draw:frame presentation:class="notes" draw:style-name="Text" {attrs(80,200,1700,700)}><draw:text-box><text:p text:style-name="Notes">{escape(note)}</text:p></draw:text-box></draw:frame></presentation:notes>'
 pages.append(f'<draw:page draw:name="{escape(heading)}" draw:master-page-name="Default">{body}{notes_xml}</draw:page>')
diagrams.frame=original_frame

content=f'''<?xml version="1.0" encoding="UTF-8"?><office:document-content {NS} office:version="1.2"><office:font-face-decls><style:font-face style:name="DejaVu Sans" svg:font-family="DejaVu Sans"/></office:font-face-decls><office:automatic-styles>{''.join(styles)}</office:automatic-styles><office:body><office:presentation>{''.join(pages)}</office:presentation></office:body></office:document-content>'''
styles_doc=f'''<?xml version="1.0" encoding="UTF-8"?><office:document-styles {NS} office:version="1.2"><office:automatic-styles><style:page-layout style:name="PM1" style:page-usage="all"><style:page-layout-properties fo:page-width="33.8666667cm" fo:page-height="19.05cm" style:print-orientation="landscape" fo:margin-top="0cm" fo:margin-bottom="0cm" fo:margin-left="0cm" fo:margin-right="0cm"/></style:page-layout></office:automatic-styles><office:master-styles><style:master-page style:name="Default" style:page-layout-name="PM1"/></office:master-styles></office:document-styles>'''
manifest='''<?xml version="1.0" encoding="UTF-8"?><manifest:manifest xmlns:manifest="urn:oasis:names:tc:opendocument:xmlns:manifest:1.0" manifest:version="1.2"><manifest:file-entry manifest:full-path="/" manifest:media-type="application/vnd.oasis.opendocument.presentation"/><manifest:file-entry manifest:full-path="content.xml" manifest:media-type="text/xml"/><manifest:file-entry manifest:full-path="styles.xml" manifest:media-type="text/xml"/>'''+''.join(f'<manifest:file-entry manifest:full-path="Pictures/{n}" manifest:media-type="image/png"/>' for n in pictures)+'</manifest:manifest>'
with zipfile.ZipFile(ROOT/'SupplyTrace_pristatymas.odp','w') as archive:
 archive.writestr('mimetype','application/vnd.oasis.opendocument.presentation',compress_type=zipfile.ZIP_STORED)
 for name,data in [('content.xml',content),('styles.xml',styles_doc),('META-INF/manifest.xml',manifest)]:archive.writestr(name,data,compress_type=zipfile.ZIP_DEFLATED)
 for name,data in pictures.items():archive.writestr('Pictures/'+name,data,compress_type=zipfile.ZIP_DEFLATED)

script=['# SupplyTrace – 7–8 minučių pristatymo tekstas','', '10 skaidrių. Siūlomas laikas – **7 min. 30 sek.**, be klausimų. Tai orientyras: prieš pristatymą vieną kartą parepetuokite su laikmačiu.','', 'Dviejų asmenų komandoje: 1–5 skaidres pristato pirmas narys (3 min. 30 sek.), 6–10 – antras narys (4 min.). Vardus pasakykite žodžiu pirmoje skaidrėje.','']
elapsed=0
for n,(heading,seconds,notes) in enumerate(SPECS,1):
 stamp=lambda value:f'{value//60}:{value%60:02d}'
 script += [f'## {n}. {heading} · {seconds} sek. · {stamp(elapsed)}–{stamp(elapsed+seconds)}','',notes,'']
 elapsed+=seconds
script+=['## Praktiniai patarimai','', '- Diagramose pateiktas atsekamumo pavyzdys yra iliustracija; UI ekrano vaizdas yra tikras, su testiniais duomenimis.','- Rezultatų teiginiai paremti repo TEST_PLAN; GitHub-hosted CI rezultato ir production apkrovos garantijų nepristatykite kaip patvirtintų.','- Jei privaloma gyva demonstracija į tas pačias 8 minutes, jai skirkite iki 40 sekundžių sutrumpinę 9–10 skaidrių kalbėjimą. Pasiruoškite partiją iš anksto.','- PDF neturi kalbėtojo pastabų. Jos yra šiame faile ir PowerPoint Notes dalyje.','']
(ROOT/'KALBEJIMO_PLANAS.md').write_text('\n'.join(script))
print('Created ODP: 10 slides, 10 speaker notes, planned duration 450 seconds.')
