from lib import *

# Real: EXTRA-1 (fauna por região: total e fêmeas por espécie, 1 macho para 8 fêmeas; "poupar fêmeas" vale para caçador e armadilhas;
# lobo de guarda: tratador com até 2, a 20 blocos do posto, 1 carne por dia, 3 dias sem comer vai embora, recua abaixo de 30%),
# H2-5 (doente: dias, tratamentos, enfermaria), H3-4 (marcas: no máximo 3; família; livro da vila com mortos e nascidos),
# BASE-3 (estoque por assentamento).
CSS = '''button.lin{background:transparent;border:0;border-top:2px solid rgba(201,185,156,.14)}
button.lin:first-child{border-top:0}
.sec{position:relative;height:14px;background:#2A2622;border:2px solid #3A2A22}
.sec i{position:absolute;left:0;top:0;bottom:0;background:#E2B45A}
.sec .f{position:absolute;left:0;top:0;bottom:0;background:#E2735A}
.ret{width:40px;height:40px;display:grid;place-items:center;background:#7FB2C9;border:2px solid #3A2A22}
.mor{display:grid;grid-template-columns:40px minmax(0,1fr) auto auto;gap:10px;align-items:center;padding:6px 10px;border-top:2px solid rgba(201,185,156,.14)}
.fam{padding:10px;background:#2A2622;border:2px solid #3A2A22;display:flex;flex-direction:column;gap:8px}
.mk{display:flex;flex-direction:column;gap:6px;padding:10px;background:#2A2622;border:2px solid #3A2A22;font:800 13px/16px Nunito,sans-serif;color:#F3E9D2;text-align:left;cursor:pointer}
.mk.nova{border-color:#F0C24F}
.mk.sai{outline:3px solid #FF4A3D;outline-offset:-3px}
.pg{padding:8px 12px;border-top:2px solid rgba(201,185,156,.14);display:grid;grid-template-columns:70px 28px minmax(0,1fr);gap:10px;align-items:center}
.it{display:grid;grid-template-columns:24px 100px minmax(0,1fr) minmax(40px,auto);gap:8px;white-space:nowrap;align-items:center;padding:4px 10px}
'''

def sec(title, icon, body, extra=''):
    ex = f'<span class="extra">{extra}</span>' if extra else ''
    return f'<div class="secao"><div class="s-cab">{img(icon)}<b class="t-secao">{title}</b>{ex}</div>{body}</div>'

def bar(pct, color='#E2B45A', w=None):
    s = f'width:{w}px;display:inline-block' if w else 'flex:1'
    return f'<span class="sec" style="{s}"><i style="width:{pct}%;background:{color}"></i></span>'

# ------------------------------------------------------------------ Caça: the zone sheet with the region's herd and "poupar fêmeas"
def herd(icon, name, total, fem, cap):
    return (f'<div class="fila" style="gap:10px;flex-wrap:nowrap">{img(icon, 24)}<b style="width:70px">{name}</b>'
            f'<span class="sec" style="flex:1" title="{fem} fêmeas de {total}"><i style="width:{100 * total // cap}%"></i><span class="f" style="width:{100 * fem // cap}%"></span></span>'
            f'<span class="chip">{total}</span><span class="chip" style="color:#E2735A">{fem} fêmeas</span></div>')

CA = f'''<div style="position:absolute;left:560px;top:260px;width:380px;height:300px;border:2px dashed #F0C24F;background:rgba(240,194,79,.12)"></div>
<section class="janela" style="position:absolute;left:980px;top:230px;width:480px">
<div class="j-topo"><h2 class="t-janela">{img('coelho', 24)}Zona de caça</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">
{sec('Na região', 'coelho', f'<div class="col" style="gap:8px">{herd("coelho", "Coelhos", 14, 9, 20)}{herd("ovelha", "Cervos", 6, 2, 12)}</div>')}
<div class="fila" style="gap:10px;flex-wrap:nowrap;justify-content:space-between"><span class="fila" style="gap:8px;flex-wrap:nowrap">{img('coracao', 24)}<b>Poupar fêmeas</b></span><button type="button" class="chave on" aria-label="Poupar fêmeas" style="padding:0"></button></div>
<div class="fila" style="gap:6px"><span class="chip bom" title="Com as fêmeas poupadas">cervos: +1 a cada 3 dias</span><span class="chip alarme" title="Só 2 fêmeas">cervos acabando</span><span class="chip">{img('pessoa')}Davi · caçador</span></div>
<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn alarme">Desfazer zona</button></div></div></section>'''
write('Caca-A.dc.html', 'Caça · Ficha da zona: o que há na região e poupar fêmeas', 1600, 900, frame(1600, 900, CA, bottom_bar('zonas')), css=CSS)

