using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Bancada, família Criaturas: qualquer bicho, orc ou criatura num ponto, os grupos de orcs
    /// (ataque à vila, patrulha, bando de estrada, ataque ao posto e à vila vizinha, acampamento),
    /// o dragão e a remoção num raio. As criaturas que o jogo mantém por contagem (rastejantes,
    /// guardiões) entram pela contagem, para o sistema não apagar o corpo extra.
    /// </summary>
    static class BenchCreatures
    {
        const string F = "criaturas";

        enum Group : byte { Wild, Farm, Orc, Massif, Deep, Volcano, Forest, Swamp }

        struct Kind
        {
            public Group Group;
            public byte Value, Variant;
            public Kind(Group g, byte v, byte variant = 0) { Group = g; Value = v; Variant = variant; }
        }

        static readonly Dictionary<string, Kind> Kinds = new Dictionary<string, Kind>
        {
            { "veado", new Kind(Group.Wild, (byte)WildAnimalKind.Deer) },
            { "cabra-montes", new Kind(Group.Wild, (byte)WildAnimalKind.Deer, FaunaVariant.Goat) },
            { "lobo", new Kind(Group.Wild, (byte)WildAnimalKind.Wolf) },
            { "lobo-das-neves", new Kind(Group.Wild, (byte)WildAnimalKind.Wolf, FaunaVariant.Snow) },
            { "urso", new Kind(Group.Wild, (byte)WildAnimalKind.Bear) },
            { "urso-gigante", new Kind(Group.Wild, (byte)WildAnimalKind.Bear, FaunaVariant.Giant) },
            { "coelho", new Kind(Group.Wild, (byte)WildAnimalKind.Rabbit) },
            { "lebre-das-neves", new Kind(Group.Wild, (byte)WildAnimalKind.Rabbit, FaunaVariant.Snow) },
            { "cervo-branco", new Kind(Group.Wild, (byte)WildAnimalKind.WhiteDeer) },
            { "javali", new Kind(Group.Wild, (byte)WildAnimalKind.MossBoar) },
            { "galinha", new Kind(Group.Farm, (byte)AnimalKind.Hen) },
            { "ovelha", new Kind(Group.Farm, (byte)AnimalKind.Sheep) },
            { "vaca", new Kind(Group.Farm, (byte)AnimalKind.Cattle) },
            { "cabra", new Kind(Group.Farm, (byte)AnimalKind.Goat) },
            { "orc", new Kind(Group.Orc, (byte)RaiderKind.Raider) },
            { "escalador", new Kind(Group.Orc, (byte)RaiderKind.Climber) },
            { "cavador", new Kind(Group.Orc, (byte)RaiderKind.Digger) },
            { "chefe", new Kind(Group.Orc, (byte)RaiderKind.Chief) },
            { "sequestrador", new Kind(Group.Orc, (byte)RaiderKind.Captor) },
            { "troll", new Kind(Group.Massif, (byte)MassifCreatureKind.Troll) },
            { "elemental-gelo", new Kind(Group.Massif, (byte)MassifCreatureKind.IceElemental) },
            { "rastejante", new Kind(Group.Deep, (byte)DeepCreatureKind.Crawler) },
            { "sentinela", new Kind(Group.Deep, (byte)DeepCreatureKind.Sentinel) },
            { "escaravelho", new Kind(Group.Volcano, (byte)VolcanoCreatureKind.Beetle) },
            { "salamandra", new Kind(Group.Volcano, (byte)VolcanoCreatureKind.Salamander) },
            { "elemental-fogo", new Kind(Group.Volcano, (byte)VolcanoCreatureKind.FireElemental) },
            { "guardiao", new Kind(Group.Forest, (byte)ForestCreatureKind.Guardian) },
            { "espirito", new Kind(Group.Forest, (byte)ForestCreatureKind.Spirit) },
            { "lagarto", new Kind(Group.Swamp, (byte)SwampCreatureKind.Lizard) },
            { "sapo", new Kind(Group.Swamp, (byte)SwampCreatureKind.Frog) },
            { "aranha", new Kind(Group.Swamp, (byte)SwampCreatureKind.Spider) },
            { "afogado", new Kind(Group.Swamp, (byte)SwampCreatureKind.Drowned) },
        };

        public static void Register()
        {
            DebugBench.Register(F, "criar", "tipo=lobo [n=1] [em=aqui] [vida=] [sexo=femea] [pelagem=a|b|c] [cria=sim] [domado=sim amizade=0.9 cresce=0] | ficha=javali-rei [n=1] [camadas=] [em=aqui]", "Cria um lutador das fichas de combate (ficha=), ou criaturas: " + string.Join(", ", Kinds.Keys) + ". (dragão: comando dragao)", Create);
            DebugBench.Register(F, "cacada", "[presa=veado] [lobos=3] [em=aqui] [longe=16] [vindos=oeste]", "Uma presa no ponto e uma matilha a tantos blocos dela, já caçando (sem olhar hora nem fome). presa= veado, cabra-montes, coelho ou lebre-das-neves.", StartHunt);
            DebugBench.Register(F, "orcs atacar", "[n=6] [em=vila] [de=norte] [dist=45]", "N orcs (misto: saqueador, escalador, sequestrador, chefe) chegando à vila pelo lado dado.", c => VillageAttack(c));
            DebugBench.Register(F, "orcs acampamento", "[em=aqui]", "Funda o acampamento orc no ponto (se ainda não há um). Precisa do chão carregado para erguer.", Camp);
            DebugBench.Register(F, "notoriedade", "[n=45]", "Sem n: a notoriedade, a fase e a agenda de ataques. Com n: põe a vila na fase desse número.", Fame_);
            DebugBench.Register(F, "orcs patrulha", "", "A patrulha do acampamento sai agora.", Patrol);
            DebugBench.Register(F, "orcs estrada", "[em=] [alerta=60]", "Bando de estrada: o trecho em em= fica conhecido dos orcs e o Alerta do acampamento vai a 60 (o bando sai e espera a carroça).", c => RoadBand(c));
            DebugBench.Register(F, "orcs posto", "[n=4] [posto=1]", "Um bando de N orcs já na área do posto, indo ao marco (como o teste do posto atacado).", c => PostBand(c));
            DebugBench.Register(F, "orcs vizinha", "[vila=1] [n=4]", "Ataque orc à vila vizinha N (TownRaids.Start).", NeighbourRaid);
            DebugBench.Register(F, "dragao", "[estado=voando|pousado|dormindo|acordado|atacando|derrubado] [vida=600] [ira=0] [em=] [especial=rugido|queda|sopro|asas|magma]", "O dragão do vulcão: voando, pousado (no chão, vulnerável), dormindo ou atacando um lugar, com vida e Ira. derrubado: uma balista o derruba agora, de onde ele voa. especial= o põe na Fúria e só escolhe aquele golpe (especial=nenhum volta ao sorteio).", DragonCmd);
            DebugBench.Register(F, "remover", "[raio=20] [em=aqui] [tipo=todos|orcs|bichos]", "Tira as criaturas num raio (vida a zero: o jogo conta a morte normalmente).", Remove);
        }

        static RaidSystem Raids(EntityManager em)
        {
            RaidSystem raids = em.World.GetExistingSystemManaged<RaidSystem>();
            if (raids == null) throw new BenchError("Este mundo não tem o sistema dos orcs (RaidSystem).");
            return raids;
        }

        static float Heading(ref Random r) => r.NextFloat(0f, 2f * math.PI);

        static string StartHunt(BenchCall c)
        {
            EntityManager em = c.Em;
            var preys = new Dictionary<string, Kind>();
            foreach (string name in new[] { "veado", "cabra-montes", "coelho", "lebre-das-neves" }) preys[name] = Kinds[name];
            string presa = c.Str("presa", "veado");
            Kind k = c.Pick("presa", presa, preys);
            int wolves = math.clamp(c.Int("lobos", 3), 1, 8), far = math.clamp(c.Int("longe", 16), 4, 60);
            int3 at = c.Pos("em", "aqui");
            int2 side = c.Str("vindos", "oeste") switch { "norte" => new int2(0, 1), "sul" => new int2(0, -1), "leste" => new int2(1, 0), _ => new int2(-1, 0) };
            int3 den = c.Ground(at.xz + side * far, at.y);
            WildFaunaSystem fauna = em.World.GetExistingSystemManaged<WildFaunaSystem>() ?? throw new BenchError("Este mundo não tem fauna.");
            int lair = Lairs.Add(em, Colony.Ensure(em), WildAnimalKind.Wolf, den, wolves, c.Now);
            if (lair < 0) throw new BenchError("A matilha não se instala no território do dragão.");
            Entity prey = WildFaunaSystem.Spawn(em, Regions.Of(at.xz), (WildAnimalKind)k.Value, VillagerBody.Centre(at), 0f, k.Variant);
            WildAnimal p = em.GetComponentData<WildAnimal>(prey);
            p.Marked = true; // não some por falta de gente perto
            em.SetComponentData(prey, p);
            for (int i = 0; i < wolves; i++)
            {
                int3 spot = c.Ground(den.xz + new int2(-side.y, side.x) * (i * 2 - wolves + 1) - side * 3, den.y);
                Entity e = WildFaunaSystem.Spawn(em, Regions.Of(spot.xz), WildAnimalKind.Wolf, VillagerBody.Centre(spot), math.atan2(-side.x, -side.y));
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                a.Lair = lair;
                a.Den = VillagerBody.Centre(den);
                em.SetComponentData(e, a);
            }
            fauna.Send(lair, prey);
            DebugBench.LastSpot = at;
            return $"{wolves} {(wolves == 1 ? "lobo" : "lobos")} a {far} blocos, atrás de {presa} em {at} (toca {lair}).";
        }

        static string Create(BenchCall c)
        {
            if (c.Has("ficha")) return Hearth.Fighting.CombatBench.Create(c); // BASE-5
            string name = c.Word("tipo", "lobo");
            Kind k = c.Pick("tipo", name, Kinds);
            int n = math.clamp(c.Int("n", 1), 1, 60);
            int3 at = c.Pos("em", "aqui");
            float hp = c.Float("vida", -1f);
            var random = Random.CreateFromIndex((uint)(c.Now * 13.0) + 5u);
            EntityManager em = c.Em;
            int made = 0;
            int3 Spot(int i) => i == 0 ? at : c.Ground(at.xz + new int2(random.NextInt(-3, 4), random.NextInt(-3, 4)), at.y);
            switch (k.Group)
            {
                case Group.Wild:
                    for (int i = 0; i < n; i++)
                    {
                        int3 p = Spot(i);
                        Entity e = WildFaunaSystem.Spawn(em, Regions.Of(p.xz), (WildAnimalKind)k.Value, VillagerBody.Centre(p), Heading(ref random), k.Variant);
                        WildAnimal a = em.GetComponentData<WildAnimal>(e);
                        a.Marked = true; // não some por falta de gente perto (as presas somem a 45 blocos)
                        if (hp > 0) a.Health = a.MaxHealth = hp;
                        if (c.Has("sexo")) a.Female = DebugBench.Normalize(c.Str("sexo")) == "femea";
                        if (c.Has("pelagem")) a.Coat = (byte)math.max(0, "abc".IndexOf(DebugBench.Normalize(c.Str("pelagem")), System.StringComparison.Ordinal));
                        a.Cub = a.Kind == WildAnimalKind.Bear && a.Female && c.Bool("cria", false);
                        if (c.Bool("domado", false)) { a.Tamed = true; a.Friendship = c.Float("amizade", 0f); a.Grow = (byte)c.Int("cresce", 0); }
                        em.SetComponentData(e, a);
                        made++;
                    }
                    break;
                case Group.Farm:
                    {
                        int side = math.max(4, (int)math.ceil(math.sqrt(n * 3f)));
                        Entity pen = Pens.Create(em, at, new int2(side, side), (AnimalKind)k.Value);
                        for (int i = 0; i < n; i++) { Pens.Add(em, pen, (AnimalKind)k.Value, random.NextUInt(1, uint.MaxValue), female: i % 2 == 0); made++; }
                        break;
                    }
                case Group.Orc:
                    {
                        RaidSystem raids = Raids(em);
                        for (int i = 0; i < n; i++)
                        {
                            Entity e = raids.Spawn(Spot(i), (RaiderKind)k.Value);
                            if (hp > 0) { Raider r = em.GetComponentData<Raider>(e); r.Health = r.MaxHealth = hp; em.SetComponentData(e, r); }
                            made++;
                        }
                        break;
                    }
                case Group.Massif:
                    for (int i = 0; i < n; i++)
                    {
                        float3 p = VillagerBody.Centre(Spot(i));
                        var kind = (MassifCreatureKind)k.Value;
                        float health = hp > 0 ? hp : kind == MassifCreatureKind.Troll ? MassifCreatureRules.TrollHealth : MassifCreatureRules.ElementalHealth;
                        Entity e = em.CreateEntity(typeof(MassifCreature));
                        em.SetName(e, kind == MassifCreatureKind.Troll ? "Troll" : "IceElemental");
                        em.SetComponentData(e, new MassifCreature { Kind = kind, Position = p, Home = p, Health = health, MaxHealth = health });
                        made++;
                    }
                    if ((MassifCreatureKind)k.Value == MassifCreatureKind.IceElemental && WeatherSystem.Of(em).Kind != WeatherKind.Blizzard)
                        return $"{made} elemental(is) de gelo em {at} — sem nevasca o jogo os apaga no próximo passo (use clima tipo=nevasca antes).";
                    break;
                case Group.Deep:
                    return Deep(c, (DeepCreatureKind)k.Value, n, at);
                case Group.Volcano:
                    for (int i = 0; i < n; i++)
                    {
                        Entity e = VolcanoLifeSystem.SpawnNow(em, (VolcanoCreatureKind)k.Value, VillagerBody.Centre(Spot(i)));
                        if (hp > 0) { VolcanoCreature v = em.GetComponentData<VolcanoCreature>(e); v.Health = v.MaxHealth = hp; em.SetComponentData(e, v); }
                        made++;
                    }
                    break;
                case Group.Forest:
                    return Forest(c, (ForestCreatureKind)k.Value, n, at);
                case Group.Swamp:
                    for (int i = 0; i < n; i++)
                    {
                        var kind = (SwampCreatureKind)k.Value;
                        int slot = kind == SwampCreatureKind.Drowned ? 1 + i % 6 : 0;
                        Entity e = SwampCreatures.Spawn(em, kind, VillagerBody.Centre(Spot(i)), slot, c.Bool("corrompido", false), c.Now);
                        if (hp > 0) { SwampCreature s = em.GetComponentData<SwampCreature>(e); s.Health = hp; em.SetComponentData(e, s); }
                        made++;
                    }
                    break;
            }
            DebugBench.LastSpot = at;
            return $"{made} {name} em {at}.";
        }

        /// <summary>Rastejantes e sentinela: pela contagem do salão mais perto (os corpos nascem com o salão carregado).</summary>
        static string Deep(BenchCall c, DeepCreatureKind kind, int n, int3 at)
        {
            WorldMap map = c.Map;
            if (!DeepHalls.Any(map)) throw new BenchError("Este mundo não tem cavernas profundas.");
            int best = 0;
            for (int i = 1; i < map.DeepHalls.Length; i++)
                if (math.distance(map.DeepHalls[i].Centre, at.xz) < math.distance(map.DeepHalls[best].Centre, at.xz)) best = i;
            DeepHalls.Of(c.Em, c.Now);
            if (!DeepHalls.Find(c.Em, best, out DeepHallState s)) throw new BenchError($"Salão {best} sem estado.");
            if (kind == DeepCreatureKind.Crawler) s.Crawlers += n;
            else { s.Sentinel = SentinelState.Awake; s.SentinelHealth = CaveRules.SentinelHealth; }
            DeepHalls.Set(c.Em, s);
            DeepHall h = map.DeepHalls[best];
            return kind == DeepCreatureKind.Crawler
                ? $"Salão {best + 1} (centro {h.Centre}, piso {h.Floor}): {s.Crawlers} rastejantes. Os corpos vêm com o salão carregado (carregar em=caverna{best + 1})."
                : $"Salão {best + 1}: sentinela acordada (precisa de ruína no salão para ter corpo).";
        }

        /// <summary>Guardião: um a mais na lista da floresta (o corpo nasce com o chão carregado). Espírito: aparece por 60 s.</summary>
        static string Forest(BenchCall c, ForestCreatureKind kind, int n, int3 at)
        {
            Entity colony = c.ColonyEntity;
            if (kind == ForestCreatureKind.Spirit)
            {
                ForestState s = AncientForests.Of(c.Em);
                s.SpiritUntil = c.Now + c.Float("segundos", 60f);
                AncientForests.Set(c.Em, s);
                return "O espírito da floresta aparece (onde a floresta o põe).";
            }
            DynamicBuffer<ForestGuardian> guards = c.Em.HasBuffer<ForestGuardian>(colony) ? c.Em.GetBuffer<ForestGuardian>(colony) : c.Em.AddBuffer<ForestGuardian>(colony);
            int id = 1;
            foreach (ForestGuardian g in guards) id = math.max(id, g.Id + 1);
            for (int i = 0; i < n; i++)
                guards.Add(new ForestGuardian { Id = id + i, Alive = true, Home = VillagerBody.Centre(c.Ground(at.xz + new int2(i * 3, 0), at.y)), Health = ForestRules.GuardianHealth });
            return $"{n} guardião(ões) em {at} (o corpo nasce com o chão carregado e a floresta no mapa).";
        }

        // --------------------------------------------------------------- grupos de orcs

        public static string VillageAttack(BenchCall c)
        {
            int n = math.clamp(c.Int("n", 6), 1, 60);
            int3 centre = c.Has("de") ? c.Pos("em", "vila") : c.Ground(c.Banner.xz + new int2(0, 45), c.Banner.y);
            RaidSystem raids = Raids(c.Em);
            var random = Random.CreateFromIndex((uint)(c.Now * 3.0) + 11u);
            var kinds = new List<RaiderKind>();
            if (n >= 6) kinds.Add(RaiderKind.Chief);
            if (n >= 4) kinds.Add(RaiderKind.Captor);
            if (n >= 5) kinds.Add(RaiderKind.Climber);
            while (kinds.Count < n) kinds.Add(RaiderKind.Raider);
            foreach (RaiderKind kind in kinds)
                raids.Spawn(c.Ground(centre.xz + new int2(random.NextInt(-4, 5), random.NextInt(-4, 5)), centre.y), kind);
            DebugBench.LastSpot = centre;
            return $"{n} orcs em {centre}, a {math.distance((float2)centre.xz, c.Banner.xz):0} blocos do estandarte.";
        }

        static string Camp(BenchCall c)
        {
            if (OrcCamps.Has(c.Em, out _, out OrcCamp existing))
                return $"Já há acampamento em {existing.Location} ({(existing.Built ? "de pé" : "a erguer")}, {existing.Warriors} guerreiros, Alerta {existing.Alert:0}).";
            int3 at = c.Pos("em", "aqui");
            OrcCamps.Put(c.Em, OrcCamps.Founded(at.xz, c.Now));
            DebugBench.LastSpot = at;
            return $"Acampamento fundado em {at.xz} (ergue-se quando o chão carregar: carregar em={at.x},{at.z}).";
        }

        static OrcCamp NeedCamp(BenchCall c, bool built = true)
        {
            if (!OrcCamps.Has(c.Em, out _, out OrcCamp camp)) throw new BenchError("Não há acampamento orc (orcs acampamento em=...).");
            if (built && !camp.Built) throw new BenchError("O acampamento ainda não está de pé (carregue o chão dele: carregar em=acampamento).");
            return camp;
        }

        static string Fame_(BenchCall c)
        {
            Notoriety n = Fame.Of(c.Em);
            if (c.Has("n"))
            {
                n.Phase = NotorietyRules.PhaseFor(c.Float("n", 0f));
                n.PhaseAt = c.Now;
                n.BelowDays = 0;
                n.Forced = true;
                Fame.Set(c.Em, n);
            }
            ThreatAgenda a = Threats.Of(c.Em);
            string big = Threats.BigNow(c.Em) ? "um ataque grande em curso" : a.FreeAt > c.Now ? $"descanso por mais {(a.FreeAt - c.Now) / WorldTime.DayLength:0.0} dias" : "vaga livre";
            return $"Notoriedade {n.Parts.Sum:0.0} (gente {n.Parts.People:0.0}, riqueza {n.Parts.Wealth:0.0}, território {n.Parts.Land:0.0}, força {n.Parts.Force:0.0}, vitórias {n.Parts.Wins:0.0}); fase {Fame.Phase(c.Em)}, {NotorietyRules.Name(Fame.Phase(c.Em))}; {big}.";
        }

        static string Patrol(BenchCall c)
        {
            NeedCamp(c);
            if (!OrcPatrols.Party(c.Em, out Entity e, out PatrolParty p)) throw new BenchError("O acampamento não tem patrulha formada.");
            p.NextOutAt = c.Now;
            c.Em.SetComponentData(e, p);
            return "A patrulha sai agora.";
        }

        public static string RoadBand(BenchCall c)
        {
            OrcCamp camp = NeedCamp(c);
            int3 spot;
            string by = "";
            if (c.Has("em")) spot = c.Pos("em");
            else { Entity town = c.TownPastCamp(out spot); by = $" (na linha para {c.Em.GetComponentData<Town>(town).Name}: enviar carroca vila=acampamento)"; }
            Ambushes.Know(c.Em, spot, c.Now);
            DebugBench.LastSpot = spot;
            camp.Alert = c.Float("alerta", 60f);
            OrcCamps.SetFront(c.Em, camp);
            return $"Trecho {spot}{by} conhecido dos orcs, a {math.distance((float2)spot.xz, (float2)camp.Location):0} blocos do acampamento; Alerta {camp.Alert:0} (o bando sai se houver {CampRules.RoadBandWarriors}+ guerreiros e o trecho estiver perto, e espera quem passar).";
        }

        public static string PostBand(BenchCall c)
        {
            OrcCamp camp = NeedCamp(c, built: false);
            Entity post = c.OutpostAt(c.Int("posto", 1));
            int3 site = c.Em.GetComponentData<Outpost>(post).Site;
            int n = math.clamp(c.Int("n", 4), 1, 20);
            RaidSystem raids = Raids(c.Em);
            RaiderKind[] kinds = { RaiderKind.Raider, RaiderKind.Climber, RaiderKind.Captor, RaiderKind.Raider };
            for (int i = 0; i < n; i++)
            {
                Entity e = raids.Spawn(c.Ground(site.xz + new int2(-1 + i, 30), site.y), kinds[i % kinds.Length]);
                c.Em.AddComponent<Warband>(e);
                c.Em.AddComponentData(e, new PostRaider { Site = site });
                Raider r = c.Em.GetComponentData<Raider>(e);
                r.Home = camp.Center;
                c.Em.SetComponentData(e, r);
            }
            Entity colony = c.ColonyEntity;
            if (c.Em.HasComponent<PostBand>(colony)) c.Em.SetComponentData(colony, new PostBand { Site = site });
            else c.Em.AddComponentData(colony, new PostBand { Site = site });
            camp.Band = BandPhase.Out;
            OrcCamps.SetFront(c.Em, camp);
            DebugBench.LastSpot = site;
            return $"{n} orcs a 30 blocos do posto em {site}, indo ao marco.";
        }

        static string NeighbourRaid(BenchCall c)
        {
            Entity town = c.Town("vila");
            int n = math.clamp(c.Int("n", 4), 1, 30);
            TownRaids.Start(c.Em, town, n, c.Now);
            return $"Ataque de {n} orcs a {c.Em.GetComponentData<Town>(town).Name} (corpos só se o portão dela estiver carregado na chegada).";
        }

        // --------------------------------------------------------------- dragão

        static string DragonCmd(BenchCall c)
        {
            EntityManager em = c.Em;
            DragonData d = Dragon.State(em);
            if (!d.Set)
            {
                WorldMap map = c.Map;
                if (!map.Volcano.Has) throw new BenchError("Este mundo não tem vulcão (o dragão mora nele).");
                Dragon.SetSite(em, map.Volcano.Centre, map.Volcano.Territory, c.Place("cratera"));
                d = Dragon.State(em);
            }
            string state = DebugBench.Normalize(c.Str("estado", c.Positional(0, "voando")));
            double now = c.Now;
            if (state == "derrubado")
            {
                // O golpe que o derruba de verdade, pela regra: ele tem de estar no ar.
                if (!d.InAir) throw new BenchError("Ele não está no ar (dragao estado=atacando ou voando antes).");
                Dragon.BallistaHit(em, DragonRules.FallDamage);
                d = Dragon.State(em);
                DebugBench.LastSpot = (int3)math.floor(d.Position);
                return $"Dragão {d.Name}: {Dragon.StateName(d)}, vida {d.Health:0}, em {d.Position}.";
            }
            switch (state)
            {
                case "voando": d.State = DragonState.Flying; d.FlightEnds = now + c.Float("segundos", 500f); break;
                case "pousado": case "caido": d.State = DragonState.Grounded; d.GroundedUntil = now + c.Float("segundos", 120f); break;
                case "dormindo": d.State = DragonState.Sleeping; d.NextFlight = now + 1e6; break;
                case "acordado": d.State = DragonState.Awake; break;
                case "atacando": d.State = DragonState.Raiding; d.Passes = 0; d.Trapped = false; break;
                default: throw new BenchError("estado= voando, pousado, dormindo, acordado, atacando ou derrubado.");
            }
            d.StunnedUntil = 0;
            d.Since = now;
            if (c.Has("vida")) d.Health = c.Float("vida", d.Health);
            if (c.Has("ira")) d.Ire = math.clamp(c.Float("ira", d.Ire), 0f, 100f);
            if (c.Has("em")) { int3 p = c.Pos("em"); d.Position = VillagerBody.Centre(p) + (d.State == DragonState.Raiding ? new float3(0, 8, 0) : d.InAir ? new float3(0, 20, 0) : float3.zero); d.Target = VillagerBody.Centre(p); }
            if (c.Has("giro")) d.Heading = math.radians(c.Float("giro", 0f));
            if (!c.Has("especial")) DragonFury.ForcedPick = null;
            else
            {
                string special = DebugBench.Normalize(c.Str("especial", "nenhum"));
                DragonFury.ForcedPick = special switch
                {
                    "rugido" => DragonSpecial.Roar, "queda" => DragonSpecial.Dive, "sopro" => DragonSpecial.Breath, "magma" => DragonSpecial.Magma, "asas" => DragonSpecial.WingBeat, "nenhum" => null,
                    _ => throw new BenchError("especial= rugido, queda, sopro, asas, magma ou nenhum."),
                };
                DragonFury.Reset(em);
                if (DragonFury.ForcedPick != null)
                {
                    d.Fury = true;
                    d.FurySince = now;
                    d.NextBreath = 0;
                    if (!c.Has("vida")) d.Health = math.max(d.Health, 400f); // longe de fugir no meio da cena
                    if (DragonFury.ForcedPick == DragonSpecial.WingBeat) { d.State = DragonState.Grounded; d.GroundedUntil = now; }
                }
            }
            Dragon.Save(em, d);
            DebugBench.LastSpot = (int3)math.floor(d.State == DragonState.Raiding ? d.Target : d.Position);
            return $"Dragão {d.Name}: {Dragon.StateName(d)}, vida {d.Health:0}, Ira {d.Ire:0}, em {d.Position}.";
        }

        // --------------------------------------------------------------- remover

        static string Remove(BenchCall c)
        {
            float reach = c.Float("raio", 20f);
            float3 at = VillagerBody.Centre(c.Pos("em", "aqui"));
            string what = DebugBench.Normalize(c.Str("tipo", "todos"));
            bool orcs = what is "todos" or "orcs", beasts = what is "todos" or "bichos";
            EntityManager em = c.Em;
            int n = 0;
            bool Near(float3 p) => math.distance(p.xz, at.xz) <= reach;
            if (orcs) n += Zero<Raider>(em, r => Near(r.Position), (ref Raider r) => r.Health = 0f);
            if (beasts)
            {
                n += Zero<WildAnimal>(em, a => Near(a.Position), (ref WildAnimal a) => a.Health = 0f);
                n += Zero<MassifCreature>(em, a => Near(a.Position), (ref MassifCreature a) => a.Health = 0f);
                n += Zero<DeepCreature>(em, a => Near(a.Position), (ref DeepCreature a) => a.Health = 0f);
                n += Zero<VolcanoCreature>(em, a => Near(a.Position), (ref VolcanoCreature a) => a.Health = 0f);
                n += Zero<SwampCreature>(em, a => Near(a.Position), (ref SwampCreature a) => a.Health = 0f);
                n += Zero<ForestCreature>(em, a => Near(a.Position), (ref ForestCreature a) => a.Health = 0f);
            }
            return $"{n} criatura(s) com vida zero num raio de {reach:0} de {at}.";
        }

        delegate void Edit<T>(ref T value);

        static int Zero<T>(EntityManager em, System.Func<T, bool> near, Edit<T> kill) where T : unmanaged, IComponentData
        {
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadWrite<T>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                T v = em.GetComponentData<T>(e);
                if (!near(v)) continue;
                kill(ref v);
                em.SetComponentData(e, v);
                n++;
            }
            return n;
        }
    }
}
