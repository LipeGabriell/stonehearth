using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um personagem da facção Vizinho (H2-3): o mercador ou um guarda da caravana de uma vila vizinha.</summary>
    public struct NeighbourFolk : IComponentData
    {
        public Entity Town;
        [MarshalAs(UnmanagedType.U1)] public bool Guard;
        /// <summary>H3-2: qual morador conhecido da vila é (índice + 1; 0: ninguém da lista).</summary>
        public int Who;
    }

    /// <summary>Um de fora que morreu na estrada: some no começo do próximo quadro.</summary>
    public struct NeighbourDead : IComponentData { }

    /// <summary>No grupo de viagem da caravana vizinha: de onde vem, o que leva para vender (pilhas) e se o jogador mandou ajuda.</summary>
    public struct NeighbourCaravan : IComponentData
    {
        public Entity Town;
        public Item Goods;
        public int Stacks;
        [MarshalAs(UnmanagedType.U1)] public bool Helped;
    }

    /// <summary>
    /// A caravana de uma vila vizinha (H2-3): a carroça, o mercador e de 1 a 3 guardas, todos
    /// personagens da facção Vizinho, que viajam pela rota de carroça entre as vilas (BASE-2) e
    /// lutam contra orcs. Chegando, a visita acontece como antes; perdendo a luta, a visita é
    /// cancelada. Morto não volta: a vila de origem perde 1 de população por morto.
    /// </summary>
    public static class NeighbourCaravans
    {
        /// <summary>Guardas da caravana: 1, mais 1 a cada 40 de população, até 3.</summary>
        public static int Guards(int population) => math.clamp(1 + population / CartRules.GuardsPerPopulation, 1, CartRules.MostGuards);

        /// <summary>O grupo da caravana de uma vila na estrada, ou Null.</summary>
        public static Entity GroupOf(EntityManager em, Entity town)
        {
            using var q = em.CreateEntityQuery(typeof(NeighbourCaravan), typeof(TravelGroup));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in all) if (em.GetComponentData<NeighbourCaravan>(g).Town == town) return g;
            return Entity.Null;
        }

        /// <summary>A caravana sai da vila vizinha pela rota de carroça. Falso quando não dá (sem rota, sem o sistema de viagem).</summary>
        public static bool Send(EntityManager em, Entity town, double now)
        {
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            if (travel == null || !em.HasBuffer<OutpostRoad>(town)) return false;
            DynamicBuffer<OutpostRoad> road = em.GetBuffer<OutpostRoad>(town, true);
            if (road.Length < 2) return false;
            Town t = em.GetComponentData<Town>(town);
            int3 start = road[road.Length - 1].Cell;
            var members = new List<Entity>();
            // O mercador é o comerciante da vila que vem a seguir (o mesmo rosto que chega para a visita).
            TownResident.Ensure(em, town);
            DynamicBuffer<TownResident> traders = em.GetBuffer<TownResident>(town);
            int merchant = TownResident.Next(traders);
            TownResident person = traders[merchant];
            members.Add(Spawn(em, town, person.Name.ToString(), start, Profession.Worker, person.Look, false, merchant + 1));
            // H3-2: os guardas são os da lista de moradores conhecidos, com nome e rosto.
            int guards = 0;
            for (int i = 0; i < em.GetBuffer<TownResident>(town).Length && guards < Guards(t.Population); i++)
            {
                TownResident r = em.GetBuffer<TownResident>(town)[i];
                if (r.Role != ResidentRole.Guard || r.Gone) continue;
                members.Add(Spawn(em, town, r.Name.ToString(), start, Profession.Guard, r.Look, true, i + 1));
                guards++;
            }
            Entity g = travel.SendCaravan(town, members, t.Produces1);
            if (g != Entity.Null)
            {
                NeighbourCaravan load = em.GetComponentData<NeighbourCaravan>(g);
                load.Stacks = Residents.CaravanStacks(em, town, t.Produces1); // H3-2: o dobro do item de um artesão amigo
                em.SetComponentData(g, load);
                AnimalTrade.Board(em, town, caravan: true); // EXTRA-7: os animais encomendados vêm com ela
                AnimalTrade.SetCaravanPace(em, g, town);
            }
            if (g == Entity.Null)
            {
                foreach (Entity m in members) em.DestroyEntity(m);
                return false;
            }
            ColonyLog.Post(em, $"Uma caravana saiu de {t.Name} com {guards} {(guards == 1 ? "guarda" : "guardas")}.", MessageKind.Trade, start);
            return true;
        }

        public static Entity Spawn(EntityManager em, Entity town, string name, int3 at, Profession profession, uint look, bool guard, int who = 0)
        {
            Entity v = ColonySetup.SpawnVillager(em, name, at, profession, look, trader: true);
            em.SetComponentData(v, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
            em.AddComponentData(v, new NeighbourFolk { Town = town, Guard = guard, Who = who });
            return v;
        }

        /// <summary>A caravana chegou à área da vila: os de fora somem do mapa e o comerciante entra ali, como antes.</summary>
        public static void Arrived(EntityManager em, Entity g, int3 cell)
        {
            NeighbourCaravan c = em.GetComponentData<NeighbourCaravan>(g);
            if (em.Exists(c.Town) && em.HasComponent<Town>(c.Town))
            {
                Town t = em.GetComponentData<Town>(c.Town);
                t.Visitor.Arrived = true;
                t.Visitor.Cell = cell;
                if (c.Helped)
                {
                    em.SetComponentData(c.Town, t);
                    Diplomacy.Change(em, c.Town, DiplomacyRules.CaravanSaved);
                    t = em.GetComponentData<Town>(c.Town);
                    ColonyLog.Post(em, $"{t.Name} agradece a ajuda na estrada.", MessageKind.Trade, cell);
                }
                em.SetComponentData(c.Town, t);
            }
            Dissolve(em, g);
        }

        /// <summary>O grupo e quem ainda está nele somem (chegaram, ou a visita foi cancelada).</summary>
        public static void Dissolve(EntityManager em, Entity g)
        {
            if (!em.Exists(g)) return;
            var left = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(g)) left.Add(m.Member);
            foreach (Entity m in left) if (em.Exists(m) && em.HasComponent<NeighbourFolk>(m)) em.DestroyEntity(m);
            em.DestroyEntity(g);
        }

        /// <summary>Um personagem vizinho caído não fica no chão: morre ali, e a vila de origem perde 1 de população.</summary>
        public static void Fell(EntityManager em, Entity v)
        {
            NeighbourFolk f = em.GetComponentData<NeighbourFolk>(v);
            string name = em.GetComponentData<Villager>(v).Name.ToString();
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;
            if (em.Exists(f.Town) && em.HasComponent<Town>(f.Town))
            {
                Town t = em.GetComponentData<Town>(f.Town);
                t.Population = math.max(0, t.Population - 1);
                em.SetComponentData(f.Town, t);
                bool road = em.HasComponent<Travelling>(v) || em.HasComponent<OnJourney>(v);
                ColonyLog.Post(em, $"{name}, {(f.Guard ? "guarda" : "mercador")} de {t.Name}, morreu{(road ? " na estrada" : "")}.", MessageKind.Danger, at);
                // H3-2: um morador conhecido morto: o aprendiz assume em 5 dias.
                double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                if (f.Who > 0 && em.HasBuffer<TownResident>(f.Town)) Residents.Died(em, f.Town, f.Who - 1, now, null);
                Diplomacy.NeighbourFell(em, v, f, now);
            }
            ShareCollectors.DropLoad(em, v); // M-028: o que já tinha buscado fica no chão
            // Some no começo do próximo quadro (TravelSystem): outros ainda podem estar olhando para ele neste.
            em.AddComponent<NeighbourDead>(v);
            em.AddComponentData(v, new KnockedOut { DiesAt = double.MaxValue });
        }

        /// <summary>Tira uma pilha do que a caravana leva (o que a vila produz). Falso quando não há mais.</summary>
        public static bool TakePile(EntityManager em, Entity g, out Item item, out int count)
        {
            item = default;
            count = 0;
            if (!em.Exists(g) || !em.HasComponent<NeighbourCaravan>(g)) return false;
            NeighbourCaravan c = em.GetComponentData<NeighbourCaravan>(g);
            if (c.Stacks <= 0) return false;
            c.Stacks--;
            em.SetComponentData(g, c);
            item = c.Goods;
            count = OutpostRules.StackSize;
            return true;
        }

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class CaravanSave
        {
            public string town;
            public float progress;
            public int goods, stacks;
            public bool helped;
            public List<GameSave.V3> route = new List<GameSave.V3>();
            public List<MemberSave> members = new List<MemberSave>();
            /// <summary>EXTRA-4: onde e quando os nossos a viram.</summary>
            public MapSeen.Save seen = new MapSeen.Save();
        }

        [Serializable]
        public sealed class MemberSave
        {
            public string name;
            public uint look;
            public bool guard;
            public int who;
            public float health, food, energy;
        }

        /// <summary>As caravanas vizinhas na estrada. Uma pega no meio de um encontro volta à estrada no mesmo ponto.</summary>
        public static List<CaravanSave> Capture(EntityManager em)
        {
            var list = new List<CaravanSave>();
            using var q = em.CreateEntityQuery(typeof(NeighbourCaravan), typeof(TravelGroup));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in all)
            {
                NeighbourCaravan c = em.GetComponentData<NeighbourCaravan>(g);
                if (!em.Exists(c.Town) || !em.HasComponent<Town>(c.Town)) continue;
                TravelGroup t = em.GetComponentData<TravelGroup>(g);
                var dto = new CaravanSave
                {
                    town = em.GetComponentData<Town>(c.Town).Name.ToString(), progress = t.Progress, goods = (int)c.Goods, stacks = c.Stacks, helped = c.Helped,
                    seen = MapSeen.Capture(em, g),
                };
                foreach (TravelStep s in em.GetBuffer<TravelStep>(g)) dto.route.Add(new GameSave.V3(s.Cell));
                foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                {
                    if (!em.Exists(m.Member) || !em.HasComponent<NeighbourFolk>(m.Member)) continue;
                    Villager v = em.GetComponentData<Villager>(m.Member);
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(m.Member);
                    dto.members.Add(new MemberSave { name = v.Name.ToString(), look = v.Look, guard = em.GetComponentData<NeighbourFolk>(m.Member).Guard, who = em.GetComponentData<NeighbourFolk>(m.Member).Who, health = n.Health, food = n.Food, energy = n.Energy });
                }
                if (dto.members.Count > 0) list.Add(dto);
            }
            return list;
        }

        public static void Restore(EntityManager em, List<CaravanSave> saved)
        {
            if (saved == null || saved.Count == 0) return;
            TravelSystem travel = em.World.GetExistingSystemManaged<TravelSystem>();
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            foreach (CaravanSave dto in saved)
            {
                Entity town = Entity.Null;
                foreach (Entity e in towns) if (em.GetComponentData<Town>(e).Name.ToString() == dto.town) town = e;
                if (town == Entity.Null || travel == null || dto.route == null || dto.route.Count < 2) continue;
                var route = new List<int3>();
                foreach (GameSave.V3 c in dto.route) route.Add(c.I);
                int3 at = route[math.clamp((int)dto.progress, 0, route.Count - 1)];
                var members = new List<Entity>();
                foreach (MemberSave m in dto.members)
                {
                    Entity v = Spawn(em, town, m.name, at, m.guard ? Profession.Guard : Profession.Worker, m.look, m.guard, m.who);
                    em.SetComponentData(v, new VillagerNeeds { Food = m.food, Energy = m.energy, Mood = 1f, Health = math.max(0.11f, m.health) });
                    members.Add(v);
                }
                Entity g = travel.RestoreCaravan(town, members, route, dto.progress,
                    new NeighbourCaravan { Goods = (Item)dto.goods, Stacks = dto.stacks, Helped = dto.helped });
                if (g == Entity.Null) foreach (Entity v in members) em.DestroyEntity(v);
                else MapSeen.Restore(em, g, dto.seen);
            }
        }
    }
}
