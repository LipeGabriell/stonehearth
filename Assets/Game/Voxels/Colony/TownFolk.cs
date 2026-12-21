using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Um morador conhecido de uma vila vizinha à vista (H3-2): figurante enquanto a área da vila
    /// está carregada. Não tem fome, sono nem estoque, não recebe ordem e não vai para o save (quem
    /// ele é fica na lista da vila).
    /// </summary>
    public struct TownFigurant : IComponentData
    {
        public Entity Town;
        /// <summary>O índice dele na lista de moradores conhecidos.</summary>
        public int Index;
        /// <summary>Dentro da casa dele (onde dorme), e o meio da vila (onde anda de dia).</summary>
        public int3 Home, Centre;
    }

    /// <summary>Um morador que veio de uma vila vizinha (H3-2): se ela vira inimiga, ele fica, com um pensamento.</summary>
    public struct MovedFrom : IComponentData
    {
        public Entity Town;
    }

    /// <summary>Onde ficam as casas de uma vila vizinha e quem está à vista nela.</summary>
    public static class TownFolk
    {
        /// <summary>A célula de dentro da k-ésima casa erguida (na ordem em que os lotes se erguem), ou o meio da vila.</summary>
        public static int3 House(in TerrainContext ctx, in Town t, int k)
        {
            int n = 0;
            for (int i = 0; i < 25; i++)
            {
                int slot = (12 + 7 * i) % 25;
                if ((t.VillageLots & (1 << slot)) == 0) continue;
                if (n++ != k) continue;
                int2 p = t.Location + new int2(slot % 5 - 2, slot / 5 - 2) * 7;
                return new int3(p.x, TerrainGenerator.Column(p.x, p.y, ctx).Surface + 1, p.y);
            }
            return new int3(t.Location.x, TerrainGenerator.Column(t.Location.x, t.Location.y, ctx).Surface + 1, t.Location.y);
        }

        public static int Houses(in Town t) => math.countbits((uint)t.VillageLots);

        /// <summary>Os figurantes de uma vila (no mundo agora).</summary>
        public static void Of(EntityManager em, Entity town, List<Entity> into)
        {
            into.Clear();
            using var q = em.CreateEntityQuery(typeof(TownFigurant));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<TownFigurant>(e).Town == town) into.Add(e);
        }

        /// <summary>Quem da lista está fora da vila agora: o mercador em visita, guardas na caravana ou em viagem, o enviado.</summary>
        public static bool Away(EntityManager em, Entity town, int index)
        {
            Town t = em.GetComponentData<Town>(town);
            if (t.Trader != Entity.Null && em.Exists(t.Trader) && em.HasComponent<TraderVisit>(t.Trader) && em.GetComponentData<TraderVisit>(t.Trader).Person == index) return true;
            using var q = em.CreateEntityQuery(typeof(NeighbourFolk));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                NeighbourFolk f = em.GetComponentData<NeighbourFolk>(e);
                if (f.Town == town && f.Who == index + 1 && !em.HasComponent<TownFigurant>(e)) return true;
            }
            return false;
        }

        /// <summary>
        /// A vila à vista: com a área dela carregada, cada morador conhecido que está em casa aparece
        /// (o guarda como personagem da facção Vizinho); sem a área, ou arrasada, somem.
        /// </summary>
        public static void Keep(EntityManager em, Entity town, bool loaded, in TerrainContext ctx, List<Entity> scratch)
        {
            Of(em, town, scratch);
            TownDiplomacy d = Diplomacy.Of(em, town);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            bool empty = d.Destroyed || now < d.RuinUntil;
            if (!loaded || empty || !em.HasBuffer<TownResident>(town))
            {
                foreach (Entity e in scratch) em.DestroyEntity(e);
                return;
            }
            var present = new HashSet<int>();
            foreach (Entity e in scratch)
            {
                int i = em.GetComponentData<TownFigurant>(e).Index;
                DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
                bool gone = i >= list.Length || list[i].Gone || Away(em, town, i) || (d.Enemy && list[i].Role == ResidentRole.Guard);
                if (gone || em.HasComponent<KnockedOut>(e)) { if (gone) em.DestroyEntity(e); continue; }
                // Figurante: sem fome nem sono.
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(e);
                n.Food = 1f;
                n.Energy = 1f;
                n.Mood = 1f;
                em.SetComponentData(e, n);
                present.Add(i);
            }
            Town t = em.GetComponentData<Town>(town);
            int houses = math.max(1, Houses(t));
            int3 centre = House(ctx, t, -1);
            var reader = VoxelReader.Create(em);
            if (!Nav.TryStandNear(ref reader, centre.xz, centre.y, 8, out int3 middle)) middle = centre;
            int count = em.GetBuffer<TownResident>(town).Length;
            for (int i = 0; i < count; i++)
            {
                if (present.Contains(i)) continue;
                TownResident r = em.GetBuffer<TownResident>(town)[i];
                if (r.Gone || Away(em, town, i)) continue;
                if (d.Enemy && r.Role == ResidentRole.Guard) continue; // em guerra, os guardas são soldados (WarBands)
                int3 home = House(ctx, t, r.House % houses);
                // Na frente da porta (a casa abre para −z), ou perto do meio da vila.
                if (!Nav.TryStandNear(ref reader, home.xz + new int2(0, -3), home.y, 4, out int3 at)
                    && !Nav.TryStandNear(ref reader, middle.xz, middle.y, 8, out at)) continue;
                bool guard = r.Role == ResidentRole.Guard;
                Entity v = NeighbourCaravans.Spawn(em, town, r.Name.ToString(), at, guard ? Profession.Guard : r.Profession, r.Look, guard, i + 1);
                Villager villager = em.GetComponentData<Villager>(v);
                villager.Trait = r.Trait;
                villager.Experience = r.Level >= 2 ? Professions.ExpertAt : r.Level == 1 ? Professions.ExperiencedAt : 0;
                em.SetComponentData(v, villager);
                if (!guard) em.RemoveComponent<NeighbourFolk>(v); // só o guarda é personagem que luta
                em.AddComponentData(v, new TownFigurant { Town = town, Index = i, Home = home, Centre = middle });
            }
        }

        /// <summary>Clicar num morador à vista: quem ele é (índice na lista), ou −1.</summary>
        public static int Resident(EntityManager em, Entity v, out Entity town)
        {
            town = Entity.Null;
            if (em.HasComponent<TownFigurant>(v))
            {
                TownFigurant f = em.GetComponentData<TownFigurant>(v);
                town = f.Town;
                return f.Index;
            }
            if (em.HasComponent<NeighbourFolk>(v))
            {
                NeighbourFolk f = em.GetComponentData<NeighbourFolk>(v);
                town = f.Town;
                return f.Who - 1;
            }
            if (em.HasComponent<TraderVisit>(v))
            {
                TraderVisit t = em.GetComponentData<TraderVisit>(v);
                town = t.Town;
                return t.Person;
            }
            return -1;
        }
    }

    public partial class VillagerSystem
    {
        /// <summary>
        /// Um figurante da vila vizinha (H3-2): o guarda luta contra orcs por perto; de dia anda entre
        /// as casas e para um pouco; à noite entra em casa e dorme lá. Com a vila em guerra e gente
        /// do jogador por perto, foge para dentro de casa.
        /// </summary>
        void DoFigurant(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            TownFigurant f = em.GetComponentData<TownFigurant>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            bool night = _time.IsNight || _time.Hour >= WorldTime.NightStarts - 1f;
            bool hide = night || (em.Exists(f.Town) && Diplomacy.Enemy(em, f.Town) && PlayersNear(body.Position));
            if (em.HasComponent<NeighbourFolk>(v) && OrcNear(body.Position))
            {
                if (body.Sleeping) { body.Sleeping = false; em.SetComponentData(v, body); }
                NeighbourFight(v);
                return;
            }
            if (hide)
            {
                if (task.Step < 20)
                {
                    if (body.Sleeping) { body.Sleeping = false; em.SetComponentData(v, body); }
                    if (!body.Position.Equals(VillagerBody.Centre(f.Home)) && !StartWalk(v, f.Home)) { Next(v, ref task, 21, 5f); return; }
                    Next(v, ref task, 20);
                    SetStatus(v, night ? "indo para casa" : "fugindo para casa");
                    return;
                }
                if (night && !body.Sleeping)
                {
                    body.Sleeping = true;
                    em.SetComponentData(v, body);
                }
                SetStatus(v, night ? "dormindo em casa" : "escondido em casa");
                task.Timer -= _dt;
                if (task.Timer > 0f) { em.SetComponentData(v, task); return; }
                Next(v, ref task, 20, 4f);
                return;
            }
            if (body.Sleeping) { body.Sleeping = false; em.SetComponentData(v, body); }
            if (task.Step < 10 || task.Step >= 20)
            {
                // Um ponto perto da casa dele ou do meio da vila (do hash: não mexe no sorteio de ninguém).
                var roll = new Unity.Mathematics.Random(math.max(1u, math.hash(new int3(v.Index, (int)_now, f.Index))));
                int3 around = roll.NextBool() ? f.Home : f.Centre;
                int2 spot = around.xz + roll.NextInt2(-DiplomacyRules.FolkWander / 2, DiplomacyRules.FolkWander / 2 + 1);
                if (!Nav.TryStandNear(ref _w, spot, around.y, 4, out int3 goal) || !StartWalk(v, goal)) { Next(v, ref task, 11, 3f); return; }
                Next(v, ref task, 10, roll.NextFloat(4f, 10f));
                SetStatus(v, "andando pela vila");
                return;
            }
            task.Timer -= _dt;
            if (task.Timer > 0f) { em.SetComponentData(v, task); return; }
            Finish(v);
        }

        bool OrcNear(float3 at)
        {
            using var q = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<Travelling>(), ComponentType.Exclude<AtCamp>());
            if (q.IsEmpty) return false;
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in all) if (r.Health > 0f && math.distance(r.Position, at) <= TravelRules.QuietReach * 1.5f) return true;
            return false;
        }

        bool PlayersNear(float3 at)
        {
            using var q = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(), ComponentType.Exclude<Travelling>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (EntityManager.GetComponentData<Villager>(e).IsTrader) continue;
                if (math.distance(EntityManager.GetComponentData<VillagerBody>(e).Position, at) <= DiplomacyRules.FolkWander * 2f) return true;
            }
            return false;
        }
    }
}
