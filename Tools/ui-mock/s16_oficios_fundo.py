from lib import *

# Real: H2-6 (milícia por assentamento: marcados, armados, sem arma; lança e funda no suporte; Vigília longa -8; o sino convoca;
# engenheiro: balista 40 s, catapulta 60 s, -10% por nível; alcance +5% por nível; lente na balista; desmontar devolve tudo),
# H4-2 (sete poções; um efeito por vez; frasco por dose, volta ao estoque; regras de uso alternativas com reserva; ressaca),
# H4-1 (luz por fonte, vela, "No escuro"; tábuas em ordem fixa, a segunda libera a alquimia; porta: 2 blocos de 15 s; sentinela).
CSS = '''button.lin{background:transparent;border:0;border-top:2px solid rgba(201,185,156,.14)}
button.lin:first-child{border-top:0}
button.lin.sel{background:#5A4334;outline:3px solid #F0C24F;outline-offset:-3px}
.stp{display:inline-flex;align-items:center;border:2px solid #3A2A22;background:#2A2622}
.stp button{width:28px;height:28px;background:#7A5A42;border:0;color:#F3E9D2;font:800 16px/1 Nunito,sans-serif;cursor:pointer}
.stp b{min-width:34px;text-align:center;font:800 16px/28px Nunito,sans-serif}
.sec{position:relative;height:14px;background:#2A2622;border:2px solid #3A2A22}
.sec i{position:absolute;left:0;top:0;bottom:0;background:#E2B45A}
.ret{width:40px;height:40px;display:grid;place-items:center;background:#7FB2C9;border:2px solid #3A2A22}
.pes{display:grid;grid-template-columns:40px minmax(0,1fr) auto auto;gap:10px;align-items:center;padding:6px 10px;border-bottom:2px solid #3A2A22}
.pes:last-child{border-bottom:0}
.poc{display:flex;flex-direction:column;gap:8px;padding:10px;background:#2A2622;border:2px solid #3A2A22}
.poc.on{outline:3px solid #F0C24F;outline-offset:-3px}
.fr{width:30px;height:30px;display:grid;place-items:center;border:2px solid #3A2A22}
.cel{position:absolute;width:40px;height:40px;box-sizing:border-box}
.tb{display:flex;flex-direction:column;align-items:center;gap:6px;width:150px;padding:10px;background:#2A2622;border:2px solid #3A2A22;text-align:center;font:800 12px/15px Nunito,sans-serif}
.tb.ok{border-color:#F0C24F}
.tb.no{opacity:.5}
'''

def sec(title, icon, body, extra=''):
    ex = f'<span class="extra">{extra}</span>' if extra else ''
    return f'<div class="secao"><div class="s-cab">{img(icon)}<b class="t-secao">{title}</b>{ex}</div>{body}</div>'

def bar(pct, color='#E2B45A', w=None):
    s = f'width:{w}px;display:inline-block' if w else 'flex:1'
    return f'<span class="sec" style="{s}"><i style="width:{pct}%;background:{color}"></i></span>'

def strip(body, width=1040):
    return f'<div class="hud-mad" style="position:absolute;left:50%;bottom:120px;transform:translateX(-50%);width:{width}px;box-sizing:border-box;padding:12px 14px;display:flex;flex-direction:column;gap:12px">{body}</div>'

DEF_TOP = f'''<div class="fila" style="gap:14px;flex-wrap:nowrap">
<div class="fila" style="gap:8px;flex-wrap:nowrap">{img('sino', 24)}<b>Alerta</b><button type="button" class="chave" aria-label="Alerta da vila" style="padding:0"></button></div>
<span style="width:2px;align-self:stretch;background:#7A5A42"></span>
<div class="seg"><button type="button" class="on">{img('escudo')}Defensiva</button><button type="button">{img('espada')}Agressiva</button><button type="button">{img('bandeira')}Recuar</button></div>
<span style="flex:1"></span><button type="button" class="btn">{img('bandeira')}Ponto de reunião</button></div>'''

