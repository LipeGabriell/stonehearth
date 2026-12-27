using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// Os corpos de juntas macias (RigBody) de quem aparece às dezenas, a fauna: uma malha por modelo, que não muda, e
    /// quem a dobra é a placa de vídeo (SkinnedMeshRenderer). Por bicho, o processador só põe os ossos no lugar. Um
    /// desenho por bicho, no material dos modelos de voxel. O dragão e o Druida, que são um só, seguem em Rig.
    /// </summary>
    public static class SkinnedBody
    {
        sealed class Copy
        {
            public GameObject Root;
            public SkinnedMeshRenderer Renderer;
            public Transform[] Bones;
            public int Frame;
            public bool Shown;
        }

        static readonly Dictionary<(string, bool), Mesh> s_meshes = new Dictionary<(string, bool), Mesh>();
        static readonly Dictionary<(string, bool, int), Copy> s_copies = new Dictionary<(string, bool, int), Copy>();
        static readonly List<(string, bool, int)> s_gone = new List<(string, bool, int)>();
        static bool s_hooked;
        static int s_swept;
        /// <summary>Quantos quadros sem ser desenhado até a cópia ser jogada fora.</summary>
        const int Forget = 600;

        /// <summary>Quantos corpos estão no quadro (medidas).</summary>
        public static int Shown { get; private set; }

        static void Hook()
        {
            if (s_hooked) return;
            s_hooked = true;
            RenderPipelineManager.beginContextRendering += (_, _) => Sweep();
            Application.quitting += Clear;
        }

        /// <summary>Joga fora as cópias (outro mundo, o fim do jogo).</summary>
        public static void Clear()
        {
            foreach (Copy c in s_copies.Values)
                if (c.Root != null) { if (Application.isPlaying) Object.Destroy(c.Root); else Object.DestroyImmediate(c.Root); }
            s_copies.Clear();
        }

        /// <summary>Antes de o quadro ser desenhado, some quem não foi posto nele.</summary>
        static void Sweep()
        {
            int frame = Time.frameCount;
            if (s_swept == frame) return;
            s_swept = frame;
            int shown = 0;
            s_gone.Clear();
            foreach (KeyValuePair<(string, bool, int), Copy> pair in s_copies)
            {
                Copy c = pair.Value;
                if (c.Frame == frame) { shown++; continue; }
                if (c.Root == null || frame - c.Frame > Forget) { s_gone.Add(pair.Key); continue; }
                if (c.Shown) { c.Renderer.enabled = false; c.Shown = false; }
            }
            foreach ((string, bool, int) key in s_gone)
            {
                if (s_copies[key].Root != null) Object.Destroy(s_copies[key].Root);
                s_copies.Remove(key);
            }
            Shown = shown;
        }

        static Mesh MeshOf(string name, bool other, RigBody body)
        {
            if (s_meshes.TryGetValue((name, other), out Mesh mesh) && mesh != null) return mesh;
            int n = body.Faces * 4;
            var at = new Vector3[n];
            var normals = new Vector3[n];
            var uvs = new Vector2[n];
            var weights = new BoneWeight[n];
            var indices = new int[body.Faces * 6];
            for (int f = 0; f < body.Faces; f++)
            {
                int v = f * 4;
                Vector3 normal = RigBody.Normal(body.Direction[f]);
                for (int k = 0; k < 4; k++)
                {
                    RigBody.Weights4 w = body.Weights[v + k];
                    at[v + k] = body.Corners[v + k] * VoxMesher.VoxelSize;
                    normals[v + k] = normal;
                    weights[v + k] = new BoneWeight
                    {
                        boneIndex0 = w.B0, boneIndex1 = w.B1, boneIndex2 = w.B2, boneIndex3 = w.B3,
                        weight0 = w.W0 / 255f, weight1 = w.W1 / 255f, weight2 = w.W2 / 255f, weight3 = w.W3 / 255f,
                    };
                }
                Rig.Face(f, other ? body.Other[f] : body.Color[f], body.Shade[f], (body.Direction[f] & 1) == 1, uvs, indices);
            }
            mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(at);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.boneWeights = weights;
            var binds = new Matrix4x4[body.Bones];
            for (int i = 0; i < binds.Length; i++) binds[i] = Matrix4x4.identity;
            mesh.bindposes = binds;
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, true);
            return s_meshes[(name, other)] = mesh;
        }

        /// <summary>A malha em repouso, para um retrato.</summary>
        public static Mesh Rest(string name, bool other = false)
        {
            RigBody body = Rig.Body(name);
            return body == null ? null : MeshOf(name, other, body);
        }

        static Copy Make(string name, bool other, RigBody body)
        {
            Hook();
            var root = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            var c = new Copy { Root = root, Bones = new Transform[body.Bones] };
            for (int i = 0; i < c.Bones.Length; i++)
            {
                var bone = new GameObject("osso") { hideFlags = HideFlags.HideAndDontSave };
                bone.transform.SetParent(root.transform, false);
                c.Bones[i] = bone.transform;
            }
            c.Renderer = root.AddComponent<SkinnedMeshRenderer>();
            c.Renderer.sharedMesh = MeshOf(name, other, body);
            c.Renderer.sharedMaterial = VoxArt.Material;
            c.Renderer.bones = c.Bones;
            c.Renderer.quality = SkinQuality.Bone4;
            c.Renderer.shadowCastingMode = ShadowCastingMode.On;
            c.Renderer.lightProbeUsage = LightProbeUsage.Off;
            c.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            c.Renderer.updateWhenOffscreen = false;
            // A caixa em repouso com folga: a pose mais esticada (o galope, o salto) cabe nela.
            Bounds b = c.Renderer.sharedMesh.bounds;
            b.Expand(b.size * 0.35f + Vector3.one * 0.5f);
            c.Renderer.localBounds = b;
            c.Shown = true;
            return c;
        }

        /// <summary>Um corpo na pose dos `bones`, neste quadro. `who` separa os que aparecem juntos; `other`, a segunda
        /// pelagem. Debaixo do mouse ele vai pelo caminho de Rig, que o contorno sabe ler.</summary>
        public static void Draw(string name, Bone[] bones, Matrix4x4 root, int who, bool other = false)
        {
            if (!VoxArt.Ready) return;
            if (Highlight.Capturing || VoxArt.Collect != null) { Rig.Draw(name, bones, root, who, other); return; }
            RigBody body = Rig.Body(name);
            if (body == null) return;
            if (!s_copies.TryGetValue((name, other, who), out Copy c) || c.Root == null) s_copies[(name, other, who)] = c = Make(name, other, body);
            c.Frame = Time.frameCount;
            if (!c.Shown) { c.Renderer.enabled = true; c.Shown = true; }
            Transform at = c.Root.transform;
            at.SetPositionAndRotation(root.GetPosition(), root.rotation);
            at.localScale = root.lossyScale;
            for (int i = 0; i < c.Bones.Length; i++)
            {
                // Os ossos das poses são giro, lugar e, na perna, um esticão ao longo dela.
                float3x3 r = bones[i].R;
                Quaternion turn = Quaternion.LookRotation(r.c2, r.c1);
                c.Bones[i].SetLocalPositionAndRotation(bones[i].O * VoxMesher.VoxelSize, turn);
                c.Bones[i].localScale = new Vector3(math.length(r.c0), math.length(r.c1), math.length(r.c2));
            }
            DrawCounts.Parts++;
            if (ClipProbe.Recording) ClipProbe.NoteBody("rigs/" + name, root, body, bones, Rig.NoFloor);
        }
    }
}
