"""Render SupplyTrace presentation diagrams. Requires Python 3 and pycairo.
Run from anywhere: python3 docs/presentation/generate_diagrams.py
No application/database connection or internet access is used.
"""
from pathlib import Path
import math
import zipfile
import cairo

ROOT = Path(__file__).resolve().parent
W, H = 1920, 1080
BG = '#F6F8F5'
INK = '#20372B'
GREEN = '#26513D'
MUTED = '#6C7D6D'
MINT = '#E5F0DC'
PURPLE = '#ECE8F5'
BLUE = '#E7EFF7'
SAND = '#FAF0DA'
RED = '#F8E7DF'
LINE = '#A0B29A'


def rgb(code):
    return tuple(int(code[i:i+2], 16)/255 for i in (1, 3, 5))


def color(ctx, value):
    ctx.set_source_rgb(*rgb(value))


def rounded(ctx, x, y, w, h, radius=18, fill='white', border=None):
    ctx.new_sub_path()
    for cx, cy, start in [(x+w-radius, y+radius, -90), (x+w-radius, y+h-radius, 0),
                           (x+radius, y+h-radius, 90), (x+radius, y+radius, 180)]:
        ctx.arc(cx, cy, radius, math.radians(start), math.radians(start+90))
    ctx.close_path()
    color(ctx, '#FFFFFF' if fill == 'white' else fill)
    ctx.fill_preserve()
    if border:
        color(ctx, border)
        ctx.set_line_width(1.7)
        ctx.stroke()
    else:
        ctx.new_path()


def text(ctx, value, x, y, size=24, ink=INK, bold=False, max_width=None, line_height=None):
    ctx.select_font_face('DejaVu Sans', cairo.FONT_SLANT_NORMAL,
                         cairo.FONT_WEIGHT_BOLD if bold else cairo.FONT_WEIGHT_NORMAL)
    ctx.set_font_size(size)
    color(ctx, ink)
    lines = []
    for paragraph in str(value).split('\n'):
        if max_width is None:
            lines.append(paragraph)
            continue
        line = ''
        for word in paragraph.split():
            trial = (line+' '+word).strip()
            if line and ctx.text_extents(trial).x_advance > max_width:
                lines.append(line)
                line = word
            else:
                line = trial
        lines.append(line)
    for i, line in enumerate(lines):
        ctx.move_to(x, y+i*(line_height or size*1.45))
        ctx.show_text(line)
    return y+len(lines)*(line_height or size*1.45)


def frame(ctx, number, title, subtitle):
    color(ctx, BG)
    ctx.paint()
    rounded(ctx, 70, 53, 185, 38, 9, GREEN)
    text(ctx, 'SUPPLYTRACE', 87, 79, 19, '#FFFFFF', True)
    text(ctx, f'{number:02d} / SISTEMOS PRISTATYMAS', 290, 79, 18, MUTED)
    text(ctx, title, 70, 160, 49, INK, True)
    text(ctx, subtitle, 73, 208, 23, MUTED)
    color(ctx, '#DEE6D9')
    ctx.set_line_width(1)
    ctx.move_to(70, 992)
    ctx.line_to(1850, 992)
    ctx.stroke()
    text(ctx, 'SupplyTrace  /  Neo4j · Redis · ClickHouse', 73, 1031, 18, MUTED)
    text(ctx, f'{number:02d}', 1810, 1031, 18, MUTED, True)


def card(ctx, x, y, w, h, heading, body='', fill='white', accent=GREEN, title_size=26):
    rounded(ctx, x, y, w, h, 17, fill, '#DCE5D7')
    rounded(ctx, x+23, y+24, 6, 27, 3, accent)
    next_line = text(ctx, heading, x+44, y+47, title_size, INK, True, w-65, 33)
    if body:
        text(ctx, body, x+24, max(y+88, next_line+8), 21, MUTED, False, w-48, 31)


