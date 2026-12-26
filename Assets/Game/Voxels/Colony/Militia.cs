using System;
using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>H2-6: a arma de milícia na mão (nenhuma, lança ou funda).</summary>
    public enum MilitiaWeapon : byte { None, Spear, Sling }

    /// <summary>H2-6: em que pé está o miliciano: em casa, indo pegar a arma, armado no posto, ou
    /// devolvendo a arma depois da dispensa.</summary>
    public enum MilitiaDuty : byte { None, Arming, Ready, Returning }

    /// <summary>
    /// H2-6: a marca de milícia de um morador e o que ele faz com ela. Todo morador nasce com o
    /// componente (ColonySetup.SpawnVillager); só conta quem está marcado e pode servir
    /// (<see cref="Militia.CanServe"/>).
    /// </summary>
    public struct Militiaman : IComponentData
    {
        public bool Marked;
        public MilitiaWeapon Weapon;
        public MilitiaDuty Duty;
        /// <summary>Segundos de luta ainda não contados como experiência de Guarda.</summary>
        public float Practice;
    }

    /// <summary>H2-6: a milícia convocada num assentamento (na colônia, a da vila; num posto, a dele).</summary>
    public struct MilitiaCall : IComponentData
    {
        public double Since;
        /// <summary>Algum miliciano dali bateu num inimigo enquanto convocado.</summary>
        public bool Fought;
        /// <summary>Um morador dali morreu ou foi levado enquanto convocada.</summary>
        public bool Lost;
        /// <summary>Quando a "Vigília longa" foi renovada pela última vez.</summary>
        public double VigilAt;
    }

    /// <summary>H2-6: as armas de milícia guardadas num suporte.</summary>
    public struct WeaponRack : IComponentData
    {
        public byte Spears, Slings;
        public int Count => Spears + Slings;
    }

    /// <summary>Os números da milícia (H2-6).</summary>
    public static class MilitiaRules
    {
        /// <summary>Morador novo com esta Coragem ou mais já chega marcado.</summary>
        public const int CourageMark = 50;
        /// <summary>A lança: 1 tora, 6 s na bancada do carpinteiro.</summary>
        public const int SpearLogs = 1;
        public const float SpearSeconds = 6f;
        /// <summary>O suporte: 2 toras (o tempo segue o das outras peças do carpinteiro).</summary>
        public const int RackLogs = 2;
        public const float RackSeconds = 14f;
        public const int RackSlots = 4;
        /// <summary>Lança: corpo a corpo, alcance 2,2, ataque 1,5. Funda: à distância, alcance 5, ataque 1.</summary>
        public const float SpearReach = 2.2f, SpearAttack = 1.5f;
        public const float SlingReach = 5f, SlingAttack = 1f;
        /// <summary>Pegar e devolver a arma no suporte.</summary>
        public const float PickUpSeconds = 2f, ReturnSeconds = 2f;
        /// <summary>Cada nível de Guarda guardado soma ao ataque, até três níveis.</summary>
        public const float AttackPerLevel = 0.25f;
        public const int MostLevels = 4; // Ofícios (22/12): o Mestre ganha o quarto degrau
        /// <summary>Experiência de Guarda por segundo batendo num inimigo.</summary>
        public const float PracticePerSecond = 1f;
        /// <summary>Horas convocada até a "Vigília longa" (renovada a cada hora).</summary>
        public const float VigilHours = 4f;
        public const sbyte LongVigilMood = -8;
        /// <summary>Duração da "Vigília longa": um pouco mais que a hora até a renovação.</summary>
        public const float LongVigilDays = 1.5f / 24f;
        public const sbyte DefendedMood = 10;
        public const float DefendedDays = 2f;
        /// <summary>Convocado, só come ou dorme na emergência: comida ou energia no fim.</summary>
        public const float EmergencyFood = 0f, EmergencyEnergy = 0f;
    }

    /// <summary>A milícia (H2-6): quem é, as armas, convocar e dispensar por assentamento.</summary>
    public static class Militia
    {
        public static Item ItemOf(MilitiaWeapon w) => w == MilitiaWeapon.Sling ? Item.Sling : Item.MilitiaSpear;

        public static bool IsWeapon(Item item) => item == Item.Sling || item == Item.MilitiaSpear;

        public static MilitiaWeapon WeaponOf(Item item) =>
            item == Item.Sling ? MilitiaWeapon.Sling : item == Item.MilitiaSpear ? MilitiaWeapon.Spear : MilitiaWeapon.None;

        public static Militiaman Of(EntityManager em, Entity v) =>
            em.HasComponent<Militiaman>(v) ? em.GetComponentData<Militiaman>(v) : default;

        static void Set(EntityManager em, Entity v, Militiaman m)
        {
            if (em.HasComponent<Militiaman>(v)) em.SetComponentData(v, m);
            else em.AddComponentData(v, m);
        }

        /// <summary>Por que não pode ser marcado (null: pode): adulto, sem ofício de combate, fora de
        /// equipe de máquina de cerco, e não curandeiro.</summary>
        public static string CannotServe(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Villager>(v)) return "não é morador";
            Villager who = em.GetComponentData<Villager>(v);
            if (who.IsTrader) return "é de passagem";
            if (em.HasComponent<Child>(v)) return "é criança";
            if (Professions.Fights(who.Profession)) return "já luta pelo ofício";
            if (who.Profession == Profession.Healer) return "o curandeiro cuida dos feridos";
            if (who.Profession == Profession.Druid) return "o Druida luta nas formas"; // H4-5
            if (SiegeEngines.EngineOf(em, who.Id, out _) != Entity.Null) return "está na equipe de uma máquina";
            return null;
        }

        public static bool CanServe(EntityManager em, Entity v) => CannotServe(em, v) == null;

        /// <summary>Marcado e em condição de servir.</summary>
        public static bool Member(EntityManager em, Entity v) => Of(em, v).Marked && CanServe(em, v);

        /// <summary>Armado e convocado: luta pelas regras de lutador.</summary>
        public static bool Fights(EntityManager em, Entity v)
        {
            Militiaman m = Of(em, v);
            return m.Duty == MilitiaDuty.Ready && m.Weapon != MilitiaWeapon.None;
        }

        /// <summary>Convocado (indo pegar a arma ou armado): larga o resto.</summary>
        public static bool Mustered(EntityManager em, Entity v)
        {
            MilitiaDuty d = Of(em, v).Duty;
            return d == MilitiaDuty.Arming || d == MilitiaDuty.Ready;
        }

        /// <summary>Marca ou desmarca. Desmarcado com a milícia convocada: devolve a arma como numa dispensa.</summary>
        public static bool Mark(EntityManager em, Entity v, bool on, out string why)
        {
            why = on ? CannotServe(em, v) : null;
            if (why != null) return false;
            Militiaman m = Of(em, v);
            m.Marked = on;
            if (!on) m.Duty = m.Weapon != MilitiaWeapon.None ? MilitiaDuty.Returning : MilitiaDuty.None;
            Set(em, v, m);
            return true;
        }

        /// <summary>Morador novo (ou criança que cresceu) com Coragem alta: já marcado.</summary>
        public static void OnArrived(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Villager>(v)) return;
            Villager who = em.GetComponentData<Villager>(v);
            Militiaman m = Of(em, v);
            m.Marked = !who.IsTrader && who.Stats.Courage >= MilitiaRules.CourageMark;
            Set(em, v, m);
        }

        public static void OnGrownUp(EntityManager em, Entity v)
        {
            if (em.GetComponentData<Villager>(v).Stats.Courage < MilitiaRules.CourageMark || !CanServe(em, v)) return;
            Militiaman m = Of(em, v);
            m.Marked = true;
            Set(em, v, m);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} cresceu com coragem de sobra e entrou na milícia.", MessageKind.Villager, null, v);
        }

        /// <summary>Entre lança e funda: a funda para quem tem Curiosidade maior que Músculo.</summary>
        public static MilitiaWeapon Prefers(in Villager who) =>
            who.Stats.Curiosity > who.Stats.Muscle ? MilitiaWeapon.Sling : MilitiaWeapon.Spear;

        // ------------------------------------------------------------------ luta

        public static float Reach(MilitiaWeapon w) => w == MilitiaWeapon.Sling ? MilitiaRules.SlingReach : MilitiaRules.SpearReach;
        public static bool Ranged(MilitiaWeapon w) => w == MilitiaWeapon.Sling;

        /// <summary>Degraus de Guarda (0 a 4) para o bônus, pelos cinco níveis (TradeLevels).</summary>
        public static int Rank(int experience) => math.min(MilitiaRules.MostLevels, TradeLevels.Militia(experience));

        public static int GuardExperience(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            if (who.Profession == Profession.Guard) return who.Experience;
            return em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v).Get(Profession.Guard) : 0;
        }

        public static float Attack(EntityManager em, Entity v)
        {
            MilitiaWeapon w = Of(em, v).Weapon;
            float basic = w == MilitiaWeapon.Sling ? MilitiaRules.SlingAttack : w == MilitiaWeapon.Spear ? MilitiaRules.SpearAttack : 0f;
            float decree = Governance.DecreeOn(em, Decree.Recruitment) && Mustered(em, v) ? GovernmentRules.RecruitAttack : 0f; // H3-3: Recrutamento
            return basic + MilitiaRules.AttackPerLevel * Rank(GuardExperience(em, v)) + decree;
        }

        /// <summary>Lutou: os segundos viram experiência de Guarda guardada; a convocação do assentamento "houve luta".</summary>
        public static void Practise(EntityManager em, Entity v, float seconds, Entity settlement)
        {
            Militiaman m = Of(em, v);
            m.Practice += seconds * MilitiaRules.PracticePerSecond;
            int whole = (int)m.Practice;
            if (whole > 0 && em.HasComponent<TradeExperience>(v))
            {
                m.Practice -= whole;
                TradeExperience kept = em.GetComponentData<TradeExperience>(v);
                kept.Set(Profession.Guard, kept.Get(Profession.Guard) + whole);
                em.SetComponentData(v, kept);
            }
            Set(em, v, m);
            if (settlement != Entity.Null && em.Exists(settlement) && em.HasComponent<MilitiaCall>(settlement))
            {
                MilitiaCall call = em.GetComponentData<MilitiaCall>(settlement);
                if (!call.Fought) { call.Fought = true; em.SetComponentData(settlement, call); }
            }
        }

        /// <summary>Caiu: a arma fica no chão onde ele estava.</summary>
        public static void Drop(EntityManager em, Entity v, int3 at)
        {
            if (!em.HasComponent<Militiaman>(v)) return;
            Militiaman m = em.GetComponentData<Militiaman>(v);
            Item weapon = ItemOf(m.Weapon);
            bool had = m.Weapon != MilitiaWeapon.None;
            if (had) StockpileOps.Drop(em, weapon, 1, at);
            m.Weapon = MilitiaWeapon.None;
            m.Duty = MilitiaDuty.None;
            em.SetComponentData(v, m);
            if (had) Pieces.Unequip(em, v, weapon); // Ofícios: a peça fica com a arma no chão
        }

        /// <summary>Morreu ou foi levado: a convocação do assentamento dele perde o "Defendeu a vila".</summary>
        public static void OnLost(EntityManager em, Entity v)
        {
            Entity home = Settlements.HomeOf(em, v);
            if (home == Entity.Null || !em.Exists(home) || !em.HasComponent<MilitiaCall>(home)) return;
            MilitiaCall call = em.GetComponentData<MilitiaCall>(home);
            call.Lost = true;
            em.SetComponentData(home, call);
        }

        // ------------------------------------------------------------------ suportes

        public static WeaponRack RackOf(EntityManager em, Entity part) =>
            em.HasComponent<WeaponRack>(part) ? em.GetComponentData<WeaponRack>(part) : default;

        public static void SetRack(EntityManager em, Entity part, WeaponRack rack)
        {
            if (em.HasComponent<WeaponRack>(part)) em.SetComponentData(part, rack);
            else em.AddComponentData(part, rack);
        }

        /// <summary>Põe uma arma no suporte (false sem vaga).</summary>
        public static bool Put(EntityManager em, Entity part, MilitiaWeapon w)
        {
            WeaponRack r = RackOf(em, part);
            if (r.Count >= MilitiaRules.RackSlots || w == MilitiaWeapon.None) return false;
            if (w == MilitiaWeapon.Sling) r.Slings++; else r.Spears++;
            SetRack(em, part, r);
            return true;
        }

        /// <summary>Tira uma arma do suporte: a preferida, senão a outra (None se vazio).</summary>
        public static MilitiaWeapon Take(EntityManager em, Entity part, MilitiaWeapon prefer)
        {
            WeaponRack r = RackOf(em, part);
            MilitiaWeapon got = prefer == MilitiaWeapon.Sling ? (r.Slings > 0 ? MilitiaWeapon.Sling : r.Spears > 0 ? MilitiaWeapon.Spear : MilitiaWeapon.None)
                : (r.Spears > 0 ? MilitiaWeapon.Spear : r.Slings > 0 ? MilitiaWeapon.Sling : MilitiaWeapon.None);
            if (got == MilitiaWeapon.Sling) r.Slings--;
            else if (got == MilitiaWeapon.Spear) r.Spears--;
            SetRack(em, part, r);
            return got;
        }

        /// <summary>Os suportes montados de um assentamento.</summary>
        public static List<Entity> Racks(EntityManager em, Entity settlement)
        {
            var list = new List<Entity>();
            var map = new SettlementMap();
            map.Refresh(em);
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.WeaponRack || !MechanicsSystem.IsBuilt(em, e)) continue;
                if (!map.Single && map.Of(p.Anchor) != settlement) continue;
                list.Add(e);
            }
            return list;
        }

        /// <summary>Armas soltas no chão de um assentamento (de suporte quebrado, de quem caiu).</summary>
        public static int OnGround(EntityManager em, Entity settlement, out int spears, out int slings)
        {
            spears = slings = 0;
            var map = new SettlementMap();
            map.Refresh(em);
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            using var items = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
            foreach (GroundItem g in items)
            {
                if (g.Count <= 0 || !IsWeapon(g.Item)) continue;
                if (!map.Single && map.Of(g.Cell) != settlement) continue;
                if (g.Item == Item.Sling) slings += g.Count; else spears += g.Count;
            }
            return spears + slings;
        }

        /// <summary>O suporte quebrado pelos orcs: as armas caem no chão.</summary>
        public static void Spill(EntityManager em, Entity part)
        {
            WeaponRack r = RackOf(em, part);
            if (r.Count == 0) return;
            int3 at = em.GetComponentData<MechanicalPart>(part).Anchor;
            if (r.Spears > 0) StockpileOps.Drop(em, Item.MilitiaSpear, r.Spears, at);
            if (r.Slings > 0) StockpileOps.Drop(em, Item.Sling, r.Slings, at);
            SetRack(em, part, default);
        }

        // ------------------------------------------------------------------ convocar e dispensar

        /// <summary>Quem atende a uma convocação: marcado, morando ali, de pé e na vila (não em viagem nem em expedição).</summary>
        public static bool Answers(EntityManager em, Entity v, Entity settlement)
        {
            if (!Member(em, v)) return false;
            if (em.HasComponent<Travelling>(v) || em.HasComponent<OnJourney>(v) || em.HasComponent<Away>(v)
                || em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v)) return false;
            return Settlements.HomeOf(em, v) == settlement;
        }

        /// <summary>O que o painel mostra de um assentamento.</summary>
        public struct Tally
        {
            public int Marked, Armed, Arming, Unarmed, Spears, Slings;
            public bool Called;
            public double Since;
        }

        public static Tally Count(EntityManager em, Entity settlement)
        {
            var t = new Tally();
            if (em.Exists(settlement) && em.HasComponent<MilitiaCall>(settlement))
            {
                t.Called = true;
                t.Since = em.GetComponentData<MilitiaCall>(settlement).Since;
            }
            foreach (Entity rack in Racks(em, settlement))
            {
                WeaponRack r = RackOf(em, rack);
                t.Spears += r.Spears;
                t.Slings += r.Slings;
            }
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (!Member(em, v)) continue;
                Entity home = Settlements.HomeOf(em, v);
                if (home != settlement && !(home == Entity.Null && settlement == Settlements.Village(em))) continue;
                t.Marked++;
                Militiaman m = Of(em, v);
                if (m.Duty == MilitiaDuty.Ready && m.Weapon != MilitiaWeapon.None) t.Armed++;
                else if (m.Duty == MilitiaDuty.Arming) t.Arming++;
                else if (t.Called) t.Unarmed++;
            }
            return t;
        }

        /// <summary>Por que não dá para convocar (null: dá).</summary>
        public static string CannotCall(EntityManager em, Entity settlement)
        {
            if (em.HasComponent<MilitiaCall>(settlement)) return "já convocada";
            int marked = 0;
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) if (Answers(em, v, settlement)) marked++;
            if (marked == 0) return "ninguém marcado na milícia";
            int weapons = 0;
            foreach (Entity rack in Racks(em, settlement)) weapons += RackOf(em, rack).Count;
            weapons += OnGround(em, settlement, out _, out _);
            if (weapons == 0) return "nenhuma arma no suporte";
            return null;
        }

        /// <summary>
        /// Convoca a milícia de um assentamento: cada marcado que mora ali larga o que faz (acorda,
        /// se dormia) e vai pegar arma, até acabarem as armas; os outros ficam como civis ("sem arma").
        /// </summary>
        public static bool Call(EntityManager em, Entity settlement, out string why)
        {
            why = CannotCall(em, settlement);
            if (why != null) return false;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            int weapons = OnGround(em, settlement, out _, out _);
            foreach (Entity rack in Racks(em, settlement)) weapons += RackOf(em, rack).Count;
            var answering = new List<(int id, Entity v)>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                    if (Answers(em, v, settlement)) answering.Add((em.GetComponentData<Villager>(v).Id, v));
            answering.Sort((a, b) => a.id.CompareTo(b.id));
            VillagerSystem sim = em.World.GetExistingSystemManaged<VillagerSystem>();
            int armed = 0;
            foreach ((int _, Entity v) in answering)
            {
                Militiaman m = Of(em, v);
                if (m.Weapon != MilitiaWeapon.None) { m.Duty = MilitiaDuty.Ready; Set(em, v, m); armed++; continue; }
                if (weapons <= 0) continue;
                weapons--;
                m.Duty = MilitiaDuty.Arming;
                Set(em, v, m);
                armed++;
                sim?.Muster(v);
            }
            em.AddComponentData(settlement, new MilitiaCall { Since = now, VigilAt = now });
            int left = answering.Count - armed;
            ColonyLog.Post(em, $"Milícia convocada em {Settlements.Name(em, settlement)}: {armed} vão se armar" + (left > 0 ? $", {left} sem arma." : "."),
                MessageKind.Danger, Defense.RallyPoint(em, settlement));
            return true;
        }

        /// <summary>
        /// Dispensa: cada um devolve a arma num suporte com vaga (sem vaga, larga no chão) e volta ao
        /// trabalho. Se houve luta e ninguém dali morreu ou foi levado: "Defendeu a vila".
        /// </summary>
        public static bool Dismiss(EntityManager em, Entity settlement)
        {
            if (!em.HasComponent<MilitiaCall>(settlement)) return false;
            MilitiaCall call = em.GetComponentData<MilitiaCall>(settlement);
            em.RemoveComponent<MilitiaCall>(settlement);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            bool proud = call.Fought && !call.Lost;
            VillagerSystem sim = em.World.GetExistingSystemManaged<VillagerSystem>();
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (!em.HasComponent<Militiaman>(v)) continue;
                Entity home = Settlements.HomeOf(em, v);
                if (home != settlement) continue;
                Militiaman m = em.GetComponentData<Militiaman>(v);
                if (m.Duty == MilitiaDuty.None || m.Duty == MilitiaDuty.Returning) continue;
                m.Duty = m.Weapon != MilitiaWeapon.None ? MilitiaDuty.Returning : MilitiaDuty.None;
                em.SetComponentData(v, m);
                if (Patrols.MilitiaOnPatrol(em, v)) Patrols.Assign(em, v, 0, false); // EXTRA-2: dispensado, sai da ronda
                sim?.Muster(v);
                if (proud) Thoughts.Add(em, v, ThoughtKind.DefendedTheVillage, now);
            }
            ColonyLog.Post(em, $"Milícia de {Settlements.Name(em, settlement)} dispensada: devolvem as armas e voltam ao trabalho.", MessageKind.Villager);
            return true;
        }

        /// <summary>A "Vigília longa": depois de 4 horas convocada, renovada a cada hora em quem está nela.</summary>
        public static void Vigil(EntityManager em, double now)
        {
            using var q = em.CreateEntityQuery(typeof(MilitiaCall));
            using var calls = q.ToEntityArray(Allocator.Temp);
            if (calls.Length == 0) return;
            double hour = WorldTime.DayLength / 24.0;
            // H3-3: o decreto Recrutamento tira a Vigília longa; o caminho Bastião a atrasa para 8 horas.
            if (Governance.DecreeOn(em, Decree.Recruitment)) return;
            float vigil = TownPaths.VigilHours(em);
            foreach (Entity s in calls)
            {
                MilitiaCall call = em.GetComponentData<MilitiaCall>(s);
                if (now - call.Since < vigil * hour || (call.VigilAt > call.Since && now - call.VigilAt < hour)) continue;
                call.VigilAt = now;
                em.SetComponentData(s, call);
                using var vq = em.CreateEntityQuery(typeof(Villager), typeof(Militiaman));
                using var all = vq.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all)
                    if (Mustered(em, v) && Settlements.HomeOf(em, v) == s) Thoughts.Add(em, v, ThoughtKind.LongVigil, now);
            }
        }

        /// <summary>Horas de convocação (0 sem convocação).</summary>
        public static float HoursCalled(EntityManager em, Entity settlement)
        {
            if (!em.Exists(settlement) || !em.HasComponent<MilitiaCall>(settlement)) return 0f;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            return (float)((now - em.GetComponentData<MilitiaCall>(settlement).Since) / (WorldTime.DayLength / 24.0));
        }
    }

    /// <summary>O que a H2-6 salva (milícia, suportes, montagem das máquinas, expedições).</summary>
    [Serializable]
    public class H26Save
    {
        [Serializable] public class ManDto { public int id, weapon, duty; public bool marked; public float practice; }
        [Serializable] public class CallDto { public int settlement; public double since, vigilAt; public bool fought, lost; }
        [Serializable] public class RackDto { public GameSave.V3 anchor; public int spears, slings; }
        [Serializable] public class EngineDto { public GameSave.V3 anchor; public float progress, dismantle; public int master; public bool dismantling; }

        public List<ManDto> men = new List<ManDto>();
        public List<CallDto> calls = new List<CallDto>();
        public List<RackDto> racks = new List<RackDto>();
        public List<EngineDto> engines = new List<EngineDto>();
        public List<Journeys.PartySave> parties = new List<Journeys.PartySave>();
        public List<int> companions = new List<int>();

        public static H26Save Capture(EntityManager em)
        {
            var save = new H26Save();
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(Militiaman)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Militiaman m = em.GetComponentData<Militiaman>(v);
                    save.men.Add(new ManDto { id = em.GetComponentData<Villager>(v).Id, marked = m.Marked, weapon = (int)m.Weapon, duty = (int)m.Duty, practice = m.Practice });
                    if (em.HasComponent<ExpeditionCompanion>(v)) save.companions.Add(em.GetComponentData<Villager>(v).Id);
                }
            List<Entity> order = Settlements.Ordered(em);
            for (int i = 0; i < order.Count; i++)
                if (em.HasComponent<MilitiaCall>(order[i]))
                {
                    MilitiaCall c = em.GetComponentData<MilitiaCall>(order[i]);
                    save.calls.Add(new CallDto { settlement = i, since = c.Since, vigilAt = c.VigilAt, fought = c.Fought, lost = c.Lost });
                }
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in parts)
                {
                    int3 anchor = em.GetComponentData<MechanicalPart>(e).Anchor;
                    if (em.HasComponent<WeaponRack>(e))
                    {
                        WeaponRack r = em.GetComponentData<WeaponRack>(e);
                        save.racks.Add(new RackDto { anchor = new GameSave.V3(anchor), spears = r.Spears, slings = r.Slings });
                    }
                    if (em.HasComponent<EngineBuild>(e))
                    {
                        EngineBuild b = em.GetComponentData<EngineBuild>(e);
                        save.engines.Add(new EngineDto { anchor = new GameSave.V3(anchor), progress = b.Progress, master = b.MasterLevel, dismantling = b.Dismantling, dismantle = b.DismantleProgress });
                    }
                }
            save.parties = Journeys.Capture(em);
            return save;
        }

        public static void Restore(EntityManager em, H26Save save)
        {
            if (save == null) return;
            foreach (ManDto d in save.men)
            {
                Entity v = ColonyLog.Find(em, d.id);
                if (v == Entity.Null) continue;
                var m = new Militiaman { Marked = d.marked, Weapon = (MilitiaWeapon)d.weapon, Duty = (MilitiaDuty)d.duty, Practice = d.practice };
                if (em.HasComponent<Militiaman>(v)) em.SetComponentData(v, m);
                else em.AddComponentData(v, m);
            }
            foreach (int id in save.companions)
            {
                Entity v = ColonyLog.Find(em, id);
                if (v != Entity.Null && !em.HasComponent<ExpeditionCompanion>(v)) em.AddComponent<ExpeditionCompanion>(v);
            }
            List<Entity> order = Settlements.Ordered(em);
            foreach (CallDto c in save.calls)
            {
                if (c.settlement < 0 || c.settlement >= order.Count) continue;
                var call = new MilitiaCall { Since = c.since, VigilAt = c.vigilAt, Fought = c.fought, Lost = c.lost };
                if (em.HasComponent<MilitiaCall>(order[c.settlement])) em.SetComponentData(order[c.settlement], call);
                else em.AddComponentData(order[c.settlement], call);
            }
            foreach (RackDto r in save.racks)
            {
                Entity part = MechanicsApi.PartAt(em, r.anchor.I);
                if (part != Entity.Null) Militia.SetRack(em, part, new WeaponRack { Spears = (byte)r.spears, Slings = (byte)r.slings });
            }
            foreach (EngineDto d in save.engines)
            {
                Entity part = MechanicsApi.PartAt(em, d.anchor.I);
                if (part == Entity.Null) continue;
                var b = new EngineBuild { Progress = d.progress, MasterLevel = (byte)d.master, Dismantling = d.dismantling, DismantleProgress = d.dismantle };
                if (em.HasComponent<EngineBuild>(part)) em.SetComponentData(part, b);
                else em.AddComponentData(part, b);
            }
            Journeys.Restore(em, save.parties);
        }
    }
}
