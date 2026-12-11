using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Hearth.Client.Editor
{
    /// <summary>
    /// Imports MagicaVoxel .vox files as meshes for the voxel art (see VoxMesher). Save a model
    /// from MagicaVoxel and Unity rebuilds its mesh; the game loads it from Resources/Vox.
    /// </summary>
    [ScriptedImporter(1, "vox")]
    public class VoxImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            byte[] data = File.ReadAllBytes(ctx.assetPath);
            VoxMesher.Voxels voxels = VoxMesher.Read(data);
            Mesh mesh = VoxMesher.Build(voxels, Path.GetFileNameWithoutExtension(ctx.assetPath));
            mesh.UploadMeshData(false);
            ctx.AddObjectToAsset("mesh", mesh);
            ctx.SetMainObject(mesh);
        }
    }
}
