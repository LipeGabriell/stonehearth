using Hearth.Voxels;
using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Hearth.Village;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>Os números do jogo no pântano (H4-4, Partes A a C), junto dos da geração.</summary>
    public static partial class SwampRules
    {
        // ------------------------------------------------------------ a mancha
        /// <summary>Cresce 1 bloco de raio a cada 2 dias com o coração vivo; morto, encolhe 2 por dia.</summary>
        public const int GrowEveryDays = 2, GrowBlocks = 1, ShrinkPerDay = 2;
        /// <summary>Áreas carregadas postas em dia com a mancha: pedaços por quadro (o resto, nos seguintes).</summary>
        public const int SyncPerFrame = 6;
        /// <summary>Os que pedem o pedaço gerado de novo (a terra que sara, a palafita que muda): um por quadro.</summary>
        public const int FullSyncPerFrame = 1;
        /// <summary>O painel de gargalos avisa "a mancha chega a [lugar]" com tantos dias ou menos.</summary>
        public const int WarnDays = 10;

        // ------------------------------------------------------------ Miasma
        public const float MiasmaMax = 100f;
        /// <summary>Por hora de jogo: dentro da mancha +6; com a máscara +3; o colete tira 25% do ganho; fora −4.</summary>
        public const float MiasmaInside = 6f, MiasmaMasked = 3f, VestKeeps = 0.75f, MiasmaOutside = -4f;
        public const float DrownedHit = 10f;
        /// <summary>O veneno de lâmina: a criatura viva do pântano perde tanto de vida por segundo, por tanto tempo depois do último golpe.</summary>
        public const float BladePoisonPerSecond = 1f, BladePoisonSeconds = 10f;
        /// <summary>"Enjoado" de 50 a 99: humor −5, trabalho 20% mais lento; a 100, podridão.</summary>
        public const float NauseousFrom = 50f, NauseousWork = 0.8f;
        public const int NauseousMood = -5;
        /// <summary>A máscara gasta-se em 3 dias de uso dentro da mancha.</summary>
        public const float MaskDays = 3f;
        public const int MaskCloth = 1, MaskHerbs = 2;
        /// <summary>A podridão: perde 8% de vida por dia sem tratamento (pelas regras da febre).</summary>
        public const float RotLossPerDay = 0.08f;
        /// <summary>O colete de escamas: armadura +1,25 (no lugar do acolchoado); 3 couros escamados.</summary>
        public const float ScaleVestDefense = 1.25f;
        public const int ScaleVestHides = 3;

        // ------------------------------------------------------------ acabar com ela
        public const float RootSeconds = 40f, HeartSeconds = 60f;
        public const float RootRegrowDays = 10f;
        /// <summary>Grupo que se retira no meio: o corte feito fica 1 dia e depois se desfaz.</summary>
        public const float CutKeptDays = 1f;
        /// <summary>Enquanto alguém corta o coração, um afogado se levanta a cada 15 s (na raiz, leitura assumida: o mesmo).</summary>
        public const float DrownedEverySeconds = 15f;

        // ------------------------------------------------------------ marcos
        public const int MarkerBricks = 4, MarkerCrystals = 2;

        // ------------------------------------------------------------ recursos
        public const float ResinEveryDays = 2f, TapSeconds = 8f, PickSeconds = 2f;
        public const float FlowerBackDays = 4f, FungusBackDays = 3f, WeedBackDays = 5f;
        /// <summary>Colher sem o pedido do jogador: quem colhe guarda até tanto de cada no estoque.</summary>
        public const int PickKeep = 6;
        /// <summary>Junco: vale como palha (Thatch).</summary>
        public const int ReedThatch = 1;
        /// <summary>2 turfas valem 1 carvão.</summary>
        public const int PeatPerCoal = 2;
        /// <summary>Febre do brejo: no pântano, da noite ao amanhecer, ao relento e longe do incenso: 2% por hora.</summary>
        public const float BogFeverPerHour = 0.02f;

        // ------------------------------------------------------------ incenso
        public const float IncenseReach = 10f, IncenseDays = 1f;

        // ------------------------------------------------------------ a bruxa
        public const int RecipeEssence = 3, RecipeCoins = 60, RootEssence = 2, RootCoins = 40;
        public const int AntidoteCoins = 20, AntidotesPerDay = 2, EssenceBuys = 15;
        /// <summary>A mancha a tanto da palafita: ela se muda para a beira oposta e dobra os preços.</summary>
        public const float WitchFlee = 20f;
        public const int WitchStock = 20;
        public const float TradeSeconds = 3f;
        /// <summary>Uma raiz fica conhecida quando um aldeão passa a tanto dela.</summary>
        public const float RootSeen = 16f;
    }
}

namespace Hearth.Village
{
    /// <summary>O que se pede à bruxa (H4-4). Salvo pelo número.</summary>
    public enum WitchService : byte { TeachRecipe, ShowRoot, BuyAntidote, SellEssence }

    /// <summary>Como se paga a bruxa: essência levada, ou moedas.</summary>
    public enum WitchPay : byte { Essence, Coins }

    /// <summary>O pântano do mundo como números (vale com ou sem o terreno carregado).</summary>
    public struct SwampState : IComponentData
    {
        public bool Placed;
        public float Radius;
        /// <summary>Dias contados para o crescimento (de 2 em 2).</summary>
        public int GrowDays;
        public int LastDay;
        public bool HeartDead;
        public double HeartDiedAt;
        /// <summary>O trabalho no núcleo (segundos de machado somados) e quando foi o último golpe.</summary>
        public float HeartWork;
        public double HeartWorkAt;
        public bool HeartOrdered;
        /// <summary>A confirmação do primeiro corte já foi dada (o que se perde foi dito).</summary>
        public bool CutConfirmed;
        /// <summary>Alguém já entrou no pântano.</summary>
        public bool Found;
        // A bruxa.
        public byte WitchAt;
        /// <summary>Ela já fugiu da mancha (os preços dobram até a mancha recuar da beira que ela deixou).</summary>
        public bool WitchMoved;
        /// <summary>Receitas ensinadas (bits 1 antídoto, 2 incenso, 4 veneno, 8 tônico) e raízes mostradas (bits 0..2).</summary>
        public byte Taught, Shown;
        public int AntidoteDay, AntidotesSold;
        public int FungusStock, WeedStock;
        public bool StockSet;
        /// <summary>O nome e o rosto da bruxa vêm do mundo.</summary>
        public uint WitchLook;
        // Populações (BASE-1: os corpos só existem em área carregada).
        public int Lizards, Frogs, Spiders, Nests;
        public double NextDrowned;
    }

