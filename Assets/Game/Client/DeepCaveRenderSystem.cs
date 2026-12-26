using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-1, provisório até a arte própria (PENDENCIAS-TELA-E-ARTE): o rastejante e a sentinela de
    /// pedra em cubos, desenhados só quando um aldeão os vê; o brilho do cristal e do cogumelo
    /// luminoso em cubinhos acesos que sobem devagar.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class DeepCaveRenderSystem : SystemBase
    {
        static readonly Color CrawlerBody = new Color(0.13f, 0.08f, 0.16f), CrawlerLeg = new Color(0.10f, 0.06f, 0.12f);
        /// <summary>As placas claras do dorso: é por elas que ele se destaca de qualquer chão, claro ou escuro.</summary>
        static readonly Color CrawlerPlate = new Color(0.90f, 0.80f, 0.60f), CrawlerPlateDark = new Color(0.72f, 0.42f, 0.30f);
        static readonly Color CrawlerEye = new Color(4.2f, 1.5f, 0.35f);
        /// <summary>O porte (blocos do desenho × isto): uns 2 de comprido, para se ver da altura da câmera.</summary>
        const float CrawlerSize = 1.35f;
        static readonly Color Stone = new Color(0.46f, 0.45f, 0.50f), StoneDark = new Color(0.34f, 0.33f, 0.38f);
        static readonly Color SentinelEye = new Color(0.5f, 1.8f, 2.2f);
        static readonly Color CrystalGlow = new Color(0.9f, 2.1f, 2.4f), MushroomGlow = new Color(0.6f, 2.3f, 1.9f);

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            float time = (float)SystemAPI.GetSingleton<WorldTime>().Seconds;
            using (var q = EntityManager.CreateEntityQuery(typeof(DeepCreature)))
            using (var bodies = q.ToComponentDataArray<DeepCreature>(Allocator.Temp))
                foreach (DeepCreature c in bodies)
                {
                    if ((!c.Seen && !Sight.SeeAll) || c.Health <= 0f || ViewSlice.HidesThingAt(c.Position.y)) continue;
                    if (c.Kind == DeepCreatureKind.Crawler) Crawler(c, time);
                    else Sentinel(c, time);
                }
            Glow(time);
        }

        static void Crawler(in DeepCreature c, float time)
        {
            var root = Matrix4x4.TRS(c.Position, Quaternion.Euler(0f, c.Heading * Mathf.Rad2Deg, 0f), Vector3.one * CrawlerSize);
            float step = c.Moving ? Mathf.Sin(c.Stride * 2f) : 0f;
            float crouch = c.Chasing ? 0.05f : 0.1f + 0.03f * Mathf.Sin(time * 3f);
            // Corpo baixo e comprido, seis patas, dois olhos acesos.
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.35f + crouch, 0f), Quaternion.identity, new Vector3(0.6f, 0.3f, 1.0f)), CrawlerBody, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.38f + crouch, 0.6f), Quaternion.identity, new Vector3(0.45f, 0.26f, 0.3f)), CrawlerBody, false);
            for (int i = 0; i < 6; i++)
            {
                float side = i % 2 == 0 ? 0.38f : -0.38f;
                float z = -0.3f + (i / 2) * 0.3f;
                float lift = (i % 2 == 0 ? step : -step) * 0.08f;
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(side, 0.15f + Mathf.Max(0f, lift), z), Quaternion.identity, new Vector3(0.1f, 0.3f, 0.1f)), CrawlerLeg, false);
            }
            // As placas do dorso, uma por anel do corpo, e os olhos grandes: um par na frente e um em cima.
            for (int i = 0; i < 3; i++)
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 0.53f + crouch, -0.34f + i * 0.34f), Quaternion.identity, new Vector3(0.5f - 0.06f * Mathf.Abs(i - 1), 0.1f, 0.2f)), i == 1 ? CrawlerPlateDark : CrawlerPlate, false);
            float glow = 0.85f + 0.15f * Mathf.Sin(time * 5f + c.Stride);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? 0.13f : -0.13f;
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(side, 0.42f + crouch, 0.76f), Quaternion.identity, Vector3.one * 0.13f), CrawlerEye * glow, true);
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(side, 0.54f + crouch, 0.6f), Quaternion.identity, Vector3.one * 0.1f), CrawlerEye * glow, true);
            }
        }

        static void Sentinel(in DeepCreature c, float time)
        {
            var root = Matrix4x4.TRS(c.Position, Quaternion.Euler(0f, c.Heading * Mathf.Rad2Deg, 0f), Vector3.one);
            float step = c.Moving ? Mathf.Sin(c.Stride) * 0.12f : 0f;
            bool awake = c.Chasing || c.Moving;
            // Blocos de pedra empilhados: pernas, tronco largo, braços, cabeça; os olhos só acesos acordada.
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.35f, 0.5f + step, 0f), Quaternion.identity, new Vector3(0.45f, 1.0f, 0.5f)), StoneDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.35f, 0.5f - step, 0f), Quaternion.identity, new Vector3(0.45f, 1.0f, 0.5f)), StoneDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 1.6f, 0f), Quaternion.identity, new Vector3(1.4f, 1.2f, 0.8f)), Stone, false);
            float swing = awake ? Mathf.Sin(time * 2f) * 0.15f : 0f;
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.95f, 1.4f, swing), Quaternion.identity, new Vector3(0.45f, 1.3f, 0.5f)), StoneDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.95f, 1.4f, -swing), Quaternion.identity, new Vector3(0.45f, 1.3f, 0.5f)), StoneDark, false);
            CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0f, 2.5f, 0f), Quaternion.identity, new Vector3(0.7f, 0.6f, 0.6f)), Stone, false);
            if (awake)
            {
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(0.15f, 2.55f, 0.31f), Quaternion.identity, Vector3.one * 0.1f), SentinelEye, true);
                CubeFx.Add(root * Matrix4x4.TRS(new Vector3(-0.15f, 2.55f, 0.31f), Quaternion.identity, Vector3.one * 0.1f), SentinelEye, true);
            }
        }

        /// <summary>Um cubinho aceso que sobe e some sobre cada cristal e cogumelo luminoso perto da câmera.</summary>
        void Glow(float time)
        {
            DeepLight light = DeepLight.For(EntityManager);
            if (light.Glowing.Count == 0 || Camera.main == null) return;
            Vector3 eye = Camera.main.transform.position;
            var reader = VoxelReader.Create(EntityManager);
            foreach (Unity.Mathematics.int3 g in light.Glowing)
            {
                Vector3 at = new Vector3(g.x + 0.5f, g.y + 0.5f, g.z + 0.5f);
                if ((at - eye).sqrMagnitude > 90f * 90f || ViewSlice.HidesThingAt(g.y)) continue;
                bool crystal = reader.Block(g) == BlockIds.Crystal;
                uint h = (uint)(g.x * 73856093 ^ g.y * 19349663 ^ g.z * 83492791);
                float phase = (time * 0.35f + (h & 1023) / 1023f) % 1f;
                float size = phase < 0.5f ? 0.12f : phase < 0.8f ? 0.09f : 0.06f;
                Vector3 rise = new Vector3(((h >> 10) & 7) / 14f - 0.25f, 0.55f + phase * 0.9f, ((h >> 13) & 7) / 14f - 0.25f);
                CubeFx.Add(at + rise, size, crystal ? CrystalGlow : MushroomGlow, true);
            }
        }
    }
}
