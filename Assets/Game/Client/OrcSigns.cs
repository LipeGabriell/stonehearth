using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// The orc camp and its signs: the camp's structures with their models (totem, fire, tents,
    /// depot by its filling, cage shut while someone is in it), the fire of glowing cubes over the
    /// pit at night (the model has no flame: decided 19/12), the ruins of a destroyed camp (H1-3:
    /// the totem lies fallen); the smoke over the camp's fire, drawn wherever the ground is loaded
    /// whoever looks (taller with plenty of supply); and the tracks they leave, drawn only within a
    /// villager's sight (H1-2).
    /// </summary>
    public static class OrcSigns
    {
        static readonly Color SmokeColor = new Color(0.62f, 0.62f, 0.64f);
        static readonly Color TrackColor = new Color(0.24f, 0.19f, 0.15f);
        /// <summary>Puffs in the column: scant supply, enough, plenty.</summary>
        const int ScantPuffs = 4, JustPuffs = 6, PlentyPuffs = 9;

        const string Totem = "frontier/orc_totem", Fire = "frontier/orc_fire", Tent = "frontier/orc_tent",
            CageShut = "frontier/orc_cage", CageOpen = "frontier/orc_cage_open";
        static readonly string[] Depot = { "frontier/orc_store_0", "frontier/orc_store_1", "frontier/orc_store_2" };

        public static void Draw(EntityManager em, float time)
        {
            DrawCamp(em, time);
            DrawRuins(em, time);
            DrawSmoke(em, time);
            DrawTracks(em);
        }

        /// <summary>Where a model stands on its cell, turned by quarter turns (squares only).</summary>
        static Matrix4x4 On(int3 cell, int quarter) =>
            Matrix4x4.TRS(new Vector3(cell.x + 0.5f, cell.y + VoxMesher.VoxelSize * 0.5f, cell.z + 0.5f), Quaternion.Euler(0f, quarter * 90f, 0f), Vector3.one);

        static int Facing(int3 from, float2 towards) => OrcCamps.Facing(from, towards);

        static void DrawCamp(EntityManager em, float time)
        {
            if (!VoxArt.Ready) return;
            using var q = em.CreateEntityQuery(typeof(CampStructure));
            if (q.IsEmpty) return;
            using var all = q.ToComponentDataArray<CampStructure>(Allocator.Temp);
            ClanArt.Refresh(em);
            var totems = new System.Collections.Generic.Dictionary<int, int3>();
            foreach (CampStructure s in all) if (s.Kind == CampStructureKind.Totem) totems[s.CampId] = s.Cell;
            float2 village = float2.zero;
            using (var banners = em.CreateEntityQuery(typeof(ColonyBanner)))
                if (!banners.IsEmpty) village = banners.GetSingleton<ColonyBanner>().Cell.xz;
            bool night = false;
            using (var clocks = em.CreateEntityQuery(typeof(WorldTime)))
                if (!clocks.IsEmpty) night = clocks.GetSingleton<WorldTime>().IsNight;
            foreach (CampStructure s in all)
            {
                if (ViewSlice.HidesThingAt(s.Cell.y)) continue;
                int seed = s.Cell.x * 31 + s.Cell.z * 17 + s.Cell.y;
                float2 middle = totems.TryGetValue(s.CampId, out int3 totem) ? (float2)totem.xz : (float2)s.Cell.xz;
                ClanId clan = ClanArt.Of(s.CampId);
                switch (s.Kind)
                {
                    case CampStructureKind.Totem:
                        VoxArt.Draw(Totem, On(s.Cell, Facing(s.Cell, village)), ClanArt.Totem(clan));
                        break;
                    case CampStructureKind.Fire:
                        VoxArt.Draw(Fire, On(s.Cell, 0));
                        // The fire itself is cubes, lit only at night (the orcs sit round it then).
                        if (!night) break;
                        CubeFx.Fire(new Vector3(s.Cell.x + 0.5f, s.Cell.y + 0.15f, s.Cell.z + 0.5f), 0.9f, time, seed, 22, 12);
                        FireLights.Add(seed, new Vector3(s.Cell.x + 0.5f, s.Cell.y + 1.2f, s.Cell.z + 0.5f), FireLights.Hearth, 1.8f * FireLights.Flicker(seed, time), 9f);
                        break;
                    case CampStructureKind.Tent:
                        VoxArt.Draw(Tent, On(s.Cell, Facing(s.Cell, middle)), ClanArt.Tent(clan));
                        break;
                    case CampStructureKind.Depot:
                        VoxArt.Draw(Depot[math.clamp(s.Burnt ? 0 : s.Level, 0, 2)], On(s.Cell, Facing(s.Cell, middle)));
                        // PROVISIONAL (no burnt depot model yet): the empty one, smoking.
                        if (s.Burnt) CubeFx.Smoke(new Vector3(s.Cell.x + 0.5f, s.Cell.y + 1.2f, s.Cell.z + 0.5f), time, seed, 0.6f, 5);
                        break;
                    case CampStructureKind.Cage:
                        VoxArt.Draw(Defense.Captives(em, s.CampId).Count > 0 ? CageShut : CageOpen, On(s.Cell, Facing(s.Cell, middle)));
                        break;
                }
            }
            CubeFx.Flush();
        }

        /// <summary>What is left of a destroyed camp: the same models where they stood, the cage open,
        /// the depot empty, and the totem lying on its side the way it fell.</summary>
        static void DrawRuins(EntityManager em, float time)
        {
            if (!VoxArt.Ready) return;
            using var q = em.CreateEntityQuery(typeof(CampRuin));
            if (q.IsEmpty) return;
            using var all = q.ToComponentDataArray<CampRuin>(Allocator.Temp);
            foreach (CampRuin r in all)
            {
                if (ViewSlice.HidesThingAt(r.Cell.y)) continue;
                switch (r.Kind)
                {
                    case CampStructureKind.Totem:
                        // PROVISIONAL (no fallen totem model): the totem laid on its back, along where it faced.
                        VoxArt.Draw(Totem, On(r.Cell, r.Facing) * Matrix4x4.Translate(new Vector3(0f, 0.4f, 0f)) * Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)));
                        break;
                    case CampStructureKind.Fire: VoxArt.Draw(Fire, On(r.Cell, 0)); break;
                    case CampStructureKind.Tent: VoxArt.Draw(Tent, On(r.Cell, r.Facing)); break;
                    case CampStructureKind.Depot: VoxArt.Draw(Depot[0], On(r.Cell, r.Facing)); break;
                    case CampStructureKind.Cage: VoxArt.Draw(CageOpen, On(r.Cell, r.Facing)); break;
                }
            }
        }

        static void DrawSmoke(EntityManager em, float time)
        {
            foreach (Entity e in OrcCamps.All(em)) DrawSmoke(em, em.GetComponentData<OrcCamp>(e), time);
        }

        static void DrawSmoke(EntityManager em, in OrcCamp camp, float time)
        {
            // Longe e em números (EXTRA-11), não há fogueira acesa para ver.
            if (!camp.Built || !OrcCamps.Structure(em, CampStructureKind.Fire, out CampStructure fire, camp.CampId)) return;
            int puffs = camp.Supply < CampRules.Scant ? ScantPuffs : camp.Supply >= CampRules.Plenty ? PlentyPuffs : JustPuffs;
            float rise = time * 0.5f % 1f;
            float k = Within(new Vector3(fire.Cell.x + 0.5f, fire.Cell.y, fire.Cell.z + 0.5f), out Vector3 eye);
            for (int i = 0; i < puffs; i++)
            {
                float h = i + rise;
                float size = math.lerp(0.7f, 0.35f, h / puffs);
                var at = new Vector3(fire.Cell.x + 0.5f + 0.35f * Mathf.Sin(h * 0.9f + fire.Cell.x), fire.Cell.y + 1.6f + h * 1.1f,
                    fire.Cell.z + 0.5f + 0.35f * Mathf.Cos(h * 0.7f + fire.Cell.z));
                at = eye + (at - eye) * k;
                Cubes.Draw(Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * (size * k)), SmokeColor, shadows: false);
            }
        }

        /// <summary>O acampamento fica além do que a câmera desenha (170 blocos da vila): a fumaça é trazida
        /// para antes da névoa da borda, na mesma linha de visão e no tamanho que teria lá, como a coluna do
        /// vulcão (WorldEventRenderSystem). 1: está à vista, nada muda.</summary>
        static float Within(Vector3 at, out Vector3 eye)
        {
            Camera cam = Camera.main;
            eye = cam != null ? cam.transform.position : at;
            if (cam == null) return 1f;
            float reach = FogRules.DrawnRadius(GameSettings.ViewRadius) * FogRules.ClearShare * 0.92f;
            Vector3 focus = cam.TryGetComponent(out CameraRig rig) ? rig.Focus : eye;
            var from = new Vector2(eye.x, eye.z);
            float k = 1f;
            while (k > 0.06f && Vector2.Distance(Vector2.Lerp(from, new Vector2(at.x, at.z), k), new Vector2(focus.x, focus.z)) > reach) k -= 0.02f;
            return k;
        }

        static void DrawTracks(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(TrackLog), typeof(Track));
            if (q.IsEmpty) return;
            DynamicBuffer<Track> tracks = em.GetBuffer<Track>(q.GetSingletonEntity(), true);
            foreach (Track t in tracks)
            {
                var foot = new Vector3(t.Cell.x + 0.5f, t.Cell.y + 0.03f, t.Cell.z + 0.5f);
                if (!Sight.Sees(em, foot)) continue;
                // Two or three dark, shallow marks.
                int n = 2 + (t.Cell.x + t.Cell.z & 1);
                for (int i = 0; i < n; i++)
                {
                    var off = new Vector3((i - (n - 1) * 0.5f) * 0.32f, 0f, (i & 1) * 0.28f - 0.14f);
                    Cubes.DrawFlat(Matrix4x4.TRS(foot + off, Quaternion.identity, new Vector3(0.22f, 0.05f, 0.34f)), TrackColor);
                }
            }
        }
    }
}
