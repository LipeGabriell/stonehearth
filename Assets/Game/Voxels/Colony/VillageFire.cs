using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A fogueira da vila (EXTRA-10), na colônia: o nível de hoje e a obra do próximo. Sem o
    /// componente, é a fogueira do primeiro dia (nível 1). O lugar dela é VillageSpots.Campfire.
    /// </summary>
    public struct VillageFire : IComponentData
    {
        /// <summary>1 a 4 (FireRules).</summary>
        public byte Level;
        /// <summary>O nível seguinte foi pedido: alguém traz o material e trabalha no lugar.</summary>
        public bool Building;
        /// <summary>O que já foi entregue de cada material da conta (FireBill).</summary>
        public int Have1, Have2, Have3;
        /// <summary>O trabalho feito com tudo entregue, de 0 a 1 (outro continua dali).</summary>
        public float Done;

        public int Have(int i) => i == 0 ? Have1 : i == 1 ? Have2 : Have3;

        public void Add(int i, int count)
        {
            if (i == 0) Have1 += count;
            else if (i == 1) Have2 += count;
            else Have3 += count;
        }
    }

    /// <summary>O que um nível pede: até três materiais e os segundos de trabalho no lugar.</summary>
    public struct FireBill
    {
        public Item Item1, Item2, Item3;
        public int Need1, Need2, Need3;
        public float Seconds;

        public Item ItemAt(int i) => i == 0 ? Item1 : i == 1 ? Item2 : Item3;
        public int NeedAt(int i) => i == 0 ? Need1 : i == 1 ? Need2 : Need3;
    }

    /// <summary>Os números da fogueira (VALORES DE TESTE), todos aqui.</summary>
    public static class FireRules
    {
        public const int First = 1, Stone = 2, Square = 3, Capital = 4, Top = Capital;
        /// <summary>Quantos materiais uma conta tem, no máximo.</summary>
        public const int Materials = 3;
        /// <summary>Quantos blocos o lugar ocupa para cada lado do meio (3 × 3) e de altura.</summary>
        public const int Half = 1, Height = 2;

        /// <summary>Blocos até onde aquece (o nível 1 é o de qualquer fogo, FrostRules.FireReach).</summary>
        static readonly float[] Warm = { FrostRules.FireReach, 8f, 10f, 12f };
        /// <summary>Blocos até onde o trabalho à noite segue no ritmo do dia (o nível 1, Lighting.Reach).</summary>
        static readonly float[] Light = { Lighting.Reach, 10f, 12f, 14f };
        /// <summary>Blocos de claro na caverna (o nível 1, CaveRules.FireRadius).</summary>
        static readonly float[] Cave = { CaveRules.FireRadius, 12f, 14f, 16f };
        /// <summary>O alcance da luz desenhada à noite.</summary>
        static readonly float[] Glow = { 22f, 28f, 33f, 38f };

        /// <summary>Da Lareira da praça em diante: ânimo a mais na festa da colheita e na do reino, em centésimos.</summary>
        public const int FestivalMood = 5;
        /// <summary>Chama da capital: chance a mais por dia de passar um viajante.</summary>
        public const float TravellerChance = 0.15f;
        /// <summary>Chama da capital: vezes a espera entre um imigrante e outro.</summary>
        public const float ImmigrantWait = 0.75f;

        static int At(int level) => math.clamp(level, First, Top) - 1;
        public static float WarmReach(int level) => Warm[At(level)];
        public static float LightReach(int level) => Light[At(level)];
        public static float CaveRadius(int level) => Cave[At(level)];
        public static float GlowRange(int level) => Glow[At(level)];

        public static string Name(int level) => level switch
        {
            Stone => "Fogueira de pedra",
            Square => "Lareira da praça",
            >= Capital => "Chama da capital",
            _ => "Fogueira",
        };

        /// <summary>O que é preciso para chegar a este nível (o primeiro vem com a vila).</summary>
        public static FireBill Bill(int level) => level switch
        {
            Stone => new FireBill { Item1 = Item.Stone, Need1 = 12, Item2 = Item.Log, Need2 = 4, Seconds = 30f },
            Square => new FireBill { Item1 = Item.Stone, Need1 = 20, Item2 = Item.StoneBrick, Need2 = 16, Item3 = Item.BronzeBar, Need3 = 4, Seconds = 45f },
            Capital => new FireBill { Item1 = Item.BronzeBar, Need1 = 8, Item2 = Item.GoldBar, Need2 = 4, Item3 = Item.Crystal, Need3 = 4, Seconds = 60f },
            _ => default,
        };
    }

    /// <summary>A fogueira da vila: o nível, a obra do próximo e o lugar que ela ocupa.</summary>
    public static class VillageFires
    {
        public static VillageFire Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            VillageFire f = em.HasComponent<VillageFire>(colony) ? em.GetComponentData<VillageFire>(colony) : default;
            f.Level = (byte)math.clamp((int)f.Level, FireRules.First, FireRules.Top);
            return f;
        }

        public static void Set(EntityManager em, VillageFire f)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<VillageFire>(colony)) em.SetComponentData(colony, f);
            else em.AddComponentData(colony, f);
        }

        public static int Level(EntityManager em) => Of(em).Level;

        /// <summary>O nível mudado de uma vez, sem obra (testes e capturas). A peça vai junto se houver lugar.</summary>
        public static void SetLevel(EntityManager em, int level)
        {
            Set(em, new VillageFire { Level = (byte)math.clamp(level, FireRules.First, FireRules.Top) });
            if (!HasSpot(em)) return;
            if (level > FireRules.First) Settle(em);
            else if (Part(em) is var part && part != Entity.Null) MechanicsApi.Remove(em, part);
        }

        static bool HasSpot(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ColonyBanner));
            using var s = em.CreateEntityQuery(typeof(MechanicsState));
            return !q.IsEmpty && !s.IsEmpty;
        }

        /// <summary>A célula do meio da fogueira, no chão.</summary>
        public static int3 Cell(EntityManager em) => (int3)math.floor(VillageSpots.Campfire(em) + new float3(0f, 0.01f, 0f));

        /// <summary>A peça que guarda o lugar da fogueira (existe desde o primeiro pedido de melhoria), ou Null.</summary>
        public static Entity Part(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
                if (em.GetComponentData<MechanicalPart>(e).Kind == PartKind.VillageHearth) return e;
            return Entity.Null;
        }

        /// <summary>O que impede a fogueira de ocupar 3 × 3 com o meio aqui; null se cabe.</summary>
        public static string SpotProblem(EntityManager em, int3 centre)
        {
            using (var q = em.CreateEntityQuery(typeof(MechanicsState)))
                if (q.IsEmpty) return "o mundo ainda não está pronto";
            VoxelReader w = VoxelReader.Create(em);
            NativeHashMap<int3, Entity> occupied = MechanicsApi.State(em).Occupancy;
            Entity mine = Part(em);
            Entity colony = Colony.Ensure(em);
            int3 banner = em.HasComponent<ColonyBanner>(colony) ? em.GetComponentData<ColonyBanner>(colony).Cell : new int3(int.MinValue);
            for (int dz = -FireRules.Half; dz <= FireRules.Half; dz++)
            for (int dx = -FireRules.Half; dx <= FireRules.Half; dx++)
            {
                int3 cell = centre + new int3(dx, 0, dz);
                int3 below = cell - new int3(0, 1, 0);
                if (!w.IsLoaded(cell) || !w.IsLoaded(below)) return "este pedaço do vale ainda está carregando";
                if (!w.IsSolid(below)) return "precisa de um chão plano de 3 × 3 em volta dela";
                for (int y = 0; y < FireRules.Height; y++)
                {
                    int3 c = cell + new int3(0, y, 0);
                    if (w.IsSolid(c) || w.Block(c) == BlockIds.Water) return "precisa de um chão plano de 3 × 3 em volta dela";
                    if (occupied.TryGetValue(c, out Entity other) && other != mine) return $"há um objeto no lugar ({PartCatalog.Name(em.GetComponentData<MechanicalPart>(other).Kind)})";
                }
                if (cell.Equals(banner)) return "o estandarte está no lugar";
                if (Zones.StockpileAt(em, cell) != Entity.Null) return "há um estoque no lugar";
                if (Zones.FieldAt(em, cell) != Entity.Null) return "há um campo no lugar";
            }
            return null;
        }

        /// <summary>Por que não dá para pedir o próximo nível agora; null se dá.</summary>
        public static string Problem(EntityManager em)
        {
            VillageFire f = Of(em);
            if (f.Level >= FireRules.Top) return "já é o último nível";
            if (f.Building) return "a obra já foi pedida";
            return SpotProblem(em, Cell(em));
        }

        /// <summary>Pede o próximo nível: o lugar fica guardado e a obra espera quem traga o material.</summary>
        public static bool Begin(EntityManager em, out string why)
        {
            why = Problem(em);
            if (why != null) return false;
            VillageFire f = Of(em);
            Set(em, new VillageFire { Level = f.Level, Building = true });
            Settle(em);
            return true;
        }

        /// <summary>Desiste da obra: o que já foi entregue fica no chão ao lado, e o nível não muda.</summary>
        public static void Cancel(EntityManager em)
        {
            VillageFire f = Of(em);
            if (!f.Building) return;
            FireBill bill = FireRules.Bill(f.Level + 1);
            int3 beside = Beside(em);
            for (int i = 0; i < FireRules.Materials; i++)
                if (f.Have(i) > 0) StockpileOps.Drop(em, bill.ItemAt(i), f.Have(i), beside);
            Set(em, new VillageFire { Level = f.Level });
            // A fogueira do primeiro dia não prende o lugar: volta a ser só o fogo no chão.
            if (f.Level == FireRules.First && Part(em) is var part && part != Entity.Null) MechanicsApi.Remove(em, part);
        }

        /// <summary>Uma célula livre junto da fogueira.</summary>
        static int3 Beside(EntityManager em)
        {
            int3 centre = Cell(em);
            VoxelReader w = VoxelReader.Create(em);
            foreach (int2 d in new[] { new int2(2, 0), new int2(-2, 0), new int2(0, 2), new int2(0, -2) })
                if (Nav.TryStandNear(ref w, centre.xz + d, centre.y, 2, out int3 feet)) return feet;
            return centre;
        }

        /// <summary>O material que ainda falta entregar da conta em curso (0 sem obra).</summary>
        public static int Missing(in VillageFire f, int i) => !f.Building ? 0 : math.max(0, FireRules.Bill(f.Level + 1).NeedAt(i) - f.Have(i));

        public static bool AllDelivered(in VillageFire f)
        {
            for (int i = 0; i < FireRules.Materials; i++) if (Missing(f, i) > 0) return false;
            return f.Building;
        }

        /// <summary>A obra terminou: a fogueira sobe de nível.</summary>
        public static void Finish(EntityManager em, Entity who)
        {
            VillageFire f = Of(em);
            if (!f.Building) return;
            int level = math.min(f.Level + 1, FireRules.Top);
            Set(em, new VillageFire { Level = (byte)level });
            Settle(em);
            ColonyLog.Post(em, $"{FireRules.Name(level)} pronta! {Gives(level)}.", MessageKind.Goal, Cell(em), who);
        }

        /// <summary>
        /// A peça no lugar da fogueira, com o nível nela. Daí em diante o lugar é dela (deixa de
        /// acompanhar o estandarte), ninguém passa por cima e nada mais cabe ali.
        /// </summary>
        static void Settle(EntityManager em)
        {
            int3 cell = Cell(em);
            Pin(em, cell);
            byte level = Of(em).Level;
            Entity part = Part(em);
            if (part == Entity.Null)
            {
                MechanicsApi.TryPlace(em, PartKind.VillageHearth, cell, 0, out _, built: true, check: false, style: level);
                return;
            }
            MechanicalPart p = em.GetComponentData<MechanicalPart>(part);
            p.OpeningStyle = level;
            em.SetComponentData(part, p);
        }

        static void Pin(EntityManager em, int3 cell)
        {
            Entity colony = Colony.Ensure(em);
            var at = new ColonyCampfire { At = new float3(cell.x + 0.5f, cell.y, cell.z + 0.5f) };
            if (em.HasComponent<ColonyCampfire>(colony)) em.SetComponentData(colony, at);
            else em.AddComponentData(colony, at);
        }

        /// <summary>O jogador leva a fogueira para outro ponto (a peça e a obra vão com ela).</summary>
        public static bool Move(EntityManager em, int3 cell, out string why)
        {
            why = null;
            Entity part = Part(em);
            if (part != Entity.Null)
            {
                why = SpotProblem(em, cell);
                if (why != null) return false;
                if (MechanicsApi.TryMove(em, part, cell, 0) != PlaceError.None) { why = "não cabe aqui"; return false; }
            }
            Pin(em, cell);
            return true;
        }

        // ------------------------------------------------------------------ o que cada nível dá

        /// <summary>O ânimo a mais nas festas, em centésimos.</summary>
        public static int FestivalMood(EntityManager em) => Level(em) >= FireRules.Square ? FireRules.FestivalMood : 0;

        public static float TravellerChance(EntityManager em) => Level(em) >= FireRules.Capital ? FireRules.TravellerChance : 0f;

        /// <summary>Vezes a espera entre um imigrante e outro.</summary>
        public static float ImmigrantWait(EntityManager em) => Level(em) >= FireRules.Capital ? FireRules.ImmigrantWait : 1f;

        /// <summary>O que o nível traz, para a ficha e o diário.</summary>
        public static string Gives(int level)
        {
            string reach = $"Aquece até {FireRules.WarmReach(level):0} blocos e ilumina até {FireRules.LightReach(level):0}";
            return level switch
            {
                FireRules.Square => $"{reach}. As festas dão +{FireRules.FestivalMood} de ânimo a mais",
                >= FireRules.Capital => $"{reach}. A chance de viajante por dia sobe {FireRules.TravellerChance * 100f:0}% e os imigrantes esperam {(1f - FireRules.ImmigrantWait) * 100f:0}% menos",
                _ => reach,
            };
        }

        /// <summary>O título da vila que pede este nível; null no primeiro.</summary>
        public static string Frees(int level) => level < FireRules.Stone ? null : TownRanks.Names[level];
    }
}
