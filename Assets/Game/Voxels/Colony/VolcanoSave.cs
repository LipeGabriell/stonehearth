using System;
using System.Collections.Generic;
using System.IO;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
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
    /// <summary>O dragão (nome, estado e hora da rotina, vida, Ira, caído, vencido), o tesouro peça por
    /// peça, quem lutou, os postes com animal amarrado, e por vulcão as populações e as criaturas com corpo.</summary>
    [System.Serializable]
    public class DragonSave
    {
        public bool set, looked, seen, trapped, wounded, fed;
        public string name = "";
        public float vx, vz, territory, health, ire, flightDamage, heading, px, py, pz, tx, ty, tz;
        public int nx, ny, nz, state, laps, passes;
        public double since, nextFlight, flightEnds, groundedUntil, nextRoutine, nextBreath, nextBite;
        public string lastReason = "", doing = "";
        public List<int> treasure = new List<int>();
        public List<int> fighters = new List<int>();
        [System.Serializable] public class TieDto { public int x, y, z, kind, name, keeper; }
        public List<TieDto> ties = new List<TieDto>();
        /// <summary>Quem tem a ordem de levar um animal ao poste (x, y, z) e, se já o puxa, onde o animal está.</summary>
        [System.Serializable] public class LeadDto { public int id, x, y, z, kind; public bool led; public float ax, ay, az; }
        public List<LeadDto> leads = new List<LeadDto>();
        public bool lifeSet; public int salamanders, beetles, elementals; public double nextElemental;
        [System.Serializable] public class CreatureDto { public int kind; public float x, y, z, hx, hy, hz, health, maxHealth; public double curled; }
        public List<CreatureDto> creatures = new List<CreatureDto>();
        public List<int> sulfur = new List<int>();
        public List<double> sulfurAt = new List<double>();
        /// <summary>A Fúria Vulcânica: ligada e desde quando; o especial, as recargas, as marcas, o rastro, os intimidados.</summary>
        public bool fury, struck; public double furySince, stunnedUntil;
        public DragonFurySave furyState = new DragonFurySave();

        public static DragonSave Capture(EntityManager em)
        {
            var save = new DragonSave();
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<DragonData>(colony))
            {
                DragonData d = em.GetComponentData<DragonData>(colony);
                save.set = d.Set; save.looked = d.Looked; save.seen = d.Seen; save.trapped = d.Trapped; save.wounded = d.WoundedThisFight; save.fed = d.Fed;
                save.name = d.Name.ToString(); save.vx = d.Volcano.x; save.vz = d.Volcano.y; save.territory = d.Territory;
                save.nx = d.Nest.x; save.ny = d.Nest.y; save.nz = d.Nest.z; save.state = (int)d.State;
                save.since = d.Since; save.nextFlight = d.NextFlight; save.flightEnds = d.FlightEnds; save.groundedUntil = d.GroundedUntil;
                save.nextRoutine = d.NextRoutine; save.nextBreath = d.NextBreath; save.nextBite = d.NextBite;
                save.health = d.Health; save.ire = d.Ire; save.laps = d.Laps; save.passes = d.Passes; save.flightDamage = d.FlightDamage;
                save.tx = d.Target.x; save.ty = d.Target.y; save.tz = d.Target.z; save.px = d.Position.x; save.py = d.Position.y; save.pz = d.Position.z;
                save.heading = d.Heading; save.lastReason = d.LastReason.ToString(); save.doing = d.Doing.ToString();
                save.fury = d.Fury; save.furySince = d.FurySince; save.stunnedUntil = d.StunnedUntil; save.struck = d.Struck;
            }
            save.furyState = DragonFurySave.Capture(em);
            if (em.HasBuffer<DragonTreasure>(colony))
                foreach (DragonTreasure t in em.GetBuffer<DragonTreasure>(colony)) { save.treasure.Add((int)t.Item); save.treasure.Add(t.Count); }
            if (em.HasBuffer<DragonFighter>(colony))
                foreach (DragonFighter f in em.GetBuffer<DragonFighter>(colony)) save.fighters.Add(f.Id);
            using (var q = em.CreateEntityQuery(typeof(OfferingTie), typeof(MechanicalPart)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    int3 a = em.GetComponentData<MechanicalPart>(e).Anchor;
                    OfferingTie t = em.GetComponentData<OfferingTie>(e);
                    save.ties.Add(new TieDto { x = a.x, y = a.y, z = a.z, kind = (int)t.Kind, name = t.Name, keeper = t.KeeperId });
                }
            using (var q = em.CreateEntityQuery(typeof(TieOrder), typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    TieOrder o = em.GetComponentData<TieOrder>(v);
                    if (!em.Exists(o.Post)) continue;
                    int3 a = em.GetComponentData<MechanicalPart>(o.Post).Anchor;
                    var lead = new LeadDto { id = em.GetComponentData<Villager>(v).Id, x = a.x, y = a.y, z = a.z };
                    if (em.Exists(o.Animal) && em.GetComponentData<Animal>(o.Animal).Yoke == v)
                    {
                        Animal an = em.GetComponentData<Animal>(o.Animal);
                        lead.led = true; lead.kind = (int)an.Kind; lead.ax = an.Position.x; lead.ay = an.Position.y; lead.az = an.Position.z;
                    }
                    save.leads.Add(lead);
                }
            if (em.HasComponent<VolcanoLifeState>(colony))
            {
                VolcanoLifeState l = em.GetComponentData<VolcanoLifeState>(colony);
                save.lifeSet = l.Set; save.salamanders = l.Salamanders; save.beetles = l.Beetles; save.elementals = l.Elementals; save.nextElemental = l.NextElementalAt;
            }
            using (var q = em.CreateEntityQuery(typeof(VolcanoCreature)))
            using (var all = q.ToComponentDataArray<VolcanoCreature>(Allocator.Temp))
                foreach (VolcanoCreature c in all)
                    save.creatures.Add(new CreatureDto
                    {
                        kind = (int)c.Kind, x = c.Position.x, y = c.Position.y, z = c.Position.z, hx = c.Home.x, hy = c.Home.y, hz = c.Home.z,
                        health = c.Health, maxHealth = c.MaxHealth, curled = c.CurledUntil,
                    });
            if (em.HasBuffer<SulfurRegrow>(colony))
                foreach (SulfurRegrow r in em.GetBuffer<SulfurRegrow>(colony))
                {
                    save.sulfur.Add(r.Cell.x); save.sulfur.Add(r.Cell.y); save.sulfur.Add(r.Cell.z);
                    save.sulfurAt.Add(r.At);
                }
            return save;
        }

        /// <summary>A oferenda no meio do caminho: a ordem volta a quem a tinha, com a corda no mesmo animal.</summary>
        static void RestoreLeads(EntityManager em, DragonSave save)
        {
            foreach (LeadDto lead in save.leads)
            {
                Entity v = ColonyLog.Find(em, lead.id);
                Entity post = MechanicsApi.PartAt(em, new int3(lead.x, lead.y, lead.z));
                if (v == Entity.Null || post == Entity.Null) continue;
                var order = new TieOrder { Post = post };
                if (lead.led)
                {
                    using var q = em.CreateEntityQuery(typeof(Animal));
                    using var all = q.ToEntityArray(Allocator.Temp);
                    foreach (Entity e in all)
                    {
                        Animal a = em.GetComponentData<Animal>(e);
                        if ((int)a.Kind != lead.kind || a.Yoke != Entity.Null || math.distance(a.Position, new float3(lead.ax, lead.ay, lead.az)) > 0.01f) continue;
                        a.Yoke = v;
                        a.Offered = true;
                        em.SetComponentData(e, a);
                        order.Animal = e;
                        break;
                    }
                }
                if (em.HasComponent<TieOrder>(v)) em.SetComponentData(v, order); else em.AddComponentData(v, order);
            }
        }

        public static void Restore(EntityManager em, DragonSave save)
        {
            if (save == null) return;
            Entity colony = Colony.Ensure(em);
            if (save.set || save.looked)
                Dragon.Save(em, new DragonData
                {
                    Set = save.set, Looked = save.looked, Seen = save.seen, Trapped = save.trapped, WoundedThisFight = save.wounded, Fed = save.fed,
                    Name = save.name ?? "", Volcano = new float2(save.vx, save.vz), Territory = save.territory, Nest = new int3(save.nx, save.ny, save.nz),
                    State = (DragonState)save.state, Since = save.since, NextFlight = save.nextFlight, FlightEnds = save.flightEnds,
                    GroundedUntil = save.groundedUntil, NextRoutine = save.nextRoutine, NextBreath = save.nextBreath, NextBite = save.nextBite,
                    Health = save.health, Ire = save.ire, Laps = save.laps, Passes = save.passes, FlightDamage = save.flightDamage,
                    Target = new float3(save.tx, save.ty, save.tz), Position = new float3(save.px, save.py, save.pz), Heading = save.heading,
                    LastReason = save.lastReason ?? "", Doing = save.doing ?? "", Fury = save.fury, FurySince = save.furySince, StunnedUntil = save.stunnedUntil, Struck = save.struck,
                });
            DragonFurySave.Restore(em, save.furyState);
            DynamicBuffer<DragonTreasure> t = em.HasBuffer<DragonTreasure>(colony) ? em.GetBuffer<DragonTreasure>(colony) : em.AddBuffer<DragonTreasure>(colony);
            t.Clear();
            for (int i = 0; i + 1 < save.treasure.Count; i += 2) t.Add(new DragonTreasure { Item = (Item)save.treasure[i], Count = save.treasure[i + 1] });
            DynamicBuffer<DragonFighter> f = em.HasBuffer<DragonFighter>(colony) ? em.GetBuffer<DragonFighter>(colony) : em.AddBuffer<DragonFighter>(colony);
            f.Clear();
            foreach (int id in save.fighters) f.Add(new DragonFighter { Id = id });
            using (var q = em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (TieDto tie in save.ties)
                    foreach (Entity e in all)
                    {
                        MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                        if (p.Kind != PartKind.OfferingPost || !p.Anchor.Equals(new int3(tie.x, tie.y, tie.z))) continue;
                        var value = new OfferingTie { Kind = (AnimalKind)tie.kind, Name = (byte)tie.name, KeeperId = tie.keeper };
                        if (em.HasComponent<OfferingTie>(e)) em.SetComponentData(e, value); else em.AddComponentData(e, value);
                    }
            RestoreLeads(em, save);
            if (save.lifeSet)
                VolcanoLife.Save(em, new VolcanoLifeState { Set = true, Salamanders = save.salamanders, Beetles = save.beetles, Elementals = save.elementals, NextElementalAt = save.nextElemental });
            foreach (CreatureDto c in save.creatures)
            {
                Entity e = em.CreateEntity(typeof(VolcanoCreature));
                em.SetName(e, ((VolcanoCreatureKind)c.kind).ToString());
                em.SetComponentData(e, new VolcanoCreature
                {
                    Kind = (VolcanoCreatureKind)c.kind, Position = new float3(c.x, c.y, c.z), Home = new float3(c.hx, c.hy, c.hz),
                    Health = c.health, MaxHealth = c.maxHealth, CurledUntil = c.curled,
                });
            }
            DynamicBuffer<SulfurRegrow> sb = em.HasBuffer<SulfurRegrow>(colony) ? em.GetBuffer<SulfurRegrow>(colony) : em.AddBuffer<SulfurRegrow>(colony);
            sb.Clear();
            for (int i = 0; i < save.sulfurAt.Count && 3 * i + 2 < save.sulfur.Count; i++)
                sb.Add(new SulfurRegrow { Cell = new int3(save.sulfur[3 * i], save.sulfur[3 * i + 1], save.sulfur[3 * i + 2]), At = save.sulfurAt[i] });
        }
    }

    /// <summary>O Mago (a Brasa, a regra automática, quando acalma de novo), o rito em curso, o altar
    /// usado e o muro de chamas aceso. O Mago vem pelo id do aldeão (o ofício já está no aldeão).</summary>
    [System.Serializable]
    public class MageSave
    {
        [System.Serializable] public class MageDto { public int id; public float brasa; public bool auto; public double calmAgain, nextLance; }
        [System.Serializable] public class RiteDto { public int id; public double since; public int x, y, z; public bool suited; }
        [System.Serializable] public class WallDto { public int x, y, z; public double until; }
        public List<MageDto> mages = new List<MageDto>();
        public List<RiteDto> rites = new List<RiteDto>();
        public List<WallDto> wall = new List<WallDto>();
        public bool altarUsed; public int ax, ay, az;

        public static MageSave Capture(EntityManager em)
        {
            var save = new MageSave();
            using (var q = em.CreateEntityQuery(typeof(FireMage), typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    FireMage m = em.GetComponentData<FireMage>(v);
                    save.mages.Add(new MageDto { id = em.GetComponentData<Villager>(v).Id, brasa = m.Brasa, auto = m.AutoLance, calmAgain = m.CalmAgainAt, nextLance = m.NextLance });
                }
            using (var q = em.CreateEntityQuery(typeof(RiteState), typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    RiteState r = em.GetComponentData<RiteState>(v);
                    save.rites.Add(new RiteDto { id = em.GetComponentData<Villager>(v).Id, since = r.Since, x = r.Altar.x, y = r.Altar.y, z = r.Altar.z, suited = r.Suited });
                }
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<FireWallCell>(colony))
                foreach (FireWallCell c in em.GetBuffer<FireWallCell>(colony)) save.wall.Add(new WallDto { x = c.Cell.x, y = c.Cell.y, z = c.Cell.z, until = c.Until });
            using (var q = em.CreateEntityQuery(typeof(AltarUsed), typeof(MechanicalPart)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity a in all)
                {
                    int3 p = em.GetComponentData<MechanicalPart>(a).Anchor;
                    save.altarUsed = true; save.ax = p.x; save.ay = p.y; save.az = p.z;
                }
            return save;
        }

        /// <summary>Depois dos aldeões e das peças.</summary>
        public static void Restore(EntityManager em, MageSave save)
        {
            if (save == null) return;
            foreach (MageDto m in save.mages)
            {
                Entity v = ColonyLog.Find(em, m.id);
                if (v == Entity.Null || !em.Exists(v)) continue;
                var value = new FireMage { Brasa = m.brasa, AutoLance = m.auto, CalmAgainAt = m.calmAgain, NextLance = m.nextLance };
                if (em.HasComponent<FireMage>(v)) em.SetComponentData(v, value); else em.AddComponentData(v, value);
            }
            foreach (RiteDto r in save.rites)
            {
                Entity v = ColonyLog.Find(em, r.id);
                if (v == Entity.Null || !em.Exists(v)) continue;
                var value = new RiteState { Since = r.since, Altar = new int3(r.x, r.y, r.z), Suited = r.suited };
                if (em.HasComponent<RiteState>(v)) em.SetComponentData(v, value); else em.AddComponentData(v, value);
            }
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<FireWallCell> wall = em.HasBuffer<FireWallCell>(colony) ? em.GetBuffer<FireWallCell>(colony) : em.AddBuffer<FireWallCell>(colony);
            wall.Clear();
            foreach (WallDto c in save.wall) wall.Add(new FireWallCell { Cell = new int3(c.x, c.y, c.z), Until = c.until });
            if (save.altarUsed)
            {
                Entity altar = MechanicsApi.PartAt(em, new int3(save.ax, save.ay, save.az));
                if (altar != Entity.Null && !em.HasComponent<AltarUsed>(altar)) em.AddComponent<AltarUsed>(altar);
            }
        }
    }
}
