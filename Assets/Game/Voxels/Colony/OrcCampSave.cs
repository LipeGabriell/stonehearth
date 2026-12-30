using System;
using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Todos os acampamentos orcs no save, cada um com o que é dele (EXTRA-11): os números, as
    /// estruturas, o depósito, o que notou e a patrulha. O clã vai pelo id em texto.</summary>
    [Serializable]
    public sealed class OrcCampSave
    {
        [Serializable]
        public sealed class CampDto
        {
            public int tier, fence, fullFor, lowFor, bandSize, bandLost, sinceChief, id, x, z, raids, warriors, band, seenWarriors, seenBy;
            public string clan;
            public bool scouting, villageSeen, postNext, front, far, awake, bandTook, built, cleared, started, chiefAlive, bandArrived;
            public GameSave.V3 center, beat;
            public float supply, alert;
            public double chiefBackAt, growAt, departAt, retryAt, seenAt, returnAt, lastAt, awakeAt, workEnds, dayAt, burntAt, bigAt;
            public List<GameSave.CampStructureDto> structures = new List<GameSave.CampStructureDto>();
            /// <summary>O depósito em pares: item, quantos.</summary>
            public List<int> loot = new List<int>();
            public List<GameSave.V3> notices = new List<GameSave.V3>();
        }

        public int next;
        public List<CampDto> camps = new List<CampDto>();
        public List<OrcPatrols.PartySave> patrols = new List<OrcPatrols.PartySave>();

        public static OrcCampSave Capture(EntityManager em)
        {
            var save = new OrcCampSave();
            Entity colony = Colony.Ensure(em);
            save.next = em.HasComponent<CampCounter>(colony) ? em.GetComponentData<CampCounter>(colony).Next : 1;
            using var sq = em.CreateEntityQuery(ComponentType.ReadOnly<CampStructure>());
            using var structures = sq.ToComponentDataArray<CampStructure>(Allocator.Temp);
            foreach (Entity e in OrcCamps.All(em, cleared: true))
            {
                OrcCamp c = em.GetComponentData<OrcCamp>(e);
                var d = new CampDto
                {
                    id = c.CampId, clan = ClanRules.IdOf(c.Clan), front = c.Front, far = c.Far, tier = (int)c.Tier, fence = (int)c.Fence, fullFor = c.FullFor, lowFor = c.LowFor, workEnds = c.WorkEnds, dayAt = c.DayAt, burntAt = c.BurntAt, bandSize = c.BandSize, bandLost = c.BandLost, bandTook = c.BandTook, sinceChief = c.SinceChief, bigAt = c.BigAt, awake = c.Awake, awakeAt = c.AwakeAt, x = c.Location.x, z = c.Location.y, raids = c.Raids,
                    warriors = c.Warriors, band = (int)c.Band, seenWarriors = c.SeenWarriors, seenBy = c.SeenBy, built = c.Built, cleared = c.Cleared,
                    started = c.Started, chiefAlive = c.ChiefAlive, bandArrived = c.BandArrived, center = new GameSave.V3(c.Center), beat = new GameSave.V3(c.Beat),
                    supply = c.Supply, alert = c.Alert, chiefBackAt = c.ChiefBackAt, growAt = c.GrowAt, departAt = c.DepartAt, retryAt = c.RetryAt,
                    seenAt = c.SeenAt, returnAt = c.ReturnAt, lastAt = c.LastAt,
                };
                if (em.HasComponent<PostScouting>(e))
                {
                    PostScouting ps = em.GetComponentData<PostScouting>(e);
                    d.scouting = true; d.villageSeen = ps.VillageSeen; d.postNext = ps.PostNext;
                }
                foreach (CampStructure s in structures)
                    if (s.CampId == c.CampId)
                        d.structures.Add(new GameSave.CampStructureDto { kind = (int)s.Kind, slot = s.Slot, level = s.Level, cell = new GameSave.V3(s.Cell), health = s.Health, work = s.Work, burnt = s.Burnt });
                foreach (CampLoot l in em.GetBuffer<CampLoot>(e, true)) { d.loot.Add((int)l.Item); d.loot.Add(l.Count); }
                foreach (CampNotice n in em.GetBuffer<CampNotice>(e, true)) d.notices.Add(new GameSave.V3(n.Cell));
                save.camps.Add(d);
            }
            save.patrols = OrcPatrols.CaptureAll(em);
            return save;
        }

        /// <summary>Os acampamentos de volta (antes dos orcs e dos moradores; as patrulhas voltam depois, OrcPatrols.Restore).</summary>
        public static void Restore(EntityManager em, OrcCampSave save)
        {
            if (save == null) return;
            foreach (CampDto d in save.camps)
            {
                Entity e = OrcCamps.Put(em, new OrcCamp
                {
                    CampId = d.id, Clan = ClanRules.Parse(d.clan), Front = d.front, Far = d.far, Tier = (CampTier)d.tier, Fence = (CampTier)d.fence, FullFor = d.fullFor, LowFor = d.lowFor, WorkEnds = d.workEnds, DayAt = d.dayAt, BurntAt = d.burntAt, BandSize = d.bandSize, BandLost = d.bandLost, BandTook = d.bandTook, SinceChief = d.sinceChief, BigAt = d.bigAt, Awake = d.awake, AwakeAt = d.awakeAt, Location = new int2(d.x, d.z), Raids = d.raids,
                    Warriors = d.warriors, Band = (BandPhase)d.band, SeenWarriors = d.seenWarriors, SeenBy = d.seenBy, Built = d.built, Cleared = d.cleared,
                    Started = d.started, ChiefAlive = d.chiefAlive, BandArrived = d.bandArrived, Center = d.center.I, Beat = d.beat.I,
                    Supply = d.supply, Alert = d.alert, ChiefBackAt = d.chiefBackAt, GrowAt = d.growAt, DepartAt = d.departAt, RetryAt = d.retryAt,
                    SeenAt = d.seenAt, ReturnAt = d.returnAt, LastAt = d.lastAt,
                });
                foreach (GameSave.CampStructureDto s in d.structures)
                {
                    Entity se = em.CreateEntity(typeof(CampStructure));
                    em.SetName(se, "CampStructure");
                    em.SetComponentData(se, new CampStructure { CampId = d.id, Kind = (CampStructureKind)s.kind, Cell = s.cell.I, Health = s.health, Slot = s.slot, Level = s.level, Work = s.work, Burnt = s.burnt });
                }
                if (d.scouting) em.AddComponentData(e, new PostScouting { VillageSeen = d.villageSeen, PostNext = d.postNext });
                DynamicBuffer<CampLoot> loot = em.GetBuffer<CampLoot>(e);
                for (int i = 0; i + 1 < d.loot.Count; i += 2) loot.Add(new CampLoot { Item = (Item)d.loot[i], Count = d.loot[i + 1] });
                DynamicBuffer<CampNotice> notices = em.GetBuffer<CampNotice>(e);
                foreach (GameSave.V3 n in d.notices) notices.Add(new CampNotice { Cell = n.I });
            }
            Entity colony = Colony.Ensure(em);
            var counter = new CampCounter { Next = math.max(save.next, em.HasComponent<CampCounter>(colony) ? em.GetComponentData<CampCounter>(colony).Next : 1) };
            if (em.HasComponent<CampCounter>(colony)) em.SetComponentData(colony, counter);
            else em.AddComponentData(colony, counter);
        }
    }
}
