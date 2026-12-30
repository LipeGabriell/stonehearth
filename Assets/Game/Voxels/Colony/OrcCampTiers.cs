using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os quatro tamanhos de um acampamento orc (EXTRA-11, 5.1). A cidadela só existe no lar de um clã, que vem com o lote 3.</summary>
    public enum CampTier : byte { Small, Settled, Fortress, Citadel }

    /// <summary>O que um dia mudou num acampamento.</summary>
    public enum CampChange : byte { None, Building, Grew, Shrank }

    /// <summary>Os números de cada tamanho, e o que faz crescer e encolher.</summary>
    public static class CampTiers
    {
        static readonly string[] Names = { "Pequeno", "Estabelecido", "Fortaleza", "Cidadela" };
        static readonly int[] Warriors = { CampRules.MostWarriors, 14, 22, 30 }, Tents = { CampRules.MostTents, 7, 9, 12 }, Cage = { 2, 4, 6, 8 };
        static readonly int[] Ransom = { Combat.RansomCoins, 110, 140, 180 }, Radii = { CampRules.CampRadius, 12, 18, 24 }, Anchor = { StreamRules.OrcCampRadius, 2, 3, 3 };
        static readonly float[] Supply = { CampRules.MostSupply, 150f, 220f, 300f }, Every = { CampRules.GrowEveryDays, 1.5f, 1.25f, 1f };
        static readonly float[] Asks = { CampRules.GrowSupply, 60f, 88f, 120f }, Hunt = { CampRules.SupplyPerHunt, 7f, 9f, 11f };
        static readonly float[] Totem = { CampRules.TotemSeconds, 45f, 60f, 90f }, Build = { 2f, 3f, 4f, 0f };
        /// <summary>Do tamanho estabelecido para cima, o acampamento gasta 1 de suprimento por dia a cada tantos guerreiros.</summary>
        public const int WarriorsFedByOne = 5;
        /// <summary>Cresce depois de tantos dias seguidos cheio de gente (no máximo um a menos) e com esta parte do
        /// suprimento; a obra gasta esta outra.</summary>
        public const int FullDays = 3;
        public const float FullSupply = 0.8f, BuildCost = 0.6f;
        /// <summary>Encolhe depois de tantos dias com menos desta parte da gente, ou com o depósito queimado duas vezes em tantos dias.</summary>
        public const int LowDays = 5;
        public const float LowWarriors = 0.25f, BurnWindowDays = 10f;
        /// <summary>Um depósito queimado é refeito depois de tantos dias.</summary>
        public const float DepotDays = 3f;
        /// <summary>Queimar o depósito leva esta parte do suprimento máximo (50 no pequeno).</summary>
        public const float BurnShare = 0.5f;
        /// <summary>Orcs com corpo num acampamento, no máximo; o resto sai das tendas quando alguém cai.</summary>
        public const int MostBodies = 24;
        /// <summary>Lutadores num grupo de ataque, no máximo.</summary>
        public const int MostAttackers = 15;
        /// <summary>A paliçada: altura em blocos e meia largura das aberturas.</summary>
        public const int FenceHeight = 3, OpeningHalf = 1;

        public static string Name(CampTier t) => Names[(int)t];
        public static int MostWarriors(CampTier t) => Warriors[(int)t];
        public static float MostSupply(CampTier t) => Supply[(int)t];
        public static float GrowEvery(CampTier t) => Every[(int)t];
        public static float GrowSupply(CampTier t) => Asks[(int)t];
        public static float HuntPerDay(CampTier t) => Hunt[(int)t];
        public static float Upkeep(CampTier t, int warriors) => t == CampTier.Small ? 0f : warriors / (float)WarriorsFedByOne;
        public static int Radius(CampTier t) => Radii[(int)t];
        public static int AnchorRadius(CampTier t) => Anchor[(int)t];
        public static int MostTents(CampTier t) => Tents[(int)t];
        public static int CageHolds(CampTier t) => Cage[(int)t];
        public static int RansomCoins(CampTier t) => Ransom[(int)t];
        public static float TotemSeconds(CampTier t) => Totem[(int)t];
        public static float BuildDays(CampTier t) => Build[(int)t];

        /// <summary>Até que tamanho um acampamento pode crescer agora: o de frente, pela fase da vila; os outros, até
        /// fortaleza (a cidadela é do lar). Onde as fases não mandam, ninguém cresce.</summary>
        public static CampTier Allowed(EntityManager em, in OrcCamp camp)
        {
            if (!Fame.On(em)) return camp.Tier;
            if (camp.Far) return CampTier.Fortress;
            int phase = Fame.Phase(em);
            return phase <= 2 ? CampTier.Small : phase <= 4 ? CampTier.Settled : CampTier.Fortress;
        }

        /// <summary>Mais um dia: o gasto, a obra, e se cresce ou encolhe.</summary>
        public static CampChange Day(ref OrcCamp c, CampTier allowed, double now)
        {
            OrcCamps.AddSupply(ref c, -Upkeep(c.Tier, c.Warriors));
            if (c.WorkEnds > 0)
            {
                if (now < c.WorkEnds) return CampChange.None;
                c.WorkEnds = 0;
                c.FullFor = c.LowFor = 0;
                c.Tier++;
                return CampChange.Grew;
            }
            c.LowFor = c.Tier > CampTier.Small && c.Warriors < MostWarriors(c.Tier) * LowWarriors ? c.LowFor + 1 : 0;
            if (c.LowFor >= LowDays) { Shrink(ref c); return CampChange.Shrank; }
            bool full = c.Warriors >= MostWarriors(c.Tier) - 1 && c.Supply >= MostSupply(c.Tier) * FullSupply;
            c.FullFor = full ? c.FullFor + 1 : 0;
            if (c.FullFor < FullDays || c.Tier >= allowed) return CampChange.None;
            c.FullFor = 0;
            c.WorkEnds = now + BuildDays(c.Tier) * WorldTime.DayLength;
            OrcCamps.AddSupply(ref c, -MostSupply(c.Tier) * BuildCost);
            return CampChange.Building;
        }

        /// <summary>Um guerreiro novo quando há suprimento, e outro chefe dias depois de o último cair.</summary>
        public static void Grow(ref OrcCamp camp, double now)
        {
            if (now >= camp.GrowAt)
            {
                camp.GrowAt = now + CampTiers.GrowEvery(camp.Tier) * WorldTime.DayLength;
                if (camp.Supply >= CampTiers.GrowSupply(camp.Tier) && camp.Warriors < CampTiers.MostWarriors(camp.Tier))
                {
                    camp.Warriors++;
                    OrcCamps.AddSupply(ref camp, -CampRules.WarriorCost);
                }
            }
            if (camp.ChiefAlive || camp.ChiefBackAt <= 0 || now < camp.ChiefBackAt || camp.Warriors <= 0) return;
            camp.Warriors--;
            camp.ChiefAlive = true;
            camp.ChiefBackAt = 0;
        }

        /// <summary>Um tamanho a menos: o suprimento que não cabe se perde; a gente a mais fica até cair.</summary>
        public static void Shrink(ref OrcCamp c)
        {
            if (c.Tier == CampTier.Small) return;
            c.Tier--;
            c.WorkEnds = 0;
            c.FullFor = c.LowFor = 0;
            OrcCamps.AddSupply(ref c, 0f);
        }

        /// <summary>O depósito queimou: a segunda vez em dez dias encolhe o acampamento.</summary>
        public static bool Burnt(ref OrcCamp c, double now)
        {
            bool twice = c.BurntAt > 0 && now - c.BurntAt <= BurnWindowDays * WorldTime.DayLength && c.Tier > CampTier.Small;
            c.BurntAt = twice ? 0 : now;
            if (twice) Shrink(ref c);
            return twice;
        }
    }

    public partial class RaidSystem
    {
        /// <summary>Os dias que passaram para um acampamento (o de frente e os de longe): gasto, obra, tamanho.</summary>
        void CampDays(ref OrcCamp camp, double now)
        {
            EntityManager em = EntityManager;
            if (!camp.Started) return;
            if (camp.DayAt <= 0) camp.DayAt = now + WorldTime.DayLength;
            for (int guard = 0; now >= camp.DayAt && guard < 30; guard++)
            {
                CampChange change = CampTiers.Day(ref camp, CampTiers.Allowed(em, camp), camp.DayAt);
                camp.DayAt += WorldTime.DayLength;
                if (change != CampChange.None) Tell(camp, change);
            }
            if (now >= camp.DayAt) camp.DayAt = now + WorldTime.DayLength;
        }

        void Tell(in OrcCamp camp, CampChange change)
        {
            if (camp.SeenAt <= 0) return; // ninguém viu esse acampamento
            string what = CampTiers.Name(camp.Tier).ToLowerInvariant();
            ColonyLog.Post(EntityManager, change switch
            {
                CampChange.Building => $"O acampamento do clã {ClanRules.Name(camp.Clan)} está em obras.",
                CampChange.Grew => camp.Tier == CampTier.Settled ? $"O acampamento do clã {ClanRules.Name(camp.Clan)} cresceu e ganhou uma paliçada." : $"O clã {ClanRules.Name(camp.Clan)} levantou uma {what}.",
                _ => $"O acampamento do clã {ClanRules.Name(camp.Clan)} encolheu.",
            }, change == CampChange.Shrank ? MessageKind.Goal : MessageKind.Danger, camp.Center);
        }

        /// <summary>As colunas da paliçada: um quadrado um bloco para dentro do raio, com uma abertura de três blocos do
        /// lado da vila e outra do lado oposto.</summary>
        public static List<int2> FenceRing(in OrcCamp camp, CampTier tier, int3 banner)
        {
            var ring = new List<int2>();
            if (tier == CampTier.Small) return ring;
            int r = CampTiers.Radius(tier) - 1;
            Frame(camp, banner, out float2 f, out _);
            bool alongX = math.abs(f.x) >= math.abs(f.y);
            for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) != r) continue;
                bool opening = alongX ? math.abs(x) == r && math.abs(z) <= CampTiers.OpeningHalf : math.abs(z) == r && math.abs(x) <= CampTiers.OpeningHalf;
                if (!opening) ring.Add(camp.Center.xz + new int2(x, z));
            }
            return ring;
        }

        /// <summary>A paliçada do tamanho de agora, em toras no mundo, posta uma vez quando o chão todo em volta está
        /// carregado. Crescendo, a de antes sai; encolhendo, a maior fica em ruína.</summary>
        void KeepFence(Entity home, ref OrcCamp camp, int3 banner, ref VoxelReader world)
        {
            if (camp.Fence == camp.Tier) return;
            foreach (int2 c in FenceRing(camp, camp.Tier > camp.Fence ? camp.Tier : camp.Fence, banner))
                if (!world.IsLoaded(new int3(c.x, camp.Center.y, c.y))) return;
            EntityManager em = EntityManager;
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
            bool grew = camp.Tier > camp.Fence;
            int post = 0;
            foreach (int2 c in FenceRing(camp, camp.Fence, banner))
            {
                bool falls = grew || post++ % 2 == 0;
                for (int y = camp.Center.y - 4; falls && y <= camp.Center.y + 4 + CampTiers.FenceHeight; y++)
                    if (world.Block(new int3(c.x, y, c.y)) == CampRules.Timber) edits.Add(new VoxelEditRequest { Voxel = new int3(c.x, y, c.y), Block = BlockIds.Air });
            }
            foreach (int2 c in FenceRing(camp, camp.Tier, banner))
            {
                if (!GroundAt(ref world, c, camp.Center.y, out int3 feet) || world.HasObject(feet)) continue;
                for (int y = 0; y < CampTiers.FenceHeight; y++)
                    if (!world.IsSolid(feet + new int3(0, y, 0))) edits.Add(new VoxelEditRequest { Voxel = feet + new int3(0, y, 0), Block = CampRules.Timber });
            }
            camp.Fence = camp.Tier;
            em.SetComponentData(home, camp);
        }

        /// <summary>O depósito queimado é refeito dias depois.</summary>
        void MendDepot(in OrcCamp camp, double now)
        {
            if (!Fame.On(EntityManager) || camp.BurntAt <= 0 || now - camp.BurntAt < CampTiers.DepotDays * WorldTime.DayLength) return;
            using var q = EntityManager.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                CampStructure s = EntityManager.GetComponentData<CampStructure>(e);
                if (s.CampId != camp.CampId || s.Kind != CampStructureKind.Depot || !s.Burnt) continue;
                s.Burnt = false;
                EntityManager.SetComponentData(e, s);
            }
        }
    }
}