# ------------------------------------------------------------------ Milícia A: one block per settlement in the Defesa strip
def place(name, marked, armed, racks, called=False):
    btn = (f'<button type="button" class="btn">{img("bandeira")}Dispensar</button>' if called else f'<button type="button" class="btn alarme">{img("sino")}Convocar · {marked}</button>')
    lack = marked - armed
    miss = f'<span class="chip alarme" title="Faltam armas no suporte">{lack} sem arma</span>' if lack else ''
    return (f'<div class="inset" style="padding:10px 12px;display:flex;flex-direction:column;gap:8px;flex:1"><div class="fila" style="gap:8px;flex-wrap:nowrap;justify-content:space-between"><b style="font-size:15px">{name}</b>{btn}</div>'
            f'<div class="fila" style="gap:6px"><span class="chip">{img("pessoas")}{marked} marcados</span><span class="chip bom">{img("espada")}{armed} armados</span>{miss}'
            f'<span class="chip" title="Lanças e fundas no suporte">{img("escudo")}suporte · {racks}</span></div></div>')

MA = strip(DEF_TOP + f'<div class="fila" style="gap:10px;flex-wrap:nowrap;align-items:stretch">{place("Pedra Mansa", 5, 3, "2 lanças · 1 funda")}{place("Pedra Funda", 2, 2, "2 lanças", True)}</div>')
write('Milicia-A.dc.html', 'Milícia · A · Um bloco por lugar na faixa de Defesa', 1600, 900, frame(1600, 900, MA, bottom_bar('defesa')), css=CSS)

# ------------------------------------------------------------------ Milícia B: a window with each person, the mark as a switch
def pes(name, trade, cor, on, arma=''):
    sw = f'<button type="button" class="chave{" on" if on else ""}" aria-label="Milícia" style="padding:0"></button>'
    a = f'<span class="chip bom">{img("espada")}{arma}</span>' if arma else ('<span class="chip alarme">sem arma</span>' if on else '<span class="chip">—</span>')
    return f'<div class="pes"><span class="ret">{img("pessoa", 26)}</span><div class="col" style="gap:2px"><b>{name}</b><span class="mini">{trade} · Coragem {cor}</span></div>{a}{sw}</div>'

MB = f'''<section class="janela" style="position:absolute;left:50%;top:80px;transform:translateX(-50%);width:720px">
<div class="j-topo"><h2 class="t-janela">{img('escudo', 24)}Milícia · Pedra Mansa</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">
<div class="fila" style="gap:6px"><span class="chip">{img('pessoas')}5 marcados</span><span class="chip bom">{img('espada')}3 armados</span><span class="chip alarme">2 sem arma</span><span class="chip">{img('escudo')}suporte · 2 lanças · 1 funda</span></div>
<div class="inset">{pes('Rita', 'Fazendeira', 62, True, 'lança')}{pes('Davi', 'Caçador', 58, True, 'funda')}{pes('Jonas', 'Cartógrafo', 51, True, 'lança')}{pes('Olga', 'Cozinheira', 50, True)}{pes('Matias', 'Carpinteiro', 44, True)}{pes('Bia', 'Trabalhadora', 31, False)}</div></div>
<div class="j-rodape" style="display:flex;justify-content:space-between;gap:12px"><span class="chip" title="Quem fica convocado muito tempo">Vigília longa · ânimo −8</span><button type="button" class="btn alarme">{img('sino')}Convocar · 5</button></div></section>'''
write('Milicia-B.dc.html', 'Milícia · B · Janela com cada pessoa: a marca é uma chave', 1600, 900, frame(1600, 900, MB, bottom_bar('defesa')), css=CSS)

# ------------------------------------------------------------------ Máquina de cerco: the sheet
def machine(state):
    return f'''<div style="position:absolute;left:880px;top:400px;width:120px;height:80px;border:2px solid #F0C24F;background:rgba(240,194,79,.18);display:grid;place-items:center">{img('engrenagem', 36)}</div>
<section class="janela" style="position:absolute;left:1030px;top:270px;width:440px">
<div class="j-topo"><h2 class="t-janela">{img('engrenagem', 24)}Balista</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:12px">{state}</div></section>'''

BUILD = (f'<div class="fila" style="gap:10px;flex-wrap:nowrap">{img("martelo", 24)}<b style="width:80px">Montando</b>{bar(45, "#F0C24F")}<span class="chip">{img("ampulheta")}18 s</span></div>'
         f'<div class="fila" style="gap:6px"><span class="chip alarme" title="Só o engenheiro monta e conserta">engenheiro dormindo</span></div>'
         f'<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn">Desmontar</button></div>')
