using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Uma peça de madeira em chamas (a lava, o Mago, o pote, o sopro): some quando o fogo acaba.</summary>
    public struct BurningPart : IComponentData
    {
        public double Until;
    }

    /// <summary>O que o fogo faz na vila (H4-6): só queima o que a lava, o Mago, o pote ou o sopro tocam;
    /// nunca se espalha de uma casa para a outra.</summary>
    public static class Fire
    {
        /// <summary>Peças feitas de madeira (móvel, porta, portão, cerca, máquina de cerco, passadiço…).</summary>
        public static bool Wooden(PartKind kind) => kind switch
        {
            PartKind.Shaft or PartKind.VerticalShaft or PartKind.Gearbox or PartKind.HandCrank or PartKind.WaterWheel => true,
            PartKind.Workbench or PartKind.Bed or PartKind.Table or PartKind.SideTable or PartKind.Chair or PartKind.Window or PartKind.Door => true,
            PartKind.Chest or PartKind.Crate or PartKind.Strongbox or PartKind.MarketStall or PartKind.TrainingDummy or PartKind.ApprenticeBench => true,
            PartKind.LampPost or PartKind.Beehive or PartKind.Fence or PartKind.Gate or PartKind.Trap or PartKind.TrophyStand or PartKind.AntlerTrophy or PartKind.Loom => true,
            PartKind.ClothBanner or PartKind.ChainSprocket or PartKind.Windmill or PartKind.Windmill2 or PartKind.Windmill3 or PartKind.Windmill4 => true,
            PartKind.Ballista or PartKind.Catapult or PartKind.AlchemyBench or PartKind.WeaponRack or PartKind.MayorDesk or PartKind.IceBox or PartKind.Tent => true,
            PartKind.OfferingPost => true,
            _ => false,
        };

        /// <summary>A peça que está lá: a porta e o portão de madeira ancestral (H4-5) não queimam.</summary>
        public static bool Wooden(in MechanicalPart p) => Wooden(p.Kind) && !PartStyles.IsAncient(p.Kind, p.OpeningStyle);

        /// <summary>
        /// O ponto único onde a madeira queimada some do mundo (bloco ou peça): o que é árvore, o que
        /// era da vila. A floresta ancestral (H4-5) liga aqui o −20 de Favor por dia quando o que
        /// queima é árvore dentro dela; o resto do jogo só lê o acontecimento.
        /// </summary>
        public static void Burned(EntityManager em, int3 at, ushort block, PartKind part, bool isPart)
        {
            bool tree = !isPart && (block == BlockIds.Log || block == BlockIds.OakLeaves || block == BlockIds.PineLeaves);
            BurnedCount++;
            if (tree) TreesBurned++;
            if (tree) AncientForests.TreeBurned(em, at); // H4-5: a floresta sente o fogo
            if (isPart) Pieces.Burned(em, (float3)at); // Ofícios: o que a peça guardava queima com as peças dele
            OnBurned?.Invoke(em, at, tree);
        }

        /// <summary>Quem quiser saber (a floresta de H4-5): (mundo, onde, se era árvore).</summary>
        public static System.Action<EntityManager, int3, bool> OnBurned;
        /// <summary>Tests and tools: how much burned since the start.</summary>
        public static int BurnedCount, TreesBurned;

        /// <summary>Nenhuma peça ocupa célula a mais de tantos blocos (no plano) da âncora: o que está mais
        /// longe do fogo nem tem as células olhadas.</summary>
        public const int PartReach = 8;

        /// <summary>Acende a madeira num raio (blocos e peças): o pote incendiário, a lança e o muro do Mago, o sopro.</summary>
        public static void Ignite(EntityManager em, int3 centre, int radius, double now)
        {
            var one = new NativeArray<int3>(1, Allocator.Temp);
            one[0] = centre;
            Ignite(em, one, radius, now);
            one.Dispose();
        }

        /// <summary>O mesmo em vários pontos de uma vez (as explosões de magma), com uma passada só pelas peças.</summary>
        public static void Ignite(EntityManager em, NativeArray<int3> centres, int radius, double now)
        {
            VoxelReader w = VoxelReader.Create(em);
            foreach (int3 centre in centres)
                for (int y = -radius; y <= radius; y++)
                for (int z = -radius; z <= radius; z++)
                for (int x = -radius; x <= radius; x++)
                {
                    int3 c = centre + new int3(x, y, z);
                    if (math.lengthsq(new float3(x, y, z)) > radius * radius + 0.01f) continue;
                    if (Lava.Burns(w.Block(c))) Lava.Request(em, new LavaRequest { Voxel = c, Kind = LavaRequestKind.Ignite });
                }
            // As peças em bloco (sem uma consulta por peça), a distância antes de tudo.
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>(), ComponentType.Exclude<BurningPart>());
            using var entities = q.ToEntityArray(Allocator.Temp);
            using var parts = q.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
            var cells = new NativeList<int3>(32, Allocator.Temp);
            var hits = new NativeList<Entity>(32, Allocator.Temp);
            for (int i = 0; i < parts.Length; i++)
            {
                MechanicalPart p = parts[i];
                bool near = false;
                for (int k = 0; k < centres.Length; k++) near |= math.cmax(math.abs(p.Anchor.xz - centres[k].xz)) <= radius + PartReach;
                if (!near || !Wooden(p)) continue;
                cells.Clear();
                PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
                bool hit = false;
                for (int j = 0; j < cells.Length && !hit; j++)
                    for (int k = 0; k < centres.Length; k++) hit |= math.distancesq((float3)cells[j], (float3)centres[k]) <= radius * radius + 0.01f;
                if (hit) hits.Add(entities[i]);
            }
            Burn(em, hits.AsArray(), now);
            CartFires.Ignite(em, centres, radius, now);
            hits.Dispose();
            cells.Dispose();
        }

        /// <summary>Põe a arder, de uma vez, as peças dadas (nenhuma ardia).</summary>
        public static void Burn(EntityManager em, NativeArray<Entity> parts, double now)
        {
            if (parts.Length == 0) return;
            em.AddComponent<BurningPart>(parts);
            foreach (Entity e in parts) em.SetComponentData(e, new BurningPart { Until = now + LavaRules.BurnSeconds });
        }

        /// <summary>A peça de madeira tocada (a até 1 bloco de lava) começa a arder.</summary>
        public static bool NearLava(in NativeHashMap<int3, LavaCell> lava, in MechanicalPart p, NativeList<int3> scratch)
        {
            scratch.Clear();
            PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, scratch);
            int3 lo = scratch[0], hi = scratch[0];
            for (int i = 1; i < scratch.Length; i++) { lo = math.min(lo, scratch[i]); hi = math.max(hi, scratch[i]); }
            return Lava.Near(lava, lo, hi, LavaRules.BurnReach);
        }
    }

    /// <summary>O calor da lava e do vulcão (H4-6): a até 3 blocos de lava e no interior do vulcão.</summary>
    public static class Heat
    {
        public static bool IsHot(in NativeHashMap<int3, LavaCell> lava, in VolcanoSite volcano, int3 feet) =>
            Lava.Near(lava, feet, feet + new int3(0, 1, 0), LavaRules.HeatReach) || (volcano.Has && VolcanoShape.Interior(volcano, feet));

        public static bool IsHot(EntityManager em, int3 feet)
        {
            Lava.TryState(em, out LavaState s);
            return IsHot(s.Cells, VolcanoOf(em), feet);
        }

        public static VolcanoSite VolcanoOf(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(WorldMapData));
            return q.IsEmpty ? default : q.GetSingleton<WorldMapData>().Map.Volcano;
        }

        /// <summary>Sem traje, no quente: trabalha tanto (20% mais devagar) e perde 1% da vida a cada 10 s.</summary>
        public const float WorkFactorHot = 0.8f, HurtPerSecond = 0.001f;

        public static bool Suited(EntityManager em, Entity v) =>
            (em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).Suit) || FireMage.Is(em, v);

        public static float WorkFactor(EntityManager em, Entity v) =>
            em.HasComponent<HeatFelt>(v) && em.GetComponentData<HeatFelt>(v).Hot && !Suited(em, v) ? WorkFactorHot : 1f;

        // ------------------------------------------------------------------ combustível

        /// <summary>Oficinas de fogo que a lava aquece: fornalha, forja, forno e forno de oleiro.</summary>
        public static bool IsHeated(PartKind kind) => kind is PartKind.Smelter or PartKind.Forge or PartKind.Oven or PartKind.Kiln;

        static bool IsFuel(Item item) => item == Item.Log || item == Item.Coal;

        /// <summary>A peça (oficina de fogo) está a até 2 blocos de lava.</summary>
        public static bool StationHeated(EntityManager em, Entity station)
        {
            if (!em.Exists(station) || !em.HasComponent<MechanicalPart>(station)) return false;
            MechanicalPart p = em.GetComponentData<MechanicalPart>(station);
            if (!IsHeated(p.Kind) || !Lava.TryState(em, out LavaState s)) return false;
            var cells = new NativeList<int3>(16, Allocator.Temp);
            PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
            int3 lo = cells[0], hi = cells[0];
            for (int i = 1; i < cells.Length; i++) { lo = math.min(lo, cells[i]); hi = math.max(hi, cells[i]); }
            cells.Dispose();
            return Lava.Near(s.Cells, lo, hi, LavaRules.FuelReach);
        }

        /// <summary>A receita como ela fica nesta oficina: junto à lava, o combustível (tora ou carvão) não é preciso.</summary>
        public static RecipeDef AtStation(EntityManager em, Entity station, RecipeDef r)
        {
            if (r.N2 > 0 && IsFuel(r.In2) && IsHeated(r.Station) && StationHeated(em, station)) r.N2 = 0;
            return r;
        }

        /// <summary>Para o plano das ordens: alguma oficina desse tipo está junto à lava.</summary>
        public static RecipeDef AnyStation(EntityManager em, RecipeDef r)
        {
            if (r.N2 <= 0 || !IsFuel(r.In2) || !IsHeated(r.Station)) return r;
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
                if (em.GetComponentData<MechanicalPart>(e).Kind == r.Station && MechanicsSystem.IsBuilt(em, e) && StationHeated(em, e)) { r.N2 = 0; break; }
            return r;
        }
    }

    /// <summary>O calor que um aldeão sente agora (H4-6), e se está com os pés na lava.</summary>
    public struct HeatFelt : IComponentData
    {
        public bool Hot, InLava, Warned;
        public float HurtCarry;
    }

    /// <summary>
    /// A lava na colônia: a madeira em peça que a lava toca arde 10 s e some (sem destroço); o que
    /// está no chão numa célula de lava some (salvo pedra, minério, metal, obsidiana e escama de dragão); o que
    /// queimou vai ao ponto único <see cref="Fire.Burned"/>. Barato sem lava: só olha a cada
    /// quarto de segundo.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class LavaFireSystem : SystemBase
    {
        float _look;
        EntityQuery _parts, _burning, _ground;
        NativeList<int3> _scratch;

        protected override void OnCreate()
        {
            _parts = GetEntityQuery(typeof(MechanicalPart));
            _burning = GetEntityQuery(typeof(BurningPart), typeof(MechanicalPart));
            _ground = GetEntityQuery(typeof(GroundItem));
            _scratch = new NativeList<int3>(32, Allocator.Persistent);
            RequireForUpdate<WorldTime>();
            RequireForUpdate<LavaState>();
        }

        protected override void OnDestroy()
        {
            if (_scratch.IsCreated) _scratch.Dispose();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (!Lava.TryState(em, out LavaState lava)) return;
            // O que a lava queimou, esfriou ou fez de obsidiana: ao ponto único do fogo.
            for (int i = 0; i < lava.Events.Length; i++)
            {
                LavaEvent e = lava.Events[i];
                if (e.Kind == LavaEventKind.Burned) Fire.Burned(em, e.Voxel, e.Was, default, false);
            }
            lava.Events.Clear();
            _look -= dt;
            if (_look > 0f) return;
            _look = 0.25f;

            // As peças em chamas que acabaram de arder somem.
            if (!_burning.IsEmpty)
            {
                using var burning = _burning.ToEntityArray(Allocator.Temp);
                foreach (Entity e in burning)
                {
                    if (!em.Exists(e) || em.GetComponentData<BurningPart>(e).Until > now) continue;
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    BurnPart(em, e, p);
                }
            }
            CartFires.Step(em, lava, now);
            if (lava.Cells.Count == 0) return;
            // As peças de madeira a até 1 bloco de lava pegam fogo.
            using (var parts = _parts.ToEntityArray(Allocator.Temp))
                foreach (Entity e in parts)
                {
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    if (!Fire.Wooden(p) || em.HasComponent<BurningPart>(e)) continue;
                    if (Fire.NearLava(lava.Cells, p, _scratch)) em.AddComponentData(e, new BurningPart { Until = now + LavaRules.BurnSeconds });
                }
            // O que está no chão numa célula de lava some (pedra, minério, metal, obsidiana e escama de dragão ficam).
            if (!_ground.IsEmpty)
            {
                using var ground = _ground.ToEntityArray(Allocator.Temp);
                foreach (Entity g in ground)
                {
                    GroundItem item = em.GetComponentData<GroundItem>(g);
                    if (!lava.Cells.ContainsKey(item.Cell) || Survives(item.Item)) continue;
                    em.DestroyEntity(g);
                    Pieces.Burned(em, (float3)item.Cell); // Ofícios: a peça no chão queima
                }
            }
        }

        /// <summary>O que não queima no chão: pedra, minério, metal e obsidiana, e a escama de dragão com a
        /// armadura feita dela.</summary>
        public static bool Survives(Item item) =>
            item == Item.Stone || item == Item.DarkStone || item == Item.Sandstone || item == Item.StoneBrick || ItemCatalog.IsOre(item)
            || item == Item.IronBar || item == Item.CopperBar || item == Item.BronzeBar || item == Item.SilverBar || item == Item.GoldBar
            || item == Item.Obsidian || item == Item.BlackIronOre || item == Item.BlackSteelBar || item == Item.IgneousCrystal || item == Item.IgneousCore
            || item == Item.SkyIronOre || item == Item.SkyIronBar || item == Item.DragonScale || item == Item.ScaleArmor;

        /// <summary>A peça some, sem destroço; um contêiner perde o que guardava.</summary>
        public static void BurnPart(EntityManager em, Entity part, in MechanicalPart p)
        {
            using (var q = em.CreateEntityQuery(typeof(Stockpile)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity pile in piles)
                    if (em.GetComponentData<Stockpile>(pile).Container == part) em.DestroyEntity(pile);
            int3 at = p.Anchor;
            PartKind kind = p.Kind;
            MechanicsApi.Remove(em, part);
            Fire.Burned(em, at, 0, kind, true);
            ColonyLog.Post(em, $"A lava queimou: {PartCatalog.Name(kind)}.", MessageKind.Danger, at);
        }
    }
}
