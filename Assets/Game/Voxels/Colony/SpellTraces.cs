using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    public enum TraceState : byte { Preparing, Struck, Lost }

    /// <summary>
    /// Uma magia em cena, para o cliente desenhar: quem, de onde, em quê, e há quanto tempo. Só conta o que
    /// aconteceu: nenhuma regra lê isto, e não vai para o save (o muro aceso se desenha pelas células dele).
    /// </summary>
    [InternalBufferCapacity(4)]
    public struct SpellTrace : IBufferElementData
    {
        public int Id;
        public Spell Spell;
        public Entity Caster, Target;
        public TraceState State;
        /// <summary>A bola do automático: sem preparo, só o voo.</summary>
        public bool Quick;
        /// <summary>Os pés de quem lança, e o alvo (os pés dele, ou o chão).</summary>
        public float3 From, To;
        /// <summary>O preparo inteiro; quanto passou desde o começo; e quando pegou ou se perdeu (segundos na tela em 1x).</summary>
        public float Prep, Age, EndedAt;
        /// <summary>Fazer crescer: os canteiros que avançam.</summary>
        public FixedList128Bytes<int3> Cells;
    }

    public static class SpellTraces
    {
        /// <summary>Quanto a cena dura depois do efeito, e depois de perdida.</summary>
        public const float After = 4f, AfterLost = 0.8f;

        /// <summary>Quanto cada cena fica depois do efeito: o tempo da regra e o fim dela.</summary>
        static float Stays(Spell s) => s switch
        {
            Spell.Roots => DruidSpells.RootsSeconds + 2.4f,
            Spell.Flock => DruidSpells.FlockSeconds + 0.6f,
            Spell.Phoenix => 7.6f,
            _ => After,
        };
        static int s_next;

        public static DynamicBuffer<SpellTrace> All(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<SpellTrace>(colony) ? em.GetBuffer<SpellTrace>(colony) : em.AddBuffer<SpellTrace>(colony);
        }

        public static void Begin(EntityManager em, Entity caster, Spell spell, int3 cell, Entity target, float prep, bool quick = false)
        {
            var t = new SpellTrace
            {
                Id = ++s_next, Spell = spell, Caster = caster, Target = target, Quick = quick, Prep = prep,
                State = quick ? TraceState.Struck : TraceState.Preparing,
                From = em.GetComponentData<VillagerBody>(caster).Position,
            };
            t.To = Where(em, t, VillagerBody.Centre(cell));
            if (spell == Spell.Grow) Crops(em, ref t);
            if (spell == Spell.CallLava && Lava.TryState(em, out LavaState lava))
            {
                float best = float.MaxValue;
                for (int i = 0; i < lava.Vents.Length; i++)
                {
                    float d = math.distancesq((float3)lava.Vents[i].Voxel, (float3)cell);
                    if (FireMages.Wakes(lava.Vents[i], cell) && d < best) { best = d; t.To = VillagerBody.Centre(lava.Vents[i].Voxel); }
                }
            }
            All(em).Add(t);
        }

        /// <summary>O alvo vivo anda: a cena vai atrás dele até o efeito.</summary>
        static float3 Where(EntityManager em, in SpellTrace t, float3 otherwise)
        {
            if (t.Spell == Spell.CalmDragon) return Dragon.State(em).Position;
            if (t.Target == Entity.Null || !em.Exists(t.Target)) return otherwise;
            if (em.HasComponent<Raider>(t.Target)) return em.GetComponentData<Raider>(t.Target).Position;
            if (em.HasComponent<VolcanoCreature>(t.Target)) return em.GetComponentData<VolcanoCreature>(t.Target).Position;
            if (em.HasComponent<WildAnimal>(t.Target)) return em.GetComponentData<WildAnimal>(t.Target).Position;
            if (em.HasComponent<VillagerBody>(t.Target)) return em.GetComponentData<VillagerBody>(t.Target).Position;
            return SpellTargets.Is(em, t.Target, out SpellTarget foe) ? foe.At : otherwise;
        }

        /// <summary>Os canteiros que a magia vai adiantar, e o meio deles.</summary>
        static void Crops(EntityManager em, ref SpellTrace t)
        {
            if (t.Target == Entity.Null || !em.Exists(t.Target) || !em.HasBuffer<FieldCell>(t.Target)) return;
            Field field = em.GetComponentData<Field>(t.Target);
            t.Cells.Clear();
            float3 sum = default;
            foreach (int i in Druids.MostBehind(em.GetBuffer<FieldCell>(t.Target, true)))
            {
                int3 g = field.Ground(i) + new int3(0, 1, 0);
                t.Cells.Add(g);
                sum += VillagerBody.Centre(g);
            }
            if (t.Cells.Length > 0) t.To = sum / t.Cells.Length;
        }

        /// <summary>O preparo acabou: pegou (ou saiu e errou, que na cena é o mesmo gesto).</summary>
        public static void Strike(EntityManager em, Entity caster) => End(em, caster, TraceState.Struck);

        public static void Break(EntityManager em, Entity caster) => End(em, caster, TraceState.Lost);

        static void End(EntityManager em, Entity caster, TraceState how)
        {
            DynamicBuffer<SpellTrace> all = All(em);
            for (int i = 0; i < all.Length; i++)
            {
                SpellTrace t = all[i];
                if (t.Caster != caster || t.State != TraceState.Preparing) continue;
                t.State = how;
                t.EndedAt = t.Age;
                all[i] = t;
            }
        }

        public static void Tick(EntityManager em, float dt)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<SpellTrace>(colony)) return;
            DynamicBuffer<SpellTrace> all = em.GetBuffer<SpellTrace>(colony);
            for (int i = all.Length - 1; i >= 0; i--)
            {
                SpellTrace t = all[i];
                t.Age += dt;
                if (t.State == TraceState.Preparing || t.Spell == Spell.Flock) t.To = Where(em, t, t.To);
                bool over = t.State != TraceState.Preparing && t.Age - t.EndedAt > (t.State == TraceState.Lost ? AfterLost : Stays(t.Spell));
                if (over || !em.Exists(t.Caster)) all.RemoveAt(i);
                else all[i] = t;
            }
        }
    }
}
