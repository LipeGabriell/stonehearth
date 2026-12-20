from lib import *

# Real: H1-3 (objetivos: jaula 5 s; depósito 10 s, Suprimento -50 e o saque queima; totem 30 s, só com o chefe morto ou fora;
# saquear, -10 por carga; recuo sozinho com metade caída), H1-4 (medidor 0..30 s; estandarte no acampamento: 10 dias; avisos a 3 e 1;
# retomar 5 s com o chefe vivo), H2-4 (posto tomado em 60 s sem defesa; guarnição; reforço e retomada com lutadores de fora do posto).
CSS = '''button.lin{background:transparent;border:0;border-top:2px solid rgba(201,185,156,.14)}
button.lin:first-child{border-top:0}
button.lin.sel{background:#5A4334;outline:3px solid #F0C24F;outline-offset:-3px}
.stp{display:inline-flex;align-items:center;border:2px solid #3A2A22;background:#2A2622}
.stp button{width:28px;height:28px;background:#7A5A42;border:0;color:#F3E9D2;font:800 16px/1 Nunito,sans-serif;cursor:pointer}
.stp b{min-width:34px;text-align:center;font:800 16px/28px Nunito,sans-serif}
.sec{position:relative;height:14px;background:#2A2622;border:2px solid #3A2A22}
.sec i{position:absolute;left:0;top:0;bottom:0;background:#E2B45A}
.sec .m{position:absolute;top:-4px;bottom:-4px;width:2px;background:#F3E9D2}
.lut{display:grid;grid-template-columns:24px 40px minmax(0,1fr) 110px auto;gap:10px;align-items:center;padding:6px 10px;border-bottom:2px solid #3A2A22}
.lut:last-child{border-bottom:0}
.lut.fora{opacity:.55}
.cx{width:20px;height:20px;border:2px solid #3A2A22;background:#2A2622;display:grid;place-items:center;color:#F0C24F;font:800 14px/14px Nunito,sans-serif}
.cx.on{background:#5A4334}
.obj{display:flex;flex-direction:column;gap:6px;align-items:flex-start;padding:10px;background:#5A4334;border:2px solid #3A2A22;color:#F3E9D2;font:800 13px/16px Nunito,sans-serif;text-align:left;cursor:pointer}
.obj.on{outline:3px solid #F0C24F;outline-offset:-3px}
.obj[disabled]{opacity:.5;cursor:default}
.ret{width:40px;height:40px;display:grid;place-items:center;background:#7FB2C9;border:2px solid #3A2A22}
.mundo{position:absolute;inset:0;background:#4B6B3A}
.veu{position:absolute;inset:0;background:rgba(20,16,12,.72)}
'''

def sec(title, icon, body, extra=''):
    ex = f'<span class="extra">{extra}</span>' if extra else ''
    return f'<div class="secao"><div class="s-cab">{img(icon)}<b class="t-secao">{title}</b>{ex}</div>{body}</div>'

def bar(pct, color='#E2735A', w=None, mark=None):
    m = f'<span class="m" style="left:{mark}%"></span>' if mark else ''
    s = f'width:{w}px;display:inline-block' if w else 'flex:1'
    return f'<span class="sec" style="{s}"><i style="width:{pct}%;background:{color}"></i>{m}</span>'

def fighter(name, trade, hp, on=True, why=''):
    box = f'<span class="cx{" on" if on else ""}">{"✓" if on else ""}</span>'
    state = f'<span class="chip alarme" title="{why}">{why}</span>' if why else f'<span class="chip">{trade}</span>'
    return (f'<div class="lut{" fora" if why else ""}">{box}<span class="ret">{img("pessoa", 26)}</span><b>{name}</b>'
            f'{bar(hp, "#E2735A")}{state}</div>')

FIGHTERS = (fighter('Nina', 'Guarda', 100) + fighter('Ivo', 'Arqueiro', 92) + fighter('Bento', 'Guarda', 74)
            + fighter('Laura', 'Milícia', 100, False) + fighter('Caetano', 'Guarda', 31, False, 'ferido') + fighter('Lia', 'Arqueira', 100, False, 'no posto'))

def obj(icon, name, cost, gain, on=False, off=''):
    d = f' disabled title="{off}"' if off else ''
    lock = f'<span class="chip alarme">{off}</span>' if off else f'<span class="chip bom">{gain}</span>'
    return (f'<button type="button" class="obj{" on" if on else ""}"{d}><span class="fila" style="gap:8px;flex-wrap:nowrap">{img(icon, 24)}{name}</span>'
            f'<span class="fila" style="gap:6px"><span class="chip">{img("ampulheta")}{cost}</span>{lock}</span></button>')