READY = (f'<div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="ret">{img("pessoa", 26)}</span><div class="col" style="gap:2px;flex:1"><b>Feliciano</b><span class="mini">engenheiro · nível 2</span></div><span class="chip bom" title="Mão do mestre: +5% por nível">alcance +10%</span></div>'
         f'<div class="fila" style="gap:6px"><span class="chip">{img("pessoa")}operador · Nina</span><span class="chip">alcance 26</span><span class="chip">{img("vara")}12 virotes</span></div>'
         f'<div class="fila" style="gap:8px;flex-wrap:nowrap;justify-content:space-between"><span class="chip mel" title="Lente de cristal: mais alcance">{img("lupa")}lente no estoque</span><button type="button" class="btn pri">Montar a lente · 10 s</button></div>'
         f'<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn" title="Devolve todo o material">Desmontar</button></div>')
write('Maquina-A.dc.html', 'Máquina de cerco · Em montagem, com o motivo de estar parada', 1600, 900, frame(1600, 900, machine(BUILD), bottom_bar('defesa')), css=CSS)
write('Maquina-B.dc.html', 'Máquina de cerco · Pronta: engenheiro, operador e lente', 1600, 900, frame(1600, 900, machine(READY), bottom_bar('defesa')), css=CSS)

# ------------------------------------------------------------------ Alquimia
POTS = [('Cura', '#E2735A', 'vida +20', 'frutinha', 'cogumelo'), ('Tônico de febre', '#7FB2C9', 'cura a febre', 'folha', 'cristal'), ('Elixir de visão', '#C9B8E8', 'vê no escuro · 1 dia', 'flor', 'cogumelo'),
        ('Óleo de rastejante', '#7BA05B', 'ataque +3 a bichos', 'gota', 'glândula'), ('Tônico de vigor', '#E2B45A', 'trabalho +25% · 4 h', 'espiga', 'peixe'),
        ('Pele de pedra', '#9A9A8E', 'defesa +2 · 2 h', 'pedra', 'coração'), ('Adubo', '#8C6B50', 'canteiro +30%', 'pousio', 'cogumelo')]

def flask(c, s=30):
    return f'<span class="fr" style="background:{c};width:{s}px;height:{s}px"></span>'

def pot_row(i, on=False):
    n, c, e, _, _ = POTS[i]
    stock = [6, 2, 0, 4, 1, 0, 3][i]
    return (f'<button type="button" class="lin{" sel" if on else ""}" style="display:grid;grid-template-columns:30px minmax(0,1fr) auto;gap:10px;align-items:center;width:100%;text-align:left;font:inherit;color:inherit;cursor:pointer">'
            f'{flask(c)}<b>{n}</b><span class="chip{"" if stock else " alarme"}">{stock}</span></button>')

USE = '<div class="seg"><button type="button">ninguém</button><button type="button" class="on">lutadores levam</button><button type="button">curandeiro usa</button></div>'
AA = f'''<section class="janela" style="position:absolute;left:50%;top:70px;transform:translateX(-50%);width:980px">
<div class="j-topo"><h2 class="t-janela">{img('vaso', 24)}Alquimia</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:grid;grid-template-columns:320px minmax(0,1fr);gap:20px;align-items:start">
<div class="inset">{''.join(pot_row(i, i == 0) for i in range(7))}</div>
<div class="col" style="gap:16px">
<div class="fila" style="gap:12px;flex-wrap:nowrap">{flask('#E2735A', 48)}<div class="col" style="gap:4px"><b style="font:800 20px/24px 'Baloo 2',sans-serif;color:#F0C24F">Cura</b><span class="fila" style="gap:6px"><span class="chip bom">vida +20</span><span class="chip" title="Depois de beber, outra só daqui a pouco">ressaca 2 h</span></span></div></div>
{sec('Leva', 'bolsa', f'<div class="fila" style="gap:6px">{custo("frutinha", 2)}{custo("vaso", "1 cogumelo")}{custo("vaso", "1 frasco", tip="O frasco volta ao estoque")}<span class="chip">{img("ampulheta")}20 s</span></div>')}
{sec('Quem usa', 'pessoas', USE)}
{sec('Guardar', 'cofre', f'<div class="fila" style="gap:8px;flex-wrap:nowrap"><div class="stp"><button type="button">−</button><b>2</b><button type="button">+</button></div><span class="chip">6 no estoque</span></div>')}
<div class="fila" style="gap:8px;justify-content:flex-end"><div class="stp"><button type="button">−</button><b>3</b><button type="button">+</button></div><button type="button" class="btn pri">{img('martelo')}Fazer</button></div></div></div></section>'''
write('Alquimia-A.dc.html', 'Alquimia · A · Lista à esquerda, a poção inteira à direita', 1600, 900, frame(1600, 900, AA, bottom_bar('oficios')), css=CSS)

