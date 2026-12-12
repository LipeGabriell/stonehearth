using System.IO;
using Hearth.Client;
using NUnit.Framework;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>The voxel art: .vox files import as meshes, the palette has its villager slots.</summary>
    public class VoxArtTests
    {
        static readonly string[] Parts =
        {
            "villager/head", "villager/head_closed", "villager/hand", "villager/hand_left", "villager/boot", "villager/boot_left",
            "villager/torso_worker", "villager/torso_farmer", "villager/hair_short", "villager/hair_long_hat", "villager/hat_cook", "villager/tool_axe",
        };

        [Test]
        public void VillagerParts_ImportAsMeshes()
        {
            foreach (string part in Parts)
            {
                Mesh mesh = Resources.Load<Mesh>("Vox/" + part);
                Assert.IsNotNull(mesh, part);
                Assert.Greater(mesh.vertexCount, 0, part);
            }
        }

        [Test]
        public void Head_IsThirteenModelVoxelsWide_WithItsPivotAtTheNeck()
        {
            // The hearthling's face: 13 voxels wide, 11 tall.
            Mesh head = Resources.Load<Mesh>("Vox/villager/head");
            Bounds b = head.bounds;
            Assert.AreEqual(1.3f + 0.2f, b.size.x, 0.05f, "13 voxels plus an ear on each side");
            Assert.AreEqual(-0.05f, b.min.y, 0.01f, "the pivot is the bottom voxel's centre: the neck");
            Assert.AreEqual(1.1f, b.size.y, 0.01f);
        }

        [Test]
        public void Mesher_ShadesEnclosedCorners_AndFillsThePivot()
        {
            // A 3x1x1 bar with the pivot painted in its middle voxel.
            byte[] vox = TinyVox(new[] { (0, 0, 0, 20), (1, 0, 0, VoxMesher.PivotIndex), (2, 0, 0, 20), (1, 0, 1, 20), (1, 1, 0, 20) });
            VoxMesher.Voxels voxels = VoxMesher.Read(vox);
            Assert.AreEqual(5, voxels.Cells.Count, "the pivot voxel is filled with its neighbours' colour");
            Mesh mesh = VoxMesher.Build(voxels, "test");
            bool shaded = false;
            foreach (Vector2 uv in mesh.uv) shaded |= uv.y < 0.75f;
            Assert.IsTrue(shaded, "corners next to other voxels get darker shading rows");
        }

        static byte[] TinyVox((int x, int y, int z, int i)[] voxels)
        {
            using var body = new MemoryStream();
            using var w = new BinaryWriter(body);
            void Chunk(string id, byte[] content)
            {
                w.Write(System.Text.Encoding.ASCII.GetBytes(id));
                w.Write(content.Length);
                w.Write(0);
                w.Write(content);
            }
            var size = new MemoryStream();
            using (var sw = new BinaryWriter(size)) { sw.Write(3); sw.Write(2); sw.Write(2); }
            Chunk("SIZE", size.ToArray());
            var xyzi = new MemoryStream();
            using (var xw = new BinaryWriter(xyzi))
            {
                xw.Write(voxels.Length);
                foreach (var (x, y, z, i) in voxels) { xw.Write((byte)x); xw.Write((byte)y); xw.Write((byte)z); xw.Write((byte)i); }
            }
            Chunk("XYZI", xyzi.ToArray());
            byte[] children = body.ToArray();
            using var file = new MemoryStream();
            using var fw = new BinaryWriter(file);
            fw.Write(System.Text.Encoding.ASCII.GetBytes("VOX "));
            fw.Write(150);
            fw.Write(System.Text.Encoding.ASCII.GetBytes("MAIN"));
            fw.Write(0);
            fw.Write(children.Length);
            fw.Write(children);
            return file.ToArray();
        }
    }
}
