from lib import *

# Pedido do Felipe em 20/12: (1) escolher o caminho da carroça por pontos, como a patrulha, e ver onde falta ponte ou está obstruído;
# (2) um lugar só para os avisos que pausam, para reabrir a janela sem encher a tela de faixas.
CSS = '''.mapa{position:relative;background:#4B6B3A;border:2px solid #3A2A22;overflow:hidden}
.pin{position:absolute;display:flex;align-items:center;gap:4px;padding:2px 6px;background:#3A2A22;border:2px solid #2A2622;font:800 11px/14px Nunito,sans-serif;color:#F3E9D2;white-space:nowrap}
.pin.al{border-color:#FF4A3D}
.pin.mel{border-color:#F0C24F}
.pt{position:absolute;width:22px;height:22px;margin:-11px 0 0 -11px;background:#F0C24F;border:2px solid #3A2A22;display:grid;place-items:center;font:800 12px/1 Nunito,sans-serif;color:#2A2622}
.tr{display:grid;grid-template-columns:22px minmax(0,1fr) auto;gap:8px;align-items:center;padding:6px 10px;border-top:2px solid rgba(201,185,156,.14)}
.tr:first-child{border-top:0}
.av{display:grid;grid-template-columns:28px minmax(0,1fr) auto;gap:8px;align-items:center;padding:6px 8px;background:#2A2622;border:2px solid #FF4A3D;color:#F3E9D2;font:800 12px/15px Nunito,sans-serif;text-align:left;cursor:pointer;width:100%;box-sizing:border-box}
.av.mel{border-color:#F0C24F}
'''

def region(x, y, w, h, c):
    return f'<div style="position:absolute;left:{x}px;top:{y}px;width:{w}px;height:{h}px;background:{c}"></div>'

PTS = [(120, 430), (260, 380), (400, 300), (520, 300), (640, 200)]
SVG = ('<svg style="position:absolute;inset:0" width="760" height="560">'
       '<polyline points="120,430 260,380 400,300" fill="none" stroke="#E2B45A" stroke-width="6"/>'
       '<polyline points="400,300 520,300" fill="none" stroke="#FF4A3D" stroke-width="6" stroke-dasharray="10 8"/>'
       '<polyline points="520,300 640,200" fill="none" stroke="#E2B45A" stroke-width="6"/>'
       '<polyline points="120,430 300,500 560,440 640,200" fill="none" stroke="#C9B99C" stroke-width="3" stroke-dasharray="4 8"/></svg>')
MAP = (region(440, 0, 40, 560, '#5E8FA8') + region(180, 60, 180, 130, '#42603A') + region(540, 380, 180, 140, '#6B6A5F') + SVG
       + ''.join(f'<span class="pt" style="left:{x}px;top:{y}px">{i + 1}</span>' for i, (x, y) in enumerate(PTS))
       + f'<span class="pin mel" style="left:60px;top:446px">{img("bandeira")}Pedra Mansa</span><span class="pin" style="left:650px;top:176px">{img("placa")}Pedra Funda</span>'
       + f'<span class="pin al" style="left:410px;top:262px">{img("aviso-alarme")}falta ponte · vão de 6</span><span class="pin" style="left:300px;top:508px">caminho livre · +2 h</span>')

def leg(n, name, tag, cls=''):
    return f'<div class="tr"><b style="color:#F0C24F">{n}</b><span>{name}</span><span class="chip {cls}">{tag}</span></div>'

RB = f'''<section class="janela" style="position:absolute;left:50%;top:50px;transform:translateX(-50%);width:1180px">
<div class="j-topo"><h2 class="t-janela">{img('estrada', 24)}Caminho da carroça · Pedra Mansa → Pedra Funda</h2><button type="button" class="btn-fechar" aria-label="Fechar">×</button></div>
<div class="j-corpo" style="display:grid;grid-template-columns:760px minmax(0,1fr);gap:20px;align-items:start">
<div class="mapa" style="height:560px">{MAP}</div>
<div class="col" style="gap:14px">
<div class="secao"><div class="s-cab">{img('alfinete')}<b class="t-secao">Pontos</b><span class="extra">clique no mapa para pôr · arraste para mudar</span></div>
<div class="inset">{leg(1, 'Portão da vila', 'estrada · 2,6')}{leg(2, 'Colina', 'trilha · 2,1')}{leg(3, 'Margem do rio', 'falta ponte', 'alarme')}{leg(4, 'Outra margem', 'campo · 1,6')}{leg(5, 'Pedra Funda', 'chegada', 'bom')}</div></div>
<div class="fila" style="gap:6px"><span class="chip">620 blocos</span><span class="chip">{img('ampulheta')}5 h</span><span class="chip alarme">1 trecho sem passagem</span></div>
<div class="fila" style="gap:8px;flex-wrap:nowrap;justify-content:space-between;padding:8px 10px;border:2px solid #FF4A3D;background:#2A2622"><span class="fila" style="gap:6px;flex-wrap:nowrap">{img('aviso-alarme', 20)}<b>Ponte no ponto 3</b></span><span class="fila" style="gap:6px">{custo('tora', 14)}{custo('pedra', 4)}<button type="button" class="btn pri">{img('martelo')}Construir</button></span></div>
<div class="fila" style="gap:8px;justify-content:space-between"><button type="button" class="btn" title="O jogo escolhe o caminho que já passa">Usar o caminho livre · +2 h</button><button type="button" class="btn pri" disabled title="Falta a ponte">Guardar caminho</button></div>
</div></div></section>'''
write('Caminho-B.dc.html', 'Caminho da carroça · Por pontos, como a patrulha; mostra onde falta passagem', 1600, 900, frame(1600, 900, RB, bottom_bar('')), css=CSS)

# ------------------------------------------------------------------ Avisos: one stack under the clock; each line reopens its window
def av(icon, title, sub, btn, cls=''):
    return f'<button type="button" class="av {cls}" title="Abrir de novo">{img(icon, 24)}<span><b>{title}</b><br><span style="color:#C9B99C">{sub}</span></span><span class="chip">{btn}</span></button>'

STACK = f'''<div style="position:absolute;right:16px;top:64px;width:320px;display:flex;flex-direction:column;gap:6px">
{av('sino-alarme', 'Carroça emboscada', '3 orcs · escolta 2', 'ajuda')}
{av('sino-alarme', 'Pedra Funda atacado', 'tomado em 40 s', 'reforço')}
{av('bandeira', 'Estandarte com os orcs', 'faltam 3 dias', 'retomar')}
{av('gota', 'Seca em 2 dias', 'rios a 86%', 'ver', 'mel')}</div>
<div class="hud" style="position:absolute;left:16px;top:16px;padding:8px 12px;display:flex;flex-direction:column;gap:4px;max-width:420px">
<b style="color:#F0C24F">Uma regra só</b><span class="mini">Aviso que pede decisão abre a janela uma vez e pausa. Fechada, vira uma linha aqui, sob o relógio, até acabar. A faixa larga no topo fica só para o estandarte sendo tomado.</span></div>'''
write('Avisos-A.dc.html', 'Avisos · Uma pilha só, sob o relógio; cada linha reabre a janela', 1600, 900, frame(1600, 900, STACK, bottom_bar('defesa', alarm=True)), css=CSS)