def edge(ctx, points, label='', at=None, ink=LINE, dashed=False, size=17):
    color(ctx, ink)
    ctx.set_line_width(3)
    ctx.set_dash([10, 7] if dashed else [])
    ctx.move_to(*points[0])
    for point in points[1:]:
        ctx.line_to(*point)
    ctx.stroke()
    ctx.set_dash([])
    x, y = points[-1]
    px, py = points[-2]
    angle = math.atan2(y-py, x-px)
    ctx.move_to(x, y)
    ctx.line_to(x-13*math.cos(angle-.48), y-13*math.sin(angle-.48))
    ctx.line_to(x-13*math.cos(angle+.48), y-13*math.sin(angle+.48))
    ctx.close_path()
    ctx.fill()
    if label and at:
        ctx.select_font_face('DejaVu Sans')
        ctx.set_font_size(size)
        width = ctx.text_extents(label).x_advance
        rounded(ctx, at[0]-7, at[1]-size-4, width+14, size+13, 5, BG)
        text(ctx, label, *at, size, MUTED)


def note(ctx, value, y=930, fill=MINT):
    rounded(ctx, 70, y-35, 1780, 65, 12, fill)
    text(ctx, value, 94, y+5, 22, GREEN)


def architecture(ctx):
    frame(ctx, 1, 'Sistemos architektūra', 'Du programos komponentai ir trys skirtingas užduotis atliekančios duomenų bazės.')
    card(ctx, 80, 410, 410, 245, 'Klientinė dalis', 'React + TypeScript\nPaskyra, operacijos, grafai\nNaršyklė', MINT)
    card(ctx, 680, 330, 470, 380, 'Serverio dalis', 'ASP.NET Core / .NET 10\nREST API + JWT\nVerslo taisyklės ir transakcijos\nAutorizacija pagal įmonę ir roles\nHosted AnalyticsWorker', 'white')
    card(ctx, 1390, 265, 440, 175, 'Neo4j', 'Operaciniai duomenys\nPartijų ir gamybos kilmės grafas', MINT)
    card(ctx, 1390, 485, 440, 175, 'Redis', 'Brangių užklausų rezultatai\nImpact, upstream, suvestinė', PURPLE, '#827299')
    card(ctx, 1390, 705, 440, 175, 'ClickHouse', 'Analitiniai įvykiai\nLaikotarpio raportai ir CSV', BLUE, '#6686A6')
    edge(ctx, [(490, 530), (680, 530)], 'HTTP / JSON', (500, 500))
    edge(ctx, [(1150, 405), (1250, 405), (1250, 350), (1390, 350)], 'Cypher', (1257, 326))
    edge(ctx, [(1150, 545), (1390, 545)], 'Cache-aside', (1190, 521))
    edge(ctx, [(1150, 665), (1250, 665), (1250, 790), (1390, 790)], 'Įvykiai ir raportai', (1175, 838))
    note(ctx, 'Neo4j – pirminis duomenų šaltinis. Redis spartina skaitymą. ClickHouse analizuoja įvykius.')


def model(ctx):
    frame(ctx, 2, 'Pagrindiniai Neo4j mazgai ir ryšiai', 'Supaprastintas tikrų ryšių poaibis. Rodyklės atitinka duomenų bazėje saugomą kryptį.')
    nodes = [
        ('user',80,270,'Naudotojas','User'),('company',430,270,'Įmonė','Company'),
        ('warehouse',780,270,'Sandėlis','Warehouse'),('balance',1130,270,'Likutis','StockBalance'),
        ('product',1480,270,'Produktas','Product'),('receipt',430,510,'Priėmimas','GoodsReceipt'),
        ('line',780,510,'Gavimo eilutė','GoodsReceiptLine'),('input',1130,510,'Įvesties partija','Batch · žaliava'),
        ('order',780,760,'Gamyba','ProductionOrder'),('output',1130,760,'Išvesties partija','Batch · gaminys'),
        ('shipline',1480,510,'Siuntos eilutė','ShipmentLine'),('shipment',1480,760,'Siunta','Shipment')]
    for key,x,y,title_,body in nodes:
        card(ctx,x,y,270,120,title_,body,MINT if key in ['company','input','output'] else 'white',title_size=19)
    edge(ctx, [(350,330),(430,330)],'MEMBER_OF',(316,246),size=14)
    edge(ctx, [(700,330),(780,330)],'HAS_WAREHOUSE',(678,246),size=14)
    edge(ctx, [(1050,330),(1130,330)],'HAS_BALANCE',(1028,246),size=14)
    edge(ctx, [(565,390),(565,510)],'HAS_GOODS_RECEIPT',(588,457),size=14)
    edge(ctx, [(700,570),(780,570)],'HAS_LINE',(701,486),size=14)
    edge(ctx, [(1050,570),(1130,570)],'RECEIVED_BATCH',(1024,486),size=14)
    edge(ctx, [(1265,390),(1265,510)],'FOR_BATCH',(1285,457),size=14)
    edge(ctx, [(1400,540),(1615,390)],'OF_PRODUCT',(1450,450),size=14)
    edge(ctx, [(1050,800),(1130,800)],'PRODUCED',(1041,735),size=14)
    edge(ctx, [(915,760),(915,690),(1160,630)],'CONSUMED',(955,690),size=14)
    edge(ctx, [(1265,760),(1265,630)],'DERIVED_FROM',(1278,700),size=14)
    edge(ctx, [(1615,760),(1615,630)],'HAS_LINE',(1638,700),size=14)
    edge(ctx, [(1480,600),(1400,800)],'FOR_BATCH',(1432,720),size=14)
    note(ctx,'Kiti moduliai: BOM, incidentai, atšaukimai, partnerystės, auditas ir outbox. Ryšiai ir companyId tikrinami API.')


