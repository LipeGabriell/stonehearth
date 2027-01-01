using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O dragão errante (H4-7, evento 3): um segundo dragão, que atravessa o mundo em 4 dias por
    /// 3 pousos. Como o do vulcão, é um número e uma posição (sem caminho no chão): no ar, as balistas
    /// o alcançam; no pouso, de noite, dorme e é atacado no chão. Ferido, dá 3 passagens de sopro no
    /// assentamento que o feriu; com 25% de vida, foge do mundo.
    /// </summary>
    public struct WandererData : IComponentData
    {
        public bool Set;
        public FixedString32Bytes Name;
        public float3 Position;
        public float Heading, Health, FlightDamage;
        /// <summary>A perna da viagem (0 a 3: do ponto k ao k+1) e se está no ar.</summary>
        public int Leg;
        public bool InAir, Grounded;
        public double GroundedUntil, NextBite, NextBreath, NextHunt;
        /// <summary>Ferido: o assentamento que ele vai queimar (3 passagens) antes de seguir.</summary>
        public bool Raiding;
        public float3 Target;
        public int Passes;
        public double PassAt;
        public bool WoundedThisFight;
        /// <summary>Os dois dragões se enfrentaram (o do vulcão fica com 50 de Ira por 5 dias).</summary>
        public bool Fought;
        public double VolcanoIreUntil;
        public bool Gone, Dead, TookNest;
        /// <summary>O vulcão estava vazio quando ele entrou: fica com o ninho.</summary>
        public bool NestEmpty;
    }

    /// <summary>Um ponto da viagem do errante: a borda de entrada, os três pousos, a borda de saída.</summary>
    [InternalBufferCapacity(5)]
    public struct WandererStop : IBufferElementData
    {
        public float3 At;
    }

    /// <summary>Uma região do caminho: as presas que tinha (somem nos sinais; voltam à metade por 10 dias).</summary>
    [InternalBufferCapacity(0)]
    public struct WandererRegion : IBufferElementData
    {
        public int2 Region;
        public byte Rabbits, Deer;
    }

    public static class WanderingDragon
    {
        const double Hour = WorldTime.DayLength / 24.0;
        static readonly string[] s_names = { "Asa-Cinza", "Errante do Norte", "Rubra-Sem-Ninho", "Garra-Longa", "Velha Fumaça", "Escama-Pálida" };
        /// <summary>No ar das 9 h às 18 h do dia da perna; o resto do dia pousado (de noite, dorme).</summary>
        public const float FlyHours = 9f;
        public const float PassSeconds = 20f;

        public static WandererData Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<WandererData>(colony) ? em.GetComponentData<WandererData>(colony) : default;
        }

        public static void Save(EntityManager em, in WandererData d)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<WandererData>(colony)) em.SetComponentData(colony, d);
            else em.AddComponentData(colony, d);
        }

        public static DynamicBuffer<WandererStop> Stops(EntityManager em) => WorldEvents.Buffer<WandererStop>(em);
        public static DynamicBuffer<WandererRegion> Regions(EntityManager em) => WorldEvents.Buffer<WandererRegion>(em);

        public static bool Alive(EntityManager em)
        {
            WandererData d = Of(em);
            return d.Set && !d.Gone;
        }

        // ------------------------------------------------------------------ os sinais

        /// <summary>O caminho: de uma borda à oposta, com três pousos nos pontos altos; se o vulcão tem
        /// dragão, o terceiro pouso é no vulcão (a luta no ar); se está vazio, o errante fica com o ninho.</summary>
        public static bool Prepare(EntityManager em, double now)
        {
            WorldMap map = WorldEvents.Map(em);
            DragonData volcano = Dragon.State(em);
            if (!map.Volcano.Has && !volcano.Set) return false;
            float2 nest = map.Volcano.Has ? map.Volcano.Centre : volcano.Volcano;
            int nestY = map.Volcano.Has ? map.Volcano.PeakY + 10 : volcano.Nest.y + 30;
            WorldEventState s = WorldEvents.Of(em);
            Random r = WorldEvents.Roll(em, s.Count, 0xD2A60u);
            int2 world = WorldEvents.WorldSizeInVoxels(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            // Borda de entrada e a oposta.
            int side = r.NextInt(4);
            float u = r.NextFloat(0.2f, 0.8f), v = r.NextFloat(0.2f, 0.8f);
            float2 entry = Edge(side, u, world), exit = Edge(side ^ 1, v, world);
            DynamicBuffer<WandererStop> stops = Stops(em);
            stops.Clear();
            stops.Add(new WandererStop { At = Air(entry, ctx) });
            for (int k = 1; k <= 3; k++)
            {
                float2 along = math.lerp(entry, exit, k / 4f);
                if (k == 3) { stops = Stops(em); stops.Add(new WandererStop { At = new float3(nest.x, nestY, nest.y) }); continue; }
                stops = Stops(em);
                stops.Add(new WandererStop { At = High(along, ctx, ref r, world) });
            }
            stops = Stops(em);
            stops.Add(new WandererStop { At = Air(exit, ctx) });
            var d = new WandererData
            {
                Set = true, Name = s_names[(int)(math.hash(new uint2((uint)s.Count, 0xA51u)) % (uint)s_names.Length)],
                Health = DragonRules.Health, Position = stops[0].At, NestEmpty = !volcano.Alive,
            };
            Save(em, d);
            s = WorldEvents.Of(em);
            s.Where = entry;
            WorldEvents.Set(em, s);
            Hide(em, entry, exit);
            return true;
        }

        static float2 Edge(int side, float u, int2 world) => side switch
        {
            0 => new float2(4f, u * world.y),
            1 => new float2(world.x - 5f, u * world.y),
            2 => new float2(u * world.x, 4f),
            _ => new float2(u * world.x, world.y - 5f),
        };

        static float3 Air(float2 p, in TerrainContext ctx) =>
            new float3(p.x, TerrainGenerator.SurfaceHeight((int)p.x, (int)p.y, ctx) + DragonRules.FlyHeight + 40f, p.y);

        /// <summary>O ponto alto (o pouso) perto de um lugar: o mais alto de 12 a até 120 blocos.</summary>
        static float3 High(float2 around, in TerrainContext ctx, ref Random r, int2 world)
        {
            float2 best = around;
            int bestY = int.MinValue;
            for (int i = 0; i < 12; i++)
            {
                float2 p = around + r.NextFloat2Direction() * r.NextFloat(0f, WorldEventRules.LandingSearch);
                p = math.clamp(p, 8f, (float2)world - 8f);
                int y = TerrainGenerator.SurfaceHeight((int)p.x, (int)p.y, ctx);
                if (y > bestY) { bestY = y; best = p; }
            }
            return new float3(best.x, bestY + 1, best.y);
        }

        /// <summary>Sinais: as presas somem das regiões do caminho (guardado o que havia), e os vizinhos do caminho avisam.</summary>
        static void Hide(EntityManager em, float2 a, float2 b)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<WandererRegion> regions = Regions(em);
            regions.Clear();
            var seen = new HashSet<int2>();
            float length = math.distance(a, b);
            for (float t = 0f; t <= length; t += Hearth.Voxels.Regions.Size * 0.5f)
            {
                float2 p = math.lerp(a, b, length <= 0f ? 0f : t / length);
                int2 region = Hearth.Voxels.Regions.Of((int2)math.floor(p));
                if (!seen.Add(region)) continue;
                FaunaPopulation pop = Fauna.Get(em, colony, region);
                regions = Regions(em);
                regions.Add(new WandererRegion { Region = region, Rabbits = pop.Rabbits, Deer = pop.Deer });
                pop.Rabbits = 0; pop.Deer = 0; pop.RabbitFemales = 0; pop.DeerFemales = 0;
                Fauna.Set(em, colony, pop);
            }
            // Os vizinhos do caminho mandam recado.
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Town town = em.GetComponentData<Town>(e);
                if (!town.Known) continue;
                float2 ab = b - a;
                float k = math.saturate(math.dot((float2)town.Location - a, ab) / math.max(1f, math.lengthsq(ab)));
                if (math.distance((float2)town.Location, a + ab * k) > WorldEventRules.WandererHuntReach) continue;
                ColonyLog.Post(em, $"Recado de {town.Name}: as aves fogem todas no mesmo rumo, e a caça sumiu do mato.", MessageKind.Danger);
            }
        }

        public static void Signs(EntityManager em, double now, bool newHour, bool newDay) { }

        // ------------------------------------------------------------------ o evento

        public static void Start(EntityManager em, double now)
        {
            WandererData d = Of(em);
            d.Leg = 0;
            d.InAir = true;
            d.NextHunt = now;
            Save(em, d);
            Alerts.Warn(em, $"Um segundo dragão, {d.Name}, entrou no mundo {WorldEvents.Direction(em, d.Position.xz)}. Atravessa em {WorldEventRules.WandererDays:0} dias, pousando nos pontos altos.",
                (int3)math.floor(d.Position));
        }

        /// <summary>Uma vez por segundo: a viagem (perna do dia, pouso), a caça, a luta, o sopro de quem o feriu.</summary>
        public static bool During(EntityManager em, double now)
        {
            WandererData d = Of(em);
            if (!d.Set || d.Gone) return true;
            WorldEventState w = WorldEvents.Of(em);
            double t = now - w.EventAt;
            int day = (int)(t / WorldTime.DayLength);
            if (day >= (int)WorldEventRules.WandererDays) { Leave(em, ref d, now, fled: false); Save(em, d); return true; }
            double inDay = t - day * (double)WorldTime.DayLength;
            DynamicBuffer<WandererStop> stops = Stops(em);
            float3 from = stops[math.min(day, stops.Length - 1)].At, to = stops[math.min(day + 1, stops.Length - 1)].At;
            d.Leg = day;
            bool fly = inDay < FlyHours * Hour;
            // Caído vem antes do ataque: a balista que o derruba é também a que o faz atacar.
            if (d.Grounded)
            {
                Ground(em, ref d, 1f, now);
                if (now >= d.GroundedUntil) { d.Grounded = false; d.FlightDamage = 0f; d.PassAt = math.max(d.PassAt, now + PassSeconds); }
                Save(em, d);
                return d.Gone;
            }
            if (d.Raiding) { Raid(em, ref d, now); Save(em, d); return d.Gone; }
            if (fly)
            {
                d.InAir = true;
                float f = (float)(inDay / (FlyHours * Hour));
                float3 next = math.lerp(from, to, f);
                next.y = math.max(from.y, to.y) + DragonRules.FlyHeight;
                float3 delta = next - d.Position;
                if (math.lengthsq(delta.xz) > 0.0001f) d.Heading = math.atan2(delta.x, delta.z);
                d.Position = next;
                Ballistas(em, ref d, 1f, now);
            }
            else if (day == WorldEventRules.FightDay - 1 && (!Dragon.State(em).Alive || !d.Fought))
            {
                // O terceiro dia, chegando ao vulcão: vazio, fica com o ninho; com o dono lá, a luta no ar (ninguém morre).
                if (!Dragon.State(em).Alive) { TakeNest(em, ref d, now); Save(em, d); return true; }
                d.Position = to;
                Fight(em, ref d, now);
            }
            else
            {
                d.InAir = false;
                d.Position = to;
                // A caça do dia, no pouso; de noite, dorme: é quando é atacado no chão.
                if (now >= d.NextHunt) { Hunt(em, ref d); d.NextHunt = now + WorldTime.DayLength * 0.75; }
                WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
                if (time.IsNight) Ground(em, ref d, 1f, now);
            }
            Save(em, d);
            return d.Gone;
        }

        public static void Daily(EntityManager em, double now) { }

        /// <summary>A luta no ar sobre o vulcão (cena; nenhum morre); o do vulcão fica com 50 de Ira por 5 dias.</summary>
        static void Fight(EntityManager em, ref WandererData d, double now)
        {
            d.Fought = true;
            d.VolcanoIreUntil = now + WorldEventRules.VolcanoIreDays * WorldTime.DayLength;
            DragonData v = Dragon.State(em);
            v.Ire = math.max(v.Ire, WorldEventRules.VolcanoIreAfter);
            v.LastReason = "a luta com o errante";
            Dragon.Save(em, v);
            Alerts.Warn(em, $"{d.Name} e {v.Name} se enfrentam no ar sobre o vulcão!", (int3)math.floor(d.Position));
        }

        /// <summary>
        /// O vulcão vazio: o errante fica com o ninho. Passa a ser o dragão do vulcão (o nome dele, a vida
        /// que tem), com tesouro novo e menor; o território volta a valer (orcs e lobos saem de lá).
        /// </summary>
        static void TakeNest(EntityManager em, ref WandererData d, double now)
        {
            WorldMap map = WorldEvents.Map(em);
            DragonData old = Dragon.State(em);
            float2 centre = map.Volcano.Has ? map.Volcano.Centre : old.Volcano;
            float territory = map.Volcano.Has ? map.Volcano.Territory : old.Territory;
            int3 nest = map.Volcano.Has ? map.Volcano.Nest : old.Nest;
            Dragon.SetSite(em, centre, territory, nest);
            DragonData v = Dragon.State(em);
            v.Name = d.Name;
            v.Health = math.max(d.Health, DragonRules.Health * DragonRules.FleeAt + 1f);
            v.Seen = true;
            v.LastReason = "ficou com o ninho";
            Dragon.Save(em, v);
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<DragonTreasure> t = em.GetBuffer<DragonTreasure>(colony);
            t.Clear();
            t.Add(new DragonTreasure { Item = Item.GoldBar, Count = WorldEventRules.NewGold });
            t.Add(new DragonTreasure { Item = Item.Jewel, Count = WorldEventRules.NewJewels });
            t.Add(new DragonTreasure { Item = Item.Relic, Count = WorldEventRules.NewRelics });
            t.Add(new DragonTreasure { Item = Item.IgneousCrystal, Count = WorldEventRules.NewCrystals });
            t.Add(new DragonTreasure { Item = Item.IgneousCore, Count = WorldEventRules.NewCores });
            d.TookNest = true;
            d.Gone = true;
            d.InAir = false;
            d.Position = VillagerBody.Centre(nest);
            // O território vale de novo: a patrulha orc que estava dentro dele volta (OrcPatrols escolhe fora dele).
            PatrolsLeave(em);
            Alerts.Warn(em, $"{d.Name} ficou com o ninho do vulcão: é o novo dono do território (orcs e lobos saem de lá).", (int3)math.floor(VillagerBody.Centre(nest)));
        }

        /// <summary>A patrulha orc que anda por pontos dentro do território volta para casa (as próximas escolhem fora dele).</summary>
        public static int PatrolsLeave(EntityManager em)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(PatrolParty), typeof(OrcWaypoint));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                PatrolParty p = em.GetComponentData<PatrolParty>(e);
                if (p.State == PatrolState.Home || p.State == PatrolState.Returning) continue;
                bool inside = false;
                foreach (OrcWaypoint w in em.GetBuffer<OrcWaypoint>(e)) inside |= Dragon.InTerritory(em, (float3)w.Cell);
                if (!inside) continue;
                p.State = PatrolState.Returning;
                em.SetComponentData(e, p);
                n++;
            }
            return n;
        }

        /// <summary>Vai embora (pela borda) ou foge (com 25%: 2 escamas onde estava).</summary>
        static void Leave(EntityManager em, ref WandererData d, double now, bool fled)
        {
            if (d.Gone) return;
            d.Gone = true;
            d.InAir = false;
            if (fled)
            {
                StockpileOps.Drop(em, Item.DragonScale, DragonRules.ScalesFled, (int3)math.floor(d.Position));
                Alerts.Warn(em, $"{d.Name}, ferido, fugiu do mundo.", (int3)math.floor(d.Position));
            }
            else ColonyLog.Post(em, $"{d.Name} deixou o mundo.", MessageKind.Goal);
        }

        /// <summary>A caça do dia, a até 250 do pouso: presa selvagem primeiro; depois, rebanho em cercado sem teto de pedra.</summary>
        static void Hunt(EntityManager em, ref WandererData d)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<FaunaPopulation>(colony))
            {
                DynamicBuffer<FaunaPopulation> all = em.GetBuffer<FaunaPopulation>(colony);
                for (int i = 0; i < all.Length; i++)
                {
                    FaunaPopulation p = all[i];
                    if (math.distance((float2)Hearth.Voxels.Regions.Centre(p.Region), d.Position.xz) > WorldEventRules.WandererHuntReach) continue;
                    if (p.Deer > 0) { p.Deer--; if (p.DeerFemales > p.Deer) p.DeerFemales = p.Deer; }
                    else if (p.Rabbits > 0) { p.Rabbits--; if (p.RabbitFemales > p.Rabbits) p.RabbitFemales = p.Rabbits; }
                    else continue;
                    all[i] = p;
                    return;
                }
            }
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var animals = q.ToEntityArray(Allocator.Temp);
            VoxelReader w = VoxelReader.Create(em);
            foreach (Entity a in animals)
            {
                Animal an = em.GetComponentData<Animal>(a);
                if (math.distance(an.Position.xz, d.Position.xz) > WorldEventRules.WandererHuntReach) continue;
                if (StoneRoofed(ref w, (int3)math.floor(an.Position))) continue;
                int3 at = (int3)math.floor(an.Position);
                HerdNames.Gone(em, an.KeeperId, an.Name, killed: true, at);
                ColonyLog.Post(em, $"{d.Name} levou um animal {(an.Pen == Entity.Null ? "que estava amarrado" : "do cercado")}.", MessageKind.Danger, at);
                em.DestroyEntity(a);
                return;
            }
        }

        static bool StoneRoofed(ref VoxelReader w, int3 feet)
        {
            for (int y = 2; y <= 12; y++)
            {
                ushort b = w.Block(feet + new int3(0, y, 0));
                if (b == BlockIds.Air) continue;
                return w.IsSolidBlock(b) && !Lava.Burns(b);
            }
            return false;
        }

        /// <summary>Um golpe (balista, lutador): a vida cai; ferido, vai queimar quem o feriu; com 25%, foge.</summary>
        public static void Hurt(EntityManager em, ref WandererData d, float damage, float3 from, double now)
        {
            if (!d.Set || d.Gone || damage <= 0f) return;
            d.Health = math.max(0f, d.Health - damage);
            if (d.Health <= 0f)
            {
                d.Dead = true;
                d.Gone = true;
                StockpileOps.Drop(em, Item.DragonScale, DragonRules.ScalesDead, (int3)math.floor(d.Position));
                Alerts.Warn(em, $"{d.Name} morreu.", (int3)math.floor(d.Position));
                return;
            }
            if (d.Health <= DragonRules.Health * DragonRules.FleeAt) { Leave(em, ref d, now, fled: true); return; }
            if (!d.WoundedThisFight && !d.Raiding)
            {
                d.WoundedThisFight = true;
                if (SettlementNear(em, from, out float3 target, out string name))
                {
                    d.Raiding = true;
                    d.Target = target;
                    d.Passes = 0;
                    d.PassAt = now + PassSeconds;
                    Alerts.Warn(em, $"{d.Name}, ferido, voa para {name}!", (int3)math.floor(target));
                }
            }
        }

        static bool SettlementNear(EntityManager em, float3 from, out float3 target, out string name)
        {
            target = default;
            name = "";
            float best = float.MaxValue;
            bool found = false;
            using var q = em.CreateEntityQuery(typeof(Settlement));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity s in all)
            {
                Settlement st = em.GetComponentData<Settlement>(s);
                float3 at = s == Colony.Ensure(em) && em.HasComponent<ColonyBanner>(s) ? VillagerBody.Centre(em.GetComponentData<ColonyBanner>(s).Cell) : VillagerBody.Centre(st.Centre);
                if (st.Centre.Equals(int3.zero) && s != Colony.Ensure(em)) continue;
                float d = math.distance(at.xz, from.xz);
                if (d >= best) continue;
                best = d;
                target = at;
                name = Settlements.Name(em, s);
                found = true;
            }
            return found;
        }

        /// <summary>As 3 passagens de sopro (faixa de 12 × 3) sobre quem o feriu; depois segue viagem.</summary>
        static void Raid(EntityManager em, ref WandererData d, double now)
        {
            d.InAir = true;
            d.Position = d.Target + new float3(0f, 8f, 0f);
            Ballistas(em, ref d, 1f, now);
            if (d.Gone || now < d.PassAt) return;
            float a = d.Passes * (math.PI / DragonRules.Passes);
            d.Heading = a;
            DragonSystem.Breath(em, d.Target, new float2(math.sin(a), math.cos(a)), now);
            d.Passes++;
            d.PassAt = now + PassSeconds;
            if (d.Passes < DragonRules.Passes) return;
            d.Raiding = false;
            d.WoundedThisFight = false;
            ColonyLog.Post(em, $"{d.Name} seguiu viagem depois do ataque.", MessageKind.Danger, (int3)math.floor(d.Target));
        }

        /// <summary>As balistas tripuladas ao alcance atiram nele no ar: com 120 num voo, cai por 60 s.</summary>
        static void Ballistas(EntityManager em, ref WandererData d, float dt, double now)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart), typeof(EngineCrew));
            if (q.IsEmpty) return;
            using var parts = q.ToEntityArray(Allocator.Temp);
            float damage = 0f;
            float3 from = default;
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.Ballista || !MechanicsSystem.IsBuilt(em, e)) continue;
                if (!SiegeEngines.Manned(em, p, em.GetComponentData<EngineCrew>(e), out _, out _)) continue;
                if (math.distance(SiegeEngines.Muzzle(p), d.Position) > Combat.EngineReach(PartKind.Ballista) + 8f) continue;
                damage += Combat.EngineAttack(PartKind.Ballista) * dt;
                from = (float3)p.Anchor;
            }
            if (damage > 0f) BallistaHit(em, ref d, damage, from, now);
        }

        /// <summary>O dano de balista num voo: com 120, cai por 60 s no chão embaixo dele.</summary>
        public static void BallistaHit(EntityManager em, ref WandererData d, float damage, float3 from, double now)
        {
            d.FlightDamage += damage;
            Hurt(em, ref d, damage, from, now);
            if (d.Gone) return;
            if (d.InAir && d.FlightDamage >= DragonRules.FallDamage)
            {
                d.Position = Dragon.Landing(em, d.Position, d.Raiding && math.distance(d.Position.xz, d.Target.xz) < 1f ? d.Target.y : float.NaN);
                d.InAir = false;
                d.Grounded = true;
                d.GroundedUntil = now + DragonRules.FallSeconds;
                d.NextBite = math.max(d.NextBite, now + DragonRules.GetsUpSeconds);
                d.NextBreath = math.max(d.NextBreath, now + DragonRules.GetsUpSeconds);
                Alerts.Warn(em, $"{d.Name} caiu! Por um minuto todos o alcançam.", (int3)math.floor(d.Position));
            }
        }

        /// <summary>No chão (dormindo no pouso de noite, ou caído): os lutadores ao alcance batem nele, ele morde quem está mais perto.</summary>
        static void Ground(EntityManager em, ref WandererData d, float dt, double now)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity nearest = Entity.Null;
            float nearestD = float.MaxValue;
            foreach (Entity v in all)
            {
                if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Travelling>(v)) continue;
                Villager who = em.GetComponentData<Villager>(v);
                if (who.IsTrader) continue;
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                float dist = math.distance(at, d.Position);
                if (dist < nearestD) { nearestD = dist; nearest = v; }
                if (!Combat.Fighter(em, v) || dist > Combat.Reach(who.Profession, who.IronSword) + 2f) continue;
                float attack = Combat.AttackOf(em, v, who.Profession, who.IronSword) * Pieces.GearFactor(em, v, weapon: true) + Combat.ArrowBonus(em, v) + Alchemy.AttackBonus(em, v, living: true);
                Hurt(em, ref d, Combat.Hit(attack, DragonRules.Defense) * dt, at, now);
                if (d.Gone) return;
            }
            if (nearest == Entity.Null || nearestD > DragonRules.BiteReach || now < d.NextBite) return;
            d.NextBite = now + 1.5;
            Villager hit = em.GetComponentData<Villager>(nearest);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(nearest);
            Equipment gear = em.HasComponent<Equipment>(nearest) ? em.GetComponentData<Equipment>(nearest) : default;
            n.Health -= Combat.WoundRate(DragonRules.Attack, Combat.Defense(hit.Profession, gear) * Pieces.GearFactor(em, nearest, weapon: false), hit.Stats.MaxHealth) * 1.5f;
            if (n.Health <= 0.1f) { n.Health = 0.1f; em.SetComponentData(nearest, n); Defense.KnockDown(em, nearest, now); }
            else em.SetComponentData(nearest, n);
        }

        public static void End(EntityManager em, double now)
        {
            WandererData d = Of(em);
            if (!d.Gone) { Leave(em, ref d, now, fled: false); Save(em, d); }
            // As presas voltam à metade do que eram (por 10 dias).
            Entity colony = Colony.Ensure(em);
            foreach (WandererRegion r in Regions(em))
            {
                FaunaPopulation pop = Fauna.Get(em, colony, r.Region);
                pop.Rabbits = (byte)math.max((int)pop.Rabbits, (int)(r.Rabbits * WorldEventRules.PreyShare));
                pop.Deer = (byte)math.max((int)pop.Deer, (int)(r.Deer * WorldEventRules.PreyShare));
                pop.RabbitFemales = (byte)((pop.Rabbits + 1) / 2);
                pop.DeerFemales = (byte)((pop.Deer + 1) / 2);
                Fauna.Set(em, colony, pop);
            }
            WorldEventState s = WorldEvents.Of(em);
            s.AfterEnds = now + WorldEventRules.PreyDays * WorldTime.DayLength;
            WorldEvents.Set(em, s);
        }

        /// <summary>O que ficou: 10 dias de presas pela metade nas regiões do caminho.</summary>
        public static bool Remains(EntityManager em, double now)
        {
            WorldEventState s = WorldEvents.Of(em);
            Entity colony = Colony.Ensure(em);
            if (now < s.AfterEnds)
            {
                foreach (WandererRegion r in Regions(em))
                {
                    FaunaPopulation pop = Fauna.Get(em, colony, r.Region);
                    int rabbits = (int)(r.Rabbits * WorldEventRules.PreyShare), deer = (int)(r.Deer * WorldEventRules.PreyShare);
                    if (pop.Rabbits <= rabbits && pop.Deer <= deer) continue;
                    pop.Rabbits = (byte)math.min((int)pop.Rabbits, rabbits);
                    pop.Deer = (byte)math.min((int)pop.Deer, deer);
                    pop.RabbitFemales = (byte)math.min((int)pop.RabbitFemales, (int)pop.Rabbits);
                    pop.DeerFemales = (byte)math.min((int)pop.DeerFemales, (int)pop.Deer);
                    Fauna.Set(em, colony, pop);
                }
                return false;
            }
            return true;
        }

        /// <summary>Todo segundo: o do vulcão fica com 50 de Ira pelos 5 dias depois da luta.</summary>
        public static void Watch(EntityManager em, double now)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<WandererData>(colony)) return;
            WandererData d = em.GetComponentData<WandererData>(colony);
            if (!d.Fought || now >= d.VolcanoIreUntil) return;
            DragonData v = Dragon.State(em);
            if (!v.Alive || v.Ire >= WorldEventRules.VolcanoIreAfter) return;
            v.Ire = WorldEventRules.VolcanoIreAfter;
            Dragon.Save(em, v);
        }
    }
}
