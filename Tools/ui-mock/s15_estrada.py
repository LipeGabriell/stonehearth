from lib import *

# Real: H2-2 (carroça 24 pilhas; arreio 32; boi 40, 48 com arreio, 90% do passo; passo por trecho 2,6 / 2,1 / 1,6 / 1,0 / 0,8;
# sem condutor não parte; "falta rampa" / "falta ponte"; vão de ponte até 24; frente de obra: carroça, 2 a 4 moradores, material e comida),
# H2-3 (trecho conhecido; bando de 2 ou 3 de tocaia até 1 dia; escolta 0 a 3 por carroça; mandar ajuda viaja até o encontro),
# H2-6 (expedição: até 3 acompanhantes, provisões pela metade com caçador, meio dia no destino, perigo por dia fora, cura anula a ferida).
CSS = '''.sec{position:relative;height:14px;background:#2A2622;border:2px solid #3A2A22}
.sec i{position:absolute;left:0;top:0;bottom:0;background:#E2B45A}
.ret{width:40px;height:40px;display:grid;place-items:center;background:#7FB2C9;border:2px solid #3A2A22}
.rota{display:flex;height:16px;border:2px solid #3A2A22}
.rota i{display:block;height:100%}
.pil{width:26px;height:26px;border:2px solid #3A2A22;background:#2A2622;display:grid;place-items:center}
.pil.v{opacity:.35}
.lut{display:grid;grid-template-columns:24px 40px minmax(0,1fr) auto;gap:10px;align-items:center;padding:6px 10px;border-bottom:2px solid #3A2A22}
.lut:last-child{border-bottom:0}
.cx{width:20px;height:20px;border:2px solid #3A2A22;background:#2A2622;display:grid;place-items:center;color:#F0C24F;font:800 14px/14px Nunito,sans-serif}
.cx.on{background:#5A4334}
.mapa{position:relative;background:#4B6B3A;border:2px solid #3A2A22;overflow:hidden}
.pin{position:absolute;display:flex;align-items:center;gap:4px;padding:2px 6px;background:#3A2A22;border:2px solid #2A2622;font:800 11px/14px Nunito,sans-serif;color:#F3E9D2;white-space:nowrap}
.pin.al{border-color:#FF4A3D}
.pin.mel{border-color:#F0C24F}
'''

def sec(title, icon, body, extra=''):
    ex = f'<span class="extra">{extra}</span>' if extra else ''
    return f'<div class="secao"><div class="s-cab">{img(icon)}<b class="t-secao">{title}</b>{ex}</div>{body}</div>'

def bar(pct, color='#E2B45A', w=None):
    s = f'width:{w}px;display:inline-block' if w else 'flex:1'
    return f'<span class="sec" style="{s}"><i style="width:{pct}%;background:{color}"></i></span>'

# the route by stretches: road, trail, grass, ramp/forest, ford
STRETCH = [('#E2B45A', 34, 'estrada · 2,6'), ('#C9B99C', 18, 'trilha · 2,1'), ('#7BA05B', 26, 'campo · 1,6'), ('#5A7A44', 14, 'mata · 1,0'), ('#5E8FA8', 8, 'vau · 0,8')]
ROUTE = '<span class="rota" style="flex:1">' + ''.join(f'<i style="width:{w}%;background:{c}" title="{t}"></i>' for c, w, t in STRETCH) + '</span>'
LOAD = ''.join(f'<span class="pil" title="{t}">{img(ic)}</span>' for ic, t in [('tora', '20 toras'), ('tora', '12 toras'), ('pao', '15 pães'), ('pedra', '20 pedras'), ('picareta', '1 picareta')]) + ''.join('<span class="pil v"></span>' for _ in range(7))

def cart_mark(x, y):
    return f'<div style="position:absolute;left:{x}px;top:{y}px;width:70px;height:50px;border:2px solid #F0C24F;background:rgba(240,194,79,.18);display:grid;place-items:center">{img("caixote", 28)}</div>'

