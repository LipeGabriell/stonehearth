using System;
using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Hearth.Voxels.EditorTools
{
    /// <summary>
    /// Exports a top-down relief map of a seed's terrain plus its statistics.
    /// Menu: Hearth > Terrain > Export Relief Map. Command line:
    /// Unity -batchmode -quit -projectPath ... -executeMethod Hearth.Voxels.EditorTools.TerrainPreviewMenu.ExportFromCommandLine
    ///   -reliefSeed 12345 -reliefSubchunks 100 -reliefOut C:/path/relief.png
    /// </summary>
    public static class TerrainPreviewMenu
    {
        const int DefaultSubchunks = 100;

        [MenuItem("Hearth/Terrain/Export Relief Map (100x100 subchunks)...")]
        static void ExportFromMenu()
        {
            string path = EditorUtility.SaveFilePanel("Export relief map", "", "relief-seed-12345.png", "png");
            if (string.IsNullOrEmpty(path))
                return;
            Export(12345, DefaultSubchunks, path);
            EditorUtility.RevealInFinder(path);
        }

        public static void ExportFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }

            ulong seed = ulong.Parse(Arg("-reliefSeed", "12345"));
            int subchunks = int.Parse(Arg("-reliefSubchunks", DefaultSubchunks.ToString()));
            string path = Arg("-reliefOut", Path.Combine(Application.temporaryCachePath, $"relief-seed-{seed}.png"));
            Export(seed, subchunks, path);
        }

        public static void Export(ulong seed, int subchunks, string path)
        {
            const int subchunkWidth = 16;
            var size = new int2(subchunks * subchunkWidth);

            Texture2D map = TerrainPreview.RenderReliefMap(seed, size, subchunkWidth);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllBytes(path, map.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(map);

            using NativeArray<int> heights = TerrainPreview.ComputeHeights(seed, int2.zero, size, Allocator.TempJob);
            TerrainPreview.Stats stats = TerrainPreview.Measure(heights, size);
            Debug.Log($"[TerrainPreview] seed {seed}, {subchunks}x{subchunks} subchunks ({size.x}x{size.y} voxels): {stats}. Saved {path}");
        }
    }
}
