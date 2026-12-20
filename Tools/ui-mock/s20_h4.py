from lib import *

# Real (specs ainda não implementadas): H4-3 (Calor; roupa tira níveis de frio; "Com frio": humor -5, trabalho -10%; nevasca na previsão),
# H4-4 (Miasma, máscara de ervas; a mancha cresce; bruxa do brejo cobra em essência; cortar a raiz não tem volta),
# H4-5 (Favor de -100 a 100: Hostil / Arisca / Indiferente / Amiga 40 / Guardiã 80; árvore ancestral -15; oferenda +5 ao dia; Druida com Vigor),
# H4-6 (dragão com Ira, irado em 60; tesouro +30 por peça; Mago com Brasa; "vai queimar"), H4-7 (sinais 3 dias, evento, o que ficou).
# Os nomes de poderes e os preços da bruxa são exemplos: as tabelas das specs mandam.
CSS = '''.sec{position:relative;height:14px;background:#2A2622;border:2px solid #3A2A22}
.sec i{position:absolute;left:0;top:0;bottom:0;background:#E2B45A}
.sec .m{position:absolute;top:-4px;bottom:-4px;width:2px;background:#F3E9D2}
.ret{width:40px;height:40px;display:grid;place-items:center;background:#7FB2C9;border:2px solid #3A2A22}
.op{display:flex;flex-direction:column;gap:6px;align-items:flex-start;padding:10px;background:#2A2622;border:2px solid #3A2A22;color:#F3E9D2;font:800 13px/16px Nunito,sans-serif;text-align:left;cursor:pointer}
.op.no{opacity:.5}
.cel{position:absolute;width:40px;height:40px;box-sizing:border-box}
.rel{position:relative;height:22px;display:flex;border:2px solid #3A2A22}
.rel span{display:grid;place-items:center;font:800 10px/1 Nunito,sans-serif;color:#2A2622}
.rel .m{position:absolute;top:-6px;bottom:-6px;width:4px;background:#F3E9D2;border:1px solid #2A2622}
.mapa{position:relative;background:#4B6B3A;border:2px solid #3A2A22;overflow:hidden}
.pin{position:absolute;display:flex;align-items:center;gap:4px;padding:2px 6px;background:#3A2A22;border:2px solid #2A2622;font:800 11px/14px Nunito,sans-serif;color:#F3E9D2;white-space:nowrap}
.pin.al{border-color:#FF4A3D}
.av{display:grid;grid-template-columns:28px minmax(0,1fr) auto;gap:8px;align-items:center;padding:6px 8px;background:#2A2622;border:2px solid #F0C24F;color:#F3E9D2;font:800 12px/15px Nunito,sans-serif;text-align:left;width:320px;box-sizing:border-box}
'''

def sec(title, icon, body, extra=''):
    ex = f'<span class="extra">{extra}</span>' if extra else ''
    return f'<div class="secao"><div class="s-cab">{img(icon)}<b class="t-secao">{title}</b>{ex}</div>{body}</div>'

def bar(pct, color='#E2B45A', w=None, mark=None):
    m = f'<span class="m" style="left:{mark}%"></span>' if mark else ''
    s = f'width:{w}px;display:inline-block' if w else 'flex:1'
    return f'<span class="sec" style="{s}"><i style="width:{pct}%;background:{color}"></i>{m}</span>'

def win(title, icon, body, w=900, top=80, foot='', red=False, left='50%'):
    f = f'<div class="j-rodape" style="display:flex;justify-content:space-between;gap:12px;align-items:center">{foot}</div>' if foot else ''
    st = ' style="background:#7A2A22"' if red else ''
    tr = 'transform:translateX(-50%);' if left == '50%' else ''
    return (f'<section class="janela" style="position:absolute;left:{left};top:{top}px;{tr}width:{w}px"><div class="j-topo"{st}><h2 class="t-janela">{img(icon, 24)}{title}</h2>'
            f'<button type="button" class="btn-fechar" aria-label="Fechar">×</button></div><div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">{body}</div>{f}</section>')

