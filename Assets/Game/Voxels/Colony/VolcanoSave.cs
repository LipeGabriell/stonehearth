using System;
using System.Collections.Generic;
using System.IO;
using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// O que a H4-6 salva: a lava (cada célula com quanto tem e desde quando, as ativas, as bocas, a
    /// madeira em chamas e o relógio), as peças ardendo, e (Partes B e C) o dragão, as criaturas,
    /// os postes, o altar, o rito e o Mago. A lava vai em binário (base64): o lago da cratera tem
    /// milhares de células.
    /// </summary>
    [Serializable]
    public class VolcanoSave
    {
        public bool hasLava;
        public string lava = "";
        [Serializable] public class BurningPartDto { public int x, y, z, kind; public double until; }
        public List<BurningPartDto> burningParts = new List<BurningPartDto>();
        public DragonSave dragon = new DragonSave();
        public MageSave mage = new MageSave();

        public static VolcanoSave Capture(EntityManager em)
        {
            var save = new VolcanoSave();
            if (Lava.TryState(em, out LavaState s))
            {
                save.hasLava = true;
                save.lava = Convert.ToBase64String(WriteLava(s));
            }
            using (var q = em.CreateEntityQuery(typeof(BurningPart), typeof(MechanicalPart)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    save.burningParts.Add(new BurningPartDto { x = p.Anchor.x, y = p.Anchor.y, z = p.Anchor.z, kind = (int)p.Kind, until = em.GetComponentData<BurningPart>(e).Until });
                }
            save.dragon = DragonSave.Capture(em);
            save.mage = MageSave.Capture(em);
            return save;
        }

        /// <summary>Depois das peças (as que ardem são achadas pela posição).</summary>
        public static void Restore(EntityManager em, VolcanoSave save)
        {
            if (save == null) return;
            if (save.hasLava && Lava.TryState(em, out LavaState s) && !string.IsNullOrEmpty(save.lava))
            {
                ReadLava(Convert.FromBase64String(save.lava), ref s);
                using var q = em.CreateEntityQuery(typeof(LavaState));
                q.SetSingleton(s);
            }
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (BurningPartDto b in save.burningParts)
                    foreach (Entity e in all)
                    {
                        MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                        if ((int)p.Kind != b.kind || !p.Anchor.Equals(new int3(b.x, b.y, b.z))) continue;
                        if (em.HasComponent<BurningPart>(e)) em.SetComponentData(e, new BurningPart { Until = b.until });
                        else em.AddComponentData(e, new BurningPart { Until = b.until });
                    }
            DragonSave.Restore(em, save.dragon);
            MageSave.Restore(em, save.mage);
        }

        static byte[] WriteLava(in LavaState s)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                w.Write(1); // formato
                w.Write(s.Seeded);
                w.Write(s.Step);
                w.Write(s.Now);
                w.Write(s.SweepCursor);
                w.Write(s.NextCoolLook);
                // Em ordem estável: o mesmo mundo escreve sempre os mesmos bytes.
                var cells = new List<KeyValuePair<int3, LavaCell>>();
                foreach (KVPair<int3, LavaCell> pair in s.Cells) cells.Add(new KeyValuePair<int3, LavaCell>(pair.Key, pair.Value));
                cells.Sort((a, b) => Compare(a.Key, b.Key));
                w.Write(cells.Count);
                foreach (var c in cells)
                {
                    w.Write(c.Key.x); w.Write(c.Key.y); w.Write(c.Key.z);
                    w.Write(c.Value.Amount); w.Write(c.Value.Fed); w.Write(c.Value.Moved);
                }
                var active = new List<int3>();
                foreach (int3 a in s.Active) active.Add(a);
                active.Sort(Compare);
                w.Write(active.Count);
                foreach (int3 a in active) { w.Write(a.x); w.Write(a.y); w.Write(a.z); }
                w.Write(s.Vents.Length);
                for (int i = 0; i < s.Vents.Length; i++)
                {
                    LavaVent v = s.Vents[i];
                    w.Write(v.Voxel.x); w.Write(v.Voxel.y); w.Write(v.Voxel.z);
                    w.Write(v.RatePerStep); w.Write(v.Always); w.Write(v.Until);
                }
                var burning = new List<LavaBurning>();
                foreach (KVPair<int3, LavaBurning> pair in s.Burning) burning.Add(pair.Value);
                burning.Sort((a, b) => Compare(a.Voxel, b.Voxel));
                w.Write(burning.Count);
                foreach (LavaBurning b in burning)
                {
                    w.Write(b.Voxel.x); w.Write(b.Voxel.y); w.Write(b.Voxel.z);
                    w.Write(b.Until); w.Write(b.Block);
                }
            }
            return stream.ToArray();
        }

        static int Compare(int3 a, int3 b) =>
            a.y != b.y ? a.y.CompareTo(b.y) : a.z != b.z ? a.z.CompareTo(b.z) : a.x.CompareTo(b.x);

        static void ReadLava(byte[] bytes, ref LavaState s)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            if (r.ReadInt32() != 1) return;
            s.Seeded = r.ReadBoolean();
            s.Step = r.ReadInt64();
            s.Now = r.ReadDouble();
            s.SweepCursor = r.ReadInt32();
            s.NextCoolLook = r.ReadDouble();
            s.Cells.Clear();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var p = new int3(r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
                s.Cells[p] = new LavaCell { Amount = r.ReadByte(), Fed = r.ReadDouble(), Moved = r.ReadDouble() };
                s.Changed.Add(VoxelMath.WorldToSubchunk(p, new int3(16)));
            }
            s.Active.Clear();
            n = r.ReadInt32();
            for (int i = 0; i < n; i++) s.Active.Add(new int3(r.ReadInt32(), r.ReadInt32(), r.ReadInt32()));
            s.Vents.Clear();
            n = r.ReadInt32();
            for (int i = 0; i < n; i++)
                s.Vents.Add(new LavaVent
                {
                    Voxel = new int3(r.ReadInt32(), r.ReadInt32(), r.ReadInt32()),
                    RatePerStep = r.ReadByte(), Always = r.ReadBoolean(), Until = r.ReadDouble(),
                });
            s.Burning.Clear();
            n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var p = new int3(r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
                s.Burning[p] = new LavaBurning { Voxel = p, Until = r.ReadDouble(), Block = r.ReadUInt16() };
            }
        }
    }
}

namespace Hearth.Village
{
    /// <summary>O dragão e as criaturas do vulcão no save (Parte C).</summary>
    [System.Serializable]
    public class DragonSave
    {
        public static DragonSave Capture(EntityManager em) => new DragonSave();
        public static void Restore(EntityManager em, DragonSave save) { }
    }

    /// <summary>O altar, o rito e o Mago no save (Parte D).</summary>
    [System.Serializable]
    public class MageSave
    {
        public static MageSave Capture(EntityManager em) => new MageSave();
        public static void Restore(EntityManager em, MageSave save) { }
    }
}