# ------------------------------------------------------------------ Lobo de guarda
LO = f'''<div style="position:absolute;left:760px;top:330px;width:240px;height:240px;border:2px dashed #7FB2C9;background:rgba(127,178,201,.10)"></div>
<div style="position:absolute;left:860px;top:430px;width:40px;height:40px;border:2px solid #F0C24F;background:rgba(240,194,79,.2)"></div>
<section class="janela" style="position:absolute;left:1040px;top:250px;width:440px">
<div class="j-topo"><h2 class="t-janela">{img('escudo', 24)}Trovão · lobo de guarda</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:12px">
<div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="ret">{img('pessoa', 26)}</span><div class="col" style="gap:2px;flex:1"><b>Davi</b><span class="mini">tratador · 1 de 2 lobos</span></div><button type="button" class="btn p">Trocar</button></div>
<div class="fila" style="gap:10px;flex-wrap:nowrap">{img('coracao', 24)}<b style="width:60px">Vida</b>{bar(64, '#E2735A')}<span class="chip" title="Abaixo de 30% ele recua">recua em 30%</span></div>
<div class="fila" style="gap:10px;flex-wrap:nowrap">{img('frutinha', 24)}<b style="width:60px">Carne</b>{bar(33, '#E2B45A')}<span class="chip alarme" title="Três dias sem comer e ele vai embora">vai embora em 2 dias</span></div>
<div class="fila" style="gap:6px"><span class="chip">posto · 20 blocos</span><span class="chip">macho</span><span class="chip mel" title="Um casal no mesmo posto dá filhote a cada 15 dias">sem par</span></div>
<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn">{img('bandeira')}Mudar o posto</button><button type="button" class="btn">Soltar</button></div></div></section>'''
write('Lobo-A.dc.html', 'Lobo de guarda · Ficha ao lado do posto dele', 1600, 900, frame(1600, 900, LO, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ Moradores: doentes e famílias
def mor(name, trade, mood, extra=''):
    return f'<div class="mor"><span class="ret">{img("pessoa", 26)}</span><div class="col" style="gap:2px"><b>{name}</b><span class="mini">{trade}</span></div>{extra}<span class="chip">{mood}</span></div>'

FEBRE = '<span class="fila" style="gap:4px;flex-wrap:nowrap"><span class="chip alarme">febre · dia 2</span><span class="chip bom">1 feito</span><span class="chip">2 faltam</span></span>'
FRIO = '<span class="fila" style="gap:4px;flex-wrap:nowrap"><span class="chip mel">resfriado · dia 1</span><span class="chip">repouso</span></span>'
FILT = lambda on: ''.join(f'<button type="button" class="chip{" mel" if n == on else ""}" style="cursor:pointer">{n}</button>' for n in ['todos · 11', 'doentes · 3', 'sem cama · 2', 'sem ofício · 1', 'milícia · 5'])

def people(body, on, extra=''):
    return f'''<section class="janela" style="position:absolute;left:50%;top:70px;transform:translateX(-50%);width:880px">
<div class="j-topo"><h2 class="t-janela">{img('pessoas', 24)}Moradores</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:12px"><div class="fila" style="gap:6px;justify-content:space-between"><span class="fila" style="gap:6px">{FILT(on)}</span>{extra}</div>{body}</div></section>'''

DO = people(f'<div class="inset">{mor("Bento Ribeiro", "Lenhador", "Abatido", FEBRE)}{mor("Bia Ribeiro", "criança", "Contente", FRIO)}{mor("Ivo Prado", "Arqueiro", "Abatido", FEBRE)}</div>'
            f'<div class="fila" style="gap:6px"><span class="chip">{img("cama")}enfermaria · 2 de 2</span><span class="chip alarme">sem chá no estoque</span><span class="chip">{img("pessoa")}curandeiro · Olga</span></div>', 'doentes · 3')
write('Moradores-Doentes-A.dc.html', 'Moradores · Filtro de doentes, com dia e tratamentos na linha', 1600, 900, frame(1600, 900, DO, bottom_bar('moradores')), css=CSS)

def fam(name, house, people_):
    return (f'<div class="fam"><div class="fila" style="gap:8px;flex-wrap:nowrap;justify-content:space-between"><b style="color:#F0C24F">{name}</b><span class="chip">{img("casa")}{house}</span></div>'
            f'<div class="fila" style="gap:8px">{"".join(f"<span class=\"col\" style=\"gap:2px;align-items:center\"><span class=\"ret\">{img("pessoa", 26)}</span><span class=\"mini\">{n}</span></span>" for n in people_)}</div></div>')

FA = people(f'<div style="display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:10px">{fam("Ribeiro", "Casa 2", ["Laura", "Matias", "Bia"])}{fam("Prado", "Casa 1", ["Ivo", "Nina"])}{fam("Sozinhos", "sem casa · 2", ["Jonas", "Rita", "Davi", "Olga", "Caetano", "Lia"])}</div>', 'todos · 11',
            '<div class="seg"><button type="button">lista</button><button type="button" class="on">por família</button></div>')
write('Moradores-Familia-A.dc.html', 'Moradores · Agrupados por família, com a casa de cada uma', 1600, 900, frame(1600, 900, FA, bottom_bar('moradores')), css=CSS)

# ------------------------------------------------------------------ A quarta marca
def mark(icon, name, effect, cls='', tag=''):
    return f'<button type="button" class="mk {cls}"><span class="fila" style="gap:8px;flex-wrap:nowrap">{img(icon, 24)}{name}{tag}</span><span class="mini">{effect}</span></button>'

QM = f'''<section class="janela" style="position:absolute;left:50%;top:170px;transform:translateX(-50%);width:760px">
<div class="j-topo"><h2 class="t-janela">{img('estrela', 24)}Laura ganhou uma marca</h2></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">
{mark('coracao', 'Mãe', 'ânimo +0,05 perto dos filhos', 'nova', '<span class="chip mel">nova</span>')}
{sec('Só cabem 3', 'estrela', '<div style="display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:10px">' + mark('escudo', 'Veterana', 'recua com 10 de Coragem a mais') + mark('mapa', 'Viajada', 'em viagem o grupo anda 10% mais rápido', 'sai', '<span class="chip alarme">sai</span>') + mark('pousio', 'Passou fome', 'come 10% mais cedo') + '</div>')}</div>
<div class="j-rodape" style="display:flex;justify-content:space-between;gap:12px"><button type="button" class="btn">Ficar com as três de antes</button><button type="button" class="btn pri">Trocar Viajada por Mãe</button></div></section>'''
write('Quarta-Marca-A.dc.html', 'A quarta marca · Escolher qual sai', 1600, 900, frame(1600, 900, QM, bottom_bar('moradores')), css=CSS)

# ------------------------------------------------------------------ Livro da vila
PAGES = [('dia 34', 'coracao-alarme', 'Morreu Olga Ribeiro, de febre', 'mãe de Laura'), ('dia 31', 'espadas', 'Bando de 5 orcs vencido', '1 ferido'), ('dia 27', 'placa', 'Fundado Pedra Funda', '3 moradores'),
         ('dia 22', 'coracao', 'Nasceu Bia Ribeiro', 'de Laura e Matias'), ('dia 19', 'casa', 'Laura e Matias formaram família', 'Casa 2'), ('dia 12', 'estrela', 'A vila virou Povoado', '8 moradores')]
LV = f'''<section class="janela" style="position:absolute;left:50%;top:60px;transform:translateX(-50%);width:900px">
<div class="j-topo"><h2 class="t-janela">{img('livro', 24)}Livro de Pedra Mansa</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:grid;grid-template-columns:minmax(0,1.5fr) minmax(0,1fr);gap:20px;align-items:start">
<div class="col" style="gap:10px"><div class="fila" style="gap:6px">{''.join(f'<button type="button" class="chip{" mel" if i == 0 else ""}" style="cursor:pointer">{n}</button>' for i, n in enumerate(['tudo', 'gente', 'lutas', 'lugares']))}</div>
<div class="inset">{''.join(f'<div class="pg"><span class="chip info">{d}</span>{img(ic, 24)}<div class="col" style="gap:2px"><b>{t}</b><span class="mini">{s}</span></div></div>' for d, ic, t, s in PAGES)}</div></div>
<div class="col" style="gap:16px">{sec('Os que se foram', 'coracao-alarme', '<div class="fila" style="gap:10px">' + ''.join(f'<span class="col" style="gap:2px;align-items:center"><span class="ret" style="filter:grayscale(1);opacity:.7">{img("pessoa", 26)}</span><span class="mini">{n}</span><span class="mini">{d}</span></span>' for n, d in [('Olga', 'dia 34'), ('Jonas', 'dia 20')]) + '</div>', '2')}
{sec('A vila', 'bandeira', f'<div class="rv"><span class="r">{img("sol")}Dias</span><span class="v">34</span><span class="r">{img("pessoas")}Nascidos</span><span class="v">1</span><span class="r">{img("espadas")}Ataques vencidos</span><span class="v">3</span><span class="r">{img("placa")}Postos</span><span class="v">1</span></div>')}</div></div></section>'''
write('Livro-Vila-A.dc.html', 'Livro da vila · O que aconteceu, quem se foi e os números', 1600, 900, frame(1600, 900, LV, bottom_bar('diario')), css=CSS)

# ------------------------------------------------------------------ Estoque por lugar
def item(icon, name, n, cap, warn=''):
    w = f'<span class="chip alarme">{warn}</span>' if warn else f'<b style="text-align:right">{n}</b>'
    return f'<div class="it">{img(icon)}<span>{name}</span>{bar(min(100, 100 * n // cap), "#FF4A3D" if warn else "#E2B45A")}{w}</div>'

def stock(name, piles, items):
    return (f'<div class="inset" style="display:flex;flex-direction:column;padding:8px 0"><div class="fila" style="gap:8px;flex-wrap:nowrap;justify-content:space-between;padding:0 10px 6px"><b style="color:#F0C24F">{name}</b><span class="chip">{img("caixote")}{piles}</span></div>{items}</div>')

TABS = ''.join(f'<button type="button" class="aba{" on" if n == "Estoque" else ""}">{img(ic)}{n}</button>' for n, ic in
               [('Geral', 'bandeira'), ('Travando', 'aviso'), ('Estoque', 'caixote'), ('Transporte', 'estrada'), ('Metas', 'estrela'), ('Diário', 'livro')])
ES = f'''<section class="janela" style="position:absolute;left:50%;top:60px;transform:translateX(-50%);width:1120px">
<div class="j-topo"><h2 class="t-janela">{img('bandeira', 24)}Cidade</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-abas">{TABS}</div><div class="j-corpo" style="display:flex;flex-direction:column;gap:12px">
<div class="fila" style="gap:6px">{''.join(f'<button type="button" class="chip{" mel" if i == 0 else ""}" style="cursor:pointer">{n}</button>' for i, n in enumerate(['tudo', 'comida', 'material', 'ferramentas', 'armas', 'poções']))}</div>
<div style="display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;align-items:start">
{stock('Pedra Mansa', '38 de 60 pilhas', item('tora', 'Tora', 86, 120) + item('pedra', 'Pedra', 40, 120) + item('pao', 'Pão', 22, 60) + item('frutinha', 'Frutinha', 4, 60, 'acaba em 1 dia') + item('picareta', 'Picareta', 2, 6) + item('vaso', 'Cura', 6, 12))}
{stock('Pedra Funda', '9 de 9 pilhas', item('tora', 'Tora', 34, 40) + item('pedra', 'Pedra', 60, 60, 'cheio') + item('pao', 'Pão', 3, 30, 'acaba em 1 dia') + item('picareta', 'Picareta', 1, 6))}
</div></div></section>'''
write('Estoque-A.dc.html', 'Estoque · Aba da Cidade: um bloco por lugar', 1600, 900, frame(1600, 900, ES, bottom_bar('cidade')), css=CSS)
