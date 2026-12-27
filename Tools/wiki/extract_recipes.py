"""Writes the recipe wiki's data (items, recipes, placed objects): items and recipes from their sheets
(Assets/StreamingAssets/Fichas/itens and receitas), the rest from the game's code. Run from Assets/Game."""
import glob, re, json, sys
def rd(p): return open(p, encoding='utf-8').read()

def sheets(folder):
    """Every sheet of a folder: a file has one or a list of them."""
    out = []
    for path in sorted(glob.glob('../StreamingAssets/Fichas/' + folder + '/*.json')):
        d = json.loads(rd(path))
        out += d if isinstance(d, list) else [d]
    return out

def switch_block(src, start):
    i = src.index(start)
    j = src.index('};', i)
    return src[i:j]

def parse_switch(block, prefix, value_re):
    out = {}
    for line in block.splitlines():
        m = re.match(r'\s*((?:' + prefix + r'\.\w+(?:\s*or\s*)?)+)\s*=>\s*(.+?),?\s*(//.*)?$', line)
        if not m: continue
        keys = re.findall(prefix + r'\.(\w+)', m.group(1))
        v = re.match(value_re, m.group(2).strip())
        if not v: continue
        for k in keys: out.setdefault(k, v.groups() if len(v.groups()) > 1 else v.group(1))
    return out

colony = rd('Voxels/Construction/Colony.cs')
enum = colony[colony.index('public enum Item'):]
enum = enum[:enum.index('}')]
items = {m.group(1): int(m.group(2)) for m in re.finditer(r'^\s+(\w+) = (\d+),', enum, re.M)}
item_sheets = {i['id']: i for i in sheets('itens')}

comp = rd('Voxels/Colony/ColonyComponents.cs')
profs = parse_switch(switch_block(comp, 'public static string Name(Profession p)'), 'Profession', r'"([^"]*)"')
tools = parse_switch(switch_block(comp, 'public static bool Tool(Profession p, out Item tool)'), 'Profession', r'Item\.(\w+)')

parts_src = rd('Voxels/Mechanics/MechanicalParts.cs')
parts = parse_switch(switch_block(parts_src, 'public static string Name(PartKind kind)'), 'PartKind', r'"([^"]*)"')
beauty = parse_switch(switch_block(parts_src, 'public static float Beauty(PartKind kind)'), 'PartKind', r'([\d.]+)f')
coins = parse_switch(switch_block(parts_src, 'public static int CoinCost(PartKind kind)'), 'PartKind', r'(\d+)')
penum = parts_src[parts_src.index('public enum PartKind'):]
penum = penum[:penum.index('}')]
part_order = re.findall(r'^\s+(\w+),', penum, re.M)

vc = rd('Voxels/Colony/VillagerComponents.cs')
costs_block = switch_block(vc, 'public static ObjectBuild For(PartKind kind)')
costs = {}
for line in costs_block.splitlines():
    m = re.match(r'\s*((?:PartKind\.\w+(?:\s*or\s*)?)+)\s*=>\s*Cost\(([^)]*)\)', line)
    if not m: continue
    args = [a.strip() for a in m.group(2).split(',')]
    need = []
    for k in range(0, len(args) - 1, 2):
        n = args[k + 1]
        if not n.isdigit():  # WellCost.Stone: the constant's own value
            cls, name = n.split('.')
            n = re.search(r'class ' + cls + r'\b.*?\b' + name + r' = (\d+)', vc, re.S).group(1)
        need.append([args[k].replace('Item.', ''), int(n)])
    for key in re.findall(r'PartKind\.(\w+)', m.group(1)):
        costs[key] = need

recipes = []
for r in sorted(sheets('receitas'), key=lambda r: (r.get('ordem', 100000), r['id'])):
    (out, count), = r['faz'].items()
    locks = r.get('liberada_por', [])
    recipes.append({
        'id': r['id'], 'name': r['nome'], 'profession': r['oficio'], 'station': r['oficina'], 'out': out, 'count': count,
        'seconds': float(r['segundos']), 'level': r.get('nivel', 0), 'forged': r.get('forjada', False), 'locks': locks,
        'origin': next((k.split(':')[1] for k in locks if k.startswith('origem:')), ''),
        'in': [[k, n] for k, n in r['usa'].items()],
    })

data = {
    'items': [{'id': k, 'n': items[k], 'name': i['nome'], 'color': '#' + i['cor'].lower(), 'value': i['valor'],
               'food': float(i.get('comida', {}).get('mata_fome', 0)), 'furniture': i.get('movel', False), 'from': i.get('vem_de', '')}
              for k in sorted(items, key=items.get) for i in [item_sheets[k]]],
    'recipes': recipes,
    'professions': profs,
    'tools': tools,
    'parts': [{'id': p, 'name': parts.get(p, p), 'cost': costs.get(p, []), 'coins': int(coins.get(p, 0)), 'beauty': float(beauty.get(p, 0))} for p in part_order],
}
json.dump(data, open(sys.argv[1], 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print(len(data['items']), 'items', len(recipes), 'recipes', len(data['parts']), 'parts')
missing = [i['id'] for i in data['items'] if i['name'] == i['id']]
print('items without a name:', missing)
print('recipes with odd fields:', [r['name'] for r in recipes if not r['out'] or not r['in']])
