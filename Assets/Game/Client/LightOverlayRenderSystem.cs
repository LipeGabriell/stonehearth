using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Luz A (escolhida em 20/12): com a vista cortada num nível e a luz ligada, o chão das cavernas
    /// perto do foco da câmera pintado em claro (luz fixa), penumbra (só vela) e escuro.
    /// A conta é refeita duas vezes por segundo.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class LightOverlayRenderSystem : SystemBase
    {
        public static bool On;
        const int Reach = 28;
        static readonly Color Bright = new Color(0.94f, 0.76f, 0.31f, 0.5f), Dim = new Color(0.94f, 0.76f, 0.31f, 0.2f), Dark = new Color(0.086f, 0.07f, 0.1f, 0.85f);
        readonly List<Matrix4x4> _bright = new List<Matrix4x4>(), _dim = new List<Matrix4x4>(), _dark = new List<Matrix4x4>();
        float _next;

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            if (!On || !ViewSlice.Active || !Cubes.Ready || Camera.main == null) return;
            if (UnityEngine.Time.unscaledTime >= _next)
            {
                _next = UnityEngine.Time.unscaledTime + 0.5f;
                Refresh();
            }
            Cubes.DrawFlatMany(_bright, Bright);
            Cubes.DrawFlatMany(_dim, Dim);
            Cubes.DrawFlatMany(_dark, Dark);
        }

        void Refresh()
        {
            _bright.Clear();
            _dim.Clear();
            _dark.Clear();
            CameraRig rig = Camera.main.GetComponent<CameraRig>();
            Vector3 focus = rig != null ? rig.Focus : Camera.main.transform.position;
            DeepLight light = DeepLight.For(EntityManager);
            var w = VoxelReader.Create(EntityManager);
            int top = ViewSlice.Level;
            for (int dz = -Reach; dz <= Reach; dz++)
            for (int dx = -Reach; dx <= Reach; dx++)
            {
                int x = (int)math.floor(focus.x) + dx, z = (int)math.floor(focus.z) + dz;
                // O chão mais alto sob o corte: ar onde se fica de pé, sólido embaixo.
                for (int y = top; y > top - 8; y--)
                {
                    var feet = new int3(x, y, z);
                    if (w.IsSolid(feet) || !w.IsSolid(feet - new int3(0, 1, 0))) continue;
                    if (!light.InCave(EntityManager, ref w, feet)) break;
                    var tile = Matrix4x4.TRS(new Vector3(x + 0.5f, y + 0.03f, z + 0.5f), Quaternion.identity, new Vector3(1f, 0.04f, 1f));
                    if (light.IsLit(EntityManager, ref w, feet)) (light.CandleLit(ref w, feet) && !Fixed(light, feet) ? _dim : _bright).Add(tile);
                    else _dark.Add(tile);
                    break;
                }
            }
        }

        static bool Fixed(DeepLight light, int3 feet) => light.NearestFixed(VillagerBody.Centre(feet), out _);
    }
}
