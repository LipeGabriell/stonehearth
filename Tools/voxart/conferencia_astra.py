"""
Folhas de conferência dos lotes de arte aprovada (specs/ARTE-controle.md): as peças como o jogo
as lê (os .vox de Resources/Vox), ao lado de um aldeão, para olhar escala, cores e encaixe.

    python Tools/voxart/conferencia_astra.py PASTA [h4]

Lote A: lança (na mão em estocada e de pé, no chão), suporte vazio e com 1 a 4 lanças, poço
sobre a grade de blocos, e a lavoura (terra seca, normal e regada; as sete culturas nas quatro
fases sobre a terra normal, num canteiro de 3 x 1).
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from PIL import Image, ImageDraw, ImageFont  # noqa: E402

import icons as i  # noqa: E402
import voxedit  # noqa: E402
import voxlib  # noqa: E402

VOX = os.path.join(HERE, "..", "..", "Assets", "Game", "Client", "Resources", "Vox")
AXES = ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))


def asset(name):
    """As células de um modelo do jogo, relativas ao pivô; o pivô ganha a cor dos vizinhos
    (como faz o importador)."""
    cells = voxedit.read_model(os.path.join(VOX, name + ".vox"))
    cells.pop((0, 0, 0), None)
    near = [cells[q] for q in AXES if q in cells]
    if len(near) >= 3:
        cells[(0, 0, 0)] = max(near, key=near.count)
    return cells


def at(name, x=0, y=0, z=0, rot=i.IDENTITY):
    return (asset(name), rot, (x, y, z))


def villager(x=0, z=0, hands=None, extra=()):
    """Um aldeão de pé (torso, cabeça, cabelo, botas, mãos) em (x, 0, z); `hands` troca a posição
    das mãos ((x, y, z, rot) de cada uma, no referencial do pé)."""
    parts = [at("villager/torso_worker", x, 5, z), at("villager/head", x, 14, z), at("villager/hair_short", x, 14, z)]
    for side, boot in ((1, "villager/boot"), (-1, "villager/boot_left")):
        parts.append(at(boot, x + side * 3, 1, z))
    if hands:
        (rx, ry, rz, rr), (lx, ly, lz, lr) = hands
        parts += [at("villager/hand", x + rx, ry, z + rz, rr), at("villager/hand_left", x + lx, ly, z + lz, lr)]
    else:
        parts += [at("villager/hand", x + 9, 8, z + 1), at("villager/hand_left", x - 9, 8, z + 1)]
    return parts + list(extra)


def floor(x0, x1, z0, z1, y=-1):
    """Blocos de chão (grama) de x0..x1, z0..z1 (blocos), em xadrez para ver a grade."""
    voxlib.COLORS["F1"] = "8FB46A"; voxlib.COLORS["F2"] = "7FA45C"
    cells = {}
    for bx in range(x0, x1 + 1):
        for bz in range(z0, z1 + 1):
            col = "F1" if (bx + bz) % 2 == 0 else "F2"
            for x in range(10):
                for z in range(10):
                    cells[(bx * 10 + x - 5, y, bz * 10 + z - 5)] = col
    return (cells, i.IDENTITY, (0, 0, 0))


def farmland(x0, x1, z0, z1):
    """Blocos Farmland (a cor do bloco no jogo) debaixo da lavoura."""
    voxlib.COLORS["FL"] = "643822"; voxlib.COLORS["FS"] = "784E34"   # BlockRegistry: topo e lados
    cells = {}
    for bx in range(x0, x1 + 1):
        for bz in range(z0, z1 + 1):
            for x in range(10):
                for z in range(10):
                    for y in range(-3, 0):
                        cells[(bx * 10 + x - 5, y, bz * 10 + z - 5)] = "FL" if y == -1 else "FS"
    return (cells, i.IDENTITY, (0, 0, 0))


def thrust(strike):
    """A estocada como VillagerModel a desenha (sem a inclinação do tronco): a mão de trás, a da
    frente e a lança, para o tempo `strike` (0 recuada, 1 lá na frente)."""
    import math
    hand_y = 8.5 + 2.0
    z = 3 + (8 - 3) * strike
    yaw = 12.0
    rot = i.rot_y(-yaw)
    lx = 8.5 - math.sin(math.radians(yaw)) * 9
    lz = z + math.cos(math.radians(yaw)) * 9
    return villager(hands=((8.5, hand_y, z, rot), (lx, hand_y, lz, rot)), extra=[at("villager/tool_spear", 8.5, hand_y, z, rot)])


def font(size):
    try:
        return ImageFont.truetype("segoeuib.ttf", size)
    except OSError:
        return ImageFont.load_default()


def board(path, title, rows):
    """Uma prancha: linhas de (título, [(legenda, partes, escala, giro)])."""
    width = 1700
    row_h = 430
    img = Image.new("RGB", (width, 70 + row_h * len(rows)), (247, 240, 226))
    d = ImageDraw.Draw(img)
    d.text((30, 35), title, font=font(30), fill=(39, 72, 65), anchor="lm")
    for r, (name, items) in enumerate(rows):
        y = 70 + r * row_h
        d.rectangle((0, y, width, y + 44), fill=(220, 231, 222))
        d.text((24, y + 22), name, font=font(24), fill=(36, 73, 64), anchor="lm")
        n = len(items)
        for k, (label, parts, scale, yaw) in enumerate(items):
            cx = int(width * (k + 0.5) / n)
            pic = i.render(parts, i.mul(i.rot_x(18), i.rot_y(yaw)), size=900, scale=scale, supersample=2)
            pic = pic.crop(pic.getbbox())
            if pic.width > width // n - 10 or pic.height > row_h - 90:
                f = min((width // n - 10) / pic.width, (row_h - 90) / pic.height)
                pic = pic.resize((max(1, int(pic.width * f)), max(1, int(pic.height * f))), Image.LANCZOS)
            img.paste(pic, (cx - pic.width // 2, y + row_h - 40 - pic.height), pic)
            d.text((cx, y + row_h - 18), label, font=font(20), fill=(80, 57, 41), anchor="mm")
    img.save(path)
    print("folha", path)


def lote_a(out):
    os.makedirs(out, exist_ok=True)
    s = 7.0
    lay = i.rot_y(0)
    board(os.path.join(out, "lote-a-milicia.png"), "Lote A · lança e suporte (modelos do jogo, mesma escala)", [
        ("Lança B na mão: estocada recuada, no meio e lá na frente; a lança no chão (item, a 1/5)", [
            ("Recuada", thrust(0.0), s, 60), ("No meio", thrust(0.5), s, 60), ("Lá na frente", thrust(1.0), s, 60),
            ("De pé ao lado do aldeão", villager(extra=[at("furniture/weaponrack_spear", 11, 0, 3)]), s, 25),
            ("Item no chão (escala 1:1)", [at("items/militiaspear"), floor(-2, 2, 0, 0)], s * 0.6, 30)]),
        ("Suporte B: vazio, 1, 2, 3 e 4 lanças (o suporte ocupa 1 bloco: o xadrez é a grade)", [
            (f"{n} lança{'s' if n != 1 else ''}" if n else "Vazio",
             [at("furniture/weaponrack"), floor(-1, 1, 0, 0)] + [at("furniture/weaponrack_spear", *p) for p in ((-7, 4, 1), (8, 4, 1), (-2, 4, 1), (3, 4, 1))[:n]],
             s * 0.75, 20) for n in range(5)]),
        ("Escala: suporte com 4 lanças ao lado do aldeão", [
            ("Aldeão e suporte", villager(-22, 0) + [at("furniture/weaponrack"), floor(-3, 1, 0, 0)] + [at("furniture/weaponrack_spear", *p) for p in ((-7, 4, 1), (8, 4, 1), (-2, 4, 1), (3, 4, 1))], s * 0.8, 20)]),
    ])
    board(os.path.join(out, "lote-a-poco.png"), "Lote A · poço 07A de madeira (a peça ocupa 1 bloco: o do meio do xadrez)", [
        ("Poço sobre a grade e ao lado do aldeão", [
            ("De frente, na grade 3 x 3", [at("furniture/well"), floor(-1, 1, -1, 1)], s * 0.8, 30),
            ("De perfil", [at("furniture/well"), floor(-1, 1, -1, 1)], s * 0.8, 95),
            ("Com o aldeão", [at("furniture/well")] + villager(-22, 0) + [floor(-3, 1, -1, 1)], s * 0.8, 25)]),
    ])
    stages = ("sprout", "young", "grown", "ripe")
    rows = [("Terra A: seca (pede água), normal e regada, num canteiro de 3 x 1 sobre o bloco Farmland", [
        (name, [farmland(-1, 1, 0, 0)] + [at("props/" + f, bx * 10, 0, 0) for bx in (-1, 0, 1)], s, 30)
        for name, f in (("Seca", "furrow_dry"), ("Normal", "furrow"), ("Regada", "furrow_wet"))])]
    names = {"wheat": "Trigo C", "corn": "Milho B", "carrot": "Cenoura A", "turnip": "Nabo A", "pumpkin": "Abóbora C", "flax": "Linho C", "dyeflower": "Flor de tinta A"}
    for key, title in names.items():
        items = []
        for k, st in enumerate(stages):
            cells = [farmland(-1, 1, 0, 0)] + [at("props/furrow", bx * 10, 0, 0) for bx in (-1, 0, 1)]
            cells += [at(f"props/{key}_{st}", bx * 10, 0, 0) for bx in (-1, 0, 1)]
            items.append((("Broto", "Jovem", "Desenvolvida", "Para colher")[k], cells, s * 0.8, 30))
        items.append(("Com o aldeão", [farmland(-1, 1, 0, 0)] + [at("props/furrow", bx * 10, 0, 0) for bx in (-1, 0, 1)]
                      + [at(f"props/{key}_ripe", bx * 10, 0, 0) for bx in (-1, 0, 1)] + villager(-26, 0), s * 0.8, 30))
        rows.append((title, items))
    for part in range(0, len(rows), 4):
        board(os.path.join(out, f"lote-a-lavoura-{part // 4 + 1}.png"), "Lote A · lavoura do lote 7 (modelos do jogo)", rows[part:part + 4])



# ---------------------------------------------------------------------------- adendo H4

def robed(job, x=0, z=0, hair="short", beard=False, staff=None):
    """O Druida ("druid") ou o Mago ("firemage") no traje, como o jogo monta: o manto no lugar do
    torso, as mãos 2 mais para fora (RobeHands), o cabelo comprido preso, a galhada no Druida;
    `staff` (0 a 1) põe o cajado na estocada."""
    import math
    tail = hair in ("long", "ponytail")
    hair = "ponytail" if hair == "long" else hair
    name = "villager/torso_" + job + ("_beard" if beard else "") + ("_tail" if tail else "")
    parts = [at(name, x, 5, z), at("villager/head", x, 14, z), at("villager/hair_" + hair, x, 14, z)]
    if beard:
        parts.append(at("villager/beard", x, 14, z))
    if job == "druid":
        parts.append(at("villager/crown_druid", x, 14, z))
    for side, boot in ((1, "villager/boot"), (-1, "villager/boot_left")):
        parts.append(at(boot, x + side * 3, 1, z))
    if staff is None:
        parts += [at("villager/hand", x + 11, 8, z + 1), at("villager/hand_left", x - 11, 8, z + 1)]
    else:
        hz = 3 + 5 * staff
        rot = i.rot_y(-12)
        lx = 10.5 - math.sin(math.radians(12)) * 9
        lz = hz + math.cos(math.radians(12)) * 9
        tool = "villager/tool_druidstaff" if job == "druid" else "villager/tool_firestaff"
        parts += [at("villager/hand", x + 10.5, 10.5, z + hz, rot), at("villager/hand_left", x + lx, 10.5, z + lz, rot), at(tool, x + 10.5, 10.5, z + hz, rot)]
    return parts


def scaled(name, k, x=0, y=0, z=0, rot=i.IDENTITY):
    """Um modelo do jogo com a escala do pacote (aplicada uma vez, como no jogo)."""
    return (asset(name), i.mul(rot, ((k, 0, 0), (0, k, 0), (0, 0, k))), (x, y, z))


def lote_h4(out):
    os.makedirs(out, exist_ok=True)
    s = 6.0
    board(os.path.join(out, "lote-h4-druida-mago.png"), "Adendo H4 · Druida A2 e Mago de fogo C2 no jogo (aldeão comum ao lado)", [
        ("Druida A2: de frente, de costas, com barba e cabelo comprido (preso), cajado em estocada", [
            ("Aldeão e Druida", villager(-22, 0) + robed("druid"), s, 20),
            ("Costas", robed("druid"), s, 200),
            ("Barba, cabelo preso", robed("druid", hair="long", beard=True), s, 30),
            ("Estocada", robed("druid", staff=0.5), s * 0.8, 60)]),
        ("Mago de fogo C2 (sem coroa, ombreiras menores)", [
            ("Aldeão e Mago", villager(-22, 0) + robed("firemage", hair="bun"), s, 20),
            ("Costas", robed("firemage"), s, 200),
            ("Barba, cabelo preso", robed("firemage", hair="long", beard=True), s, 30),
            ("Estocada", robed("firemage", staff=1.0), s * 0.8, 60)]),
    ])
    k = 1.55
    wr = (11 * k, 27 * k, 5 * k)
    air = [scaled("fauna/dragon_air", k), scaled("fauna/dragon_wing_r", k, *wr), scaled("fauna/dragon_wing_l", k, -wr[0], wr[1], wr[2])]
    board(os.path.join(out, "lote-h4-dragao.png"), "Adendo H4 · Rubro (escala 1,55 aplicada uma vez) ao lado de um aldeão", [
        ("Em terra (17,5 blocos do focinho à cauda, 8,4 de altura)", [
            ("Aldeão e Rubro em terra", villager(-60, 30) + [scaled("fauna/dragon_ground", k)], 2.6, 60)]),
        ("De asas abertas (21,9 de envergadura)", [
            ("Aldeão e Rubro de asas abertas", villager(-80, 30) + air, 2.2, 20)]),
    ])
    sp = 1.32
    board(os.path.join(out, "lote-h4-fauna.png"), "Adendo H4 · fauna da floresta e do vulcão (aldeão na mesma escala)", [
        ("Fadas A, B, C (separadas), corujas A, B, C, cervo-branco C", [
            ("Fadas", villager(-14, 0) + [at("fauna/fairy_a", 0, 12, 0), at("fauna/fairy_b", 8, 16, 0), at("fauna/fairy_c", 16, 10, 0)], s, 20),
            ("Corujas", villager(-14, 0) + [at("fauna/owl_a", 0, 0, 0), at("fauna/owl_b", 16, 0, 0), at("fauna/owl_c", 32, 0, 0)], s * 0.8, 20),
            ("Cervo-branco", villager(-20, 0) + [at("fauna/whitedeer", 8, 0, 0)] + [at("fauna/whitedeer_leg_" + n, 8 + px, py, pz) for n, (px, py, pz) in
                (("fl", (-3, 7, 9)), ("fr", (4, 7, 9)), ("bl", (-3, 7, -8)), ("br", (4, 7, -8)))], s * 0.8, 60)]),
        ("Espíritos (escala 1,32): cervo, urso e lobo", [
            (n, villager(-30, 0) + [scaled("fauna/spirit_" + m, sp)], s * 0.7, 50) for n, m in (("Cervo", "deer"), ("Urso", "bear"), ("Lobo", "wolf"))]),
        ("Vulcão: abutre B, escaravelho C, salamandras A, B, C", [
            ("Abutre", villager(-20, 0) + [at("fauna/vulture", 0, 0, 0), at("fauna/vulture_wing_r", 5, 15, -3), at("fauna/vulture_wing_l", -5, 15, -3)], s, 30),
            ("Escaravelho", villager(-24, 0) + [at("fauna/beetle")], s, 40),
            ("Salamandras", villager(-24, 0) + [at("fauna/salamander_a", 0, 0, 0), at("fauna/salamander_b", 25, 0, 0), at("fauna/salamander_c", 50, 0, 0)], s * 0.6, 40)]),
    ])
    gk = 1.32
    gp = {"head": (0, 24, 18), "arm_r": (31, 19, 10), "arm_l": (-31, 19, 10), "leg_r": (13, 15, -22), "leg_l": (-13, 15, -22)}
    guardian = [scaled("fauna/guardian", gk)] + [scaled("fauna/guardian_" + n, gk, *(v * gk for v in p)) for n, p in gp.items()]
    ep = {"head": (0, 29, 2), "shoulder_r": (8, 22, 2), "shoulder_l": (-8, 22, 2), "fist_r": (20, 14, 5), "fist_l": (-20, 14, 5)}
    elemental = [at("fauna/elemental")] + [at("fauna/elemental_" + n, *p) for n, p in ep.items()]
    board(os.path.join(out, "lote-h4-elemental-guardiao.png"), "Adendo H4 · elemental B3 (o fogo é partícula) e grande guardião B8 (escala 1,32)", [
        ("Elemental B3 montado pelas partes", [("Aldeão e elemental", villager(-34, 0) + elemental, s * 0.8, 20), ("De lado", elemental, s * 0.8, 100)]),
        ("Grande guardião B8 montado pelas partes, as raízes no chão (y 0)", [("Aldeão e guardião", villager(-80, 40) + guardian, 2.4, 30),
                                                                              ("De lado", guardian + [floor(-7, 7, -6, 7)], 2.4, 100)]),
    ])
    legs = {"wolf": {"fl": (-3, 5, 7), "fr": (3, 5, 7), "bl": (-3, 5, -7), "br": (3, 5, -7)},
            "bear": {"fl": (-8, 5, 12), "fr": (8, 5, 12), "bl": (-7, 5, -10), "br": (7, 5, -10)},
            "deer": {"fl": (-3, 7, 9), "fr": (4, 7, 9), "bl": (-3, 7, -8), "br": (4, 7, -8)}}
    def form(n):
        return [at("fauna/druid_" + n)] + [at("fauna/druid_" + n + "_leg_" + l, *p) for l, p in legs[n].items()]
    owl_air = [at("fauna/druid_owl_flying"), at("fauna/druid_owl_wing_r", 7, 11, 0), at("fauna/druid_owl_wing_l", -7, 11, 0)]
    board(os.path.join(out, "lote-h4-formas.png"), "Adendo H4 · formas do Druida, Bosque A (o Druida A2 na mesma escala)", [
        ("Lobo, urso e cervo", [(t, robed("druid", -24, 0) + form(n), s * 0.7, 50) for n, t in (("wolf", "Lobo"), ("bear", "Urso"), ("deer", "Cervo"))]),
        ("Coruja: pousada e de asas abertas (a mesma forma)", [("Pousada", robed("druid", -20, 0) + [at("fauna/druid_owl")], s, 25), ("Asas abertas", owl_air, s, 15)]),
    ])


if __name__ == "__main__":
    pasta = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "Captures", "Arte-integrada")
    if len(sys.argv) > 2 and sys.argv[2] == "h4":
        lote_h4(pasta)
    else:
        lote_a(pasta)
