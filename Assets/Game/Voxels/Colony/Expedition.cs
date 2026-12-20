using System;
using System.Collections.Generic;
using System.IO;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Village
{
    /// <summary>
    /// A new expedition (the Stonehearth's re-embark): a city sends up to three
    /// villagers and ten items to found a village elsewhere. The plan waits in a file beside the
    /// saves until the next new game, where the veterans are among the candidates (sure to come if
    /// picked) and the items are in the first stockpile.
    /// </summary>
    public static class Expedition
    {
        public const int MostPeople = 3, MostItems = 10;
        public const string File = "expedicao.json";

        [Serializable] public class Person { public string name; public uint look, face; public int trait, lineage, merit, profession, experience; }
        [Serializable] public class Goods { public int item, count; }
        [Serializable] public class Plan
        {
            public string from;
            public List<Person> people = new List<Person>();
            public List<Goods> items = new List<Goods>();
            public int ItemCount { get { int n = 0; foreach (Goods g in items) n += g.count; return n; } }
        }

        public static bool CanSend(EntityManager em) => TownRanks.Of(em).Rank >= TownRanks.City;

        /// <summary>A plan from chosen villagers and items (at most three people, ten items).</summary>
        public static Plan Make(EntityManager em, IList<Entity> people, IList<(Item item, int count)> items, string from)
        {
            var plan = new Plan { from = from };
            foreach (Entity v in people)
            {
                if (plan.people.Count >= MostPeople) break;
                Villager villager = em.GetComponentData<Villager>(v);
                plan.people.Add(new Person
                {
                    name = villager.Name.ToString(), look = villager.Look, face = villager.Face, trait = (int)villager.Trait,
                    lineage = (int)villager.Lineage, merit = (int)villager.Merit,
                    profession = (int)villager.Profession, experience = villager.Experience,
                });
            }
            int room = MostItems;
            foreach ((Item item, int count) in items)
            {
                int n = Math.Min(count, room);
                if (n <= 0) break;
                plan.items.Add(new Goods { item = (int)item, count = n });
                room -= n;
            }
            return plan;
        }

        public static void Write(string root, Plan plan)
        {
            Directory.CreateDirectory(root);
            System.IO.File.WriteAllText(Path.Combine(root, File), JsonUtility.ToJson(plan));
        }

        /// <summary>The plan waiting for the next new game (null if none); it is used once.</summary>
        public static Plan Take(string root)
        {
            string path = Path.Combine(root, File);
            if (!System.IO.File.Exists(path)) return null;
            Plan plan;
            try { plan = JsonUtility.FromJson<Plan>(System.IO.File.ReadAllText(path)); }
            catch (Exception) { plan = null; }
            System.IO.File.Delete(path);
            return plan;
        }

        public static Plan Peek(string root)
        {
            string path = Path.Combine(root, File);
            if (!System.IO.File.Exists(path)) return null;
            try { return JsonUtility.FromJson<Plan>(System.IO.File.ReadAllText(path)); }
            catch (Exception) { return null; }
        }

        /// <summary>The veterans as embark candidates (first in the list).</summary>
        public static List<ColonySetup.Candidate> Candidates(Plan plan)
        {
            var list = new List<ColonySetup.Candidate>();
            if (plan == null) return list;
            foreach (Person p in plan.people)
                list.Add(new ColonySetup.Candidate
                {
                    Name = p.name, Look = p.look, Face = p.face, Trait = (Trait)p.trait,
                    Lineage = (FamilyTrait)p.lineage, Merit = (VillagerMerit)p.merit,
                    Veteran = true, Profession = (Profession)p.profession, Experience = p.experience,
                });
            return list;
        }

        /// <summary>The items the expedition brought, into the first stockpile.</summary>
        public static void Unpack(DynamicBuffer<StockpileSlot> slots, Plan plan)
        {
            if (plan == null) return;
            foreach (Goods g in plan.items) StockpileOps.Deposit(slots, (Item)g.item, g.count);
        }
    }
}
