using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Fighting;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>
    /// Qual das poses do lote 3 cada aldeão faz agora, pela situação e pela experiência. É só o que se vê: a
    /// regra de luta de hoje troca dano contínuo e não sabe de golpe nem de escudo; quando as fichas (BASE-5)
    /// mandarem nos aldeões, elas pedem a pose pelo nome (CombatPose.Named). A escolha é refeita no fim de
    /// cada volta, não a cada quadro.
    /// </summary>
    public static class CombatArt
    {
        /// <summary>De Oficial (nível 2) em diante apara mais vezes; de Especialista (3), empurra com o escudo.</summary>
        const int Practised = 2, Veteran = 3;
        /// <summary>O arqueiro ergue o arco a partir de tanto do alvo, e atira depressa, de arco inclinado, a menos de tanto (blocos).</summary>
        const float FarShot = 5.5f, NearShot = 3.5f;
        /// <summary>Um alvo deste tamanho para cima bate de cima: o escudo sobe (blocos de altura).</summary>
        const float TallFoe = 3.6f;

        sealed class Turn
        {
            public CombatMove Move;
            public int Version, Count;
            public float Since, Seen = -99f;
            public bool Bench;
        }

        static readonly Dictionary<int, Turn> s_turns = new Dictionary<int, Turn>();
        static readonly BodyPose.Piece[] s_pieces = new BodyPose.Piece[8];

        /// <summary>O que manda na escolha.</summary>
        public struct Situation
        {
            public int Level;
            /// <summary>Quantos inimigos a até 3 blocos; o alvo é alto; vem flecha; não há lado livre para girar a espada.</summary>
            public int Foes;
            public bool Tall, Arrows, Tight;
            public float Distance;
        }

        /// <summary>A espada e o escudo: qual pose na volta `count` desta luta.</summary>
        public static (CombatMove, int) Melee(int count, in Situation s)
        {
            if (s.Arrows) return (CombatMove.Guard, 1);
            int between = s.Level >= Practised ? 2 : 3;
            if (count % (between + 1) == between)
                return (CombatMove.Guard, s.Tall ? 1 : s.Level >= Veteran && s.Foes > 0 && count % (2 * (between + 1)) > between ? 2 : 0);
            // Sem lado para girar, estocada; com mais de um inimigo, o corte que varre; senão, alterna.
            if (s.Tight) return (CombatMove.Sword, 2);
            if (s.Foes > 1 && s.Level > 0) return (CombatMove.Sword, 1);
            if (s.Level == 0) return (CombatMove.Sword, 0);
            int blow = count - count / (between + 1); // só os golpes, sem as guardas
            return (CombatMove.Sword, s.Tall ? (blow & 1) * 2 : blow % 3);
        }

        /// <summary>O arco: alto de longe, inclinado e depressa de perto, direto no resto.</summary>
        public static int Bow(in Situation s) => s.Distance > FarShot ? 1 : s.Distance < NearShot ? 2 : 0;

        /// <summary>O socorro pelo que é usado de verdade: a dose, a atadura do estoque, ou as ervas de quem cura sem gastar nada.</summary>
        public static int Aid(in VillagerTask task, bool healer)
        {
            if (task.Kind == TaskKind.TreatPatient) return task.Item == Item.FeverTonic ? 1 : 2;
            return task.Count > 0 && task.Item == Item.HealingPotion ? 1 : healer ? 2 : 0;
        }

        /// <summary>A pose de agora (On falso: nenhuma, e o modelo segue com as de sempre).</summary>
        public static BodyPose Of(EntityManager em, Entity v, in Hearth.Village.Villager villager, in VillagerTask task, in VillagerBody body, in VillagerModel.Gear gear, bool holding, float time)
        {
            string asked = BenchPoses.Any ? BenchPoses.Of(villager.Id) : null;
            bool bench = CombatPose.Named(asked, out CombatMove move, out int version);
            bool working = body.Working && !holding && !body.Sleeping;
            bool sword = working && task.Kind == TaskKind.Defend && gear.OffHand != null && gear.MainHand != VillagerModel.Spear;
            bool bow = working && task.Kind == TaskKind.Defend && gear.TwoHanded;
            bool aid = body.Working && !body.Sleeping && (task.Kind == TaskKind.HelpUp && task.Step == 1 || task.Kind == TaskKind.TreatPatient);
            if (!bench && !sword && !bow && !aid) return default;
            if (!s_turns.TryGetValue(villager.Id, out Turn t)) s_turns[villager.Id] = t = new Turn();
            bool fresh = time - t.Seen > 0.5f || time < t.Seen || bench != t.Bench || (bench && (t.Move != move || t.Version != version));
            t.Seen = time;
            t.Bench = bench;
            float length = CombatPose.Seconds(t.Move) * (t.Move == CombatMove.Bow && t.Version == 2 && !bench ? 0.75f : 1f);
            if (fresh || time - t.Since >= length)
            {
                t.Count = fresh ? 0 : t.Count + 1;
                t.Since = fresh || time - t.Since > 2f * length ? time : t.Since + length;
                if (bench) { t.Move = move; t.Version = version; }
                else if (aid) { t.Move = CombatMove.Aid; t.Version = Aid(task, villager.Profession is Profession.Healer or Profession.Druid); }
                else
                {
                    Situation s = Look(em, task, villager, body, time);
                    if (bow) { t.Move = CombatMove.Bow; t.Version = Bow(s); }
                    else (t.Move, t.Version) = Melee(t.Count, s);
                }
                length = CombatPose.Seconds(t.Move) * (t.Move == CombatMove.Bow && t.Version == 2 && !bench ? 0.75f : 1f);
            }
            string weapon = gear.MainHand != null && !gear.TwoHanded ? gear.MainHand : "villager/tool_sword";
            return CombatPose.Of(t.Move, t.Version, math.saturate((time - t.Since) / length), s_pieces, bench ? "villager/tool_sword" : weapon, bench ? "villager/tool_shield" : gear.OffHand);
        }

        /// <summary>Olha em volta uma vez por volta: o alvo, os outros inimigos, as flechas no ar e o espaço dos lados.</summary>
        static Situation Look(EntityManager em, in VillagerTask task, in Hearth.Village.Villager villager, in VillagerBody body, float time)
        {
            var s = new Situation { Level = Professions.Level(villager.Experience), Distance = 2f };
            Entity foe = task.Entity;
            if (foe != Entity.Null && em.Exists(foe))
            {
                float3 at = body.Position;
                if (em.HasComponent<Raider>(foe))
                {
                    Raider r = em.GetComponentData<Raider>(foe);
                    at = r.Position;
                    s.Tall = r.Kind == RaiderKind.Chief;
                }
                else if (em.HasComponent<MassifCreature>(foe)) { at = em.GetComponentData<MassifCreature>(foe).Position; s.Tall = true; }
                else if (em.HasComponent<WildAnimal>(foe)) at = em.GetComponentData<WildAnimal>(foe).Position;
                s.Distance = math.distance(at, body.Position);
                s.Tall |= at.y - body.Position.y > TallFoe - 2.8f;
            }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>()))
            using (var all = q.ToComponentDataArray<Raider>(Allocator.Temp))
                foreach (Raider r in all) if (r.Health > 0f && math.distancesq(r.Position, body.Position) < 9f) s.Foes++;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Projectile>()))
                if (!q.IsEmpty)
                {
                    using var all = q.ToComponentDataArray<Projectile>(Allocator.Temp);
                    foreach (Projectile p in all) if (math.distancesq(p.To, body.Position) < 16f) s.Arrows = true;
                }
            VoxelReader w = VoxelReader.Create(em);
            var side = new float3(math.cos(body.Heading), 0f, -math.sin(body.Heading));
            for (int k = -1; k <= 1; k += 2)
            {
                var c = (int3)math.floor(body.Position + side * k + new float3(0f, 1.2f, 0f));
                s.Tight |= w.IsLoaded(c) && w.IsSolid(c);
            }
            return s;
        }
    }
}
