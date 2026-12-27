using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// O Druida em forma de bicho: o corpo de cada forma nas poses aprovadas em 26/12 (BeastPose) e a
    /// transformação (BeastMorph). O jogo só guarda a forma, o lugar e se ele luta; os passos são contados
    /// aqui pela distância andada de verdade, e a troca de forma é percebida pelo quadro em que ela muda.
    /// Tudo pelo relógio que para na pausa e acompanha a velocidade.
    /// </summary>
    public static class BeastArt
    {
        /// <summary>O gesto antes de os voxels se soltarem (segundos de tela em 1×).</summary>
        public const float Cast = 0.64f;
        static readonly string[] Names = { "druid_wolf", "druid_bear", "druid_deer", "druid_owl" };
        /// <summary>A luz verde sobre cada forma (blocos acima dos pés).</summary>
        static readonly float[] MarkHeight = { 2.7f, 3.4f, 4.4f, 2.3f };
        static readonly Color Mark = new Color(0.6f, 2.0f, 0.9f);

        sealed class State
        {
            public DruidForm Form;
            public DruidForm From;
            /// <summary>Desde quando muda de forma (negativo: não muda).</summary>
            public float Changed = -99f;
            public bool Paired;
            public BeastMorph Morph;
            public Vector3 Last;
            public float Seen = -99f;
            public float Cycle, Move;
            public BeastBlow Blow;
            public float Struck;
            public int Blows;
            public readonly Bone[] Bones = new Bone[BeastPose.Bones];
        }

        static readonly Dictionary<int, State> s_states = new Dictionary<int, State>();
        static readonly List<(Mesh mesh, Matrix4x4 matrix, Texture2D palette)> s_person = new List<(Mesh, Matrix4x4, Texture2D)>();
        static bool s_drawingPerson;
        static bool s_hooked;

        static State Of(int id)
        {
            if (!s_hooked)
            {
                s_hooked = true;
                System.AppDomain.CurrentDomain.DomainUnload += (_, _) => Clear();
                Application.quitting += Clear;
            }
            if (!s_states.TryGetValue(id, out State s)) s_states[id] = s = new State();
            return s;
        }

        /// <summary>Esquece quem estava em que passo (outro mundo, os testes).</summary>
        public static void Clear()
        {
            foreach (State s in s_states.Values) s.Morph?.Dispose();
            s_states.Clear();
        }

        static int Kind(DruidForm f) => f == DruidForm.Wolf ? BeastPose.Wolf : f == DruidForm.Bear ? BeastPose.Bear : f == DruidForm.Deer ? BeastPose.Deer : BeastPose.Owl;

        /// <summary>O gesto da transformação, para VillagerModel (k de 0 a 1), ou -1.</summary>
        public static float CastOf(int id, float time)
        {
            if (s_drawingPerson) return 1f;
            if (s_states.Count == 0 || !s_states.TryGetValue(id, out State s)) return -1f;
            float t = time - s.Changed;
            if (s.Form != DruidForm.Human) return t >= 0f && t < Cast ? Curve.Smooth(t, 0f, 0.45f) : -1f;
            // Na volta, o gesto se desfaz depois dos voxels.
            t -= BeastMorph.Seconds;
            return t >= 0f && t < Cast && s.From != DruidForm.Human ? 1f - Curve.Smooth(t, 0f, 0.45f) : -1f;
        }

        /// <summary>O nome da pose pedida pela bancada, em golpe.</summary>
        static BeastBlow Named(string name) => name switch
        {
            "morder" => BeastBlow.Bite, "patas" => BeastBlow.Rear, "chifrada" => BeastBlow.Horns, "coice" => BeastBlow.Kick, "garras" => BeastBlow.Talons, _ => BeastBlow.None,
        };

        /// <summary>O próximo golpe de cada forma. O urso fica de pé a cada três; o cervo dá coice em quem está atrás.</summary>
        public static BeastBlow Next(int kind, int count, bool behind) => kind switch
        {
            BeastPose.Wolf => BeastBlow.Bite,
            BeastPose.Bear => count % 3 == 2 ? BeastBlow.Rear : BeastBlow.Bite,
            BeastPose.Deer => behind ? BeastBlow.Kick : BeastBlow.Horns,
            _ => BeastBlow.Talons,
        };

        /// <summary>Desenha o bicho no lugar do aldeão (true), ou deixa para o modelo de gente (false).</summary>
        public static bool Draw(EntityManager em, Entity v, float time)
        {
            if (!em.HasComponent<Druid>(v)) return false;
            DruidForm form = em.GetComponentData<Druid>(v).Form;
            int id = em.GetComponentData<Hearth.Village.Villager>(v).Id;
            State s = Of(id);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            Vector3 at = body.Position;
            float gone = time - s.Seen;
            // Visto agora pela primeira vez (ou depois de um tempo longe): já está na forma dele.
            if (gone > 1f || gone < 0f) { s.Form = s.From = form; s.Changed = -99f; s.Last = at; s.Move = 0f; s.Blow = BeastBlow.None; }
            if (form != s.Form)
            {
                // De um bicho a outro o jogo passa por gente; se não passar, muda direto.
                s.From = s.Form;
                s.Form = form;
                s.Changed = time;
                s.Paired = false;
            }
            s.Seen = time;
            float dt = math.max(0f, gone > 1f ? 0f : gone), since = time - s.Changed;
            var root = Matrix4x4.TRS(at, Quaternion.Euler(0f, body.Heading * Mathf.Rad2Deg, 0f), Vector3.one);
            Walk(s, form == DruidForm.Human ? s.From : form, at, dt);

            bool leaving = form == DruidForm.Human;
            if (leaving && (s.From == DruidForm.Human || since >= BeastMorph.Seconds))
            {
                if (since > BeastMorph.Seconds + Cast) { s.Morph?.Dispose(); s.Morph = null; s.From = DruidForm.Human; }
                return false;
            }
            float start = leaving ? 0f : Cast;
            if (since < start + BeastMorph.Seconds)
            {
                int kindTo = Kind(leaving ? s.From : form);
                if (!s.Paired)
                {
                    s.Paired = true;
                    s.Morph ??= new BeastMorph();
                    s.Morph.Begin(Person(em, v, time, out Matrix4x4 personRoot), personRoot, Rig.Body(Names[kindTo]));
                }
                if (since < start) return false; // o gesto, com o modelo de gente
                float u = (since - start) / BeastMorph.Seconds;
                s.Morph.Draw(leaving ? 1f - u : u, root);
                return true;
            }
            s.Morph?.Dispose();
            s.Morph = null;

            int kind = Kind(form);
            Fight(em, v, s, kind, id, body, time);
            var pose = new BeastPose { Kind = kind, Time = time, Move = s.Move, Cycle = s.Cycle, Blow = s.Blow, Into = time - s.Struck };
            Draw(pose, root, id, s.Bones);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, MarkHeight[kind] + (kind == BeastPose.Owl && pose.Aloft ? 1f : 0f), 0f), Quaternion.identity, Vector3.one * 0.12f), Mark, true);
            return true;
        }

        /// <summary>Um bicho numa pose.</summary>
        public static void Draw(in BeastPose pose, Matrix4x4 root, int who, Bone[] bones)
        {
            pose.Solve(bones);
            bool aloft = pose.Kind == BeastPose.Owl && pose.Aloft;
            Rig.Draw(aloft ? "druid_owl_flying" : Names[pose.Kind], bones, root, who, floor: aloft ? Rig.NoFloor : Rig.Floor);
        }

        /// <summary>A passada anda com a distância percorrida (nunca com o relógio): o pé apoiado fica no lugar dele.</summary>
        static void Walk(State s, DruidForm form, Vector3 at, float dt)
        {
            float step = new Vector2(at.x - s.Last.x, at.z - s.Last.z).magnitude;
            s.Last = at;
            if (dt <= 0f) return;
            // Um salto (o empurrão, a chegada de viagem) não é passo.
            bool walking = step > 0.05f * dt && step < 12f * dt + 0.05f;
            int kind = Kind(form);
            if (kind == BeastPose.Owl) { s.Move = 1f; return; } // no jogo ela nunca pousa: voa ou paira
            if (walking) s.Cycle = math.frac(s.Cycle + step / (BeastPose.StrideOf(kind) * VoxMesher.VoxelSize));
            s.Move = math.saturate(s.Move + (walking ? dt : -dt) / 0.25f);
        }

        static void Fight(EntityManager em, Entity v, State s, int kind, int id, in VillagerBody body, float time)
        {
            if (s.Blow != BeastBlow.None && time - s.Struck < BeastPose.Seconds(s.Blow)) return;
            s.Blow = BeastBlow.None;
            BeastBlow asked = BenchPoses.Any ? Named(BenchPoses.Of(id)) : BeastBlow.None;
            bool fighting = body.Working && em.HasComponent<VillagerTask>(v) && em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Defend;
            if (asked == BeastBlow.None && !fighting) return;
            s.Blow = asked != BeastBlow.None ? asked : Next(kind, s.Blows++, kind == BeastPose.Deer && EnemyBehind(em, body));
            s.Struck = time;
        }

        /// <summary>O inimigo mais perto está atrás dele? A regra de luta não diz; é só para escolher o golpe que se vê.</summary>
        static bool EnemyBehind(EntityManager em, in VillagerBody body)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>());
            using var all = q.ToComponentDataArray<Raider>(Unity.Collections.Allocator.Temp);
            float best = 16f;
            bool behind = false;
            var ahead = new float2(math.sin(body.Heading), math.cos(body.Heading));
            foreach (Raider r in all)
            {
                float2 to = r.Position.xz - body.Position.xz;
                float d = math.lengthsq(to);
                if (d >= best) continue;
                best = d;
                behind = math.dot(to, ahead) < 0f;
            }
            return behind;
        }

        /// <summary>Os pedaços do aldeão no fim do gesto, como VillagerModel os desenharia agora.</summary>
        static List<(Mesh, Matrix4x4, Texture2D)> Person(EntityManager em, Entity v, float time, out Matrix4x4 root)
        {
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            root = Matrix4x4.TRS(body.Position, Quaternion.Euler(0f, body.Heading * Mathf.Rad2Deg, 0f), Vector3.one);
            s_person.Clear();
            string owner = ClipProbe.Owner;
            VoxArt.Collect = s_person;
            s_drawingPerson = true;
            try { VillagerModel.Draw(em, v, time, false); }
            finally { VoxArt.Collect = null; s_drawingPerson = false; ClipProbe.Owner = owner; }
            return s_person;
        }
    }
}