# ------------------------------------------------------------------ Carroça A: a sheet beside the cart
CA = f'''{cart_mark(960, 420)}<section class="janela" style="position:absolute;left:1060px;top:230px;width:500px">
<div class="j-topo"><h2 class="t-janela">{img('caixote', 24)}Carroça</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">
<div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="ret">{img('pessoa', 26)}</span><div class="col" style="gap:2px;flex:1"><b>Caetano</b><span class="mini">condutor</span></div>
<span class="chip mel" title="Com boi: 40 pilhas a 90% do passo">{img('ovelha')}boi</span><span class="chip" title="Arreio: +8 pilhas">arreio</span><button type="button" class="btn p">Trocar</button></div>
{sec('Carga', 'caixote', f'<div class="fila" style="gap:4px">{LOAD}</div>', '5 de 48')}
{sec('Caminho', 'estrada', f'<div class="col" style="gap:8px"><div class="fila" style="gap:8px;flex-wrap:nowrap"><b>Pedra Mansa</b>{ROUTE}<b>Pedra Funda</b></div><div class="fila" style="gap:6px"><span class="chip">620 blocos</span><span class="chip">{img("ampulheta")}5 h</span><span class="chip alarme" title="A patrulha viu uma carroça aqui">trecho conhecido</span></div></div>')}
{sec('Escolta', 'escudo', f'<div class="fila" style="gap:6px"><span class="chip">{img("pessoa")}Nina</span><span class="chip">{img("pessoa")}Ivo</span><button type="button" class="btn p">+ escolta</button></div>', '2 de 3')}
<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn">{img('olho')}Seguir</button><button type="button" class="btn">Chamar de volta</button></div></div></section>'''
write('Carroca-A.dc.html', 'Carroça · A · Ficha ao lado da carroça', 1600, 900, frame(1600, 900, CA, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ Carroça B: a row per cart, in a Transporte tab of Cidade
def cart_row(driver, frm, to, load, cap, state, cls='', esc='0 de 3'):
    return (f'<div class="lin" style="display:grid;grid-template-columns:150px minmax(0,1fr) 120px 110px 130px auto;gap:12px;align-items:center">'
            f'<span class="fila" style="gap:6px;flex-wrap:nowrap">{img("pessoa")}<b>{driver}</b></span>'
            f'<span class="fila" style="gap:8px;flex-wrap:nowrap"><span class="mini">{frm}</span>{ROUTE}<span class="mini">{to}</span></span>'
            f'<span class="fila" style="gap:6px;flex-wrap:nowrap">{bar(100 * load // cap, w=60)}<b>{load}/{cap}</b></span>'
            f'<span class="chip">{img("escudo")}{esc}</span><span class="chip {cls}">{state}</span><button type="button" class="btn p ico" title="Ir até lá" aria-label="Ir até lá">{img("olho")}</button></div>')

TABS = ''.join(f'<button type="button" class="aba{" on" if n == "Transporte" else ""}">{img(ic)}{n}</button>' for n, ic in
               [('Geral', 'bandeira'), ('Travando', 'aviso'), ('Estoque', 'caixote'), ('Transporte', 'estrada'), ('Metas', 'estrela'), ('Diário', 'livro')])
CB = f'''<section class="janela" style="position:absolute;left:50%;top:60px;transform:translateX(-50%);width:1120px">
<div class="j-topo"><h2 class="t-janela">{img('bandeira', 24)}Cidade</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-abas">{TABS}</div><div class="j-corpo" style="display:flex;flex-direction:column;gap:18px">
{sec('Carroças', 'caixote', '<div class="inset">' + cart_row('Caetano', 'Pedra Mansa', 'Pedra Funda', 5, 48, 'na estrada · 5 h', '', '2 de 3') + cart_row('Lia', 'Pedra Mansa', 'Vila do Rio', 18, 24, 'trecho conhecido', 'alarme') + cart_row('sem condutor', 'Pedra Mansa', '—', 0, 24, 'parada', 'alarme') + '</div>', '3 de 3')}
{sec('Caminhos', 'estrada', f'<div class="fila" style="gap:6px"><span class="chip alarme">{img("aviso")}falta ponte · rio a leste</span><span class="chip mel">frente de obra · rampa · 40%</span><span class="chip">trilha nova · norte</span></div>')}
</div></section>'''
write('Carroca-B.dc.html', 'Carroça · B · Aba Transporte da Cidade: uma linha por carroça', 1600, 900, frame(1600, 900, CB, bottom_bar('cidade')), css=CSS)

# ------------------------------------------------------------------ Falta rampa / ponte, and the road crew
GAP = f'''<div style="position:absolute;left:700px;top:0;width:60px;height:900px;background:#5E8FA8;transform:skewX(-6deg)"></div>
<div style="position:absolute;left:560px;top:430px;width:120px;height:14px;background:#E2B45A"></div>
<div style="position:absolute;left:680px;top:420px;width:110px;height:34px;border:2px dashed #F0C24F;background:rgba(240,194,79,.2)"></div>
<div style="position:absolute;left:790px;top:430px;width:140px;height:14px;background:#E2B45A;opacity:.4"></div>
<div class="hud" style="position:absolute;left:640px;top:330px;padding:8px 10px;display:flex;flex-direction:column;gap:6px;border-color:#FF4A3D">
<span class="fila" style="gap:6px;flex-wrap:nowrap">{img('aviso-alarme', 20)}<b>Falta ponte</b><span class="chip">vão de 6</span></span>
<span class="fila" style="gap:6px">{custo('tora', 14)}{custo('pedra', 4)}<button type="button" class="btn pri">{img('martelo')}Construir</button></span></div>'''
write('Caminho-A.dc.html', 'Falta ponte · Marca no lugar, com o custo e construir', 1600, 900, frame(1600, 900, GAP, bottom_bar('construir')), css=CSS)

CREW = f'''<div style="position:absolute;left:700px;top:0;width:60px;height:900px;background:#5E8FA8;transform:skewX(-6deg)"></div>
<div style="position:absolute;left:680px;top:420px;width:110px;height:34px;border:2px solid #F0C24F;background:rgba(240,194,79,.2)"></div>
<section class="janela" style="position:absolute;left:820px;top:300px;width:420px">
<div class="j-topo"><h2 class="t-janela">{img('martelo', 24)}Frente de obra · ponte</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:12px">
<div class="fila" style="gap:10px;flex-wrap:nowrap">{img('martelo', 24)}{bar(40, '#F0C24F')}<b>40%</b><span class="chip">{img('ampulheta')}2 h</span></div>
<div class="fila" style="gap:6px"><span class="chip">{img('pessoa')}Bento</span><span class="chip">{img('pessoa')}Feliciano</span><span class="chip">{img('pessoa')}Lia</span><button type="button" class="btn p" title="Até 4">+</button></div>
<div class="fila" style="gap:6px">{custo('tora', '8 de 14')}{custo('pedra', '4 de 4')}{custo('pao', 6)}</div>
<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn">{img('olho')}Seguir</button><button type="button" class="btn alarme">Parar a obra</button></div></div></section>'''
write('Frente-Obra-A.dc.html', 'Frente de obra · Ficha ao lado da obra: gente, material, comida', 1600, 900, frame(1600, 900, CREW, bottom_bar('construir')), css=CSS)

# ------------------------------------------------------------------ Emboscada: the warning and the help
def fighter(name, where, on=True):
    return (f'<div class="lut"><span class="cx{" on" if on else ""}">{"✓" if on else ""}</span><span class="ret">{img("pessoa", 26)}</span><b>{name}</b><span class="chip">{where}</span></div>')

EA = f'''{cart_mark(760, 420)}<div style="position:absolute;left:50%;top:16px;transform:translateX(-50%);width:860px">
<div class="faixa-alarme"><div class="selo">{img('sino-alarme', 32)}</div><div class="col" style="gap:6px;flex:1"><span class="tt">Carroça emboscada · 3 orcs</span>
<span class="fila" style="gap:6px"><span class="chip">{img('escudo')}escolta 2</span><span class="chip">{img('caixote')}5 pilhas</span><span class="chip">{img('ovelha')}boi</span></span></div>
<div class="col" style="gap:6px"><button type="button" class="btn alarme" title="Bento e Laura · 25 min">{img('espadas')}Ajuda de Pedra Mansa · 2</button><button type="button" class="btn alarme" title="Lia · 10 min">{img('espadas')}Ajuda de Pedra Funda · 1</button></div>
<button type="button" class="btn">{img('olho')}Ver</button></div></div>'''
write('Emboscada-A.dc.html', 'Emboscada · A · Aviso com um botão de ajuda por lugar', 1600, 900, frame(1600, 900, EA, bottom_bar('defesa', alarm=True), top_clock=''), css=CSS)

EB = f'''{cart_mark(160, 420)}<section class="janela" style="position:absolute;left:50%;top:110px;transform:translateX(-50%);width:620px">
<div class="j-topo" style="background:#7A2A22"><h2 class="t-janela">{img('sino-alarme', 24)}Carroça emboscada</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">
<div class="fila" style="gap:6px"><span class="chip">{img('espadas')}3 orcs</span><span class="chip">{img('escudo')}escolta 2</span><span class="chip">{img('caixote')}5 pilhas</span><span class="chip">{img('ovelha')}boi</span></div>
{sec('Ajuda', 'pessoas', '<div class="inset">' + fighter('Lia', 'Pedra Funda · 10 min') + fighter('Bento', 'Pedra Mansa · 25 min') + fighter('Laura', 'Pedra Mansa · 25 min', False) + '</div>', '2 de 3')}</div>
<div class="j-rodape" style="display:flex;justify-content:space-between;gap:12px"><button type="button" class="btn">{img('olho')}Ver</button><button type="button" class="btn alarme">{img('espadas')}Mandar · 2</button></div></section>'''
write('Emboscada-B.dc.html', 'Emboscada · B · Janela que pausa: escolher quem vai, com o tempo de cada um', 1600, 900, frame(1600, 900, EB, bottom_bar('defesa', alarm=True)), css=CSS)

# ------------------------------------------------------------------ Mapa: groups on the road, the known stretch
def region(x, y, w, h, c):
    return f'<div style="position:absolute;left:{x}px;top:{y}px;width:{w}px;height:{h}px;background:{c}"></div>'

MAPA = (region(0, 0, 120, 620, '#5E8FA8') + region(260, 60, 220, 150, '#42603A') + region(700, 380, 260, 170, '#42603A') + region(560, 40, 180, 120, '#6B6A5F')
        + '<svg style="position:absolute;inset:0" width="1000" height="620"><polyline points="300,420 420,400 520,330 640,300 760,220" fill="none" stroke="#E2B45A" stroke-width="6"/>'
          '<polyline points="520,330 560,330 600,315" fill="none" stroke="#FF4A3D" stroke-width="10"/><polyline points="300,420 380,500 520,540" fill="none" stroke="#C9B99C" stroke-width="4" stroke-dasharray="8 6"/></svg>'
        + f'<span class="pin mel" style="left:250px;top:426px">{img("bandeira")}Pedra Mansa</span><span class="pin" style="left:770px;top:196px">{img("placa")}Pedra Funda</span>'
        + f'<span class="pin" style="left:420px;top:366px">{img("caixote")}Caetano · 5 h</span><span class="pin al" style="left:540px;top:280px">{img("aviso-alarme")}trecho conhecido</span>'
        + f'<span class="pin" style="left:400px;top:510px">{img("pessoas")}expedição · 3</span><span class="pin al" style="left:830px;top:440px">{img("espada")}acampamento</span>')
MA = f'''<section class="janela" style="position:absolute;left:50%;top:50px;transform:translateX(-50%);width:1080px">
<div class="j-topo"><h2 class="t-janela">{img('mapa', 24)}Mapa</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:10px">
<div class="fila" style="gap:6px"><button type="button" class="chip mel" style="cursor:pointer">{img('estrada')}caminhos</button><button type="button" class="chip mel" style="cursor:pointer">{img('pessoas')}grupos fora</button><button type="button" class="chip mel" style="cursor:pointer">{img('aviso')}perigos</button><button type="button" class="chip" style="cursor:pointer">{img('minerio')}recursos</button></div>
<div class="mapa" style="height:570px">{MAPA}</div></div></section>'''
write('Mapa-Grupos-A.dc.html', 'Mapa · Grupos na estrada, carroças e trecho conhecido', 1600, 900, frame(1600, 900, MA, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ Expedição
def comp(name, trade, on=True, lead=False):
    tag = '<span class="chip mel">guia</span>' if lead else f'<span class="chip">{trade}</span>'
    return f'<div class="lut"><span class="cx{" on" if on else ""}">{"✓" if on else ""}</span><span class="ret">{img("pessoa", 26)}</span><b>{name}</b>{tag}</div>'

MINI = (region(0, 0, 60, 300, '#5E8FA8') + region(240, 40, 150, 110, '#6B6A5F')
        + '<svg style="position:absolute;inset:0" width="440" height="300"><polyline points="90,230 180,190 260,120 320,90" fill="none" stroke="#C9B99C" stroke-width="4" stroke-dasharray="8 6"/></svg>'
        + f'<span class="pin mel" style="left:50px;top:236px">{img("bandeira")}vila</span><span class="pin" style="left:300px;top:60px">{img("minerio")}Maciço gelado</span>')
XA = f'''<section class="janela" style="position:absolute;left:50%;top:80px;transform:translateX(-50%);width:980px">
<div class="j-topo"><h2 class="t-janela">{img('mapa', 24)}Expedição</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:grid;grid-template-columns:440px minmax(0,1fr);gap:20px;align-items:start">
<div class="col" style="gap:10px"><div class="mapa" style="height:300px">{MINI}</div>
<div class="fila" style="gap:6px"><span class="chip">1 180 blocos</span><span class="chip">{img('ampulheta')}2 dias fora</span><span class="chip alarme" title="Por dia fora: ferida ou morte">perigo 18% ao dia</span></div></div>
<div class="col" style="gap:16px">{sec('Quem vai', 'pessoas', '<div class="inset">' + comp('Jonas', 'Cartógrafo', True, True) + comp('Nina', 'Guarda') + comp('Davi', 'Caçador') + comp('Rita', 'Trabalhador', False) + '</div>', '1 + 2 de 3')}
{sec('Leva', 'bolsa', f'<div class="fila" style="gap:6px">{custo("pao", 6)}<span class="chip bom" title="Com caçador, metade das provisões">caçador · metade</span>{custo("vaso", 3, tip="Uma dose de cura por pessoa anula a ferida")}</div>')}
{sec('Traz', 'presente', f'<div class="fila" style="gap:6px"><span class="chip">{img("mapa")}regiões do caminho</span><span class="chip">{img("minerio")}pilhas do lugar</span></div>')}</div></div>
<div class="j-rodape" style="display:flex;justify-content:flex-end"><button type="button" class="btn pri">{img('mapa')}Partir · 3</button></div></section>'''
write('Expedicao-A.dc.html', 'Expedição · A · Uma janela: destino, quem vai, o que leva', 1600, 900, frame(1600, 900, XA, bottom_bar('')), css=CSS)

XB = f'''<section class="janela" style="position:absolute;left:50%;top:50px;transform:translateX(-50%);width:1080px">
<div class="j-topo"><h2 class="t-janela">{img('mapa', 24)}Mapa</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo"><div class="mapa" style="height:600px">{MAPA}
<div class="hud" style="position:absolute;left:560px;top:20px;width:300px;padding:10px;display:flex;flex-direction:column;gap:8px;box-sizing:border-box;border-color:#F0C24F">
<span class="fila" style="gap:6px;flex-wrap:nowrap">{img('minerio', 20)}<b>Maciço gelado</b></span>
<span class="fila" style="gap:6px"><span class="chip">{img('ampulheta')}2 dias</span><span class="chip alarme">perigo 18%</span></span>
<span class="fila" style="gap:4px"><span class="chip mel">{img('pessoa')}Jonas</span><span class="chip">{img('pessoa')}Nina</span><span class="chip">{img('pessoa')}Davi</span><button type="button" class="btn p">+</button></span>
<span class="fila" style="gap:6px">{custo('pao', 6)}{custo('vaso', 3)}</span>
<button type="button" class="btn pri">{img('mapa')}Partir · 3</button></div></div></div></section>'''
write('Expedicao-B.dc.html', 'Expedição · B · No próprio mapa: clicar no lugar abre o cartão', 1600, 900, frame(1600, 900, XB, bottom_bar('')), css=CSS)