OBJS = (obj('cadeado', 'Abrir a jaula', '5 s', '2 cativos', True) + obj('caixote', 'Queimar o depósito', '10 s', 'Suprimento −50')
        + obj('bolsa', 'Saquear', 'por carga', 'Suprimento −10') + obj('bandeira', 'Derrubar o totem', '30 s', '', off='chefe em casa'))

def camp_mark(x=980, y=330):
    return f'<div class="ghost" style="position:absolute;left:{x}px;top:{y}px;width:150px;height:150px;border:2px dashed #FF4A3D;background:rgba(255,74,61,.12)"></div>'

# ------------------------------------------------------------------ Atacar A: one window, who goes on the left, the goal on the right
AT_A = f'''{camp_mark(120, 360)}<section class="janela" style="position:absolute;left:50%;top:70px;transform:translateX(-50%);width:980px">
<div class="j-topo"><h2 class="t-janela">{img('espadas', 24)}Atacar o acampamento</h2><button type="button" class="btn-fechar" aria-label="Fechar" title="Fechar (Esc)">×</button></div>
<div class="j-corpo" style="display:grid;grid-template-columns:minmax(0,1.15fr) minmax(0,1fr);gap:20px;align-items:start">
{sec('Quem vai', 'pessoas', f'<div class="inset">{FIGHTERS}</div>', '3 de 6')}
<div class="col" style="gap:16px">{sec('Objetivo', 'estrela', f'<div style="display:grid;grid-template-columns:1fr 1fr;gap:8px">{OBJS}</div>')}
{sec('Lá', 'espada', f'<div class="fila" style="gap:6px"><span class="chip info">visto há 3 h</span><span class="chip">{img("espadas")}6 guerreiros</span><span class="chip mel">patrulha fora · 2</span><span class="chip">{img("estrada")}180 blocos · 1 h</span></div>')}</div>
</div>
<div class="j-rodape" style="display:flex;justify-content:space-between;align-items:center;gap:12px"><span class="fila" style="gap:6px"><span class="chip" title="O grupo recua sozinho com metade caída">recua com 2 caídos</span></span>
<button type="button" class="btn alarme">{img('espadas')}Partir · 3</button></div></section>'''
write('Atacar-A.dc.html', 'Atacar o acampamento · A · Uma janela: quem vai e o objetivo', 1600, 900, frame(1600, 900, AT_A, bottom_bar('defesa')), css=CSS)

# ------------------------------------------------------------------ Atacar B: the camp sheet grows; pick the goal there, the group on a strip
SHEET_B = f'''{camp_mark()}<section class="janela" style="position:absolute;left:1150px;top:150px;width:430px">
<div class="j-topo"><h2 class="t-janela">{img('espada', 24)}Acampamento orc</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:12px">
<div class="fila" style="gap:6px"><span class="chip info">visto há 3 h por Nina</span><span class="chip mel">patrulha fora · 2</span></div>
<div class="col" style="gap:8px">{OBJS}</div>
<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn alarme">{img('espadas')}Partir · 3</button></div></div></section>
<div class="hud-mad" style="position:absolute;left:50%;bottom:120px;transform:translateX(-50%);padding:10px 14px;display:flex;align-items:center;gap:10px">
{img('pessoas', 24)}<b>Quem vai</b>
{''.join(f'<button type="button" class="chip{" mel" if on else ""}" title="{t}" style="cursor:pointer">{img("pessoa")}{n}</button>' for n, on, t in [('Nina', 1, 'Guarda · 100%'), ('Ivo', 1, 'Arqueiro · 92%'), ('Bento', 1, 'Guarda · 74%'), ('Laura', 0, 'Milícia · 100%')])}
<span class="chip alarme" title="Caetano está ferido">Caetano · ferido</span><span class="chip alarme" title="Lia está no posto">Lia · no posto</span></div>'''
write('Atacar-B.dc.html', 'Atacar o acampamento · B · Objetivo na ficha do acampamento, grupo numa faixa', 1600, 900, frame(1600, 900, SHEET_B, bottom_bar('defesa')), css=CSS)

# ------------------------------------------------------------------ Grupo fora: progress while the group is at the camp
def member(name, hp, down=False):
    st = '<span class="chip alarme">caído</span>' if down else ''
    return f'<div class="fila" style="gap:8px;flex-wrap:nowrap"><span class="ret" style="width:28px;height:28px">{img("pessoa", 18)}</span><b style="width:70px">{name}</b>{bar(hp)}{st}</div>'

