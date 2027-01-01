using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>Uma planta: o que ela tem de fixo. O vento de cada quadro entra por cima (SwayJob).</summary>
    public struct Swaying
    {
        /// <summary>O modelo em volta do pé dele: giro próprio e tamanho.</summary>
        public float4x4 Base;
        /// <summary>Onde o pé fica.</summary>
        public float3 Foot;
        /// <summary>Onde o vento é sentido, e de onde se mede a distância até a câmera.</summary>
        public float3 Place;
        /// <summary>Quanto se inclina com o vento (0 nada, 1 como um tufo).</summary>
        public float Bend;
        /// <summary>Copa que desliza inteira com o vento: o tamanho dela (0 não é copa).</summary>
        public float Crown;
        /// <summary>Boiando na água: o passo dela no balanço (0 não boia).</summary>
        public float Float;
        /// <summary>1: só aparece até o alcance; 0: sempre.</summary>
        public int Near;
    }

    /// <summary>As matrizes de todas as cópias de um modelo, com o vento de agora.</summary>
    [BurstCompile]
    struct SwayJob : IJob
    {
        [ReadOnly] public NativeArray<Swaying> Things;
        public NativeList<float4x4> Matrices;
        public Breeze Wind;
        public float3 Focus;
        public float Reach;

        public void Execute()
        {
            Matrices.ResizeUninitialized(Things.Length);
            float3 axis = Wind.Across;
            int n = 0;
            for (int i = 0; i < Things.Length; i++)
            {
                Swaying t = Things[i];
                if (t.Near != 0 && math.distancesq(t.Place, Focus) > Reach * Reach) continue;
                float3 foot = t.Foot;
                if (t.Crown > 0f) foot += Wind.CrownOffset(t.Place, t.Crown);
                if (t.Float > 0f) foot.y += math.sin(Wind.Time * 1.1f + t.Float) * 0.03f;
                float4x4 m = t.Base;
                if (t.Bend > 0f) m = math.mul(new float4x4(quaternion.AxisAngle(axis, -math.radians(Wind.LeanDegrees(t.Place) * t.Bend)), 0f), m);
                m.c3.xyz += foot;
                Matrices[n++] = m;
            }
            Matrices.Length = n;
        }
    }

    /// <summary>
    /// O que balança ao vento e de resto não muda (relva, árvores, moitas, lavoura): guardado por canteiros (Patch), cada
    /// um refeito só quando o que há nele muda. Por quadro, um trabalho em paralelo por modelo põe o vento em todas as
    /// cópias, e VoxArt as desenha logo antes de a imagem sair.
    /// </summary>
    public sealed class SwaySet : IDisposable
    {
        public sealed class Patch
        {
            internal ulong Stamp;
            internal int Seen;
            internal readonly List<(Mesh Mesh, Swaying Thing)> Things = new List<(Mesh, Swaying)>();

            public void Add(Mesh mesh, in Swaying thing)
            {
                if (mesh != null) Things.Add((mesh, thing));
            }
        }

        internal sealed class Kind
        {
            public Mesh Mesh;
            public Bounds Box;
            public NativeList<Swaying> Things;
            public NativeList<float4x4> Matrices;
        }

        readonly Dictionary<long, Patch> _patches = new Dictionary<long, Patch>();
        readonly Dictionary<Mesh, Kind> _kinds = new Dictionary<Mesh, Kind>();
        readonly List<long> _gone = new List<long>();
        JobHandle _jobs;
        int _round;
        bool _changed;

        /// <summary>Com a paleta da vegetação (a secura, as cores da noite) em vez da de todos os modelos.</summary>
        internal readonly bool Plants;

        public SwaySet(bool plants) => Plants = plants;

        internal Dictionary<Mesh, Kind>.ValueCollection Kinds
        {
            get { _jobs.Complete(); return _kinds.Values; }
        }

        public void Begin() => _round++;

        /// <summary>O canteiro entra neste quadro. True: mudou (ou é novo) e está vazio, para quem chama encher.</summary>
        public bool Changed(long key, ulong stamp, out Patch patch)
        {
            if (!_patches.TryGetValue(key, out patch)) _patches[key] = patch = new Patch { Stamp = ~stamp };
            patch.Seen = _round;
            if (patch.Stamp == stamp) return false;
            patch.Stamp = stamp;
            patch.Things.Clear();
            _changed = true;
            return true;
        }

        /// <summary>Os canteiros que não entraram saem; o vento começa a ser posto nos outros.</summary>
        public void Show(Vector3 focus = default, float reach = 0f)
        {
            _jobs.Complete();
            _gone.Clear();
            foreach (KeyValuePair<long, Patch> pair in _patches)
                if (pair.Value.Seen != _round) _gone.Add(pair.Key);
            foreach (long key in _gone) { _changed |= _patches[key].Things.Count > 0; _patches.Remove(key); }
            if (_changed) Gather();
            _changed = false;
            if (_patches.Count == 0) return;
            Breeze wind = Wind.Now;
            _jobs = default;
            foreach (Kind kind in _kinds.Values)
                if (kind.Things.Length > 0)
                    _jobs = JobHandle.CombineDependencies(_jobs, new SwayJob
                    {
                        Things = kind.Things.AsArray(), Matrices = kind.Matrices, Wind = wind, Focus = focus, Reach = reach,
                    }.Schedule());
            JobHandle.ScheduleBatchedJobs();
            VoxArt.Show(this);
        }

        void Gather()
        {
            foreach (Kind kind in _kinds.Values) { kind.Things.Clear(); kind.Matrices.Clear(); }
            Mesh last = null;
            Kind into = null;
            foreach (Patch patch in _patches.Values)
                foreach ((Mesh mesh, Swaying thing) in patch.Things)
                {
                    if (!ReferenceEquals(mesh, last))
                    {
                        if (!_kinds.TryGetValue(mesh, out into))
                            _kinds[mesh] = into = new Kind
                            {
                                Mesh = mesh, Box = mesh.bounds,
                                Things = new NativeList<Swaying>(64, Allocator.Persistent), Matrices = new NativeList<float4x4>(64, Allocator.Persistent),
                            };
                        last = mesh;
                    }
                    into.Things.Add(thing);
                }
        }

        public void Dispose()
        {
            _jobs.Complete();
            foreach (Kind kind in _kinds.Values) { kind.Things.Dispose(); kind.Matrices.Dispose(); }
            _kinds.Clear();
            _patches.Clear();
            VoxArt.Forget(this);
        }
    }
}
