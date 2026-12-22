"""Confere os geradores portados do pacote de arte aprovada (Captures/Arte/Modelos-Astra) contra
os VOX dele: mesma geometria e mesmas cores (as do estudo passadas pela conciliação de paleta).

    python Tools/voxart/confere_astra.py . D:/Projetos/stonehearth/Captures/Arte/Modelos-Astra lavoura

Lote A: lança, suporte (vazio), poço e, com "lavoura", as culturas e a terra do lote 7."""
import sys, os
repo, pkg = sys.argv[1], sys.argv[2]
sys.path.insert(0, os.path.join(repo,'Tools/voxart'))
import voxfile, voxlib
def pkgcells(rel, lo):
    """As células de um VOX do pacote nos eixos do jogo (a translação não importa: normaliza-se)."""
    sc = voxfile.read_scene(os.path.join(pkg, rel)); size, vox = sc.models[0]
    pal = sc.palette
    return {(x,z,-y): pal[i-1][:3] for (x,y,z),i in vox.items()}
def norm(cells):
    mn=[min(p[k] for p in cells) for k in range(3)]
    return {(p[0]-mn[0],p[1]-mn[1],p[2]-mn[2]):c for p,c in cells.items()}
def rgb(i): h=voxlib.COLORS[i]; return tuple(int(h[k:k+2],16) for k in (0,2,4))
def compare(name, model_cells, rel, remap=None):
    a = norm({p:rgb(i) for p,i in model_cells.items()}); b = norm(pkgcells(rel,None))
    if remap: b = {p: rgb(voxlib.INDEX[remap['%02x%02x%02x'%col]]) if '%02x%02x%02x'%col in remap else col for p,col in b.items()}
    geo = set(a)==set(b); col = a==b
    diff = len(set(a)^set(b)); cd = sum(1 for p in a if p in b and a[p]!=b[p])
    print(f"{name:28s} {rel:32s} geometria {'IGUAL' if geo else 'DIF %d'%diff}  cores {'IGUAIS' if col else 'DIF %d'%cd}")
    return geo and col
import villager, things
ok = True
ok &= compare('spear_study', villager.spear_study().v, 'vox/01/lanca-B.vox')
ok &= compare('weaponrack (vazio)', things.weaponrack().v, 'vox/01/suporte-B.vox')
ok &= compare('well', things.well().v, 'vox/01/poco-A-madeira.vox')
if len(sys.argv)>3:
    import lavoura
    for key,letter in lavoura.CHOSEN.items():
        for age,st in enumerate(lavoura.STAGES):
            ok &= compare(f'{key}_{st}', lavoura.study_bed(key,age), f'vox/07/{key}-{letter}-{age}.vox', lavoura.HEX)
    for w in range(3):
        ok &= compare(f'terra {w}', lavoura.study_bed(None,0,water=w), f'vox/07/terra-A-{w}.vox', lavoura.HEX)
print('TUDO IGUAL' if ok else 'HÁ DIFERENÇAS')