OUT_A = f'''{camp_mark()}<section class="janela" style="position:absolute;left:1150px;top:230px;width:430px">
<div class="j-topo"><h2 class="t-janela">{img('espadas', 24)}Grupo no acampamento</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:12px">
<div class="fila" style="gap:10px;flex-wrap:nowrap">{img('cadeado', 24)}<b style="width:110px">Abrir a jaula</b>{bar(60, '#F0C24F')}<span class="chip">3 s</span></div>
<div class="col" style="gap:6px">{member('Nina', 80)}{member('Ivo', 55)}{member('Bento', 0, True)}</div>
<div class="fila" style="gap:6px"><span class="chip">{img('espadas')}4 orcs de pé</span><span class="chip alarme" title="Com mais um caído o grupo recua">recua com +1 caído</span></div>
<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn">{img('estrela')}Trocar objetivo</button><button type="button" class="btn alarme">{img('bandeira')}Recuar</button></div></div></section>'''
write('Atacar-Fora-A.dc.html', 'Grupo fora · A · Ficha ao lado do acampamento', 1600, 900, frame(1600, 900, OUT_A, bottom_bar('defesa')), css=CSS)

OUT_B = f'''{camp_mark(720, 330)}<div style="position:absolute;left:50%;top:16px;transform:translateX(-50%);width:760px">
<div class="faixa-alarme"><div class="selo">{img('espadas', 32)}</div><div class="col" style="gap:6px;flex:1">
<span class="tt">Abrir a jaula · 3 s</span>{bar(60, '#F0C24F')}
<span class="fila" style="gap:6px"><span class="chip">Nina 80%</span><span class="chip">Ivo 55%</span><span class="chip alarme">Bento caído</span><span class="chip">{img('espadas')}4 orcs</span></span></div>
<div class="col" style="gap:6px"><button type="button" class="btn">{img('estrela')}Trocar</button><button type="button" class="btn alarme">{img('bandeira')}Recuar</button></div></div></div>'''
write('Atacar-Fora-B.dc.html', 'Grupo fora · B · Faixa no topo, de qualquer lugar', 1600, 900, frame(1600, 900, OUT_B, bottom_bar('defesa'), top_clock=''), css=CSS)

# ------------------------------------------------------------------ Estandarte: the disputed meter
def banner(x=770, y=400):
    return (f'<div style="position:absolute;left:{x}px;top:{y}px;width:60px;height:60px;border:2px solid #F0C24F;background:rgba(240,194,79,.18);display:grid;place-items:center">{img("bandeira", 36)}</div>')

MET_A = f'''{banner()}<div style="position:absolute;left:50%;top:16px;transform:translateX(-50%);width:640px">
<div class="faixa-alarme"><div class="selo">{img('bandeira', 32)}</div><div class="col" style="gap:6px;flex:1"><span class="tt">Estandarte sendo tomado · 18 de 30 s</span>{bar(60, '#FF4A3D')}</div>
<button type="button" class="btn alarme" title="Ir até o estandarte">{img('olho')}Ver</button></div></div>'''
write('Estandarte-Medidor-A.dc.html', 'Estandarte tomado · A · Faixa no topo', 1600, 900, frame(1600, 900, MET_A, bottom_bar('defesa', alarm=True), top_clock=''), css=CSS)

MET_B = f'''{banner()}<div class="hud" style="position:absolute;left:700px;top:340px;width:200px;padding:6px 8px;box-sizing:border-box;display:flex;flex-direction:column;gap:4px;border-color:#FF4A3D">
<span class="fila" style="gap:6px;justify-content:space-between;flex-wrap:nowrap"><b style="color:#FF4A3D">Tomando</b><b>18 / 30 s</b></span>{bar(60, '#FF4A3D')}</div>
<button type="button" class="hud" style="position:absolute;right:16px;top:64px;display:flex;align-items:center;gap:8px;padding:6px 10px;border-color:#FF4A3D;color:#F3E9D2;font:inherit;cursor:pointer" title="Ir até o estandarte">{img('bandeira', 20)}{bar(60, '#FF4A3D', 120)}</button>'''
write('Estandarte-Medidor-B.dc.html', 'Estandarte tomado · B · Sobre o estandarte, com atalho sob o relógio', 1600, 900, frame(1600, 900, MET_B, bottom_bar('defesa', alarm=True)), css=CSS)

