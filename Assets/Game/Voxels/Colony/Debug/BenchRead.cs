using System.Collections.Generic;
using System.Text;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Bancada, família Leitura: o estado em texto (vila, estoque, aldeões, criaturas por
    /// perto, eventos), para o agente ler sem captura. Não marca o mundo.</summary>
    static class BenchRead
    {
        const string F = "leitura";

        public static void Register()
        {
            DebugBench.Register(F, "estado", "| id=veneno-de-aranha [em=perto] [seg=]", "Resumo: dia, hora, clima, aldeões, orcs, eventos, dragão. Com id=, põe um estado de luta em alguém: em= perto (o lutador de ficha mais perto), uma ficha ou o nome de um aldeão.", c => c.Has("id") ? Hearth.Fighting.CombatBench.State(c) : Summary(c), changes: false);
            DebugBench.Register(F, "estoque", "", "O que a vila tem (itens com quantidade).", c => Stock(c), changes: false);
            DebugBench.Register(F, "aldeao", "[quem=todos]", "Cada aldeão: ofício, XP, necessidades, doença, onde está, o que faz.", c => People(c), changes: false);
            DebugBench.Register(F, "criaturas", "[em=vila] [raio=80]", "As criaturas num raio, por tipo, com vida e posição.", c => Creatures(c), changes: false);
            DebugBench.Register(F, "eventos", "", "Evento mundial, seca, dragões, acampamento, vizinhos.", c => Events(c), changes: false);
            DebugBench.Register(F, "despejar", "[arquivo=estado.txt]", "Escreve tudo (estado, estoque, aldeões, criaturas, eventos) num arquivo na pasta de saída.", Dump, changes: false);
        }

        static string Dump(BenchCall c)
        {
            var sb = new StringBuilder();
            sb.AppendLine("== estado").AppendLine(Summary(c));
            sb.AppendLine("== eventos").AppendLine(Events(c));
            sb.AppendLine("== viagens").AppendLine(Journeys_(c));
            sb.AppendLine("== diário (últimas 20)").AppendLine(Diary(c));
            sb.AppendLine("== estoque").AppendLine(Stock(c));
            sb.AppendLine("== aldeões").AppendLine(People(c));
            sb.AppendLine("== criaturas (raio 80 da vila)").AppendLine(Creatures(c));
            sb.AppendLine("== criaturas perto do aqui (raio 60)").AppendLine(CreaturesNear(c, c.Pos("em", "aqui"), 60f));
            string path = DebugBench.WriteOut(c.Str("arquivo", c.Positional(0, "estado.txt")), sb.ToString());
            return $"Estado em {path}.";
        }

        /// <summary>As últimas mensagens da vila: por que algo não saiu costuma estar aqui.</summary>
        static string Diary(BenchCall c)
        {
            if (!c.Em.HasBuffer<ColonyMessage>(c.ColonyEntity)) return "(vazio)";
            DynamicBuffer<ColonyMessage> log = c.Em.GetBuffer<ColonyMessage>(c.ColonyEntity);
            var sb = new StringBuilder();
            for (int i = math.max(0, log.Length - 20); i < log.Length; i++)
            {
                var t = new WorldTime { Seconds = log[i].Time };
                sb.Append($"dia {t.Day} {t.Hour:00.0}h [{log[i].Kind}] {log[i].Text}\n");
            }
            return sb.Length == 0 ? "(vazio)" : sb.ToString().TrimEnd();
        }

        static string Journeys_(BenchCall c)
        {
            var sb = new StringBuilder();
            foreach (Entity e in BenchCall.All<TravelGroup>(c.Em))
            {
                TravelGroup g = c.Em.GetComponentData<TravelGroup>(e);
                sb.Append($"{g.Faction} {g.Errand}: {g.State}, passo {g.Progress:0}{(g.Blocked ? " BLOQUEADA" : "")}{(g.Asleep ? " dormindo" : "")}, de {g.From} a {g.To}\n");
            }
            return sb.Length == 0 ? "(nenhuma)" : sb.ToString().TrimEnd();
        }

        static string Summary(BenchCall c)
        {
            EntityManager em = c.Em;
            WorldTime t = c.Time;
            Weather w = WeatherSystem.Of(em);
            var sb = new StringBuilder();
            sb.AppendLine($"Dia {t.Day} ({t.Season}, dia {t.DayOfSeason}), {t.Hour:0.0}h{(t.IsNight ? " (noite)" : "")}. Clima {WeatherSystem.Name(w.Kind)}, secura {w.Dryness:0}{(w.Drought ? " (seca)" : "")}.");
            Entity colony = c.ColonyEntity;
            if (em.HasComponent<ColonyBanner>(colony)) sb.AppendLine($"Vila \"{VillageName.Of(em)}\", estandarte {em.GetComponentData<ColonyBanner>(colony).Cell}, nível {TownRanks.Of(em).Rank}, governo {TownGovernments.Of(em)}, mundo de testes: {DebugBench.Marked(em)}.");
            List<Entity> people = c.Villagers();
            int kids = 0, sick = 0, down = 0;
            foreach (Entity v in people)
            {
                if (em.HasComponent<Child>(v)) kids++;
                if (em.HasComponent<Illness>(v)) sick++;
                if (em.HasComponent<KnockedOut>(v)) down++;
            }
            sb.AppendLine($"Aldeões {people.Count} ({kids} crianças, {sick} doentes, {down} caídos). Orcs no mapa: {DebugBench.Count<Raider>(em)}. Orcs em volta da vila: {Defense.RaidersAround(em)}.");
            sb.AppendLine($"Postos: {DebugBench.Count<Outpost>(em)}. Vilas vizinhas: {DebugBench.Count<Town>(em)}. Bichos selvagens: {DebugBench.Count<WildAnimal>(em)}. Animais de criação: {DebugBench.Count<Animal>(em)}.");
            return sb.ToString().TrimEnd();
        }

        static string Stock(BenchCall c)
        {
            ColonyStock stock = Colony.Stock(c.Em);
            var sb = new StringBuilder();
            int shown = 0;
            for (int i = 0; i < ItemCatalog.Count; i++)
            {
                int n = stock.Get((Item)i);
                if (n <= 0) continue;
                sb.Append(shown++ % 6 == 0 ? (shown > 1 ? "\n" : "") : ", ").Append(ItemCatalog.Name((Item)i)).Append(' ').Append(n);
            }
            return shown == 0 ? "(vazio)" : sb.ToString();
        }

        static string People(BenchCall c)
        {
            EntityManager em = c.Em;
            var sb = new StringBuilder();
            foreach (Entity v in c.Who("todos"))
            {
                Villager who = em.GetComponentData<Villager>(v);
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                string status = em.HasComponent<VillagerStatus>(v) ? em.GetComponentData<VillagerStatus>(v).Text.ToString() : "";
                sb.Append($"{who.Name} ({Professions.Name(who.Profession)}, XP {who.Experience}{(em.HasComponent<Child>(v) ? ", criança" : "")}{(who.Retired ? ", aposentado" : "")})");
                sb.Append($" comida {n.Food:0.00} energia {n.Energy:0.00} humor {n.Mood:0.00} saúde {n.Health:0.00}");
                if (em.HasComponent<Illness>(v)) sb.Append($" doente:{em.GetComponentData<Illness>(v).Kind}");
                if (em.HasComponent<KnockedOut>(v)) sb.Append(" CAÍDO");
                sb.Append($" em {b.Feet} — {status}\n");
            }
            return sb.ToString().TrimEnd();
        }

        static string Creatures(BenchCall c) => CreaturesNear(c, c.Pos("em", "vila"), c.Float("raio", 80f));

        static void List<T>(EntityManager em, StringBuilder sb, string label, float3 at, float reach, System.Func<T, float3> pos, System.Func<T, string> describe) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            using var all = q.ToComponentDataArray<T>(Allocator.Temp);
            int n = 0;
            var line = new StringBuilder();
            foreach (T v in all)
            {
                float3 p = pos(v);
                if (math.distance(p.xz, at.xz) > reach) continue;
                if (n < 12) line.Append(n > 0 ? "; " : "").Append(describe(v)).Append(" @").Append(math.round(p));
                n++;
            }
            if (n > 0) sb.Append(label).Append(' ').Append(n).Append(": ").Append(line).Append(n > 12 ? " ..." : "").Append('\n');
        }

        static string CreaturesNear(BenchCall c, int3 at, float reach)
        {
            EntityManager em = c.Em;
            var sb = new StringBuilder();
            float3 a = at;
            List<Raider>(em, sb, "orcs", a, reach, r => r.Position, r => $"{r.Kind} {r.State} vida {r.Health:0}/{r.MaxHealth:0}");
            List<WildAnimal>(em, sb, "selvagens", a, reach, r => r.Position, r => $"{r.Kind}{(r.Variant != 0 ? "/" + r.Variant : "")} {r.State} vida {r.Health:0}");
            List<Animal>(em, sb, "criação", a, reach, r => r.Position, r => $"{r.Kind}");
            List<MassifCreature>(em, sb, "maciço", a, reach, r => r.Position, r => $"{r.Kind} vida {r.Health:0}");
            List<DeepCreature>(em, sb, "cavernas", a, reach, r => r.Position, r => $"{r.Kind} vida {r.Health:0}");
            List<VolcanoCreature>(em, sb, "vulcão", a, reach, r => r.Position, r => $"{r.Kind} vida {r.Health:0}");
            List<ForestCreature>(em, sb, "floresta", a, reach, r => r.Position, r => $"{r.Kind} vida {r.Health:0}{(r.Awake ? " de pé" : "")}");
            List<SwampCreature>(em, sb, "pântano", a, reach, r => r.Position, r => $"{r.Kind} vida {r.Health:0}");
            return sb.Length == 0 ? $"(nenhuma criatura num raio de {reach:0} de {at})" : $"Em volta de {at}, raio {reach:0}:\n" + sb.ToString().TrimEnd();
        }

        static string Events(BenchCall c)
        {
            EntityManager em = c.Em;
            double now = c.Now;
            var sb = new StringBuilder();
            WorldEventState s = WorldEvents.Of(em);
            double h = WorldTime.DayLength / 24.0;
            sb.AppendLine(s.Phase == WorldEventPhase.Idle ? "Evento mundial: nenhum." : $"Evento mundial: {WorldEvents.Name(s.Kind)}, fase {s.Phase}, evento em {(s.EventAt - now) / h:0.0} h, acaba em {(s.EventEnds - now) / h:0.0} h.");
            DragonData d = Dragon.State(em);
            if (d.Set) sb.AppendLine($"Dragão do vulcão: {Dragon.StateName(d)}, vida {d.Health:0}, Ira {d.Ire:0}, em {math.round(d.Position)}.");
            WandererData wd = WanderingDragon.Of(em);
            if (wd.Set) sb.AppendLine($"Dragão errante: {(wd.Dead ? "morto" : wd.Gone ? "foi embora" : wd.InAir ? "voando" : wd.Grounded ? "pousado" : "em terra")}, vida {wd.Health:0}, em {math.round(wd.Position)}.");
            if (OrcCamps.Has(em, out _, out OrcCamp camp))
                sb.AppendLine($"Acampamento orc em {camp.Location}: {(camp.Built ? "de pé" : "a erguer")}, {camp.Warriors} guerreiros, Alerta {camp.Alert:0}, suprimento {camp.Supply:0}, bando {camp.Band}.");
            else sb.AppendLine("Acampamento orc: nenhum.");
            ForestState f = AncientForests.Of(em);
            sb.AppendLine($"Floresta: Favor {f.Favor} ({f.Mood}).");
            if (Swamps.Exists(em)) sb.AppendLine($"Pântano: mancha raio {Swamps.Of(em).Radius:0}.");
            foreach (Entity t in BenchCall.All<Town>(em))
            {
                Town town = em.GetComponentData<Town>(t);
                TownDiplomacy dip = Diplomacy.Of(em, t);
                sb.AppendLine($"Vizinha {town.Name} em {town.Location}: relação {town.Relation:0.00}{(town.Known ? "" : " (desconhecida)")}{(dip.Enemy ? " INIMIGA" : "")}{(dip.Destroyed ? " destruída" : "")}{(town.Treaty ? " tratado" : "")}.");
            }
            return sb.ToString().TrimEnd();
        }
    }
}
