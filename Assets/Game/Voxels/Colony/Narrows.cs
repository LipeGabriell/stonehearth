using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A vez nas passagens de uma célula (a porta, o corredor): quem vai entrar reserva a célula, e os outros
    /// esperam parados antes dela. Sem isto dois chegavam à boca da porta ao mesmo tempo e se espremiam. A
    /// reserva cai quando o dono passa, some ou não chega em tempo. Vale para quem luta e para os orcs.
    /// </summary>
    public sealed class Narrows
    {
        /// <summary>Entre uma célula reservada e a de outro cabe um corpo.</summary>
        const float Apart = 1.6f;
        /// <summary>Reserva (ou espera) quem está a até tanto da célula; e por quantos segundos ela vale sem ser renovada.</summary>
        const float From = 2.6f;
        const double Keep = 1.0, Remember = 3.0;
        /// <summary>De frente um para o outro na mesma passagem por tantos segundos: os dois passam um pelo outro.</summary>
        const double Standoff = 1.0;
        /// <summary>Do mesmo lado, quem está tanto mais perto passa na frente: o da frente da fila não espera pelo de trás.</summary>
        const float Nearer = 0.4f;

        struct Turn
        {
            public Entity Owner;
            public double Until, Since;
            public float2 Way;
            /// <summary>A que distância o dono estava na última vez que a renovou.</summary>
            public float Far;
        }

        readonly Dictionary<Entity, double> _passing = new Dictionary<Entity, double>();
        readonly Dictionary<int3, Turn> _turns = new Dictionary<int3, Turn>();
        readonly Dictionary<int3, (bool Narrow, double Until)> _known = new Dictionary<int3, (bool, double)>();
        readonly List<int3> _old = new List<int3>();
        readonly Dictionary<Entity, (double Since, double Last)> _waiting = new Dictionary<Entity, (double, double)>();
        readonly List<Entity> _gone = new List<Entity>();
        double _swept;

        /// <summary>Quem deve atravessar o outro agora (o BodySpace os deixa passar um pelo outro).</summary>
        public readonly List<(Entity A, Entity B)> Crossing = new List<(Entity, Entity)>();

        /// <summary>Parado antes de uma passagem, à espera da vez: está na fila, e ninguém passa por dentro dele.</summary>
        public int Queue => _waiting.Count;
        public bool Waits(Entity who) => _waiting.ContainsKey(who);

        /// <summary>Quem não tem a vez não fica na boca da passagem: recua, de frente para ela, até deixar lugar para quem vai passar.</summary>
        const float ClearOf = 2.4f;
        int3 _barred;
        bool _opposed;

        /// <summary>Depois de um MayStep falso: para onde recuar. Falso: já está longe o bastante.</summary>
        public bool BackOff(float3 at, out float2 away)
        {
            float2 d = at.xz - VillagerBody.Centre(_barred).xz;
            float far = math.length(d);
            away = far > 0.01f ? d / far : default;
            return !_opposed && far > 0.01f && far < ClearOf;
        }

        /// <summary>De quem é a vez e quem espera, por extenso (testes).</summary>
        public string Tell(Entity who)
        {
            string s = Waits(who) ? ", na fila" : "";
            foreach (KeyValuePair<int3, Turn> t in _turns) if (t.Value.Owner == who) s += $", com a vez em {t.Key} até {t.Value.Until:0.0}, a {t.Value.Far:0.0}";
            return s;
        }

        public void Clear()
        {
            _turns.Clear();
            _known.Clear();
            _waiting.Clear();
            _passing.Clear();
            Crossing.Clear();
        }

        /// <summary>
        /// Pode dar o passo para esta célula? Olha também a seguinte, para quem espera parar antes da boca e não nela.
        /// Falso: outro tem a vez, e ele espera onde está. O relógio é o das fichas.
        /// </summary>
        public bool MayStep(Entity who, float3 at, int3 next, int3 after, ref VoxelReader world, double now)
        {
            if (now - _swept > 0.5 || _swept > now + 1.0) Sweep(now);
            if (_passing.TryGetValue(who, out double until) && until > now) return true;
            if (_turns.Count > 0) Passed(who, at);
            if (!IsNarrow(next, ref world, now))
            {
                if (after.Equals(next) || !IsNarrow(after, ref world, now)) { if (_waiting.Count > 0) _waiting.Remove(who); return true; }
                next = after;
            }
            float2 way = math.normalizesafe(VillagerBody.Centre(next).xz - at.xz);
            float far = math.distance(at.xz, VillagerBody.Centre(next).xz);
            if (far > From) { _waiting.Remove(who); return true; }
            _old.Clear();
            foreach (KeyValuePair<int3, Turn> t in _turns)
            {
                if (t.Value.Owner == who || t.Value.Until < now || math.abs(t.Key.y - next.y) > 2 || math.distance((float2)t.Key.xz, (float2)next.xz) >= (math.dot(t.Value.Way, way) < -0.8f ? 3.5f : Apart)) continue;
                bool same = math.dot(t.Value.Way, way) >= -0.3f; // de lado também conta: na boca da porta chegam de três lados
                if (same && t.Value.Far > 0.8f && far < t.Value.Far - Nearer) { _old.Add(t.Key); continue; }
                double since = _waiting.TryGetValue(who, out var w) ? w.Since : now;
                _waiting[who] = (since, now);
                // Um vem de cada lado: ninguém cede para trás numa passagem dessas; cruzam.
                if (now - since > Standoff && math.dot(t.Value.Way, way) < -0.3f) { Crossing.Add((who, t.Value.Owner));
                    _passing[who] = _passing[t.Value.Owner] = now + Hearth.Fighting.BodySpace.PassFor;
                    _waiting.Remove(who);
                    _waiting.Remove(t.Value.Owner);
                    return true; }
                _barred = next;
                _opposed = !same;
                return false;
            }
            foreach (int3 c in _old) _turns.Remove(c);
            _waiting.Remove(who);
            _turns[next] = new Turn { Owner = who, Until = now + Keep, Since = now, Way = way, Far = far };
            return true;
        }

        /// <summary>
        /// Empurrado para a frente, já passou deste passo do caminho: está mais perto do seguinte que o próprio passo.
        /// Sem isto ele voltaria para trás a fim de pisar onde não precisa mais, contra a fila inteira.
        /// </summary>
        public static bool Past(float3 at, int3 step, int3 next)
        {
            float3 goal = VillagerBody.Centre(next);
            float far = math.distance(at.xz, goal.xz);
            return math.abs(step.y - next.y) <= 1 && math.abs(at.y - goal.y) < 1.6f && far <= 1.45f && far < math.distance(VillagerBody.Centre(step).xz, goal.xz) - 0.05f;
        }

        /// <summary>Quem já saiu de uma passagem a libera na hora.</summary>
        void Passed(Entity who, float3 at)
        {
            _old.Clear();
            foreach (KeyValuePair<int3, Turn> t in _turns) if (t.Value.Owner == who && math.distance(VillagerBody.Centre(t.Key).xz, at.xz) > Apart && math.dot(VillagerBody.Centre(t.Key).xz - at.xz, t.Value.Way) < 0f) _old.Add(t.Key);
            foreach (int3 c in _old) _turns.Remove(c);
        }

        void Sweep(double now)
        {
            _swept = now;
            _old.Clear();
            foreach (KeyValuePair<int3, Turn> t in _turns) if (t.Value.Until < now || t.Value.Until > now + 10.0) _old.Add(t.Key);
            foreach (int3 c in _old) _turns.Remove(c);
            if (_known.Count > 512) _known.Clear();
            _gone.Clear();
            foreach (KeyValuePair<Entity, (double Since, double Last)> w in _waiting) if (w.Value.Last < now - 0.5 || w.Value.Last > now + 10.0) _gone.Add(w.Key);
            foreach (Entity e in _gone) _waiting.Remove(e);
            _gone.Clear();
            foreach (var pair in _passing) if (pair.Value < now || pair.Value > now + 10) _gone.Add(pair.Key);
            foreach (Entity e in _gone) _passing.Remove(e);
        }

        /// <summary>Sem chão dos dois lados, num eixo: só cabe um.</summary>
        bool IsNarrow(int3 c, ref VoxelReader world, double now)
        {
            if (_known.TryGetValue(c, out var k) && now < k.Until && k.Until < now + 10.0) return k.Narrow;
            bool narrow = (!Open(ref world, c, 1, 0) && !Open(ref world, c, -1, 0)) || (!Open(ref world, c, 0, 1) && !Open(ref world, c, 0, -1));
            _known[c] = (narrow, now + Remember);
            return narrow;
        }

        static bool Open(ref VoxelReader world, int3 c, int x, int z)
        {
            for (int dy = -1; dy <= 1; dy++) if (NavCore.IsWalkable(ref world, c + new int3(x, dy, z))) return true;
            return false;
        }
    }
}