def pot_card(i):
    n, c, e, a, b = POTS[i]
    stock = [6, 2, 0, 4, 1, 0, 3][i]
    rule = ['lutadores levam', 'curandeiro usa', 'quem desce', 'lutadores e milícia', 'ninguém', 'lutadores levam', 'fazendeiro usa'][i]
    return (f'<div class="poc{" on" if i == 0 else ""}"><div class="fila" style="gap:8px;flex-wrap:nowrap">{flask(c)}<b style="flex:1">{n}</b><span class="chip{"" if stock else " alarme"}">{stock}</span></div>'
            f'<span class="chip bom" style="align-self:flex-start">{e}</span><div class="fila" style="gap:4px">{custo(a, 2)}<span class="chip">1 {b}</span></div>'
            f'<button type="button" class="chip mel" style="cursor:pointer;align-self:flex-start" title="Trocar quem usa">{rule} ▾</button>'
            f'<div class="fila" style="gap:6px;flex-wrap:nowrap;justify-content:space-between"><span class="mini">guardar 2</span><button type="button" class="btn p">Fazer</button></div></div>')

AB = f'''<section class="janela" style="position:absolute;left:50%;top:60px;transform:translateX(-50%);width:1180px">
<div class="j-topo"><h2 class="t-janela">{img('vaso', 24)}Alquimia</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo"><div style="display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:10px">{''.join(pot_card(i) for i in range(7))}</div></div></section>'''
write('Alquimia-B.dc.html', 'Alquimia · B · Um cartão por poção, tudo à vista', 1600, 900, frame(1600, 900, AB, bottom_bar('oficios')), css=CSS)

# ------------------------------------------------------------------ Na ficha: efeito, ressaca, dose levada, vela, escuro
def band(color, icon_html, title, chips, btn=''):
    return (f'<div style="display:flex;align-items:center;gap:10px;padding:8px 12px;border:2px solid {color};background:#2A2622">{icon_html}<b style="font-size:15px">{title}</b>'
            f'<span class="fila" style="gap:6px;flex:1">{chips}</span>{btn}</div>')

FE = f'''<section class="janela" style="position:absolute;left:50%;top:120px;transform:translateX(-50%);width:1000px">
<div class="j-topo"><h2 class="t-janela">{img('pessoa', 24)}Ficha · Nina Ribeiro</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-abas"><button type="button" class="aba on">{img('estrela')}Agora</button><button type="button" class="aba">{img('livro')}Vida</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:10px">
{band('#7BA05B', flask('#7BA05B'), 'Óleo de rastejante', '<span class="chip bom">ataque +3 a bichos</span><span class="chip">' + img('ampulheta') + '1 h 20</span>')}
{band('#5A4334', flask('#E2735A'), 'Leva', '<span class="chip">1 cura</span>', '<button type="button" class="btn p">Dar outra ▾</button>')}
{band('#C9B99C', img('ampulheta', 24), 'Ressaca', '<span class="chip">sem outra poção por 40 min</span>')}
{band('#F0C24F', img('fogueira', 24), 'Vela', '<span class="chip bom">acesa</span><span class="chip">' + img('ampulheta') + '3 h</span>')}
{band('#FF4A3D', img('lua', 24), 'No escuro', '<span class="chip alarme">anda −30%</span><span class="chip alarme">ânimo −6</span>', '<button type="button" class="btn p">Dar elixir</button>')}
<span class="mini">As faixas aparecem só quando valem; aqui estão as cinco juntas para comparar.</span></div></section>'''
write('Ficha-Efeitos-A.dc.html', 'Ficha · Faixas de efeito, dose levada, ressaca, vela e escuro', 1600, 900, frame(1600, 900, FE, bottom_bar('moradores')), css=CSS)

# ------------------------------------------------------------------ Cavernas: the light overlay
def cells():
    out = '<div style="position:absolute;inset:0;background:#3A3A3F"></div>'
    lit = {(9, 5): 3, (17, 9): 2, (24, 6): 3}
    for cx in range(40):
        for cy in range(18):
            d = min((abs(cx - x) + abs(cy - y)) / r for (x, y), r in lit.items())
            if d <= 1: col = 'rgba(240,194,79,.34)'
            elif d <= 1.7: col = 'rgba(240,194,79,.14)'
            else: col = 'rgba(10,8,14,.55)'
            out += f'<span class="cel" style="left:{cx * 40}px;top:{cy * 40}px;background:{col}"></span>'
    for (x, y), r in lit.items():
        out += f'<span style="position:absolute;left:{x * 40 + 8}px;top:{y * 40 + 8}px">{img("fogueira", 24)}</span>'
    return out

