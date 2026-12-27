using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// EXTRA-13: desenha as magias em cena (<see cref="SpellTrace"/>) e o muro de chamas aceso. O preparo do
    /// jogo estica ou encurta o da prévia; do efeito em diante, o tempo é o da prévia. Antes dos aldeões, para a
    /// pose de quem lança já estar pronta.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(ColonyRenderSystem))]
    public partial class MagicRenderSystem : SystemBase
    {
        /// <summary>Até tantas magias com todas as camadas; as outras, mais longe, perdem as extras.</summary>
        public const int FullScenes = 6;
        /// <summary>O voo da bola do automático, em segundos: ela sai pronta e o golpe já contou.</summary>
        const float QuickFlight = 0.3f;

        /// <summary>O instante do efeito em cada cena da prévia, e onde o preparo começa nela.</summary>
        static readonly float[] Impact = { 1.62f, 1.93f, 2.03f, 2.51f, 2.13f, 1.68f, 1.64f, 1.96f, 3.27f, 1.44f, 2f, 1.27f, 1.64f, 1.84f };
        static readonly float[] Start = { 0f, 0f, 0f, 0.31f, 0.22f, 0f, 0f, 0f, 0f, 0.25f, 0f, 0f, 0f, 0f };

        sealed class Live
        {
            public MagicRun Run;
            public float Time;
            public double Steps;
            public bool Seen;
            public Entity Caster, Target;
            public float Push;
            public float Range;
        }

        readonly Dictionary<int, Live> _live = new Dictionary<int, Live>();
        readonly List<int> _gone = new List<int>();
        readonly List<Live> _order = new List<Live>();
        static readonly Dictionary<int3, float> s_crops = new Dictionary<int3, float>();
        static readonly Dictionary<Entity, float> s_push = new Dictionary<Entity, float>();
        static readonly Dictionary<Entity, Vector3> s_pushWay = new Dictionary<Entity, Vector3>();
        /// <summary>O sacudir de quem está preso ou cercado: inclinação, giro e balanço, em graus.</summary>
        static readonly Dictionary<Entity, Vector3> s_shake = new Dictionary<Entity, Vector3>();
        MagicRun _oldWall;

        /// <summary>O que uma magia deixou de pé: uma moita ou a casca em alguém. Segue em cena até acabar de cair.</summary>
        sealed class Left
        {
            public MagicRun Run;
            public int Index;
            public float Age, Ended;
            public double Steps;
            public bool Seen;
        }

        readonly Dictionary<int3, Left> _bushes = new Dictionary<int3, Left>();
        readonly Dictionary<Entity, Left> _barks = new Dictionary<Entity, Left>();
        readonly List<int3> _goneBushes = new List<int3>();
        readonly List<Entity> _goneBarks = new List<Entity>();
        EntityQuery _skins;

        protected override void OnCreate() => _skins = GetEntityQuery(ComponentType.ReadOnly<OakSkin>(), ComponentType.ReadOnly<VillagerBody>());
        double _oldSteps;

        /// <summary>Medidas do último quadro: quantas cenas e o custo delas em milissegundos.</summary>
        public static int Scenes;
        public static double Milliseconds;

        /// <summary>Quanto a planta deste canteiro já subiu na magia (1 fora dela).</summary>
        public static float Crop(int3 cell) => s_crops.TryGetValue(cell, out float q) ? q : 1f;
        public static bool AnyCrop => s_crops.Count > 0;

        /// <summary>O tombo de quem a bola acerta: empurrado para trás e de volta.</summary>
        public static Matrix4x4 React(Entity target, Matrix4x4 root)
        {
            if (s_shake.TryGetValue(target, out Vector3 shake))
                return Matrix4x4.Translate(root.GetPosition()) * Matrix4x4.Rotate(Quaternion.Euler(0f, shake.y, 0f)) * Matrix4x4.Translate(-root.GetPosition()) * root * Matrix4x4.Rotate(Quaternion.Euler(shake.x, 0f, shake.z));
            if (!s_push.TryGetValue(target, out float v)) return root;
            float back = Mathf.SmoothStep(0f, 1f, v / 0.3f) * (1f - Mathf.SmoothStep(0f, 1f, (v - 0.45f) / 0.55f)), tip = (v - 0.2f) / 0.28f;
            Vector3 way = s_pushWay[target];
            return Matrix4x4.Translate(way * 0.8f * back + root.GetPosition()) * Matrix4x4.Rotate(Quaternion.AngleAxis(23f * Mathf.Exp(-tip * tip), Vector3.Cross(Vector3.up, way)))
                * Matrix4x4.Translate(-root.GetPosition()) * root;
        }

        public static MagicScene SceneOf(Spell s) => s switch
        {
            Spell.Grow => MagicScene.Grow,
            Spell.Calm => MagicScene.Calm,
            Spell.HealLand => MagicScene.HealLand,
            Spell.Fireball => MagicScene.Ball,
            Spell.FireWall => MagicScene.Wall,
            Spell.FireLance => MagicScene.Lance,
            Spell.EmberStep => MagicScene.Step,
            Spell.Roots => MagicScene.Roots,
            Spell.Flock => MagicScene.Flock,
            Spell.Thorns => MagicScene.Thorns,
            Spell.OakSkin => MagicScene.OakSkin,
            Spell.CoolLava => MagicScene.CoolLava,
            Spell.CallLava => MagicScene.CallLava,
            _ => MagicScene.CalmDragon,
        };

        /// <summary>O tempo da prévia para a idade da cena.</summary>
        public static float SceneTime(MagicScene scene, float age, float prep, bool quick)
        {
            float impact = Impact[(int)scene];
            if (quick) return age < QuickFlight ? Mathf.Lerp(1.6f, impact, age / QuickFlight) : impact + age - QuickFlight;
            return age < prep ? Mathf.Lerp(Start[(int)scene], impact, age / prep) : impact + age - prep;
        }

        protected override void OnStopRunning()
        {
            _live.Clear();
            _bushes.Clear();
            _barks.Clear();
            SpellPoses.Clear();
            s_crops.Clear();
            s_push.Clear();
            s_shake.Clear();
        }

        protected override void OnUpdate()
        {
            SpellPoses.Clear();
            s_crops.Clear();
            s_push.Clear();
            s_shake.Clear();
            Scenes = 0;
            if (!GameBootstrap.Playing || !VoxArt.Ready) return;
            MagicFx.Warm();
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            bool traces = em.HasBuffer<SpellTrace>(colony) && em.GetBuffer<SpellTrace>(colony, true).Length > 0;
            bool walls = em.HasBuffer<FireWallCell>(colony) && em.GetBuffer<FireWallCell>(colony, true).Length > 0;
            bool thorns = em.HasBuffer<ThornCell>(colony) && em.GetBuffer<ThornCell>(colony, true).Length > 0;
            if (!traces && !walls && !thorns && _live.Count == 0 && _bushes.Count == 0 && _barks.Count == 0 && _skins.IsEmpty && MagicFx.Particles == 0 && _oldWall == null) return;
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!MagicFx.Begin()) return;
            float dt = UnityEngine.Time.deltaTime; // tempo de jogo: a pausa e a velocidade valem aqui
            foreach (Live l in _live.Values) l.Seen = false;
            _order.Clear();
            Vector3 focus = Camera.main != null && Camera.main.TryGetComponent(out CameraRig rig) ? rig.Focus : Vector3.zero;
            bool wallRun = false;
            if (traces)
                foreach (SpellTrace trace in em.GetBuffer<SpellTrace>(colony, true))
                {
                    if (!_live.TryGetValue(trace.Id, out Live l)) _live[trace.Id] = l = Open(em, trace);
                    l.Seen = true;
                    Follow(em, l, trace);
                    l.Range = ((Vector3)trace.To - focus).sqrMagnitude;
                    wallRun |= l.Run.Scene == MagicScene.Wall && trace.State != TraceState.Lost;
                    _order.Add(l);
                }
            _order.Sort((a, b) => a.Range.CompareTo(b.Range));
            for (int i = 0; i < _order.Count; i++)
            {
                Live l = _order[i];
                float room = Mathf.Clamp01((1f - MagicFx.Load) * 3f);
                l.Run.Detail = (i < FullScenes ? 1f : 0.25f) * room * Mathf.Max(0.35f, GameSettings.ParticleShare);
                Steps(l.Run, ref l.Steps, l.Time, dt, GameSettings.ParticleShare);
                l.Run.Draw(l.Time);
            }
            Scenes = _order.Count;
            OldWall(em, colony, walls && !wallRun, dt);
            Bushes(em, colony, thorns, dt);
            Barks(em, colony, dt);
            Shakes(em, colony);
            _gone.Clear();
            foreach (KeyValuePair<int, Live> pair in _live) if (!pair.Value.Seen) _gone.Add(pair.Key);
            foreach (int id in _gone) _live.Remove(id);
            MagicFx.End();
            Milliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        /// <summary>Os emissores a 60 por segundo do tempo do jogo (no máximo 12 por quadro, a 3x em quadro lento).</summary>
        static void Steps(MagicRun run, ref double steps, float t, float dt, float share)
        {
            steps += dt * 60.0;
            int n = Mathf.Min(12, (int)steps);
            steps -= (int)steps;
            if (share <= 0f) return;
            for (int k = n - 1; k >= 0; k--) run.Step(t - k / 60f);
        }

        Live Open(EntityManager em, in SpellTrace trace)
        {
            var l = new Live { Run = new MagicRun { Id = trace.Id, Scene = SceneOf(trace.Spell) }, Caster = trace.Caster, Target = trace.Target };
            Place(em, l, trace);
            Area(em, l.Run, trace);
            return l;
        }

        static void Place(EntityManager em, Live l, in SpellTrace trace)
        {
            float3 way = trace.To - trace.From;
            float heading = math.lengthsq(way.xz) > 0.04f ? math.atan2(way.x, way.z) : em.Exists(trace.Caster) ? em.GetComponentData<VillagerBody>(trace.Caster).Heading : 0f;
            l.Run.Place(trace.From, heading, trace.To);
        }

        /// <summary>A área da magia, célula a célula, no chão que há.</summary>
        static void Area(EntityManager em, MagicRun run, in SpellTrace trace)
        {
            VoxelReader w = VoxelReader.Create(em);
            var centre = (int3)math.floor(trace.To + new float3(0f, 0.05f, 0f));
            switch (run.Scene)
            {
                case MagicScene.Grow:
                    for (int i = 0; i < trace.Cells.Length; i++) run.Cells.Add(run.ToLocal((Vector3)VillagerBody.Centre(trace.Cells[i])));
                    if (run.Cells.Count == 0) for (int i = 0; i < 9; i++) run.Cells.Add(run.T + new Vector3((i % 3 - 1) * 5f, 0f, (i / 3 - 1) * 5f)); // uma muda
                    run.Cells.Sort((a, b) => a.z.CompareTo(b.z));
                    break;
                case MagicScene.HealLand:
                    Disc(ref w, run, centre, (int)ForestRules.HealLandRadius);
                    break;
                case MagicScene.CoolLava:
                    if (!Lava.TryState(em, out LavaState lava)) break;
                    int r = MageRules.CoolRadius;
                    for (int z = -r; z <= r; z++)
                    for (int x = -r; x <= r; x++)
                    for (int y = r; y >= -r; y--)
                    {
                        int3 c = centre + new int3(x, y, z);
                        if (math.lengthsq(new float3(x, y, z)) > r * r + 0.01f || !lava.Cells.TryGetValue(c, out LavaCell cell) || cell.Amount == 0) continue;
                        run.Cells.Add(run.ToLocal(new Vector3(c.x + 0.5f, c.y + 1f, c.z + 0.5f)));
                        break; // só a de cima de cada coluna
                    }
                    break;
                case MagicScene.CallLava:
                    for (int z = -4; z <= 4; z++)
                    for (int x = -4; x <= 4; x++)
                    {
                        if (math.sqrt(x * x + z * z) > 4.7f) continue;
                        Vector3 p = run.ToWorld(run.T + new Vector3(x * 5f, 0f, z * 5f));
                        run.Cells.Add(run.ToLocal(OnGround(ref w, p)));
                    }
                    break;
                case MagicScene.Wall:
                case MagicScene.Thorns:
                    var line = new List<int3>();
                    FireMages.WallCells(trace.From, (int3)math.floor(trace.To), line);
                    foreach (int3 c in line) run.Cells.Add(run.ToLocal(OnGround(ref w, (Vector3)VillagerBody.Centre(c))));
                    break;
            }
            float far = 1f;
            foreach (Vector3 c in run.Cells) far = Mathf.Max(far, Mathf.Abs(c.z - run.T.z));
            foreach (Vector3 c in run.Cells) run.Rows.Add(Mathf.Clamp((c.z - run.T.z) / far * 4f, -4f, 4f));
        }

        static void Disc(ref VoxelReader w, MagicRun run, int3 centre, int r)
        {
            for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
                if (x * x + z * z <= r * r) run.Cells.Add(run.ToLocal(OnGround(ref w, new Vector3(centre.x + x + 0.5f, centre.y, centre.z + z + 0.5f))));
        }

        /// <summary>O topo do chão naquela coluna, a até 4 blocos da altura dada.</summary>
        static Vector3 OnGround(ref VoxelReader w, Vector3 p)
        {
            var c = new int3(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y + 0.05f) + 3, Mathf.FloorToInt(p.z));
            for (int k = 0; k < 8; k++, c.y--)
                if (w.IsSolid(c - new int3(0, 1, 0)) && !w.IsSolid(c)) return new Vector3(p.x, c.y, p.z);
            return p;
        }

        void Follow(EntityManager em, Live l, in SpellTrace trace)
        {
            MagicRun run = l.Run;
            run.Fade = trace.State == TraceState.Lost ? Mathf.Clamp01(1f - (trace.Age - trace.EndedAt) / 0.4f) : 1f;
            if (trace.State == TraceState.Preparing && run.Scene is MagicScene.Ball or MagicScene.Calm or MagicScene.CalmDragon or MagicScene.OakSkin) Place(em, l, trace);
            if (run.Scene is MagicScene.Flock or MagicScene.OakSkin) run.T = run.ToLocal(trace.To); // o alvo anda, e a cena vai com ele
            if (run.Scene == MagicScene.Roots) run.Ends = Impact[(int)MagicScene.Roots] + DruidSpells.RootsSeconds;
            if (run.Scene == MagicScene.Flock) run.Ends = Impact[(int)MagicScene.Flock] + DruidSpells.FlockSeconds;
            if (run.Scene == MagicScene.CalmDragon) run.Nose = run.ToLocal(Snout(em));
            if (run.Scene == MagicScene.Wall) run.WallEnds = Impact[(int)MagicScene.Wall] + MageRules.WallSeconds / CombatClock.Rate(em);
            Ready(l, trace.State == TraceState.Lost ? SceneTime(run.Scene, trace.EndedAt, trace.Prep, trace.Quick) : SceneTime(run.Scene, trace.Age, trace.Prep, trace.Quick));
        }

        /// <summary>A pose, os canteiros e o tombo do alvo neste instante.</summary>
        void Ready(Live l, float t)
        {
            MagicRun run = l.Run;
            l.Time = t;
            run.Pose = SpellPoses.Of(run.Scene, t);
            run.Pose.Heading = run.Heading;
            run.Pose.Id = run.Id;
            run.Pose.Wide = run.Wide(t);
            if (l.Caster != Entity.Null && t < SpellPoses.Length && run.Fade > 0f) SpellPoses.Set(l.Caster, run.Pose);
            if (run.Scene == MagicScene.Grow)
                for (int i = 0; i < run.Cells.Count; i++)
                {
                    Vector3 p = run.ToWorld(run.Cells[i]);
                    if (t >= Impact[0]) s_crops[new int3(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y + 0.05f), Mathf.FloorToInt(p.z))] = MagicRun.Grown(i, t);
                }
            float v = t - Impact[(int)run.Scene];
            if (run.Scene is MagicScene.Ball or MagicScene.Lance && l.Target != Entity.Null && v > 0f && v < 1f)
            {
                s_push[l.Target] = v;
                s_pushWay[l.Target] = Vector3.Normalize(Vector3.ProjectOnPlane(run.ToWorld(run.T) - run.ToWorld(Vector3.zero), Vector3.up) + Vector3.forward * 1e-4f);
            }
        }

        static Vector3 Snout(EntityManager em)
        {
            DragonData d = Dragon.State(em);
            return VolcanoRenderSystem.DragonPoint(d.Position, d.Heading, d.State == DragonState.Sleeping ? new Vector3(0f, 12f, 50f) : VolcanoRenderSystem.Mouth);
        }

        /// <summary>Os Espinheiros de pé, e os que caíram há pouco: a idade vem do prazo, para o save abrir com eles crescidos.</summary>
        void Bushes(EntityManager em, Entity colony, bool standing, float dt)
        {
            if (!standing && _bushes.Count == 0) return;
            foreach (Left b in _bushes.Values) b.Seen = false;
            if (standing)
            {
                DynamicBuffer<ThornCell> all = em.GetBuffer<ThornCell>(colony, true);
                double now = em.GetComponentData<WorldTime>(colony).Seconds;
                float rate = CombatClock.Rate(em), heading = 0f;
                if (all.Length > 1) { int3 a = all[0].Cell, z = all[all.Length - 1].Cell; heading = math.atan2(-(z.z - a.z), z.x - a.x); }
                VoxelReader w = VoxelReader.Create(em);
                for (int i = 0; i < all.Length; i++)
                {
                    ThornCell c = all[i];
                    if (!_bushes.TryGetValue(c.Cell, out Left b))
                    {
                        var run = new MagicRun { Scene = MagicScene.Thorns, Id = i };
                        Vector3 at = OnGround(ref w, (Vector3)VillagerBody.Centre(c.Cell));
                        run.Place(at, heading, at);
                        _bushes[c.Cell] = b = new Left { Run = run, Index = i };
                    }
                    b.Seen = true;
                    b.Ended = 0f;
                    b.Age = DruidSpells.ThornSeconds - (float)(c.Until - now) / rate - 0.094f * b.Index;
                }
            }
            _goneBushes.Clear();
            foreach (KeyValuePair<int3, Left> pair in _bushes)
            {
                Left b = pair.Value;
                if (!b.Seen) b.Ended += dt;
                if (b.Ended > 2.6f) { _goneBushes.Add(pair.Key); continue; }
                b.Run.Bush(b.Index, b.Age, b.Ended);
                Crumble(b, dt, false);
            }
            foreach (int3 c in _goneBushes) _bushes.Remove(c);
        }

        /// <summary>A casca acompanha quem a veste; quando acaba, racha onde ele estiver.</summary>
        void Barks(EntityManager em, Entity colony, float dt)
        {
            if (_skins.IsEmpty && _barks.Count == 0) return;
            foreach (Left b in _barks.Values) b.Seen = false;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            float rate = CombatClock.Rate(em);
            using (var worn = _skins.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity v in worn)
                {
                    if (!_barks.TryGetValue(v, out Left b)) _barks[v] = b = new Left { Run = new MagicRun { Scene = MagicScene.OakSkin, Id = v.Index } };
                    b.Seen = true;
                    b.Ended = 0f;
                    b.Age = DruidSpells.OakSeconds - (float)(em.GetComponentData<OakSkin>(v).Until - now) / rate;
                }
            _goneBarks.Clear();
            foreach (KeyValuePair<Entity, Left> pair in _barks)
            {
                Left b = pair.Value;
                if (!b.Seen) b.Ended += dt;
                if (b.Ended > 2.6f || !em.Exists(pair.Key)) { _goneBarks.Add(pair.Key); continue; }
                if (em.HasComponent<KnockedOut>(pair.Key)) continue; // caído, ela não acompanha o corpo
                VillagerBody body = em.GetComponentData<VillagerBody>(pair.Key);
                b.Run.Place(body.Position, body.Heading, body.Position);
                b.Run.Bark(b.Age, b.Ended);
                Crumble(b, dt, true);
            }
            foreach (Entity v in _goneBarks) _barks.Remove(v);
        }

        static void Crumble(Left b, float dt, bool bark)
        {
            if (b.Ended <= 0f || GameSettings.ParticleShare <= 0f) return;
            b.Steps += dt * 60.0;
            int n = Mathf.Min(6, (int)b.Steps);
            b.Steps -= (int)b.Steps;
            for (int k = 0; k < n; k++) b.Run.Crumble(b.Ended, bark);
        }

        /// <summary>Quem está preso se debate; quem está cercado gira às cegas.</summary>
        static void Shakes(EntityManager em, Entity colony)
        {
            if (!em.HasBuffer<SpellBind>(colony)) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            float rate = CombatClock.Rate(em), t = UnityEngine.Time.time;
            foreach (SpellBind b in em.GetBuffer<SpellBind>(colony, true))
            {
                float left = (float)(b.Until - now) / rate, all = b.Spell == Spell.Flock ? DruidSpells.FlockSeconds : DruidSpells.RootsSeconds;
                float force = Mathf.SmoothStep(0f, 1f, (all - left) / 0.87f) * Mathf.SmoothStep(0f, 1f, left / 0.5f);
                s_shake[b.Who] = b.Spell == Spell.Flock ? new Vector3(14f, 32f * Mathf.Sin(7f * t), 9f * Mathf.Sin(9f * t)) * force
                    : new Vector3(8f, 7f * Mathf.Sin(15f * t), 6f * Mathf.Sin(16f * t)) * force * (b.Pace <= 0f ? 1f : 0.4f);
            }
        }

        /// <summary>O muro que segue aceso depois da cena (ou que veio de um save): as mesmas labaredas, até ele se apagar.</summary>
        void OldWall(EntityManager em, Entity colony, bool burning, float dt)
        {
            if (!burning) { _oldWall = null; return; }
            DynamicBuffer<FireWallCell> wall = em.GetBuffer<FireWallCell>(colony, true);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            float left = (float)(wall[0].Until - now) / CombatClock.Rate(em);
            if (_oldWall == null || _oldWall.Cells.Count != wall.Length)
            {
                _oldWall = new MagicRun { Scene = MagicScene.Wall, Id = wall.Length };
                int3 a = wall[0].Cell, b = wall[wall.Length - 1].Cell;
                Vector3 middle = (Vector3)VillagerBody.Centre(wall[wall.Length / 2].Cell);
                float heading = math.atan2(-(b.z - a.z), b.x - a.x); // a linha fica de través
                _oldWall.Place(middle, heading, middle);
                VoxelReader w = VoxelReader.Create(em);
                foreach (FireWallCell c in wall) _oldWall.Cells.Add(_oldWall.ToLocal(OnGround(ref w, (Vector3)VillagerBody.Centre(c.Cell))));
            }
            float t = 1000f - left;
            _oldWall.WallEnds = 1000f;
            _oldWall.Detail = Mathf.Max(0.35f, GameSettings.ParticleShare);
            Steps(_oldWall, ref _oldSteps, t, dt, GameSettings.ParticleShare);
            _oldWall.Draw(t);
        }
    }
}
