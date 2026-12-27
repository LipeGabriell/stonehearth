using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números das criaturas do pântano (H4-4, Parte C).</summary>
    public static class SwampCreatureRules
    {
        public const int LizardsMin = 4, LizardsMax = 8, FrogsMin = 4, FrogsMax = 8;
        public const int Nests = 2, SpidersPerNest = 4, SpidersNestMin = 3, SpidersNestMax = 5;
        public const int DrownedSlots = 6;
        /// <summary>Lagarto e sapo voltam 1 a cada 5 dias até o número de origem; o ninho, 1 aranha a cada 3 (leituras assumidas).</summary>
        public const float RegrowDays = 5f, SpiderRegrowDays = 3f;

        public const float LizardHealth = 22f, LizardAttack = 2.5f, LizardDefense = 1f, LizardSpeed = 2.6f;
        /// <summary>O lagarto caça quem passa sozinho (ninguém a tanto) e não ataca grupo de 3 ou mais.</summary>
        public const float LizardAlone = 6f, LizardReach = 12f;
        public const int LizardGroup = 3, LizardMeat = 2, LizardHides = 1;

        public const float FrogHealth = 30f, FrogAttack = 2f, FrogDefense = 0.5f;
        /// <summary>A até 4 blocos, puxa o alvo para a água (3 s sem agir) e morde; não sai a mais de 3 da água.</summary>
        public const float FrogTongue = 4f, FrogStun = 3f, FrogLeash = 3f, FrogTongueEvery = 8f;
        public const int FrogMeat = 2;

        public const float SpiderHealth = 26f, SpiderAttack = 2f, SpiderDefense = 1f, SpiderSpeed = 2.2f;
        /// <summary>O golpe envenena: 1% da vida por segundo por 20 s.</summary>
        public const float PoisonPerSecond = 0.01f, PoisonSeconds = 20f;
        /// <summary>As aranhas guardam o ninho: quem chega a tanto dele.</summary>
        public const float NestGuard = 8f, NestWebRing = 3f;
        public const float NestSeconds = 15f, WebSeconds = 3f;

        public const float DrownedHealth = 30f, DrownedAttack = 2f, DrownedDefense = 1f, DrownedSpeed = 1.8f;
        public const float DrownedReach = 16f;
        /// <summary>Derrubado, volta na noite seguinte se houver raiz viva a tanto.</summary>
        public const float DrownedRootReach = 40f;
        /// <summary>1 em cada 3 deixa uma essência.</summary>
        public const int DrownedEssenceEvery = 3;

        public const float HitEvery = 2.4f;
        /// <summary>O caçador acerta lagarto e sapo a distância de arco (o ataque dele nos bichos selvagens).</summary>
        public const float HunterAttack = 1.5f;
        /// <summary>Corpos só perto de alguém (BASE-1: criatura só em área carregada e perto de gente).</summary>
        public const float Near = 45f, SeenReach = 16f;
    }

    public enum SwampCreatureKind : byte { Lizard, Frog, Spider, Drowned }

    /// <summary>Uma criatura do pântano com corpo (só onde o chão está carregado e há gente perto).</summary>
    public struct SwampCreature : IComponentData
    {
        public SwampCreatureKind Kind;
        /// <summary>A vaga do afogado (1..6), o ninho da aranha (1..), 0 para os outros e para o afogado do corte.</summary>
        public int Slot;
        public float3 Position, Goal, Home;
        public float Heading, Stride;
        public bool Moving;
        public float Health;
        public double NextHit, Born;
        /// <summary>Segundos que o veneno de lâmina ainda age (H4-4).</summary>
        public float PoisonLeft;
        public bool Seen;
        /// <summary>Nasceu na mancha (é corrompida: deixa essência; vale +3 na floresta).</summary>
        public bool Corrupt;
        /// <summary>O afogado ainda saindo da água (o desenho sobe).</summary>
        public float Rise;
    }

    /// <summary>Uma vaga de afogado: onde ele se levanta, derrubado em que noite, e se acabou (sem raiz viva perto).</summary>
    [InternalBufferCapacity(0)]
    public struct DrownedSlot : IBufferElementData
    {
        public int Id;
        public float3 Home;
        public bool HasHome, Down, Gone;
        public int DownNight;
    }

    /// <summary>Um ninho de aranhas gigantes numa moita de salgueiros.</summary>
    [InternalBufferCapacity(0)]
    public struct SpiderNest : IBufferElementData
    {
        public int Id;
        public int3 At;
        public int Spiders, Origin;
        public bool Destroyed, Webbed, Ordered;
        public float Work;
        public double NextSpider;
    }

    [System.Serializable]
    public class SwampCreatureSave
    {
        public int kind, id, spiders, origin, downNight;
        public float x, y, z, work;
        public bool hasHome, down, gone, destroyed, webbed, ordered;
        public double next;
    }

    /// <summary>As criaturas do pântano como regra: vagas de afogado, ninhos, o que cada uma deixa.</summary>
    public static class SwampCreatures
    {
        public static int Night(double now) => (int)math.floor(now / WorldTime.DayLength + 0.5);

        public static DynamicBuffer<DrownedSlot> Slots(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<DrownedSlot>(colony) ? em.GetBuffer<DrownedSlot>(colony) : em.AddBuffer<DrownedSlot>(colony);
        }

        public static DynamicBuffer<SpiderNest> Nests(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<SpiderNest>(colony) ? em.GetBuffer<SpiderNest>(colony) : em.AddBuffer<SpiderNest>(colony);
        }

        /// <summary>As vagas de afogado e os ninhos (numa moita de salgueiros, longe do coração), uma vez por mundo.</summary>
        public static void Place(EntityManager em, in WorldMap map, float2 seedOffset)
        {
            DynamicBuffer<DrownedSlot> slots = Slots(em);
            if (slots.Length == 0)
                for (int i = 0; i < SwampCreatureRules.DrownedSlots; i++) slots.Add(new DrownedSlot { Id = i + 1 });
            DynamicBuffer<SpiderNest> nests = Nests(em);
            if (nests.Length > 0 || !map.Swamp.Exists) return;
            TerrainContext ctx = new TerrainContext { SeedOffset = seedOffset, Map = map };
            SwampSite s = map.Swamp;
            uint h = math.hash(new float3(s.Centre, s.Radius)) ^ 0x5B1Du;
            for (int n = 0; n < 200 && nests.Length < SwampCreatureRules.Nests; n++)
            {
                uint k = math.hash(new uint2(h, (uint)n));
                float a = (k & 0xFFFF) / 65536f * 6.2831853f;
                float r = s.Radius * (0.35f + 0.5f * ((k >> 16) & 0xFF) / 255f);
                int2 cell = (int2)math.floor((s.Centre + new float2(math.cos(a), math.sin(a)) * r) / SwampRules.WillowGrid);
                if (!Swamp.WillowOfCell(s, cell, seedOffset, out int2 trunk, out _, out _)) continue;
                bool apart = true;
                foreach (SpiderNest o in nests) if (math.distance((float2)o.At.xz, trunk) < 40f) apart = false;
                if (!apart) continue;
                int ground = TerrainGenerator.Column(trunk.x, trunk.y, ctx).Surface;
                int spiders = SwampCreatureRules.SpidersNestMin + (int)((k >> 24) % (uint)(SwampCreatureRules.SpidersNestMax - SwampCreatureRules.SpidersNestMin + 1));
                nests.Add(new SpiderNest { Id = nests.Length + 1, At = new int3(trunk.x + 1, ground + 1, trunk.y), Spiders = spiders, Origin = spiders });
            }
        }

        public static float Health(SwampCreatureKind k) => k switch
        {
            SwampCreatureKind.Lizard => SwampCreatureRules.LizardHealth,
            SwampCreatureKind.Frog => SwampCreatureRules.FrogHealth,
            SwampCreatureKind.Spider => SwampCreatureRules.SpiderHealth,
            _ => SwampCreatureRules.DrownedHealth,
        };

        public static float Attack(SwampCreatureKind k) => k switch
        {
            SwampCreatureKind.Lizard => SwampCreatureRules.LizardAttack,
            SwampCreatureKind.Frog => SwampCreatureRules.FrogAttack,
            SwampCreatureKind.Spider => SwampCreatureRules.SpiderAttack,
            _ => SwampCreatureRules.DrownedAttack,
        };

        public static float Defense(SwampCreatureKind k) => k switch
        {
            SwampCreatureKind.Lizard => SwampCreatureRules.LizardDefense,
            SwampCreatureKind.Frog => SwampCreatureRules.FrogDefense,
            SwampCreatureKind.Spider => SwampCreatureRules.SpiderDefense,
            _ => SwampCreatureRules.DrownedDefense,
        };

        public static string Name(SwampCreatureKind k) => k switch
        {
            SwampCreatureKind.Lizard => "Lagarto-do-brejo",
            SwampCreatureKind.Frog => "Sapo-boi",
            SwampCreatureKind.Spider => "Aranha gigante",
            _ => "Afogado",
        };

        /// <summary>Um corpo novo.</summary>
        public static Entity Spawn(EntityManager em, SwampCreatureKind kind, float3 at, int slot, bool corrupt, double now)
        {
            Entity e = em.CreateEntity(typeof(SwampCreature));
            em.SetName(e, Name(kind));
            em.SetComponentData(e, new SwampCreature
            {
                Kind = kind, Slot = slot, Position = at, Goal = at, Home = at, Health = Health(kind), Born = now, Corrupt = corrupt,
                Rise = kind == SwampCreatureKind.Drowned ? 1f : 0f, Heading = (slot * 1.7f) % 6.28f,
            });
            return e;
        }

        /// <summary>A criatura morreu: o que deixa, a população, a vaga do afogado, a floresta (+3 se corrompida lá).</summary>
        public static void Died(EntityManager em, Entity body, in SwampCreature c, double now)
        {
            int3 at = (int3)math.floor(c.Position + new float3(0f, 0.01f, 0f));
            SwampState s = Swamps.Of(em);
            switch (c.Kind)
            {
                case SwampCreatureKind.Lizard:
                    StockpileOps.Drop(em, Item.Meat, SwampCreatureRules.LizardMeat, at);
                    StockpileOps.Drop(em, Item.ScaledHide, SwampCreatureRules.LizardHides, at);
                    s.Lizards = math.max(0, s.Lizards - 1);
                    break;
                case SwampCreatureKind.Frog:
                    StockpileOps.Drop(em, Item.Meat, SwampCreatureRules.FrogMeat, at);
                    if (c.Corrupt) StockpileOps.Drop(em, Item.Essence, 1, at);
                    s.Frogs = math.max(0, s.Frogs - 1);
                    break;
                case SwampCreatureKind.Spider:
                    StockpileOps.Drop(em, Item.Silk, 1, at);
                    if (c.Corrupt) StockpileOps.Drop(em, Item.Essence, 1, at);
                    DynamicBuffer<SpiderNest> nests = Nests(em);
                    for (int i = 0; i < nests.Length; i++)
                        if (nests[i].Id == c.Slot) { SpiderNest n = nests[i]; n.Spiders = math.max(0, n.Spiders - 1); nests[i] = n; }
                    break;
                default:
                {
                    // 1 em cada 3 deixa essência (pela vaga e pela noite, sem sorteio a mais).
                    uint h = math.hash(new int3(c.Slot, Night(now), (int)c.Born));
                    if (h % SwampCreatureRules.DrownedEssenceEvery == 0) StockpileOps.Drop(em, Item.Essence, 1, at);
                    DynamicBuffer<DrownedSlot> slots = Slots(em);
                    for (int i = 0; i < slots.Length; i++)
                        if (slots[i].Id == c.Slot) { DrownedSlot d = slots[i]; d.Down = true; d.DownNight = Night(now); slots[i] = d; }
                    break;
                }
            }
            Swamps.Set(em, s);
            if (c.Corrupt || c.Kind == SwampCreatureKind.Drowned) AncientForests.FoeKilled(em, c.Position);
            em.DestroyEntity(body);
        }

        /// <summary>Uma noite nova: o afogado derrubado volta se há raiz viva a até 40 da água dele; senão, acabou.</summary>
        public static void NewNight(EntityManager em, int night)
        {
            SwampSite site = Swamps.Site(em);
            DynamicBuffer<DrownedSlot> slots = Slots(em);
            for (int i = 0; i < slots.Length; i++)
            {
                DrownedSlot d = slots[i];
                if (!d.Down || d.Gone || d.DownNight >= night) continue;
                bool root = false;
                for (int r = 0; r < site.Roots.Length; r++)
                    if (!Swamps.RootCut(em, r) && math.distance((float2)site.Roots[r] + 1f, d.Home.xz) <= SwampCreatureRules.DrownedRootReach) root = true;
                d.Down = false;
                d.Gone = !root;
                slots = Slots(em);
                slots[i] = d;
            }
        }

        /// <summary>O coração morreu: os afogados de pé caem na hora, e não voltam.</summary>
        public static void HeartDied(EntityManager em)
        {
            using (var q = em.CreateEntityQuery(typeof(SwampCreature)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                    if (em.GetComponentData<SwampCreature>(e).Kind == SwampCreatureKind.Drowned) em.DestroyEntity(e);
            DynamicBuffer<DrownedSlot> slots = Slots(em);
            for (int i = 0; i < slots.Length; i++) { DrownedSlot d = slots[i]; d.Gone = true; slots[i] = d; }
        }

        public static void Capture(EntityManager em, List<SwampCreatureSave> into)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<DrownedSlot>(colony))
                foreach (DrownedSlot d in em.GetBuffer<DrownedSlot>(colony))
                    into.Add(new SwampCreatureSave { kind = (int)SwampCreatureKind.Drowned, id = d.Id, x = d.Home.x, y = d.Home.y, z = d.Home.z, hasHome = d.HasHome, down = d.Down, gone = d.Gone, downNight = d.DownNight });
            if (em.HasBuffer<SpiderNest>(colony))
                foreach (SpiderNest n in em.GetBuffer<SpiderNest>(colony))
                    into.Add(new SwampCreatureSave { kind = (int)SwampCreatureKind.Spider, id = n.Id, x = n.At.x, y = n.At.y, z = n.At.z, spiders = n.Spiders, origin = n.Origin,
                        destroyed = n.Destroyed, webbed = n.Webbed, ordered = n.Ordered, work = n.Work, next = n.NextSpider });
        }

        public static void Restore(EntityManager em, List<SwampCreatureSave> saved)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<DrownedSlot>(colony)) em.RemoveComponent<DrownedSlot>(colony);
            if (em.HasBuffer<SpiderNest>(colony)) em.RemoveComponent<SpiderNest>(colony);
            if (saved == null) return;
            DynamicBuffer<DrownedSlot> slots = em.AddBuffer<DrownedSlot>(colony);
            foreach (SwampCreatureSave c in saved)
                if (c.kind == (int)SwampCreatureKind.Drowned)
                    slots.Add(new DrownedSlot { Id = c.id, Home = new float3(c.x, c.y, c.z), HasHome = c.hasHome, Down = c.down, Gone = c.gone, DownNight = c.downNight });
            DynamicBuffer<SpiderNest> nests = em.AddBuffer<SpiderNest>(colony);
            foreach (SwampCreatureSave c in saved)
                if (c.kind == (int)SwampCreatureKind.Spider)
                    nests.Add(new SpiderNest { Id = c.id, At = new int3((int)c.x, (int)c.y, (int)c.z), Spiders = c.spiders, Origin = c.origin, Destroyed = c.destroyed,
                        Webbed = c.webbed, Ordered = c.ordered, Work = c.work, NextSpider = c.next });
        }
    }

    /// <summary>O incenso repelente aceso (H4-4): onde está (o que os lobos e as criaturas do pântano evitam).</summary>
    public static class Incense
    {
        /// <summary>As peças que queimam incenso: lamparina, poste de luz e a fogueira da vila.</summary>
        public static bool Holder(Hearth.Voxels.Mechanics.PartKind k) =>
            k is Hearth.Voxels.Mechanics.PartKind.Lamp or Hearth.Voxels.Mechanics.PartKind.LampPost or Hearth.Voxels.Mechanics.PartKind.VillageHearth;

        public static NativeArray<float3> Burning(EntityManager em, double now, Allocator allocator)
        {
            var list = new NativeList<float3>(4, Allocator.Temp);
            using (var q = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart), typeof(IncenseBurning)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                    if (em.GetComponentData<IncenseBurning>(e).Until > now)
                    {
                        int3 a = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(e).Anchor;
                        list.Add(new float3(a.x + 0.5f, a.y, a.z + 0.5f));
                    }
            var result = new NativeArray<float3>(list.AsArray(), allocator);
            list.Dispose();
            return result;
        }

        /// <summary>A até 10 blocos de um incenso aceso.</summary>
        public static bool Near(EntityManager em, float3 at, double now)
        {
            using var burning = Burning(em, now, Allocator.Temp);
            foreach (float3 b in burning)
                if (math.distancesq(b.xz, at.xz) <= SwampRules.IncenseReach * SwampRules.IncenseReach) return true;
            return false;
        }

        /// <summary>Acende (ou renova) o incenso numa peça: 1 dia.</summary>
        public static void Light(EntityManager em, Entity part, double now)
        {
            var burn = new IncenseBurning { Until = now + SwampRules.IncenseDays * WorldTime.DayLength };
            if (em.HasComponent<IncenseBurning>(part)) em.SetComponentData(part, burn);
            else em.AddComponentData(part, burn);
        }
    }
}