def row(icon, name, pct, color, tags):
    return f'<div class="fila" style="gap:10px;flex-wrap:nowrap">{img(icon, 24)}<b style="width:70px">{name}</b>{bar(pct, color)}{tags}</div>'

# ------------------------------------------------------------------ Ficha: Calor e Miasma junto das necessidades
NEEDS = (row('pao', 'Fome', 78, '#E2B45A', '<b>78%</b>') + row('lua', 'Sono', 64, '#7FB2C9', '<b>64%</b>')
         + row('neve', 'Calor', 38, '#8DB5C4', '<span class="chip alarme" title="Humor −5, trabalho 10% mais lento">com frio</span><span class="chip">' + img('tecido') + 'casaco · tira 2</span>')
         + row('gota', 'Miasma', 22, '#9A6BB0', '<span class="chip">' + img('folha') + 'máscara · +3 em vez de +8</span>'))
FI = win('Ficha · Davi Prado', 'pessoa', f'<div class="j-abas" style="margin:-4px 0 0"><button type="button" class="aba on">{img("estrela")}Agora</button><button type="button" class="aba">{img("livro")}Vida</button></div>'
         + sec('Necessidades', 'coracao', f'<div class="col" style="gap:8px">{NEEDS}</div>'), 760, 170)
write('Ficha-Calor-A.dc.html', 'Ficha · Calor e Miasma junto das necessidades, com roupa e máscara', 1600, 900, frame(1600, 900, FI, bottom_bar('moradores')), css=CSS)

# ------------------------------------------------------------------ Sobreposição de frio e de calor
def temp():
    out = ''
    cols = ['rgba(255,74,61,.45)', 'rgba(240,194,79,.30)', 'rgba(0,0,0,0)', 'rgba(141,181,196,.30)', 'rgba(94,143,168,.50)', 'rgba(230,240,250,.60)']
    for cx in range(40):
        for cy in range(18):
            v = 2 + (cx - 14) / 7 + (cy < 5) * 1 - (cx < 5 and cy > 10) * 4
            i = max(0, min(5, int(round(v))))
            out += f'<span class="cel" style="left:{cx * 40}px;top:{cy * 40}px;background:{cols[i]}"></span>'
    return out

