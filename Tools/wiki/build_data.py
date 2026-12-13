"""Builds the recipe wiki's data.json from the game's code: runs extract_recipes.py, then adds
where each natural thing comes from, each item's tier (how many steps from raw), the trade each
tool gives, forged recipes, and the building blocks. Leaves out what can no longer be placed.

Usage (from Assets/Game): python ../../Tools/wiki/build_data.py ../../reports/receitas/data.json
"""
import json, os, re, subprocess, sys

out = sys.argv[1]
here = os.path.dirname(os.path.abspath(__file__))
subprocess.run([sys.executable, os.path.join(here, 'extract_recipes.py'), out], check=True)
d = json.load(open(out, encoding='utf-8'))

# Forged recipes (Smithing): made at the anvil with a forge near it.
prod = open('Voxels/Colony/Production.cs', encoding='utf-8').read()
forged = set(re.findall(r'Name = "([^"]+)"[^}]*Forged = true', prod))
for r in d['recipes']:
    r['forged'] = r['name'] in forged

# A part named by the switch's default (`_ => "cadeira"`) has no case of its own: give it that name.
parts_src = open('Voxels/Mechanics/MechanicalParts.cs', encoding='utf-8').read()
name_switch = parts_src[parts_src.index('public static string Name(PartKind kind)'):]
default = re.search(r'_ => "([^"]+)"', name_switch[:name_switch.index('};')])
if default:
    for p in d['parts']:
        if p['name'] == p['id']:
            p['name'] = default.group(1)

# Objects that are no longer placed (kept in the game only for old saves).
gone = {'Watchtower'}
d['parts'] = [p for p in d['parts'] if p['id'] not in gone]

src = {
    'Log': 'Lenhador corta árvores (2 a 20 toras, conforme o tamanho da árvore)',
    'Stone': 'Minerador cava pedra; volta também ao desmontar tijolo de pedra e estrada',
    'DarkStone': 'Cavar o miolo escuro dos paredões',
    'Sandstone': 'Cavar o arenito do deserto',
    'Coal': 'Veios de carvão na rocha (escondidos até alguém ver)',
    'CopperOre': 'Veios de cobre; também nas expedições do cartógrafo',
    'IronOre': 'Veios de ferro; também nas expedições do cartógrafo',
    'GoldOre': 'Veios de ouro, fundos na rocha',
    'TinOre': 'Veios de estanho',
    'SilverOre': 'Veios de prata; também nas expedições do cartógrafo',
    'Clay': 'Cavar a argila sob a grama nas margens dos rios',
    'Grain': 'Fazendeiro colhe no campo de trigo',
    'Carrot': 'Campo de cenoura', 'Turnip': 'Campo de nabo', 'Corn': 'Campo de milho', 'Pumpkin': 'Campo de abóbora',
    'Flax': 'Campo de linho', 'Dye': 'Campo de flor de tinta',
    'Berries': 'Colher arbustos de frutinhas (4 por arbusto)',
    'Herbs': 'Vem junto ao colher frutinhas; também nas expedições',
    'Mushroom': 'Colher cogumelos (3 por moita); também nas expedições',
    'Apple': 'Colher as maçãs das macieiras', 'Orange': 'Colher as laranjas das laranjeiras',
    'Sapling': 'Às vezes cai de uma árvore cortada; também nas expedições',
    'Fish': 'Pescador, na beira da água',
    'Honey': 'Colmeia cheia, colhida pelo fazendeiro (o apicultor colhe 50% a mais)',
    'Wax': 'Junto com o mel, na colmeia',
    'Egg': 'Galinheiro', 'Wool': 'Pastor tosquia as ovelhas do pasto',
    'Meat': 'Caçador (escolhendo carne) ou ovelha excedente abatida pelo pastor',
    'Trophy': 'Derrotar o chefe orc num ataque',
}
made = {r['out'] for r in d['recipes']}
for it in d['items']:
    it['natural'] = it['id'] not in made
    it['source'] = src.get(it['id'], '')
    if it['natural'] and not it['source']:
        print('no source for', it['id'])

# Tiers: natural 0; crafted = 1 + its deepest ingredient, by its shallowest recipe.
depth = {it['id']: 0 for it in d['items'] if it['natural']}
for _ in range(30):
    for r in d['recipes']:
        if all(i in depth for i, _ in r['in']):
            v = 1 + max(depth[i] for i, _ in r['in'])
            if r['out'] not in depth or v < depth[r['out']]:
                depth[r['out']] = v
for it in d['items']:
    it['depth'] = depth.get(it['id'], -1)
    it['icon'] = True

d['toolOf'] = {item: prof for prof, item in d['tools'].items()}
d['blocks'] = [
    ['Tábuas, telhas de madeira, madeira escura, escada', 'Plank'],
    ['Tijolo de pedra, estrada', 'Stone'],
    ['Tijolo de pedra escura', 'DarkStone'],
    ['Tijolo de arenito', 'Sandstone'],
    ['Tijolo de barro', 'ClayBrick'],
]
d['levels'] = {'0': 'qualquer nível', '1': 'experiente', '2': 'mestre'}
d['origins'] = {'Valley': 'só gente do vale', 'Mountain': 'só gente das montanhas', 'Coast': 'só gente da costa'}
d['stations'] = {p['id']: p['name'] for p in d['parts']}
for p in d['parts']:
    p['icon'] = True
json.dump(d, open(out, 'w', encoding='utf-8'), ensure_ascii=False)
from collections import Counter
print('tiers', dict(Counter(min(it['depth'], 3) for it in d['items'])), '| forged', sorted(forged))
