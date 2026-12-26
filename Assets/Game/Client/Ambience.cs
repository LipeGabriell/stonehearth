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
    /// Small touches that make the village feel lived in: the village's fire, drawn by its level
    /// (EXTRA-10), whose light flickers and matters at night, fireflies drifting around the view after dusk, and smoke
    /// curling from the roofs of finished houses.
    /// </summary>
    public class Ambience : MonoBehaviour
    {
        public DayNight DayNight;
        public Camera Camera;

        Light _fireLight;
        /// <summary>Little warm lights for the lamps nearest the view, at night.</summary>
        readonly List<Light> _lampLights = new List<Light>();
        const int MaxLampLights = 8;
        readonly List<Vector3> _chimneys = new List<Vector3>();
        float _nextChimneyScan;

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
        }

        static float Night(float hour)
        {
            // 0 by day, 1 deep in the night, easing through dusk and dawn.
            if (hour >= 19f) return Mathf.Clamp01((hour - 19f) / 2f);
            if (hour < 5f) return 1f;
            if (hour < 7f) return 1f - (hour - 5f) / 2f;
            return 0f;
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

            DrawCampfire(em, (Vector3)(float3)Hearth.Village.VillageSpots.Campfire(em), night, t);
            LightLamps(em, night, t);
            if (night > 0.05f) DrawFireflies(night, t);
            DrawSmoke(em, t);
            CubeFx.Flush();
        }

        /// <summary>O modelo de cada nível da fogueira (o primeiro é o de sempre).</summary>
        public static string FireModel(int level) => level switch
        {
            FireRules.Stone => "furniture/fire_stone",
            FireRules.Square => "furniture/fire_square",
            >= FireRules.Capital => "furniture/fire_capital",
            _ => "props/campfire",
        };

        /// <summary>De onde sobe o fogo em cada nível (altura acima do chão) e o tamanho dele.</summary>
        static (float Height, float Size) Flame(int level) => level switch
        {
            FireRules.Stone => (0.45f, 1.35f),
            FireRules.Square => (0.6f, 1.55f),
            >= FireRules.Capital => (1.5f, 1.55f),
            _ => (0.12f, 1.2f),
        };

        void DrawCampfire(EntityManager em, Vector3 foot, float night, float t)
        {
            VillageFire state = VillageFires.Of(em);
            var (height, size) = Flame(state.Level);
            _fireLight.range = FireRules.GlowRange(state.Level);
            float flicker = 0.85f + 0.15f * Mathf.Sin(t * 11f) * Mathf.Sin(t * 7.3f + 1f);
            if (VoxArt.Ready)
            {
                // Stones and logs, and a fire of glowing cubes with embers rising off it.
                Matrix4x4 at = Matrix4x4.Translate(foot + new Vector3(0, 0.05f, 0));
                Highlight.Capturing = ToolController.HoverPart != Entity.Null && ToolController.HoverPart == VillageFires.Part(em);
                VoxArt.Draw(FireModel(state.Level), at);
                Highlight.Capturing = false;
                // A obra pedida: o nível seguinte aparece transparente por cima, como toda peça a montar.
                if (state.Building) VoxArt.DrawGhost(VoxArt.Mesh(FireModel(state.Level + 1)), at);
                CubeFx.Fire(foot + new Vector3(0, height, 0), size, t, 17);
                _fireLight.transform.position = foot + new Vector3(0, height + 1.1f, 0);
                _fireLight.enabled = night > 0.02f;
                _fireLight.intensity = Mathf.Lerp(0f, 4.5f, night) * flicker;
                return;
            }
            // A ring of stones, two crossed logs and a fire of glowing cubes.
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(Mathf.Cos(a) * 0.75f, 0.12f, Mathf.Sin(a) * 0.75f), Quaternion.Euler(0, i * 23f, 0), new Vector3(0.32f, 0.24f, 0.28f)), Cozy.Hex(0x9A9AA2));
            }
            Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(0, 0.15f, 0), Quaternion.Euler(0, 35f, 0), new Vector3(1.0f, 0.18f, 0.2f)), Cozy.WoodDark);
            Cubes.Draw(Matrix4x4.TRS(foot + new Vector3(0, 0.15f, 0), Quaternion.Euler(0, -35f, 0), new Vector3(1.0f, 0.18f, 0.2f)), Cozy.WoodDark);
            CubeFx.Fire(foot + new Vector3(0, 0.12f, 0), 1.2f, t, 17);
            _fireLight.transform.position = foot + new Vector3(0, 1.2f, 0);
            _fireLight.enabled = night > 0.02f;
            _fireLight.intensity = Mathf.Lerp(0f, 4.5f, night) * flicker;
        }

        /// <summary>A luz de cada peça que ilumina o trabalho (<see cref="Lighting.Gives"/>): a altura dela, o alcance
        /// na tela e a cor. O cristal alcança mais e é azulado.</summary>
        public static bool LampLook(Hearth.Voxels.Mechanics.PartKind kind, out float height, out float range, out Color colour)
        {
            (height, range, colour) = kind switch
            {
                Hearth.Voxels.Mechanics.PartKind.Lamp => (0.75f, 7f, Cozy.Hex(0xFFC27A)),
                Hearth.Voxels.Mechanics.PartKind.LampPost => (1.6f, 7f, Cozy.Hex(0xFFC27A)),
                Hearth.Voxels.Mechanics.PartKind.CrystalLamp => (1.6f, CaveRules.CrystalLampRadius, Cozy.Hex(0xA6E4F2)),
                _ => (0f, 0f, Color.black),
            };
            return range > 0f;
        }

        /// <summary>The built lamps nearest the camera's focus glow at night (in a cave, always), each
        /// flickering a little on its own.</summary>
        void LightLamps(EntityManager em, float night, float t)
        {
            int used = 0;
            {
                Vector3 focus = Camera != null && Camera.TryGetComponent(out CameraRig rig) ? rig.Focus : Vector3.zero;
                using var q = em.CreateEntityQuery(typeof(Hearth.Voxels.Mechanics.MechanicalPart));
                using var parts = q.ToEntityArray(Allocator.Temp);
                // Lamp posts keep the village's hours: lit from nine at night to six.
                bool postsLit = false;
                using (var tq = em.CreateEntityQuery(typeof(WorldTime)))
                    if (!tq.IsEmpty) postsLit = tq.GetSingleton<WorldTime>().IsNight;
                var lamps = new List<(float d, Vector3 at, int seed, float strength, float range, Color colour)>();
                DeepLight caves = DeepLight.For(em);
                Hearth.Voxels.VoxelReader reader = Hearth.Voxels.VoxelReader.Create(em);
                using var kinds = q.ToComponentDataArray<Hearth.Voxels.Mechanics.MechanicalPart>(Allocator.Temp);
                for (int k = 0; k < parts.Length; k++)
                {
                    Entity e = parts[k];
                    Hearth.Voxels.Mechanics.MechanicalPart p = kinds[k];
                    if (!LampLook(p.Kind, out float height, out float range, out Color colour)) continue;
                    if (!Hearth.Voxels.Mechanics.MechanicsSystem.IsBuilt(em, e)) continue;
                    if (p.Anchor.y > ViewSlice.Level) continue;
                    // Na caverna é sempre escuro: a luz fica acesa de dia também.
                    float strength = caves.InCave(em, ref reader, p.Anchor) ? 1f
                        : p.Kind == Hearth.Voxels.Mechanics.PartKind.LampPost && !postsLit ? 0f : night;
                    if (strength <= 0.02f) continue;
                    var at = new Vector3(p.Anchor.x + 0.5f, p.Anchor.y + height, p.Anchor.z + 0.5f);
                    lamps.Add(((at - focus).sqrMagnitude, at, e.Index, strength, range, colour));
                }
                lamps.Sort((a, b) => a.d.CompareTo(b.d));
                for (int i = 0; i < lamps.Count && used < MaxLampLights; i++, used++)
                {
                    if (_lampLights.Count <= used)
                    {
                        var go = new GameObject("Lamp light") { hideFlags = HideFlags.DontSave };
                        go.transform.SetParent(transform, false);
                        Light l = go.AddComponent<Light>();
                        l.type = LightType.Point;
                        l.shadows = LightShadows.None;
                        _lampLights.Add(l);
                    }
                    Light light = _lampLights[used];
                    float s = lamps[i].seed * 1.7f;
                    float flicker = 0.9f + 0.1f * Mathf.Sin(t * 9f + s) * Mathf.Sin(t * 5.3f + s * 0.5f);
                    light.transform.position = lamps[i].at;
                    light.range = lamps[i].range;
                    light.color = lamps[i].colour;
                    light.intensity = Mathf.Lerp(0f, 1.6f, lamps[i].strength) * flicker;
                    light.enabled = true;
                }
            }
            for (int i = used; i < _lampLights.Count; i++) _lampLights[i].enabled = false;
        }

        static readonly Color Firefly = new Color(0.93f * 3.2f, 0.96f * 3.2f, 0.6f * 3.2f);
        static readonly Color FireflyDim = new Color(0.75f * 1.8f, 0.85f * 1.8f, 0.4f * 1.8f);

        void DrawFireflies(float night, float t)
        {
            if (Camera == null) return;
            Vector3 centre = Camera.transform.position + Camera.transform.forward * 35f;
            int count = (int)(40 * GameSettings.ParticleShare); // particles (the player's setting)
            for (int i = 0; i < count; i++)
            {
                // Each firefly drifts on its own slow loop around a fixed spot; it blinks.
                float seed = i * 12.9898f;
                var home = new Vector3(Mathf.Sin(seed) * 18f, 0f, Mathf.Cos(seed * 1.7f) * 18f);
                Vector3 p = new Vector3(Mathf.Round(centre.x / 4f) * 4f, centre.y, Mathf.Round(centre.z / 4f) * 4f) + home
                            + new Vector3(Mathf.Sin(t * 0.4f + seed) * 1.5f, 1.2f + Mathf.Sin(t * 0.7f + seed * 2f) * 0.8f, Mathf.Cos(t * 0.3f + seed) * 1.5f);
                float blink = Mathf.Clamp01(Mathf.Sin(t * 1.3f + seed * 3f) * 1.5f + 0.4f) * night;
                if (blink < 0.05f) continue;
                if (blink < 0.35f) continue; // a firefly is lit or dark, nothing in between
                CubeFx.Add(p, blink > 0.75f ? 0.1f : 0.07f, blink > 0.75f ? Firefly : FireflyDim, true);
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
                CubeFx.Smoke(chimney + new Vector3(0, 0.7f, 0), t, (int)(chimney.x * 31f + chimney.z * 17f));
            }
        }
    }
}