LUZ = cells() + f'''<div class="hud" style="position:absolute;left:16px;top:16px;padding:8px 12px;display:flex;align-items:center;gap:8px">{img('fogueira', 20)}<b>Luz</b>
<span class="chip" style="background:rgba(240,194,79,.5)">claro</span><span class="chip" style="background:rgba(240,194,79,.2)">penumbra</span><span class="chip" style="background:#16121A">escuro</span><span class="chip alarme">2 no escuro</span></div>
<div class="hud" style="position:absolute;right:16px;bottom:120px;padding:6px 10px;display:flex;gap:6px;align-items:center">{img('camadas', 20)}<b>Subsolo 87</b><button type="button" class="chip mel" style="cursor:pointer">{img('fogueira')}luz</button></div>'''
write('Luz-A.dc.html', 'Cavernas · Sobreposição de luz, ligada junto do nível', 1600, 900, frame(1600, 900, LUZ, bottom_bar('colocar'), top_clock=''), css=CSS)

# ------------------------------------------------------------------ Conhecimento: the tablets in order
TABS = [('Lampião de cristal', 'fogueira', 'ok', 'luz que não acaba'), ('Alambique', 'vaso', 'ok', 'alquimia e alquimista'), ('Lente', 'lupa', 'now', 'balista: mais alcance'),
        ('Sino de prata', 'sino', 'no', 'convoca a milícia'), ('Prata e ouro', 'moedas', 'no', 'joias e relíquias')]

def tablet(n, ic, st, gives):
    cls = {'ok': ' ok', 'now': '', 'no': ' no'}[st]
    tag = {'ok': '<span class="chip bom">lida</span>', 'now': '<span class="chip mel">próxima</span>', 'no': '<span class="chip">' + img('cadeado') + '</span>'}[st]
    return f'<div class="tb{cls}">{img(ic, 32)}<b>{n}</b><span class="mini">{gives}</span>{tag}</div>'

CO = f'''<section class="janela" style="position:absolute;left:50%;top:150px;transform:translateX(-50%);width:960px">
<div class="j-topo"><h2 class="t-janela">{img('tabua', 24)}Tábuas das ruínas</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">
<div class="fila" style="gap:10px;flex-wrap:nowrap;justify-content:center">{'<span style="color:#C9B99C">▸</span>'.join(tablet(*t) for t in TABS)}</div>
<div class="fila" style="gap:6px;justify-content:center"><span class="chip">{img('tabua')}2 de 5 lidas</span><span class="chip">{img('porta')}6 ruínas no mundo</span><span class="chip mel">1 tábua a caminho</span></div></div></section>'''
write('Conhecimento-A.dc.html', 'Conhecimento · As tábuas em ordem, com o que cada uma libera', 1600, 900, frame(1600, 900, CO, bottom_bar('oficios')), css=CSS)

PORTA = f'''<div style="position:absolute;inset:0;background:#3A3A3F"></div><div style="position:absolute;left:700px;top:300px;width:200px;height:160px;background:#4A4A44;border:2px solid #2A2622"></div>
<div style="position:absolute;left:790px;top:420px;width:40px;height:40px;border:2px dashed #F0C24F;background:rgba(240,194,79,.25)"></div>
<div class="hud" style="position:absolute;left:850px;top:400px;padding:10px 12px;display:flex;flex-direction:column;gap:8px;border-color:#FF4A3D">
<span class="fila" style="gap:6px;flex-wrap:nowrap">{img('aviso-alarme', 20)}<b>Algo guarda este lugar</b></span>
<span class="fila" style="gap:6px"><span class="chip">{img('ampulheta')}2 blocos · 30 s</span><span class="chip alarme">sentinela</span></span>
<span class="fila" style="gap:8px"><button type="button" class="btn alarme">{img('picareta')}Abrir</button><button type="button" class="btn">Deixar</button></span></div>'''
write('Porta-Ruina-A.dc.html', 'Ruína · Confirmação ao marcar a porta', 1600, 900, frame(1600, 900, PORTA, bottom_bar('colher'), top_clock=''), css=CSS)
