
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
    /// <summary>Entrada visual dos fundadores, calculada a partir dos aldeões e da pilha que o jogo já criou.</summary>
    internal sealed class FoundationArrival
    {
        internal const float ReportAt = 8.2f;
        internal const float EndAt = 11.2f;
        const int MaxSteps = 12;
        static readonly int2[] Directions = { new(0, -1), new(-1, 0), new(0, 1), new(1, 0) };

        internal struct Pose
        {
            public Vector3 Position;
            public float Heading, Step, Bend;
            public bool Walking;
            public Carrying Carrying;
        }

        sealed class Entrance
        {
            public readonly List<Vector3> Track = new();
            public float Heading, RestHeading, Start, Stop;
            public Carrying Load;
        }

        readonly Dictionary<Entity, Entrance> _entrances = new();
        readonly Dictionary<int, float> _unloaded = new();
        readonly double _start = Time.unscaledTimeAsDouble;
        readonly Entity _pile;

        internal float Age => (float)(Time.unscaledTimeAsDouble - _start);

        internal FoundationArrival(EntityManager em, int3 banner, Entity pile, float cameraYaw)
        {
            _pile = pile;
            using var query = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = query.ToEntityArray(Allocator.Temp);
            var ordered = new List<Entity>(people.Length);
            foreach (Entity villager in people) ordered.Add(villager);
            ordered.Sort((a, b) => em.GetComponentData<Villager>(a).Id.CompareTo(em.GetComponentData<Villager>(b).Id));

            var slots = em.GetBuffer<StockpileSlot>(pile, true);
            Stockpile storage = em.GetComponentData<Stockpile>(pile);
            var loads = new List<int>();
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count > 0) loads.Add(i);

            var reader = VoxelReader.Create(em);
            var blocked = new HashSet<int2> { banner.xz };
            foreach (Entity villager in ordered)
                blocked.Add(em.GetComponentData<VillagerBody>(villager).Feet.xz);

            Vector3 view = Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.back;
            for (int i = 0; i < ordered.Count; i++)
            {
                Entity villager = ordered[i];
                VillagerBody body = em.GetComponentData<VillagerBody>(villager);
                var entrance = new Entrance { RestHeading = body.Heading, Start = 2.5f + i * 0.26f, Stop = 5.1f + i * 0.31f };
                entrance.Track.Add(body.Position);

                // Partir do destino real e procurar um caminho curto e livre no terreno carregado.
                // Em uma clareira pequena o aldeão já entra perto do estandarte.
                float best = float.NegativeInfinity;
                int max = MaxSteps - i % 4;
                foreach (int2 dir in Directions)
                {
                    var candidate = new List<Vector3> { body.Position };
                    int3 at = body.Feet;
                    for (int step = 1; step <= max; step++)
                    {
                        int2 xz = at.xz + dir;
                        if (blocked.Contains(xz) || math.all(xz >= storage.Min.xz) && math.all(xz < storage.Min.xz + storage.Size)) break;
                        bool found = false;
                        foreach (int offset in new[] { 0, 1, -1 })
                        {
                            var next = new int3(xz.x, at.y + offset, xz.y);
                            if (!Nav.IsStandable(ref reader, next) || reader.Water(next) > 0) continue;
                            at = next;
                            candidate.Add(VillagerBody.Centre(at));
                            found = true;
                            break;
                        }
                        if (!found) break;
                    }
                    float score = candidate.Count + Vector3.Dot(new Vector3(dir.x, 0, dir.y), view) * 1.5f;
                    if (score <= best) continue;
                    best = score;
                    entrance.Track.Clear();
                    entrance.Track.AddRange(candidate);
                    entrance.Heading = Mathf.Atan2(-dir.x, -dir.y);
                }

                for (int j = 1; j < entrance.Track.Count; j++)
                {
                    Vector3 at = entrance.Track[j];
                    blocked.Add(new int2(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z)));
                }

                if (i < loads.Count)
                {
                    StockpileSlot slot = slots[loads[i]];
                    entrance.Load = new Carrying { Item = slot.Item, Count = slot.Count };
                }
                _entrances.Add(villager, entrance);
            }

            for (int i = 0; i < loads.Count; i++)
            {
                float time = ordered.Count == 0 ? 0 : _entrances[ordered[i % ordered.Count]].Stop + 1f;
                _unloaded.Add(loads[i], time);
            }
        }

        internal bool SuppressStack(Entity pile, int slot) =>
            pile == _pile && _unloaded.TryGetValue(slot, out float when) && Age < when;

        internal bool TryPose(Entity villager, out Pose pose)
        {
            pose = default;
            if (!_entrances.TryGetValue(villager, out var entrance)) return false;
            float age = Age;
            int last = entrance.Track.Count - 1;
            float along = last * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(entrance.Start, entrance.Stop, age)));
            int segment = Mathf.FloorToInt(along);
            pose.Position = Vector3.Lerp(entrance.Track[segment], entrance.Track[Mathf.Min(segment + 1, last)], along - segment);
            pose.Walking = last > 0 && age >= entrance.Start && age < entrance.Stop;
            pose.Step = (last - along) * 5.7f;
            float rest = Mathf.InverseLerp(entrance.Stop + 1.3f, entrance.Stop + 2.5f, age);
            pose.Heading = Mathf.LerpAngle(entrance.Heading * Mathf.Rad2Deg, entrance.RestHeading * Mathf.Rad2Deg, rest) * Mathf.Deg2Rad;
            float lower = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(entrance.Stop, entrance.Stop + 0.8f, age));
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(entrance.Stop + 1f, entrance.Stop + 1.55f, age));
            if (entrance.Load.Count > 0) pose.Bend = lower - rise;
            if (age < entrance.Stop + 1f) pose.Carrying = entrance.Load;
            return true;
        }
    }
}