    /// <summary>Uma das três raízes: cortada, quando rebrota, o trabalho somado e se foi pedida.</summary>
    [InternalBufferCapacity(3)]
    public struct SwampRoot : IBufferElementData
    {
        public int Index;
        public bool Cut, Ordered, Seen;
        public double CutAt, RegrowAt;
        public float Work;
        public double WorkAt;
    }

    /// <summary>Planta do pântano colhida: volta no lugar quando dá o dia (o fungo e a erva só com o coração vivo).</summary>
    [InternalBufferCapacity(0)]
    public struct SwampRegrow : IBufferElementData
    {
        public int3 Cell;
        public ushort Block;
        public double Back;
    }

    /// <summary>Um salgueiro sangrado (o tronco): só dá resina de novo depois de 2 dias.</summary>
    [InternalBufferCapacity(0)]
    public struct WillowTap : IBufferElementData
    {
        public int2 Trunk;
        public double Next;
    }

    /// <summary>Um pedido de "Sangrar salgueiro" (o tronco).</summary>
    [InternalBufferCapacity(0)]
    public struct ResinOrder : IBufferElementData
    {
        public int2 Trunk;
    }

    /// <summary>Terra curada pelo Druida (H4-5): sã até Until.</summary>
    [InternalBufferCapacity(0)]
    public struct SwampHeal : IBufferElementData
    {
        public float2 At;
        public double Until;
    }

    /// <summary>Um marco de contenção de pé: o raio da mancha quando foi fincado (segura dali para a frente).</summary>
    public struct ContainmentHold : IComponentData
    {
        public float Radius;
    }

    /// <summary>Incenso aceso numa lamparina, num poste ou numa fogueira, até Until.</summary>
    public struct IncenseBurning : IComponentData
    {
        public double Until;
    }

    /// <summary>O Miasma de um aldeão (0 a 100), contado uma vez por hora de jogo.</summary>
    public struct Miasma : IComponentData
    {
        public float Value;
        public double Since;
        public bool Inside;
    }

    /// <summary>Veneno de aranha: perde 1% de vida por segundo até Until (o antídoto cura).</summary>
    public struct SpiderPoison : IComponentData
    {
        public double Until;
    }

    /// <summary>O sapo-boi puxou: sem agir até Until.</summary>
    public struct Tongued : IComponentData
    {
        public double Until;
    }

    /// <summary>Ordem "Visitar a bruxa" (com o que levar).</summary>
    public struct WitchOrder : IComponentData
    {
        public WitchService Service;
        public WitchPay Pay;
        /// <summary>A receita (bit) ou a raiz (índice), ou quantas doses/essências.</summary>
        public int Arg;
    }

    /// <summary>
    /// O pântano corrompido (H4-4) como regra: a mancha (raio, crescer, encolher, marcos, terra
    /// curada), as raízes e o coração, a bruxa (serviços e preços), as receitas que ela ensina, o
    /// Miasma e a podridão. Um pântano por mundo (BASE-4).
    /// </summary>
    public static class Swamps
    {
        const double Hour = WorldTime.DayLength / 24.0;

        public static WorldMap Map(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            return q.IsEmpty ? default : q.GetSingleton<WorldMapData>().Map;
        }

        public static SwampSite Site(EntityManager em) => Map(em).Swamp;

        public static bool Exists(EntityManager em) => Site(em).Exists;

        // ------------------------------------------------------------------ estado

        public static bool Has(EntityManager em) => em.HasComponent<SwampState>(Colony.Ensure(em));