def process(ctx):
    frame(ctx, 3, 'Pagrindinis verslo scenarijus', 'Nuo gautos žaliavos iki kokybės incidento suvaldymo ir duomenimis pagrįsto atšaukimo.')
    cards=[(80,305,'01  Gavimas','Tiekėjas + sandėlis + eilutės\nPatvirtinimas sukuria partijas\nir padidina atsargas.'),
           (690,305,'02  Gamyba','Pasirenkama BOM versija.\nSunaudojamos konkrečios partijos\nir sukuriama produkcijos partija.'),
           (1300,305,'03  Siunta','Gavėjas + siunčiamos partijos\nIšsiuntimas nurašo atsargas.\nPristatymas užbaigia siuntą.'),
           (1300,645,'04  Kokybės incidentas','Fiksuojama brokuota partija\nir incidento priežastis.\nSusiję partneriai perspėjami.'),
           (690,645,'05  Poveikio analizė','Grafas randa susijusias partijas,\nlikučius, siuntas ir gavėjus.\nBlokavimas – atskiras veiksmas.'),
           (80,645,'06  Atšaukimo byla','Poveikio momentinė kopija\nUžduotys ir pakeitimų istorija\nPatikra, išsprendimas, atlaisvinimas')]
    for i,(x,y,t,b) in enumerate(cards):
        card(ctx,x,y,530,220,t,b,MINT if i<3 else SAND,accent=GREEN if i<3 else '#9A814F')
    edge(ctx,[(610,415),(690,415)])
    edge(ctx,[(1220,415),(1300,415)])
    edge(ctx,[(1565,525),(1565,645)])
    edge(ctx,[(1300,755),(1220,755)])
    edge(ctx,[(690,755),(610,755)])
    note(ctx,'Operacijos sukuria audito ir analitinius įvykius; ataskaitos leidžia įvertinti veiklą bei kokybės problemas.')


def trace(ctx):
    frame(ctx, 4, 'Kodėl partijų grafas svarbus?', 'Iliustracinis pavyzdys: viena brokuota įvestis gali paveikti kelias gamybos ir siuntų šakas.')
    card(ctx,80,440,320,190,'Žaliavos partija','RAW-001\nUžregistruotas incidentas',RED,accent='#B57258')
    for y,code in [(295,'CMP-001'),(650,'CMP-002')]:
        card(ctx,530,y,320,165,'Komponento partija',code+'\nGalimai paveikta',SAND,title_size=22)
    for y,code in [(295,'FIN-001'),(650,'FIN-002')]:
        card(ctx,990,y,320,165,'Gaminio partija',code+'\nGalimai paveikta',SAND,title_size=23)
    card(ctx,1460,295,370,165,'Klientas A','Siunta S-001\nSusijęs gavėjas',BLUE)
    card(ctx,1460,650,370,165,'Klientas B','Siunta S-002\nSusijęs gavėjas',BLUE)
    edge(ctx,[(400,500),(465,500),(465,377),(530,377)],ink='#B58564')
    edge(ctx,[(400,570),(465,570),(465,732),(530,732)],ink='#B58564')
    for y in [377,732]:
        edge(ctx,[(850,y),(990,y)],'gamyba',(879,y-22),ink='#B58564')
        edge(ctx,[(1310,y),(1460,y)],'siunta',(1340,y-22))
    text(ctx,'Žaliava',80,365,20,MUTED,True)
    text(ctx,'Komponentai',530,263,20,MUTED,True)
    text(ctx,'Gaminiai',990,263,20,MUTED,True)
    text(ctx,'Gavėjai',1460,263,20,MUTED,True)
    note(ctx,'Poveikis rodomas įvestis → gaminys. Neo4j DERIVED_FROM ryšys saugomas priešinga kryptimi: gaminys → įvestis.')


