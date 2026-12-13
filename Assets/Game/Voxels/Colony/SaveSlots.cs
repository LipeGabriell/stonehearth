using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Village
{
    /// <summary>A save the menu can list: which folder, the village's name, its day and people.</summary>
    public struct SaveInfo
    {
        public string Folder;
        /// <summary>The name shown ("Vila do Rio", "Vila do Rio (automático)").</summary>
        public string Name;
        /// <summary>The village's own name: what a manual save of it is called.</summary>
        public string Village;
        public int Day;
        public int People;
        public DateTime Saved;
        public bool Auto;
    }

    /// <summary>
    /// Several named saves, one folder each under the save root, with a small meta.json the menu
    /// reads (name, day, people, when). The autosave takes turns between two folders of its own,
    /// so it never overwrites the player's save. A save from before named saves (the files right
    /// in the root) becomes the save "Vila".
    /// </summary>
    public static class SaveSlots
    {
        [Serializable]
        class MetaDto
        {
            public string name, village;
            public int day, people;
            public string saved;
            public bool auto;
        }

        public const string MetaFile = "meta.json";
        public const string AutoPrefix = "automatico-";

        /// <summary>Where the saves live: persistentDataPath/aconchego.</summary>
        public static string Root => GameSave.Folder;

        /// <summary>A folder name from a village's name: lower case, no accents, dashes.</summary>
        public static string Slug(string name)
        {
            string decomposed = (name ?? "").Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char ch in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }
            string slug = sb.ToString().Trim('-');
            if (slug.Length == 0) slug = "vila";
            if (slug.StartsWith(AutoPrefix, StringComparison.Ordinal)) slug = "v-" + slug;
            return slug.Length > 40 ? slug.Substring(0, 40) : slug;
        }

        public static string FolderFor(string root, string name) => Path.Combine(root, Slug(name));

        /// <summary>A name no save uses yet: the base, or the base with a number ("Vila 2").</summary>
        public static string FreeName(string root, string baseName)
        {
            if (!GameSave.Exists(FolderFor(root, baseName))) return baseName;
            for (int n = 2; ; n++)
            {
                string name = $"{baseName} {n}";
                if (!GameSave.Exists(FolderFor(root, name))) return name;
            }
        }

        /// <summary>Save the village under its name (its own folder).</summary>
        public static string Save(EntityManager em, string root, string name)
        {
            string folder = FolderFor(root, name);
            GameSave.Save(em, folder);
            WriteMeta(em, folder, name, name, auto: false);
            return folder;
        }

        /// <summary>The autosave: into the older of its two folders, never the player's save.</summary>
        public static string SaveAuto(EntityManager em, string root, string village)
        {
            string a = Path.Combine(root, AutoPrefix + "1"), b = Path.Combine(root, AutoPrefix + "2");
            string folder = !GameSave.Exists(a) ? a : !GameSave.Exists(b) ? b
                : (ReadMeta(a)?.Saved ?? DateTime.MinValue) <= (ReadMeta(b)?.Saved ?? DateTime.MinValue) ? a : b;
            GameSave.Save(em, folder);
            WriteMeta(em, folder, $"{village} (automático)", village, auto: true);
            return folder;
        }

        public static void WriteMeta(EntityManager em, string folder, string name, string village, bool auto)
        {
            Entity colony = Colony.Ensure(em);
            int day = em.HasComponent<WorldTime>(colony) ? em.GetComponentData<WorldTime>(colony).Day : 0;
            int people = 0;
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToComponentDataArray<Villager>(Unity.Collections.Allocator.Temp))
                foreach (Villager v in all) if (!v.IsTrader) people++;
            var meta = new MetaDto
            {
                name = name, village = village, day = day, people = people, auto = auto,
                saved = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            };
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, MetaFile), JsonUtility.ToJson(meta));
        }

        public static SaveInfo? ReadMeta(string folder)
        {
            string path = Path.Combine(folder, MetaFile);
            if (!File.Exists(path)) return null;
            MetaDto meta;
            try { meta = JsonUtility.FromJson<MetaDto>(File.ReadAllText(path)); }
            catch (Exception) { return null; }
            if (meta == null) return null;
            DateTime.TryParse(meta.saved, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime saved);
            return new SaveInfo
            {
                Folder = folder, Name = meta.name, Village = string.IsNullOrEmpty(meta.village) ? meta.name : meta.village,
                Day = meta.day, People = meta.people, Saved = saved, Auto = meta.auto,
            };
        }

        /// <summary>Every save under the root, the newest first.</summary>
        public static List<SaveInfo> List(string root)
        {
            Migrate(root);
            var saves = new List<SaveInfo>();
            if (!Directory.Exists(root)) return saves;
            foreach (string folder in Directory.GetDirectories(root))
            {
                if (!GameSave.Exists(folder)) continue;
                SaveInfo info = ReadMeta(folder) ?? new SaveInfo
                {
                    Folder = folder, Name = Path.GetFileName(folder), Village = Path.GetFileName(folder),
                    Saved = File.GetLastWriteTimeUtc(Path.Combine(folder, "colony.json")),
                };
                saves.Add(info);
            }
            saves.Sort((x, y) => y.Saved.CompareTo(x.Saved));
            return saves;
        }

        /// <summary>A save from before named saves (the files right in the root) becomes "Vila".</summary>
        public static void Migrate(string root)
        {
            if (!GameSave.Exists(root)) return;
            string name = FreeName(root, "Vila");
            string folder = FolderFor(root, name);
            Directory.CreateDirectory(folder);
            foreach (string file in new[] { "world.vox", "colony.json" })
                File.Move(Path.Combine(root, file), Path.Combine(folder, file));
            var meta = new MetaDto { name = name, village = name, day = 0, people = 0, auto = false };
            meta.saved = File.GetLastWriteTimeUtc(Path.Combine(folder, "colony.json")).ToString("o", CultureInfo.InvariantCulture);
            File.WriteAllText(Path.Combine(folder, MetaFile), JsonUtility.ToJson(meta));
        }

        /// <summary>Throw a save away (the player asked, from the menu).</summary>
        public static void Delete(string folder)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        // ---------------------------------------------------------------- the four worlds

        /// <summary>Worlds the menu offers, side by side: each holds one village (its saves, manual
        /// and automatic).</summary>
        public const int SlotCount = 4;
        public const string SlotsFile = "slots.json";
        /// <summary>A small picture of the village, taken when it was saved (the menu's card).</summary>
        public const string ThumbFile = "thumb.png";

        [Serializable]
        class SlotsDto
        {
            public string[] villages;
        }

        /// <summary>Which village each world holds ("" for an empty one). The first time, the
        /// villages already saved fill them, newest first, so none is lost from sight.</summary>
        public static string[] Slots(string root)
        {
            string path = Path.Combine(root, SlotsFile);
            var villages = new string[SlotCount];
            for (int i = 0; i < SlotCount; i++) villages[i] = "";
            if (File.Exists(path))
            {
                try
                {
                    SlotsDto dto = JsonUtility.FromJson<SlotsDto>(File.ReadAllText(path));
                    if (dto?.villages != null)
                        for (int i = 0; i < SlotCount && i < dto.villages.Length; i++) villages[i] = dto.villages[i] ?? "";
                    // A village whose saves are all gone frees its world.
                    for (int i = 0; i < SlotCount; i++)
                        if (villages[i].Length > 0 && !Newest(root, villages[i]).HasValue) villages[i] = "";
                    return villages;
                }
                catch (Exception) { }
            }
            int next = 0;
            foreach (SaveInfo save in List(root))
            {
                if (next >= SlotCount) break;
                string v = string.IsNullOrEmpty(save.Village) ? save.Name : save.Village;
                if (Array.IndexOf(villages, v) >= 0) continue;
                villages[next++] = v;
            }
            WriteSlots(root, villages);
            return villages;
        }

        static void WriteSlots(string root, string[] villages)
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, SlotsFile), JsonUtility.ToJson(new SlotsDto { villages = villages }));
        }

        /// <summary>Put a village in a world (or "" to empty it).</summary>
        public static void SetSlot(string root, int index, string village)
        {
            string[] villages = Slots(root);
            villages[index] = village ?? "";
            WriteSlots(root, villages);
        }

        /// <summary>A village saved under a new name stays in its world.</summary>
        public static void RenameInSlots(string root, string from, string to)
        {
            string path = Path.Combine(root, SlotsFile);
            if (!File.Exists(path) || string.IsNullOrEmpty(from) || from == to) return;
            string[] villages = Slots(root);
            int i = Array.IndexOf(villages, from);
            if (i < 0) return;
            villages[i] = to ?? "";
            WriteSlots(root, villages);
        }

        /// <summary>A village's newest save, manual or automatic.</summary>
        public static SaveInfo? Newest(string root, string village)
        {
            foreach (SaveInfo save in List(root)) // newest first
                if ((string.IsNullOrEmpty(save.Village) ? save.Name : save.Village) == village) return save;
            return null;
        }

        /// <summary>What "Continuar" opens: the newest save of any world.</summary>
        public static SaveInfo? Latest(string root)
        {
            SaveInfo? best = null;
            foreach (string village in Slots(root))
            {
                if (village.Length == 0) continue;
                SaveInfo? s = Newest(root, village);
                if (s.HasValue && (!best.HasValue || s.Value.Saved > best.Value.Saved)) best = s;
            }
            return best;
        }

        /// <summary>Throw a whole village away: its saves, manual and automatic.</summary>
        public static void DeleteVillage(string root, string village)
        {
            foreach (SaveInfo save in List(root))
                if ((string.IsNullOrEmpty(save.Village) ? save.Name : save.Village) == village) Delete(save.Folder);
        }
    }
}
