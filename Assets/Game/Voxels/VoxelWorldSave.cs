using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    public struct VoxelEdit : IEquatable<VoxelEdit>
    {
        public int3 Voxel;
        public ushort Block;

        public VoxelEdit(int3 voxel, ushort block)
        {
            Voxel = voxel;
            Block = block;
        }

        public bool Equals(VoxelEdit other) => Voxel.Equals(other.Voxel) && Block == other.Block;
        public override bool Equals(object obj) => obj is VoxelEdit other && Equals(other);
        public override int GetHashCode() => (int)math.hash(new int4(Voxel, Block));
        public override string ToString() => $"{Voxel} = {Block}";
    }

    /// <summary>What a save holds for the voxel world: the config (seed, generator version,
    /// layout) and every edited voxel. Everything else is regenerated from the seed.</summary>
    public sealed class VoxelWorldSaveData
    {
        public VoxelWorldConfig Config;
        public List<VoxelEdit> Edits = new List<VoxelEdit>();
        /// <summary>Water as it was left where it moved (format 3), and the dams' springs.</summary>
        public List<WaterEdit> Water = new List<WaterEdit>();
        public List<WaterSpring> Springs = new List<WaterSpring>();
    }

    /// <summary>
    /// Binary save of the voxel world. Edits are stored in world voxel coordinates, so a save does
    /// not depend on the subchunk layout it was written with. The format has a version number;
    /// a format change adds a new version and a migration in <see cref="Read"/>.
    /// </summary>
    public static class VoxelWorldSave
    {
        const uint Magic = 0x584F5648; // "HVOX" little-endian
        public const int FormatVersion = 3;

        /// <summary>Snapshot the config and the delta store of a running world.</summary>
        public static VoxelWorldSaveData Capture(EntityManager em)
        {
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            var config = configQuery.GetSingleton<VoxelWorldConfig>();
            var state = stateQuery.GetSingleton<VoxelWorldState>();

            var data = new VoxelWorldSaveData { Config = config };
            foreach (KVPair<VoxelDeltaKey, ushort> pair in state.Deltas)
            {
                VoxelDeltaKey key = pair.Key;
                int3 voxel = VoxelMath.SubchunkOrigin(key.Subchunk, config.SubchunkSize)
                    + VoxelMath.LocalFromIndex(key.LocalIndex, config.SubchunkSize);
                data.Edits.Add(new VoxelEdit(voxel, pair.Value));
            }

            WaterKeep.Capture(em, data.Water, data.Springs);

            // Stable order, so the same world always writes the same bytes.
            data.Edits.Sort((a, b) =>
            {
                int c = a.Voxel.y.CompareTo(b.Voxel.y);
                if (c != 0) return c;
                c = a.Voxel.z.CompareTo(b.Voxel.z);
                return c != 0 ? c : a.Voxel.x.CompareTo(b.Voxel.x);
            });
            return data;
        }

        /// <summary>Create the world from a save: config singleton plus queued edits, which the
        /// edit system applies on its next update whether or not their subchunks are loaded.</summary>
        public static void Restore(EntityManager em, VoxelWorldSaveData data)
        {
            VoxelWorldBootstrap.CreateWorld(em, data.Config);
            foreach (VoxelEdit edit in data.Edits)
            {
                VoxelWorldBootstrap.RequestEdit(em, edit.Voxel, edit.Block);
                if (edit.Block == BlockIds.Road) RoadIndex.Mark(em);
            }
            WaterKeep.Restore(em, data.Water, data.Springs);
        }

        public static void Write(Stream stream, VoxelWorldSaveData data)
        {
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            VoxelWorldConfig c = data.Config;
            writer.Write(Magic);
            writer.Write(FormatVersion);
            writer.Write(c.Seed);
            writer.Write(c.GeneratorVersion);
            writer.Write(c.SubchunkSize.x);
            writer.Write(c.SubchunkSize.y);
            writer.Write(c.SubchunkSize.z);
            writer.Write(c.WorldSizeInColumns.x);
            writer.Write(c.WorldSizeInColumns.y);
            writer.Write(c.MinY);
            writer.Write(c.MaxY);
            writer.Write(c.TerrainStyle);
            writer.Write(data.Edits.Count);
            foreach (VoxelEdit edit in data.Edits)
            {
                writer.Write(edit.Voxel.x);
                writer.Write(edit.Voxel.y);
                writer.Write(edit.Voxel.z);
                writer.Write(edit.Block);
            }
            writer.Write(data.Water.Count);
            foreach (WaterEdit w in data.Water)
            {
                writer.Write(w.Voxel.x);
                writer.Write(w.Voxel.y);
                writer.Write(w.Voxel.z);
                writer.Write(w.Amount);
            }
            writer.Write(data.Springs.Count);
            foreach (WaterSpring s in data.Springs)
            {
                writer.Write(s.Voxel.x);
                writer.Write(s.Voxel.y);
                writer.Write(s.Voxel.z);
                writer.Write(s.RatePerStep);
            }
        }

        public static VoxelWorldSaveData Read(Stream stream)
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            if (reader.ReadUInt32() != Magic)
                throw new InvalidDataException("Not a voxel world save.");
            int version = reader.ReadInt32();
            if (version != FormatVersion)
                throw new InvalidDataException($"Unsupported voxel save format {version} (this build reads {FormatVersion}).");

            var data = new VoxelWorldSaveData
            {
                Config = new VoxelWorldConfig
                {
                    Seed = reader.ReadUInt64(),
                    GeneratorVersion = reader.ReadInt32(),
                    SubchunkSize = new int3(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()),
                    WorldSizeInColumns = new int2(reader.ReadInt32(), reader.ReadInt32()),
                    MinY = reader.ReadInt32(),
                    MaxY = reader.ReadInt32(),
                    TerrainStyle = reader.ReadByte(),
                },
            };
            int count = reader.ReadInt32();
            if (count < 0)
                throw new InvalidDataException("Corrupt voxel save: negative edit count.");
            data.Edits.Capacity = count;
            for (int i = 0; i < count; i++)
            {
                var voxel = new int3(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                data.Edits.Add(new VoxelEdit(voxel, reader.ReadUInt16()));
            }
            int waters = reader.ReadInt32();
            if (waters < 0)
                throw new InvalidDataException("Corrupt voxel save: negative water count.");
            data.Water.Capacity = waters;
            for (int i = 0; i < waters; i++)
                data.Water.Add(new WaterEdit { Voxel = new int3(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()), Amount = reader.ReadByte() });
            int springs = reader.ReadInt32();
            if (springs < 0)
                throw new InvalidDataException("Corrupt voxel save: negative spring count.");
            for (int i = 0; i < springs; i++)
                data.Springs.Add(new WaterSpring { Voxel = new int3(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()), RatePerStep = reader.ReadByte() });
            VoxelWorldBootstrap.Validate(data.Config);
            return data;
        }

        /// <summary>Write through a temporary file, so a crash mid-save never leaves a half-written save.</summary>
        public static void WriteFile(string path, VoxelWorldSaveData data)
        {
            string temp = path + ".tmp";
            using (var stream = File.Create(temp))
                Write(stream, data);
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }

        public static VoxelWorldSaveData ReadFile(string path)
        {
            using var stream = File.OpenRead(path);
            return Read(stream);
        }
    }
}
