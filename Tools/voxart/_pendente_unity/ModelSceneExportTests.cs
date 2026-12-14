#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// A model pointed at in the game goes to a MagicaVoxel scene with the world around it
    /// (ModelSceneExport, F9 in the editor): the model alone as the object MODELO, its pivot in
    /// pink; the other door of the same wall as a copy of it; the blocks and the other objects as
    /// references. Tools/voxart/voxedit.py reads the scene back.
    /// </summary>
    public class ModelSceneExportTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ClipProbe.Recording = false;
            ClipProbe.Frame.Clear();
            ObjectArtRenderSystem.DoorsOpen = null;
            GameBootstrap.AutoStartSeed = null;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        /// <summary>The objects of a written scene: (name, layer, voxels, model index).</summary>
        static List<(string name, int layer, int voxels, int model)> ReadScene(string file)
        {
            byte[] d = File.ReadAllBytes(file);
            Assert.AreEqual("VOX ", Encoding.ASCII.GetString(d, 0, 4));
            var counts = new List<int>();
            var shapes = new Dictionary<int, int>();
            var transforms = new List<(string name, int child, int layer)>();
            int pos = 20;
            string Str(ref int p) { int n = System.BitConverter.ToInt32(d, p); string s = Encoding.UTF8.GetString(d, p + 4, n); p += 4 + n; return s; }
            Dictionary<string, string> Dict(ref int p)
            {
                int n = System.BitConverter.ToInt32(d, p); p += 4;
                var r = new Dictionary<string, string>();
                for (int i = 0; i < n; i++) { string k = Str(ref p); r[k] = Str(ref p); }
                return r;
            }
            while (pos + 12 <= d.Length)
            {
                string id = Encoding.ASCII.GetString(d, pos, 4);
                int n = System.BitConverter.ToInt32(d, pos + 4), ch = System.BitConverter.ToInt32(d, pos + 8);
                int b = pos + 12;
                if (id == "XYZI") counts.Add(System.BitConverter.ToInt32(d, b));
                if (id == "nTRN")
                {
                    int p = b + 4;
                    var attrs = Dict(ref p);
                    int child = System.BitConverter.ToInt32(d, p), layer = System.BitConverter.ToInt32(d, p + 8);
                    attrs.TryGetValue("_name", out string name);
                    transforms.Add((name ?? "", child, layer));
                }
                if (id == "nSHP")
                {
                    int p = b + 4;
                    Dict(ref p);
                    shapes[System.BitConverter.ToInt32(d, b)] = System.BitConverter.ToInt32(d, p + 4);
                }
                pos = b + n + ch;
            }
            var objects = new List<(string, int, int, int)>();
            foreach (var t in transforms)
                if (shapes.TryGetValue(t.child, out int model)) objects.Add((t.name, t.layer, counts[model], model));
            return objects;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator PointedModel_GoesToAScene_WithTheWorldAround()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });
            int3 o = Object.FindAnyObjectByType<GameBootstrap>().Banner + new int3(0, 10, 26);
            // A stone floor, and a plank wall with two doorways (x 3..5 and 9..11).
            for (int x = -4; x <= 14; x++)
            for (int z = -4; z <= 8; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Stone);
                for (int y = 0; y <= 7; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            for (int x = 0; x <= 13; x++)
            for (int y = 0; y <= 5; y++)
                if (!(((x >= 3 && x <= 5) || (x >= 9 && x <= 11)) && y <= 3))
                    VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, 4), BlockIds.Planks);
            VoxelReader reader = default;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(14, -1, 8)) && reader.Block(o + new int3(13, 5, 4)) == BlockIds.Planks) break;
            }
            Assert.IsTrue(reader.IsSolid(o + new int3(14, -1, 8)) && reader.Block(o + new int3(13, 5, 4)) == BlockIds.Planks, "floor and wall in place");
            foreach (int x in new[] { 4, 10 })
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Door, o + new int3(x, 0, 4), 0, out _, built: true, check: false));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chest, o + new int3(1, 0, 1), 0, out _, built: true));
            ObjectArtRenderSystem.DoorsOpen = false;
            for (int i = 0; i < 5; i++) yield return null;

            ClipProbe.Frame.Clear();
            ClipProbe.Recording = true;
            yield return null;
            yield return null;
            ClipProbe.Recording = false;
            var frame = new List<ClipProbe.Instance>(ClipProbe.Frame);
            ClipProbe.Frame.Clear();

            ClipProbe.Instance Find(string path, int3 near)
            {
                foreach (ClipProbe.Instance inst in frame)
                    if (inst.Path == path && math.distance((float3)(Vector3)inst.Matrix.GetColumn(3), (float3)near) < 2.5f) return inst;
                Assert.Fail($"{path} drawn near {near}");
                return default;
            }

            string folder = Path.Combine(Application.temporaryCachePath, "cenas-teste");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);

            // The left leaf of the first door: the other door's left leaf comes in as a copy.
            string door = ModelSceneExport.Export(Find("furniture/door_leaf_left", o + new int3(3, 0, 4)), frame, em,
                Path.Combine(folder, "furniture", "door_leaf_left.vox"));
            var objects = ReadScene(door);
            var model = objects.Find(x => x.name == "MODELO furniture/door_leaf_left");
            Assert.AreEqual(0, model.layer, "the model on its own layer");
            Assert.Greater(model.voxels, 100);
            Assert.IsTrue(objects.Exists(x => x.name.StartsWith("MODELO furniture/door_leaf_left - copia") && x.model == model.model),
                "the other door's leaf is an instance of the same model");
            Assert.IsTrue(objects.Exists(x => x.name.StartsWith("blocos do mundo") && x.voxels > 1000), "the floor and the wall");
            Assert.IsTrue(objects.Exists(x => x.name.StartsWith("objetos e aldeoes") && x.voxels > 500), "the chest and the rest of the doors");
            Assert.IsTrue(File.Exists(Path.ChangeExtension(door, ".json")), "the note voxedit.py reads");

            string chest = ModelSceneExport.Export(Find("furniture/chest", o + new int3(1, 0, 1)), frame, em,
                Path.Combine(folder, "furniture", "chest.vox"));
            Assert.IsTrue(ReadScene(chest).Exists(x => x.name == "MODELO furniture/chest"));
            Debug.Log($"[ModelSceneExport] scenes written: {door} {chest}");
        }
    }
}
#endif
