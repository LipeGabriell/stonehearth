using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>The numbers of the orc camp (H1-1): its warriors, supply and alert, and its layout.</summary>
    public static partial class CampRules
    {
        /// <summary>Warriors the camp starts with, and the most it grows to.</summary>
        public const int StartWarriors = 4, MostWarriors = 8;
        /// <summary>A new warrior every this many days, while the supply is at least GrowSupply; each costs WarriorCost.</summary>
        public const float GrowEveryDays = 2f, GrowSupply = 50f, WarriorCost = 10f;
        public const float StartSupply = 60f, MostSupply = 100f;
        /// <summary>Supply for each catch the patrol brings in (H1-2).</summary>
        public const float SupplyPerHunt = 6f;
        /// <summary>Supply for each stolen pile that reaches the depot.</summary>
        public const float SupplyPerPile = 10f;
        /// <summary>Supply a band takes when it leaves.</summary>
        public const float SupplyPerBand = 20f;
        /// <summary>Supply lost when the depot burns (H1-3).</summary>
        public const float SupplyBurnt = 50f;
        public const float StartAlert = 40f, MostAlert = 100f;
        /// <summary>Alert gained a day (divided by the stance's RaidSpacing).</summary>
        public const float AlertPerDay = 15f, AlertPerDayChallenging = 20f;
        /// <summary>A patrol that sees a villager alone (once an outing, counted when it is home: H1-2).</summary>
        public const float AlertPerSighting = 5f;
        /// <summary>A work, a road or an outpost this near the camp, once each: seen by the patrol, counted when it is home (H1-2).</summary>
        public const float AlertPerWork = 10f, WorkReach = 40f;
        public const float AlertPerOrcKilled = 8f;
        public const float AlertPerBand = 50f;
        /// <summary>A madeira que os orcs põem no mundo (paliçada, piso do cerco). Não é BlockIds.Log: o tronco
        /// é invisível no terreno, porque quem o desenha é o modelo da árvore.</summary>
        public const ushort Timber = BlockIds.DarkWood;
        public const float AlertPerToll = 30f;
        /// <summary>A band gathers with at least this alert, these warriors and this supply.</summary>
        public const float GatherAlert = 75f, GatherSupply = 20f;
        public const int GatherWarriors = 3;
        /// <summary>Warriors who stay to guard the camp: the band is at most the warriors less these.</summary>
        public const int GuardsLeft = 2;
        /// <summary>The chief goes with every this-many-th band.</summary>
        public const int ChiefEvery = 3;
        /// <summary>Days after the chief dies until a warrior takes its place.</summary>
        public const float NewChiefDays = 6f;

        /// <summary>No way from the camp to the village: it tries again after this many hours.</summary>
        public const float NoRouteRetryHours = 6f;
        /// <summary>The band leaves the road this near the village's banner and walks in (as far as the
        /// old raids started). PROVISIONAL: the walk in the world over natural relief does not reach
        /// far (see the BASE-2 report).</summary>
        public const float EnterVillageReach = 36f;
        /// <summary>Orcs coming home leave the road this near the totem, and are in the camp.</summary>
        public const float EnterCampReach = 4f;

        /// <summary>
        /// F-001 (22/12): os orcs sobem só 2 blocos, como os aldeões, e não escalam paredão. Sem caminho
        /// até a vila, o bando vai até onde a caminhada chega mais perto, a qualquer distância, e de lá
        /// abre caminho no mundo (RaidSystem.Besiege): nenhuma construção do jogador a deixa fora de alcance.
        /// </summary>
        public const float AnyDistance = float.MaxValue;

        // ------------------------------------------------------------------ the ground

        /// <summary>The centre is the free spot nearest the camp's place, at most this far.</summary>
        public const int CenterSearch = 12;
        /// <summary>Chão editado (cavado, aterrado): o centro é o chão mais alto de pé na coluna, a até tantos blocos da altura gerada.</summary>
        public const int EditedGroundSearch = 48;
        /// <summary>One tent for every two warriors, up to four.</summary>
        public const int WarriorsPerTent = 2, MostTents = 4;
        /// <summary>How far round the totem the camp reaches (no border marks it: decided 19/12).</summary>
        public const int CampRadius = 8;
        /// <summary>The depot shows its piles by the supply: none under Scant, one under Plenty, two from it.</summary>
        public const float Scant = 30f, Plenty = 70f;
        /// <summary>The alert reads "calmo" under this ("reunindo" from GatherAlert).</summary>
        public const float Calm = 50f;
        /// <summary>A structure's health when whole (what it takes to bring it down is H1-3's).</summary>
        public const float StructureHealth = 1f;
        /// <summary>How far round the totem the band waits while it gathers.</summary>
        public const int GatherRing = 2;
        /// <summary>A resident walks to another spot this often (seconds).</summary>
        public const float IdleSeconds = 20f;
        /// <summary>A villager this near the totem sees the camp (as far as a villager sees).</summary>
        public const float SeenReach = 22f;

        // ------------------------------------------------------------------ attacking it (H1-3)

        /// <summary>A fighter with food or sleep under this cannot be sent.</summary>
        public const float MinNeedToGo = 0.25f;
        /// <summary>Someone works the objective once no orc stands this near it (blocks).</summary>
        public const float ObjectiveClear = 6f;
        /// <summary>The worker works from this near the structure (blocks, across).</summary>
        public const float WorkerReach = 2.5f;
        /// <summary>Seconds of work: the cage opened, the depot set on fire, the totem brought down.</summary>
        public const float FreeSeconds = 5f, BurnSeconds = 10f, TotemSeconds = 30f;
        /// <summary>Seconds to pull the village's banner out by the totem (H1-4; the chief alive or not).</summary>
        public const float RetakeSeconds = 5f;
        /// <summary>The banner is staked this far from the totem (blocks, towards the village).</summary>
        public const int BannerFromTotem = 2;
        /// <summary>The camp's orcs go for attackers this far beyond the camp (they chase a retreat so far).</summary>
        public const float ChaseBlocks = 20f;
        /// <summary>An attacker goes for an orc this near.</summary>
        public const float AssaultSight = 16f;
        /// <summary>Destroyed, another band settles after so many days (drawn between the two)...</summary>
        public const float ReturnMinDays = 12f, ReturnMaxDays = 18f;
        /// <summary>...at least this far from the old camp, with these numbers and a new chief.</summary>
        public const float NewCampFarFromOld = 40f;
        public const int NewBandWarriors = 3;
        public const float NewBandSupply = 40f, NewBandAlert = 20f;
    }

    public enum CampStructureKind : byte { Totem, Fire, Tent, Depot, Cage }

    /// <summary>A structure of the orc camp, standing on its cell, drawn with its model (it puts no
    /// block in the world). H1-3: the work done on it by an attacker (seconds), and the depot burnt.</summary>
    public struct CampStructure : IComponentData
    {
        /// <summary>O acampamento de que é.</summary>
        public int CampId;
        public CampStructureKind Kind;
        public int3 Cell;
        public float Health;
        /// <summary>A tent's place in the layout; the depot's piles shown (0 to 2).</summary>
        public int Slot, Level;
        /// <summary>Seconds of an attacker's work on it towards the objective (H1-3), kept when interrupted.</summary>
        public float Work;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)] public bool Burnt;
    }

    /// <summary>What is left of a destroyed camp's structure (H1-3): it stays where it stood, the
    /// totem fallen. Not a structure of any camp any more.</summary>
    public struct CampRuin : IComponentData
    {
        public CampStructureKind Kind;
        public int3 Cell;
        public int Slot, Level;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)] public bool Burnt;
        /// <summary>Which way it faced (the totem: the way it fell), in quarter turns.</summary>
        public int Facing;
    }

    /// <summary>Loot kept in the camp's depot, item by item (on the camp).</summary>
    [InternalBufferCapacity(0)]
    public struct CampLoot : IBufferElementData
    {
        public Item Item;
        public int Count;
    }

    /// <summary>Works, roads and outposts the camp has already noticed (on the camp).</summary>
    [InternalBufferCapacity(0)]
    public struct CampNotice : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>An orc in the camp: by day among the tents, at night round the fire. Its spot
    /// changes now and then.</summary>
    public struct AtCamp : IComponentData
    {
        public int3 Spot;
        public double NextAt;
    }

    /// <summary>An orc of the band the camp sent out: gathering at the totem (still AtCamp), on the
    /// road, in the village, or on its way home.</summary>
    public struct Warband : IComponentData { }

    /// <summary>The orc camp's life: warriors, supply, alert, the band and what comes home.</summary>
    public static partial class OrcCamps
    {
        /// <summary>A fresh camp at a place: its starting numbers.</summary>
        public static OrcCamp Founded(int2 location, double now) => new OrcCamp
        {
            Clan = ClanRules.First, Location = location, Warriors = CampRules.StartWarriors, Supply = CampRules.StartSupply, Alert = CampRules.StartAlert,
            ChiefAlive = true, GrowAt = now + CampRules.GrowEveryDays * WorldTime.DayLength, Started = true,
        };

        public static void AddAlert(ref OrcCamp camp, float amount) => camp.Alert = math.clamp(camp.Alert + amount, 0f, CampRules.MostAlert);
        public static void AddSupply(ref OrcCamp camp, float amount) => camp.Supply = math.clamp(camp.Supply + amount, 0f, CampTiers.MostSupply(camp.Tier));

        /// <summary>An orc of a camp (0: the front one) fell, anywhere: one warrior less, or the chief gone until a warrior takes over; the camp grows more alert.</summary>
        public static void Fallen(EntityManager em, RaiderKind kind, double now, int campId = 0)
        {
            if (!Of(em, campId, out Entity entity, out OrcCamp camp)) return;
            if (kind == RaiderKind.Chief)
            {
                camp.ChiefAlive = false;
                camp.ChiefBackAt = now + CampRules.NewChiefDays * WorldTime.DayLength;
            }
            else camp.Warriors = math.max(0, camp.Warriors - 1);
            AddAlert(ref camp, CampRules.AlertPerOrcKilled);
            em.SetComponentData(entity, camp);
        }

        /// <summary>Tents standing for so many warriors.</summary>
        public static int Tents(int warriors, CampTier tier = CampTier.Small) => math.min(CampTiers.MostTents(tier), (warriors + CampRules.WarriorsPerTent - 1) / CampRules.WarriorsPerTent);

        /// <summary>The depot's piles for a supply: 0, 1 or 2.</summary>
        public static int Piles(float supply) => supply < CampRules.Scant ? 0 : supply < CampRules.Plenty ? 1 : 2;

        /// <summary>A structure of a camp (0: the front one).</summary>
        public static bool Structure(EntityManager em, CampStructureKind kind, out CampStructure found, int campId = 0)
        {
            found = default;
            campId = IdOf(em, campId);
            using var q = em.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToComponentDataArray<CampStructure>(Allocator.Temp);
            foreach (CampStructure s in all)
                if (s.Kind == kind && s.CampId == campId) { found = s; return true; }
            return false;
        }

        /// <summary>The quarter turn that faces a model's front (its +z) from a cell towards a spot.</summary>
        public static int Facing(int3 from, float2 towards)
        {
            float2 d = towards - (float2)from.xz;
            if (math.lengthsq(d) < 1e-4f) return 0;
            return math.abs(d.x) > math.abs(d.y) ? (d.x > 0 ? 1 : 3) : (d.y > 0 ? 0 : 2);
        }

        /// <summary>How far (blocks, across) a structure's model reaches from its cell: what nobody stands inside.</summary>
        public static float Reach(CampStructureKind kind) => kind switch
        {
            CampStructureKind.Tent => 1.3f,
            CampStructureKind.Depot => 1.1f,
            CampStructureKind.Fire => 0.8f,
            _ => 0.5f, // the totem's post; the cage is stood in by its captives
        };

        /// <summary>Is a cell inside a structure's model?</summary>
        public static bool OnAStructure(EntityManager em, int3 cell)
        {
            using var q = em.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToComponentDataArray<CampStructure>(Allocator.Temp);
            foreach (CampStructure s in all)
            {
                if (s.Kind == CampStructureKind.Cage) continue;
                float2 d = math.abs((float2)(cell.xz - s.Cell.xz));
                if (math.cmax(d) <= Reach(s.Kind) && math.abs(cell.y - s.Cell.y) <= 2) return true;
            }
            return false;
        }

        /// <summary>Where a captive stands in the cage (the camp's centre without one).</summary>
        public static int3 CageCell(EntityManager em, int campId = 0)
        {
            if (Structure(em, CampStructureKind.Cage, out CampStructure cage, campId)) return cage.Cell;
            return Of(em, campId, out _, out OrcCamp camp) ? camp.Center : int3.zero;
        }

        /// <summary>Alguém fica preso no acampamento, com o prazo contado daqui (CampRules.CaptiveHours). As horas do prazo.</summary>
        public static int Hold(EntityManager em, Entity v, double now, int campId = 0)
        {
            float hours = Of(em, campId, out _, out OrcCamp camp) ? CampRules.CaptiveHours(em, camp) : Combat.CaptiveDays * 24f;
            var held = new Captive { AtCamp = true, CampId = IdOf(em, campId), KillAt = now + hours * WorldTime.DayLength / 24.0 };
            if (em.HasComponent<Captive>(v)) em.SetComponentData(v, held);
            else em.AddComponentData(v, held);
            return (int)math.round(hours);
        }

        /// <summary>What the depot keeps, item by item.</summary>
        public static int LootOf(EntityManager em, Item item, int campId = 0)
        {
            if (!Of(em, campId, out Entity entity, out _)) return 0;
            int n = 0;
            foreach (CampLoot l in em.GetBuffer<CampLoot>(entity)) if (l.Item == item) n += l.Count;
            return n;
        }

        /// <summary>Loot into the depot (what a patrol orc brings home, H1-2).</summary>
        public static void Keep(EntityManager em, Item item, int count, int campId = 0) => Store(em, item, count, campId);

        static void Store(EntityManager em, Item item, int count, int campId)
        {
            if (!Of(em, campId, out Entity entity, out _)) return;
            DynamicBuffer<CampLoot> loot = em.GetBuffer<CampLoot>(entity);
            for (int i = 0; i < loot.Length; i++)
            {
                if (loot[i].Item != item) continue;
                CampLoot l = loot[i];
                l.Count += count;
                loot[i] = l;
                return;
            }
            loot.Add(new CampLoot { Item = item, Count = count });
        }

        /// <summary>
        /// An orc of the band is home: what it carries is the camp's supply (a pile's worth) and
        /// goes into the depot; a villager it carries goes into the cage, the time to ransom them
        /// counted from now; and it is one of the camp's again.
        /// </summary>
        public static void Enter(EntityManager em, Entity orc, double now)
        {
            Raider r = em.GetComponentData<Raider>(orc);
            if (em.HasComponent<Warband>(orc) && (r.LootCount > 0 || r.Carrying != Entity.Null)) BandTook(em, r.CampId);
            if (Of(em, r.CampId, out Entity entity, out OrcCamp camp) && r.LootCount > 0)
            {
                AddSupply(ref camp, CampRules.SupplyPerPile);
                em.SetComponentData(entity, camp);
                Store(em, r.Loot, r.LootCount, r.CampId);
            }
            r.LootCount = 0;
            if (r.Carrying != Entity.Null && em.Exists(r.Carrying) && em.HasComponent<Captive>(r.Carrying))
            {
                Entity v = r.Carrying;
                int3 cage = CageCell(em, r.CampId);
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Position = VillagerBody.Centre(cage);
                em.SetComponentData(v, b);
                int hours = Hold(em, v, now, r.CampId);
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} está na jaula do acampamento orc! Pague o resgate ({Defense.Ransom(em, v)} moedas) ou mande lutadores. Quem não for salvo em {hours} horas morre.", MessageKind.Danger, null, v);
            }
            r.Carrying = Entity.Null;
            r.State = RaiderState.Approach;
            r.HasPath = false;
            r.Prey = Entity.Null;
            r.Hunting = false;
            em.SetComponentData(orc, r);
            em.GetBuffer<RaiderStep>(orc).Clear();
            if (em.HasComponent<Warband>(orc)) em.RemoveComponent<Warband>(orc);
            if (em.HasComponent<PostRaider>(orc)) em.RemoveComponent<PostRaider>(orc); // H2-4
            if (!em.HasComponent<AtCamp>(orc)) em.AddComponentData(orc, new AtCamp { Spot = r.Feet, NextAt = now });
        }

        /// <summary>Is this orc at the camp (living there, or gathering at the totem)?</summary>
        public static bool AtHome(EntityManager em, Entity orc) => em.HasComponent<AtCamp>(orc);

        /// <summary>The band out (not at the camp): one camp's, or (0) whoever is out.</summary>
        public static List<Entity> BandOut(EntityManager em, int campId = 0)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Warband>(), ComponentType.Exclude<AtCamp>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (campId == 0 || Same(em, em.GetComponentData<Raider>(e).CampId, campId)) list.Add(e);
            return list;
        }

        /// <summary>The camp's state as words, for the defence strip: warriors (exact only when seen
        /// within the last day), supply and alert in three bands each.</summary>
        public static string Summary(EntityManager em, double now)
        {
            if (!Has(em, out _, out OrcCamp camp) || !camp.Built) return null;
            string warriors = camp.SeenAt > 0 && now - camp.SeenAt <= WorldTime.DayLength
                ? $"{camp.SeenWarriors} {(camp.SeenWarriors == 1 ? "guerreiro" : "guerreiros")}"
                : camp.SeenAt > 0 ? $"cerca de {camp.SeenWarriors} guerreiros" : "guerreiros: ?";
            string supply = camp.Supply < CampRules.Scant ? "escasso" : camp.Supply >= CampRules.Plenty ? "farto" : "justo";
            string alert = camp.Alert < CampRules.Calm ? "calmo" : camp.Alert >= CampRules.GatherAlert ? "reunindo" : "atento";
            string who = OrcPatrols.Status(em, camp.CampId);
            return $"Acampamento: {warriors}, suprimento {supply}, alerta {alert}{(who != null ? ", " + who : "")}.";
        }
    }
}