# ------------------------------------------------------------------ Estandarte no acampamento: the days left
DAYS = ''.join(f'<span style="width:22px;height:22px;border:2px solid #3A2A22;background:{"#FF4A3D" if i < 7 else "#2A2622"}"></span>' for i in range(10))
DIAS_A = f'''<div class="hud" style="position:absolute;right:16px;top:64px;padding:8px 12px;display:flex;flex-direction:column;gap:8px;border-color:#FF4A3D;width:300px;box-sizing:border-box">
<span class="fila" style="gap:8px;justify-content:space-between;flex-wrap:nowrap"><span class="fila" style="gap:6px;flex-wrap:nowrap">{img('bandeira', 20)}<b>Estandarte com os orcs</b></span><b style="color:#FF4A3D">3 dias</b></span>
<span class="fila" style="gap:4px;flex-wrap:nowrap">{DAYS}</span>
<button type="button" class="btn alarme">{img('espadas')}Retomar o estandarte</button></div>
<div class="hud" style="position:absolute;left:16px;top:16px;padding:6px 10px;display:flex;gap:6px;align-items:center"><span class="chip alarme">ânimo −15</span><span class="chip alarme">sem novos moradores</span><span class="chip alarme">título parado</span></div>'''
write('Estandarte-Dias-A.dc.html', 'Estandarte com os orcs · A · Contador sob o relógio, com o que a vila perde', 1600, 900, frame(1600, 900, DIAS_A, bottom_bar('defesa', alarm=True)), css=CSS)

DIAS_B = f'''<div style="position:absolute;left:50%;top:16px;transform:translateX(-50%);width:700px">
<div class="faixa-alarme"><div class="selo">{img('bandeira', 32)}</div><div class="col" style="gap:6px;flex:1"><span class="tt">Estandarte com os orcs · faltam 3 dias</span><span class="fila" style="gap:4px;flex-wrap:nowrap">{DAYS}</span></div>
<button type="button" class="btn alarme">{img('espadas')}Retomar</button></div></div>'''
write('Estandarte-Dias-B.dc.html', 'Estandarte com os orcs · B · Faixa fixa no topo até retomar', 1600, 900, frame(1600, 900, DIAS_B, bottom_bar('defesa', alarm=True), top_clock=''), css=CSS)

# ------------------------------------------------------------------ Derrota
def stat(icon, n, label):
    return f'<div class="inset" style="padding:10px 12px;display:flex;flex-direction:column;align-items:center;gap:4px;min-width:110px">{img(icon, 28)}<b style="font:800 22px/24px \'Baloo 2\',sans-serif;color:#F0C24F">{n}</b><span class="mini">{label}</span></div>'

STATS = stat('sol', 34, 'dias') + stat('pessoas', 9, 'moradores') + stat('casa', 6, 'casas') + stat('espadas', 3, 'ataques vencidos')
SAVES = ''.join(f'<button type="button" class="lin" style="display:grid;grid-template-columns:auto minmax(0,1fr) auto;gap:10px;align-items:center;width:100%;text-align:left;font:inherit;color:inherit;cursor:pointer">{img("livro")}<b>{n}</b><span class="chip">{d}</span></button>'
                for n, d in [('Salvo sozinho', 'dia 31 · estandarte de pé'), ('Pedra Mansa', 'dia 24'), ('Salvo sozinho', 'dia 33 · estandarte com os orcs')])
DER_A = f'''<div class="veu"></div><section class="janela" style="position:absolute;left:50%;top:150px;transform:translateX(-50%);width:720px">
<div class="j-topo" style="background:#7A2A22"><h2 class="t-janela">{img('bandeira', 24)}A vila caiu</h2></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:16px">
<div class="fila" style="gap:10px;justify-content:center">{STATS}</div>
{sec('Voltar a', 'livro', f'<div class="inset" style="display:flex;flex-direction:column">{SAVES}</div>')}</div>
<div class="j-rodape" style="display:flex;justify-content:space-between;gap:12px"><button type="button" class="btn">{img('porta')}Menu</button><button type="button" class="btn pri">{img('livro')}Carregar o do dia 31</button></div></section>'''
write('Derrota-A.dc.html', 'Derrota · A · Janela com o que a vila foi e os saves para voltar', 1600, 900, frame(1600, 900, DER_A, '', top_clock=''), css=CSS)

DER_B = f'''<div class="veu"></div><div style="position:absolute;left:50%;top:50%;transform:translate(-50%,-50%);display:flex;flex-direction:column;align-items:center;gap:20px">
{img('bandeira', 96)}<b style="font:800 48px/52px 'Baloo 2',sans-serif;color:#FF4A3D">A vila caiu</b>
<span class="fila" style="gap:8px"><span class="chip">dia 34</span><span class="chip">{img('pessoas')}9 moradores</span></span>
<div class="fila" style="gap:10px"><button type="button" class="btn pri">{img('livro')}Voltar ao dia 31</button><button type="button" class="btn">{img('livro')}Outro save</button><button type="button" class="btn">{img('porta')}Menu</button></div></div>'''
write('Derrota-B.dc.html', 'Derrota · B · Tela cheia, direto ao último save bom', 1600, 900, frame(1600, 900, DER_B, '', top_clock=''), css=CSS)

