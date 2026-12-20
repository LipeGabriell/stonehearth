from lib import *

# Real (specs ainda não implementadas): H3-1 (carta: 6 moradores, 3 casas, comida para 5 dias, 2 oficinas, 10 entregas, humor 0,6, 15 dias,
# mesa do prefeito, vila principal no nível Vila; diretrizes Crescer / Produzir / Defender / Manter; lotes com planta; imposto 2 moedas por
# adulto por dia, até 100 se desligada), H3-2 (chefe e temperamento; faixas Rivais / Desconfiados / Cordiais / Amigos / tratado 0,6 / aliança 0,8;
# enviado espera 6 h; guerra sem volta), H3-3 (postura com ação própria; caminhos: 3 de 5; governo com ação; reforma: 3 dias, a cada 30).
CSS = '''button.lin{background:transparent;border:0;border-top:2px solid rgba(201,185,156,.14)}
.sec{position:relative;height:14px;background:#2A2622;border:2px solid #3A2A22}
.sec i{position:absolute;left:0;top:0;bottom:0;background:#E2B45A}
.sec .m{position:absolute;top:-4px;bottom:-4px;width:2px;background:#F3E9D2}
.ret{width:40px;height:40px;display:grid;place-items:center;background:#7FB2C9;border:2px solid #3A2A22}
.op{display:flex;flex-direction:column;gap:6px;align-items:flex-start;padding:10px;background:#2A2622;border:2px solid #3A2A22;color:#F3E9D2;font:800 13px/16px Nunito,sans-serif;text-align:left;cursor:pointer}
.op.on{outline:3px solid #F0C24F;outline-offset:-3px}
.op.no{opacity:.5}
.rq{display:grid;grid-template-columns:24px minmax(0,1fr) auto;gap:10px;align-items:center;padding:6px 10px;border-top:2px solid rgba(201,185,156,.14)}
.rq:first-child{border-top:0}
.dc{display:grid;grid-template-columns:64px minmax(0,1fr);gap:8px;padding:5px 10px;border-top:2px solid rgba(201,185,156,.14);font:700 12px/16px Nunito,sans-serif}
.dc:first-child{border-top:0}
.rel{position:relative;height:22px;display:flex;border:2px solid #3A2A22}
.rel span{display:grid;place-items:center;font:800 10px/1 Nunito,sans-serif;color:#2A2622}
.rel .m{position:absolute;top:-6px;bottom:-6px;width:4px;background:#F3E9D2;border:1px solid #2A2622}
'''

def sec(title, icon, body, extra=''):
    ex = f'<span class="extra">{extra}</span>' if extra else ''
    return f'<div class="secao"><div class="s-cab">{img(icon)}<b class="t-secao">{title}</b>{ex}</div>{body}</div>'

def bar(pct, color='#E2B45A', w=None, mark=None):
    m = f'<span class="m" style="left:{mark}%"></span>' if mark else ''
    s = f'width:{w}px;display:inline-block' if w else 'flex:1'
    return f'<span class="sec" style="{s}"><i style="width:{pct}%;background:{color}"></i>{m}</span>'

def win(title, icon, body, w=980, top=60, foot='', red=False):
    f = f'<div class="j-rodape" style="display:flex;justify-content:space-between;gap:12px;align-items:center">{foot}</div>' if foot else ''
    st = ' style="background:#7A2A22"' if red else ''
    return (f'<section class="janela" style="position:absolute;left:50%;top:{top}px;transform:translateX(-50%);width:{w}px"><div class="j-topo"{st}><h2 class="t-janela">{img(icon, 24)}{title}</h2>'
            f'<button type="button" class="btn-fechar" aria-label="Fechar">×</button></div><div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">{body}</div>{f}</section>')

# ------------------------------------------------------------------ Carta de cidade: what the post still lacks
def rq(icon, name, val, ok=True):
    tag = f'<span class="chip bom">{val}</span>' if ok else f'<span class="chip alarme">{val}</span>'
    return f'<div class="rq">{img(icon)}<b>{name}</b>{tag}</div>'

