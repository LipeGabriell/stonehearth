using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O lado dos orcs do posto atacado (H2-4): o alerta pelos postos que o acampamento conhece, o
    /// bando que se reúne e vai a um posto, o que ele faz lá (saqueia, quebra, arromba portas atrás
    /// dos moradores, toma o posto quando ninguém está de pé fora de casa por 60 s) e a guarnição
    /// que fica num posto tomado. Nenhum sorteio novo: a sequência das patrulhas fica como era.
    /// </summary>
    public partial class RaidSystem
    {
        readonly List<Entity> _postOrcs = new List<Entity>();
        readonly SettlementMap _postMap = new SettlementMap();
        double _postMapAt = double.MinValue;

        SettlementMap PostMap(double now)
        {
            if (_postMapAt != now) { _postMap.Refresh(EntityManager); _postMapAt = now; }
            return _postMap;
        }

        /// <summary>Cada posto que o acampamento conhece (fundado, ao alcance) soma alerta por dia.</summary>
        void PostsLife(Entity home, float dt)
        {
            EntityManager em = EntityManager;
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            if (!camp.Started || !camp.Built) return;
            int known = 0;
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (p.Phase == OutpostPhase.Founded && PostRaids.InReach(camp, p.Site) && PostRaids.Discovered(em, e, camp.CampId)) known++;
            }
            if (known == 0) return;
            OrcCamps.AddAlert(ref camp, CampRules.AlertPerPostDay * known * dt / WorldTime.DayLength);
            em.SetComponentData(home, camp);
        }

        /// <summary>
        /// Com alerta entre 50 e 74 e 5 guerreiros ou mais, o acampamento manda um bando ao posto
        /// descoberto, ao alcance e com 10 pilhas ou mais (com dois, o de mais pilhas): 3 orcs, 4 com
        /// 7 guerreiros, nunca o chefe. Reúnem-se junto ao totem; a vila não é avisada (o aviso é do
        /// posto: o vigia ou a chegada). True quando reuniu.
        /// </summary>
        bool GatherForPost(Entity home, double now)
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            if (em.HasComponent<PostBand>(colony) && !OrcCamps.Same(em, em.GetComponentData<PostBand>(colony).CampId, camp.CampId)) return false; // o bando é de outro
            if (em.HasComponent<PostBand>(colony))
            {
                if (camp.Band != BandPhase.None) return false;
                em.RemoveComponent<PostBand>(colony); // de um bando que já acabou
            }
            if (!camp.Built || !camp.Started || now < camp.RetryAt || camp.Alert < CampRules.PostBandAlert || camp.Alert >= CampRules.GatherAlert
                || camp.Warriors < CampRules.PostBandWarriors || !OrcCamps.MayGather(em, camp)) return false;
            Entity post = PostRaids.Target(em, camp);
            if (post == Entity.Null) return false;
            int size = camp.Warriors >= CampRules.PostBandBigWarriors ? CampRules.PostBandBigSize : CampRules.PostBandSize;
            var warriors = new List<(Entity e, float d)>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<AtCamp>(), ComponentType.Exclude<Warband>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (r.Kind != RaiderKind.Chief && OrcCamps.Same(em, r.CampId, camp.CampId)) warriors.Add((e, math.distance(r.Position, VillagerBody.Centre(camp.Center))));
                }
            if (warriors.Count < size) return false;
            warriors.Sort((a, b) => a.d.CompareTo(b.d));
            for (int i = 0; i < size; i++) Enlist(warriors[i].e, BandKind(i), now);
            camp.Band = BandPhase.Gathering;
            camp.DepartAt = now + CampRules.PostGatherHours * WorldTime.DayLength / 24.0;
            em.SetComponentData(home, camp);
            em.AddComponentData(colony, new PostBand { CampId = camp.CampId, Site = em.GetComponentData<Outpost>(post).Site });
            return true;
        }

        /// <summary>O bando ao posto sai do acampamento em viagem (BASE-2) até o marco. Sem caminho
        /// (ou o posto já não existe), desfaz-se e tenta de novo mais tarde. True quando era ele.</summary>
        bool DepartForPost(Entity home, double now)
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            if (!PostRaids.Band(em, out PostBand band) || !OrcCamps.Same(em, band.CampId, camp.CampId)) return false;
            _members.Clear();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Warband>(), ComponentType.ReadOnly<AtCamp>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) if (OrcCamps.Same(em, em.GetComponentData<Raider>(e).CampId, camp.CampId)) _members.Add(e);
            float3 totem = VillagerBody.Centre(camp.Center);
            _members.Sort((a, b) => math.distance(em.GetComponentData<Raider>(a).Position, totem).CompareTo(math.distance(em.GetComponentData<Raider>(b).Position, totem)));
            Entity post = PostRaids.PostAt(em, band.Site);
            string why = "ninguém";
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            int3 goal = band.Site;
            if (travel != null && travel.GroundAt(band.Site, out int3 ground)) goal = ground;
            if (_members.Count == 0 || post == Entity.Null || em.GetComponentData<Outpost>(post).Phase != OutpostPhase.Founded
                || !Travel.Send(em, _members, goal, TravelFaction.Orcs, Outposts.Name(em, post), TravelErrand.Raid, out _, out why))
            {
                UnityEngine.Debug.LogWarning($"[Orcs] the band could not leave the camp at {camp.Center} for the outpost at {band.Site} ({why}): it breaks up");
                OrcCamps.BreakUp(em, camp.CampId);
                em.RemoveComponent<PostBand>(colony);
                camp.Band = BandPhase.None;
                camp.RetryAt = now + CampRules.NoRouteRetryHours * WorldTime.DayLength / 24.0;
                em.SetComponentData(home, camp);
                return true;
            }
            foreach (Entity e in _members)
            {
                em.RemoveComponent<AtCamp>(e);
                em.AddComponentData(e, new PostRaider { Site = band.Site });
                Raider r = em.GetComponentData<Raider>(e);
                r.Home = camp.Center;
                r.HasPath = false;
                em.SetComponentData(e, r);
            }
            camp.Band = BandPhase.Out;
            camp.BandArrived = false;
            OrcCamps.AddAlert(ref camp, -CampRules.AlertPerBand);
            OrcCamps.AddSupply(ref camp, -CampRules.SupplyPerBand);
            em.SetComponentData(home, camp);
            return true;
        }

        /// <summary>
        /// O bando no posto: a chegada (aviso com pausa, se o vigia não avisou antes), a contagem dos
        /// 60 s sem morador de pé e fora de casa (com 2 orcs de pé: o posto é tomado), e a ida
        /// embora — quando metade caiu, ou quando cada orc de pé carrega algo e há quem defenda o
        /// posto (com o posto vazio de defensores eles ficam para tomá-lo). Abandonado o posto, vão
        /// embora carregados, sem guarnição. Acaba quando não há mais ninguém dele fora. True quando era ele.
        /// </summary>
        bool FollowPostBand(Entity home, double now)
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            if (!PostRaids.Band(em, out PostBand b) || !OrcCamps.Same(em, b.CampId, camp.CampId)) return false;
            List<Entity> band = OrcCamps.BandOut(em, camp.CampId);
            Entity post = PostRaids.PostAt(em, b.Site);
            if (band.Count == 0)
            {
                camp.Band = BandPhase.None;
                camp.BandArrived = false;
                em.SetComponentData(home, camp);
                em.RemoveComponent<PostBand>(colony);
                if (post != Entity.Null)
                {
                    PostThreat t = PostRaids.Threat(em, post);
                    t.ToldAttack = t.ToldComing = false;
                    t.EmptySince = 0;
                    PostRaids.SetThreat(em, post, t);
                }
                return true;
            }
            if (post == Entity.Null) { LeavePost(band); return true; }
            Outpost p = em.GetComponentData<Outpost>(post);
            SettlementMap map = PostMap(now);
            _postOrcs.Clear();
            foreach (Entity e in band)
            {
                if (em.HasComponent<OnJourney>(e)) continue;
                Raider r = em.GetComponentData<Raider>(e);
                if (r.Health > 0f && r.State == RaiderState.Approach && map.Of(r.Position) == p.Place) _postOrcs.Add(e);
            }
            if (!b.Arrived)
            {
                if (_postOrcs.Count == 0) return true;
                b.Arrived = true;
                b.Start = band.Count;
                camp.BandArrived = true;
                em.SetComponentData(home, camp);
                em.SetComponentData(colony, b);
                PostThreat t = PostRaids.Threat(em, post);
                if (p.Phase == OutpostPhase.Founded && !t.ToldAttack)
                {
                    t.ToldAttack = true;
                    PostRaids.SetThreat(em, post, t);
                    Outposts.Pause(em, $"Os orcs atacam {Outposts.Name(em, post)}! Mande reforço ou deixe os moradores se defenderem.", em.GetComponentData<Raider>(_postOrcs[0]).Feet);
                }
            }
            if (b.Leaving) return true;
            // O chão do posto ainda carregando (logo depois de carregar o jogo): nada se conta ainda.
            if (!VoxelReader.Create(em).IsLoaded(p.Site)) return true;
            bool lostHalf = band.Count * 2 <= b.Start;
            bool loaded = _postOrcs.Count > 0;
            foreach (Entity e in _postOrcs)
            {
                Raider r = em.GetComponentData<Raider>(e);
                if (r.LootCount <= 0 && r.Carrying == Entity.Null) loaded = false;
            }
            if (p.Phase == OutpostPhase.Founded)
            {
                bool outside = DefendersOutside(p.Place, map);
                PostThreat t = PostRaids.Threat(em, post);
                if (!outside && _postOrcs.Count >= OutpostRules.TakeOrcs)
                {
                    if (t.EmptySince <= 0) t.EmptySince = now;
                    PostRaids.SetThreat(em, post, t);
                    if (now - t.EmptySince >= OutpostRules.TakeSeconds)
                    {
                        PostRaids.Take(em, post, now, new List<Entity>(_postOrcs));
                        return true;
                    }
                }
                else if (t.EmptySince > 0)
                {
                    t.EmptySince = 0;
                    PostRaids.SetThreat(em, post, t);
                }
                bool contested = outside || _postOrcs.Count < OutpostRules.TakeOrcs;
                if (lostHalf || (loaded && contested)) { b.Leaving = true; em.SetComponentData(colony, b); LeavePost(band); }
                return true;
            }
            if (p.Phase == OutpostPhase.Taken) return true; // os outros já voltam
            // Abandonado (ou ruína): saqueiam e vão embora, sem guarnição.
            if (lostHalf || loaded || NearestPileIn(p.Place, VillagerBody.Centre(p.Site), out _) == Entity.Null)
            {
                b.Leaving = true;
                em.SetComponentData(colony, b);
                LeavePost(band);
            }
            return true;
        }

        void LeavePost(List<Entity> band)
        {
            EntityManager em = EntityManager;
            foreach (Entity e in band)
            {
                if (!em.Exists(e) || !em.HasComponent<PostRaider>(e)) continue;
                Raider r = em.GetComponentData<Raider>(e);
                if (r.State != RaiderState.Approach) continue;
                r.State = RaiderState.Flee;
                r.HasPath = false;
                em.SetComponentData(e, r);
            }
        }

        /// <summary>Algum aldeão do jogador de pé e fora de casa (sem teto) na área do lugar?</summary>
        bool DefendersOutside(Entity place, SettlementMap map)
        {
            EntityManager em = EntityManager;
            VoxelReader world = VoxelReader.Create(em);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(),
                ComponentType.Exclude<Travelling>(), ComponentType.Exclude<KnockedOut>(), ComponentType.Exclude<Captive>(), ComponentType.Exclude<Away>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).IsTrader) continue;
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                if (map.Of(body.Position) != place) continue;
                if (!Nav.IsSheltered(ref world, body.Feet)) return true;
            }
            return false;
        }

        /// <summary>A pilha com algo dentro mais perto, só na área de um lugar.</summary>
        Entity NearestPileIn(Entity place, float3 at, out int3 cell)
        {
            EntityManager em = EntityManager;
            cell = default;
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            var map = new SettlementMap();
            map.Refresh(em);
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                Stockpile pile = em.GetComponentData<Stockpile>(p);
                if (map.Of(pile.Min) != place) continue;
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p);
                int full = -1;
                for (int i = 0; i < slots.Length && full < 0; i++) if (slots[i].Count > 0) full = i;
                if (full < 0) continue;
                int3 goal = pile.Container != Entity.Null ? pile.Min : pile.SlotCell(full);
                float d = math.distancesq(at, goal);
                if (d < bestD) { bestD = d; best = p; cell = goal; }
            }
            return best;
        }

        /// <summary>
        /// Um orc do bando no posto: sem nada nas mãos, à pilha mais perto do posto (pega uma carga);
        /// carregado, ou sem pilha, atrás do morador mais perto (arromba a porta da casa onde ele
        /// está, como na vila); sem ninguém, junto ao marco. Quebra o que encontra pelo caminho.
        /// </summary>
        void PostWalk(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<RaiderStep> steps = em.GetBuffer<RaiderStep>(e);
            int3 site = em.GetComponentData<PostRaider>(e).Site;
            Entity post = PostRaids.PostAt(em, site);
            if (post == Entity.Null || em.GetComponentData<Outpost>(post).Place == Entity.Null)
            {
                r.State = RaiderState.Flee;
                r.HasPath = false;
                return;
            }
            Entity place = em.GetComponentData<Outpost>(post).Place;
            SmashNearby(ref r, now);
            steps = em.GetBuffer<RaiderStep>(e);
            if (r.HasGate && r.Next >= steps.Length)
            {
                ForceGate(ref r, dt, now);
                return;
            }
            if (AtSiege(r, steps) && Besiege(e, ref r, site, dt, now, ref world)) return;
            bool loaded = r.LootCount > 0 || r.Carrying != Entity.Null;
            Entity pile = Entity.Null;
            int3 pileCell = default;
            if (!loaded)
            {
                pile = NearestPileIn(place, r.Position, out pileCell);
                if (pile != Entity.Null && math.distance(r.Position, VillagerBody.Centre(pileCell)) < 1.8f)
                {
                    Steal(ref r, pile);
                    r.State = RaiderState.Approach; // fica: o bando vai embora junto
                    r.HasPath = false;
                    steps.Clear();
                    r.Next = 0;
                    return;
                }
            }
            if (r.HasPath && r.Next < steps.Length && now < r.RepathAt)
            {
                Step(ref r, steps, dt);
                return;
            }
            if (!MayPlan(r, steps, now)) return;
            r.RepathAt = now + 2.0;
            int3 goal = site;
            if (pile != Entity.Null) goal = pileCell;
            else
            {
                SettlementMap map = PostMap(now);
                float best = float.MaxValue;
                foreach (var s in _standing)
                {
                    if (map.Of(s.at) != place) continue;
                    float d = math.distance(s.at, r.Position);
                    if (d < best) { best = d; goal = (int3)math.floor(s.at + new float3(0f, 0.01f, 0f)); }
                }
            }
            if (math.distance(r.Position.xz, VillagerBody.Centre(goal).xz) <= 1.6f && math.abs(r.Position.y - goal.y) <= 2.5f) return;
            r.HasGate = false;
            _goals.Clear();
            Nav.WorkSpots(ref world, goal, _goals);
            _goals.Add(goal);
            if (!FindPath(r.Feet, ref world, steps, ref r) && !ToTheGate(ref world, steps, ref r)
                && !Besiege(e, ref r, goal, dt, now, ref world)) ComeCloser(ref r, goal, em.GetBuffer<RaiderStep>(e), ref world);
            steps = em.GetBuffer<RaiderStep>(e);
            if (r.Next >= steps.Length) NoWay(ref r, steps);
            if (r.Next < steps.Length) Step(ref r, steps, dt);
        }

        /// <summary>
        /// Um orc de guarda num posto tomado: vai atrás do aldeão de pé mais perto do marco (até
        /// CampRules.GarrisonSight); sem ninguém, anda junto ao marco. Muito ferido, volta ao
        /// acampamento como os do bando.
        /// </summary>
        void GarrisonWalk(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            OrcGarrison g = em.GetComponentData<OrcGarrison>(e);
            if (r.State != RaiderState.Approach)
            {
                em.RemoveComponent<OrcGarrison>(e);
                em.AddComponent<Warband>(e);
                em.AddComponentData(e, new PostRaider { Site = g.Site });
                r.HasPath = false;
                return;
            }
            float3 marker = VillagerBody.Centre(g.Site);
            Entity foe = Entity.Null;
            float best = CampRules.GarrisonSight;
            float3 foeAt = default;
            foreach (var s in _standing)
            {
                if (math.distance(s.at, marker) > CampRules.GarrisonSight) continue;
                float d = math.distance(s.at, r.Position);
                if (d < best) { best = d; foe = s.v; foeAt = s.at; }
            }
            if (foe != Entity.Null)
            {
                if (best <= Combat.MeleeReach) FaceAndStrike(ref r, foeAt, now);
                else if (best <= Combat.MeleeReach + 1f && math.abs(foeAt.y - r.Position.y) < 0.5f) Close(ref r, foeAt, dt, ref world);
                else GoTo(e, ref r, (int3)math.floor(foeAt + new float3(0f, 0.01f, 0f)), dt, now, ref world);
                return;
            }
            if (now >= g.NextAt || now < g.NextAt - 2 * CampRules.IdleSeconds)
            {
                // Um lugar em volta do marco, sem sorteio: muda com a hora e com quem é.
                g.NextAt = now + CampRules.IdleSeconds;
                int k = (int)math.floor(now / CampRules.IdleSeconds) + e.Index;
                int ring = CampRules.GarrisonRing;
                int2 xz = g.Site.xz + new int2(k % (2 * ring + 1) - ring, (k / 3) % (2 * ring + 1) - ring);
                if (Nav.TryStandNear(ref world, xz, g.Site.y, 2, out int3 spot)) g.Spot = spot;
                em.SetComponentData(e, g);
                r.HasPath = false;
            }
            GoTo(e, ref r, g.Spot, dt, now, ref world);
        }

        /// <summary>O lutador corpo a corpo mais perto, fora do alcance do golpe: o orc chega até ele.</summary>
        static void CloseOnFighter(ref Raider r, List<(Entity v, float3 at, Profession p, Equipment gear)> fighters, float dt, ref VoxelReader world)
        {
            float best = Combat.HoldReach + 0.1f;
            float3 at = default;
            bool found = false;
            foreach (var f in fighters)
            {
                if (Combat.Ranged(f.p)) continue;
                float d = math.distance(f.at, r.Position);
                if (d < best && d > Combat.MeleeReach - 0.05f) { best = d; at = f.at; found = true; }
            }
            if (found && math.abs(at.y - r.Position.y) < 0.5f) Close(ref r, at, dt, ref world);
        }

        /// <summary>A um passo do inimigo, fora do alcance do golpe (parado na diagonal de uma célula):
        /// chega mais perto direto, sem caminho, se o chão deixa.</summary>
        static void Close(ref Raider r, float3 foe, float dt, ref VoxelReader world)
        {
            float3 d = foe - r.Position;
            d.y = 0f;
            float far = math.length(d);
            float move = math.min(Combat.RaiderSpeed * dt, far - (Combat.MeleeReach - 0.3f));
            if (move <= 0f) return;
            float3 next = r.Position + d / far * move;
            int3 cell = (int3)math.floor(next + new float3(0f, 0.01f, 0f));
            if (world.IsSolid(cell) || world.IsSolid(cell + new int3(0, 1, 0)) || !world.IsSolid(cell - new int3(0, 1, 0))) return;
            r.Position = next;
            r.Heading = math.atan2(d.x, d.z);
        }

        /// <summary>Para onde o batedor vai hoje: a vila, ou — com a vila já vista — um dia sim, outro
        /// não, o posto ao alcance que os orcs ainda não conhecem.</summary>
        bool ScoutGoal(Entity home, in OrcCamp camp, int3 banner, TravelSystem travel, out int3 spot, out string destination)
        {
            EntityManager em = EntityManager;
            PostScouting s = em.HasComponent<PostScouting>(home) ? em.GetComponentData<PostScouting>(home) : default;
            Entity post = s.VillageSeen && s.PostNext ? PostRaids.Unknown(em, camp) : Entity.Null;
            if (s.VillageSeen)
            {
                s.PostNext = !s.PostNext;
                if (em.HasComponent<PostScouting>(home)) em.SetComponentData(home, s);
                else em.AddComponentData(home, s);
            }
            if (post != Entity.Null)
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                float2 toCamp = math.normalizesafe((float2)(camp.Center.xz - p.Site.xz), new float2(1, 0));
                int2 near = p.Site.xz + (int2)math.round(toCamp * PatrolRules.ScoutReach);
                destination = Outposts.Name(em, post);
                if (travel.GroundAt(new int3(near.x, p.Site.y, near.y), out spot)) return true;
            }
            float2 back = math.normalizesafe((float2)(camp.Center.xz - banner.xz), new float2(1, 0));
            int2 xz = banner.xz + (int2)math.round(back * PatrolRules.ScoutReach);
            destination = "a vila";
            return travel.GroundAt(new int3(xz.x, banner.y, xz.y), out spot);
        }
    }
}