        public static SwampState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<SwampState>(colony)) return em.GetComponentData<SwampState>(colony);
            var s = new SwampState();
            em.AddComponentData(colony, s);
            return s;
        }

        public static void Set(EntityManager em, in SwampState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<SwampState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        static DynamicBuffer<T> Buffer<T>(EntityManager em) where T : unmanaged, IBufferElementData
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<T>(colony) ? em.GetBuffer<T>(colony) : em.AddBuffer<T>(colony);
        }

        public static DynamicBuffer<SwampRoot> Roots(EntityManager em) => Buffer<SwampRoot>(em);
        public static DynamicBuffer<SwampRegrow> Regrows(EntityManager em) => Buffer<SwampRegrow>(em);
        public static DynamicBuffer<WillowTap> Taps(EntityManager em) => Buffer<WillowTap>(em);
        public static DynamicBuffer<ResinOrder> ResinOrders(EntityManager em) => Buffer<ResinOrder>(em);
        public static DynamicBuffer<SwampHeal> Heals(EntityManager em) => Buffer<SwampHeal>(em);

        /// <summary>Os números de partida (uma vez por mundo): raio 40, as três raízes vivas, as
        /// populações e o estoque da bruxa (da semente do lugar).</summary>
        public static void Place(EntityManager em, double now)
        {
            SwampState s = Of(em);
            if (s.Placed) return;
            SwampSite site = Site(em);
            if (!site.Exists) return;
            uint h = math.hash(new float3(site.Centre, site.Radius));
            s.Placed = true;
            s.Radius = SwampRules.BlightStart;
            s.LastDay = (int)(now / WorldTime.DayLength) + 1;
            s.WitchLook = h | 1u;
            s.Lizards = SwampCreatureRules.LizardsMin + (int)(h % (uint)(SwampCreatureRules.LizardsMax - SwampCreatureRules.LizardsMin + 1));
            s.Frogs = SwampCreatureRules.FrogsMin + (int)((h >> 8) % (uint)(SwampCreatureRules.FrogsMax - SwampCreatureRules.FrogsMin + 1));
            s.Nests = SwampCreatureRules.Nests;
            s.Spiders = s.Nests * SwampCreatureRules.SpidersPerNest;
            Set(em, s);
            DynamicBuffer<SwampRoot> roots = Roots(em);
            roots.Clear();
            for (int i = 0; i < site.Roots.Length; i++) roots.Add(new SwampRoot { Index = i });
            Apply(em);
        }

        /// <summary>O raio que a mancha não passa sozinha: 30 blocos além da borda do pântano.</summary>
        public static float Cap(in SwampSite site) =>
            site.HeartMoved ? WorldEventRules.MovedHeartCap // H4-7: o coração nascido da semente, fora do pântano
            : site.Radius + SwampRules.BlightBeyond - math.distance(site.HeartCentre, site.Centre);

        /// <summary>Copia o estado da mancha para o mapa que o gerador lê (raio, coração, marcos de pé,
        /// terra curada, a palafita de pé). True se algo mudou.</summary>
        public static bool Apply(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (q.IsEmpty || !Has(em)) return false;
            Entity e = q.GetSingletonEntity();
            WorldMapData data = em.GetComponentData<WorldMapData>(e);
            if (!data.Map.Swamp.Exists) return false;
            SwampState s = Of(em);
            SwampSite before = data.Map.Swamp, site = before;
            site.Blight = s.Radius;
            site.HeartDead = s.HeartDead;
            site.WitchAt = s.WitchAt;
            site.Holds.Clear();
            using (var mq = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart), typeof(ContainmentHold)))
            using (var parts = mq.ToEntityArray(Allocator.Temp))
                foreach (Entity p in parts)
                {
                    if (!Hearth.Voxels.Mechanics.MechanicsSystem.IsBuilt(em, p) || site.Holds.Length >= site.Holds.Capacity) continue;
                    int3 a = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(p).Anchor;
                    site.Holds.Add(new float3(a.x + 0.5f, a.z + 0.5f, em.GetComponentData<ContainmentHold>(p).Radius));
                }
            site.Heals.Clear();
            foreach (SwampHeal h in Heals(em))
                if (site.Heals.Length < site.Heals.Capacity) site.Heals.Add(new float3(h.At, ForestRules.HealLandRadius));
            Surge.ApplyTo(em, ref site); // H4-7: a madeira morta do surto, a semente, o coração que nasceu dela
            if (Same(before, site)) return false;
            data.Map.Swamp = site;
            em.SetComponentData(e, data);
            return true;
        }

        static bool Same(in SwampSite a, in SwampSite b)
        {
            if (a.Blight != b.Blight || a.HeartDead != b.HeartDead || a.WitchAt != b.WitchAt) return false;
            if (!Surge.SameDrawing(a, b)) return false; // H4-7
            if (a.Holds.Length != b.Holds.Length || a.Heals.Length != b.Heals.Length) return false;
            for (int i = 0; i < a.Holds.Length; i++) if (!a.Holds[i].Equals(b.Holds[i])) return false;
            for (int i = 0; i < a.Heals.Length; i++) if (!a.Heals[i].Equals(b.Heals[i])) return false;
            return true;
        }

        /// <summary>Dentro da mancha agora (o mapa em dia).</summary>
        public static bool InBlight(EntityManager em, float3 at) => Swamp.Blighted(Site(em), at.xz);

        public static bool InBlight(in WorldMap map, float3 at) => Swamp.Blighted(map.Swamp, at.xz);

        /// <summary>No pântano (o lugar, com a borda que oscila).</summary>
        public static bool InSwamp(EntityManager em, float3 at)
        {
            WorldMap map = Map(em);
            return map.Swamp.Exists && Swamp.InSwamp(map.Swamp, at.xz, TerrainGenerator.SeedOffset(SeedOf(em)));
        }

        static ulong SeedOf(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            return q.IsEmpty ? 0 : q.GetSingleton<VoxelWorldConfig>().Seed;
        }

        /// <summary>Em quantos dias a borda da mancha chega a um ponto (sem marco no caminho); −1: não chega
        /// (coração morto, além do teto, ou um marco a segura ali).</summary>
        public static int DaysTo(EntityManager em, float2 p)
        {
            if (!Has(em)) return -1;
            SwampState s = Of(em);
            SwampSite site = Site(em);
            if (!site.Exists || s.HeartDead) return -1;
            float d = math.distance(p, site.HeartCentre);
            if (d <= s.Radius) return 0;
            bool surging = Surge.Surging(em); // H4-7: o surto cresce 4 por dia até 150 além
            if (d > (surging ? Cap(site) + WorldEventRules.SurgeBeyond : Cap(site))) return -1;
            foreach (float3 h in site.Holds)
                if (math.distance(p, h.xy) < SwampRules.HoldReach) return -1;
            int blocks = (int)math.ceil(d - s.Radius);
            if (surging) return (int)math.ceil(blocks / WorldEventRules.SurgeGrowth);
            return blocks * SwampRules.GrowEveryDays - (s.GrowDays % SwampRules.GrowEveryDays);
        }

        // ------------------------------------------------------------------ o dia

        /// <summary>Um dia passou: com o coração vivo, a cada 2 dias a mancha cresce 1 (até o teto);
        /// morto, encolhe 2. Rebrotam as raízes do prazo; o corte deixado pela metade se desfaz.</summary>
        public static void Day(EntityManager em, double now)
        {
            SwampState s = Of(em);
            SwampSite site = Site(em);
            // H4-7: o surto (4 por dia, até 150 além do pântano) e a volta dele (2 por dia até o teto).
            if (Surge.DayOfSurge(em, ref s, site)) { Set(em, s); return; }
            if (!s.HeartDead)
            {
                s.GrowDays++;
                if (s.GrowDays % SwampRules.GrowEveryDays == 0)
                    s.Radius = math.min(Cap(site), s.Radius + SwampRules.GrowBlocks);
            }
            else s.Radius = math.max(0f, s.Radius - SwampRules.ShrinkPerDay);
            Set(em, s);
        }

        // ------------------------------------------------------------------ raízes e coração

        public static bool RootCut(EntityManager em, int i)
        {
            foreach (SwampRoot r in Roots(em)) if (r.Index == i) return r.Cut;
            return false;
        }

        public static int RootsCut(EntityManager em)
        {
            int n = 0;
            foreach (SwampRoot r in Roots(em)) if (r.Cut) n++;
            return n;
        }

        /// <summary>A raiz é conhecida: a bruxa a mostrou, ou um aldeão passou perto.</summary>
        public static bool Known(EntityManager em, int i)
        {
            if ((Of(em).Shown & (1 << i)) != 0) return true;
            foreach (SwampRoot r in Roots(em)) if (r.Index == i) return r.Seen;
            return false;
        }

        /// <summary>O núcleo está aberto ao machado: as três raízes cortadas e o coração vivo.</summary>
        public static bool HeartOpen(EntityManager em) => Has(em) && !Of(em).HeartDead && RootsCut(em) >= 3;

        /// <summary>O primeiro corte pede confirmação: sem coração, não há mais fungo, erva nem essência.</summary>
        public static string FirstCutWarning =>
            "Cortar as raízes e o coração acaba com a corrupção para sempre: fungo tóxico, erva-de-bruxa e essência deixam de existir neste mundo (fora o estoque e o que os vizinhos venderem).";

        /// <summary>"Cortar a raiz" (índice) ou o coração (−1). O primeiro corte pede confirm = true.</summary>
        public static bool OrderCut(EntityManager em, int root, bool confirm, out string why)
        {
            why = null;
            if (!Exists(em)) { why = "não há pântano"; return false; }
            Place(em, 0);
            SwampState s = Of(em);
            if (s.HeartDead) { why = "o coração já morreu"; return false; }
            if (!s.CutConfirmed && !confirm) { why = FirstCutWarning; return false; }
            s.CutConfirmed = true;
            if (root < 0)
            {
                if (RootsCut(em) < 3) { why = "o núcleo só se abre com as três raízes cortadas"; return false; }
                s.HeartOrdered = true;
                Set(em, s);
                return true;
            }
            Set(em, s);
            DynamicBuffer<SwampRoot> roots = Roots(em);
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].Index != root) continue;
                if (roots[i].Cut) { why = "a raiz já está cortada"; return false; }
                if (!Known(em, root)) { why = "ninguém sabe onde fica essa raiz"; return false; }
                SwampRoot r = roots[i];
                r.Ordered = true;
                roots[i] = r;
                return true;
            }
            why = "não há essa raiz";
            return false;
        }

        /// <summary>Trabalho de machado numa raiz (somado de quem corta); true quando ela cai.</summary>
        public static bool WorkRoot(EntityManager em, int root, float seconds, double now)
        {
            DynamicBuffer<SwampRoot> roots = Roots(em);
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].Index != root || roots[i].Cut) continue;
                SwampRoot r = roots[i];
                if (r.Work > 0f && now - r.WorkAt > SwampRules.CutKeptDays * WorldTime.DayLength) r.Work = 0f;
                r.Work += seconds;
                r.WorkAt = now;
                bool done = r.Work >= SwampRules.RootSeconds;
                if (done) { r.Cut = true; r.Ordered = false; r.CutAt = now; r.RegrowAt = now + SwampRules.RootRegrowDays * WorldTime.DayLength; r.Work = 0f; }
                roots[i] = r;
                if (done) CutBlocks(em, root, true);
                if (done) Surge.RootCut(em, now); // H4-7: cortar uma raiz durante o surto o encerra na hora
                return done;
            }
            return false;
        }

        /// <summary>Trabalho no núcleo aberto; true quando o coração morre.</summary>
        public static bool WorkHeart(EntityManager em, float seconds, double now)
        {
            if (!HeartOpen(em)) return false;
            SwampState s = Of(em);
            if (s.HeartWork > 0f && now - s.HeartWorkAt > SwampRules.CutKeptDays * WorldTime.DayLength) s.HeartWork = 0f;
            s.HeartWork += seconds;
            s.HeartWorkAt = now;
            Set(em, s);
            if (s.HeartWork < SwampRules.HeartSeconds) return false;
            KillHeart(em, now);
            return true;
        }

        /// <summary>O coração morre: a mancha para de crescer e encolhe; os afogados caem; a floresta
        /// agradece (+30, uma vez); o núcleo se abre (some).</summary>
        public static void KillHeart(EntityManager em, double now)
        {
            SwampState s = Of(em);
            if (s.HeartDead) return;
            s.HeartDead = true;
            s.HeartDiedAt = now;
            s.HeartOrdered = false;
            s.HeartWork = 0f;
            Set(em, s);
            SwampSite site = Site(em);
            int3 core = Swamp.Core(site);
            VoxelWorldBootstrap.RequestEdit(em, core, BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(em, core + new int3(0, 1, 0), BlockIds.Air);
            SwampCreatures.HeartDied(em);
            AncientForests.HeartKilled(em);
            NeighboursSell(em, site);
            Apply(em);
            ColonyLog.Post(em, "O coração da corrupção morreu. A mancha para de crescer e vai encolher 2 blocos por dia.", MessageKind.Goal, core);
        }

        /// <summary>Sem coração, as vilas vizinhas mais perto do pântano passam a vender o que sobrou dele:
        /// a mais perto fungo tóxico e erva-de-bruxa; a segunda, essência (leitura assumida da divisão).</summary>
        static void NeighboursSell(EntityManager em, in SwampSite site)
        {
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            Entity first = Entity.Null, second = Entity.Null;
            float d1 = float.MaxValue, d2 = float.MaxValue;
            foreach (Entity t in towns)
            {
                float d = math.distance((float2)em.GetComponentData<Town>(t).Location, site.Centre);
                if (d < d1) { second = first; d2 = d1; first = t; d1 = d; }
                else if (d < d2) { second = t; d2 = d; }
            }
            if (first != Entity.Null)
            {
                Town a = em.GetComponentData<Town>(first);
                a.Produces1 = Item.ToxicFungus;
                a.Produces2 = Item.WitchWeed;
                em.SetComponentData(first, a);
                ColonyLog.Post(em, $"{a.Name} passa a vender fungo tóxico e erva-de-bruxa: os do pântano acabaram.", MessageKind.Info);
            }
            if (second != Entity.Null)
            {
                Town b = em.GetComponentData<Town>(second);
                b.Produces2 = Item.Essence;
                em.SetComponentData(second, b);
                ColonyLog.Post(em, $"{b.Name} passa a vender essência.", MessageKind.Info);
            }
        }

        /// <summary>A raiz i cortada (os dois blocos de cima saem; fica o toco) ou rebrotada.</summary>
        public static void CutBlocks(EntityManager em, int root, bool cut)
        {
            SwampSite site = Site(em);
            if (root < 0 || root >= site.Roots.Length) return;
            int2 c = site.Roots[root];
            int b = site.RootBase[root];
            for (int dz = 0; dz < SwampRules.RootSide; dz++)
            for (int dx = 0; dx < SwampRules.RootSide; dx++)
            for (int y = 2; y <= SwampRules.RootHeight; y++)
                VoxelWorldBootstrap.RequestEdit(em, new int3(c.x + dx, b + y, c.y + dz), cut ? BlockIds.Air : BlockIds.RootWood);
        }

        /// <summary>O ponto de trabalho mais perto de uma raiz (ou do núcleo, root −1).</summary>
        public static int3 CutSpot(EntityManager em, int root) =>
            root < 0 ? Swamp.Core(Site(em)) - new int3(0, 2, 1) : Swamp.RootFoot(Site(em), root) - new int3(1, 0, 0);

        /// <summary>H4-5: o Druida curou a terra aqui: sã por 5 dias.</summary>
        public static void Heal(EntityManager em, float2 at, double now)
        {
            Heals(em).Add(new SwampHeal { At = at, Until = now + ForestRules.HealLandDays * WorldTime.DayLength });
            Apply(em);
        }

        // ------------------------------------------------------------------ resina

        /// <summary>Por que este salgueiro não dá resina agora (null: dá).</summary>
        public static string CannotTap(EntityManager em, int2 trunk, double now)
        {
            foreach (WillowTap t in Taps(em))
                if (t.Trunk.Equals(trunk) && now < t.Next) return "sangrou há menos de 2 dias";
            return null;
        }

        /// <summary>A resina tirada: a árvore fica de pé e só dá de novo em 2 dias.</summary>
        public static void Tapped(EntityManager em, int2 trunk, double now)
        {
            DynamicBuffer<WillowTap> taps = Taps(em);
            double next = now + SwampRules.ResinEveryDays * WorldTime.DayLength;
            for (int i = 0; i < taps.Length; i++)
                if (taps[i].Trunk.Equals(trunk)) { taps[i] = new WillowTap { Trunk = trunk, Next = next }; return; }
            taps.Add(new WillowTap { Trunk = trunk, Next = next });
        }

        /// <summary>"Sangrar salgueiro": o salgueiro carregado mais perto de um ponto que ainda dê.</summary>
        public static bool OrderResin(EntityManager em, float3 near, out int2 trunk, out string why)
        {
            why = null;
            trunk = default;
            WorldMap map = Map(em);
            if (!map.Swamp.Exists) { why = "não há pântano"; return false; }
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            VoxelReader w = VoxelReader.Create(em);
            int2 at = (int2)math.floor(near.xz);
            float best = float.MaxValue;
            int2 c0 = (int2)math.floor((float2)(at - 48) / SwampRules.WillowGrid), c1 = (int2)math.floor((float2)(at + 48) / SwampRules.WillowGrid);
            for (int cz = c0.y; cz <= c1.y; cz++)
            for (int cx = c0.x; cx <= c1.x; cx++)
            {
                if (!Swamp.WillowOfCell(map.Swamp, new int2(cx, cz), ctx.SeedOffset, out int2 t, out _, out _)) continue;
                int ground = TerrainGenerator.Column(t.x, t.y, ctx).Surface;
                var foot = new int3(t.x, ground + 1, t.y);
                if (!w.IsLoaded(foot) || w.Block(foot) != BlockIds.WillowWood || CannotTap(em, t, now) != null) continue;
                float d = math.distancesq((float2)t, near.xz);
                if (d < best) { best = d; trunk = t; }
            }
            if (best == float.MaxValue) { why = "nenhum salgueiro de pé dá resina aqui perto agora"; return false; }
            DynamicBuffer<ResinOrder> orders = ResinOrders(em);
            foreach (ResinOrder o in orders) if (o.Trunk.Equals(trunk)) { why = "já pedido"; return false; }
            orders.Add(new ResinOrder { Trunk = trunk });
            return true;
        }

        // ------------------------------------------------------------------ plantas

        public static Item PlantItem(ushort block) => block switch
        {
            BlockIds.Reed => Item.Grain, // o junco vale palha: o sapê do jogo gasta trigo (leitura assumida)
            BlockIds.SwampFlower => Item.SwampFlower,
            BlockIds.ToxicFungus => Item.ToxicFungus,
            BlockIds.WitchWeed => Item.WitchWeed,
            _ => default,
        };

        public static double PlantBack(ushort block) => block switch
        {
            BlockIds.SwampFlower => SwampRules.FlowerBackDays,
            BlockIds.ToxicFungus => SwampRules.FungusBackDays,
            BlockIds.WitchWeed => SwampRules.WeedBackDays,
            _ => SwampRules.FlowerBackDays,
        } * WorldTime.DayLength;

        /// <summary>Colhida: some do chão e volta no prazo dela (o junco também volta, no da flor).</summary>
        public static void Picked(EntityManager em, int3 cell, ushort block, double now)
        {
            VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Air);
            Regrows(em).Add(new SwampRegrow { Cell = cell, Block = block, Back = now + PlantBack(block) });
        }

        // ------------------------------------------------------------------ receitas da bruxa

        public const byte AntidoteBit = 1, IncenseBit = 2, PoisonBit = 4, TonicBit = 8;

        public static readonly byte[] RecipeBits = { AntidoteBit, IncenseBit, PoisonBit, TonicBit };

        public static string RecipeName(byte bit) => bit switch
        {
            AntidoteBit => "Antídoto",
            IncenseBit => "Incenso repelente",
            PoisonBit => "Veneno de lâmina",
            _ => "Tônico de sangue",
        };

        /// <summary>A receita do pântano (bit) já foi paga à bruxa. 0: não é do pântano.</summary>
        public static bool Taught(EntityManager em, byte bit) => bit == 0 || (Has(em) && (Of(em).Taught & bit) != 0);

        // ------------------------------------------------------------------ a bruxa

        public static string WitchName(uint look)
        {
            var random = Random.CreateFromIndex(look);
            return "Velha " + ColonySetup.RandomName(ref random);
        }

        /// <summary>Os preços dobram com a mancha perto da palafita (ou desde que ela fugiu, até a mancha recuar).</summary>
        public static bool Doubled(EntityManager em)
        {
            SwampState s = Of(em);
            SwampSite site = Site(em);
            if (!site.Exists || s.HeartDead) return false;
            float toHut = math.distance((float2)site.Hut, site.HeartCentre) - s.Radius;
            if (toHut < SwampRules.WitchFlee) return true;
            if (!s.WitchMoved) return false;
            float toOld = math.distance((float2)(s.WitchAt == 0 ? site.HutB : site.HutA), site.HeartCentre) - s.Radius;
            return toOld < SwampRules.WitchFlee;
        }

        /// <summary>O preço de um serviço (em essências ou moedas), dobrado se for o caso.</summary>
        public static int Price(EntityManager em, WitchService service, WitchPay pay)
        {
            int k = Doubled(em) ? 2 : 1;
            return service switch
            {
                WitchService.TeachRecipe => (pay == WitchPay.Essence ? SwampRules.RecipeEssence : SwampRules.RecipeCoins) * k,
                WitchService.ShowRoot => (pay == WitchPay.Essence ? SwampRules.RootEssence : SwampRules.RootCoins) * k,
                WitchService.BuyAntidote => SwampRules.AntidoteCoins * k,
                _ => SwampRules.EssenceBuys,
            };
        }

        static int Coins(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<Treasury>(colony) ? em.GetComponentData<Treasury>(colony).Coins : 0;
        }

        static void AddCoins(EntityManager em, int delta)
        {
            Entity colony = Colony.Ensure(em);
            Treasury t = em.HasComponent<Treasury>(colony) ? em.GetComponentData<Treasury>(colony) : default;
            t.Coins += delta;
            if (em.HasComponent<Treasury>(colony)) em.SetComponentData(colony, t);
            else em.AddComponentData(colony, t);
        }

        /// <summary>O que o aldeão leva da vila para pagar (essência), ou 0.</summary>
        public static int Carry(EntityManager em, in WitchOrder order)
        {
            if (order.Service == WitchService.SellEssence) return math.max(1, order.Arg);
            if (order.Pay != WitchPay.Essence || order.Service == WitchService.BuyAntidote) return 0;
            return Price(em, order.Service, WitchPay.Essence);
        }

        /// <summary>Por que este pedido não pode ser feito (null: pode). Só o que se sabe antes de ir.</summary>
        public static string CannotAsk(EntityManager em, in WitchOrder order)
        {
            if (!Exists(em)) return "não há pântano";
            Place(em, 0);
            SwampState s = Of(em);
            switch (order.Service)
            {
                case WitchService.TeachRecipe:
                    if (order.Arg == 0 || (s.Taught & order.Arg) != 0) return "essa receita já foi ensinada";
                    break;
                case WitchService.ShowRoot:
                    if (order.Arg < 0 || order.Arg > 2) return "não há essa raiz";
                    if ((s.Shown & (1 << order.Arg)) != 0) return "essa raiz já foi mostrada";
                    break;
                case WitchService.BuyAntidote:
                    if (s.HeartDead && s.FungusStock <= 0 && s.WeedStock <= 0) break;
                    break;
            }
            int carry = Carry(em, order);
            if (carry > 0 && Colony.Stock(em).Get(Item.Essence) < carry) return $"faltam essências ({carry})";
            if (order.Pay == WitchPay.Coins && order.Service != WitchService.SellEssence)
            {
                int price = Price(em, order.Service, WitchPay.Coins) * (order.Service == WitchService.BuyAntidote ? math.max(1, order.Arg) : 1);
                if (Coins(em) < price) return $"faltam moedas ({price})";
            }
            return null;
        }

        /// <summary>"Visitar a bruxa": o aldeão vai à palafita (com a essência, se paga com ela).</summary>
        public static bool Order(EntityManager em, Entity v, in WitchOrder order, out string why)
        {
            why = CannotAsk(em, order);
            if (why == null && em.HasComponent<Child>(v)) why = "precisa ser um adulto";
            if (why == null && !VillagerSystem.CanDirect(em, v)) why = "não pode agora";
            if (why != null) return false;
            if (em.HasComponent<WitchOrder>(v)) em.SetComponentData(v, order);
            else em.AddComponentData(v, order);
            em.World.GetExistingSystemManaged<VillagerSystem>()?.RequestRecheck();
            return true;
        }

        /// <summary>
        /// O aldeão chegou à palafita: a troca vale agora. Ensina a receita, mostra a raiz, vende
        /// antídoto (até 2 por dia), compra essência; com o coração morto, dá de graça a receita que
        /// faltar e vende o estoque de fungo e erva. Devolve a resposta (para o diário); o que ele
        /// leva de volta vai na mão (gift, count); `paid` é a essência usada da que levava.
        /// </summary>
        public static string Deal(EntityManager em, in WitchOrder order, int essenceCarried, double now, out Item gift, out int count, out int paid)
        {
            gift = default;
            count = 0;
            paid = 0;
            SwampState s = Of(em);
            string name = WitchName(s.WitchLook);
            int day = (int)(now / WorldTime.DayLength) + 1;
            // Coração morto: a receita que faltar sai de graça.
            if (s.HeartDead && order.Service == WitchService.TeachRecipe && (s.Taught & order.Arg) == 0)
            {
                s.Taught |= (byte)order.Arg;
                Set(em, s);
                return $"{name}: \"Já não me serve guardar.\" Ensina de graça {RecipeName((byte)order.Arg).ToLowerInvariant()} (bancada de alquimia).";
            }
            switch (order.Service)
            {
                case WitchService.TeachRecipe:
                case WitchService.ShowRoot:
                {
                    bool recipe = order.Service == WitchService.TeachRecipe;
                    if (recipe ? (s.Taught & order.Arg) != 0 : (s.Shown & (1 << order.Arg)) != 0) return $"{name} já fez isso.";
                    int price = Price(em, order.Service, order.Pay);
                    if (order.Pay == WitchPay.Essence)
                    {
                        if (essenceCarried < price) return $"{name} quer {price} essências.";
                        paid = price;
                    }
                    else
                    {
                        if (Coins(em) < price) return $"{name} quer {price} moedas.";
                        AddCoins(em, -price);
                    }
                    if (recipe) { s.Taught |= (byte)order.Arg; Set(em, s); return $"{name} ensinou {RecipeName((byte)order.Arg).ToLowerInvariant()} (bancada de alquimia)."; }
                    s.Shown |= (byte)(1 << order.Arg);
                    Set(em, s);
                    return $"{name} mostrou no mapa a raiz {order.Arg + 1}.";
                }
                case WitchService.BuyAntidote:
                {
                    if (s.AntidoteDay != day) { s.AntidoteDay = day; s.AntidotesSold = 0; }
                    int want = math.clamp(order.Arg, 1, SwampRules.AntidotesPerDay);
                    int can = math.min(want, SwampRules.AntidotesPerDay - s.AntidotesSold);
                    int each = Price(em, WitchService.BuyAntidote, WitchPay.Coins);
                    can = math.min(can, Coins(em) / math.max(1, each));
                    if (can <= 0) { Set(em, s); return $"{name} não vende mais antídoto hoje (até {SwampRules.AntidotesPerDay} por dia)."; }
                    s.AntidotesSold += can;
                    Set(em, s);
                    AddCoins(em, -can * each);
                    gift = Item.Antidote;
                    count = can;
                    return $"{name} vendeu {ItemCatalog.CountName(Item.Antidote, can)} por {can * each} moedas.";
                }
                default:
                {
                    if (essenceCarried <= 0) return $"{name} não recebeu essência nenhuma.";
                    paid = essenceCarried;
                    AddCoins(em, essenceCarried * SwampRules.EssenceBuys);
                    return $"{name} comprou {ItemCatalog.CountName(Item.Essence, essenceCarried)} por {essenceCarried * SwampRules.EssenceBuys} moedas.";
                }
            }
        }

        /// <summary>Com o coração morto: compra do estoque dela (20 de fungo e 20 de erva, sem repor), pelo valor do item.</summary>
        public static bool BuyLeftover(EntityManager em, Item item, int n, out string why)
        {
            why = null;
            SwampState s = Of(em);
            if (!s.HeartDead) { why = "ela só vende o estoque depois que o coração morre"; return false; }
            int left = item == Item.ToxicFungus ? s.FungusStock : s.WeedStock;
            n = math.min(n, left);
            int price = n * ItemCatalog.Value(item);
            if (n <= 0) { why = "acabou"; return false; }
            if (Coins(em) < price) { why = $"faltam moedas ({price})"; return false; }
            AddCoins(em, -price);
            if (item == Item.ToxicFungus) s.FungusStock -= n; else s.WeedStock -= n;
            Set(em, s);
            StockpileOps.Drop(em, item, n, Swamp.HutDoor(Site(em)));
            return true;
        }

        // ------------------------------------------------------------------ Miasma

        /// <summary>Miasma por hora: dentro +6 (máscara +3; o colete tira 25% do ganho); fora −4.</summary>
        public static float PerHour(bool inside, bool mask, bool vest)
        {
            if (!inside) return SwampRules.MiasmaOutside;
            return (mask ? SwampRules.MiasmaMasked : SwampRules.MiasmaInside) * (vest ? SwampRules.VestKeeps : 1f);
        }

        public static float MiasmaOf(EntityManager em, Entity v) => em.HasComponent<Miasma>(v) ? em.GetComponentData<Miasma>(v).Value : 0f;

        public static bool Nauseous(float miasma) => miasma >= SwampRules.NauseousFrom && miasma < SwampRules.MiasmaMax;

        public static float WorkFactor(EntityManager em, Entity v) => Nauseous(MiasmaOf(em, v)) ? SwampRules.NauseousWork : 1f;

        /// <summary>Soma Miasma (o golpe de afogado); a 100, a podridão.</summary>
        public static void AddMiasma(EntityManager em, Entity v, float amount, double now)
        {
            Miasma m = em.HasComponent<Miasma>(v) ? em.GetComponentData<Miasma>(v) : new Miasma { Since = now };
            m.Value = math.clamp(m.Value + amount, 0f, SwampRules.MiasmaMax);
            if (em.HasComponent<Miasma>(v)) em.SetComponentData(v, m); else em.AddComponentData(v, m);
            if (m.Value >= SwampRules.MiasmaMax) Rot(em, v, now);
        }

        /// <summary>A podridão (doença pelas regras da febre, H2-5): de cama até tratar; não passa a ninguém.</summary>
        public static void Rot(EntityManager em, Entity v, double now)
        {
            if (em.HasComponent<Illness>(v) && em.GetComponentData<Illness>(v).Kind == IllnessKind.Rot) return;
            int day = em.HasComponent<WorldTime>(Colony.Ensure(em)) ? em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day : 0;
            Illness rot = Colds.Fever(day);
            rot.Kind = IllnessKind.Rot;
            if (em.HasComponent<Illness>(v)) em.SetComponentData(v, rot); else em.AddComponentData(v, rot);
            string name = em.GetComponentData<Villager>(v).Name.ToString();
            Alerts.Warn(em, $"{name} pegou a podridão (Miasma 100): de cama até o curandeiro tratar ({IllnessRules.TreatmentsToCure} vezes; {IllnessRules.TreatmentsToCureInInfirmary} na enfermaria), ou um antídoto.", null, v);
        }

        /// <summary>O antídoto: Miasma a zero, cura a podridão e o veneno de aranha.</summary>
        public static void Antidote(EntityManager em, Entity v, double now)
        {
            if (em.HasComponent<Miasma>(v)) { Miasma m = em.GetComponentData<Miasma>(v); m.Value = 0f; em.SetComponentData(v, m); }
            if (em.HasComponent<SpiderPoison>(v)) em.RemoveComponent<SpiderPoison>(v);
            if (em.HasComponent<Illness>(v) && em.GetComponentData<Illness>(v).Kind == IllnessKind.Rot) Colds.Recover(em, v, now);
        }

        /// <summary>Quem precisa do antídoto: com podridão ou veneno de aranha.</summary>
        public static bool NeedsAntidote(EntityManager em, Entity v) =>
            em.HasComponent<SpiderPoison>(v) || (em.HasComponent<Illness>(v) && em.GetComponentData<Illness>(v).Kind == IllnessKind.Rot);
    }

    /// <summary>O que a H4-4 salva: o pântano (mancha, raízes, coração, bruxa, populações, o que volta,
    /// sangrias, terra curada, marcos). O Miasma, a máscara e o veneno vão com o aldeão.</summary>
    [System.Serializable]
    public class SwampSave
    {
        [System.Serializable] public class RootSave { public int index; public bool cut, ordered, seen; public double cutAt, regrowAt, workAt; public float work; }
        [System.Serializable] public class CellSave { public int x, y, z, block; public double at; }
        [System.Serializable] public class HoldSave { public int x, y, z; public float radius; }
        [System.Serializable] public class BurnSave { public int x, y, z; public double until; }

        public bool placed, heartDead, heartOrdered, cutConfirmed, found, witchMoved, stockSet;
        public float radius, heartWork;
        public int growDays, lastDay, witchAt, taught, shown, antidoteDay, antidotesSold, fungusStock, weedStock, lizards, frogs, spiders, nests;
        public double heartDiedAt, heartWorkAt, nextDrowned;
        public uint witchLook;
        public List<RootSave> roots = new List<RootSave>();
        public List<CellSave> regrow = new List<CellSave>(), taps = new List<CellSave>(), resin = new List<CellSave>(), heals = new List<CellSave>();
        public List<HoldSave> holds = new List<HoldSave>();
        public List<BurnSave> incense = new List<BurnSave>();
        public List<SwampCreatureSave> creatures = new List<SwampCreatureSave>();

        public static SwampSave Capture(EntityManager em)
        {
            var save = new SwampSave();
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<SwampState>(colony))
            {
                SwampState s = em.GetComponentData<SwampState>(colony);
                save.placed = s.Placed; save.radius = s.Radius; save.growDays = s.GrowDays; save.lastDay = s.LastDay;
                save.heartDead = s.HeartDead; save.heartDiedAt = s.HeartDiedAt; save.heartWork = s.HeartWork; save.heartWorkAt = s.HeartWorkAt;
                save.heartOrdered = s.HeartOrdered; save.cutConfirmed = s.CutConfirmed; save.found = s.Found;
                save.witchAt = s.WitchAt; save.witchMoved = s.WitchMoved; save.taught = s.Taught; save.shown = s.Shown;
                save.antidoteDay = s.AntidoteDay; save.antidotesSold = s.AntidotesSold; save.fungusStock = s.FungusStock; save.weedStock = s.WeedStock;
                save.stockSet = s.StockSet; save.witchLook = s.WitchLook;
                save.lizards = s.Lizards; save.frogs = s.Frogs; save.spiders = s.Spiders; save.nests = s.Nests; save.nextDrowned = s.NextDrowned;
            }
            if (em.HasBuffer<SwampRoot>(colony))
                foreach (SwampRoot r in em.GetBuffer<SwampRoot>(colony))
                    save.roots.Add(new RootSave { index = r.Index, cut = r.Cut, ordered = r.Ordered, seen = r.Seen, cutAt = r.CutAt, regrowAt = r.RegrowAt, work = r.Work, workAt = r.WorkAt });
            if (em.HasBuffer<SwampRegrow>(colony))
                foreach (SwampRegrow r in em.GetBuffer<SwampRegrow>(colony)) save.regrow.Add(new CellSave { x = r.Cell.x, y = r.Cell.y, z = r.Cell.z, block = r.Block, at = r.Back });
            if (em.HasBuffer<WillowTap>(colony))
                foreach (WillowTap t in em.GetBuffer<WillowTap>(colony)) save.taps.Add(new CellSave { x = t.Trunk.x, z = t.Trunk.y, at = t.Next });
            if (em.HasBuffer<ResinOrder>(colony))
                foreach (ResinOrder o in em.GetBuffer<ResinOrder>(colony)) save.resin.Add(new CellSave { x = o.Trunk.x, z = o.Trunk.y });
            if (em.HasBuffer<SwampHeal>(colony))
                foreach (SwampHeal h in em.GetBuffer<SwampHeal>(colony)) save.heals.Add(new CellSave { x = (int)math.floor(h.At.x * 16f), z = (int)math.floor(h.At.y * 16f), at = h.Until });
            using (var q = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart), typeof(ContainmentHold)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    int3 a = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(e).Anchor;
                    save.holds.Add(new HoldSave { x = a.x, y = a.y, z = a.z, radius = em.GetComponentData<ContainmentHold>(e).Radius });
                }
            using (var q = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart), typeof(IncenseBurning)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    int3 a = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(e).Anchor;
                    save.incense.Add(new BurnSave { x = a.x, y = a.y, z = a.z, until = em.GetComponentData<IncenseBurning>(e).Until });
                }
            SwampCreatures.Capture(em, save.creatures);
            return save;
        }

        /// <summary>Depois das peças (os marcos e o incenso vão pela posição).</summary>
        public static void Restore(EntityManager em, SwampSave save)
        {
            Entity colony = Colony.Ensure(em);
            using (var q = em.CreateEntityQuery(typeof(SwampCreature))) em.DestroyEntity(q);
            if (em.HasComponent<SwampState>(colony)) em.RemoveComponent<SwampState>(colony);
            foreach (System.Type t in new[] { typeof(SwampRoot), typeof(SwampRegrow), typeof(WillowTap), typeof(ResinOrder), typeof(SwampHeal) })
                if (em.HasComponent(colony, ComponentType.ReadWrite(t))) em.RemoveComponent(colony, ComponentType.ReadWrite(t));
            SwampSystem.Forget();
            if (save == null || !save.placed) { Swamps.Apply(em); return; }
            em.AddComponentData(colony, new SwampState
            {
                Placed = true, Radius = save.radius, GrowDays = save.growDays, LastDay = save.lastDay,
                HeartDead = save.heartDead, HeartDiedAt = save.heartDiedAt, HeartWork = save.heartWork, HeartWorkAt = save.heartWorkAt,
                HeartOrdered = save.heartOrdered, CutConfirmed = save.cutConfirmed, Found = save.found,
                WitchAt = (byte)save.witchAt, WitchMoved = save.witchMoved, Taught = (byte)save.taught, Shown = (byte)save.shown,
                AntidoteDay = save.antidoteDay, AntidotesSold = save.antidotesSold, FungusStock = save.fungusStock, WeedStock = save.weedStock,
                StockSet = save.stockSet, WitchLook = save.witchLook,
                Lizards = save.lizards, Frogs = save.frogs, Spiders = save.spiders, Nests = save.nests, NextDrowned = save.nextDrowned,
            });
            DynamicBuffer<SwampRoot> roots = em.AddBuffer<SwampRoot>(colony);
            foreach (RootSave r in save.roots)
                roots.Add(new SwampRoot { Index = r.index, Cut = r.cut, Ordered = r.ordered, Seen = r.seen, CutAt = r.cutAt, RegrowAt = r.regrowAt, Work = r.work, WorkAt = r.workAt });
            DynamicBuffer<SwampRegrow> regrow = em.AddBuffer<SwampRegrow>(colony);
            foreach (CellSave c in save.regrow) regrow.Add(new SwampRegrow { Cell = new int3(c.x, c.y, c.z), Block = (ushort)c.block, Back = c.at });
            DynamicBuffer<WillowTap> taps = em.AddBuffer<WillowTap>(colony);
            foreach (CellSave c in save.taps) taps.Add(new WillowTap { Trunk = new int2(c.x, c.z), Next = c.at });
            DynamicBuffer<ResinOrder> resin = em.AddBuffer<ResinOrder>(colony);
            foreach (CellSave c in save.resin) resin.Add(new ResinOrder { Trunk = new int2(c.x, c.z) });
            DynamicBuffer<SwampHeal> heals = em.AddBuffer<SwampHeal>(colony);
            foreach (CellSave c in save.heals) heals.Add(new SwampHeal { At = new float2(c.x, c.z) / 16f, Until = c.at });
            using (var q = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    int3 a = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(e).Anchor;
                    foreach (HoldSave h in save.holds)
                        if (a.Equals(new int3(h.x, h.y, h.z)))
                        {
                            if (em.HasComponent<ContainmentHold>(e)) em.SetComponentData(e, new ContainmentHold { Radius = h.radius });
                            else em.AddComponentData(e, new ContainmentHold { Radius = h.radius });
                        }
                    foreach (BurnSave b in save.incense)
                        if (a.Equals(new int3(b.x, b.y, b.z)))
                        {
                            if (em.HasComponent<IncenseBurning>(e)) em.SetComponentData(e, new IncenseBurning { Until = b.until });
                            else em.AddComponentData(e, new IncenseBurning { Until = b.until });
                        }
                }
            SwampCreatures.Restore(em, save.creatures);
            Swamps.Apply(em);
        }
    }
}
