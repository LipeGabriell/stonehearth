using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Mapa e grupos A (escolhido em 20/12): o mapa do mundo com os assentamentos, os grupos em
    /// viagem, as carroças, a expedição, os trechos conhecidos e os perigos, por camada. Expedição B:
    /// um clique numa região abre o cartão da expedição (tempo, perigo, quem vai, o que leva, Partir).
    /// </summary>
    public partial class GameUI
    {
        static readonly string[] MapLayers = { "caminhos", "grupos fora", "perigos", "recursos" };
        readonly bool[] _mapLayer = { true, true, true, false };
        int2? _mapPick;

        const float MapW = 850f, MapH = 520f;

        /// <summary>O mapa com o cartão da expedição para uma região (também para as capturas).</summary>
        public void ShowExpeditionAt(int2 region)
        {
            _mapPick = region;
            OpenWindow("cidade", "Mapa");
        }

        void MapTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (configQuery.IsEmpty) return;
            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();
            int2 worldSize = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int2 regions = (worldSize + Regions.Size - 1) / Regions.Size;
            float scale = math.min(MapW / (regions.x * Regions.Size), MapH / (regions.y * Regions.Size));
            float width = regions.x * Regions.Size * scale, height = regions.y * Regions.Size * scale;
            Vector2 At(float2 xz) => new Vector2(xz.x * scale, height - xz.y * scale);
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            int2 home = Regions.Of(banner.xz);

            var filters = Cozy.Row(6);
            filters.style.marginBottom = 10;
            for (int i = 0; i < MapLayers.Length; i++)
            {
                int layer = i;
                Button chip = Cozy.Btn(MapLayers[i], () => { _mapLayer[layer] = !_mapLayer[layer]; RenderWindow(); },
                    _mapLayer[i] ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true);
                chip.name = "map-layer-" + i;
                filters.Add(chip);
            }
            Add(filters);

            var map = new VisualElement { name = "world-map" };
            map.style.width = width;
            map.style.height = height;
            map.style.alignSelf = Align.Center;
            map.style.backgroundColor = Cozy.Barra;
            Cozy.Border(map, Cozy.Moldura, 2f);
            map.style.overflow = Overflow.Hidden;
            float tile = Regions.Size * scale;
            for (int z = 0; z < regions.y; z++)
            for (int x = 0; x < regions.x; x++)
            {
                int2 region = new int2(x, z);
                bool known = region.Equals(home) || Journeys.Known(em, colony, region);
                var cell = new VisualElement();
                cell.style.position = Position.Absolute;
                cell.style.left = x * tile;
                cell.style.top = height - (z + 1) * tile;
                cell.style.width = tile - 1;
                cell.style.height = tile - 1;
                cell.style.backgroundColor = region.Equals(home) ? Cozy.Musgo : known ? Cozy.Hex(0x42603A) : Cozy.Fundo;
                cell.RegisterCallback<ClickEvent>(_ => { _mapPick = region; RenderWindow(); });
                map.Add(cell);
            }

            void Pin(float2 xz, string text, Cozy.ChipKind kind, string icon = null, System.Action click = null, string tip = null)
            {
                VisualElement pin = Cozy.Chip(text, kind, icon, kind == Cozy.ChipKind.Honey ? Cozy.Tinta : Cozy.Creme);
                pin.style.position = Position.Absolute;
                Vector2 p = At(xz);
                pin.style.left = p.x;
                pin.style.top = p.y;
                pin.style.translate = new Translate(Length.Percent(-50), Length.Percent(-50));
                pin.name = "map-pin";
                if (tip != null) pin.tooltip = tip;
                if (click != null) pin.RegisterCallback<ClickEvent>(e => { click(); e.StopPropagation(); });
                map.Add(pin);
            }

            // Os assentamentos e os vizinhos conhecidos (sempre).
            Pin(banner.xz, Settlements.Name(em, colony), Cozy.ChipKind.Honey, "icons/flag");
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Phase != OutpostPhase.Founded || p.Place == Entity.Null || !em.Exists(p.Place)) continue;
                Pin(p.Site.xz, Settlements.Name(em, p.Place), Cozy.ChipKind.Plain, "icons/flag");
            }
            using (var townQuery = em.CreateEntityQuery(typeof(Town)))
            using (var towns = townQuery.ToComponentDataArray<Town>(Allocator.Temp))
                foreach (Town t in towns) if (t.Known) Pin(t.Location, t.Name.ToString(), Cozy.ChipKind.Plain, "icons/church");

            // Caminhos: o que falta e as obras.
            if (_mapLayer[0])
            {
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CartBarrier>()))
                using (var barriers = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity b in barriers)
                    {
                        CartBarrier cb = em.GetComponentData<CartBarrier>(b);
                        Entity barrier = b;
                        Pin(cb.Cell.xz, cb.Bridge ? "falta ponte" : "falta rampa", Cozy.ChipKind.Alarm, "icons/estrada", () => OpenBarrier(barrier));
                    }
                foreach (Entity w in RoadWorks.All(em))
                {
                    RoadWork rw = em.GetComponentData<RoadWork>(w);
                    if (rw.Done) continue;
                    Entity work = w;
                    Pin(rw.A.xz, $"{RoadWorks.Name(rw.Kind)} · {WorkDone(em, w) * 100f:0}%", Cozy.ChipKind.Plain, "icons/hammer", () => OpenRoadWork(work));
                }
            }

            // Grupos fora: quem está na estrada, as carroças e a expedição.
            if (_mapLayer[1])
            {
                var carted = new HashSet<Entity>();
                foreach (Entity cart in Carts.All(em))
                {
                    Cart c = em.GetComponentData<Cart>(cart);
                    if (!OnRoad(em, c)) continue;
                    carted.Add(c.Group);
                    Entity driver = DriverOf(em, cart, c);
                    float h = CartHoursLeft(em, cart, c.Group);
                    Vector3 p = CartPosition(em, cart);
                    Entity one = cart;
                    Pin(new float2(p.x, p.z), (NameOf(em, driver) ?? $"Carroça {c.Id}") + (h >= 0f ? " · " + Hours(h) : ""), Cozy.ChipKind.Plain,
                        "items/wheelbarrow", () => OpenCart(one));
                }
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<TravelGroup>());
                using var groups = q.ToEntityArray(Allocator.Temp);
                foreach (Entity g in groups)
                {
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    if (t.Faction != TravelFaction.Village || carted.Contains(g) || !em.HasBuffer<TravelStep>(g)) continue;
                    DynamicBuffer<TravelStep> steps = em.GetBuffer<TravelStep>(g, true);
                    if (steps.Length == 0) continue;
                    int3 at = steps[math.clamp((int)t.Progress, 0, steps.Length - 1)].Cell;
                    int members = em.HasBuffer<TravelMember>(g) ? em.GetBuffer<TravelMember>(g, true).Length : 0;
                    float hours = t.Speed > 0f ? (steps.Length - 1 - t.Progress) / t.Speed / (WorldTime.DayLength / 24f) : -1f;
                    string label = t.Errand == TravelErrand.Expedition ? $"expedição · {members}"
                        : $"{t.Destination} · {members}" + (hours > 0f ? " · " + Hours(hours) : "");
                    Pin(at.xz, label, Cozy.ChipKind.Plain, "icons/people");
                }
            }

            // Perigos: os trechos que os orcs conhecem, o acampamento, as tocas achadas.
            if (_mapLayer[2])
            {
                foreach (OrcRoadKnown k in Ambushes.Known(em)) Pin(k.Cell.xz, "trecho conhecido", Cozy.ChipKind.Alarm, "icons/aviso");
                if (OrcCamps.Has(em, out _, out OrcCamp camp) && camp.Built) Pin(camp.Center.xz, "acampamento", Cozy.ChipKind.Alarm, "icons/espadas");
                if (em.HasBuffer<PredatorLair>(colony))
                    foreach (PredatorLair den in em.GetBuffer<PredatorLair>(colony, true))
                        if (den.Found) Pin(den.At.xz, den.Kind == WildAnimalKind.Bear ? "toca de urso" : "toca de lobos", Cozy.ChipKind.Alarm, "icons/aviso");
            }

            if (_mapPick.HasValue) ExpeditionCard(map, At, _mapPick.Value, banner);
            Add(map);
        }

        // ------------------------------------------------------------------ Expedição B

        void ExpeditionCard(VisualElement map, System.Func<float2, Vector2> at, int2 region, int3 banner)
        {
            EntityManager em = Em;
            float2 centre = (region * Regions.Size + Regions.Size / 2);
            int3 destination = new int3((int)centre.x, TerrainGenerator.SurfaceHeight((int)centre.x, (int)centre.y, VoxelWorldBootstrap.TerrainContextOf(em)) + 1, (int)centre.y);
            string name = $"Região {region.x + 1}, {region.y + 1}";
            using (var q = em.CreateEntityQuery(typeof(WorldMapData)))
                if (!q.IsEmpty)
                {
                    WorldMap world = q.GetSingleton<WorldMapData>().Map;
                    int place = WorldPlan.PlaceAt(centre, world.Plan);
                    if (place >= 0) name = WorldPlan.Name(world.Plan[place].Kind);
                }

            var card = HudPanel(Cozy.Column(), 10f, 10f);
            card.name = "expedition-card";
            card.style.position = Position.Absolute;
            card.style.width = 300;
            Vector2 p = at(centre);
            card.style.left = math.clamp(p.x + 20f, 0f, MapW - 310f);
            card.style.top = math.clamp(p.y - 40f, 0f, MapH - 240f);
            Cozy.Border(card, Cozy.Mel, 2f);
            card.RegisterCallback<ClickEvent>(e => e.StopPropagation());

            var head = Cozy.Row(6);
            head.Add(Cozy.Icon("icons/bussola", Cozy.Mel, 18f));
            Label title = Cozy.Txt(name, 14f, Cozy.Creme);
            title.style.flexGrow = 1;
            head.Add(title);
            head.Add(Cozy.Btn("×", () => { _mapPick = null; RenderWindow(); }, Cozy.BtnKind.Ghost, small: true));
            card.Add(head);

            Entity cartographer = FindAvailableCartographer(em);
            var members = new List<Entity>();
            if (cartographer != Entity.Null) { members.Add(cartographer); members.AddRange(Journeys.Companions(em, cartographer)); }
            bool hunter = false;
            foreach (Entity m in members) hunter |= em.GetComponentData<Villager>(m).Profession == Profession.Trapper;
            float blocks = math.distance(banner.xz, centre);
            int days = JourneyRules.Days(blocks);
            float danger = JourneyRules.DangerChance(Defense.Rules(em).Difficulty);
            var facts = Cozy.Row(6);
            facts.style.marginTop = 8;
            facts.Add(Cozy.Chip($"{days} {(days == 1 ? "dia" : "dias")}", Cozy.ChipKind.Plain, "icons/hourglass", Cozy.CremeSuave));
            facts.Add(Cozy.Chip($"perigo {danger * 100f:0}%", danger > 0f ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Plain));
            card.Add(facts);

            var who = Cozy.Row(4);
            who.style.marginTop = 8;
            who.style.flexWrap = Wrap.Wrap;
            if (cartographer == Entity.Null) who.Add(Cozy.Chip("sem cartógrafo livre", Cozy.ChipKind.Alarm));
            for (int i = 0; i < members.Count; i++)
            {
                Entity m = members[i];
                Villager v = em.GetComponentData<Villager>(m);
                if (i == 0) { who.Add(Cozy.Chip(v.Name.ToString(), Cozy.ChipKind.Honey)); continue; }
                Button off = Cozy.Btn(v.Name.ToString(), () => { Journeys.SetCompanion(Em, m, false); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true);
                off.tooltip = "Não vai";
                who.Add(off);
            }
            if (cartographer != Entity.Null && members.Count - 1 < JourneyRules.MostCompanions)
            {
                Button more = Cozy.Btn("+", () => { AddCompanion(cartographer); RenderWindow(); }, Cozy.BtnKind.Primary, small: true);
                more.tooltip = $"Até {JourneyRules.MostCompanions}";
                more.name = "expedition-more";
                who.Add(more);
            }
            card.Add(who);

            // O que leva: as provisões e uma dose de cura por cabeça (acima da reserva).
            int need = JourneyRules.Provisions(math.max(1, members.Count), days, hunter);
            ColonyStock stock = Colony.Stock(em);
            int food = 0;
            foreach (Item f in ItemCatalog.Foods) food += stock.Get(f);
            int spare = math.max(0, stock.Get(Item.HealingPotion) - Alchemy.Reserve(em, Potion.Healing));
            var carry = Cozy.Row(8);
            carry.style.marginTop = 8;
            VisualElement meals = Cozy.Ingredient(Item.Bread, need, food);
            meals.tooltip = $"Provisões · {food} de comida no estoque";
            carry.Add(meals);
            if (spare > 0) carry.Add(Cozy.Ingredient(Item.HealingPotion, math.min(spare, members.Count), spare));
            card.Add(carry);

            int2 toward = (int2)math.sign(centre - banner.xz);
            Button go = Cozy.Btn($"Partir · {members.Count}", () =>
            {
                if (Journeys.Send(Em, cartographer, toward, destination, out string why)) { _mapPick = null; Sounds.Ui("confirm", 0.4f); }
                else { Sounds.Ui("error", 0.4f); ColonyLog.Post(Em, Capital(why) + ".", MessageKind.Danger, banner); }
                RenderWindow();
            }, Cozy.BtnKind.Primary, "icons/bussola", small: true);
            go.name = "expedition-go";
            go.style.marginTop = 10;
            go.SetEnabled(cartographer != Entity.Null && food >= need);
            card.Add(go);
            map.Add(card);
        }

        /// <summary>+: o próximo adulto livre da vila vai junto.</summary>
        void AddCompanion(Entity cartographer)
        {
            EntityManager em = Em;
            List<Entity> now = Journeys.Companions(em, cartographer);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (v == cartographer || now.Contains(v) || em.HasComponent<ExpeditionCompanion>(v) || em.HasComponent<Child>(v)) continue;
                if (em.HasComponent<OnJourney>(v) || !VillagerSystem.CanDirect(em, v) || em.GetComponentData<Villager>(v).IsTrader) continue;
                Journeys.SetCompanion(em, v, true);
                return;
            }
        }
    }
}
