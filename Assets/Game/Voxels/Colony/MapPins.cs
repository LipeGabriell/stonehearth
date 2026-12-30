using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um marcador do mapa e do minimapa (EXTRA-4): o que é, onde está e o que a tela diz dele.</summary>
    public struct MapPin
    {
        public PinKind Kind;
        public Entity Target;
        /// <summary>Onde, no mundo (um pino de grupo anda entre as células da rota).</summary>
        public float3 At;
        public string Name;
        /// <summary>Grupos: a tarefa, o estado, por que parou, quantas pessoas e as horas que faltam (0: não se sabe).</summary>
        public PinTask Task;
        public PinState State;
        public PinStop Stop;
        public int People;
        public float Hours;
        /// <summary>A carroça parada fora: as pilhas que ficaram nela. O posto tomado: os dias que faltam. O acampamento orc: o número dele.</summary>
        public int Count;
        /// <summary>EXTRA-7: a carroça que volta com animais: o primeiro deles, e quantos são.</summary>
        public AnimalKind Herd;
        public int Heads;
        /// <summary>A relação de uma vila vizinha (a cor do pino).</summary>
        public TownBand Band;
        /// <summary>Um grupo dos outros: a facção, e quando foi visto.</summary>
        public TravelFaction Faction;
        public double SeenAt;
        /// <summary>EXTRA-8: a carroça está frágil; o condutor já a remendou.</summary>
        public bool Fragile, Patched;
    }

    /// <summary>
    /// O que o mapa e o minimapa marcam, camada por camada, com as regras de conhecimento de H3-5: o que é da
    /// vila, sempre; a vila vizinha, depois do primeiro contato; a ameaça, só o que alguém viu; o grupo dos
    /// outros, onde foi visto e por 2 horas. Não guarda nada: lê o mundo quando a tela pede.
    /// </summary>
    public static class MapPins
    {
        const float Hour = WorldTime.DayLength / 24f;

        /// <summary>Os marcadores das camadas ligadas, na ordem de desenhar (os grupos por cima).</summary>
        public static void Collect(EntityManager em, MapLayers layers, List<MapPin> into)
        {
            into.Clear();
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<WorldTime>(colony)) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if ((layers & MapLayers.Threats) != 0) Threats(em, colony, into);
            if ((layers & MapLayers.Neighbours) != 0) Neighbours(em, into);
            if ((layers & MapLayers.Territory) != 0) Territory(em, colony, now, into);
            Others(em, colony, layers, now, into);
            if ((layers & MapLayers.People) != 0) { ParkedCarts(em, colony, into); Groups(em, now, into); }
        }

        // ------------------------------------------------------------------ lugares

        static void Territory(EntityManager em, Entity colony, double now, List<MapPin> into)
        {
            if (AncientForests.Has(em) && AncientForests.Of(em).Found && AncientForests.Exists(em))
                into.Add(new MapPin { Kind = PinKind.Forest, At = (float3)AncientForests.Map(em).Forest.Spirit, Name = "Floresta ancestral" });
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Outpost>()))
            using (var posts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in posts)
                {
                    Outpost p = em.GetComponentData<Outpost>(e);
                    if (p.Phase == OutpostPhase.Lost) continue;
                    bool taken = p.Phase == OutpostPhase.Taken, city = Cities.IsCity(em, e);
                    into.Add(new MapPin
                    {
                        Kind = taken ? PinKind.Taken : p.Phase == OutpostPhase.Ruin ? PinKind.Ruin : city ? PinKind.City : PinKind.Outpost,
                        Target = e, At = VillagerBody.Centre(p.Site), Name = Outposts.Name(em, e), Count = taken ? PostRaids.DaysLeft(em, e, now) : 0,
                    });
                }
            if (em.HasComponent<ColonyBanner>(colony))
                into.Add(new MapPin { Kind = PinKind.Banner, Target = colony, At = VillagerBody.Centre(em.GetComponentData<ColonyBanner>(colony).Cell), Name = Settlements.Name(em, colony) });
            // H1-4: o estandarte fora do lugar, onde está (a vila sabe: "Ver estandarte" já leva até ele).
            BannerState banner = Banners.Of(em);
            if (banner.Place != BannerPlace.Home)
                into.Add(new MapPin { Kind = PinKind.BannerOut, At = banner.Place is BannerPlace.Ground or BannerPlace.Camp ? VillagerBody.Centre(banner.Cell) : banner.At, Name = "Estandarte" });
        }

        static void Neighbours(EntityManager em, List<MapPin> into)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Town>());
            using var towns = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (t.Known) into.Add(new MapPin { Kind = PinKind.Town, Target = e, At = new float3(t.Location.x + 0.5f, 0f, t.Location.y + 0.5f), Name = t.Name.ToString(), Band = Diplomacy.Band(em, e) });
            }
        }

        static void Threats(EntityManager em, Entity colony, List<MapPin> into)
        {
            if (em.HasBuffer<OrcRoadKnown>(colony))
                foreach (OrcRoadKnown k in em.GetBuffer<OrcRoadKnown>(colony, true)) into.Add(new MapPin { Kind = PinKind.Known, At = VillagerBody.Centre(k.Cell), Name = "Trecho conhecido dos orcs" });
            if (em.HasBuffer<PredatorLair>(colony))
                foreach (PredatorLair den in em.GetBuffer<PredatorLair>(colony, true))
                    if (den.Found) into.Add(new MapPin { Kind = den.Kind == WildAnimalKind.Bear ? PinKind.BearDen : PinKind.WolfDen, At = VillagerBody.Centre(den.At), Name = den.Kind == WildAnimalKind.Bear ? "Toca de urso" : "Toca de lobos" });
            foreach (Entity home in OrcCamps.All(em)) // EXTRA-11: cada acampamento visto, com o clã dele
            {
                OrcCamp camp = em.GetComponentData<OrcCamp>(home);
                if (camp.SeenAt > 0)
                    into.Add(new MapPin { Kind = PinKind.Camp, Target = home, At = new float3(camp.Location.x + 0.5f, camp.Center.y, camp.Location.y + 0.5f),
                        Name = "Acampamento " + ClanRules.Name(camp.Clan), People = camp.SeenWarriors, Count = camp.CampId });
            }
        }

        // ------------------------------------------------------------------ grupos

        /// <summary>A célula do primeiro da fila de um grupo: na rota, ou onde ele está a pé.</summary>
        public static int3 CellOf(EntityManager em, Entity g, in TravelGroup t) => (int3)math.floor(PlaceOf(em, g, t) + new float3(0f, 0.01f, 0f));

        /// <summary>Onde o grupo está: na rota, entre a célula de Progress e a seguinte; numa área viva (ou antes de
        /// partir), onde está o primeiro membro.</summary>
        public static float3 PlaceOf(EntityManager em, Entity g, in TravelGroup t)
        {
            DynamicBuffer<TravelMember> members = em.GetBuffer<TravelMember>(g, true);
            Entity first = Entity.Null;
            int slot = int.MaxValue;
            bool road = false;
            foreach (TravelMember m in members)
            {
                if (!em.Exists(m.Member)) continue;
                road |= m.Stage == TravelStage.OnRoad;
                if (m.Slot >= slot) continue;
                slot = m.Slot;
                first = m.Member;
            }
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(g, true);
            if (!road && first != Entity.Null) return Travel.PositionOf(em, first);
            if (route.Length == 0) return first != Entity.Null ? Travel.PositionOf(em, first) : VillagerBody.Centre(t.From);
            float at = math.clamp(t.Progress, 0f, route.Length - 1);
            int i = (int)at;
            return math.lerp(VillagerBody.Centre(route[i].Cell), VillagerBody.Centre(route[math.min(i + 1, route.Length - 1)].Cell), at - i);
        }

        /// <summary>A tarefa de um grupo, pelo recado, pela carroça e pelo que os membros foram fazer.</summary>
        public static PinTask TaskOf(EntityManager em, Entity g, in TravelGroup t)
        {
            switch (t.Errand)
            {
                case TravelErrand.Tribute: return PinTask.Tribute;
                case TravelErrand.Works: return PinTask.Works;
                case TravelErrand.Expedition: return PinTask.Expedition;
                case TravelErrand.Assault: return PinTask.Assault;
                case TravelErrand.Help: return PinTask.Help;
                case TravelErrand.Mend: return PinTask.Mend;
                case TravelErrand.Salvage: return PinTask.Cart;
                case TravelErrand.Rescue: return PinTask.Rescue;
                case TravelErrand.Embassy: return PinTask.Embassy;
                case TravelErrand.Home: return PinTask.Home;
                case TravelErrand.Raid: case TravelErrand.Return: case TravelErrand.Ambush: case TravelErrand.WarBand: return PinTask.Raid;
                case TravelErrand.Visit: case TravelErrand.Envoy: case TravelErrand.Ally: return PinTask.Visitor;
                case TravelErrand.Migration: return PinTask.Clan;
            }
            if (t.Faction == TravelFaction.Orcs) return PinTask.Raid;
            if (t.Faction == TravelFaction.Neighbour) return PinTask.Visitor;
            if (em.HasComponent<TravelCart>(g)) return PinTask.Cart;
            bool byGame = em.HasComponent<SentByGame>(g);
            if (byGame && em.GetComponentData<SentByGame>(g).Home) return PinTask.Home;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g, true)) if (em.Exists(m.Member) && em.HasComponent<PostRelief>(m.Member)) return PinTask.Help;
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g, true)) if (em.Exists(m.Member) && Outposts.Moving(em, m.Member)) return PinTask.Move;
            if (byGame) return PinTask.Cart; // quem foi buscar a carroça parada
            // Lutadores mandados a um ponto (cortar o caminho do clã, atacar o acampamento dele); os outros são quem
            // largou a carroça numa luta e volta a pé.
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g, true)) if (em.Exists(m.Member) && Combat.Fighter(em, m.Member)) return PinTask.Assault;
            return PinTask.None;
        }

        public static PinState StateOf(EntityManager em, Entity g, in TravelGroup t, double now, out PinStop stop)
        {
            stop = PinStop.None;
            if (t.State == TravelState.Planning || t.Replanning) return PinState.Planning;
            if (t.State == TravelState.Meeting) return PinState.Fighting;
            if (BrokenCart(em, g)) { stop = PinStop.Broken; return PinState.Stopped; } // EXTRA-8
            if (t.Asleep) return PinState.Sleeping;
            if (t.Blocked) { stop = t.NoWood ? PinStop.NoWood : PinStop.Cut; return PinState.Stopped; }
            if (now < t.MealUntil) return PinState.Eating;
            if (t.State == TravelState.Stopped && t.Faction == TravelFaction.Village && !t.Building && WeatherSystem.KindNow(em) == WeatherKind.Blizzard)
            {
                stop = PinStop.Blizzard;
                return PinState.Stopped;
            }
            if (t.Homeward || t.Errand == TravelErrand.Home || (em.HasComponent<SentByGame>(g) && em.GetComponentData<SentByGame>(g).Home)) return PinState.Returning;
            if (t.Progress >= t.Arrive && em.GetBuffer<TravelStep>(g, true).Length > 0)
            {
                if (t.Errand == TravelErrand.Expedition) return PinState.Exploring;
                if (t.Errand == TravelErrand.Works) return PinState.Working;
            }
            return PinState.Going;
        }

        static bool BrokenCart(EntityManager em, Entity g)
        {
            if (!em.HasComponent<TravelCart>(g)) return false;
            Entity cart = em.GetComponentData<TravelCart>(g).Cart;
            return em.Exists(cart) && em.HasComponent<Cart>(cart) && em.GetComponentData<Cart>(cart).Broken;
        }

        /// <summary>O marcador de um grupo da vila.</summary>
        public static MapPin GroupPin(EntityManager em, Entity g, double now)
        {
            TravelGroup t = em.GetComponentData<TravelGroup>(g);
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            var pin = new MapPin
            {
                Kind = PinKind.Group, Target = g, At = PlaceOf(em, g, t), Task = TaskOf(em, g, t), State = StateOf(em, g, t, now, out PinStop stop), Stop = stop,
                People = em.GetBuffer<TravelMember>(g, true).Length, Faction = t.Faction, Hours = travel != null ? travel.SecondsLeft(g) / Hour : 0f,
            };
            if (em.HasComponent<TravelCart>(g))
            {
                List<Entity> herd = AnimalRoad.WithCart(em, em.GetComponentData<TravelCart>(g).Cart);
                pin.Heads = herd.Count;
                if (herd.Count > 0) pin.Herd = em.GetComponentData<Animal>(herd[0]).Kind;
            }
            // A carroça leva o nome de quem a conduz; os outros, o da tarefa (a tela o escreve).
            Entity named = em.HasComponent<TravelCart>(g) ? em.GetComponentData<TravelCart>(g).Driver : Entity.Null;
            if (named == Entity.Null && pin.People == 1) named = em.GetBuffer<TravelMember>(g, true)[0].Member;
            if (em.HasComponent<TravelCart>(g) && em.Exists(em.GetComponentData<TravelCart>(g).Cart)) pin.Fragile = CartCare.Fragile(em.GetComponentData<Cart>(em.GetComponentData<TravelCart>(g).Cart));
            if (named != Entity.Null && em.Exists(named) && em.HasComponent<Villager>(named)) pin.Name = em.GetComponentData<Villager>(named).Name.ToString();
            return pin;
        }

        static void Groups(EntityManager em, double now, List<MapPin> into)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<TravelGroup>(), ComponentType.ReadOnly<TravelStep>(), ComponentType.ReadOnly<TravelMember>());
            using var groups = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
            {
                if (em.GetComponentData<TravelGroup>(g).Faction != TravelFaction.Village || em.GetBuffer<TravelMember>(g, true).Length == 0) continue;
                into.Add(GroupPin(em, g, now));
            }
        }

        /// <summary>Os grupos dos outros, onde alguém os viu, até sumirem do mapa.</summary>
        static void Others(EntityManager em, Entity colony, MapLayers layers, double now, List<MapPin> into)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<MapSeen>());
            if (q.IsEmpty) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                MapSeen seen = em.GetComponentData<MapSeen>(e);
                if (!seen.Fresh(now)) continue;
                var pin = new MapPin { Kind = PinKind.Other, Target = e, At = VillagerBody.Centre(seen.Cell), People = seen.People, SeenAt = seen.At, Faction = TravelFaction.Orcs, Task = PinTask.Raid };
                if (em.HasComponent<TravelGroup>(e))
                {
                    TravelGroup t = em.GetComponentData<TravelGroup>(e);
                    pin.Faction = t.Faction;
                    pin.Task = TaskOf(em, e, t);
                }
                else if (e != colony) pin.Task = PinTask.Patrol;
                // Quem ameaça é da camada Ameaças; quem vem em paz, da camada Gente.
                bool threat = pin.Task is PinTask.Raid or PinTask.Patrol or PinTask.Clan;
                if ((layers & (threat ? MapLayers.Threats : MapLayers.People)) == 0) continue;
                into.Add(pin);
            }
        }

        /// <summary>A carroça parada fora de assentamento (a estacionada dentro de um é do lugar).</summary>
        static void ParkedCarts(EntityManager em, Entity colony, List<MapPin> into)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Cart>());
            if (q.IsEmpty) return;
            using var carts = q.ToEntityArray(Allocator.Temp);
            SettlementMap map = null;
            foreach (Entity e in carts)
            {
                Cart c = em.GetComponentData<Cart>(e);
                if (c.Group != Entity.Null && em.Exists(c.Group)) continue;
                if (map == null) { map = new SettlementMap(); map.Refresh(em); }
                if (!Outside(em, colony, map, c.Cell)) continue;
                into.Add(CartPin(em, e));
            }
        }

        public static MapPin CartPin(EntityManager em, Entity cart)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            return new MapPin
            {
                Kind = PinKind.Cart, Target = cart, At = VillagerBody.Centre(c.Cell), Task = PinTask.Cart, State = PinState.Stopped,
                Stop = c.Broken ? PinStop.Broken : CartCare.MustMend(c) ? PinStop.NeedsMending : c.Hold == CartHold.NoWay ? PinStop.NoWay : PinStop.NoDriver,
                Count = c.Broken ? c.SeenPiles : Ambushes.Piles(em, cart), Name = "Carroça", SeenAt = c.BrokenSince, Fragile = CartCare.Fragile(c), Patched = c.Patched,
            };
        }

        /// <summary>Fora da área da vila e de todo posto, cidade ou ruína.</summary>
        public static bool Outside(EntityManager em, Entity colony, SettlementMap map, int3 cell)
        {
            if (map.Of(VillagerBody.Centre(cell)) != map.Village) return false;
            if (!em.HasComponent<ColonyBanner>(colony)) return true;
            int2 size = Settlements.ColumnSize(em);
            int2 home = Settlements.ColumnOf(em.GetComponentData<ColonyBanner>(colony).Cell, size), here = Settlements.ColumnOf(cell, size);
            return math.cmax(math.abs(home - here)) > SettlementRules.VillageRadius;
        }

        // ------------------------------------------------------------------ palavras

        public static string TaskName(PinTask task) => task switch
        {
            PinTask.Cart => "carroça", PinTask.Expedition => "expedição", PinTask.Works => "frente de obra", PinTask.Assault => "ataque",
            PinTask.Help => "ajuda", PinTask.Rescue => "socorro", PinTask.Embassy => "emissário", PinTask.Tribute => "tributo", PinTask.Move => "mudança",
            PinTask.Home => "de volta", PinTask.Raid => "bando orc", PinTask.Patrol => "patrulha orc", PinTask.Visitor => "visita", PinTask.Clan => "clã orc", PinTask.Mend => "conserto",
            _ => "grupo",
        };

        /// <summary>O estado numa palavra; parado, com o motivo.</summary>
        public static string StateName(PinState state, PinStop stop) => state switch
        {
            PinState.Returning => "voltando", PinState.Planning => "planejando", PinState.Eating => "comendo", PinState.Sleeping => "dormindo",
            PinState.Fighting => "em luta", PinState.Exploring => "explorando", PinState.Working => "na obra",
            PinState.Stopped => stop switch
            {
                PinStop.Cut => "caminho cortado", PinStop.NoWood => "falta madeira", PinStop.Blizzard => "nevasca",
                PinStop.NoDriver => "sem condutor", PinStop.Broken => "quebrada", PinStop.NeedsMending => "precisa de conserto", PinStop.NoWay => "sem caminho", _ => "parado",
            },
            _ => "a caminho",
        };

        /// <summary>Horas para o pino: "5 h", "40 min" (null: não se sabe).</summary>
        public static string HoursText(float hours) => hours <= 0f ? null : hours < 1f ? $"{math.max(5, (int)math.round(hours * 12f) * 5)} min" : $"{(int)math.round(hours)} h";
    }
}
