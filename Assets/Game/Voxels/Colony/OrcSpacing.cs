using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Cada orc no seu lugar. Quem separa os corpos é o <see cref="Hearth.Fighting.BodySpaceSystem"/>, para orc,
    /// fera e gente. Aqui, só o que é do caminho deles: não escolher para fim da rota um lugar onde outro já está
    /// parado, e dar por chegado quem não cabe no último passo.
    /// </summary>
    public partial class RaidSystem
    {
        /// <summary>Quem está barrado há tantos segundos, com no máximo tantos passos por andar, chegou.</summary>
        const float ArrivedAfter = 0.5f;
        const int ArrivedWithin = 3;

        /// <summary>As células de quem estava parado no começo do passo (FindPath escolhe outra, se houver).</summary>
        const int AsideReach = 3;
        /// <summary>Um lugar livre só serve se o caminho até ele tiver no máximo tantos passos.</summary>
        const int AsideSteps = 5;

        /// <summary>Atravessa a célula de um parado só quem vai a mais de tantos blocos dali.</summary>
        const float PassBy = 2.5f;

        struct Was
        {
            public Entity E;
            public float3 Position;
            public int Next;
            public double RepathAt;
        }

        readonly List<Was> _was = new List<Was>();
        /// <summary>As células de quem estava parado no começo do passo (FindPath escolhe outra, se houver).</summary>
        readonly HashSet<int3> _still = new HashSet<int3>();
        readonly Dictionary<int3, int> _taken = new Dictionary<int3, int>();
        readonly HashSet<int3> _crowd = new HashSet<int3>();
        readonly List<bool> _walked = new List<bool>();
        /// <summary>Quem está mudando de célula, e para qual.</summary>
        readonly Dictionary<Entity, int3> _aside = new Dictionary<Entity, int3>();
        readonly List<int3> _spots = new List<int3>(), _spotPath = new List<int3>();

        /// <summary>Antes do passo: onde está quem não anda.</summary>
        void MarkPlaces(NativeArray<Entity> raiders)
        {
            EntityManager em = EntityManager;
            _still.Clear();
            _was.Clear();
            foreach (Entity e in raiders)
            {
                if (em.HasComponent<Travelling>(e)) continue;
                Raider r = em.GetComponentData<Raider>(e);
                if (_space == null) _was.Add(new Was { E = e, Position = r.Position, Next = r.Next, RepathAt = r.RepathAt });
                if (!r.Moving) _still.Add(r.Feet);
            }
        }

        /// <summary>De vários lugares que servem, tira os que já têm um orc parado (se sobrar algum).</summary>
        void LeaveTaken(int3 from)
        {
            if (_goals.Count < 2 || _still.Count == 0) return;
            int free = 0;
            foreach (int3 g in _goals) if (g.Equals(from) || !_still.Contains(g)) free++;
            if (free == 0 || free == _goals.Count) return;
            for (int i = _goals.Count - 1; i >= 0; i--)
                if (!_goals[i].Equals(from) && _still.Contains(_goals[i])) _goals.RemoveAt(i);
        }

        /// <summary>O fim da rota está tomado por outro: fica onde coube.</summary>
        static void NoRoomAhead(ref Raider r, DynamicBuffer<RaiderStep> steps)
        {
            if (r.Held > ArrivedAfter && steps.Length - r.Next <= ArrivedWithin) r.Next = steps.Length;
        }
        /// <summary>Depois do passo: ninguém fica na célula de outro.</summary>
        void KeepApart(float dt, double now)
        {
            EntityManager em = EntityManager;
            if (_was.Count < 2 || dt <= 0f) { _aside.Clear(); return; }
            _taken.Clear();
            _crowd.Clear();
            _walked.Clear();
            for (int i = 0; i < _was.Count; i++)
            {
                bool there = em.Exists(_was[i].E) && em.HasComponent<Raider>(_was[i].E) && !em.HasComponent<Travelling>(_was[i].E);
                Raider r = there ? em.GetComponentData<Raider>(_was[i].E) : default;
                _walked.Add(there && math.distancesq(r.Position, _was[i].Position) > 1e-8f);
                if (there) _crowd.Add(r.Feet);
            }
            if (_crowd.Count == _was.Count && _aside.Count == 0) return; // cada um na sua
            VoxelReader world = VoxelReader.Create(em);
            world.Barred = true;
            for (int i = 0; i < _was.Count; i++)
            {
                Was was = _was[i];
                if (!em.Exists(was.E) || !em.HasComponent<Raider>(was.E) || em.HasComponent<Travelling>(was.E)) { _aside.Remove(was.E); continue; }
                Raider r = em.GetComponentData<Raider>(was.E);
                bool walked = _walked[i];
                if (walked) _aside.Remove(was.E); // foi cuidar da vida
                if (_aside.TryGetValue(was.E, out int3 to))
                {
                    if (_taken.ContainsKey(to) || now < r.StunnedUntil || !Glide(ref r, to, dt)) _aside.Remove(was.E);
                    else _taken[to] = i;
                    em.SetComponentData(was.E, r);
                    continue;
                }
                if (_taken.TryAdd(r.Feet, i)) continue;
                int owner = _taken[r.Feet];
                if (walked)
                {
                    // Só passa por ali: o caminho segue para longe de quem está parado. Perto do fim ele pararia
                    // dentro do outro (quem chega para por distância, não na última célula) e sairia de novo, sem fim.
                    DynamicBuffer<RaiderStep> steps = em.GetBuffer<RaiderStep>(was.E);
                    if (!_walked[owner] && r.HasPath && r.Next < steps.Length - 1
                        && math.distance((float2)steps[steps.Length - 1].Cell.xz, (float2)r.Feet.xz) > PassBy) continue;
                    // Espera na célula em que estava, com o mesmo passo à frente.
                    r.Position = was.Position;
                    if (r.RepathAt == was.RepathAt) r.Next = math.min(r.Next, was.Next);
                    r.Moving = false;
                    em.SetComponentData(was.E, r);
                    if (_taken.TryAdd(r.Feet, i) || _walked[_taken[r.Feet]]) continue; // a sua, ou a fila saindo da mesma
                }
                if (now < r.StunnedUntil || !FreeSpot(ref world, r.Feet, out int3 spot)) continue;
                _aside[was.E] = spot;
                _taken[spot] = i;
            }
        }

        /// <summary>Um passo em direção ao meio da célula, no passo de um invasor. False quando chegou.</summary>
        static bool Glide(ref Raider r, int3 to, float dt)
        {
            float3 goal = VillagerBody.Centre(to), d = goal - r.Position;
            float far = math.length(d), move = Combat.RaiderSpeed * dt;
            if (math.lengthsq(d.xz) > 1e-6f) r.Heading = math.atan2(d.x, d.z);
            r.Stride += math.min(far, move) * 3.4f;
            r.Moving = far > move;
            r.Position = far <= move ? goal : r.Position + d / far * move;
            return far > move;
        }

        /// <summary>A célula livre mais perto a que se chega andando.</summary>
        bool FreeSpot(ref VoxelReader world, int3 feet, out int3 spot)
        {
            spot = default;
            for (int ring = 1; ring <= AsideReach; ring++)
            {
                _spots.Clear();
                for (int dz = -ring; dz <= ring; dz++)
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (math.max(math.abs(dx), math.abs(dz)) != ring) continue;
                    if (!Nav.TryStandNear(ref world, feet.xz + new int2(dx, dz), feet.y, ring, out int3 c)) continue;
                    if (!_taken.ContainsKey(c) && !_crowd.Contains(c)) _spots.Add(c);
                }
                if (_spots.Count == 0 || !Nav.FindPath(ref world, feet, _spots, _spotPath, 400) || _spotPath.Count == 0 || _spotPath.Count > AsideSteps) continue;
                spot = _spotPath[_spotPath.Count - 1];
                return true;
            }
            return false;
        }
    }
}
