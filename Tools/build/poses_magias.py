"""Empacota as poses do conjurador (EXTRA-13) dos json do pacote de arte em Resources/Magias/poses.bytes.
Uso: python Tools/build/poses_magias.py <pasta Lote-3/magias>
Formato (int16): por magia, na ordem de ORDEM, 150 linhas (30 por segundo) de 34 números:
tronco, cabeça, mão do cajado e mão livre (posição × 64, rotação xyzw × 32767); o z de cada bota × 64;
a ponta do cajado × 64; a força do gesto × 4096."""
import json, struct, sys, pathlib
ORDEM = ['fazer-crescer', 'acalmar-fera', 'curar-a-terra', 'bola-de-fogo', 'lanca-de-fogo', 'muro-de-chamas', 'esfriar-a-lava', 'chamar-a-lava', 'acalmar-o-dragao',
         'lanca-de-fogo',  # o Passo de brasa é o mesmo gesto, e quem o leva de um lugar ao outro é a cena
         'raizes-aprisionadoras', 'revoada', 'espinheiros', 'pele-de-carvalho',
         'egide-de-cinzas', 'coracao-da-forja', 'chamado-da-alcateia', 'tempestade', 'voo-da-fenix']
src = pathlib.Path(sys.argv[1]); out = []
for nome in ORDEM:
    poses = json.loads((src / (nome + '.json')).read_text(encoding='utf-8'))['poses']
    if nome == 'voo-da-fenix':  # 12 s de prévia, com outros atores em cena: o gesto dele vai de 0,4 a 5,4 s
        poses = [{k: r['/' + k + '#1'] for k in ('torso_firemage', 'head', 'hand_left', 'hand', 'boot', 'boot_left')} for r in poses[12:162]]
        for i, r in enumerate(poses):
            x, y, z, w = r['hand_left']['q']; a, b, c = r['hand_left']['p']  # a ponta do cajado de fogo fica em (0, 0, 27) dele
            r['ponta_do_cajado'] = [a + 27 * 2 * (x * z + w * y), b + 27 * 2 * (y * z - w * x), c + 27 * (1 - 2 * (x * x + y * y))]
            r['forca_do_gesto'] = min(1, i / 15)
    assert len(poses) == 150, nome
    for r in poses:
        torso = 'torso_druid' if 'torso_druid' in r else 'torso_firemage'
        linha = []
        for peca in (torso, 'head', 'hand_left', 'hand'):
            linha += [v * 64 for v in r[peca]['p']] + [v * 32767 for v in r[peca]['q']]
        linha += [r['boot']['p'][2] * 64, r['boot_left']['p'][2] * 64] + [v * 64 for v in r['ponta_do_cajado']] + [r['forca_do_gesto'] * 4096]
        out += [max(-32768, min(32767, round(v))) for v in linha]
dst = pathlib.Path(__file__).resolve().parents[2] / 'Assets/Game/Client/Resources/Magias/poses.bytes'
dst.parent.mkdir(parents=True, exist_ok=True)
dst.write_bytes(struct.pack('<%dh' % len(out), *out)); print(dst, len(out) // 150 // len(ORDEM), 'números por linha')