def cache(ctx):
    frame(ctx,5,'Kaip Redis spartina brangią užklausą?','Cache-aside strategija: teisės tikrinamos prieš skaitant rezultatą iš spartinančiosios atminties.')
    card(ctx,80,380,330,200,'Užklausa','Impact / upstream\narba operacinė suvestinė',MINT)
    card(ctx,520,380,390,200,'Prieiga ir cache raktas','Narystė + įmonė + parametrai\nDabartinis graphVersion')
    card(ctx,1020,380,330,200,'Redis paieška','Ar yra galiojantis\nšio rakto rezultatas?',PURPLE,accent='#827299')
    card(ctx,1470,275,370,180,'HIT','Grąžinamas išsaugotas\nužklausos rezultatas.',MINT)
    card(ctx,1470,590,370,180,'MISS / BYPASS','Rezultatas skaičiuojamas\niš Neo4j.',SAND,accent='#9A814F')
    edge(ctx,[(410,480),(520,480)])
    edge(ctx,[(910,480),(1020,480)])
    edge(ctx,[(1350,435),(1410,435),(1410,365),(1470,365)],'rastas',(1375,325))
    edge(ctx,[(1350,525),(1410,525),(1410,680),(1470,680)],'nėra / Redis neveikia',(1405,550),size=16)
    card(ctx,520,730,830,130,'TTL ir invalidacija','Numatytas TTL – 60 s. Pakeitimas padidina graphVersion, todėl naudojamas naujas raktas.',BLUE,title_size=23)
    text(ctx,'Po MISS rezultatas išsaugomas Redis, jei ši DB pasiekiama.',80,310,24,MUTED)
    note(ctx,'Redis sutrikimas nestabdo šių skaitymo funkcijų: atsakymas apskaičiuojamas tiesiogiai iš Neo4j.')


def outbox(ctx):
    frame(ctx,6,'Patikimas įvykių perdavimas į analitiką','Outbox leidžia užbaigti operacinį veiksmą net ir laikinai neveikiant ClickHouse.')
    card(ctx,80,335,390,235,'Neo4j transakcija','Dokumento ir likučių pakeitimas\n+ auditas\n+ Pending outbox įvykis',MINT,title_size=24)
    card(ctx,555,335,370,235,'AnalyticsWorker','Paima įvykius su lease.\nIšsiunčia paketą.\nPo sėkmės žymi Delivered.',title_size=24)
    card(ctx,1010,335,370,235,'ClickHouse','Saugo analitinius įvykius.\nStabilus event ID ir FINAL\nvaldo pakartotinį įrašymą.',BLUE)
    card(ctx,1465,335,370,235,'Raportai','Dashboard, laikotarpiai\nProduktų ir tiekėjų filtrai\nCSV eksportas',MINT)
    edge(ctx,[(470,450),(555,450)])
    edge(ctx,[(925,450),(1010,450)])
    edge(ctx,[(1380,450),(1465,450)])
    card(ctx,80,690,540,170,'Laikina klaida','Pakartotinis siuntimas su atidėjimu.\nNutrūkus procesui perimamas pasibaigęs lease.',SAND,title_size=24)
    card(ctx,690,690,540,170,'Netinkamas įvykis','DeadLetter izoliuoja blogą įvykį.\nAdministratorius gali pataisyti ir kartoti.',RED,title_size=24)
    card(ctx,1300,690,540,170,'At-least-once','Perdavimas gali pasikartoti.\nTai nėra exactly-once transakcija tarp DB.',PURPLE,title_size=24)
    note(ctx,'Operaciniai duomenys yra Neo4j; analitiniai rodikliai gali trumpai atsilikti nuo paskutinės operacijos.')