REQ = (rq('pessoas', 'Moradores', '6 de 6') + rq('casa', 'Casas', '3 de 3') + rq('pao', 'Comida própria', '7 dias') + rq('martelo', 'Oficinas com gente', '1 de 2', False)
       + rq('caixote', 'Entregas à vila', '6 de 10', False) + rq('coracao', 'Humor', '0,64') + rq('sol', 'Dias de posto', '11 de 15', False) + rq('mesa', 'Mesa do prefeito', 'falta', False))
CARTA = win('Pedra Funda · carta de cidade', 'placa', sec('Para virar cidade', 'estrela', f'<div class="inset">{REQ}</div>', '4 de 8'), 620, 110,
            f'<span class="chip">{img("bandeira")}vila principal: Vila</span><button type="button" class="btn pri" disabled>Conceder a carta</button>')
write('Carta-A.dc.html', 'Carta de cidade · O que o posto já tem e o que falta', 1600, 900, frame(1600, 900, CARTA, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ Ficha da cidade
def directive(name, gives, does, on=False):
    return f'<button type="button" class="op{" on" if on else ""}"><b style="font-size:15px">{name}</b><span class="chip">{img("pessoa")}{gives}</span><span class="chip bom">{does}</span></button>'

DIRS = (directive('Crescer', 'Lavrador, Construtor', 'uma casa a mais') + directive('Produzir', 'ofício vago', 'produto em fila', True)
        + directive('Defender', 'Guarda · 1 a cada 4', 'uma arma por miliciano') + directive('Manter', 'Trabalhador', '—'))
DEC = ''.join(f'<div class="dc"><span class="chip info">{d}</span><span>{t}</span></div>' for d, t in
              [('hoje', 'Deu a Rita o ofício de Tecelã'), ('hoje', 'Pôs 4 tecidos na fila'), ('ontem', 'Planejou uma casa no lote 2'), ('ontem', 'Convocou a milícia · 2'), ('dia 40', 'Mandou 12 tecidos para a capital')])
MAYOR = (f'<div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="ret">{img("pessoa", 26)}</span><div class="col" style="gap:2px;flex:1"><b>Jonas Prado</b><span class="mini">prefeito · Mente 6</span></div>'
         f'<button type="button" class="btn p">Trocar</button></div>')
CITY_A = win('Pedra Funda · cidade', 'casa', f'''<div style="display:grid;grid-template-columns:minmax(0,1.3fr) minmax(0,1fr);gap:20px;align-items:start">
<div class="col" style="gap:14px">{MAYOR}{sec('Diretriz', 'estrela', f'<div style="display:grid;grid-template-columns:1fr 1fr;gap:8px">{DIRS}</div>')}
{sec('Produto da cidade', 'tecido', f'<div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="chip mel">{img("tecido")}Tecido</span><button type="button" class="btn p">Trocar</button></div>')}</div>
<div class="col" style="gap:14px">
<div class="fila" style="gap:6px"><span class="chip bom">{img("estrada")}ligada</span><span class="chip">{img("pessoas")}9 moradores</span><span class="chip" title="2 moedas por adulto por dia; chega com a carroça">{img("moedas")}cofre 34</span><span class="chip mel">{img("casa")}2 lotes livres</span></div>
{sec('O prefeito fez', 'livro', f'<div class="inset">{DEC}</div>')}</div></div>''', 1040, 70,
             f'<button type="button" class="btn">{img("olho")}Ir até lá</button><button type="button" class="btn">{img("casa")}Marcar lote</button>')
write('Cidade-A.dc.html', 'Cidade · A · Janela: prefeito, diretriz, produto e o que ele fez', 1600, 900, frame(1600, 900, CITY_A, bottom_bar('')), css=CSS)

CITY_B = f'''<div style="position:absolute;left:520px;top:260px;width:420px;height:340px;border:2px dashed #F0C24F;background:rgba(240,194,79,.10)"></div>
<div style="position:absolute;left:560px;top:300px;width:90px;height:70px;border:2px dashed #7FB2C9;background:rgba(127,178,201,.2)"></div><div style="position:absolute;left:680px;top:300px;width:90px;height:70px;border:2px dashed #7FB2C9;background:rgba(127,178,201,.2)"></div>
<section class="janela" style="position:absolute;left:980px;top:150px;width:460px"><div class="j-topo"><h2 class="t-janela">{img('casa', 24)}Pedra Funda · cidade</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:12px">{MAYOR}
<div class="seg"><button type="button">Crescer</button><button type="button" class="on">Produzir</button><button type="button">Defender</button><button type="button">Manter</button></div>
<div class="fila" style="gap:6px"><span class="chip">{img("pessoa")}ofício vago</span><span class="chip bom">produto em fila</span><span class="chip mel">{img("tecido")}Tecido ▾</span></div>
<div class="fila" style="gap:6px"><span class="chip bom">{img("estrada")}ligada</span><span class="chip">{img("moedas")}cofre 34</span><span class="chip mel">{img("casa")}2 lotes livres</span></div>
<div class="inset">{DEC}</div>
<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn">{img("casa")}Marcar lote</button></div></div></section>'''
write('Cidade-B.dc.html', 'Cidade · B · Ficha ao lado da cidade, com os lotes à vista', 1600, 900, frame(1600, 900, CITY_B, bottom_bar('')), css=CSS)

LOTE = f'''<div style="position:absolute;left:520px;top:240px;width:460px;height:380px;border:2px dashed #F0C24F;background:rgba(240,194,79,.08)"></div>
<div style="position:absolute;left:600px;top:320px;width:120px;height:100px;border:2px solid #7FB2C9;background:rgba(127,178,201,.3);display:grid;place-items:center">{img('casa', 36)}</div>
<div class="hud" style="position:absolute;left:730px;top:320px;padding:6px 10px;display:flex;gap:6px;align-items:center"><span class="chip bom">cabe</span><span class="chip">Casa de 2 camas</span>{tecla('R')}</div>
<div style="position:absolute;left:800px;top:480px;width:120px;height:100px;border:2px solid #FF4A3D;background:rgba(255,74,61,.25);display:grid;place-items:center">{img('casa', 36)}</div>
<div class="hud" style="position:absolute;left:930px;top:480px;padding:6px 10px;border-color:#FF4A3D"><span class="chip alarme">chão desce 3 blocos</span></div>
<div class="hud-mad" style="position:absolute;left:50%;bottom:120px;transform:translateX(-50%);padding:10px 14px;display:flex;gap:8px;align-items:center">{img('casa', 24)}<b>Lote</b>
{''.join(f'<button type="button" class="chip{" mel" if i == 0 else ""}" style="cursor:pointer">{n}</button>' for i, n in enumerate(['Casa de 2 camas', 'Casa de 4 camas', 'Oficina', 'Celeiro']))}</div>'''
write('Lote-A.dc.html', 'Lote · Planta fantasma no cursor, com o motivo de recusa', 1600, 900, frame(1600, 900, LOTE, bottom_bar('zonas')), css=CSS)

def share(name, pts, pct, tag='', cls=''):
    t = f'<span class="chip {cls}">{tag}</span>' if tag else ''
    return f'<div class="fila" style="gap:10px;flex-wrap:nowrap"><b style="width:120px">{name}</b>{bar(pct)}<b style="width:44px;text-align:right">{pts}</b>{t}</div>'

CAP = win('Pedra Mansa · Capital', 'coroa', sec('Pontos', 'estrela', f'<div class="col" style="gap:8px">{share("Pedra Mansa", 412, 62)}{share("Pedra Funda", 180, 27, "cidade", "bom")}{share("Vau do Norte", 70, 11, "desligada · sem carroça", "alarme")}</div>', '662 · Cidade em 800')
          + f'<div class="fila" style="gap:6px"><span class="chip">{img("moedas")}imposto a caminho · 34</span><span class="chip alarme">{img("moedas")}parado em Vau do Norte · 58 de 100</span></div>', 760, 170)
write('Capital-A.dc.html', 'Capital · De onde vêm os pontos e o imposto', 1600, 900, frame(1600, 900, CAP, bottom_bar('cidade')), css=CSS)

# ------------------------------------------------------------------ Vizinhos
BANDS = [('#C8201A', 15, 'Rivais'), ('#E2735A', 15, 'Desconfiados'), ('#C9B99C', 28, 'Cordiais'), ('#A9C97A', 12, 'Amigos'), ('#7BA05B', 10, 'Tratado'), ('#F0C24F', 20, 'Aliança')]
REL = '<div class="rel">' + ''.join(f'<span style="width:{w}%;background:{c}">{n}</span>' for c, w, n in BANDS) + '<span class="m" style="left:63%"></span></div>'
CHIEF = (f'<div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="ret" style="background:#C9B8E8">{img("pessoa", 26)}</span><div class="col" style="gap:2px;flex:1"><b>Helena da Ponte</b><span class="mini">chefe de Vila do Rio</span></div>'
         f'<span class="chip mel" title="Perdas de relação ×1,5; presente vale em dobro">Orgulhosa</span></div>')

def prop(icon, name, gives, cost='', off=''):
    d = f' disabled title="{off}"' if off else ''
    tag = f'<span class="chip alarme">{off}</span>' if off else f'<span class="chip bom">{gives}</span>'
    c = f'<span class="chip">{cost}</span>' if cost else ''
    return f'<button type="button" class="op{" no" if off else ""}"{d}><span class="fila" style="gap:8px;flex-wrap:nowrap">{img(icon, 24)}{name}</span><span class="fila" style="gap:6px">{tag}{c}</span></button>'

PROPS = (prop('livro', 'Tratado', 'preços melhores · ajuda') + prop('escudo', 'Aliança', '', off='tratado há 7 dias') + prop('moedas', 'Pagar o foro', 'queixa some', '30 moedas')
         + prop('presente', 'Presente', 'relação em dobro', 'por carroça'))
VZ_A = win('Vila do Rio', 'barraca', f'''{CHIEF}{REL}
<div class="fila" style="gap:6px"><span class="chip bom">Amigos · 0,44</span><span class="chip">hospedam seus viajantes</span><span class="chip">avisam de orcs</span><span class="chip alarme">queixa de terra · −0,02 ao dia</span><span class="chip" title="Negociar com eles custa relação aqui">rixa com Vau Alto</span></div>
<div style="display:grid;grid-template-columns:minmax(0,1.2fr) minmax(0,1fr);gap:20px;align-items:start">
{sec('Propor', 'livro', f'<div style="display:grid;grid-template-columns:1fr 1fr;gap:8px">{PROPS}</div>')}
{sec('Quem leva', 'pessoa', f'<div class="col" style="gap:8px"><div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="ret">{img("pessoa", 26)}</span><div class="col" style="gap:2px;flex:1"><b>Olga</b><span class="mini">Compaixão 64</span></div><span class="chip bom">+0,05</span></div><div class="fila" style="gap:6px"><span class="chip">{img("ampulheta")}ida e volta · 9 h</span><button type="button" class="btn p">Trocar</button></div></div>')}</div>''', 1000, 60,
           f'<button type="button" class="btn">{img("moedas")}Comércio</button><button type="button" class="btn pri">Mandar · Tratado</button>')
write('Vizinho-A.dc.html', 'Vila vizinha · A · Chefe, relação em faixas, propostas e quem leva', 1600, 900, frame(1600, 900, VZ_A, bottom_bar('vizinhos')), css=CSS)

FOLK = ''.join(f'<span class="col" style="gap:2px;align-items:center"><span class="ret" style="background:#C9B8E8">{img("pessoa", 26)}</span><span class="mini">{n}</span><span class="mini">{t}</span></span>' for n, t in [('Fernando', 'padeiro'), ('Marta', 'tecelã'), ('Tomé', 'guarda'), ('Inês', 'mercadora')])
VZ_B = win('Vila do Rio', 'barraca', f'''<div style="display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr);gap:20px;align-items:start">
<div class="col" style="gap:14px">{CHIEF}{sec('Gente de lá', 'pessoas', f'<div class="fila" style="gap:12px">{FOLK}</div>')}
{sec('Vende', 'moedas', f'<div class="fila" style="gap:6px"><span class="chip">{img("pao")}Pão · Fernando</span><span class="chip">{img("tecido")}Tecido · Marta</span></div>')}</div>
<div class="col" style="gap:14px">{REL}<div class="fila" style="gap:6px"><span class="chip bom">Amigos · 0,44</span><span class="chip alarme">queixa de terra</span><span class="chip">rixa com Vau Alto</span></div>
{sec('Propor', 'livro', f'<div class="col" style="gap:8px">{PROPS}</div>')}</div></div>''', 1000, 50, f'<span class="chip">{img("pessoa")}leva: Olga · +0,05</span><button type="button" class="btn pri">Mandar · Tratado</button>')
write('Vizinho-B.dc.html', 'Vila vizinha · B · A gente de lá com rosto e ofício, ao lado da relação', 1600, 900, frame(1600, 900, VZ_B, bottom_bar('vizinhos')), css=CSS)

def ans(name, gives, cost, cls=''):
    return f'<button type="button" class="op"><b style="font-size:15px">{name}</b><span class="fila" style="gap:6px"><span class="chip {cls}">{gives}</span><span class="chip">{cost}</span></span></button>'

PRO = win('Enviado de Vila do Rio', 'barraca', f'''<div class="fila" style="gap:10px;flex-wrap:nowrap"><span class="ret" style="background:#C9B8E8;width:56px;height:56px">{img("pessoa", 36)}</span>
<div class="col" style="gap:4px;flex:1"><b style="font:800 20px/24px 'Baloo 2',sans-serif;color:#F0C24F">Queixa de terra</b><span class="fila" style="gap:6px"><span class="chip">o posto Vau do Norte</span><span class="chip">{img("ampulheta")}espera 6 h</span></span></div></div>
<div style="display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:10px">{ans('Pagar o foro', 'relação 0', '30 moedas', 'bom')}{ans('Dividir', 'relação 0', 'metade do que o posto colhe', 'bom')}{ans('Ignorar', '−0,02 ao dia', 'ultimato em 10 dias', 'alarme')}</div>''', 820, 190,
          f'<span class="chip mel">Helena · Orgulhosa · perdas ×1,5</span><button type="button" class="btn">Responder depois</button>')
write('Proposta-A.dc.html', 'Enviado · A proposta, as respostas e o que cada uma custa e dá', 1600, 900, frame(1600, 900, PRO, bottom_bar('vizinhos')), css=CSS)

WAR = win('Isto é guerra com Vila do Rio', 'espadas', f'''<div class="fila" style="gap:6px;justify-content:center"><span class="chip alarme">sem volta</span><span class="chip alarme">sem mascate, enviado nem tratado</span><span class="chip alarme">mandam ataques</span><span class="chip alarme">podem tomar o estandarte</span></div>
<div class="fila" style="gap:6px;justify-content:center"><span class="chip">{img("espadas")}lá: 6 guardas</span><span class="chip">aliada deles: Vau Alto</span></div>''', 720, 280,
          '<button type="button" class="btn">Cancelar a ordem</button><button type="button" class="btn alarme">Atacar</button>', red=True)
write('Guerra-A.dc.html', 'Guerra · Confirmação antes da primeira ordem de ataque', 1600, 900, frame(1600, 900, WAR, bottom_bar('vizinhos')), css=CSS)

# ------------------------------------------------------------------ Governo e caminhos
def stance(name, mult, action, cd, on=False):
    return (f'<div class="op{" on" if on else " no"}"><b style="font-size:15px">{name}</b><span class="chip">{mult}</span>'
            f'<span class="fila" style="gap:6px"><span class="chip bom">{action}</span><span class="chip">{cd}</span></span></div>')

DECR = ''.join(f'<button type="button" class="op"><b>{n}</b><span class="chip bom">{g}</span><span class="chip alarme">{c}</span></button>' for n, g, c in
               [('Mutirão', 'todos nas obras', 'humor −5 · oficinas param'), ('Racionamento', 'comida −25%', 'humor −8'), ('Recrutamento', 'milícia +0,5 · sem vigília', 'depois, 1 dia −20%'), ('Festa do reino', 'humor +10', '40 moedas · 20 comida')])
GOV = win('Governo', 'coroa', f'''<div style="display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.4fr);gap:20px;align-items:start">
<div class="col" style="gap:14px">{sec('Postura', 'escudo', '<div class="col" style="gap:8px">' + stance('Fortaleza', 'ataques mais raros', 'Treino da milícia', '1 h por dia', True) + stance('Pacífica', 'amizade maior', 'Tributo aos orcs', 'a cada 6 dias') + stance('Mercante', 'preços melhores', 'Feira', 'em 2 dias') + '</div>', 'sem troca')}</div>
<div class="col" style="gap:14px">{sec('Reinado', 'coroa', f'<div class="fila" style="gap:6px"><span class="chip">vitória rende mais relação</span><span class="chip mel">decreto livre</span></div>', 'desde o dia 30')}
{sec('Decreto', 'livro', f'<div style="display:grid;grid-template-columns:1fr 1fr;gap:8px">{DECR}</div>', '2 dias · depois 5 de espera')}</div></div>''', 1080, 60,
          f'<span class="chip" title="3 dias de Tempos incertos: humor −8, sem ação de governo">Reforma · 3 dias de humor −8</span><button type="button" class="btn" disabled title="Só 30 dias depois da última escolha">Reforma em 12 dias</button>')
write('Governo-A.dc.html', 'Governo · Postura com a ação dela, governo em uso e os decretos', 1600, 900, frame(1600, 900, GOV, bottom_bar('cidade')), css=CSS)

def path(icon, name, eff, st):
    cls = {'on': ' on', 'free': '', 'no': ' no'}[st]
    tag = {'on': '<span class="chip bom">escolhido</span>', 'free': '<span class="chip mel">escolher</span>', 'no': ''}[st]
    return f'<button type="button" class="op{cls}" style="width:190px">{img(icon, 32)}<b style="font-size:15px">{name}</b>{"".join(f"<span class=\"chip\">{e}</span>" for e in eff)}{tag}</button>'

PATHS = win('Caminhos', 'estrada', f'''<div class="fila" style="gap:10px;flex-wrap:nowrap;align-items:stretch;justify-content:center">
{path('coracao', 'Aconchego', ['humor maior'], 'on')}{path('martelo', 'Ofício', ['oficinas mais rápidas'], 'on')}{path('moedas', 'Comércio', ['preços melhores'], 'free')}
{path('escudo', 'Bastião', ['aviso 3 h antes', 'vigília só após 8 h', 'portas +25%'], 'free')}{path('placa', 'Expansão', ['4 assentamentos', 'carta em 10 dias', 'trilha +50%'], 'free')}</div>''', 1080, 200,
            f'<span class="chip mel">falta 1 de 3</span><span class="chip">próxima escolha: no título Cidade</span>')
write('Caminhos-A.dc.html', 'Caminhos · Os cinco, os escolhidos e quantos faltam', 1600, 900, frame(1600, 900, PATHS, bottom_bar('cidade')), css=CSS)
