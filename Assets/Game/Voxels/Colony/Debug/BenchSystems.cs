using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Bancada, família Sistemas: forçar ataque, emboscada, posto atacado, seca, doença,
    /// evento mundial (e a fase), Favor, mancha, relação, guerra/paz, governo, postura, caminho,
    /// nível da vila, Druida, e mandar carroça, enviado, expedição, caravana ou o ataque ao acampamento.</summary>
    static class BenchSystems
    {
        const string F = "sistemas";

        static readonly Dictionary<string, WorldEventKind> Events = new Dictionary<string, WorldEventKind>
        {
            { "erupcao", WorldEventKind.Eruption }, { "surto", WorldEventKind.Surge }, { "dragao-errante", WorldEventKind.WanderingDragon },
            { "migracao", WorldEventKind.Migration }, { "meteoros", WorldEventKind.Meteors },
        };
        static readonly Dictionary<string, TownGovernment> Governments = new Dictionary<string, TownGovernment>
        {
            { "reinado", TownGovernment.Kingdom }, { "republica", TownGovernment.Republic }, { "federacao", TownGovernment.Federation }, { "conselho", TownGovernment.FrontierCouncil },
        };
        static readonly Dictionary<string, TownStance> Stances = new Dictionary<string, TownStance>
        {
            { "pacifica", TownStance.Peaceful }, { "mercante", TownStance.Merchant }, { "fortaleza", TownStance.Stronghold },
        };
        static readonly Dictionary<string, TownPath> Paths = new Dictionary<string, TownPath>
        {
            { "aconchego", TownPath.Cozy }, { "oficio", TownPath.Craft }, { "comercio", TownPath.Commerce }, { "bastiao", TownPath.Bastion }, { "expansao", TownPath.Expansion },
        };
        static readonly Dictionary<string, Proposal> Proposals = new Dictionary<string, Proposal>
        {
            { "tratado", Proposal.Treaty }, { "alianca", Proposal.Alliance }, { "aluguel", Proposal.PayRent }, { "partilha", Proposal.Share },
            { "romper", Proposal.BreakTreaty }, { "mediar", Proposal.Mediate }, { "contrato", Proposal.Contract },
        };
        static readonly Dictionary<string, CampObjective> Objectives = new Dictionary<string, CampObjective>
        {
            { "cativos", CampObjective.FreeCaptives }, { "saque", CampObjective.Loot }, { "deposito", CampObjective.BurnDepot }, { "totem", CampObjective.Totem }, { "estandarte", CampObjective.Banner },
        };
        static readonly Dictionary<string, DruidForm> Forms = new Dictionary<string, DruidForm>
        {
            { "humano", DruidForm.Human }, { "lobo", DruidForm.Wolf }, { "urso", DruidForm.Bear }, { "cervo", DruidForm.Deer }, { "coruja", DruidForm.Owl },
        };

        public static void Register()
        {
            DebugBench.Register(F, "ataque", "[n=6] [de=norte] [dist=45]", "Ataque orc à vila agora (o mesmo de orcs atacar).", BenchCreatures.VillageAttack);
            DebugBench.Register(F, "emboscada", "[em=] [alerta=60]", "Prepara a emboscada na estrada (o mesmo de orcs estrada; precisa do acampamento de pé).", BenchCreatures.RoadBand);
            DebugBench.Register(F, "posto-atacado", "[n=4] [posto=1]", "Bando de orcs já no posto (o mesmo de orcs posto).", BenchCreatures.PostBand);
            DebugBench.Register(F, "seca", "[horas=72]", "Seca agora (secura 100).", c => { WeatherSystem.Set(c.Em, WeatherKind.Drought, c.Float("horas", 72f)); DebugBench.AfterSkyHook?.Invoke(); return $"Seca: {WeatherRules.InDrought(c.Em)}."; });
            DebugBench.Register(F, "doenca", "[n=3] [tipo=resfriado|febre]", "Adoece N aldeões de uma vez.", c => Sick(c));
            DebugBench.Register(F, "evento", "tipo=meteoros [fase=sinais|evento|depois|fim]", "Evento mundial: erupcao, surto, dragao-errante, migracao, meteoros. fase= pula para ela.", Event);
            DebugBench.Register(F, "favor", "n=50", "Favor da floresta ancestral (-100..100).", Favor);
            DebugBench.Register(F, "mancha", "raio=40", "Raio da mancha do pântano.", Blight);
            DebugBench.Register(F, "relacao", "[vila=1] valor=0.5", "Relação com a vila vizinha N (-1..1).", Relation);
            DebugBench.Register(F, "guerra", "[vila=1]", "Declara guerra à vila vizinha N.", c => { Entity t = c.Town("vila"); War.Declare(c.Em, t, false, c.Now); return $"Guerra com {c.Em.GetComponentData<Town>(t).Name}."; });
            DebugBench.Register(F, "paz", "[vila=1]", "Tira a inimizade com a vila N (o jogo não tem paz: só desfaz a marca de inimiga).", Peace);
            DebugBench.Register(F, "nivel", "n=3", "Nível da vila (0 acampamento ... 3 Cidade, 4 Centro regional).", Rank);
            DebugBench.Register(F, "governo", "tipo=reinado", "Governo: reinado, republica, federacao, conselho (sobe a vila a Cidade se precisar).", Government_);
            DebugBench.Register(F, "postura", "tipo=pacifica", "Postura: pacifica, mercante, fortaleza.", c => { ColonyPaths p = TownPaths.Of(c.Em); p.Stance = c.Pick("tipo", c.Word("tipo"), Stances); TownPaths.Set(c.Em, p); return $"Postura: {p.Stance}."; });
            DebugBench.Register(F, "caminho", "tipo=aconchego", "Soma um caminho da vila: aconchego, oficio, comercio, bastiao, expansao.", c => { TownPath t = c.Pick("tipo", c.Word("tipo"), Paths); ColonyPaths p = TownPaths.Of(c.Em); p.Chosen |= 1 << (int)t; TownPaths.Set(c.Em, p); return $"Caminho {t}."; });
            DebugBench.Register(F, "druida", "[quem=1] [forma=lobo]", "Faz do aldeão o Druida e, com forma=, muda a forma dele.", Druid);
            DebugBench.Register(F, "mago", "[quem=1] [poder=bola|lanca|muro|esfriar|chamar] [em=aqui]", "Faz do aldeão o Mago de Fogo (Brasa cheia) e, com poder=, ele o lança agora no ponto.", Mage);
            DebugBench.Register(F, "pose", "nome=coice [quem=1]", "Repete uma pose no aldeão (nome=nenhuma para). Formas do Druida: morder, patas, chifrada, coice, garras. De gente: espada-, escudo-, esquiva-, forte-, arco-, socorro- e tambor- (a lista está em Tools/cenas/LEIA-ME.md).", Pose);
            DebugBench.Register(F, "estrada", "[vila=1] [para=posto1] [passando=ultimo]", "Faz pronta a estrada de carroça da vila até a vila vizinha N (ou para=lugar), com rampa em cada desnível; passando= obriga a passar por um ponto.", BenchRoad.Build);
            DebugBench.Register(F, "enviar carroca", "[vila=1] [para=posto1]", "Manda uma carroça (com um condutor) até a vila vizinha N, ou até para=lugar.", SendCart);
            DebugBench.Register(F, "enviar enviado", "[vila=1] [proposta=tratado] [quem=]", "Manda um enviado com uma proposta: tratado, alianca, aluguel, partilha, romper, mediar, contrato.", SendEnvoy);
            DebugBench.Register(F, "enviar expedicao", "[quem=] [de=norte]", "Manda o cartógrafo explorar nessa direção.", SendJourney);
            DebugBench.Register(F, "enviar caravana", "[vila=1]", "A vila vizinha N manda a caravana dela agora.", c => { Entity t = c.Town("vila"); return NeighbourCaravans.Send(c.Em, t, c.Now) ? "Caravana a caminho." : throw new BenchError("A caravana não saiu (estrada da vila sem pontos?)."); });
            DebugBench.Register(F, "enviar assalto", "[objetivo=totem] [quem=lutadores] [n=6]", "Manda o ataque ao acampamento orc: cativos, saque, deposito, totem, estandarte.", SendAssault);
        }

        static string Sick(BenchCall c)
        {
            List<Entity> who = c.Villagers().FindAll(v => !c.Em.HasComponent<Illness>(v));
            int n = math.min(c.Int("n", 3), who.Count);
            bool fever = DebugBench.Normalize(c.Str("tipo", "resfriado")) == "febre";
            for (int i = 0; i < n; i++)
                c.Em.AddComponentData(who[i], fever ? Colds.Fever(c.Time.Day) : Colds.Cold(c.Now));
            return $"{n} doente(s).";
        }

        static string Event(BenchCall c)
        {
            EntityManager em = c.Em;
            double now = c.Now;
            string phase = DebugBench.Normalize(c.Str("fase", "sinais"));
            WorldEventState s = WorldEvents.Of(em);
            if (phase == "fim")
            {
                if (s.Phase == WorldEventPhase.Idle) return "Nenhum evento em curso.";
                if (s.Phase == WorldEventPhase.Signs || s.Phase == WorldEventPhase.Event) { s.EventAt = math.min(s.EventAt, now); s.EventEnds = now; }
                s.AfterEnds = now;
                WorldEvents.Set(em, s);
                return "O evento acaba no próximo passo.";
            }
            if (c.Has("tipo") || c.Positional(0, null) != null)
            {
                WorldEventKind kind = c.Pick("tipo", c.Word("tipo"), Events);
                if (s.Phase == WorldEventPhase.Idle)
                {
                    if (!WorldEvents.Force(em, kind, now)) throw new BenchError("Já há um evento em curso (evento fase=fim).");
                    s = WorldEvents.Of(em);
                    if (s.Phase == WorldEventPhase.Idle) throw new BenchError($"{WorldEvents.Name(kind)} não pôde começar neste mundo (falta o lugar dele?).");
                }
                else if (s.Kind != kind) throw new BenchError($"Já há outro evento em curso ({WorldEvents.Name(s.Kind)}, {s.Phase}).");
            }
            if (s.Phase == WorldEventPhase.Idle) throw new BenchError("Nenhum evento em curso: diga tipo=.");
            switch (phase)
            {
                case "sinais": break;
                case "evento":
                case "depois":
                    // O relógio vai até a hora marcada (como nos testes): o que os sinais planejaram para
                    // essa hora, como as quedas dos meteoros, acontece nela. Trazer EventAt para agora não serve.
                    if (s.Phase == WorldEventPhase.Signs && s.EventAt > now)
                    {
                        em.SetComponentData(c.ColonyEntity, new WorldTime { Seconds = s.EventAt });
                        now = s.EventAt;
                        DebugBench.AfterSkyHook?.Invoke();
                    }
                    if (phase == "depois") s.EventEnds = now;
                    break;
                default: throw new BenchError("fase= sinais, evento, depois ou fim.");
            }
            WorldEvents.Set(em, s);
            WorldEvents.Second(em, now);
            s = WorldEvents.Of(em);
            return $"{WorldEvents.Name(s.Kind)}: fase {s.Phase} (evento em {(s.EventAt - now) / (WorldTime.DayLength / 24.0):0.0} h).";
        }

        static string Favor(BenchCall c)
        {
            int value = math.clamp(c.Int("n", int.Parse(c.Positional(0, "50"))), -100, 100);
            ForestState s = AncientForests.Of(c.Em);
            s.Favor = value;
            s.Mood = AncientForests.MoodOf(value);
            s.Known = true;
            AncientForests.Set(c.Em, s);
            return $"Favor {value} ({s.Mood}).";
        }

        static string Blight(BenchCall c)
        {
            if (!Swamps.Exists(c.Em)) throw new BenchError("Este mundo não tem pântano.");
            SwampState s = Swamps.Of(c.Em);
            s.Radius = math.max(0f, c.Float("raio", float.Parse(c.Positional(0, "40"), System.Globalization.CultureInfo.InvariantCulture)));
            Swamps.Set(c.Em, s);
            Swamps.Apply(c.Em);
            return $"Mancha com raio {s.Radius:0}.";
        }

        static string Relation(BenchCall c)
        {
            Entity t = c.Town("vila");
            Town town = c.Em.GetComponentData<Town>(t);
            town.Relation = math.clamp(c.Float("valor", 0.5f), -1f, 1f);
            town.Known = true;
            c.Em.SetComponentData(t, town);
            return $"Relação com {town.Name}: {town.Relation:0.00}.";
        }

        static string Peace(BenchCall c)
        {
            Entity t = c.Town("vila");
            TownDiplomacy d = Diplomacy.Of(c.Em, t);
            d.Enemy = false;
            Diplomacy.Set(c.Em, t, d);
            Town town = c.Em.GetComponentData<Town>(t);
            town.Relation = math.max(town.Relation, 0f);
            c.Em.SetComponentData(t, town);
            return $"{town.Name} deixou de ser inimiga.";
        }

        static void SetRank(EntityManager em, int rank)
        {
            Entity colony = Colony.Ensure(em);
            ColonyRank r = em.HasComponent<ColonyRank>(colony) ? em.GetComponentData<ColonyRank>(colony) : default;
            r.Rank = rank;
            if (em.HasComponent<ColonyRank>(colony)) em.SetComponentData(colony, r);
            else em.AddComponentData(colony, r);
        }

        static string Rank(BenchCall c)
        {
            int n = math.clamp(c.Int("n", int.Parse(c.Positional(0, "3"))), 0, 4);
            SetRank(c.Em, n);
            return $"Nível {n}.";
        }

        static string Government_(BenchCall c)
        {
            TownGovernment g = c.Pick("tipo", c.Word("tipo", "reinado"), Governments);
            if (TownRanks.Of(c.Em).Rank < TownRanks.City) SetRank(c.Em, TownRanks.City);
            if (TownGovernments.Of(c.Em) == TownGovernment.None)
            {
                if (!TownGovernments.Choose(c.Em, g)) throw new BenchError("O governo não pôde ser escolhido.");
            }
            else if (TownGovernments.Of(c.Em) != g && !Governance.Reform(c.Em, g, out string why)) throw new BenchError($"Reforma recusada: {why}");
            return $"Governo: {TownGovernments.Name(TownGovernments.Of(c.Em))}.";
        }

        static string Druid(BenchCall c)
        {
            Entity v = c.Who("1")[0];
            if (!c.Em.HasComponent<Druid>(v)) Druids.Make(c.Em, v); // o oficio=druida do aldeoes não passa pelo rito
            // Com o Vigor cheio: sem ele a forma nova se desfaz no passo seguinte.
            Druid full = c.Em.GetComponentData<Druid>(v);
            full.Vigor = ForestRules.VigorMax;
            c.Em.SetComponentData(v, full);
            if (c.Has("forma")) Druids.Become(c.Em, v, c.Pick("forma", c.Str("forma"), Forms));
            return $"{c.Em.GetComponentData<Villager>(v).Name} é o Druida.";
        }

        static readonly Dictionary<string, MagePower> Powers = new Dictionary<string, MagePower>
        {
            { "bola", MagePower.Ball }, { "muro", MagePower.Wall }, { "lanca", MagePower.Lance }, { "esfriar", MagePower.Cool }, { "chamar", MagePower.Call },
        };

        static string Pose(BenchCall c)
        {
            string name = DebugBench.Normalize(c.Str("nome", c.Positional(0, "nenhuma")));
            List<Entity> who = c.Who("1");
            foreach (Entity v in who) BenchPoses.Ask(c.Em.GetComponentData<Villager>(v).Id, name);
            return $"Pose {name} em {who.Count}.";
        }

        static string Mage(BenchCall c)
        {
            Entity v = c.Who("1")[0];
            Villager who = c.Em.GetComponentData<Villager>(v);
            if (who.Profession != Profession.FireMage)
            {
                Belongings.LeaveTrade(c.Em, v, ref who);
                who.Profession = Profession.FireMage;
                who.Experience = 0;
                c.Em.SetComponentData(v, who);
                Pieces.Shed(c.Em, v);
                if (!FireMage.Is(c.Em, v)) c.Em.AddComponentData(v, new FireMage { Brasa = MageRules.MaxBrasa });
                Spells.SetBook(c.Em, v, Spellbook.New);
            }
            if (!c.Has("poder")) return $"{who.Name} é o Mago de Fogo.";
            MagePower power = c.Pick("poder", c.Str("poder"), Powers);
            FireMage full = c.Em.GetComponentData<FireMage>(v);
            full.Brasa = MageRules.MaxBrasa;
            c.Em.SetComponentData(v, full);
            string name = Spells.Def(Spells.Of(power)).Name;
            if (!FireMages.Cast(c.Em, v, power, c.Pos("em", "aqui"), Entity.Null, c.Now, out string why)) throw new BenchError($"{name}: {why}.");
            return $"{who.Name}: {name}.";
        }

        static Entity Adult(BenchCall c)
        {
            if (c.Has("quem")) return c.Who()[0];
            foreach (Entity v in c.Villagers())
                if (!c.Em.HasComponent<Child>(v) && !c.Em.HasComponent<KnockedOut>(v)) return v;
            throw new BenchError("Não há adulto livre.");
        }

        static string SendCart(BenchCall c)
        {
            bool place = c.Has("para");
            Town town = place ? default : c.Em.GetComponentData<Town>(c.Town("vila"));
            int3 to = place ? c.Pos("para") : Trade.TownGate(c.Em, town);
            string name = place ? c.Str("para") : town.Name.ToString();
            List<Entity> carts = BenchCall.All<Cart>(c.Em);
            Entity cart = carts.Count > 0 ? carts[0] : Carts.Make(c.Em, Carts.ParkingSpot(c.Em));
            Entity driver = Adult(c);
            if (!Carts.Go(c.Em, cart, to, new List<Entity> { driver }, Entity.Null, TravelErrand.None, name, out _, out string why))
                throw new BenchError($"A carroça não saiu: {why}");
            return $"Carroça a caminho de {name} com {c.Em.GetComponentData<Villager>(driver).Name}.";
        }

        static string SendEnvoy(BenchCall c)
        {
            Entity t = c.Town("vila");
            Proposal p = c.Pick("proposta", c.Str("proposta", "tratado"), Proposals);
            Entity who = Adult(c);
            if (!Envoys.Send(c.Em, t, who, p, out string why)) throw new BenchError($"O enviado não saiu: {why}");
            return $"{c.Em.GetComponentData<Villager>(who).Name} leva a proposta ({p}) a {c.Em.GetComponentData<Town>(t).Name}.";
        }

        static string SendJourney(BenchCall c)
        {
            Entity who = Entity.Null;
            if (c.Has("quem")) who = c.Who()[0];
            else foreach (Entity v in c.Villagers()) if (c.Em.GetComponentData<Villager>(v).Profession == Profession.Cartographer) { who = v; break; }
            if (who == Entity.Null) throw new BenchError("Não há cartógrafo (aldeoes oficio=cartografo).");
            int2 toward = (int2)math.round(BenchCall.Direction(c.Str("de", "norte")));
            if (!Journeys.Send(c.Em, who, toward, out string why)) throw new BenchError($"A expedição não saiu: {why}");
            return $"{c.Em.GetComponentData<Villager>(who).Name} saiu em expedição.";
        }

        static string SendAssault(BenchCall c)
        {
            CampObjective o = c.Pick("objetivo", c.Str("objetivo", "totem"), Objectives);
            List<Entity> who = c.Who("lutadores");
            who.RemoveAll(v => c.Em.HasComponent<KnockedOut>(v) || c.Em.HasComponent<Child>(v));
            int n = math.min(c.Int("n", 6), who.Count);
            who = who.GetRange(0, n);
            if (!CampAssaults.Send(c.Em, who, o, out string why)) throw new BenchError($"O ataque não saiu: {why}");
            return $"Ataque ao acampamento ({o}) com {n}: {c.Names(who)}.";
        }
    }
}