# ------------------------------------------------------------------ Posto atacado: the warning and the relief
def post_mark(x=1040, y=300):
    return (f'<div style="position:absolute;left:{x}px;top:{y}px;width:180px;height:160px;border:2px dashed #FF4A3D;background:rgba(255,74,61,.12)"></div>'
            f'<div class="hud" style="position:absolute;left:{x}px;top:{y - 40}px;padding:4px 10px;border-color:#FF4A3D"><b>Pedra Funda</b></div>')

POSTO_A = f'''{post_mark()}<div style="position:absolute;left:50%;top:16px;transform:translateX(-50%);width:820px">
<div class="faixa-alarme"><div class="selo">{img('sino-alarme', 32)}</div><div class="col" style="gap:6px;flex:1"><span class="tt">Pedra Funda atacado · 3 orcs</span>
<span class="fila" style="gap:6px"><span class="chip">{img('escudo')}1 guarda lá</span><span class="chip">{img('pessoas')}3 abrigados</span><span class="chip alarme" title="Sem defesa o posto é tomado">tomado em 60 s</span></span></div>
<div class="col" style="gap:6px"><button type="button" class="btn alarme" title="Nina, Ivo, Bento e Laura · chegam em 40 min">{img('espadas')}Mandar reforço · 4</button><button type="button" class="btn">{img('olho')}Ir até lá</button></div></div></div>'''
write('Posto-Atacado-A.dc.html', 'Posto atacado · A · Aviso com os botões; vão todos os lutadores livres', 1600, 900, frame(1600, 900, POSTO_A, bottom_bar('defesa', alarm=True), top_clock=''), css=CSS)

POSTO_B = f'''{post_mark(120, 320)}<section class="janela" style="position:absolute;left:50%;top:90px;transform:translateX(-50%);width:640px">
<div class="j-topo" style="background:#7A2A22"><h2 class="t-janela">{img('sino-alarme', 24)}Pedra Funda atacado</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:14px">
<div class="fila" style="gap:6px"><span class="chip">{img('espadas')}3 orcs</span><span class="chip">{img('escudo')}1 guarda lá</span><span class="chip">{img('pessoas')}3 abrigados</span><span class="chip alarme">tomado em 60 s</span></div>
{sec('Reforço', 'pessoas', f'<div class="inset">{FIGHTERS}</div>', '3 de 6 · 40 min')}</div>
<div class="j-rodape" style="display:flex;justify-content:space-between;gap:12px"><button type="button" class="btn">{img('olho')}Ir até lá</button><button type="button" class="btn alarme">{img('espadas')}Mandar · 3</button></div></section>'''
write('Posto-Atacado-B.dc.html', 'Posto atacado · B · Janela que pausa: escolher quem vai', 1600, 900, frame(1600, 900, POSTO_B, bottom_bar('defesa', alarm=True)), css=CSS)

TOMADO = f'''{post_mark(1040, 300)}<section class="janela" style="position:absolute;left:560px;top:230px;width:440px">
<div class="j-topo" style="background:#7A2A22"><h2 class="t-janela">{img('bandeira', 24)}Pedra Funda · tomado</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:flex;flex-direction:column;gap:12px">
<div class="fila" style="gap:6px"><span class="chip">{img('espadas')}guarnição · 3</span><span class="chip alarme" title="No sexto dia a guarnição leva o estoque e vai embora">levam tudo em 4 dias</span></div>
<div class="fila" style="gap:6px"><span class="chip">{img('caixote')}14 pilhas lá</span><span class="chip">{img('casa')}3 construções</span><span class="chip alarme">ânimo −8 · 3 moradores</span></div>
<div class="fila" style="gap:8px;justify-content:flex-end"><button type="button" class="btn" title="O posto vira ruína">{img('lixeira')}Abandonar</button><button type="button" class="btn alarme" title="Nina, Ivo, Bento e Laura">{img('espadas')}Retomar · 4</button></div></div></section>'''
write('Posto-Tomado-A.dc.html', 'Posto tomado · Ficha ao lado do posto, com o prazo e retomar', 1600, 900, frame(1600, 900, TOMADO, bottom_bar('defesa')), css=CSS)
