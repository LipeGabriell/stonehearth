using System;
using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um esquadrão (BASE-5, 3.16): nome e lutas ganhas juntos. Quem está nele fica em <see cref="SquadMember"/>.</summary>
    [InternalBufferCapacity(0)]
    public struct Squad : IBufferElementData
    {
        public int Id;
        public FixedString64Bytes Name;
        public int Wins;
    }

    /// <summary>Uma pessoa num esquadrão, e a parte dela no entrosamento (0 a 100).</summary>
    [InternalBufferCapacity(0)]
    public struct SquadMember : IBufferElementData
    {
        public int Squad, Villager;
        public float Bond;
        /// <summary>O dia da última luta.</summary>
        public int LastDay;
    }

    /// <summary>O papel que o jogador fixou para alguém.</summary>
    [InternalBufferCapacity(0)]
    public struct RolePick : IBufferElementData
    {
        public int Villager;
        public FightRole Role;
    }

    /// <summary>
    /// Os esquadrões da vila. O entrosamento é a média do de cada um: sobe a cada luta ganha juntos, quem entra
    /// começa baixo, quem sai leva o seu, e some devagar sem lutar. Melhora só a coordenação, nunca o dano.
    /// </summary>
    public static class Squads
    {
        public const int Fewest = 4, Most = 15, Usual = 10;
        /// <summary>O que uma luta ganha soma (encolhe perto de 100), e quanto a mais entre parentes e amigos.</summary>
        public const float BondPerWin = 9f, CloseTimes = 1.4f;
        /// <summary>Depois de tantos dias sem lutar, perde tanto por dia.</summary>
        public const int RustAfter = 24;
        public const float RustPerDay = 0.5f;

        static readonly string[] s_names = { "Lanças do Vale", "Escudos da Serra", "Guarda do Rio", "Machados do Norte", "Vigias da Mata", "Filhos da Fogueira", "Punhos de Ferro", "Corvos da Colina" };

        public static DynamicBuffer<Squad> All(EntityManager em) => Buffer<Squad>(em);
        public static DynamicBuffer<SquadMember> Members(EntityManager em) => Buffer<SquadMember>(em);
        public static DynamicBuffer<RolePick> Picks(EntityManager em) => Buffer<RolePick>(em);

        static DynamicBuffer<T> Buffer<T>(EntityManager em) where T : unmanaged, IBufferElementData
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<T>(colony) ? em.GetBuffer<T>(colony) : em.AddBuffer<T>(colony);
        }

        /// <summary>O esquadrão de alguém (0: nenhum) e a parte dele no entrosamento.</summary>
        public static int Of(EntityManager em, int villager, out float bond)
        {
            foreach (SquadMember m in Members(em)) if (m.Villager == villager) { bond = m.Bond; return m.Squad; }
            bond = 0f;
            return 0;
        }

        public static float Bond(EntityManager em, int squad)
        {
            float sum = 0f;
            int n = 0;
            foreach (SquadMember m in Members(em)) if (m.Squad == squad) { sum += m.Bond; n++; }
            return n > 0 ? sum / n : 0f;
        }

        public static int Count(EntityManager em, int squad)
        {
            int n = 0;
            foreach (SquadMember m in Members(em)) if (m.Squad == squad) n++;
            return n;
        }

        public static string BondName(float bond) => bond >= 75f ? "ótimo" : bond >= 50f ? "bom" : bond >= 25f ? "regular" : "baixo";

        /// <summary>Pode entrar num esquadrão: quem luta pelo ofício, a milícia marcada e o curandeiro.</summary>
        public static bool Eligible(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Villager>(v) || em.HasComponent<Child>(v)) return false;
            Villager who = em.GetComponentData<Villager>(v);
            return !who.IsTrader && !who.Retired && (Professions.Fights(who.Profession) || who.Profession == Profession.Healer || Militia.Of(em, v).Marked);
        }

        public static int Make(EntityManager em, IReadOnlyList<int> villagers, string name = null)
        {
            DynamicBuffer<Squad> all = All(em);
            int id = 1;
            foreach (Squad s in all) id = math.max(id, s.Id + 1);
            var made = new Squad { Id = id };
            made.Name.CopyFromTruncated(name ?? FreeName(all));
            all.Add(made);
            foreach (int v in villagers) Join(em, id, v);
            return id;
        }

        static string FreeName(DynamicBuffer<Squad> all)
        {
            foreach (string n in s_names)
            {
                bool used = false;
                foreach (Squad s in all) used |= s.Name.Equals(new FixedString64Bytes(n));
                if (!used) return n;
            }
            return $"Esquadrão {all.Length + 1}";
        }

        /// <summary>Entra (saindo do que estava). O entrosamento começa baixo.</summary>
        public static bool Join(EntityManager em, int squad, int villager)
        {
            if (Of(em, villager, out _) == squad) return true;
            if (Count(em, squad) >= Most) return false;
            Leave(em, villager);
            Members(em).Add(new SquadMember { Squad = squad, Villager = villager, Bond = 10f });
            return true;
        }

        public static void Leave(EntityManager em, int villager)
        {
            DynamicBuffer<SquadMember> all = Members(em);
            for (int i = all.Length - 1; i >= 0; i--) if (all[i].Villager == villager) all.RemoveAt(i);
        }

        public static void Disband(EntityManager em, int squad)
        {
            DynamicBuffer<SquadMember> members = Members(em);
            for (int i = members.Length - 1; i >= 0; i--) if (members[i].Squad == squad) members.RemoveAt(i);
            DynamicBuffer<Squad> all = All(em);
            for (int i = all.Length - 1; i >= 0; i--) if (all[i].Id == squad) all.RemoveAt(i);
        }

        public static void SetBond(EntityManager em, int squad, float bond)
        {
            DynamicBuffer<SquadMember> all = Members(em);
            for (int i = 0; i < all.Length; i++) if (all[i].Squad == squad) { SquadMember m = all[i]; m.Bond = math.clamp(bond, 0f, 100f); all[i] = m; }
        }

        /// <summary>
        /// Os esquadrões que o jogo sugere, com os papéis equilibrados: quem ainda não tem um é repartido em grupos
        /// de uns dez, os mais resistentes, os que atiram e os curandeiros divididos entre eles. Quantos fez.
        /// </summary>
        public static int Suggest(EntityManager em)
        {
            var free = new List<(int id, int kind, float worth)>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (!Eligible(em, v)) continue;
                    Villager who = em.GetComponentData<Villager>(v);
                    if (Of(em, who.Id, out _) != 0) continue;
                    FighterStats s = CombatVillagers.StatsOf(em, v);
                    int kind = who.Profession == Profession.Healer ? 3 : who.Profession == Profession.Archer || s.Reach >= 5f ? 2 : 1;
                    free.Add((who.Id, kind, s.Health * (1f + s.Defense)));
                }
            int groups = free.Count < Fewest ? 0 : math.max(1, (int)math.round(free.Count / (float)Usual));
            if (groups == 0) return 0;
            free.Sort((a, b) => a.kind != b.kind ? a.kind.CompareTo(b.kind) : a.worth != b.worth ? b.worth.CompareTo(a.worth) : a.id.CompareTo(b.id));
            var lists = new List<int>[groups];
            for (int i = 0; i < groups; i++) lists[i] = new List<int>();
            for (int i = 0; i < free.Count; i++) if (lists[i % groups].Count < Most) lists[i % groups].Add(free[i].id);
            foreach (List<int> l in lists) Make(em, l);
            return groups;
        }

        public static FightRole Picked(EntityManager em, int villager)
        {
            foreach (RolePick p in Picks(em)) if (p.Villager == villager) return p.Role;
            return FightRole.None;
        }

        /// <summary>Fixa o papel de alguém (None: o jogo escolhe).</summary>
        public static void Pick(EntityManager em, int villager, FightRole role)
        {
            DynamicBuffer<RolePick> all = Picks(em);
            for (int i = all.Length - 1; i >= 0; i--) if (all[i].Villager == villager) all.RemoveAt(i);
            if (role != FightRole.None) all.Add(new RolePick { Villager = villager, Role = role });
        }

        public static string RoleName(FightRole r) => r switch
        {
            FightRole.Front => "Linha de frente", FightRole.Attack => "Ataque", FightRole.Ranged => "À distância", FightRole.Support => "Apoio", _ => "Automático",
        };

        /// <summary>A luta acabou bem para quem estava nela: o entrosamento sobe.</summary>
        public static void Won(EntityManager em, int squad, HashSet<int> there, int day)
        {
            if (squad == 0 || there.Count < 2) return;
            DynamicBuffer<SquadMember> members = Members(em);
            for (int i = 0; i < members.Length; i++)
            {
                SquadMember m = members[i];
                if (m.Squad != squad || !there.Contains(m.Villager)) continue;
                m.Bond = math.min(100f, m.Bond + BondPerWin * (1f - 0.7f * m.Bond / 100f) * (Close(em, m.Villager, there) ? CloseTimes : 1f));
                m.LastDay = day;
                members = Members(em);
                members[i] = m;
            }
            DynamicBuffer<Squad> all = All(em);
            for (int i = 0; i < all.Length; i++) if (all[i].Id == squad) { Squad s = all[i]; s.Wins++; all[i] = s; }
        }

        /// <summary>Tem o par ou um amigo na mesma luta.</summary>
        static bool Close(EntityManager em, int villager, HashSet<int> there)
        {
            Entity v = ColonyLog.Find(em, villager);
            if (v == Entity.Null) return false;
            foreach (int friend in Bonds.Friends(em, v)) if (there.Contains(friend)) return true;
            return false;
        }

        /// <summary>Uma vez por dia: quem morreu ou foi embora sai; e o entrosamento some devagar sem lutas.</summary>
        public static void Day(EntityManager em, int day, HashSet<int> alive)
        {
            DynamicBuffer<SquadMember> all = Members(em);
            for (int i = all.Length - 1; i >= 0; i--)
            {
                SquadMember m = all[i];
                if (!alive.Contains(m.Villager)) { all.RemoveAt(i); continue; }
                if (day - m.LastDay <= RustAfter || m.Bond <= 10f) continue;
                m.Bond = math.max(10f, m.Bond - RustPerDay);
                all[i] = m;
            }
        }
    }

    /// <summary>Os esquadrões no save.</summary>
    [Serializable]
    public class SquadSave
    {
        [Serializable] public class SquadDto { public int id, wins; public string name; }
        [Serializable] public class MemberDto { public int squad, villager, last; public float bond; }
        [Serializable] public class PickDto { public int villager, role; }
        public List<SquadDto> squads = new List<SquadDto>();
        public List<MemberDto> members = new List<MemberDto>();
        public List<PickDto> picks = new List<PickDto>();

        public static SquadSave Capture(EntityManager em)
        {
            var save = new SquadSave();
            foreach (Squad s in Squads.All(em)) save.squads.Add(new SquadDto { id = s.Id, wins = s.Wins, name = s.Name.ToString() });
            foreach (SquadMember m in Squads.Members(em)) save.members.Add(new MemberDto { squad = m.Squad, villager = m.Villager, bond = m.Bond, last = m.LastDay });
            foreach (RolePick p in Squads.Picks(em)) save.picks.Add(new PickDto { villager = p.Villager, role = (int)p.Role });
            return save;
        }

        public static void Restore(EntityManager em, SquadSave save)
        {
            Squads.All(em).Clear();
            Squads.Members(em).Clear();
            Squads.Picks(em).Clear();
            if (save == null) return;
            foreach (SquadDto s in save.squads) { var q = new Squad { Id = s.id, Wins = s.wins }; q.Name.CopyFromTruncated(s.name); Squads.All(em).Add(q); }
            foreach (MemberDto m in save.members) Squads.Members(em).Add(new SquadMember { Squad = m.squad, Villager = m.villager, Bond = m.bond, LastDay = m.last });
            foreach (PickDto p in save.picks) Squads.Picks(em).Add(new RolePick { Villager = p.villager, Role = (FightRole)p.role });
        }
    }
}
