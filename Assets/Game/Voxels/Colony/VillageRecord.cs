using System;
using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>One of the dead in the village's book (H3-4): enough to draw them in a family tree
    /// and to know what they knew (for "learned at home").</summary>
    [InternalBufferCapacity(0)]
    public struct RecordEntry : IBufferElementData
    {
        public int Id;
        public FixedString32Bytes Name;
        public ushort Surname;
        public int ParentA, ParentB;
        /// <summary>Their looks (Villager.VisualLook), for the face.</summary>
        public uint Face;
        public Profession Profession;
        public ushort Titles;
        public VillagerMark Marks;
        public int Day;
        public FixedString128Bytes Cause;
        /// <summary>Experience in each trade at death (indexed by Profession).</summary>
        public FixedList64Bytes<ushort> Experience;
    }

    /// <summary>The village's book of the dead, on the colony, in the order they died.</summary>
    public static class VillageRecord
    {
        public static DynamicBuffer<RecordEntry> Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<RecordEntry>(colony) ? em.GetBuffer<RecordEntry>(colony) : em.AddBuffer<RecordEntry>(colony);
        }

        /// <summary>Into the book, as they were when they died.</summary>
        public static void Add(EntityManager em, Entity v, int day, string cause)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            VillagerLife life = Lives.Life(em, v);
            TradeExperience kept = em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v) : default;
            kept.Set(villager.Profession, villager.Experience);
            var entry = new RecordEntry
            {
                Id = villager.Id, Name = villager.Name, Surname = life.Surname, ParentA = life.ParentA, ParentB = life.ParentB,
                Face = villager.VisualLook, Profession = villager.Profession, Titles = villager.Titles, Marks = villager.Marks,
                Day = day, Experience = kept.ByProfession,
            };
            entry.Cause.CopyFromTruncated(cause ?? "");
            Of(em).Add(entry); // looked up after anything above that could have made the buffer
        }

        public static bool TryGet(EntityManager em, int id, out RecordEntry entry)
        {
            entry = default;
            Entity colony = Colony.Ensure(em);
            if (id == 0 || !em.HasBuffer<RecordEntry>(colony)) return false;
            foreach (RecordEntry e in em.GetBuffer<RecordEntry>(colony))
                if (e.Id == id) { entry = e; return true; }
            return false;
        }

        public static (int, int) ParentsOf(EntityManager em, int id) =>
            TryGet(em, id, out RecordEntry e) ? (e.ParentA, e.ParentB) : (0, 0);

        public static int ExperienceOf(EntityManager em, int id, Profession p) =>
            TryGet(em, id, out RecordEntry e) && (int)p < e.Experience.Length ? e.Experience[(int)p] : 0;

        // ------------------------------------------------------------------ save

        [Serializable]
        public sealed class EntrySave
        {
            public int id, surname, parentA, parentB, profession, titles, marks, day;
            public uint face;
            public string name, cause;
            public List<int> xp = new List<int>();
        }

        public static List<EntrySave> Capture(EntityManager em)
        {
            var list = new List<EntrySave>();
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<RecordEntry>(colony)) return list;
            foreach (RecordEntry e in em.GetBuffer<RecordEntry>(colony))
            {
                var dto = new EntrySave
                {
                    id = e.Id, surname = e.Surname, parentA = e.ParentA, parentB = e.ParentB, profession = (int)e.Profession,
                    titles = e.Titles, marks = (int)e.Marks, day = e.Day, face = e.Face, name = e.Name.ToString(), cause = e.Cause.ToString(),
                };
                foreach (ushort x in e.Experience) dto.xp.Add(x);
                list.Add(dto);
            }
            return list;
        }

        public static void Restore(EntityManager em, List<EntrySave> saved)
        {
            DynamicBuffer<RecordEntry> book = Of(em);
            book.Clear();
            if (saved == null) return;
            foreach (EntrySave dto in saved)
            {
                var e = new RecordEntry
                {
                    Id = dto.id, Surname = (ushort)dto.surname, ParentA = dto.parentA, ParentB = dto.parentB, Profession = (Profession)dto.profession,
                    Titles = (ushort)dto.titles, Marks = (VillagerMark)dto.marks, Day = dto.day, Face = dto.face,
                };
                e.Name.CopyFromTruncated(dto.name ?? "");
                e.Cause.CopyFromTruncated(dto.cause ?? "");
                if (dto.xp != null) foreach (int x in dto.xp) if (e.Experience.Length < e.Experience.Capacity) e.Experience.Add((ushort)x);
                book.Add(e);
                ColonySetup.KeepId(dto.id); // a newcomer never takes a dead villager's id
            }
        }
    }
}
