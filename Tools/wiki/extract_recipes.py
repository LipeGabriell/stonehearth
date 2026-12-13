"""Reads the game's code and writes the recipe wiki's data (items, recipes, placed objects)."""
import re, json, sys
def rd(p): return open(p, encoding='utf-8').read()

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
names = parse_switch(switch_block(colony, 'public static string Name(Item item)'), 'Item', r'"([^"]*)"')
colors = parse_switch(switch_block(colony, 'public static UnityEngine.Color32 Color(Item item)'), 'Item', r'new UnityEngine\.Color32\((\d+), (\d+), (\d+)')
values = parse_switch(switch_block(colony, 'public static int Value(Item item)'), 'Item', r'(\d+)')
food = parse_switch(switch_block(colony, 'public static float FoodValue(Item item)'), 'Item', r'([\d.]+)f?')
furn = colony[colony.index('public static bool IsFurniture(Item item)'):]
furn = furn[:furn.index(';')]
furniture = set(re.findall(r'Item\.(\w+)', furn))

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
        need.append([args[k].replace('Item.', ''), int(args[k + 1])])
    for key in re.findall(r'PartKind\.(\w+)', m.group(1)):
        costs[key] = need

prod = rd('Voxels/Colony/Production.cs')
recipes = []
for m in re.finditer(r'new RecipeDef \{([^}]*)\}', prod):
    body = m.group(1)
    def f(name, cast=str):
        v = re.search(name + r'\s*=\s*([^,]+)', body)
        return cast(v.group(1).strip()) if v else None
    r = {
        'name': f('Name').strip('"'),
        'profession': (f('Profession') or '').replace('Profession.', ''),
        'station': (f('Station') or '').replace('PartKind.', ''),
        'out': (f('Out') or '').replace('Item.', ''),
        'count': int(f('OutCount') or 1),
        'seconds': float((f('Seconds') or '0').rstrip('f')),
        'level': int(f('MinLevel') or 0),
        'origin': (re.search(r'Origin\.(\w+)', f('Origin') or '') or [None, ''])[1],
        'in': [],
    }
    for a, n in (('In1', 'N1'), ('In2', 'N2'), ('In3', 'N3')):
        it = f(a)
        if it: r['in'].append([it.replace('Item.', ''), int(f(n) or 1)])
    recipes.append(r)

data = {
    'items': [{'id': k, 'n': items[k], 'name': names.get(k, k), 'color': '#%02x%02x%02x' % tuple(int(c) for c in colors[k]) if k in colors else '#999',
               'value': int(values.get(k, 0)), 'food': float(food.get(k, 0) or 0), 'furniture': k in furniture} for k in sorted(items, key=items.get)],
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
