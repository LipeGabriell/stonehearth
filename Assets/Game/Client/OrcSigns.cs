using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Signs of the orcs (H1-2), in placeholder cubes until there is art: the smoke over the camp's
    /// fire, drawn wherever the ground is loaded whoever looks (taller with plenty of supply), and
    /// the tracks they leave, drawn only within a villager's sight.
    /// </summary>
    public static class OrcSigns
    {
        static readonly Color SmokeColor = new Color(0.62f, 0.62f, 0.64f);
        static readonly Color TrackColor = new Color(0.24f, 0.19f, 0.15f);
        /// <summary>Puffs in the column: scant supply, enough, plenty.</summary>
        const int ScantPuffs = 4, JustPuffs = 6, PlentyPuffs = 9;

        public static void Draw(EntityManager em, float time)
        {
            DrawSmoke(em, time);
            DrawTracks(em);
        }

        static void DrawSmoke(EntityManager em, float time)
        {
            using var q = em.CreateEntityQuery(typeof(OrcCamp));
            if (q.IsEmpty) return;
            OrcCamp camp = q.GetSingleton<OrcCamp>();
            if (!camp.Built || camp.Cleared || !OrcCamps.Structure(em, CampStructureKind.Fire, out CampStructure fire)) return;
            int puffs = camp.Supply < CampRules.Scant ? ScantPuffs : camp.Supply >= CampRules.Plenty ? PlentyPuffs : JustPuffs;
            float rise = time * 0.5f % 1f;
            for (int i = 0; i < puffs; i++)
            {
                float h = i + rise;
                float size = math.lerp(0.7f, 0.35f, h / puffs);
                var at = new Vector3(fire.Cell.x + 0.5f + 0.35f * Mathf.Sin(h * 0.9f + fire.Cell.x), fire.Cell.y + 1.6f + h * 1.1f,
                    fire.Cell.z + 0.5f + 0.35f * Mathf.Cos(h * 0.7f + fire.Cell.z));
                Cubes.Draw(Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * size), SmokeColor, shadows: false);
            }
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