def privacy(ctx):
    frame(ctx,7,'Dalijimasis tarp įmonių be svetimo grafo atskleidimo','Partnerystė ir konkretus perdavimo ryšys yra atskiri, patvirtinami sutikimai.')
    rounded(ctx,80,285,650,540,22,'#EEF4E9','#D2DFCB')
    rounded(ctx,1190,285,650,540,22,'#ECF0F7','#D3DDEA')
    text(ctx,'ĮMONĖ A',112,333,22,GREEN,True)
    text(ctx,'ĮMONĖ B',1222,333,22,'#597B9F',True)
    text(ctx,'Privatūs katalogai, sandėliai ir partijos',112,382,22,MUTED)
    text(ctx,'Privatūs katalogai, sandėliai ir partijos',1222,382,22,MUTED)
    card(ctx,125,470,560,180,'Siuntos eilutė','Siuntėjas pasiūlo ryšį\nsu konkrečia gavimo eilute.')
    card(ctx,1235,470,560,180,'Gavimo eilutė','Gavėjas tikrina atitikimą\nir patvirtina ryšį.')
    card(ctx,790,295,340,155,'Partnership','Abipusis įmonių sutikimas\nPatvirtinta sutikimo versija',PURPLE,title_size=25)
    card(ctx,790,510,340,175,'TransferLink','Tik konkretus perdavimas\nRibotas laukų rinkinys\nAbiejų pusių sutikimas',MINT,title_size=25)
    edge(ctx,[(960,450),(960,510)])
    edge(ctx,[(685,565),(790,565)])
    edge(ctx,[(1130,595),(1235,595)])
    text(ctx,'Partneris negauna tiesioginės prieigos',125,720,22,MUTED)
    text(ctx,'prie jūsų vidinio kilmės grafo.',125,754,22,MUTED)
    text(ctx,'Gavęs perspėjimą, partneris pats',1235,720,22,MUTED)
    text(ctx,'sprendžia dėl atsargų blokavimo.',1235,754,22,MUTED)
    note(ctx,'Revoke panaikina seno ryšio prieigą. Nauja partnerystė reikalauja naujo ryšio ir gavėjo patvirtinimo.')


DIAGRAMS=[('01-architektura',architecture),('02-neo4j-modelis',model),('03-verslo-procesas',process),
          ('04-partiju-atsekamumas',trace),('05-redis-cache',cache),('06-outbox-analitika',outbox),
          ('07-imoniu-izoliacija',privacy)]


def main():
    for directory in ['svg','png']:
        (ROOT/directory).mkdir(exist_ok=True)
    pdf=cairo.PDFSurface(str(ROOT/'SupplyTrace_diagramos.pdf'),W,H)
    pdf.set_metadata(cairo.PDF_METADATA_TITLE,'SupplyTrace – sistemos diagramos')
    pdf.set_metadata(cairo.PDF_METADATA_AUTHOR,'SupplyTrace')
    for stem,draw in DIAGRAMS:
        svg=cairo.SVGSurface(str(ROOT/'svg'/f'{stem}.svg'),W,H)
        draw(cairo.Context(svg))
        svg.finish()
        png=cairo.ImageSurface(cairo.FORMAT_ARGB32,W*2,H*2)
        context=cairo.Context(png)
        context.scale(2,2)
        draw(context)
        png.write_to_png(str(ROOT/'png'/f'{stem}.png'))
        draw(cairo.Context(pdf))
        pdf.show_page()
    pdf.finish()
    with zipfile.ZipFile(ROOT/'SupplyTrace_diagramos.zip','w',zipfile.ZIP_DEFLATED) as archive:
        for path in sorted(ROOT.rglob('*')):
            if path.is_file() and path.suffix not in ['.zip','.pyc']:
                archive.write(path,path.relative_to(ROOT))
    print(f'Rendered {len(DIAGRAMS)} diagrams: SVG, 3840×2160 PNG, combined PDF and ZIP.')

if __name__=='__main__':
    main()
