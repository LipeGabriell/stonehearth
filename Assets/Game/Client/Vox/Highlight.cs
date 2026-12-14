using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// The white outline round what the mouse is over (a villager, an animal, a tree, a piece of
    /// furniture or a workshop, a thing lying on the ground), as in Stonehearth: round the drawn
    /// model itself, not a box. Whoever draws the hovered thing sets Capturing while drawing it
    /// (VoxArt.Draw then keeps each part), or adds its parts here; before the frame renders, the
    /// parts mark their silhouette in the stencil (OutlineMask) and are drawn again a little
    /// bigger in white only outside it (OutlineShell).
    /// </summary>
    public static class Highlight
    {
        static Material s_mask, s_shell;
        static MaterialPropertyBlock s_props;
        static readonly List<(Mesh mesh, Matrix4x4 matrix)> s_parts = new List<(Mesh, Matrix4x4)>();
        static readonly int Center = Shader.PropertyToID("_Center");

        /// <summary>While true, every model VoxArt draws belongs to the hovered thing.</summary>
        public static bool Capturing;

        /// <summary>The hovered tree's trunk corner (the flora draws its outline), or none.</summary>
        public static int3? Tree;

        /// <summary>The hovered berry bush or mushroom clump (the flora draws its outline), or none.</summary>
        public static int3? Bush;

        public static void Init()
        {
            if (s_mask != null) return;
            Shader mask = Resources.Load<Shader>("Highlight/OutlineMask"), shell = Resources.Load<Shader>("Highlight/OutlineShell");
            if (mask == null || shell == null)
            {
                Debug.LogWarning("Highlight: the outline shaders (Resources/Highlight) are missing.");
                return;
            }
            s_mask = new Material(mask) { name = "Outline mask (runtime)", hideFlags = HideFlags.DontSave };
            s_shell = new Material(shell) { name = "Outline shell (runtime)", hideFlags = HideFlags.DontSave };
            s_mask.renderQueue = 3050;
            s_shell.renderQueue = 3051;
            s_props = new MaterialPropertyBlock();
            RenderPipelineManager.beginContextRendering += (context, cameras) => Flush();
        }

        static int s_frame = -1;

        public static void Add(Mesh mesh, Matrix4x4 matrix)
        {
            if (mesh == null || s_mask == null) return;
            // A frame nothing rendered: its parts are gone, not drawn with the next one's.
            if (s_frame != Time.frameCount) { s_parts.Clear(); s_frame = Time.frameCount; }
            s_parts.Add((mesh, matrix));
        }

        static void Flush()
        {
            if (s_parts.Count == 0) return;
            var mask = new RenderParams(s_mask) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            foreach (var (mesh, matrix) in s_parts) Graphics.RenderMesh(mask, mesh, 0, matrix);
            var shell = new RenderParams(s_shell) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, matProps = s_props };
            foreach (var (mesh, matrix) in s_parts)
            {
                s_props.SetVector(Center, matrix.MultiplyPoint3x4(mesh.bounds.center));
                Graphics.RenderMesh(shell, mesh, 0, matrix);
            }
            s_parts.Clear();
        }
    }
}
