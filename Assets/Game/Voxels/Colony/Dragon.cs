using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public enum DragonState : byte
    {
        /// <summary>No ninho, sobre o tesouro (3 dias em cada 4).</summary>
        Sleeping,
        /// <summary>Voltas altas pelo território (o quarto dia).</summary>
        Flying,
        /// <summary>Irado: as passagens de sopro sobre um assentamento.</summary>
        Raiding,
        /// <summary>Caído por 60 s (balista): todos o alcançam.</summary>
        Grounded,
        /// <summary>Acordado no ninho (roubo, gente lá dentro irritando): luta no chão.</summary>
        Awake,
        Fled,
        Dead,
    }

    /// <summary>O dragão do vulcão (H4-6, Parte C): um por mundo. Dormindo é um número e um relógio;
    /// em voo, uma posição só (sem caminho no chão). Ira, rotina e território avançam uma vez por hora.</summary>
    public struct DragonData : IComponentData
    {
        public bool Set, Looked;
        public FixedString32Bytes Name;
        public float2 Volcano;
        public float Territory;
        public int3 Nest;
        public DragonState State;
        public double Since, NextFlight, FlightEnds, GroundedUntil, NextRoutine, NextBreath, NextBite;
        public float Health, Ire;
        public int Laps, Passes;
        /// <summary>O dano de balista neste voo (com 120, cai).</summary>
        public float FlightDamage;
        /// <summary>O alvo do ataque (o assentamento), e por onde o sopro passa.</summary>
        public float3 Target;
        public float3 Position;
        public float Heading;
        /// <summary>Já foi visto (o aviso da primeira vista), e se morreu ou fugiu.</summary>
        public bool Seen, Trapped;
        /// <summary>A Ira de ferir conta uma vez por luta (até ele voltar a dormir).</summary>
        public bool WoundedThisFight;
        /// <summary>Levou a oferenda ao levantar voo: não caça neste voo.</summary>
        public bool Fed;
        /// <summary>Por que a Ira mudou por último (a ficha mostra).</summary>
        public FixedString64Bytes LastReason;
        /// <summary>O que o move agora (a ficha mostra): o alvo do ataque, a presa.</summary>
        public FixedString64Bytes Doing;
        /// <summary>A Fúria Vulcânica (a segunda fase): liga uma vez, com a vida a 50%, e fica até o fim.</summary>
        public bool Fury;
        public double FurySince;
        /// <summary>Desorientado depois da queda, até tal hora: não ataca nem se vira.</summary>
        public double StunnedUntil;
        /// <summary>O ataque acabou na queda: quando levantar voo, a volta termina no ninho.</summary>
        public bool Struck;

        public bool Gone => State == DragonState.Fled || State == DragonState.Dead;
        public bool Alive => Set && !Gone;
        public bool InAir => State == DragonState.Flying || State == DragonState.Raiding;
    }

    /// <summary>Uma pilha do tesouro do dragão, no ninho.</summary>
    [InternalBufferCapacity(8)]
    public struct DragonTreasure : IBufferElementData
    {
        public Item Item;
        public int Count;
    }

    /// <summary>Quem lutou com o dragão (a marca Matador de dragão, se ele morrer).</summary>
    [InternalBufferCapacity(8)]
    public struct DragonFighter : IBufferElementData
    {
        public int Id;
    }

    /// <summary>Um animal de rebanho amarrado a um poste de oferenda (no poste): no próximo voo o dragão o leva.</summary>
    public struct OfferingTie : IComponentData
    {
        public AnimalKind Kind;
        public byte Name;
        public int KeeperId;
    }

    public static class Dragon
    {
        static readonly string[] s_names = { "Brasa-Velha", "Cinzaferro", "Ardência", "Fumegante", "Rubro", "Escamanegra", "Tormenta Rubra", "Fornalha" };

        /// <summary>A vila já conhece a região do ninho? Antes disso ninguém é convidado a roubar um tesouro de
        /// que nunca ouviu falar.</summary>
        public static bool NestKnown(EntityManager em)
        {
            DragonData d = State(em);
            return d.Set && Journeys.Known(em, Colony.Ensure(em), Regions.Of(d.Nest.xz));
        }

        /// <summary>Tests: força a rolagem de acordar ao roubar (0..1); null, sorteia.</summary>
        public static float? ForcedRoll;

        public static double Hour => WorldTime.DayLength / 24.0;

        public static DragonData State(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            DragonData d = em.HasComponent<DragonData>(colony) ? em.GetComponentData<DragonData>(colony) : default;
            if (d.Set || d.Looked) return d;
            using var q = em.CreateEntityQuery(typeof(WorldMapData), typeof(VoxelWorldConfig));
            if (q.IsEmpty) return d;
            VolcanoSite site = q.GetSingleton<WorldMapData>().Map.Volcano;
            if (!site.Has) { d.Looked = true; Save(em, d); return d; }
            ulong seed = q.GetSingleton<VoxelWorldConfig>().Seed;
            SetSite(em, site.Centre, site.Territory, site.Nest, (uint)seed);
            return em.GetComponentData<DragonData>(colony);
        }

        public static void Save(EntityManager em, in DragonData d)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<DragonData>(colony)) em.SetComponentData(colony, d);
            else em.AddComponentData(colony, d);
        }

        /// <summary>Tests and tools: o vulcão e o ninho sem a planta do mundo. O dragão dorme, com o tesouro inteiro.</summary>
        public static void SetSite(EntityManager em, float2 volcano, float territory, int3 nest, uint seed = 1)
        {
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            var d = new DragonData
            {
                Set = true, Volcano = volcano, Territory = territory, Nest = nest, State = DragonState.Sleeping, Since = now,
                Health = DragonRules.Health, Position = VillagerBody.Centre(nest), NextRoutine = now + Hour,
            };
            d.Name = s_names[(int)(math.hash(new uint2(seed, 0xD2A6u)) % (uint)s_names.Length)];
            d.NextFlight = NextFlightAfter(now, d.Ire);
            Save(em, d);
            DynamicBuffer<DragonTreasure> t = em.HasBuffer<DragonTreasure>(colony) ? em.GetBuffer<DragonTreasure>(colony) : em.AddBuffer<DragonTreasure>(colony);
            t.Clear();
            t.Add(new DragonTreasure { Item = Item.GoldBar, Count = DragonRules.TreasureGold });
            t.Add(new DragonTreasure { Item = Item.Jewel, Count = DragonRules.TreasureJewels });
            t.Add(new DragonTreasure { Item = Item.Relic, Count = DragonRules.TreasureRelics });
            t.Add(new DragonTreasure { Item = Item.IgneousCrystal, Count = DragonRules.TreasureCrystals });
            t.Add(new DragonTreasure { Item = Item.IgneousCore, Count = DragonRules.TreasureCores });
            if (!em.HasBuffer<DragonFighter>(colony)) em.AddBuffer<DragonFighter>(colony);
            // Um dragão novo no ninho (o errante de H4-7 que fica com ele) começa sem a fúria do outro.
            DragonFury.Reset(em);
        }

        /// <summary>O próximo voo: o meio-dia do próximo quarto dia (com Ira 90 ou mais, o do dia seguinte).</summary>
        public static double NextFlightAfter(double now, float ire)
        {
            int day = (int)(now / WorldTime.DayLength) + 1;
            for (int d = day; d < day + DragonRules.CycleDays + 1; d++)
            {
                bool flies = ire >= DragonRules.FuriousAt || d % DragonRules.CycleDays == 0;
                double at = (d - 1) * (double)WorldTime.DayLength + 12.0 * Hour;
                if (flies && at > now) return at;
            }
            return now + DragonRules.CycleDays * WorldTime.DayLength;
        }

        public static bool InTerritory(in DragonData d, float2 xz) => d.Alive && math.distance(xz, d.Volcano) <= d.Territory;

        /// <summary>O ponto está no território de um dragão vivo (orcs não entram, lobos não se instalam).</summary>
        public static bool InTerritory(EntityManager em, float3 at)
        {
            // Só lê (sem mudança de estrutura: quem pergunta pode estar segurando um buffer).
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<DragonData>(colony)) return InTerritory(em.GetComponentData<DragonData>(colony), at.xz);
            VolcanoSite site = Heat.VolcanoOf(em);
            return site.Has && math.distance(at.xz, site.Centre) <= site.Territory;
        }

        public static TreasureCount Treasure(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            var c = new TreasureCount();
            if (!em.HasBuffer<DragonTreasure>(colony)) return c;
            foreach (DragonTreasure t in em.GetBuffer<DragonTreasure>(colony)) c.Pieces += t.Count;
            return c;
        }

        public struct TreasureCount { public int Pieces; }

        public static void AddIre(EntityManager em, float amount, string why)
        {
            if (!em.HasComponent<DragonData>(Colony.Ensure(em))) return; // sem dragão posto (o sistema dele o põe)
            DragonData d = State(em);
            if (!d.Alive) return;
            d.Ire = math.clamp(d.Ire + amount, 0f, DragonRules.MaxIre);
            d.LastReason = why;
            if (d.Ire >= DragonRules.FuriousAt) d.NextFlight = math.min(d.NextFlight, NextFlightAfter(em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds, d.Ire));
            Save(em, d);
        }

        /// <summary>Um cristal ígneo minerado: Ira +10 (chamado da mineração).</summary>
        public static void CrystalMined(EntityManager em) => AddIre(em, DragonRules.IreCrystal, "minerar cristal ígneo");

        /// <summary>Um elemental de fogo morto: Ira +5.</summary>
        public static void ElementalKilled(EntityManager em) => AddIre(em, DragonRules.IreElemental, "matar um elemental de fogo");

        /// <summary>
        /// Uma peça tirada do tesouro: Ira +30; dormindo, 15% de chance de acordá-lo (então, com
        /// gente no ninho, ele ataca na hora e a Ira vai a 100). False sem tesouro.
        /// </summary>
        public static bool Steal(EntityManager em, out Item item, out bool woke, ref Random random)
        {
            item = default;
            woke = false;
            Entity colony = Colony.Ensure(em);
            DragonData d = State(em);
            if (!em.HasBuffer<DragonTreasure>(colony)) return false;
            DynamicBuffer<DragonTreasure> t = em.GetBuffer<DragonTreasure>(colony);
            int k = -1;
            for (int i = 0; i < t.Length; i++) if (t[i].Count > 0) { k = i; break; }
            if (k < 0) return false;
            DragonTreasure pile = t[k];
            item = pile.Item;
            pile.Count--;
            t[k] = pile;
            if (!d.Alive) return true;
            d.Ire = math.min(DragonRules.MaxIre, d.Ire + DragonRules.IreTreasure);
            d.LastReason = "tirar algo do tesouro";
            if (d.State == DragonState.Sleeping)
            {
                float roll = ForcedRoll ?? random.NextFloat();
                if (roll < DragonRules.WakeChance)
                {
                    woke = true;
                    d.State = DragonState.Awake;
                    d.Since = em.GetComponentData<WorldTime>(colony).Seconds;
                    d.Ire = DragonRules.MaxIre;
                    d.LastReason = "acordou com gente no ninho";
                    d.Doing = "acordado no ninho, atacando";
                }
            }
            Save(em, d);
            if (woke) Alerts.Warn(em, $"{d.Name} acordou com gente no ninho!", d.Nest);
            return true;
        }

        /// <summary>
        /// Onde para o dragão que cai de `at`: o chão embaixo dele. Sobre um assentamento, `level` é a altura do
        /// chão atacado, e ele escorrega até 8 blocos para não ficar em cima de um telhado, fora do alcance de todos.
        /// (Sem descer, ele "caía" 8 blocos acima do chão, e nenhuma espada chegava nele.)
        /// </summary>
        public static float3 Landing(EntityManager em, float3 at, float level)
        {
            VoxelReader w = VoxelReader.Create(em);
            bool known = !float.IsNaN(level);
            for (int ring = 0; ring <= (known ? 8 : 0); ring++)
                for (int x = -ring; x <= ring; x++)
                    for (int z = -ring; z <= ring; z++)
                    {
                        if (math.max(math.abs(x), math.abs(z)) != ring) continue;
                        float3 p = at + new float3(x, 0f, z);
                        if (Under(ref w, ref p) && (!known || math.abs(p.y - level) <= 2f)) return p;
                    }
            if (known) return new float3(at.x, level, at.z);
            using var world = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (world.IsEmpty) return at;
            return new float3(at.x, TerrainGenerator.Column((int)math.floor(at.x), (int)math.floor(at.z), VoxelWorldBootstrap.TerrainContextOf(em)).Surface + 1, at.z);
        }

        /// <summary>Desce o ponto até o primeiro chão (árvore não segura um dragão). False se não há nada carregado.</summary>
        static bool Under(ref VoxelReader w, ref float3 at)
        {
            var c = (int3)math.floor(at);
            for (int end = c.y - 200; c.y > end; c.y--)
            {
                if (!w.IsLoaded(c)) return false;
                if (!w.IsSolid(c) || w.Block(c) is BlockIds.Log or BlockIds.OakLeaves or BlockIds.PineLeaves or BlockIds.AncientLeaves or BlockIds.WillowLeaves) continue;
                at.y = c.y + 1;
                return true;
            }
            return false;
        }

        /// <summary>
        /// O dano de balista num voo: com 120, ele cai por 60 s onde está (todos o alcançam).
        /// O ferimento conta para a Ira uma vez por luta.
        /// </summary>
        public static void BallistaHit(EntityManager em, float damage)
        {
            DragonData d = State(em);
            if (!d.Alive) return;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            Hurt(em, ref d, damage, now);
            if (d.Gone) { Save(em, d); return; }
            if (d.InAir)
            {
                d.FlightDamage += damage;
                if (d.FlightDamage >= DragonRules.FallDamage)
                {
                    d.Position = Landing(em, d.Position, d.State == DragonState.Raiding ? d.Target.y : float.NaN);
                    d.State = DragonState.Grounded;
                    d.GroundedUntil = now + DragonRules.FallSeconds;
                    // Enquanto cai e se levanta não morde nem sopra (na Fúria, os especiais já têm o aviso deles).
                    d.NextBite = math.max(d.NextBite, now + DragonRules.GetsUpSeconds);
                    if (!d.Fury) d.NextBreath = math.max(d.NextBreath, now + DragonRules.GetsUpSeconds);
                    d.Doing = "caído";
                    Save(em, d);
                    Alerts.Warn(em, $"{d.Name} caiu! Por um minuto todos o alcançam.", (int3)math.floor(d.Position));
                    return;
                }
            }
            Save(em, d);
        }

        /// <summary>Um golpe (balista, catapulta, arqueiro, lutador): a vida cai, a Ira sobe uma vez por luta;
        /// com 25% ele foge (ou morre, se preso).</summary>
        public static void Hurt(EntityManager em, ref DragonData d, float damage, double now)
        {
            if (!d.Alive || damage <= 0f) return;
            d.Health = math.max(0f, d.Health - damage);
            if (!d.WoundedThisFight)
            {
                d.WoundedThisFight = true;
                d.Ire = math.min(DragonRules.MaxIre, d.Ire + DragonRules.IreWounded);
                d.LastReason = "ferido";
            }
            if (d.Health <= DragonRules.Health * DragonRules.FleeAt && !d.Trapped) Vanquish(em, ref d, died: false);
            else if (d.Health <= 0f) Vanquish(em, ref d, died: true);
            // A segunda fase: pela vida, uma vez (a Ira não entra).
            DragonFury.Check(em, ref d, now);
        }

        public static void Hurt(EntityManager em, float damage)
        {
            DragonData d = State(em);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            Hurt(em, ref d, damage, now);
            Save(em, d);
        }

        /// <summary>
        /// Vencido: morto (8 escamas e o crânio, "A vila venceu o dragão" a todos, a marca a quem lutou)
        /// ou posto para fugir (2 escamas, sem crânio). O território acaba; o tesouro fica no ninho.
        /// </summary>
        public static void Vanquish(EntityManager em, ref DragonData d, bool died)
        {
            if (d.Gone) return;
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            int3 at = (int3)math.floor(d.Position);
            d.State = died ? DragonState.Dead : DragonState.Fled;
            d.Since = now;
            d.Doing = died ? "morto" : "fugiu para sempre";
            StockpileOps.Drop(em, Item.DragonScale, died ? DragonRules.ScalesDead : DragonRules.ScalesFled, at);
            if (died)
            {
                StockpileOps.Drop(em, Item.DragonSkull, 1, at);
                using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
                using var all = q.ToEntityArray(Allocator.Temp);
                var fought = new HashSet<int>();
                if (em.HasBuffer<DragonFighter>(colony))
                    foreach (DragonFighter f in em.GetBuffer<DragonFighter>(colony)) fought.Add(f.Id);
                foreach (Entity v in all)
                {
                    if (em.GetComponentData<Villager>(v).IsTrader) continue;
                    Thoughts.Add(em, v, ThoughtKind.DragonSlain, now);
                    if (fought.Contains(em.GetComponentData<Villager>(v).Id)) Marks.Give(em, v, VillagerMark.DragonSlayer);
                }
            }
            Save(em, d);
            ColonyLog.Post(em, died ? $"{d.Name} morreu. Vencemos o dragão!" : $"{d.Name} fugiu e deixou o mundo para sempre.", MessageKind.Goal, at);
            Alerts.Warn(em, died ? $"{d.Name} morreu: o território é livre; o tesouro está no ninho." : $"{d.Name} fugiu: o território é livre; o tesouro está no ninho.", at);
        }

        /// <summary>Quem lutou com ele (para a marca).</summary>
        public static void Fought(EntityManager em, int villagerId)
        {
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<DragonFighter> f = em.HasBuffer<DragonFighter>(colony) ? em.GetBuffer<DragonFighter>(colony) : em.AddBuffer<DragonFighter>(colony);
            foreach (DragonFighter x in f) if (x.Id == villagerId) return;
            f.Add(new DragonFighter { Id = villagerId });
        }

        public static string StateName(in DragonData d) => d.State switch
        {
            DragonState.Sleeping => "dormindo no ninho",
            DragonState.Flying => "voando pelo território",
            DragonState.Raiding => "atacando",
            DragonState.Grounded => "caído",
            DragonState.Awake => "acordado no ninho",
            DragonState.Fled => "fugiu",
            _ => "morto",
        };

        /// <summary>Quem leva este animal ainda o está levando (a ordem de pé, e ele na vila).</summary>
        public static bool StillLeading(EntityManager em, Entity by, Entity animal) =>
            em.Exists(by) && em.HasComponent<TieOrder>(by) && em.GetComponentData<TieOrder>(by).Animal == animal
            && !em.HasComponent<Captive>(by) && !em.HasComponent<Travelling>(by);

        /// <summary>Alguém já está levando um animal a este poste.</summary>
        public static bool BeingLed(EntityManager em, Entity post)
        {
            using var q = em.CreateEntityQuery(typeof(TieOrder));
            using var all = q.ToComponentDataArray<TieOrder>(Allocator.Temp);
            foreach (TieOrder o in all) if (o.Post == post) return true;
            return false;
        }

        /// <summary>O poste aceita um animal agora.</summary>
        public static bool CanTie(EntityManager em, Entity post, out string why)
        {
            why = null;
            if (!em.Exists(post) || em.GetComponentData<MechanicalPart>(post).Kind != PartKind.OfferingPost) { why = "não é um poste de oferenda"; return false; }
            if (!MechanicsSystem.IsBuilt(em, post)) { why = "o poste ainda não está pronto"; return false; }
            if (em.HasComponent<OfferingTie>(post)) { why = "já há um animal amarrado"; return false; }
            return true;
        }

        /// <summary>O animal de cercado mais perto do poste, livre (nem no arado, nem na carroça, nem já levado).</summary>
        public static Entity NearestOffering(EntityManager em, Entity post)
        {
            int3 at = em.GetComponentData<MechanicalPart>(post).Anchor;
            using var q = em.CreateEntityQuery(typeof(Animal));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            foreach (Entity a in all)
            {
                Animal an = em.GetComponentData<Animal>(a);
                if (an.Yoke != Entity.Null || !em.Exists(an.Pen) || (an.IsOx && an.Use == OxUse.Cart)) continue;
                float dist = math.distance(an.Position, (float3)at);
                if (dist < bestD) { bestD = dist; best = a; }
            }
            return best;
        }

        /// <summary>Amarra no poste o animal que chegou até ele.</summary>
        public static bool TieOffering(EntityManager em, Entity post, Entity best, out string why)
        {
            if (!CanTie(em, post, out why)) return false;
            if (!em.Exists(best) || !em.HasComponent<Animal>(best)) { why = "não há animal de rebanho"; return false; }
            Animal animal = em.GetComponentData<Animal>(best);
            em.AddComponentData(post, new OfferingTie { Kind = animal.Kind, Name = animal.Name, KeeperId = animal.KeeperId });
            em.DestroyEntity(best);
            return true;
        }
    }

    /// <summary>
    /// A vida do dragão: dorme 3 dias e voa no quarto (2 ou 3 voltas pelo território); no fim do voo
    /// leva a oferenda, ou caça (presa selvagem a até 150 do vulcão; sem ela, um animal de
    /// cercado sem teto de pedra; sem nada, Ira +5); irado, ataca o assentamento mais perto com 3
    /// passagens de sopro. A balista o derruba; caído ou no ninho, morde, varre com a cauda e
    /// sopra; com 25% foge. Barato dormindo: uma conta por hora.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class DragonSystem : SystemBase
    {
        Random _random = new Random(0xD2A60Bu);
        /// <summary>Segundos de jogo entre uma passagem de sopro e a seguinte.</summary>
        const double PassSeconds = 15.0;

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            DragonData d = Dragon.State(em);
            if (!d.Set) return;
            // A fúria: o rastro e a intimidação apagam no prazo (mesmo depois de ele ir embora).
            DragonFury.Upkeep(em, dt, now);
            if (d.Gone) { if (DragonFury.Preparing(em)) DragonFury.Specials(em, ref d, now); return; }

            if (now >= d.NextRoutine) { Routine(em, ref d, now); d.NextRoutine = now + Dragon.Hour * DragonRules.RoutineHours; }
            switch (d.State)
            {
                case DragonState.Sleeping:
                    d.Position = VillagerBody.Centre(d.Nest);
                    // Na fúria, a decolagem abre as asas antes (o aviso) e empurra quem está perto.
                    if (now >= d.NextFlight && DragonFury.TakeOff(em, ref d, now)) TakeOff(em, ref d, now);
                    break;
                case DragonState.Flying:
                    Circle(ref d, now);
                    Caravans(em, d, dt);
                    Ballistas(em, ref d, dt);
                    if (d.Gone) break;
                    if (d.State == DragonState.Flying && now >= d.FlightEnds) EndOfFlight(em, ref d, now);
                    break;
                case DragonState.Raiding:
                    Raid(em, ref d, now);
                    if (!d.Gone && d.State == DragonState.Raiding) Ballistas(em, ref d, dt);
                    break;
                case DragonState.Grounded:
                    GroundFight(em, ref d, dt, now);
                    // Caído não decola antes do prazo (nem abre as asas); na fúria, o empurrão vem na decolagem.
                    if (!d.Gone && d.State == DragonState.Grounded && now >= d.GroundedUntil && DragonFury.TakeOff(em, ref d, now))
                    {
                        d.State = DragonState.Flying;
                        d.FlightDamage = 0f;
                        d.FlightEnds = math.max(d.FlightEnds, now + Dragon.Hour * DragonRules.LapHours);
                        d.Doing = "levantou voo";
                    }
                    break;
                case DragonState.Awake:
                    d.Position = VillagerBody.Centre(d.Nest);
                    d.Trapped = d.Trapped || NestSealed(em);
                    GroundFight(em, ref d, dt, now);
                    if (!d.Gone && d.State == DragonState.Awake && PeopleIn(em, d, nestOnly: true) == 0 && now - d.Since > 30.0) Sleep(ref d, now);
                    break;
            }
            // Os especiais da fúria (a preparação, o efeito, o próximo), depois do estado.
            if (!d.Gone) DragonFury.Specials(em, ref d, now);
            Dragon.Save(em, d);
        }

        /// <summary>Uma vez por hora: a Ira cai (5 por dia) e sobe pelo que a irrita; dormindo, cura 5% por dia.</summary>
        void Routine(EntityManager em, ref DragonData d, double now)
        {
            float hours = (float)(DragonRules.RoutineHours);
            float ire = -DragonRules.IreFallPerDay / 24f * hours;
            int visitors = PeopleIn(em, d, nestOnly: false);
            if (visitors > 0) { ire += DragonRules.IreVisitorPerHour * visitors * hours; d.LastReason = "gente na cratera ou no ninho"; }
            if (CrowdedSettlementInTerritory(em, d)) { ire += DragonRules.IreTownPerDay / 24f * hours; }
            d.Ire = math.clamp(d.Ire + ire, 0f, DragonRules.MaxIre);
            if (d.State == DragonState.Sleeping)
                d.Health = math.min(DragonRules.Health, d.Health + DragonRules.Health * DragonRules.SleepMendPerDay / 24f * hours);
            if (d.Ire >= DragonRules.FuriousAt) d.NextFlight = math.min(d.NextFlight, Dragon.NextFlightAfter(now, d.Ire));
        }

        /// <summary>Aldeões dentro da cratera ou do ninho (com o ninho só, os do ninho).</summary>
        static int PeopleIn(EntityManager em, in DragonData d, bool nestOnly)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            VolcanoSite site = Heat.VolcanoOf(em);
            int n = 0;
            foreach (Entity v in all)
            {
                if (em.HasComponent<Travelling>(v)) continue;
                int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
                bool inNest = site.Has ? VolcanoShape.InNest(site, feet) : math.distance((float3)feet, (float3)d.Nest) <= VolcanoRules.NestRadius && math.abs(feet.y - d.Nest.y) <= VolcanoRules.NestHeight;
                bool inCrater = site.Has && VolcanoShape.InCrater(site, feet);
                if (inNest || (!nestOnly && inCrater)) n++;
            }
            return n;
        }

        static bool CrowdedSettlementInTerritory(EntityManager em, in DragonData d)
        {
            var count = new Dictionary<Entity, int>();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Villager>(v).IsTrader) continue;
                if (!Dragon.InTerritory(d, em.GetComponentData<VillagerBody>(v).Position.xz)) continue;
                Entity home = Settlements.HomeOf(em, v);
                count.TryGetValue(home, out int c);
                count[home] = c + 1;
            }
            foreach (int c in count.Values) if (c > DragonRules.TownPeople) return true;
            return false;
        }

        void TakeOff(EntityManager em, ref DragonData d, double now)
        {
            d.State = DragonState.Flying;
            d.Since = now;
            d.Laps = DragonRules.LapsMin + (int)(math.hash(new uint2((uint)(now / WorldTime.DayLength), 0x1A95u)) % (uint)(DragonRules.LapsMax - DragonRules.LapsMin + 1));
            d.FlightEnds = now + d.Laps * DragonRules.LapHours * Dragon.Hour;
            d.FlightDamage = 0f;
            d.Struck = false;
            d.Doing = "voando pelo território";
            // A oferenda amarrada no poste: leva-a já no voo (a Ira cai antes do fim do voo).
            d.Fed = TakeOffering(em, ref d);
            if (!d.Seen)
            {
                d.Seen = true;
                Alerts.Warn(em, $"Um dragão no céu: {d.Name}, dono do vulcão e de tudo em volta.", (int3)math.floor(d.Position));
            }
        }

        void Circle(ref DragonData d, double now)
        {
            double t = (now - d.Since) / (DragonRules.LapHours * Dragon.Hour);
            float a = (float)(t * 2.0 * math.PI);
            float r = d.Territory * 0.7f;
            float3 next = new float3(d.Volcano.x + math.cos(a) * r, d.Nest.y + DragonRules.FlyHeight + 60f, d.Volcano.y + math.sin(a) * r);
            float3 delta = next - d.Position;
            if (math.lengthsq(delta.xz) > 0.0001f) d.Heading = math.atan2(delta.x, delta.z);
            d.Position = next;
        }

        void EndOfFlight(EntityManager em, ref DragonData d, double now)
        {
            if (d.Struck) { EndRaid(em, ref d, now); return; }
            if (d.Ire >= DragonRules.AngryAt)
            {
                if (RaidTarget(em, d, out float3 target, out string name))
                {
                    d.State = DragonState.Raiding;
                    d.Since = now;
                    d.Passes = 0;
                    d.Target = target;
                    d.Doing = "irado, a caminho de " + name;
                    Alerts.Warn(em, $"{d.Name}, irado, voa para {name}!", (int3)math.floor(target));
                    return;
                }
                // Nenhum assentamento ao alcance: o poste de oferenda mais perto queima, e a Ira cai 30.
                BurnNearestPost(em, d, now);
                d.Ire = math.max(0f, d.Ire - DragonRules.IreAfterAttack);
                Sleep(ref d, now);
                return;
            }
            if (!d.Fed) Hunt(em, ref d);
            Sleep(ref d, now);
        }

        static void Sleep(ref DragonData d, double now)
        {
            d.State = DragonState.Sleeping;
            d.Since = now;
            d.Position = VillagerBody.Centre(d.Nest);
            d.WoundedThisFight = false;
            d.FlightDamage = 0f;
            d.NextFlight = Dragon.NextFlightAfter(now, d.Ire);
            d.Doing = "dormindo sobre o tesouro";
        }

        /// <summary>A refeição do voo: a oferenda; ou uma presa selvagem a até 150 do vulcão; ou um
        /// animal de cercado do território sem teto de pedra; sem nada, a Ira sobe 5.</summary>
        /// <summary>A oferenda amarrada num poste do território: ele a leva, e a Ira cai 20.</summary>
        static bool TakeOffering(EntityManager em, ref DragonData d)
        {
            using var q = em.CreateEntityQuery(typeof(OfferingTie), typeof(MechanicalPart));
            using var posts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity post in posts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(post);
                if (!Dragon.InTerritory(d, ((float3)p.Anchor).xz)) continue;
                OfferingTie tie = em.GetComponentData<OfferingTie>(post);
                em.RemoveComponent<OfferingTie>(post);
                d.Ire = math.max(0f, d.Ire - DragonRules.IreOffering);
                d.LastReason = "a oferenda";
                HerdNames.Gone(em, tie.KeeperId, tie.Name, killed: true, p.Anchor);
                ColonyLog.Post(em, $"{d.Name} levou a oferenda do poste. A Ira dele caiu.", MessageKind.Goal, p.Anchor);
                return true;
            }
            return false;
        }

        public void Hunt(EntityManager em, ref DragonData d)
        {
            Entity colony = Colony.Ensure(em);
            // Presa selvagem a até 150 blocos do vulcão (as populações por região).
            if (em.HasBuffer<FaunaPopulation>(colony))
            {
                DynamicBuffer<FaunaPopulation> all = em.GetBuffer<FaunaPopulation>(colony);
                for (int i = 0; i < all.Length; i++)
                {
                    FaunaPopulation p = all[i];
                    if (math.distance((float2)Regions.Centre(p.Region), d.Volcano) > DragonRules.HuntReach) continue;
                    if (p.Deer > 0) { p.Deer--; if (p.DeerFemales > p.Deer) p.DeerFemales = p.Deer; }
                    else if (p.Rabbits > 0) { p.Rabbits--; if (p.RabbitFemales > p.Rabbits) p.RabbitFemales = p.Rabbits; }
                    else continue;
                    all[i] = p;
                    d.Doing = "caçou no território";
                    return;
                }
            }
            // Um animal de cercado do território, se o cercado não tem teto de pedra.
            using (var q = em.CreateEntityQuery(typeof(Animal)))
            using (var animals = q.ToEntityArray(Allocator.Temp))
            {
                VoxelReader w = VoxelReader.Create(em);
                foreach (Entity a in animals)
                {
                    Animal an = em.GetComponentData<Animal>(a);
                    if (!Dragon.InTerritory(d, an.Position.xz)) continue;
                    if (an.IsOx && an.Use == OxUse.Cart && Carts.OxCart(em, a) != Entity.Null) continue; // está com a carroça dele (TakeOx)
                    if (StoneRoofed(ref w, (int3)math.floor(an.Position))) continue;
                    int3 at = (int3)math.floor(an.Position);
                    HerdNames.Gone(em, an.KeeperId, an.Name, killed: true, at);
                    ColonyLog.Post(em, $"{d.Name} levou um animal {(an.Pen == Entity.Null ? "que estava amarrado" : "do cercado")}.", MessageKind.Danger, at);
                    em.DestroyEntity(a);
                    d.Doing = "levou um animal do cercado";
                    return;
                }
            }
            if (TakeOx(em, d)) { d.Doing = "levou o boi de uma carroça"; return; }
            d.Ire = math.min(DragonRules.MaxIre, d.Ire + DragonRules.HungryIre);
            d.LastReason = "ficou sem comer";
            d.Doing = "voltou sem caça";
        }

        /// <summary>Algo de pedra (sólido que não queima) por cima: o teto que o dragão não atravessa.</summary>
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

        /// <summary>O assentamento do jogador mais perto do vulcão no território, ou a até 150 além dele.</summary>
        static bool RaidTarget(EntityManager em, in DragonData d, out float3 target, out string name)
        {
            target = default;
            name = "";
            float best = d.Territory + DragonRules.AttackBeyond;
            bool found = false;
            using var q = em.CreateEntityQuery(typeof(Settlement));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity s in all)
            {
                float3 at = SettlementCentre(em, s);
                if (at.Equals(float3.zero)) continue;
                float dist = math.distance(at.xz, d.Volcano);
                if (dist > best) continue;
                best = dist;
                target = at;
                name = Settlements.Name(em, s);
                found = true;
            }
            return found;
        }

        static float3 SettlementCentre(EntityManager em, Entity s)
        {
            if (s == Colony.Ensure(em) && em.HasComponent<ColonyBanner>(s)) return VillagerBody.Centre(em.GetComponentData<ColonyBanner>(s).Cell);
            int3 c = em.GetComponentData<Settlement>(s).Centre;
            return c.Equals(int3.zero) ? float3.zero : VillagerBody.Centre(c);
        }

        void Raid(EntityManager em, ref DragonData d, double now)
        {
            float3 over = d.Target + new float3(0f, 8f, 0f);
            d.Position = over;
            if (d.Fury)
            {
                // Na fúria, as passagens (e a queda e o magma) são especiais com aviso (DragonFury);
                // depois da última, e sem nada em preparação, ele volta.
                if (d.Passes < DragonFuryRules.FuryPasses || DragonFury.Preparing(em)) return;
                EndRaid(em, ref d, now);
                return;
            }
            if (now - d.Since < (d.Passes + 1) * PassSeconds) return;
            // Uma passagem: o sopro numa faixa de 12 × 3, cada vez num sentido.
            float a = d.Passes * (math.PI / DragonRules.Passes) + (float)(math.hash(new uint2((uint)d.Target.x, (uint)d.Target.z)) % 628u) / 100f;
            d.Heading = a;
            Breath(em, d.Target, new float2(math.sin(a), math.cos(a)), now);
            d.Passes++;
            if (d.Passes < DragonRules.Passes) return;
            EndRaid(em, ref d, now);
        }

        static void EndRaid(EntityManager em, ref DragonData d, double now)
        {
            d.Ire = math.max(0f, d.Ire - DragonRules.IreAfterAttack);
            d.LastReason = "atacou";
            d.Struck = false;
            ColonyLog.Post(em, $"{d.Name} voltou ao ninho depois do ataque.", MessageKind.Danger, (int3)math.floor(d.Target));
            Sleep(ref d, now);
        }

        /// <summary>
        /// O sopro: queima a madeira numa faixa de 12 × 3 (blocos e peças) e tira 40% da vida de quem
        /// está nela (a armadura de escamas, metade). Público para os testes.
        /// </summary>
        public static int Breath(EntityManager em, float3 centre, float2 along, double now)
        {
            VoxelReader w = VoxelReader.Create(em);
            float2 side = new float2(-along.y, along.x);
            int ignited = 0;
            int3 c = (int3)math.floor(centre);
            // As colunas da faixa uma vez cada (sem conjunto gerenciado: o quadro do sopro não aloca).
            var columns = new NativeHashSet<int2>(128, Allocator.Temp);
            for (float u = -DragonRules.BreathLength / 2f; u <= DragonRules.BreathLength / 2f; u += 0.5f)
            for (float s = -DragonRules.BreathWidth / 2f; s <= DragonRules.BreathWidth / 2f; s += 0.5f)
                columns.Add((int2)math.floor(centre.xz + along * u + side * s));
            foreach (int2 col in columns)
                for (int y = -4; y <= 12; y++)
                {
                    var cell = new int3(col.x, c.y + y, col.y);
                    if (!Lava.Burns(w.Block(cell))) continue;
                    Lava.Request(em, new LavaRequest { Voxel = cell, Kind = LavaRequestKind.Ignite });
                    ignited++;
                }
            columns.Dispose();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>(), ComponentType.Exclude<BurningPart>()))
            using (var entities = q.ToEntityArray(Allocator.Temp))
            using (var parts = q.ToComponentDataArray<MechanicalPart>(Allocator.Temp))
            {
                var hits = new NativeList<Entity>(32, Allocator.Temp);
                for (int i = 0; i < parts.Length; i++)
                {
                    MechanicalPart p = parts[i];
                    if (!InStrip(centre, along, (float3)p.Anchor + 0.5f) || !Fire.Wooden(p)) continue;
                    // Balista sobre pedra, atrás de mureta de pedra, resiste.
                    if (p.Kind == PartKind.Ballista && Sheltered(ref w, p.Anchor)) continue;
                    hits.Add(entities[i]);
                }
                Fire.Burn(em, hits.AsArray(), now);
                ignited += hits.Length;
                hits.Dispose();
            }
            BreathOnCarts(em, centre, along, now);
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    VillagerBody b = em.GetComponentData<VillagerBody>(v);
                    if (em.HasComponent<Travelling>(v) || !InStrip(centre, along, b.Position)) continue;
                    if (Nav.IsSheltered(ref w, b.Feet)) continue; // atrás de muro, sob teto
                    bool scales = em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).Scales;
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Health = math.max(0f, n.Health - DragonRules.BreathHurt * (scales ? 0.5f : 1f));
                    em.SetComponentData(v, n);
                    Thoughts.Add(em, v, ThoughtKind.DragonFire, now);
                    if (n.Health <= 0.02f) Defense.KnockDown(em, v, now);
                }
            return ignited;
        }

        static bool InStrip(float3 centre, float2 along, float3 at)
        {
            float2 rel = at.xz - centre.xz;
            float u = math.dot(rel, along), s = math.dot(rel, new float2(-along.y, along.x));
            return math.abs(u) <= DragonRules.BreathLength / 2f + 0.5f && math.abs(s) <= DragonRules.BreathWidth / 2f + 0.5f && math.abs(at.y - centre.y) <= 12f;
        }

        /// <summary>Uma balista montada sobre pedra e com mureta de pedra em volta.</summary>
        static bool Sheltered(ref VoxelReader w, int3 anchor)
        {
            if (Lava.Burns(w.Block(anchor - new int3(0, 1, 0))) || !w.IsSolid(anchor - new int3(0, 1, 0))) return false;
            int walls = 0;
            for (int x = -1; x <= 2; x++)
            for (int z = -1; z <= 2; z++)
            {
                if (x >= 0 && x <= 1 && z >= 0 && z <= 1) continue;
                ushort b = w.Block(anchor + new int3(x, 0, z));
                if (w.IsSolidBlock(b) && !Lava.Burns(b)) walls++;
            }
            return walls >= 6;
        }

        static void BurnNearestPost(EntityManager em, in DragonData d, double now)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.OfferingPost) continue;
                float dist = math.distance(((float3)p.Anchor).xz, d.Volcano);
                if (dist < bestD) { bestD = dist; best = e; }
            }
            if (best != Entity.Null && !em.HasComponent<BurningPart>(best)) em.AddComponentData(best, new BurningPart { Until = now + LavaRules.BurnSeconds });
        }

        /// <summary>As balistas tripuladas ao alcance atiram nele no ar: com 120 num voo, cai.</summary>
        void Ballistas(EntityManager em, ref DragonData d, float dt)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart), typeof(EngineCrew));
            if (q.IsEmpty) return;
            using var parts = q.ToEntityArray(Allocator.Temp);
            float damage = 0f;
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.Ballista || !MechanicsSystem.IsBuilt(em, e)) continue;
                if (!SiegeEngines.Manned(em, p, em.GetComponentData<EngineCrew>(e), out _, out Entity shooter)) continue;
                if (math.distance(SiegeEngines.Muzzle(p), d.Position) > Combat.EngineReach(PartKind.Ballista) + 8f) continue;
                damage += Combat.EngineAttack(PartKind.Ballista) * dt;
                if (shooter != Entity.Null) Dragon.Fought(em, em.GetComponentData<Villager>(shooter).Id);
            }
            if (damage <= 0f) return;
            Dragon.Save(em, d);
            Dragon.BallistaHit(em, damage);
            d = Dragon.State(em);
        }

        /// <summary>No chão (caído, ou acordado no ninho): os lutadores ao alcance batem nele, ele morde,
        /// varre com a cauda quem está atrás e sopra em cone a cada 12 s.</summary>
        void GroundFight(EntityManager em, ref DragonData d, float dt, double now)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity nearest = Entity.Null;
            float nearestD = float.MaxValue;
            float2 facing = new float2(math.sin(d.Heading), math.cos(d.Heading));
            // Na fúria, preparando um especial ele não morde nem varre (o aviso é o que vem); o sopro
            // é um especial com aviso.
            // Desorientado, nem isso: apanha e não reage.
            bool busy = d.Fury && (DragonFury.Preparing(em) || now < d.StunnedUntil);
            foreach (Entity v in all)
            {
                if (!em.Exists(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Travelling>(v)) continue;
                Villager who = em.GetComponentData<Villager>(v);
                if (who.IsTrader) continue;
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                float dist = math.distance(at, d.Position);
                if (dist < nearestD) { nearestD = dist; nearest = v; }
                // Intimidado pelo rugido: não bate nele.
                if (Combat.Fighter(em, v) && !DragonFury.Dreaded(em, v, now))
                {
                    float reach = Combat.Reach(who.Profession, who.IronSword) + 2f;
                    if (dist <= reach)
                    {
                        float attack = Combat.Armed(em, v, who.Profession, who.IronSword) * Pieces.GearFactor(em, v, weapon: true) + Combat.ArrowBonus(em, v) + Alchemy.AttackBonus(em, v, living: true);
                        Dragon.Fought(em, who.Id);
                        Dragon.Hurt(em, ref d, Combat.Hit(attack, DragonRules.Defense) * dt, now);
                        if (d.Gone) return;
                    }
                }
                // A cauda: quem está a até 3 atrás dele.
                float2 rel = at.xz - d.Position.xz;
                if (!busy && math.length(rel) <= DragonRules.TailReach && math.dot(rel, facing) < 0f && now >= d.NextBite)
                    Wound(em, v, DragonRules.TailAttack, now);
            }
            if (nearest == Entity.Null || busy) return;
            float3 target = em.GetComponentData<VillagerBody>(nearest).Position;
            float3 delta = target - d.Position;
            if (math.lengthsq(delta.xz) > 0.01f) d.Heading = math.atan2(delta.x, delta.z);
            if (now >= d.NextBite && nearestD <= DragonRules.BiteReach)
            {
                Wound(em, nearest, DragonRules.Attack, now);
                d.NextBite = now + 1.5;
            }
            if (!d.Fury && now >= d.NextBreath && nearestD <= DragonRules.GroundBreathReach)
            {
                Cone(em, d.Position, new float2(math.sin(d.Heading), math.cos(d.Heading)), now);
                d.NextBreath = now + DragonRules.GroundBreathSeconds;
            }
        }

        /// <summary>O sopro no chão: um cone de 10 blocos à frente (tira 40%; a armadura de escamas, metade).</summary>
        public static void Cone(EntityManager em, float3 from, float2 facing, double now)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (!em.Exists(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Travelling>(v)) continue;
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                float2 rel = at.xz - from.xz;
                float len = math.length(rel);
                if (len > DragonRules.GroundBreathReach || len < 0.01f || math.dot(rel / len, facing) < 0.7f) continue;
                bool scales = em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).Scales;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                n.Health = math.max(0f, n.Health - DragonRules.BreathHurt * (scales ? 0.5f : 1f));
                em.SetComponentData(v, n);
                if (n.Health <= 0.02f) Defense.KnockDown(em, v, now);
            }
        }

        static void Wound(EntityManager em, Entity v, float attack, double now)
        {
            if (!em.Exists(v) || em.HasComponent<KnockedOut>(v)) return;
            Villager who = em.GetComponentData<Villager>(v);
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            float defense = Combat.Defense(who.Profession, gear) * Pieces.GearFactor(em, v, weapon: false) + Alchemy.DefenseBonus(em, v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(0.1f, n.Health - Combat.WoundRate(attack, defense, who.Stats.MaxHealth));
            em.SetComponentData(v, n);
            Defense.WarnVictim(em, v, em.GetComponentData<VillagerBody>(v).Position, "o dragão", now);
            if (n.Health <= 0.1f) Defense.KnockDown(em, v, now);
        }

        /// <summary>O túnel do ninho fechado pelo jogador (um bloco sólido no meio do caminho): preso, ele não voa.</summary>
        static bool NestSealed(EntityManager em)
        {
            VolcanoSite site = Heat.VolcanoOf(em);
            if (!site.Has || site.Tunnels.Length == 0) return false;
            VolcanoTunnel t = site.Tunnels[0];
            VoxelReader w = VoxelReader.Create(em);
            float length = math.distance(t.A.xz, t.B.xz);
            for (float u = 0f; u <= 1f; u += 2f / math.max(2f, length))
            {
                float3 p = math.lerp(t.A, t.B, u);
                int3 c = new int3((int)math.floor(p.x), (int)math.floor(p.y) + 1, (int)math.floor(p.z));
                if (!w.IsLoaded(c)) continue;
                if (w.IsSolid(c) && w.IsSolid(c + new int3(0, 1, 0))) return true;
            }
            return false;
        }

        /// <summary>Tests: a rotina agora (a hora seguinte).</summary>
        public void RoutineNow()
        {
            DragonData d = Dragon.State(EntityManager);
            d.NextRoutine = 0;
            Dragon.Save(EntityManager, d);
        }
    }
}