FR = temp() + f'''<div class="hud" style="position:absolute;left:16px;top:16px;padding:8px 12px;display:flex;align-items:center;gap:6px">{img('neve', 20)}<b>Frio e calor</b>
<span class="chip" style="background:rgba(255,74,61,.6)">queima</span><span class="chip" style="background:rgba(240,194,79,.5)">quente</span><span class="chip">ameno</span><span class="chip" style="background:rgba(141,181,196,.5)">frio 1</span><span class="chip" style="background:rgba(94,143,168,.7)">frio 2</span><span class="chip" style="background:rgba(230,240,250,.8);color:#2A2622">frio 3</span>
<span class="chip alarme">2 gelando</span></div>
<div class="hud" style="position:absolute;right:16px;top:64px;display:flex;align-items:center;gap:8px;padding:6px 10px">{img('sol', 20)}{img('neve', 20)}{img('neve', 20)}{img('sol', 20)}<span class="chip alarme">nevasca amanhã</span></div>'''
write('Frio-A.dc.html', 'Frio e calor · Sobreposição no terreno e a nevasca na previsão', 1600, 900, frame(1600, 900, FR, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ A bruxa do brejo
def offer(icon, name, gives, price, off=''):
    tag = f'<span class="chip alarme">{off}</span>' if off else f'<span class="chip">{img("gota")}{price} essências</span>'
    return f'<button type="button" class="op{" no" if off else ""}"><span class="fila" style="gap:8px;flex-wrap:nowrap">{img(icon, 24)}{name}</span><span class="fila" style="gap:6px"><span class="chip bom">{gives}</span>{tag}</span></button>'

BR = win('A bruxa do brejo', 'vaso', f'''<div class="fila" style="gap:10px;flex-wrap:nowrap"><span class="ret" style="background:#9A6BB0;width:56px;height:56px">{img("pessoa", 36)}</span>
<div class="col" style="gap:4px;flex:1"><b style="font:800 20px/24px 'Baloo 2',sans-serif;color:#F0C24F">Morgana</b><span class="fila" style="gap:6px"><span class="chip">na palafita</span><span class="chip">{img("pessoa")}com ela: Davi</span><span class="chip mel">{img("gota")}leva 6 essências</span></span></div></div>
<div style="display:grid;grid-template-columns:1fr 1fr;gap:8px">{offer('folha', 'Máscara de ervas', 'Miasma +3 em vez de +8', 2)}{offer('vaso', 'Antídoto', 'Miasma −40', 3)}{offer('mapa', 'Onde estão as raízes', '3 raízes no mapa', 4)}{offer('coracao', 'Curar a febre', '', 0, '8 essências')}</div>''', 820, 150,
         f'<span class="chip">{img("gota")}6 · sobra 4</span><button type="button" class="btn pri">Trocar · Máscara de ervas</button>')
write('Bruxa-A.dc.html', 'A bruxa · O que ela oferece, o preço e o que o aldeão leva', 1600, 900, frame(1600, 900, BR, bottom_bar('')), css=CSS)

RAIZ = win('Cortar a raiz', 'machado', f'''<div class="fila" style="gap:6px;justify-content:center"><span class="chip alarme">sem volta</span><span class="chip alarme">o coração aparece</span></div>
<div class="fila" style="gap:6px;justify-content:center"><span class="chip">Com o coração morto, acabam:</span><span class="chip alarme">fungo tóxico</span><span class="chip alarme">erva-de-bruxa</span><span class="chip alarme">essência</span></div>
<div class="fila" style="gap:6px;justify-content:center"><span class="chip bom">a mancha para de crescer</span><span class="chip bom">Favor da floresta +30</span></div>''', 700, 280,
           '<button type="button" class="btn">Deixar</button><button type="button" class="btn alarme">Cortar</button>', red=True)
write('Raiz-A.dc.html', 'Raiz da corrupção · O que se ganha e o que acaba para sempre', 1600, 900, frame(1600, 900, RAIZ, bottom_bar('colher')), css=CSS)

# ------------------------------------------------------------------ O espírito da floresta
FAV = [('#C8201A', 30, 'Hostil'), ('#E2735A', 15, 'Arisca'), ('#C9B99C', 25, 'Indiferente'), ('#A9C97A', 20, 'Amiga'), ('#F0C24F', 10, 'Guardiã')]
FAVOR = '<div class="rel">' + ''.join(f'<span style="width:{w}%;background:{c}">{n}</span>' for c, w, n in FAV) + '<span class="m" style="left:76%"></span></div>'

def can(icon, name, tag, cls='bom', off=False):
    return f'<button type="button" class="op{" no" if off else ""}"><span class="fila" style="gap:8px;flex-wrap:nowrap">{img(icon, 24)}{name}</span><span class="chip {cls}">{tag}</span></button>'

ES = win('O espírito da floresta', 'arvore', f'''{FAVOR}
<div class="fila" style="gap:6px"><span class="chip bom">Amiga · 52</span><span class="chip">seiva sem custo</span><span class="chip">ensina receitas</span><span class="chip">fadas cuidam do que se planta lá</span><span class="chip mel">Guardiã em 80 · aceita um Druida</span></div>
<div style="display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:8px">{can('pao', 'Oferenda · 10 de comida', '+5 · uma por dia')}{can('muda', 'Plantar uma muda', '+1 · até +3 ao dia')}{can('livro', 'Aprender: Bálsamo de seiva', 'receita nova')}
{can('machado', 'Árvore ancestral', '−15', 'alarme')}{can('coelho', 'Cervo-branco', '−10', 'alarme')}{can('folha', 'Virar Druida', 'precisa de 80', 'alarme', True)}</div>''', 940, 130,
         f'<span class="chip">{img("pessoa")}no círculo: Rita · leva 10 pães</span><button type="button" class="btn pri">Fazer a oferenda</button>')
write('Espirito-A.dc.html', 'Espírito da floresta · Favor em faixas, o que abre e o que se pode fazer agora', 1600, 900, frame(1600, 900, ES, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ Druida e Mago: one layout, two resources
def caster(file, title, name, res, color, where, powers, rules):
    pw = ''.join(f'<button type="button" class="op{" no" if c > have else ""}"><b>{n}</b><span class="fila" style="gap:6px"><span class="chip bom">{e}</span><span class="chip">{c} de {res}</span></span></button>' for n, e, c, have in powers)
    body = (f'<div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="ret">{img("pessoa", 26)}</span><div class="col" style="gap:2px;flex:1"><b>{name}</b><span class="mini">{title.split(" · ")[0]}</span></div></div>'
            f'<div class="fila" style="gap:10px;flex-wrap:nowrap">{img("estrela", 24)}<b style="width:60px">{res}</b>{bar(60, color)}<b>60</b><span class="chip">{where}</span></div>'
            + sec('Poderes', 'estrela', f'<div style="display:grid;grid-template-columns:1fr 1fr;gap:8px">{pw}</div>')
            + f'<div class="fila" style="gap:6px">{"".join(f"<span class=\"chip alarme\">{r}</span>" for r in rules)}</div>')
    write(file, title, 1600, 900, frame(1600, 900, win(title.split(' · ')[0] + ' · ' + name, 'cajado', body, 820, 110), bottom_bar('moradores')), css=CSS)

caster('Druida-A.dc.html', 'Druida · Vigor, forma, poderes com custo e as duas regras', 'Rita', 'Vigor', '#7BA05B', 'refaz na floresta',
       [('Curar a terra', 'tira a corrupção de 9 blocos', 30, 60), ('Fazer crescer', 'lavoura pronta na hora', 20, 60), ('Forma de lobo', 'anda 40% mais rápido', 40, 60), ('Chamar os guardiões', '2 guardiões por 1 dia', 80, 60)],
       ['não corta árvore', 'não usa ferro'])
caster('Mago-A.dc.html', 'Mago de fogo · Brasa, onde se refaz e os poderes com custo', 'Caetano', 'Brasa', '#E2735A', 'refaz junto da lava',
       [('Bola de fogo', 'dano 12 em área de 3', 25, 60), ('Muro de chamas', '6 blocos por 30 s', 40, 60), ('Esfriar a lava', '9 blocos viram basalto', 30, 60), ('Fundir sem forno', '5 barras na hora', 70, 60)],
       ['queima madeira perto', 'sem Brasa não trabalha'])

# ------------------------------------------------------------------ O dragão
DR = f'''<div style="position:absolute;left:300px;top:200px;width:520px;height:440px;border:2px dashed #FF4A3D;background:rgba(255,74,61,.08)"></div>
<div style="position:absolute;left:520px;top:380px;width:80px;height:80px;border:2px solid #FF4A3D;background:rgba(255,74,61,.25);display:grid;place-items:center">{img('fogueira', 40)}</div>
''' + win('Brasaviva · dragão', 'fogueira', f'''<div class="fila" style="gap:6px"><span class="chip mel">caçando</span><span class="chip">no território · 150 blocos do vulcão</span></div>
<div class="fila" style="gap:10px;flex-wrap:nowrap">{img('aviso-alarme', 24)}<b style="width:40px">Ira</b>{bar(45, '#FF4A3D', mark=60)}<b>45</b><span class="chip alarme" title="Com 60 ele ataca">ataca em 60</span></div>
<div class="fila" style="gap:6px"><span class="chip alarme">tesouro: +30 por peça</span><span class="chip alarme">gente no ninho: +10</span><span class="chip bom">dia sem ninguém lá: −5</span></div>
<div class="fila" style="gap:6px"><span class="chip">{img('coracao')}vida 800</span><span class="chip">{img('ovelha')}sem caça, leva gado</span><span class="chip">alvo se irado: Pedra Funda</span></div>''', 480, 220, left='900px')
write('Dragao-A.dc.html', 'Dragão · Ficha: o que está fazendo, a Ira e o que a move', 1600, 900, frame(1600, 900, DR, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ Eventos mundiais: o aviso, a linha e a ficha
PH = lambda n, on: f'<span class="chip{" mel" if on else ""}">{n}</span>'
EV = (f'<div style="position:absolute;right:16px;top:64px;display:flex;flex-direction:column;gap:6px"><div class="av">{img("estrela", 24)}<span><b>Chuva de meteoros</b><br><span style="color:#C9B99C">sinais · em 2 dias · a leste</span></span><span class="chip">ver</span></div></div>'
      + win('Chuva de meteoros', 'estrela', f'''<div class="fila" style="gap:6px">{PH('sinais · 3 dias', True)}<span style="color:#C9B99C">▸</span>{PH('a queda · 1 noite', False)}<span style="color:#C9B99C">▸</span>{PH('o que fica', False)}</div>
<div style="display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:10px">
{sec('Já mudou', 'olho', '<div class="col" style="gap:6px"><span class="chip">riscos no céu à noite</span><span class="chip">animais agitados</span></div>')}
{sec('Vai acontecer', 'aviso', '<div class="col" style="gap:6px"><span class="chip alarme">3 regiões de queda</span><span class="chip alarme">o que estiver lá quebra</span><span class="chip bom">ferro-do-céu nas crateras</span></div>')}
{sec('Dá para fazer', 'martelo', '<div class="col" style="gap:6px"><span class="chip">tirar gente e estoque de lá</span><span class="chip">mandar um grupo depois</span><span class="chip mel">astrolábio: aviso mais cedo</span></div>')}</div>''', 940, 200,
            f'<span class="chip">{img("ampulheta")}em 2 dias</span><button type="button" class="btn">{img("mapa")}Ver no mapa</button>'))
write('Evento-A.dc.html', 'Evento mundial · Linha na pilha de avisos e a ficha em três fases', 1600, 900, frame(1600, 900, EV, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ Mapa: camada de ameaças
def region(x, y, w, h, c, extra=''):
    return f'<div style="position:absolute;left:{x}px;top:{y}px;width:{w}px;height:{h}px;background:{c};{extra}"></div>'

TH = (region(0, 0, 100, 600, '#5E8FA8') + region(620, 40, 260, 200, '#2F5A3A') + region(140, 60, 200, 150, '#D8E4EC') + region(700, 360, 220, 180, '#5A4A44')
      + region(180, 350, 200, 170, 'rgba(154,107,176,.55)') + region(150, 320, 260, 230, 'transparent', 'border:2px dashed #9A6BB0')
      + region(640, 300, 340, 280, 'transparent', 'border:2px dashed #FF4A3D') + region(560, 250, 60, 60, 'transparent', 'border:2px dashed #C9B99C')
      + f'<span class="pin" style="left:150px;top:300px">mancha · daqui a 10 dias</span><span class="pin al" style="left:200px;top:420px">{img("aviso-alarme")}raiz</span><span class="pin" style="left:330px;top:500px">{img("casa")}palafita</span>'
      + f'<span class="pin al" style="left:760px;top:430px">{img("fogueira")}ninho · Ira 45</span><span class="pin" style="left:650px;top:280px">território do dragão</span>'
      + f'<span class="pin" style="left:680px;top:120px;border-color:#A9C97A">{img("arvore")}floresta · Amiga</span><span class="pin" style="left:170px;top:110px">{img("neve")}maciço · frio 3</span>'
      + f'<span class="pin" style="left:520px;top:230px">{img("estrela")}queda em 2 dias</span><span class="pin" style="left:440px;top:330px;border-color:#F0C24F">{img("bandeira")}Pedra Mansa</span>')
MP = win('Mapa', 'mapa', f'''<div class="fila" style="gap:6px"><button type="button" class="chip" style="cursor:pointer">{img('estrada')}caminhos</button><button type="button" class="chip" style="cursor:pointer">{img('pessoas')}grupos fora</button><button type="button" class="chip mel" style="cursor:pointer">{img('aviso')}ameaças</button><button type="button" class="chip" style="cursor:pointer">{img('neve')}frio e calor</button><button type="button" class="chip" style="cursor:pointer">{img('minerio')}recursos</button></div>
<div class="mapa" style="height:570px">{TH}</div>''', 1040, 50)
write('Mapa-Ameacas-A.dc.html', 'Mapa · Camada de ameaças: mancha, dragão, floresta, frio e queda', 1600, 900, frame(1600, 900, MP, bottom_bar('')), css=CSS)
