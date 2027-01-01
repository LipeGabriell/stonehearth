using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Égide de cinzas em alguém: para os tiros até acabar a carga ou o prazo (relógio do jogo).</summary>
    public struct AshAegis : IComponentData
    {
        public double Until;
        public byte Charges;
        /// <summary>Para onde ela fica virada.</summary>
        public float Heading;
    }

    /// <summary>Coração da forja numa forja ou fornalha, até Until (relógio do jogo).</summary>
    public struct ForgeHeart : IComponentData
    {
        public double Until;
        /// <summary>A última peça pagou o combustível ímpar: a próxima não paga.</summary>
        public bool Paid;
    }

    /// <summary>Onde a Fênix deste Mago vai se desfazer e curar (o jogador escolhe junto com a linha).</summary>
    public struct PhoenixRest : IComponentData
    {
        public int3 Cell;
    }

    /// <summary>A cura que a Fênix deixa onde se desfaz: de Starts a Until, no relógio do jogo.</summary>
    public struct PhoenixHeal : IComponentData
    {
        public float3 At;
        public double Starts, Until;
    }

    /// <summary>EXTRA-13: as magias do Mago que não existiam.</summary>
    public static class FireSpells
    {
        public const float LanceCost = 15f, LancePrep = 2f, LanceReach = 14f, LanceRecharge = 8f, LanceWeight = 1.5f;
        /// <summary>A meia largura da lança, além do corpo do alvo.</summary>
        public const float LanceWide = 0.6f;
        public const float StepCost = 12f, StepPrep = 0.3f, StepReach = 8f, StepRecharge = 20f;
        public const int StepClimb = 2;
        /// <summary>Até tantos passos a pé conta como o mesmo lado da parede.</summary>
        const int StepWay = 24;
        /// <summary>No automático: a lança com tantos na linha; o passo com tantos a até StepDanger.</summary>
        public const int LanceEnemies = 2, StepEnemies = 2;
        public const float StepDanger = 2f;

        static readonly List<SpellTarget> s_near = new List<SpellTarget>();
        static readonly List<int3> s_path = new List<int3>(), s_goal = new List<int3>();

        // ------------------------------------------------------------------ Égide de cinzas

        public const float AegisCost = 20f, AegisPrep = 1f, AegisReach = 8f, AegisRecharge = 25f, AegisSeconds = 15f;
        public const int AegisCharges = 3;
        /// <summary>O que cai a até tantos blocos de quem ela protege bate nela.</summary>
        const float AegisWide = 1.5f;

        public static string AegisNoTarget(EntityManager em, Entity target) => DruidSpells.Friend(em, target) ? null : "escolha alguém da vila";

        public static void Aegis(EntityManager em, Entity target, double now)
        {
            float3 at = em.GetComponentData<VillagerBody>(target).Position;
            float heading = em.GetComponentData<VillagerBody>(target).Heading, near = float.MaxValue;
            SpellTargets.Near(em, at, 24f, s_near);
            foreach (SpellTarget t in s_near)
                if (math.distance(t.At, at) < near) { near = math.distance(t.At, at); heading = math.atan2(t.At.x - at.x, t.At.z - at.z); }
            var shield = new AshAegis { Until = now + AegisSeconds * CombatClock.Rate(em), Charges = AegisCharges, Heading = heading };
            if (em.HasComponent<AshAegis>(target)) em.SetComponentData(target, shield); else em.AddComponentData(target, shield);
        }

        /// <summary>O tiro que cairia em alguém com a Égide para nela e gasta uma carga; pedra (o tiro que abre em
        /// área) gasta as três. True: o tiro acabou ali.</summary>
        public static bool AegisStops(EntityManager em, float3 lands, bool stone)
        {
            using var q = em.CreateEntityQuery(typeof(AshAegis), typeof(VillagerBody));
            if (q.IsEmpty) return false;
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position, lands) > AegisWide) continue;
                AshAegis a = em.GetComponentData<AshAegis>(v);
                if (a.Charges == 0) continue;
                a.Charges = (byte)(stone ? 0 : a.Charges - 1);
                em.SetComponentData(v, a);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ Voo da Fênix

        public const float PhoenixCost = 60f, PhoenixPrep = 4f, PhoenixReach = 24f, PhoenixDays = 3f, PhoenixHalf = 2f, PhoenixWeight = 2f;
        public const float PhoenixBurn = 0.2f, PhoenixBurnSeconds = 4f, PhoenixHealShare = 0.3f, PhoenixHealSeconds = 6f, PhoenixHealRadius = 4f;
        /// <summary>Do rasante até ela se desfazer, em segundos na tela.</summary>
        public const float PhoenixHealAfter = 4.75f;
        public const int PhoenixEnemies = 4;
        const int MostIgnited = 40;

        /// <summary>Os inimigos na faixa de 24 por 4 que ela queima.</summary>
        public static void InTheFlight(EntityManager em, float3 from, int3 target, List<SpellTarget> into)
        {
            float2 way = math.normalizesafe(((float3)target).xz + 0.5f - from.xz, new float2(0f, 1f));
            SpellTargets.Near(em, from, PhoenixReach + 1f, into);
            into.RemoveAll(t =>
            {
                float2 to = t.At.xz - from.xz;
                float along = math.dot(to, way), off = math.abs(to.x * way.y - to.y * way.x);
                return along < 0f || along > PhoenixReach + t.Radius || off > PhoenixHalf + t.Radius;
            });
        }

        /// <summary>As células da faixa, rente ao chão de quem lança.</summary>
        public static void FlightCells(float3 from, int3 target, List<int3> into)
        {
            float2 way = math.normalizesafe(((float3)target).xz + 0.5f - from.xz, new float2(0f, 1f)), side = new float2(way.y, -way.x);
            int y = (int)math.floor(from.y + 0.05f);
            for (float along = 1.5f; along <= PhoenixReach; along += 0.75f)
                for (float off = -PhoenixHalf + 0.25f; off <= PhoenixHalf; off += 0.75f)
                {
                    float2 p = from.xz + way * along + side * off;
                    var c = new int3((int)math.floor(p.x), y, (int)math.floor(p.y));
                    if (!into.Contains(c)) into.Add(c);
                }
        }

        public static int3 RestOf(EntityManager em, Entity mage) =>
            em.HasComponent<PhoenixRest>(mage) ? em.GetComponentData<PhoenixRest>(mage).Cell : em.GetComponentData<VillagerBody>(mage).Feet;

        public static void SetRest(EntityManager em, Entity mage, int3 cell)
        {
            if (em.HasComponent<PhoenixRest>(mage)) em.SetComponentData(mage, new PhoenixRest { Cell = cell });
            else em.AddComponentData(mage, new PhoenixRest { Cell = cell });
        }

        public static string PhoenixNoTarget(EntityManager em, Entity mage, float3 from, int3 target)
        {
            if (math.distance(VillagerBody.Centre(RestOf(em, mage)), from) > PhoenixReach + PhoenixHealRadius) return "o lugar da cura está longe demais";
            InTheFlight(em, from, target, s_near);
            return s_near.Count > 0 || Hurt(em, VillagerBody.Centre(RestOf(em, mage)), PhoenixHealRadius, out _, out _) ? null : "ninguém nessa linha";
        }

        public static void Phoenix(EntityManager em, Entity mage, float3 from, int3 target, double now)
        {
            double rate = CombatClock.Rate(em);
            InTheFlight(em, from, target, s_near);
            foreach (SpellTarget t in s_near)
            {
                SpellTargets.Hurt(em, t.E, PhoenixWeight, mage);
                DruidSpells.Bind(em, new SpellBind { Who = t.E, By = mage, Spell = Spell.Phoenix, Until = now + PhoenixBurnSeconds * rate, Pace = 1f, Hurt = PhoenixBurn, Last = t.At });
            }
            var wood = new List<int3>();
            Spells.WillBurn(em, Spell.Phoenix, from, target, wood);
            for (int i = 0; i < wood.Count && i < MostIgnited; i++) Lava.Request(em, new LavaRequest { Voxel = wood[i], Kind = LavaRequestKind.Ignite });
            Entity heal = em.CreateEntity(typeof(PhoenixHeal));
            em.SetName(heal, "Cura da Fênix");
            double starts = now + PhoenixHealAfter * rate;
            em.SetComponentData(heal, new PhoenixHeal { At = VillagerBody.Centre(RestOf(em, mage)), Starts = starts, Until = starts + PhoenixHealSeconds * rate });
        }

        /// <summary>Quem está de pé no círculo recupera 30% da vida em 6 segundos. Só a vila.</summary>
        public static void Heal(EntityManager em, EntityQuery heals, float dt, double now)
        {
            using var all = heals.ToEntityArray(Allocator.Temp);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody), typeof(VillagerNeeds));
            using var folk = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                PhoenixHeal h = em.GetComponentData<PhoenixHeal>(e);
                if (h.Until <= now) { em.DestroyEntity(e); continue; }
                if (h.Starts > now) continue;
                foreach (Entity v in folk)
                {
                    if (em.HasComponent<KnockedOut>(v) || math.distance(em.GetComponentData<VillagerBody>(v).Position, h.At) > PhoenixHealRadius) continue;
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Health = math.min(1f, n.Health + PhoenixHealShare / PhoenixHealSeconds * dt);
                    em.SetComponentData(v, n);
                }
            }
        }

        /// <summary>O mais ferido da vila por perto (abaixo de 90%).</summary>
        static bool Hurt(EntityManager em, float3 at, float reach, out int3 cell, out float health)
        {
            cell = default;
            health = 0.9f;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody), typeof(VillagerNeeds));
            using var folk = q.ToEntityArray(Allocator.Temp);
            bool any = false;
            foreach (Entity v in folk)
            {
                float h = em.GetComponentData<VillagerNeeds>(v).Health;
                if (h >= health || em.HasComponent<KnockedOut>(v) || math.distance(em.GetComponentData<VillagerBody>(v).Position, at) > reach) continue;
                any = true;
                health = h;
                cell = em.GetComponentData<VillagerBody>(v).Feet;
            }
            return any;
        }

        /// <summary>No automático: quatro inimigos ou mais numa linha sem madeira da vila; cura onde está o mais ferido.
        /// <paramref name="dying"/>: há alguém abaixo de 30%, e a reserva não vale.</summary>
        public static bool BestPhoenix(EntityManager em, float3 from, out int3 target, out int3 rest, out bool dying)
        {
            target = default;
            bool any = Hurt(em, from, PhoenixReach, out rest, out float health);
            if (!any) rest = (int3)math.floor(from + new float3(0f, 0.05f, 0f));
            dying = any && health < DruidSpells.OakUrgent;
            var all = new List<SpellTarget>();
            SpellTargets.Near(em, from, PhoenixReach, all);
            int best = PhoenixEnemies - 1;
            foreach (SpellTarget t in all)
            {
                var cell = (int3)math.floor(t.At);
                InTheFlight(em, from, cell, s_near);
                if (s_near.Count <= best || Spells.NearVillageWood(em, Spell.Phoenix, from, cell)) continue;
                best = s_near.Count;
                target = cell;
            }
            return best >= PhoenixEnemies;
        }

        // ------------------------------------------------------------------ Coração da forja

        public const float HeartCost = 30f, HeartPrep = 4f, HeartReach = 4f, HeartHours = 4f, HeartFaster = 0.3f;

        /// <summary>A forja ou fornalha pronta naquele bloco (Null: nenhuma).</summary>
        public static Entity ForgeAt(EntityManager em, int3 cell)
        {
            Entity part = MechanicsApi.PartAt(em, cell);
            if (part == Entity.Null) part = MechanicsApi.PartAt(em, cell - new int3(0, 1, 0));
            if (part == Entity.Null || !MechanicsSystem.IsBuilt(em, part)) return Entity.Null;
            return em.GetComponentData<MechanicalPart>(part).Kind is PartKind.Forge or PartKind.Smelter ? part : Entity.Null;
        }

        public static string HeartNoTarget(EntityManager em, int3 cell)
        {
            Entity forge = ForgeAt(em, cell);
            return forge == Entity.Null ? "escolha uma forja ou fornalha" : em.HasComponent<ForgeHeart>(forge) ? "esta já está acesa" : null;
        }

        public static void Heart(EntityManager em, int3 cell, double now)
        {
            Entity forge = ForgeAt(em, cell);
            if (forge != Entity.Null) em.AddComponentData(forge, new ForgeHeart { Until = now + HeartHours * WorldTime.DayLength / 24.0 });
        }

        /// <summary>Quanto a mais se trabalha nesta oficina (a bigorna usa a forja dela).</summary>
        public static float Faster(EntityManager em, Entity station)
        {
            if (station == Entity.Null || !em.Exists(station)) return 0f;
            if (em.HasComponent<ForgeHeart>(station)) return HeartFaster;
            if (!em.HasComponent<MechanicalPart>(station) || em.GetComponentData<MechanicalPart>(station).Kind != PartKind.Anvil) return 0f;
            Entity forge = Smithing.ForgeNear(em, station);
            return forge != Entity.Null && em.HasComponent<ForgeHeart>(forge) ? HeartFaster : 0f;
        }

        /// <summary>O combustível desta peça: metade. O que sobra ímpar se paga uma peça sim, outra não.</summary>
        public static int Fuel(EntityManager em, Entity station, int count) =>
            em.Exists(station) && em.HasComponent<ForgeHeart>(station) ? (count + (em.GetComponentData<ForgeHeart>(station).Paid ? 0 : 1)) / 2 : count;

        /// <summary>Uma peça saiu dali.</summary>
        public static void Made(EntityManager em, Entity station)
        {
            if (!em.Exists(station) || !em.HasComponent<ForgeHeart>(station)) return;
            ForgeHeart h = em.GetComponentData<ForgeHeart>(station);
            h.Paid = !h.Paid;
            em.SetComponentData(station, h);
        }

        // ------------------------------------------------------------------ a Lança

        /// <summary>Até onde a lança vai naquele rumo: o alcance, ou a primeira coisa sólida no caminho.
        /// <paramref name="wood"/>: o que a parou é madeira que queima.</summary>
        public static float LanceLength(ref VoxelReader w, float3 from, int3 target, out float2 way, out int3 end, out bool wood)
        {
            way = math.normalizesafe(((float3)target).xz + 0.5f - from.xz, new float2(0f, 1f));
            end = default;
            wood = false;
            float3 start = from + new float3(0f, 1.5f, 0f);
            for (float at = 0.75f; at <= LanceReach; at += 0.25f)
            {
                end = (int3)math.floor(start + new float3(way.x, 0f, way.y) * at);
                if (!w.IsSolid(end)) continue;
                wood = Lava.Burns(w.Block(end));
                return at;
            }
            return LanceReach;
        }

        /// <summary>Os inimigos que a lança atravessa.</summary>
        public static void InTheWay(EntityManager em, float3 from, int3 target, List<SpellTarget> into)
        {
            VoxelReader w = VoxelReader.Create(em);
            float length = LanceLength(ref w, from, target, out float2 way, out _, out _);
            SpellTargets.Near(em, from, LanceReach + 1f, into);
            into.RemoveAll(t =>
            {
                float2 to = t.At.xz - from.xz;
                float along = math.dot(to, way), off = math.abs(to.x * way.y - to.y * way.x);
                return along < 0f || along > length + t.Radius || off > LanceWide + t.Radius;
            });
        }

        static bool DragonInTheWay(EntityManager em, float3 from, int3 target)
        {
            DragonData d = Dragon.State(em);
            if (!d.Alive || math.abs(d.Position.y - from.y) > 5f) return false;
            VoxelReader w = VoxelReader.Create(em);
            float length = LanceLength(ref w, from, target, out float2 way, out _, out _);
            float2 to = d.Position.xz - from.xz;
            return math.dot(to, way) > 0f && math.dot(to, way) <= length + 3f && math.abs(to.x * way.y - to.y * way.x) <= 3f;
        }

        public static string LanceNoTarget(EntityManager em, float3 from, int3 target)
        {
            InTheWay(em, from, target, s_near);
            if (s_near.Count > 0 || DragonInTheWay(em, from, target)) return null;
            VoxelReader w = VoxelReader.Create(em);
            LanceLength(ref w, from, target, out _, out _, out bool wood);
            return wood ? null : "ninguém nessa linha";
        }

        public static void Lance(EntityManager em, Entity mage, float3 from, int3 target)
        {
            InTheWay(em, from, target, s_near);
            foreach (SpellTarget t in s_near) SpellTargets.Hurt(em, t.E, LanceWeight, mage);
            if (DragonInTheWay(em, from, target))
            {
                Dragon.Hurt(em, SpellTargets.Power * LanceWeight);
                Dragon.Fought(em, em.GetComponentData<Villager>(mage).Id);
            }
            VoxelReader w = VoxelReader.Create(em);
            LanceLength(ref w, from, target, out _, out int3 end, out bool wood);
            if (wood) Lava.Request(em, new LavaRequest { Voxel = end, Kind = LavaRequestKind.Ignite });
        }

        /// <summary>As células por onde o fogo da lança passa.</summary>
        public static void LanceCells(EntityManager em, float3 from, int3 target, List<int3> into)
        {
            VoxelReader w = VoxelReader.Create(em);
            float length = LanceLength(ref w, from, target, out float2 way, out _, out _);
            for (float at = 1f; at <= length; at += 1f)
            {
                var c = (int3)math.floor(from + new float3(way.x * at, 1.5f, way.y * at));
                if (into.Count == 0 || !into[into.Count - 1].Equals(c)) into.Add(c);
            }
        }

        /// <summary>No automático: o alvo que põe mais inimigos na linha (dois ou mais, ou um chefe), sem madeira da vila nela.</summary>
        public static bool BestLance(EntityManager em, float3 from, out int3 target)
        {
            target = default;
            var all = new List<SpellTarget>();
            SpellTargets.Near(em, from, LanceReach, all);
            int best = LanceEnemies - 1;
            foreach (SpellTarget t in all)
            {
                var cell = (int3)math.floor(t.At);
                InTheWay(em, from, cell, s_near);
                int score = s_near.Count;
                foreach (SpellTarget s in s_near) if (s.Big) score++;
                if (score <= best || Spells.NearVillageWood(em, Spell.FireLance, from, cell)) continue;
                best = score;
                target = cell;
            }
            return best >= LanceEnemies;
        }

        // ------------------------------------------------------------------ o Passo de brasa

        /// <summary>Por que não dá para reaparecer ali (null: dá): chão livre, sem lava nem água funda, a até 2 de
        /// altura, e do mesmo lado de qualquer parede fechada (à vista dele, ou a poucos passos a pé).</summary>
        public static string CannotStep(EntityManager em, float3 from, int3 to)
        {
            VoxelReader w = VoxelReader.Create(em);
            if (math.distance(from, VillagerBody.Centre(to)) > StepReach + 0.5f) return "longe demais";
            if (math.abs(to.y - (int)math.floor(from.y + 0.01f)) > StepClimb) return "alto ou baixo demais";
            if (!w.IsLoaded(to) || !Nav.IsWalkable(ref w, to)) return "não há chão livre ali";
            if (w.Water(to) > 0 && w.Water(to + new int3(0, 1, 0)) > 0) return "a água é funda ali";
            if (Lava.Near(em, to, 1)) return "há lava ali";
            using (var q = em.CreateEntityQuery(typeof(FireWallState)))
                if (!q.IsEmpty && q.GetSingleton<FireWallState>().Cells.Contains(to)) return "o muro de chamas está ali";
            if (Combat.Sees(ref w, from, VillagerBody.Centre(to))) return null;
            s_goal.Clear();
            s_goal.Add(to);
            s_path.Clear();
            bool way = Nav.FindPath(ref w, (int3)math.floor(from + new float3(0f, 0.01f, 0f)), s_goal, s_path, 400);
            return way && s_path.Count <= StepWay ? null : "há uma parede no caminho";
        }

        public static void Step(EntityManager em, Entity mage, int3 to)
        {
            VillagerBody b = em.GetComponentData<VillagerBody>(mage);
            b.Position = VillagerBody.Centre(to);
            em.SetComponentData(mage, b);
            if (em.HasComponent<PathState>(mage)) em.SetComponentData(mage, new PathState());
        }

        /// <summary>No automático: dois inimigos em cima, ou o chão marcado; vai para o lugar mais longe deles.</summary>
        public static bool BestStep(EntityManager em, float3 from, out int3 to)
        {
            to = default;
            var all = new List<SpellTarget>();
            SpellTargets.Near(em, from, StepReach + 6f, all);
            int close = 0;
            foreach (SpellTarget t in all) if (math.distance(t.At, from) <= StepDanger + t.Radius) close++;
            if (close < StepEnemies) return false;
            VoxelReader w = VoxelReader.Create(em);
            float best = StepDanger + 1f;
            for (int ring = 0; ring < 3; ring++)
                for (int k = 0; k < 16; k++)
                {
                    float a = k * math.PI / 8f, r = StepReach - 0.5f - ring * 2f;
                    var col = (int2)math.floor(from.xz + new float2(math.cos(a), math.sin(a)) * r);
                    if (!Nav.TryStandNear(ref w, col, (int)math.floor(from.y + 0.01f), StepClimb, out int3 cell)) continue;
                    float near = float.MaxValue;
                    foreach (SpellTarget t in all) near = math.min(near, math.distance(t.At, VillagerBody.Centre(cell)));
                    if (near <= best || CannotStep(em, from, cell) != null) continue;
                    best = near;
                    to = cell;
                }
            return best > StepDanger + 1f;
        }
    }
}
