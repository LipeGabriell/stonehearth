using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números do acampamento diante dos postos (H2-4).</summary>
    public static partial class CampRules
    {
        // ------------------------------------------------------------------ os postos (H2-4)

        /// <summary>Um marco de posto a até tantos blocos do acampamento está ao alcance dele; os mais longe nunca são atacados.</summary>
        public const float PostReach = 120f;
        /// <summary>Uma patrulha que passa a até tantos blocos de algo do posto o descobre (conta ao voltar).</summary>
        public const float PostSeenReach = 14f;
        /// <summary>Alerta por dia para cada posto que o acampamento conhece.</summary>
        public const float AlertPerPostDay = 2f;
        /// <summary>O bando vai a um posto com o alerta a partir daqui (abaixo de GatherAlert, quando vai à vila)...</summary>
        public const float PostBandAlert = 50f;
        /// <summary>...com pelo menos tantos guerreiros...</summary>
        public const int PostBandWarriors = 5;
        /// <summary>...a um posto com pelo menos tantas pilhas no estoque.</summary>
        public const int PostBandStacks = 10;
        /// <summary>O bando ao posto: 3 orcs, 4 com tantos guerreiros (nunca o chefe).</summary>
        public const int PostBandSize = 3, PostBandBigSize = 4, PostBandBigWarriors = 7;
        /// <summary>Horas que o bando ao posto fica junto ao totem antes de sair.</summary>
        public const float PostGatherHours = Combat.WarningHours;
        /// <summary>Orcs que ficam de guarnição num posto tomado.</summary>
        public const int GarrisonSize = 2;
        /// <summary>Comida que a guarnição come por dia do estoque do posto tomado, e o suprimento que isso dá ao acampamento.</summary>
        public const int GarrisonFoodPerDay = 2;
        public const float SupplyPerTakenDay = 5f;
        /// <summary>Dias que a guarnição segura um posto que ninguém retoma; depois o esvazia e volta.</summary>
        public const float GarrisonDays = 6f;
        /// <summary>A guarnição fica a até tantos blocos do marco...</summary>
        public const int GarrisonRing = 4;
        /// <summary>...e vai atrás de aldeão a até tantos blocos dele.</summary>
        public const float GarrisonSight = 24f;
    }

    /// <summary>Os números do posto atacado (H2-4).</summary>
    public static partial class OutpostRules
    {
        /// <summary>Tantos segundos seguidos sem morador de pé e fora de casa na área do posto, com
        /// pelo menos TakeOrcs orcs de pé: o posto é tomado.</summary>
        public const float TakeSeconds = 60f;
        public const int TakeOrcs = 2;
        /// <summary>"Perdemos [posto]".</summary>
        public const sbyte LostPostMood = -10;
        public const float LostPostDays = 3f;
        /// <summary>Aviso tantos dias antes de a guarnição esvaziar o posto.</summary>
        public const float EmptyingWarnDays = 2f;
        /// <summary>Retomado sem moradores, o posto espera por eles tanto tempo; depois é abandonado (H2-1).</summary>
        public const double VacantPatience = WorldTime.DayLength;
        /// <summary>O reforço volta para casa depois de tantos segundos sem orc de pé na área do posto.</summary>
        public const float ReliefQuiet = 30f;
        /// <summary>Quem luta no posto vai atrás de orc a até tantos blocos.</summary>
        public const float ReliefSight = 24f;
        /// <summary>Um orc a até tantos blocos de alguém do posto é inimigo à vista para os lutadores dele.</summary>
        public const float DefendReach = 32f;
    }

    /// <summary>O posto diante dos orcs (H2-4), na entidade do posto.</summary>
    public struct PostThreat : IComponentData
    {
        /// <summary>O acampamento que o descobriu, ou o que o tomou.</summary>
        public int CampId;
        /// <summary>Uma patrulha ou o batedor o viu e voltou ao acampamento.</summary>
        public bool Discovered;
        /// <summary>Quando foi tomado (0: não está).</summary>
        public double TakenAt;
        /// <summary>O último dia em que a guarnição comeu do estoque.</summary>
        public int FedDay;
        /// <summary>Desde quando não há morador de pé e fora de casa na área, com orcs nela (0: há).</summary>
        public double EmptySince;
        /// <summary>Retomado sem moradores: desde quando espera por eles (0: não espera).</summary>
        public double VacantSince;
        /// <summary>Desde quando não há orc de pé na área com o reforço lá (0: há).</summary>
        public double QuietSince;
        public bool WarnedEmptying, ToldAttack, ToldComing;
    }

    /// <summary>O bando que o acampamento manda a um posto (H2-4), na colônia, do ajuntamento até o
    /// último orc voltar. Um bando por vez no mundo (OrcCamp.Band).</summary>
    public struct PostBand : IComponentData
    {
        /// <summary>O acampamento que o mandou.</summary>
        public int CampId;
        /// <summary>O marco do posto alvo.</summary>
        public int3 Site;
        /// <summary>Orcs de pé quando o bando chegou (para "perdeu metade").</summary>
        public int Start;
        public bool Arrived, Leaving;
    }

    /// <summary>Por onde anda o batedor (H2-4), no acampamento dele: a vila já vista, e se o próximo vai a um posto.</summary>
    public struct PostScouting : IComponentData
    {
        public bool VillageSeen, PostNext;
    }

    /// <summary>Um orc do bando mandado a um posto (não é ataque à vila).</summary>
    public struct PostRaider : IComponentData
    {
        public int3 Site;
    }

    /// <summary>Um orc de guarda num posto tomado (conta nos guerreiros, fora do acampamento).</summary>
    public struct OrcGarrison : IComponentData
    {
        public int3 Site;
        public int3 Spot;
        public double NextAt;
    }

    /// <summary>Um lutador mandado a um posto: reforço contra um ataque, ou grupo de retomada.
    /// Stay: com o posto retomado, passa a morar lá.</summary>
    public struct PostRelief : IComponentData
    {
        public int3 Site;
        public bool Stay;
    }

    /// <summary>
    /// O posto atacado, tomado e retomado (H2-4): quando o acampamento o conhece, o bando que vai
    /// até ele, a tomada, a guarnição, o reforço e a retomada, e a ruína se ninguém volta.
    /// </summary>
    public static class PostRaids
    {
        // ------------------------------------------------------------------ consultas

        public static PostThreat Threat(EntityManager em, Entity post) =>
            post != Entity.Null && em.Exists(post) && em.HasComponent<PostThreat>(post) ? em.GetComponentData<PostThreat>(post) : default;

        public static void SetThreat(EntityManager em, Entity post, in PostThreat t)
        {
            if (em.HasComponent<PostThreat>(post)) em.SetComponentData(post, t);
            else em.AddComponentData(post, t);
        }

        /// <summary>O posto cujo marco está a até reach blocks de um ponto (Null: nenhum).</summary>
        public static Entity PostAt(EntityManager em, int3 cell, float reach = 1.5f)
        {
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (p.Phase is OutpostPhase.Lost or OutpostPhase.Loading or OutpostPhase.Travelling) continue;
                if (math.distance((float2)p.Site.xz, (float2)cell.xz) <= reach) return e;
            }
            return Entity.Null;
        }

        /// <summary>Está ao alcance do acampamento (CampRules.PostReach)?</summary>
        public static bool InReach(in OrcCamp camp, int3 site) => CampRules.Near(camp, site.xz) <= CampRules.PostReach;

        /// <summary>Ao alcance de um acampamento (0: de qualquer um)?</summary>
        public static bool InReach(EntityManager em, Entity post, int campId = 0)
        {
            int3 site = em.GetComponentData<Outpost>(post).Site;
            foreach (Entity e in OrcCamps.All(em))
            {
                OrcCamp camp = em.GetComponentData<OrcCamp>(e);
                if ((campId == 0 || camp.CampId == campId) && InReach(camp, site)) return true;
            }
            return false;
        }

        /// <summary>Descoberto por um acampamento (0: por qualquer um)?</summary>
        public static bool Discovered(EntityManager em, Entity post, int campId = 0)
        {
            PostThreat t = Threat(em, post);
            return t.Discovered && (campId == 0 || OrcCamps.Same(em, t.CampId, campId));
        }

        /// <summary>Os orcs descobrem um posto (fundado e ao alcance): conta no alerta daí em diante.</summary>
        public static void Discover(EntityManager em, Entity post, int campId = 0)
        {
            if (post == Entity.Null || !em.Exists(post)) return;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded || !InReach(em, post, OrcCamps.IdOf(em, campId))) return;
            PostThreat t = Threat(em, post);
            if (t.Discovered && OrcCamps.Stands(em, t.CampId)) return; // já é de um acampamento de pé
            t.Discovered = true;
            t.CampId = OrcCamps.IdOf(em, campId);
            SetThreat(em, post, t);
            ColonyLog.Post(em, $"Os orcs descobriram {Outposts.Name(em, post)}.", MessageKind.Danger, p.Site);
        }

        /// <summary>A patrulha voltou tendo olhado esta célula: se é o marco de um posto, ele foi descoberto.</summary>
        public static void DiscoverAt(EntityManager em, int3 cell, int campId = 0) => Discover(em, PostAt(em, cell), campId);

        /// <summary>Pilhas no estoque do posto (cada uma até OutpostRules.StackSize de um item).</summary>
        public static int Stacks(EntityManager em, Entity post)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Place == Entity.Null || !em.Exists(p.Place)) return 0;
            ColonyStock stock = Settlements.Stock(em, p.Place);
            int n = 0;
            for (int i = 0; i < ColonyStock.ItemCount; i++) n += Outposts.Stacks(math.max(0, stock.Get((Item)i)));
            return n;
        }

        /// <summary>O posto que um bando do acampamento atacaria agora: descoberto, ao alcance, com
        /// CampRules.PostBandStacks pilhas ou mais; com dois, o de mais pilhas. Null: nenhum.</summary>
        public static Entity Target(EntityManager em, in OrcCamp camp)
        {
            Entity best = Entity.Null;
            int most = CampRules.PostBandStacks - 1;
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (p.Phase != OutpostPhase.Founded || !InReach(camp, p.Site) || !Discovered(em, e, camp.CampId)) continue;
                int stacks = Stacks(em, e);
                if (stacks <= most) continue;
                most = stacks;
                best = e;
            }
            return best;
        }

        /// <summary>Um posto fundado ao alcance que os orcs ainda não conhecem (o mais perto), para o batedor.</summary>
        public static Entity Unknown(EntityManager em, in OrcCamp camp)
        {
            Entity best = Entity.Null;
            float near = float.MaxValue;
            foreach (Entity e in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (p.Phase != OutpostPhase.Founded || !InReach(camp, p.Site) || Discovered(em, e)) continue;
                float d = math.distance((float2)p.Site.xz, (float2)camp.Location);
                if (d < near) { near = d; best = e; }
            }
            return best;
        }

        public static bool Band(EntityManager em, out PostBand band)
        {
            Entity colony = Colony.Ensure(em);
            band = em.HasComponent<PostBand>(colony) ? em.GetComponentData<PostBand>(colony) : default;
            return em.HasComponent<PostBand>(colony);
        }

        /// <summary>O bando do acampamento está neste posto agora?</summary>
        public static bool UnderAttack(EntityManager em, Entity post) =>
            post != Entity.Null && Band(em, out PostBand b) && b.Arrived && b.Site.Equals(em.GetComponentData<Outpost>(post).Site)
            && em.GetComponentData<Outpost>(post).Phase == OutpostPhase.Founded;

        /// <summary>Um bando vem para este posto (reunindo-se, a caminho ou já nele)?</summary>
        public static bool Threatened(EntityManager em, Entity post) =>
            post != Entity.Null && Band(em, out PostBand b) && b.Site.Equals(em.GetComponentData<Outpost>(post).Site);

        /// <summary>Dias inteiros desde que o posto foi tomado.</summary>
        public static int DaysTaken(EntityManager em, Entity post, double now)
        {
            PostThreat t = Threat(em, post);
            return t.TakenAt <= 0 ? 0 : (int)math.floor((now - t.TakenAt) / WorldTime.DayLength);
        }

        /// <summary>Dias que faltam para a guarnição esvaziar o posto tomado.</summary>
        public static int DaysLeft(EntityManager em, Entity post, double now)
        {
            PostThreat t = Threat(em, post);
            if (t.TakenAt <= 0) return 0;
            return math.max(0, (int)math.ceil((t.TakenAt + CampRules.GarrisonDays * WorldTime.DayLength - now) / WorldTime.DayLength));
        }

        /// <summary>O estado do posto diante dos orcs, numa palavra (null: nada a dizer).</summary>
        public static string State(EntityManager em, Entity post, double now)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase == OutpostPhase.Taken)
            {
                int days = DaysTaken(em, post, now);
                return days == 0 ? "tomado hoje" : $"tomado há {days} {(days == 1 ? "dia" : "dias")}";
            }
            if (p.Phase != OutpostPhase.Founded) return null;
            if (UnderAttack(em, post)) return "sob ataque";
            return Discovered(em, post) ? "descoberto" : "em paz";
        }

        /// <summary>Os orcs (fora da estrada, de pé) na área de um lugar.</summary>
        public static int OrcsIn(EntityManager em, Entity place, SettlementMap map)
        {
            if (place == Entity.Null) return 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>());
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            int n = 0;
            foreach (Raider r in all)
                if (r.Health > 0f && r.State != RaiderState.Gone && map.Of(r.Position) == place) n++;
            return n;
        }

        // ------------------------------------------------------------------ tomado

        /// <summary>
        /// O posto é tomado: o marco cai e o poste dos orcs fica no lugar; os moradores de pé voltam
        /// para a vila ("Perdemos [posto]"), quem está caído vira cativo; o lugar deixa de ser do
        /// jogador (a âncora fica) e a carroça volta; ficam de guarnição dois dos orcs que estão lá,
        /// e o resto do bando volta com o saque.
        /// </summary>
        public static void Take(EntityManager em, Entity post, double now, List<Entity> orcsHere)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded) return;
            string name = Outposts.Name(em, post);
            p.Phase = OutpostPhase.Taken;
            p.Raise = 0f;
            p.Hungry = false;
            em.SetComponentData(post, p);
            Settlements.SetTaken(em, p.Place, true);
            PostThreat t = Threat(em, post);
            t.TakenAt = now;
            t.CampId = orcsHere.Count > 0 ? OrcCamps.IdOf(em, em.GetComponentData<Raider>(orcsHere[0]).CampId) : t.CampId;
            t.FedDay = (int)math.floor(now / WorldTime.DayLength);
            t.EmptySince = 0;
            t.WarnedEmptying = false;
            t.VacantSince = 0;
            SetThreat(em, post, t);

            // Os moradores: de pé, para a vila; caídos, para a jaula.
            Entity village = Settlements.Village(em);
            var people = new List<Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<Home>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) if (em.GetComponentData<Home>(v).Settlement == p.Place) people.Add(v);
            foreach (Entity v in people)
            {
                if (em.HasComponent<Captive>(v)) { Settlements.SetHome(em, v, village); continue; }
                if (em.HasComponent<KnockedOut>(v)) { ToTheCage(em, v, now, t.CampId); Settlements.SetHome(em, v, village); continue; }
                Thoughts.Add(em, v, ThoughtKind.LostPost, now);
                if (!em.HasComponent<OnJourney>(v)) Outposts.GoHome(em, post, v, out _);
                // A casa volta a ser a vila já (o posto não é mais de ninguém), mesmo sem caminho agora.
                Settlements.SetHome(em, v, village);
            }
            // Quem vinha morar no posto dá meia-volta.
            foreach (OutpostTraveller tr in em.GetBuffer<OutpostTraveller>(post, true))
                if (tr.ToPost && Travel.InGroup(em, tr.Villager, out Entity g, out _)) Travel.Recall(em, g);
            Outposts.CartHome(em, post);

            // A guarnição: os que estão lá com menos nas mãos; os outros voltam.
            orcsHere.Sort((a, b) => Load(em, a).CompareTo(Load(em, b)));
            int kept = 0;
            foreach (Entity orc in orcsHere)
            {
                if (!em.Exists(orc)) continue;
                Raider r = em.GetComponentData<Raider>(orc);
                if (kept < CampRules.GarrisonSize && r.Carrying == Entity.Null && r.State == RaiderState.Approach)
                {
                    kept++;
                    if (em.HasComponent<Warband>(orc)) em.RemoveComponent<Warband>(orc);
                    if (em.HasComponent<PostRaider>(orc)) em.RemoveComponent<PostRaider>(orc);
                    em.AddComponentData(orc, new OrcGarrison { Site = p.Site, Spot = r.Feet, NextAt = now });
                    r.HasPath = false;
                    em.SetComponentData(orc, r);
                    continue;
                }
                r.State = RaiderState.Flee;
                r.HasPath = false;
                em.SetComponentData(orc, r);
            }
            Outposts.Pause(em, $"Os orcs tomaram {name}! Os moradores voltam para a vila e {kept} {(kept == 1 ? "orc ficou" : "orcs ficaram")} de guarda. Retome o posto em até {CampRules.GarrisonDays:0} dias.", p.Site);
        }

        static int Load(EntityManager em, Entity orc)
        {
            Raider r = em.GetComponentData<Raider>(orc);
            return r.LootCount + (r.Carrying != Entity.Null ? 100 : 0);
        }

        /// <summary>Um aldeão caído (ou que ficou para trás) vai para a jaula do acampamento, com o prazo de sempre.</summary>
        public static void ToTheCage(EntityManager em, Entity v, double now, int campId = 0)
        {
            if (em.HasComponent<PostRelief>(v)) em.RemoveComponent<PostRelief>(v);
            if (em.HasComponent<KnockedOut>(v)) em.RemoveComponent<KnockedOut>(v);
            if (em.HasComponent<Captive>(v)) return;
            em.SetComponentData(v, new PathState());
            int hours = OrcCamps.Hold(em, v, now, campId);
            VillagerBody b = em.GetComponentData<VillagerBody>(v);
            b.Position = VillagerBody.Centre(OrcCamps.CageCell(em, campId));
            b.Sleeping = false;
            em.SetComponentData(v, b);
            Lives.OnTaken(em, v);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} caiu no posto e foi parar na jaula! Pague o resgate ({Combat.RansomCoins} moedas) ou mande os lutadores em até {hours} horas.", MessageKind.Danger, null, v);
        }

        /// <summary>
        /// O posto tomado, duas vezes por segundo (OutpostSystem): a guarnição come do estoque e o
        /// acampamento ganha suprimento enquanto houver comida; o aviso dois dias antes do fim; no
        /// sexto dia a guarnição o esvazia e o posto vira ruína (na hora, sem acampamento); e com o
        /// marco erguido de novo, sem orc de pé na área, ele é retomado.
        /// </summary>
        public static void TakenLife(EntityManager em, Entity post, double now)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Taken) return;
            PostThreat t = Threat(em, post);
            string name = Outposts.Name(em, post);
            if (!Defense.CampStands(em, t.CampId))
            {
                // Sem acampamento, a guarnição foge (Scatter já a mandou embora) e o posto vira ruína.
                foreach (Entity orc in Garrison(em, p.Site))
                {
                    em.RemoveComponent<OrcGarrison>(orc);
                    Raider r = em.GetComponentData<Raider>(orc);
                    r.State = RaiderState.Flee;
                    r.HasPath = false;
                    em.SetComponentData(orc, r);
                }
                Ruin(em, post);
                ColonyLog.Post(em, $"Sem o acampamento, a guarnição fugiu: {name} virou ruína.", MessageKind.Goal, p.Site);
                return;
            }
            int day = (int)math.floor(now / WorldTime.DayLength);
            if (t.FedDay > day) t.FedDay = day;
            while (t.FedDay < day)
            {
                t.FedDay++;
                if (Garrison(em, p.Site).Count == 0) continue;
                int ate = TakeFood(em, p.Place, CampRules.GarrisonFoodPerDay);
                if (ate > 0 && OrcCamps.Of(em, t.CampId, out Entity home, out OrcCamp camp))
                {
                    OrcCamps.AddSupply(ref camp, CampRules.SupplyPerTakenDay);
                    em.SetComponentData(home, camp);
                }
            }
            double end = t.TakenAt + CampRules.GarrisonDays * WorldTime.DayLength;
            if (!t.WarnedEmptying && now >= end - OutpostRules.EmptyingWarnDays * WorldTime.DayLength)
            {
                t.WarnedEmptying = true;
                Outposts.Pause(em, $"Faltam {OutpostRules.EmptyingWarnDays:0} dias para os orcs esvaziarem {name}.", p.Site);
            }
            SetThreat(em, post, t);
            var map = new SettlementMap();
            map.Refresh(em);
            if (p.Raise >= OutpostRules.RaiseSeconds && OrcsIn(em, p.Place, map) == 0)
            {
                Retaken(em, post, now);
                return;
            }
            if (now >= end) Emptied(em, post, now);
        }

        /// <summary>Os orcs de guarda num posto.</summary>
        public static List<Entity> Garrison(EntityManager em, int3 site)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<OrcGarrison>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<OrcGarrison>(e).Site.Equals(site)) list.Add(e);
            list.Sort((a, b) => a.Index.CompareTo(b.Index));
            return list;
        }

        /// <summary>As pilhas na área de um lugar.</summary>
        static List<Entity> PilesIn(EntityManager em, Entity place)
        {
            var map = new SettlementMap();
            map.Refresh(em);
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (map.Of(em.GetComponentData<Stockpile>(e).Min) == place) list.Add(e);
            list.Sort((a, b) => a.Index.CompareTo(b.Index));
            return list;
        }

        /// <summary>Tira até tanto de comida das pilhas de um lugar; quanto tirou.</summary>
        static int TakeFood(EntityManager em, Entity place, int count)
        {
            int took = 0;
            foreach (Entity pile in PilesIn(em, place))
            {
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
                for (int i = 0; i < slots.Length && took < count; i++)
                {
                    if (slots[i].Count <= 0 || !ItemCatalog.IsFood(slots[i].Item)) continue;
                    Item food = slots[i].Item;
                    int ate = StockpileOps.Withdraw(slots, food, count - took);
                    took += ate;
                    StockFlows.Take(em, place, food, FlowCause.Lost, ate);
                    Pieces.Trim(em, place, food); // Ofícios: comida pela guarnição, as piores antes
                }
                if (took >= count) break;
            }
            return took;
        }

        /// <summary>
        /// Seis dias sem retomada: cada um da guarnição leva uma pilha do que restou (o resto fica),
        /// quebram portas e móveis do posto e voltam ao acampamento. O posto vira ruína, sem dono.
        /// </summary>
        static void Emptied(EntityManager em, Entity post, double now)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            List<Entity> piles = PilesIn(em, p.Place);
            foreach (Entity orc in Garrison(em, p.Site))
            {
                Raider r = em.GetComponentData<Raider>(orc);
                if (r.LootCount <= 0)
                {
                    // A pilha mais cheia do que sobrou: uma pilha (até StackSize de um item).
                    Entity from = Entity.Null;
                    Item item = default;
                    int most = 0;
                    foreach (Entity pile in piles)
                        foreach (StockpileSlot s in em.GetBuffer<StockpileSlot>(pile))
                            if (s.Count > most) { most = s.Count; item = s.Item; from = pile; }
                    if (from != Entity.Null)
                    {
                        r.Loot = item;
                        r.LootCount = StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(from), item, OutpostRules.StackSize);
                        StockFlows.TakeFrom(em, from, item, FlowCause.Lost, r.LootCount);
                        Pieces.Stolen(em, Settlements.Of(em, (float3)em.GetComponentData<Stockpile>(from).Min), item, r.LootCount); // Ofícios
                    }
                }
                r.State = RaiderState.Flee;
                r.HasPath = false;
                em.SetComponentData(orc, r);
                em.RemoveComponent<OrcGarrison>(orc);
                em.AddComponent<Warband>(orc);
                em.AddComponentData(orc, new PostRaider { Site = p.Site });
            }
            Wreck(em, p.Place);
            string name = Outposts.Name(em, post);
            Ruin(em, post);
            ColonyLog.Post(em, $"Os orcs esvaziaram {name} e foram embora. Ficou a ruína, que pode ser refundada.", MessageKind.Danger, p.Site);
        }

        /// <summary>Portas, portões e móveis da área quebrados (esperam conserto, como na vila).</summary>
        static void Wreck(EntityManager em, Entity place)
        {
            var map = new SettlementMap();
            map.Refresh(em);
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity part in all)
            {
                MechanicalPart mp = em.GetComponentData<MechanicalPart>(part);
                if (map.Of(mp.Anchor) == place) Wreckage.Break(em, part);
            }
            Wreckage.SyncBarriers(em);
        }

        /// <summary>O posto vira ruína (H2-1): sem âncora nem dono.</summary>
        static void Ruin(EntityManager em, Entity post)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            p.Phase = OutpostPhase.Ruin;
            em.SetComponentData(post, p);
            Settlements.MakeRuin(em, p.Place);
            PostThreat t = Threat(em, post);
            t.TakenAt = 0;
            t.Discovered = false;
            SetThreat(em, post, t);
            Outposts.CartHome(em, post);
        }

        /// <summary>
        /// O marco erguido de novo, sem orc de pé na área: o posto volta a ser do jogador com o que
        /// sobrou. Quem escolheu ficar passa a morar lá; os outros voltam, e o posto espera um dia
        /// por moradores (depois é abandonado, H2-1).
        /// </summary>
        public static void Retaken(EntityManager em, Entity post, double now)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Taken) return;
            p.Phase = OutpostPhase.Founded;
            p.Raise = OutpostRules.RaiseSeconds;
            p.Hungry = false;
            em.SetComponentData(post, p);
            Settlements.SetTaken(em, p.Place, false);
            Cities.OnRetaken(em, post, now); // H3-1: a idade para a carta volta a contar daqui
            PostThreat t = Threat(em, post);
            t.TakenAt = 0;
            t.EmptySince = 0;
            t.WarnedEmptying = false;
            t.QuietSince = 0;
            t.VacantSince = now;
            SetThreat(em, post, t);
            var home = new List<Entity>();
            int stayed = 0;
            foreach (Entity v in Relief(em, p.Site))
            {
                if (em.HasComponent<OnJourney>(v)) continue;
                PostRelief r = em.GetComponentData<PostRelief>(v);
                if (r.Stay && !em.HasComponent<KnockedOut>(v))
                {
                    em.RemoveComponent<PostRelief>(v);
                    Lives.MoveByOrder(em, v, p.Place);
                    stayed++;
                }
                else home.Add(v);
            }
            SendHome(em, home);
            ColonyLog.Post(em, stayed > 0 ? $"{Outposts.Name(em, post)} foi retomado: {stayed} {(stayed == 1 ? "lutador fica" : "lutadores ficam")} morando lá."
                                          : $"{Outposts.Name(em, post)} foi retomado. Mande moradores em até um dia, ou ele é abandonado.", MessageKind.Goal, p.Site);
        }

        /// <summary>Retomado e ainda sem moradores: o posto espera (não é abandonado ainda)?</summary>
        public static bool Waiting(EntityManager em, Entity post, double now)
        {
            PostThreat t = Threat(em, post);
            return t.VacantSince > 0 && now - t.VacantSince < OutpostRules.VacantPatience;
        }

        // ------------------------------------------------------------------ reforço e retomada

        /// <summary>Os lutadores mandados a um posto (a caminho ou lá).</summary>
        public static List<Entity> Relief(EntityManager em, int3 site)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<PostRelief>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) if (em.GetComponentData<PostRelief>(v).Site.Equals(site)) list.Add(v);
            list.Sort((a, b) => em.GetComponentData<Villager>(a).Id.CompareTo(em.GetComponentData<Villager>(b).Id));
            return list;
        }

        /// <summary>Por que este lutador não pode ir ao posto (null: pode).</summary>
        public static string Unfit(EntityManager em, Entity post, Entity v)
        {
            string why = CampAssaults.Unfit(em, v);
            if (why != null) return why;
            if (em.HasComponent<PostRelief>(v)) return "já foi a um posto";
            Outpost p = em.GetComponentData<Outpost>(post);
            if (Settlements.HomeOf(em, v) == p.Place) return "mora no posto";
            return null;
        }

        /// <summary>Os lutadores de outros lugares e por que cada um não pode ir (null: pronto).</summary>
        public static List<(Entity v, string why)> Fighters(EntityManager em, Entity post)
        {
            var list = new List<(Entity, string)>();
            foreach (var (v, _) in CampAssaults.Fighters(em)) list.Add((v, Unfit(em, post, v)));
            return list;
        }

        /// <summary>Por que não se pode mandar reforço nem retomar agora (null: pode).</summary>
        public static string ReliefBlocked(EntityManager em, Entity post)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded && p.Phase != OutpostPhase.Taken) return "o posto não está de pé";
            foreach (var (_, why) in Fighters(em, post)) if (why == null) return null;
            return "ninguém em condição de lutar";
        }

        /// <summary>
        /// Mandar reforço (posto de pé) ou Retomar (posto tomado): os escolhidos viajam até lá
        /// (BASE-2) e lutam com quem acharem; com o posto tomado, sem orc de pé, um deles ergue o
        /// marco de novo. Stay: ficam como moradores depois da retomada.
        /// </summary>
        public static bool Send(EntityManager em, Entity post, List<Entity> who, bool stay, out string why)
        {
            why = null;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded && p.Phase != OutpostPhase.Taken) { why = "o posto não está de pé"; return false; }
            if (who == null || who.Count == 0) { why = "ninguém em condição de lutar"; return false; }
            foreach (Entity v in who)
            {
                string unfit = Unfit(em, post, v);
                if (unfit != null) { why = $"{em.GetComponentData<Villager>(v).Name}: {unfit}"; return false; }
            }
            string name = Outposts.Name(em, post);
            if (!Travel.Send(em, who, p.Site, TravelFaction.Village, name, TravelErrand.None, out Entity group, out why)) return false;
            GroupPotions.Pack(em, group, who); // H4-2
            foreach (Entity v in who) em.AddComponentData(v, new PostRelief { Site = p.Site, Stay = stay });
            bool retake = p.Phase == OutpostPhase.Taken;
            ColonyLog.Post(em, $"{who.Count} {(who.Count == 1 ? "lutador partiu" : "lutadores partiram")} para {(retake ? "retomar" : "defender")} {name}.", MessageKind.Danger, p.Site);
            return true;
        }

        /// <summary>De volta para casa, a pé (os caídos carregados por quem está de pé).</summary>
        static void SendHome(EntityManager em, List<Entity> who)
        {
            if (who.Count == 0) return;
            foreach (Entity v in who) if (em.HasComponent<PostRelief>(v)) em.RemoveComponent<PostRelief>(v);
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyBanner>(colony)) return;
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            var going = new List<Entity>();
            foreach (Entity v in who) if (!em.HasComponent<OnJourney>(v) && !em.HasComponent<Captive>(v)) going.Add(v);
            going.Sort((a, b) => em.HasComponent<KnockedOut>(a).CompareTo(em.HasComponent<KnockedOut>(b))); // quem está de pé primeiro
            if (going.Count > 0 && Travel.Send(em, going, banner, TravelFaction.Village, "a vila", TravelErrand.None, out Entity back, out _)) Travel.ByGame(em, back, home: true);
        }

        /// <summary>
        /// O reforço e o grupo de retomada, duas vezes por segundo (OutpostSystem): com o posto de pé
        /// e nenhum orc na área por OutpostRules.ReliefQuiet, quem está lá volta; com o posto tomado,
        /// se metade dos que estão lá caiu ou não aguenta mais, os de pé voltam e quem caiu vira
        /// cativo (o prazo dos 6 dias não muda).
        /// </summary>
        public static void ReliefLife(EntityManager em, Entity post, double now)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            List<Entity> all = Relief(em, p.Site);
            if (all.Count == 0) return;
            var map = new SettlementMap();
            map.Refresh(em);
            var there = new List<Entity>();
            foreach (Entity v in all)
            {
                if (em.HasComponent<OnJourney>(v) || em.HasComponent<Captive>(v)) continue;
                if (map.Of(em.GetComponentData<VillagerBody>(v).Position) == p.Place) there.Add(v);
            }
            if (there.Count == 0) return;
            PostThreat t = Threat(em, post);
            int orcs = OrcsIn(em, p.Place, map);
            if (p.Phase == OutpostPhase.Founded)
            {
                if (orcs > 0 || Threatened(em, post)) t.QuietSince = 0;
                else if (t.QuietSince <= 0) t.QuietSince = now;
                else if (now - t.QuietSince >= OutpostRules.ReliefQuiet)
                {
                    t.QuietSince = 0;
                    SetThreat(em, post, t);
                    SendHome(em, there);
                    ColonyLog.Post(em, $"Sem orcs em {Outposts.Name(em, post)}: o reforço volta para casa.", MessageKind.Villager, p.Site);
                    return;
                }
                SetThreat(em, post, t);
                return;
            }
            if (p.Phase != OutpostPhase.Taken || orcs == 0) return; // sem orc de pé, ninguém está perdendo
            int spent = 0;
            foreach (Entity v in there) if (CampAssaults.Spent(em, v)) spent++;
            if (spent * 2 < there.Count) return;
            var standing = new List<Entity>();
            foreach (Entity v in there)
            {
                if (em.HasComponent<KnockedOut>(v)) ToTheCage(em, v, now);
                else standing.Add(v);
            }
            SendHome(em, standing);
            ColonyLog.Post(em, $"O grupo de retomada perdeu em {Outposts.Name(em, post)} e volta; quem caiu foi levado para a jaula.", MessageKind.Danger, p.Site);
        }

        /// <summary>
        /// O posto acabou (ruína) com reforço mandado (M-002): quem está lá volta para casa; quem está na
        /// estrada já dá meia-volta (TravelSystem.PostGone) e deixa de ser reforço.
        /// </summary>
        public static void ReliefOver(EntityManager em, Entity post)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            List<Entity> all = Relief(em, p.Site);
            if (all.Count == 0) return;
            Entity standing = PostAt(em, p.Site);
            if (standing != Entity.Null && standing != post && em.GetComponentData<Outpost>(standing).Phase != OutpostPhase.Ruin) return; // refundado no mesmo lugar
            var map = new SettlementMap();
            map.Refresh(em);
            var there = new List<Entity>();
            foreach (Entity v in all)
            {
                if (Travel.InGroup(em, v, out _, out TravelGroup t) && !t.Homeward) continue;
                if (!em.HasComponent<OnJourney>(v) && !em.HasComponent<Captive>(v) && map.Of(em.GetComponentData<VillagerBody>(v).Position) == p.Place) there.Add(v);
                else em.RemoveComponent<PostRelief>(v);
            }
            SendHome(em, there);
        }

        // ------------------------------------------------------------------ o batedor

        /// <summary>O batedor voltou tendo olhado de um ponto: perto de um posto, o posto foi
        /// descoberto (true); senão foi a vila, que passa a ser conhecida (false).</summary>
        public static bool ScoutedPost(EntityManager em, int3 spot)
        {
            Entity post = PostAt(em, spot, PatrolRules.ScoutReach + 6f);
            Entity colony = Colony.Ensure(em);
            if (post != Entity.Null)
            {
                Discover(em, post);
                return true;
            }
            PostScouting s = em.HasComponent<PostScouting>(colony) ? em.GetComponentData<PostScouting>(colony) : default;
            s.VillageSeen = true;
            if (em.HasComponent<PostScouting>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
            return false;
        }

        /// <summary>O batedor mandado a um posto está perto o bastante dele (na área viva) para tê-lo visto?</summary>
        public static bool SeesPostFrom(EntityManager em, int3 spot, float3 at)
        {
            Entity post = PostAt(em, spot, PatrolRules.ScoutReach + 6f);
            if (post == Entity.Null) return false;
            Outpost p = em.GetComponentData<Outpost>(post);
            return p.Place != Entity.Null && Settlements.Of(em, at) == p.Place;
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class PostRaidSave
        {
            public bool band, bandArrived, bandLeaving;
            public GameSave.V3 bandSite;
            public int bandCamp;
            public int bandStart;
            public List<Post> posts = new List<Post>();
            public List<Orc> orcs = new List<Orc>();
            public List<Help> relief = new List<Help>();

            [Serializable]
            public sealed class Post
            {
                public GameSave.V3 site;
                public int camp;
                public bool discovered, warnedEmptying, toldAttack, toldComing;
                public double takenAt, emptySince, vacantSince, quietSince;
                public int fedDay;
            }

            /// <summary>Um orc pela ordem dos orcs salvos: do bando ao posto, ou de guarda.</summary>
            [Serializable]
            public sealed class Orc
            {
                public int index;
                public bool garrison;
                public GameSave.V3 site, spot;
                public double nextAt;
            }

            [Serializable]
            public sealed class Help
            {
                public int villager;
                public GameSave.V3 site;
                public bool stay;
            }
        }

        /// <summary>O que é de H2-4, com os orcs pela ordem em que o save os guarda.</summary>
        public static PostRaidSave Capture(EntityManager em, List<Entity> raiders)
        {
            var dto = new PostRaidSave();
            Entity colony = Colony.Ensure(em);
            if (Band(em, out PostBand b))
            {
                dto.band = true;
                dto.bandSite = new GameSave.V3(b.Site);
                dto.bandCamp = b.CampId;
                dto.bandStart = b.Start;
                dto.bandArrived = b.Arrived;
                dto.bandLeaving = b.Leaving;
            }
            foreach (Entity e in Outposts.All(em))
            {
                if (!em.HasComponent<PostThreat>(e)) continue;
                PostThreat t = em.GetComponentData<PostThreat>(e);
                dto.posts.Add(new PostRaidSave.Post
                {
                    camp = t.CampId, site = new GameSave.V3(em.GetComponentData<Outpost>(e).Site), discovered = t.Discovered, warnedEmptying = t.WarnedEmptying,
                    toldAttack = t.ToldAttack, toldComing = t.ToldComing, takenAt = t.TakenAt, emptySince = t.EmptySince,
                    vacantSince = t.VacantSince, quietSince = t.QuietSince, fedDay = t.FedDay,
                });
            }
            if (raiders != null)
                for (int i = 0; i < raiders.Count; i++)
                {
                    Entity e = raiders[i];
                    if (em.HasComponent<OrcGarrison>(e))
                    {
                        OrcGarrison g = em.GetComponentData<OrcGarrison>(e);
                        dto.orcs.Add(new PostRaidSave.Orc { index = i, garrison = true, site = new GameSave.V3(g.Site), spot = new GameSave.V3(g.Spot), nextAt = g.NextAt });
                    }
                    else if (em.HasComponent<PostRaider>(e))
                        dto.orcs.Add(new PostRaidSave.Orc { index = i, site = new GameSave.V3(em.GetComponentData<PostRaider>(e).Site) });
                }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<PostRelief>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    PostRelief r = em.GetComponentData<PostRelief>(v);
                    int id = em.GetComponentData<Villager>(v).Id;
                    if (id > 0) dto.relief.Add(new PostRaidSave.Help { villager = id, site = new GameSave.V3(r.Site), stay = r.Stay });
                }
            return dto;
        }

        /// <summary>De volta do save (depois dos orcs, dos aldeões e dos postos).</summary>
        public static void Restore(EntityManager em, PostRaidSave dto, List<Entity> raiders)
        {
            if (dto == null) return;
            Entity colony = Colony.Ensure(em);
            if (dto.band)
            {
                var b = new PostBand { CampId = dto.bandCamp, Site = dto.bandSite.I, Start = dto.bandStart, Arrived = dto.bandArrived, Leaving = dto.bandLeaving };
                if (em.HasComponent<PostBand>(colony)) em.SetComponentData(colony, b);
                else em.AddComponentData(colony, b);
            }
            if (dto.posts != null)
                foreach (PostRaidSave.Post saved in dto.posts)
                {
                    foreach (Entity e in Outposts.All(em))
                    {
                        if (!em.GetComponentData<Outpost>(e).Site.Equals(saved.site.I)) continue;
                        SetThreat(em, e, new PostThreat
                        {
                            CampId = saved.camp, Discovered = saved.discovered, WarnedEmptying = saved.warnedEmptying, ToldAttack = saved.toldAttack, ToldComing = saved.toldComing,
                            TakenAt = saved.takenAt, EmptySince = saved.emptySince, VacantSince = saved.vacantSince, QuietSince = saved.quietSince, FedDay = saved.fedDay,
                        });
                        break;
                    }
                }
            if (dto.orcs != null && raiders != null)
                foreach (PostRaidSave.Orc o in dto.orcs)
                {
                    if (o.index < 0 || o.index >= raiders.Count || !em.Exists(raiders[o.index])) continue;
                    Entity orc = raiders[o.index];
                    if (o.garrison) em.AddComponentData(orc, new OrcGarrison { Site = o.site.I, Spot = o.spot.I, NextAt = o.nextAt });
                    else em.AddComponentData(orc, new PostRaider { Site = o.site.I });
                }
            if (dto.relief != null)
                foreach (PostRaidSave.Help h in dto.relief)
                {
                    Entity v = ColonyLog.Find(em, h.villager);
                    if (v != Entity.Null && em.Exists(v) && !em.HasComponent<PostRelief>(v)) em.AddComponentData(v, new PostRelief { Site = h.site.I, Stay = h.stay });
                }
        }
    }
}
