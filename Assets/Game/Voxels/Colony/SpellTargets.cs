using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Um inimigo de pé que uma magia pode pegar.</summary>
    public struct SpellTarget
    {
        public Entity E;
        public float3 At;
        public float Radius;
        /// <summary>Chefe ou bicho grande: raiz não prende, só deixa lento.</summary>
        public bool Big;
    }

    /// <summary>
    /// EXTRA-13: quem as magias acertam e quanto dói. É a única ponte entre as magias e os muitos tipos de
    /// inimigo que ainda não são ficha: quando o Mago e o Druida entrarem em ficha (BASE-5, fase 6), é só este
    /// arquivo que muda.
    /// </summary>
    public static class SpellTargets
    {
        /// <summary>O dano de peso 1, em pontos: o da bola de fogo. A defesa do alvo não entra, como já era na lança de antes.</summary>
        public const float Power = MageRules.BallDamage;

        public static bool Is(EntityManager em, Entity e, out SpellTarget t)
        {
            t = default;
            if (e == Entity.Null || !em.Exists(e)) return false;
            t.E = e;
            t.Radius = 0.5f;
            if (em.HasComponent<Raider>(e))
            {
                Raider r = em.GetComponentData<Raider>(e);
                t.At = r.Position;
                t.Big = r.Kind == RaiderKind.Chief;
                return r.Health > 0f && r.State != RaiderState.Gone;
            }
            if (em.HasComponent<VolcanoCreature>(e))
            {
                VolcanoCreature c = em.GetComponentData<VolcanoCreature>(e);
                t.At = c.Position;
                return c.Health > 0f;
            }
            if (em.HasComponent<SwampCreature>(e))
            {
                SwampCreature c = em.GetComponentData<SwampCreature>(e);
                t.At = c.Position;
                return c.Health > 0f;
            }
            if (em.HasComponent<MassifCreature>(e))
            {
                MassifCreature c = em.GetComponentData<MassifCreature>(e);
                t.At = c.Position;
                t.Big = c.Kind != MassifCreatureKind.IceElemental;
                t.Radius = t.Big ? 1f : 0.5f;
                return c.Health > 0f && (c.Kind == MassifCreatureKind.IceElemental || c.Target != 0);
            }
            if (em.HasComponent<DeepCreature>(e))
            {
                DeepCreature c = em.GetComponentData<DeepCreature>(e);
                t.At = c.Position;
                t.Big = c.Kind == DeepCreatureKind.Sentinel;
                return c.Health > 0f && c.Chasing;
            }
            if (em.HasComponent<Fighter>(e) && em.HasComponent<Vitals>(e))
            {
                CombatBody b = em.GetComponentData<CombatBody>(e);
                t.At = b.Position;
                t.Radius = math.max(0.5f, b.Radius);
                t.Big = b.Radius > 0.9f;
                return em.GetComponentData<Vitals>(e).Health > 0f && CombatFighters.AgainstTheVillage(em, e);
            }
            if (em.HasComponent<WildAnimal>(e))
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                t.At = a.Position;
                t.Big = a.Kind == WildAnimalKind.Bear || a.Kind == WildAnimalKind.MossBoar;
                return a.Health > 0f && !a.Prey && !a.Tamed && !a.Taming && a.State == WildAnimalState.Hunt;
            }
            return false;
        }

        /// <summary>Todos os inimigos a até tantos blocos do ponto (no plano, com 4 de altura), sempre na mesma ordem.</summary>
        public static void Near(EntityManager em, float3 at, float reach, List<SpellTarget> into)
        {
            into.Clear();
            Add(em, em.CreateEntityQuery(ComponentType.ReadOnly<Raider>()), at, reach, into);
            Add(em, em.CreateEntityQuery(ComponentType.ReadOnly<VolcanoCreature>()), at, reach, into);
            Add(em, em.CreateEntityQuery(ComponentType.ReadOnly<SwampCreature>()), at, reach, into);
            Add(em, em.CreateEntityQuery(ComponentType.ReadOnly<MassifCreature>()), at, reach, into);
            Add(em, em.CreateEntityQuery(ComponentType.ReadOnly<DeepCreature>()), at, reach, into);
            Add(em, em.CreateEntityQuery(ComponentType.ReadOnly<Fighter>(), ComponentType.ReadOnly<Vitals>()), at, reach, into);
            Add(em, em.CreateEntityQuery(ComponentType.ReadOnly<WildAnimal>()), at, reach, into);
        }

        static void Add(EntityManager em, EntityQuery q, float3 at, float reach, List<SpellTarget> into)
        {
            using (q)
            {
                if (q.IsEmpty) return;
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                    if (Is(em, e, out SpellTarget t) && math.distance(t.At.xz, at.xz) <= reach + t.Radius && math.abs(t.At.y - at.y) <= 4f) into.Add(t);
            }
        }

        /// <summary>Dano de peso tal. Quem cai, cai pelo sistema dele, como em todo golpe.</summary>
        public static void Hurt(EntityManager em, Entity e, float weight, Entity by)
        {
            float points = Power * weight;
            if (em.HasComponent<Raider>(e)) { Raider r = em.GetComponentData<Raider>(e); r.Health -= points; r.StruckBy = by; em.SetComponentData(e, r); }
            else if (em.HasComponent<VolcanoCreature>(e)) { VolcanoCreature c = em.GetComponentData<VolcanoCreature>(e); c.Health -= points; em.SetComponentData(e, c); }
            else if (em.HasComponent<SwampCreature>(e)) { SwampCreature c = em.GetComponentData<SwampCreature>(e); c.Health -= points; em.SetComponentData(e, c); }
            else if (em.HasComponent<MassifCreature>(e)) { MassifCreature c = em.GetComponentData<MassifCreature>(e); c.Health -= points; em.SetComponentData(e, c); }
            else if (em.HasComponent<DeepCreature>(e)) { DeepCreature c = em.GetComponentData<DeepCreature>(e); c.Health -= points; em.SetComponentData(e, c); }
            else if (em.HasComponent<Vitals>(e)) { Vitals v = em.GetComponentData<Vitals>(e); v.Health -= points; em.SetComponentData(e, v); }
            else if (em.HasComponent<WildAnimal>(e)) { WildAnimal a = em.GetComponentData<WildAnimal>(e); a.Health -= points; em.SetComponentData(e, a); }
        }

        /// <summary>Quantos pontos por segundo ele tira de um lobo espiritual.</summary>
        public static float Strength(EntityManager em, Entity e) => em.HasComponent<Raider>(e) ? Combat.RaiderAttack(em.GetComponentData<Raider>(e).Kind) : 2f;

        /// <summary>Leva o corpo para um lugar (quem está preso ou lento volta para trás).</summary>
        public static void Move(EntityManager em, Entity e, float3 to)
        {
            if (em.HasComponent<Raider>(e)) { Raider r = em.GetComponentData<Raider>(e); r.Position = to; em.SetComponentData(e, r); }
            else if (em.HasComponent<VolcanoCreature>(e)) { VolcanoCreature c = em.GetComponentData<VolcanoCreature>(e); c.Position = to; em.SetComponentData(e, c); }
            else if (em.HasComponent<SwampCreature>(e)) { SwampCreature c = em.GetComponentData<SwampCreature>(e); c.Position = to; em.SetComponentData(e, c); }
            else if (em.HasComponent<MassifCreature>(e)) { MassifCreature c = em.GetComponentData<MassifCreature>(e); c.Position = to; em.SetComponentData(e, c); }
            else if (em.HasComponent<DeepCreature>(e)) { DeepCreature c = em.GetComponentData<DeepCreature>(e); c.Position = to; em.SetComponentData(e, c); }
            else if (em.HasComponent<CombatBody>(e)) { CombatBody b = em.GetComponentData<CombatBody>(e); b.Position = to; em.SetComponentData(e, b); }
            else if (em.HasComponent<WildAnimal>(e)) { WildAnimal a = em.GetComponentData<WildAnimal>(e); a.Position = to; em.SetComponentData(e, a); }
        }
    }
}
