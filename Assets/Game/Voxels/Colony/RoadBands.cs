using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O bando de estrada (H2-3). Uma patrulha ou o batedor que vê uma carroça em viagem marca o
    /// trecho como conhecido; com o Alerta entre 50 e 74, ao menos 4 guerreiros e um trecho
    /// conhecido a até 80 blocos, o acampamento manda 2 ou 3 guerreiros esperar ali, de tocaia, por
    /// até 1 dia (um bando por vez, um a cada 2 dias). No encontro (BASE-2), a metade luta e os
    /// outros vão à carroça: cada um pega 1 pilha (5 s) e parte para o acampamento; quem luta, sem
    /// inimigo de pé, também pega e parte; de mãos livres, leva um caído como cativo.
    /// </summary>
    public partial class RaidSystem
    {
        /// <summary>Onde estão as carroças (e caravanas vizinhas) em viagem: olhado uma vez por segundo.</summary>
        readonly List<int3> _movingCarts = new List<int3>();
        readonly List<Entity> _bandSides = new List<Entity>();

        /// <summary>Uma vez por segundo, com o acampamento de pé: o bando que esperou demais volta; outro sai quando pode.</summary>
        void RoadBandLife(in OrcCamp camp, in WorldTime time)
        {
            EntityManager em = EntityManager;
            double now = time.Seconds;
            if (!_second) return;
            Entity colony = Colony.Ensure(em);
            MovingCarts();
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null) return;

            // De tocaia há um dia sem carroça: volta, e o trecho deixa de ser conhecido.
            using (var q = em.CreateEntityQuery(typeof(RoadAmbush), typeof(TravelGroup)))
            using (var groups = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in groups)
                {
                    RoadAmbush a = em.GetComponentData<RoadAmbush>(g);
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    if (a.WaitSince <= 0 || t.State == TravelState.Meeting || a.Met) continue;
                    if (now - a.WaitSince < CampRules.RoadBandWaitDays * WorldTime.DayLength) continue;
                    Ambushes.Forget(em, a.Spot);
                    travel.SendHome(g);
                }

            // Um bando por vez (contando o que ainda volta).
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadBand>()))
                if (!q.IsEmpty) return;
            if (!em.HasComponent<RoadBandLog>(colony)) em.AddComponentData(colony, new RoadBandLog());
            RoadBandLog log = em.GetComponentData<RoadBandLog>(colony);
            if (log.LastOut > 0 && now < log.LastOut + CampRules.RoadBandEveryDays * WorldTime.DayLength && now >= log.LastOut) return;
            if (camp.Alert < CampRules.RoadBandAlert || camp.Alert >= CampRules.GatherAlert || camp.Warriors < CampRules.RoadBandWarriors) return;
            if (!Threats.SmallFree(em, camp)) return; // EXTRA-11, 7.1
            // O trecho conhecido mais perto do acampamento, a até RoadBandReach.
            int3 spot = default;
            float best = CampRules.RoadBandReach;
            bool any = false;
            foreach (OrcRoadKnown k in Ambushes.Known(em))
            {
                if (!OrcCamps.Same(em, k.CampId, camp.CampId)) continue; // foi outro acampamento que o viu
                float d = CampRules.Near(camp, k.Cell.xz);
                if (d > best) continue;
                best = d;
                spot = k.Cell;
                any = true;
            }
            if (!any) return;
            int size = camp.Warriors >= CampRules.RoadBandBigWarriors ? CampRules.RoadBandBigSize : CampRules.RoadBandSize;
            List<Entity> free = Residents(camp);
            if (free.Count < size) return;
            var band = new List<Entity>();
            for (int i = 0; i < size; i++) band.Add(free[i]);
            foreach (Entity e in band)
            {
                em.RemoveComponent<AtCamp>(e);
                em.AddComponentData(e, new RoadBand { Role = RoadBandRole.Wait });
                Raider r = em.GetComponentData<Raider>(e);
                r.State = RaiderState.Approach;
                r.HasPath = false;
                r.Home = camp.Center;
                em.SetComponentData(e, r);
            }
            if (!Travel.Send(em, band, spot, TravelFaction.Orcs, "a estrada", TravelErrand.Ambush, out Entity group, out string why) || group == Entity.Null)
            {
                UnityEngine.Debug.LogWarning($"[Orcs] the road band could not leave the camp at {camp.Center} for {spot} ({why}): it stays");
                foreach (Entity e in band)
                {
                    if (!em.Exists(e)) continue;
                    if (em.HasComponent<RoadBand>(e)) em.RemoveComponent<RoadBand>(e);
                    if (!em.HasComponent<AtCamp>(e)) em.AddComponentData(e, new AtCamp { Spot = em.GetComponentData<Raider>(e).Feet, NextAt = now });
                }
                log.LastOut = now; // tenta de novo daqui a RoadBandEveryDays
                em.SetComponentData(colony, log);
                return;
            }
            em.AddComponentData(group, new RoadAmbush { Spot = spot });
            log.LastOut = now;
            em.SetComponentData(colony, log);
        }

        /// <summary>As carroças da vila em viagem e as caravanas vizinhas: onde estão agora.</summary>
        void MovingCarts()
        {
            EntityManager em = EntityManager;
            _movingCarts.Clear();
            using (var q = em.CreateEntityQuery(typeof(TravelCart), typeof(TravelGroup), typeof(TravelStep)))
            using (var groups = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in groups) Lead(g);
            using (var q = em.CreateEntityQuery(typeof(NeighbourCaravan), typeof(TravelGroup), typeof(TravelStep)))
            using (var groups = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in groups) Lead(g);
            // EXTRA-8: a quebrada que ficou sozinha na estrada também se vê.
            using (var q = em.CreateEntityQuery(typeof(Cart)))
            using (var carts = q.ToComponentDataArray<Cart>(Allocator.Temp))
                foreach (Cart c in carts) if (c.Broken && (c.Group == Entity.Null || !em.Exists(c.Group))) _movingCarts.Add(c.Cell);

            void Lead(Entity g)
            {
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                if (t.State == TravelState.Planning) return;
                DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g, true);
                if (route.Length == 0) return;
                _movingCarts.Add(route[math.clamp((int)t.Progress, 0, route.Length - 1)].Cell);
            }
        }

        /// <summary>Uma patrulha ou o batedor olha as carroças em viagem ao alcance da vista (com linha livre): cada uma vista marca o trecho.</summary>
        void SeeCarts(in Raider orc, ref VoxelReader world, double now)
        {
            float3 from = orc.Position;
            for (int i = 0; i < _movingCarts.Count; i++)
            {
                int3 cell = _movingCarts[i];
                float3 at = VillagerBody.Centre(cell);
                if (math.distance(at, from) > PatrolRules.SightReach || !Combat.Sees(ref world, from, at)) continue;
                Ambushes.SawCart(EntityManager, cell, now, OrcCamps.IdOf(EntityManager, orc.CampId));
            }
        }

        // ------------------------------------------------------------------ o bando no mundo

        /// <summary>
        /// Um orc do bando de estrada no mundo: indo para a estrada (anda até ela); no encontro, o
        /// seu papel (luta, carga, cativo); indo embora, para casa (GoHome), e em casa volta a ser do acampamento.
        /// </summary>
        void RoadBandWalk(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            RoadBand b = em.GetComponentData<RoadBand>(e);
            Entity g = em.HasComponent<OnJourney>(e) ? em.GetComponentData<OnJourney>(e).Group : Entity.Null;
            bool inGroup = g != Entity.Null && em.Exists(g) && em.HasComponent<TravelGroup>(g);
            TravelGroup t = inGroup ? em.GetComponentData<TravelGroup>(g) : default;
            bool meeting = inGroup && t.State == TravelState.Meeting && em.Exists(t.Meeting) && em.HasComponent<TravelMeeting>(t.Meeting);
            if (inGroup && !meeting)
            {
                // Andando até a estrada (na saída, ou indo embora): ao ponto onde o grupo a toma.
                if (Travel.Steer(em, e, r.Position, out int3 board)) GoTo(e, ref r, board, dt, now, ref world);
                return;
            }
            if (!meeting && b.Role != RoadBandRole.Leave) b.Role = RoadBandRole.Leave;
            if (meeting)
            {
                int3 spot = em.GetComponentData<TravelMeeting>(t.Meeting).Cell;
                if (b.Role == RoadBandRole.Fight)
                {
                    if (FoeNear(spot, r.Position, out float3 foe))
                    {
                        float far = math.distance(foe, r.Position);
                        if (far <= Combat.MeleeReach) FaceAndStrike(ref r, foe, now);
                        // A um passo dele, direto: barrado pelos outros, o caminho acabava ali e o orc só assistia à luta.
                        else if (far <= Combat.MeleeReach + 1f && math.abs(foe.y - r.Position.y) < 0.5f) Close(ref r, foe, dt, ref world);
                        else GoTo(e, ref r, (int3)math.floor(foe + new float3(0f, 0.01f, 0f)), dt, now, ref world);
                        em.SetComponentData(e, b);
                        return;
                    }
                    b.Role = RoadBandRole.Loot; // ninguém de pé: pega carga e parte
                    b.Work = 0f;
                }
                if (b.Role == RoadBandRole.Wait) b.Role = RoadBandRole.Loot;
                if (b.Role == RoadBandRole.Loot) Loot(e, ref r, ref b, g, spot, dt, now, ref world);
            }
            if (b.Role == RoadBandRole.Leave)
            {
                if (inGroup) World.GetExistingSystemManaged<TravelSystem>()?.Leave(g, e);
                if (r.State == RaiderState.Approach) r.State = RaiderState.Flee;
                em.SetComponentData(e, b);
                em.SetComponentData(e, r);
                GoHome(e, ref r, now);
                if (em.HasComponent<AtCamp>(e))
                {
                    // Em casa: o boi levado vale Suprimento (EXTRA-1); a carga e o cativo, OrcCamps.Enter.
                    if (b.Ox && OrcCamps.Of(em, r.CampId, out Entity home, out OrcCamp camp))
                    {
                        OrcCamps.AddSupply(ref camp, StolenAnimal.SupplyOf(em, e));
                        em.SetComponentData(home, camp);
                    }
                    em.RemoveComponent<RoadBand>(e);
                }
                return;
            }
            if (em.HasComponent<RoadBand>(e)) em.SetComponentData(e, b);
        }

        /// <summary>Alguém de pé a até QuietReach do ponto do encontro: o lutador mais perto do orc
        /// (quem luta vai em quem defende); sem nenhum, quem estiver mais perto.</summary>
        bool FoeNear(int3 spot, float3 at, out float3 foe)
        {
            foe = default;
            float best = float.MaxValue;
            bool fighter = false;
            float3 centre = VillagerBody.Centre(spot);
            foreach (var s in _standing)
            {
                if (math.distance(s.at, centre) > (Travel.Escaping(EntityManager, s.v) ? MapRules.FleeChase : TravelRules.QuietReach)) continue; // EXTRA-4: quem sai é perseguido até FleeChase
                bool fights = Professions.Fights(EntityManager.GetComponentData<Villager>(s.v).Profession);
                float d = math.distance(s.at, at);
                if (fighter && !fights) continue;
                if (fights == fighter && d >= best) continue;
                best = d;
                foe = s.at;
                fighter |= fights;
            }
            return best < float.MaxValue;
        }

        /// <summary>
        /// Um orc que vai à carga: à carroça (ou à caravana vizinha) com pilhas mais perto; ali, 5 s
        /// e leva uma pilha. Sem carga, de mãos livres, leva um caído como cativo; sem ninguém de pé,
        /// leva o boi ou um animal comprado; senão parte com o que tem.
        /// </summary>
        void Loot(Entity e, ref Raider r, ref RoadBand b, Entity g, int3 spot, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            float3 centre = VillagerBody.Centre(spot);
            if (r.LootCount == 0 && r.Carrying == Entity.Null && Goods(centre, r.Position, out int3 cell, out Entity cart, out Entity caravan))
            {
                if (math.distance(r.Position.xz, VillagerBody.Centre(cell).xz) <= CampRules.TakeReach && math.abs(r.Position.y - cell.y) <= 2.5f)
                {
                    b.Work += dt;
                    if (b.Work < CampRules.TakePileSeconds) return;
                    b.Work = 0f;
                    bool took = cart != Entity.Null ? Ambushes.TakePile(em, cart, out Item item, out int count) : NeighbourCaravans.TakePile(em, caravan, out item, out count);
                    if (took)
                    {
                        r.Loot = item;
                        r.LootCount = count;
                        int taken = 1;
                        if (g != Entity.Null && em.Exists(g) && em.HasComponent<RoadAmbush>(g))
                        {
                            RoadAmbush a = em.GetComponentData<RoadAmbush>(g);
                            taken = ++a.Taken;
                            em.SetComponentData(g, a);
                        }
                        if (taken == 1) CartCare.Hit(em, cart, CartWear.AmbushWear); // EXTRA-8
                        ColonyLog.Post(em, taken == 1 ? $"Os orcs levaram uma pilha de {ItemCatalog.Name(item).ToLowerInvariant()} da carroça."
                            : $"Os orcs levaram mais uma pilha da carroça ({taken} pilhas).", MessageKind.Danger, cell);
                    }
                    b.Role = RoadBandRole.Leave;
                    return;
                }
                b.Work = 0f;
                GoTo(e, ref r, cell, dt, now, ref world);
                return;
            }
            if (r.LootCount == 0 && r.Carrying == Entity.Null && FallenNear(centre, out Entity prey, out float3 preyAt))
            {
                if (math.distance(r.Position.xz, preyAt.xz) <= 1.6f && math.abs(r.Position.y - preyAt.y) <= 2.5f)
                {
                    b.Work += dt;
                    if (b.Work < Combat.PickUpSeconds) return;
                    b.Work = 0f;
                    Capture(e, ref r, prey, em.GetBuffer<RaiderStep>(e));
                    b.Role = RoadBandRole.Leave;
                    return;
                }
                b.Work = 0f;
                GoTo(e, ref r, (int3)math.floor(preyAt + new float3(0f, 0.01f, 0f)), dt, now, ref world);
                return;
            }
            if (r.LootCount == 0 && r.Carrying == Entity.Null && !FoeNear(spot, r.Position, out _) && (TakeOx(centre) || AnimalRoad.Steal(em, e, centre))) b.Ox = true; // EXTRA-7: ou um animal comprado
            b.Role = RoadBandRole.Leave;
        }

        /// <summary>A carga mais perto do orc a até QuietReach do ponto: uma carroça com pilhas, ou uma caravana vizinha do encontro.</summary>
        bool Goods(float3 centre, float3 at, out int3 cell, out Entity cart, out Entity caravan)
        {
            EntityManager em = EntityManager;
            cell = default;
            cart = caravan = Entity.Null;
            float best = float.MaxValue;
            foreach (Entity c in Carts.All(em))
            {
                Cart data = em.GetComponentData<Cart>(c);
                float3 p = VillagerBody.Centre(data.Cell);
                if (math.distance(p, centre) > TravelRules.QuietReach || Ambushes.Piles(em, c) <= 0) continue;
                float d = math.distance(p, at);
                if (d >= best) continue;
                best = d;
                cell = data.Cell;
                cart = c;
            }
            using (var q = em.CreateEntityQuery(typeof(NeighbourCaravan), typeof(TravelGroup), typeof(TravelStep)))
            using (var groups = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in groups)
                {
                    if (em.GetComponentData<NeighbourCaravan>(g).Stacks <= 0) continue;
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g, true);
                    if (route.Length == 0) continue;
                    int3 lead = route[math.clamp((int)t.Progress, 0, route.Length - 1)].Cell;
                    float3 p = VillagerBody.Centre(lead);
                    if (math.distance(p, centre) > TravelRules.QuietReach) continue;
                    float d = math.distance(p, at);
                    if (d >= best) continue;
                    best = d;
                    cell = lead;
                    cart = Entity.Null;
                    caravan = g;
                }
            return best < float.MaxValue;
        }

        /// <summary>Um caído (não preso) a até QuietReach do ponto.</summary>
        bool FallenNear(float3 centre, out Entity prey, out float3 at)
        {
            prey = Entity.Null;
            at = default;
            float best = TravelRules.QuietReach;
            foreach (var f in _fallen)
            {
                if (!EntityManager.Exists(f.v) || !EntityManager.HasComponent<KnockedOut>(f.v) || EntityManager.HasComponent<NeighbourDead>(f.v)) continue;
                float d = math.distance(f.at, centre);
                if (d > best) continue;
                best = d;
                prey = f.v;
                at = f.at;
            }
            return prey != Entity.Null;
        }

        /// <summary>O boi de uma carroça no lugar, levado pelos orcs que venceram (EXTRA-1: não luta; vale Suprimento ao chegar).</summary>
        bool TakeOx(float3 centre)
        {
            EntityManager em = EntityManager;
            foreach (Entity c in Carts.All(em))
            {
                Cart data = em.GetComponentData<Cart>(c);
                if (!Carts.HasOx(em, data) || math.distance(VillagerBody.Centre(data.Cell), centre) > TravelRules.QuietReach) continue;
                Entity ox = data.Ox;
                Carts.FreeOx(em, ox);
                if (em.Exists(ox)) em.DestroyEntity(ox);
                ColonyLog.Post(em, "Os orcs levaram o boi da carroça.", MessageKind.Danger, data.Cell);
                return true;
            }
            return false;
        }
    }
}
