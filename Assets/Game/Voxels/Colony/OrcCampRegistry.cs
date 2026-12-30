using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O número do próximo acampamento (na colônia): cresce sempre e vai no save.</summary>
    public struct CampCounter : IComponentData
    {
        public int Next;
    }

    /// <summary>
    /// Os acampamentos do mundo (EXTRA-11, lote 1). Cada um é uma entidade com OrcCamp, o saque
    /// (CampLoot) e o que já notou (CampNotice). Estrutura, orc, cativo, patrulha, bando, estandarte e
    /// ataque guardam o número dele (CampId). Zero, em qualquer pergunta, é o acampamento de frente: o
    /// orc posto à mão (bancada, testes) é dele.
    /// </summary>
    public static partial class OrcCamps
    {
        /// <summary>Todos, por número crescente: os de pé e, com cleared, os destruídos que ainda vão voltar.</summary>
        public static List<Entity> All(EntityManager em, bool cleared = false)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<OrcCamp>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (cleared || !em.GetComponentData<OrcCamp>(e).Cleared) list.Add(e);
            if (list.Count > 1) list.Sort((a, b) => em.GetComponentData<OrcCamp>(a).CampId.CompareTo(em.GetComponentData<OrcCamp>(b).CampId));
            return list;
        }

        /// <summary>A entidade do acampamento de frente, destruído ou não (Null: nunca houve um).</summary>
        public static Entity FrontEntity(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<OrcCamp>());
            if (q.IsEmpty) return Entity.Null;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<OrcCamp>(e).Front) return e;
            return Entity.Null;
        }

        /// <summary>Os números do acampamento de frente (em branco sem um).</summary>
        public static OrcCamp FrontCamp(EntityManager em)
        {
            Entity e = FrontEntity(em);
            return e == Entity.Null ? default : em.GetComponentData<OrcCamp>(e);
        }

        /// <summary>O acampamento de frente, de pé. Quem quer outro pergunta por número (Of).</summary>
        public static bool Has(EntityManager em, out Entity entity, out OrcCamp camp)
        {
            camp = default;
            entity = FrontEntity(em);
            if (entity == Entity.Null) return false;
            camp = em.GetComponentData<OrcCamp>(entity);
            return !camp.Cleared;
        }

        /// <summary>O acampamento deste número, de pé (0: o de frente).</summary>
        public static bool Of(EntityManager em, int id, out Entity entity, out OrcCamp camp)
        {
            if (id == 0) return Has(em, out entity, out camp);
            entity = Entity.Null;
            camp = default;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<OrcCamp>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                OrcCamp c = em.GetComponentData<OrcCamp>(e);
                if (c.CampId != id) continue;
                entity = e;
                camp = c;
                return !c.Cleared;
            }
            return false;
        }

        public static bool Stands(EntityManager em, int id) => Of(em, id, out _, out _);

        /// <summary>O clã tem algum acampamento de pé?</summary>
        public static bool Stands(EntityManager em, ClanId clan)
        {
            foreach (Entity e in All(em)) if (em.GetComponentData<OrcCamp>(e).Clan == clan) return true;
            return false;
        }

        /// <summary>O número de verdade de quem guarda zero (posto à mão).</summary>
        public static int IdOf(EntityManager em, int id) => id != 0 ? id : FrontCamp(em).CampId;

        /// <summary>São do mesmo acampamento (zero é o de frente)?</summary>
        public static bool Same(EntityManager em, int a, int b) => a == b || ((a == 0 || b == 0) && IdOf(em, a) == IdOf(em, b));

        /// <summary>O acampamento erguido em cuja roda está uma célula.</summary>
        public static bool At(EntityManager em, int2 at, float beyond, out Entity entity, out OrcCamp camp)
        {
            foreach (Entity e in All(em))
            {
                camp = em.GetComponentData<OrcCamp>(e);
                entity = e;
                if (camp.Built && math.distance((float2)at, (float2)camp.Center.xz) <= camp.Radius + beyond) return true;
            }
            entity = Entity.Null;
            camp = default;
            return false;
        }

        /// <summary>O acampamento de pé mais perto de um ponto (de um clã só, se pedido).</summary>
        public static bool Nearest(EntityManager em, float2 at, out Entity entity, out OrcCamp camp, ClanId clan = ClanId.None)
        {
            entity = Entity.Null;
            camp = default;
            float best = float.MaxValue;
            foreach (Entity e in All(em))
            {
                OrcCamp c = em.GetComponentData<OrcCamp>(e);
                if (clan != ClanId.None && c.Clan != clan) continue;
                float d = math.distance((float2)c.Location, at);
                if (d >= best) continue;
                best = d;
                entity = e;
                camp = c;
            }
            return entity != Entity.Null;
        }

        /// <summary>Um acampamento novo no mundo: ganha número (se ainda não tem) e, sendo o primeiro, é o de frente.</summary>
        public static Entity Put(EntityManager em, OrcCamp camp)
        {
            Entity colony = Colony.Ensure(em);
            CampCounter counter = em.HasComponent<CampCounter>(colony) ? em.GetComponentData<CampCounter>(colony) : new CampCounter { Next = 1 };
            if (camp.CampId == 0) camp.CampId = counter.Next;
            counter.Next = math.max(counter.Next, camp.CampId + 1);
            if (em.HasComponent<CampCounter>(colony)) em.SetComponentData(colony, counter);
            else em.AddComponentData(colony, counter);
            if (camp.Clan == ClanId.None) camp.Clan = ClanRules.First;
            if (FrontEntity(em) == Entity.Null && !camp.Far) camp.Front = true;
            Entity e = em.CreateEntity(typeof(OrcCamp), typeof(CampLoot), typeof(CampNotice));
            em.SetName(e, "OrcCamp " + camp.CampId);
            em.SetComponentData(e, camp);
            return e;
        }

        /// <summary>Muda o acampamento de frente (testes e bancada): o número, o clã e o posto dele ficam.</summary>
        public static void SetFront(EntityManager em, OrcCamp camp)
        {
            Entity e = FrontEntity(em);
            if (e == Entity.Null) { Put(em, camp); return; }
            OrcCamp was = em.GetComponentData<OrcCamp>(e);
            camp.CampId = was.CampId;
            camp.Clan = was.Clan;
            camp.Front = true;
            em.SetComponentData(e, camp);
        }

        /// <summary>Nenhum acampamento (testes e capturas que põem o seu).</summary>
        public static void Clear(EntityManager em)
        {
            foreach (Entity e in All(em, cleared: true)) em.DestroyEntity(e);
        }

        /// <summary>O bando levou alguma coisa (saque ou gente): não foi vencido.</summary>
        public static void BandTook(EntityManager em, int campId)
        {
            if (!Of(em, campId, out Entity e, out OrcCamp camp)) return;
            camp.BandTook = true;
            em.SetComponentData(e, camp);
        }

        /// <summary>O suprimento de um acampamento de pé sobe (ou desce).</summary>
        public static void Supplied(EntityManager em, int campId, float amount)
        {
            if (!Of(em, campId, out Entity e, out OrcCamp camp)) return;
            AddSupply(ref camp, amount);
            em.SetComponentData(e, camp);
        }

        /// <summary>O bando que se reunia se desfaz: cada um volta às tendas.</summary>
        public static void BreakUp(EntityManager em, int campId)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Warband>(), ComponentType.ReadOnly<AtCamp>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (Same(em, em.GetComponentData<Raider>(e).CampId, campId)) em.RemoveComponent<Warband>(e);
        }

        /// <summary>O acampamento caiu e o clã tem outro: quem está fora dele passa a ser do mais perto e
        /// volta para lá, contado nos guerreiros. Quem está no acampamento caído foge (OrcPatrols.Scatter).</summary>
        public static void Rehome(EntityManager em, in OrcCamp fallen)
        {
            Entity next = Entity.Null;
            float best = float.MaxValue;
            foreach (Entity e in All(em))
            {
                OrcCamp c = em.GetComponentData<OrcCamp>(e);
                float d = math.distance((float2)c.Location, (float2)fallen.Location);
                if (c.CampId == fallen.CampId || c.Clan != fallen.Clan || d >= best) continue;
                best = d;
                next = e;
            }
            if (next == Entity.Null) return;
            OrcCamp to = em.GetComponentData<OrcCamp>(next);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<AtCamp>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Raider r = em.GetComponentData<Raider>(e);
                if (!Same(em, r.CampId, fallen.CampId) || em.HasComponent<EventOrc>(e) || em.HasComponent<TownRaider>(e) || em.HasComponent<NeighbourSoldier>(e)) continue;
                if (em.HasComponent<OrcPatrol>(e)) em.RemoveComponent<OrcPatrol>(e);
                if (em.HasComponent<OrcScout>(e)) em.RemoveComponent<OrcScout>(e);
                if (em.HasComponent<OrcGarrison>(e)) em.RemoveComponent<OrcGarrison>(e);
                if (em.HasComponent<PostRaider>(e)) em.RemoveComponent<PostRaider>(e);
                if (em.HasComponent<RoadBand>(e)) em.RemoveComponent<RoadBand>(e);
                if (Travel.InGroup(em, e, out Entity group, out _) && em.HasComponent<RoadAmbush>(group)) em.World.GetExistingSystemManaged<TravelSystem>()?.SendHome(group);
                if (!em.HasComponent<Warband>(e)) em.AddComponent<Warband>(e);
                if (r.Kind == RaiderKind.Chief && to.ChiefAlive) r.Kind = RaiderKind.Raider; // lá já há um
                else if (r.Kind == RaiderKind.Chief) to.ChiefAlive = true;
                if (r.Kind != RaiderKind.Chief) to.Warriors++;
                r.CampId = to.CampId;
                r.Home = to.Center;
                r.State = RaiderState.Flee;
                r.HasPath = false;
                em.SetComponentData(e, r);
                if (r.Carrying == Entity.Null || !em.Exists(r.Carrying) || !em.HasComponent<Captive>(r.Carrying)) continue;
                Captive c = em.GetComponentData<Captive>(r.Carrying);
                c.CampId = to.CampId;
                em.SetComponentData(r.Carrying, c);
            }
            BannerState banner = Banners.Of(em);
            if (banner.Place == BannerPlace.Chief && banner.Town == Entity.Null && Same(em, banner.CampId, fallen.CampId)) { banner.CampId = to.CampId; Banners.Set(em, banner); }
            if (to.Band == BandPhase.None && BandOut(em, to.CampId).Count > 0) { to.Band = BandPhase.Out; to.BandArrived = true; }
            em.SetComponentData(next, to);
        }

        /// <summary>
        /// Um bando por vez no mundo, de qualquer acampamento, nas fases 1 e 2; da 3 em diante, um grande e até
        /// dois pequenos (EXTRA-11, 7.1; ThreatAgenda). Com dois
        /// prontos sai o de mais alerta e, no empate, o de número menor. Quem espera não perde nada.
        /// </summary>
        public static bool MayGather(EntityManager em, in OrcCamp mine, bool big = true)
        {
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            bool agenda = Fame.On(em) && Fame.Phase(em) >= ThreatRules.BudgetFrom;
            if (!big)
            {
                if (!Threats.SmallFree(em, mine)) return false;
                if (agenda) return true;
            }
            if (big && (!Threats.BigFree(em, now) || !Threats.FarMay(em, mine))) return false;
            foreach (Entity e in All(em))
            {
                OrcCamp other = em.GetComponentData<OrcCamp>(e);
                if (other.CampId == mine.CampId) continue;
                if (other.Band != BandPhase.None && !(agenda && Threats.Small(em, other))) return false;
                if (Ready(other) && Threats.FarMay(em, other) && (other.Alert > mine.Alert || (other.Alert == mine.Alert && (other.BigAt < mine.BigAt || (other.BigAt == mine.BigAt && other.CampId < mine.CampId))))) return false;
            }
            return true;
        }

        /// <summary>Tem alerta, gente e suprimento para um bando contra a vila.</summary>
        public static bool Ready(in OrcCamp c) =>
            c.Started && !c.Cleared && c.Alert >= CampRules.GatherAlert && c.Warriors >= CampRules.GatherWarriors && c.Supply >= CampRules.GatherSupply;
    }
}
