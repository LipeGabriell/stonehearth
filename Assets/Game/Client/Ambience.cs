using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Small touches that make the village feel lived in: a campfire by the banner whose light
    /// flickers and matters at night, fireflies drifting around the view after dusk, and smoke
    /// curling from the roofs of finished houses.
    /// </summary>
    public class Ambience : MonoBehaviour
    {
        public DayNight DayNight;
        public Camera Camera;

        Light _fireLight;
        Material _glow;
        readonly List<Vector3> _chimneys = new List<Vector3>();
        float _nextChimneyScan;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock _props;
        Mesh _cube;

        void Start()
        {
            var go = new GameObject("Campfire light");
            go.transform.SetParent(transform, false);
            _fireLight = go.AddComponent<Light>();
            _fireLight.type = LightType.Point;
            _fireLight.range = 22f;
            _fireLight.color = Cozy.Hex(0xFFB066);
            _fireLight.shadows = LightShadows.None;
            _fireLight.enabled = false;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                _glow = new Material(unlit) { name = "Glow (runtime)", hideFlags = HideFlags.DontSave };
                _glow.enableInstancing = true;
            }
            _props = new MaterialPropertyBlock();
            var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _cube = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
        }

        void OnDestroy()
        {
            if (_glow != null) Destroy(_glow);
        }

        static float Night(float hour)
        {
            // 0 by day, 1 deep in the night, easing through dusk and dawn.
            if (hour >= 19f) return Mathf.Clamp01((hour - 19f) / 2f);
            if (hour < 5f) return 1f;
            if (hour < 7f) return 1f - (hour - 5f) / 2f;
            return 0f;
        }

        void Glow(Matrix4x4 m, Color c)
        {
            if (Hearth.Voxels.ViewSlice.HidesThingAt(m.m13)) return;
            if (_glow == null)
            {
                Cubes.Draw(m, c, false);
                return;
            }
            _props.SetColor(BaseColor, c);
            Graphics.RenderMesh(new RenderParams(_glow) { matProps = _props, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off }, _cube, 0, m);
        }

        void LateUpdate()
        {
            if (!GameBootstrap.Playing || !Cubes.Ready) return;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            EntityManager em = world.EntityManager;
            using var bannerQuery = em.CreateEntityQuery(typeof(ColonyBanner));
            if (bannerQuery.IsEmpty) return;
            int3 banner = bannerQuery.GetSingleton<ColonyBanner>().Cell;
            float hour = DayNight != null ? DayNight.Hour : 12f;
            float night = Night(hour);
            float t = Time.time;

            DrawCampfire(new Vector3(banner.x - 2.5f, banner.y, banner.z + 3.5f), night, t);
            if (night > 0.05f) DrawFireflies(night, t);
            DrawSmoke(em, t);
        }

        void DrawCampfire(Vector3 foot, float night, float t)
        {
            float flicker = 0.85f + 0.15f * Mathf.Sin(t * 11f) * Mathf.Sin(t * 7.3f + 1f);
            if (VoxArt.Ready)
            {
                // Stones, logs and embers, and two flames that flicker and turn.
                VoxArt.Draw("props/campfire", Matrix4x4.Translate(foot + new Vector3(0, 0.05f, 0)));
                VoxArt.Draw("props/flame_big", Matrix4x4.TRS(foot + new Vector3(0, 0.2f, 0), Quaternion.Euler(0, Mathf.Sin(t * 3f) * 25f, Mathf.Sin(t * 5.1f) * 4f), new Vector3(1f, flicker * 1.15f, 1f)), null, false);
                VoxArt.Draw("props/flame_small", Matrix4x4.TRS(foot + new Vector3(0.12f, 0.55f + Mathf.Sin(t * 6f) * 0.05f, -0.05f), Quaternion.Euler(0, -t * 70f, 0), new Vector3(1f, 0.9f + 0.3f * Mathf.Sin(t * 9f), 1f)), null, false);
                for (int s = 0; s < 3; s++)
                {
                    float life = Mathf.Repeat(t * 0.7f + s / 3f, 1f);
                    Glow(Matrix4x4.TRS(foot + new Vector3(Mathf.Sin(t * 3f + s) * 0.2f, 0.9f + life * 1.6f, Mathf.Cos(t * 2f + s) * 0.2f), Quaternion.identity, Vector3.one * 0.07f * (1f - life)), Cozy.Hex(0xFFC060));
                }
                _fireLight.transform.position = foot + new Vector3(0, 1.2f, 0);
                _fireLight.enabled = night > 0.02f;
                _fireLight.intensity = Mathf.Lerp(0f, 4.5f, night) * flicker;
                return;
            }
            // A ring of stones, two crossed logs and a flame of stacked glowing cubes.
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(Mathf.Cos(a) * 0.75f, 0.12f, Mathf.Sin(a) * 0.75f), Quaternion.Euler(0, i * 23f, 0), new Vector3(0.32f, 0.24f, 0.28f)), Cozy.Hex(0x9A9AA2));
            }
            Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(0, 0.15f, 0), Quaternion.Euler(0, 35f, 0), new Vector3(1.0f, 0.18f, 0.2f)), Cozy.WoodDark);
            Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(0, 0.15f, 0), Quaternion.Euler(0, -35f, 0), new Vector3(1.0f, 0.18f, 0.2f)), Cozy.WoodDark);
            Glow(Matrix4x4.TRS(foot + new Vector3(0, 0.42f, 0), Quaternion.Euler(0, t * 60f, 0), new Vector3(0.45f, 0.5f * flicker, 0.45f)), Cozy.Hex(0xF29A4A));
            Glow(Matrix4x4.TRS(foot + new Vector3(0, 0.78f, 0), Quaternion.Euler(0, -t * 80f, 0), new Vector3(0.28f, 0.38f * flicker, 0.28f)), Cozy.Hex(0xFFD27A));
            for (int s = 0; s < 3; s++)
            {
                float life = Mathf.Repeat(t * 0.7f + s / 3f, 1f);
                Glow(Matrix4x4.TRS(foot + new Vector3(Mathf.Sin(t * 3f + s) * 0.2f, 0.9f + life * 1.6f, Mathf.Cos(t * 2f + s) * 0.2f), Quaternion.identity, Vector3.one * 0.07f * (1f - life)), Cozy.Hex(0xFFC060));
            }

            _fireLight.transform.position = foot + new Vector3(0, 1.2f, 0);
            _fireLight.enabled = night > 0.02f;
            _fireLight.intensity = Mathf.Lerp(0f, 4.5f, night) * flicker;
        }

        void DrawFireflies(float night, float t)
        {
            if (Camera == null) return;
            Vector3 centre = Camera.transform.position + Camera.transform.forward * 35f;
            for (int i = 0; i < 40; i++)
            {
                // Each firefly drifts on its own slow loop around a fixed spot; it blinks.
                float seed = i * 12.9898f;
                var home = new Vector3(Mathf.Sin(seed) * 18f, 0f, Mathf.Cos(seed * 1.7f) * 18f);
                Vector3 p = new Vector3(Mathf.Round(centre.x / 4f) * 4f, centre.y, Mathf.Round(centre.z / 4f) * 4f) + home
                            + new Vector3(Mathf.Sin(t * 0.4f + seed) * 1.5f, 1.2f + Mathf.Sin(t * 0.7f + seed * 2f) * 0.8f, Mathf.Cos(t * 0.3f + seed) * 1.5f);
                float blink = Mathf.Clamp01(Mathf.Sin(t * 1.3f + seed * 3f) * 1.5f + 0.4f) * night;
                if (blink < 0.05f) continue;
                Glow(Matrix4x4.TRS(p, Quaternion.identity, Vector3.one * 0.12f), Color.Lerp(Cozy.Hex(0x3C4A2A), Cozy.Hex(0xEFF59A), blink));
            }
        }

        void DrawSmoke(EntityManager em, float t)
        {
            if (Time.unscaledTime >= _nextChimneyScan)
            {
                _nextChimneyScan = Time.unscaledTime + 4f;
                _chimneys.Clear();
                using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
                using var sites = q.ToEntityArray(Allocator.Temp);
                foreach (Entity site in sites)
                {
                    ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                    if (s.Status != SiteStatus.Complete || s.Mining) continue;
                    // The highest roof voxel, toward one end of the ridge: the chimney.
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site, true);
                    int3 top = new int3(int.MinValue);
                    foreach (BuildTask task in tasks)
                        if (task.Block == BlockIds.RoofTiles && (task.Voxel.y > top.y || (task.Voxel.y == top.y && task.Voxel.x + task.Voxel.z > top.x + top.z)))
                            top = task.Voxel;
                    if (top.y != int.MinValue) _chimneys.Add(new Vector3(top.x + 0.5f, top.y + 1f, top.z + 0.5f));
                }
            }
            foreach (Vector3 chimney in _chimneys)
            {
                Cubes.Draw(Matrix4x4.TRS(chimney + new Vector3(0, 0.3f, 0), Quaternion.identity, new Vector3(0.6f, 0.8f, 0.6f)), Cozy.Hex(0x8C6A56));
                for (int s = 0; s < 5; s++)
                {
                    float life = Mathf.Repeat(t * 0.25f + s / 5f, 1f);
                    float size = Mathf.Lerp(0.25f, 0.8f, life) * (1f - life * 0.6f);
                    Vector3 p = chimney + new Vector3(Mathf.Sin(t * 0.8f + s) * 0.3f + life * 1.2f, 0.9f + life * 3.5f, Mathf.Cos(t * 0.6f + s) * 0.3f);
                    Cubes.Draw(Matrix4x4.TRS(p, Quaternion.Euler(life * 90f, life * 60f, 0), Vector3.one * size), Color.Lerp(Cozy.Hex(0xD9D2C6), Cozy.Hex(0xF4EFE6), life), false);
                }
            }
        }
    }
}
