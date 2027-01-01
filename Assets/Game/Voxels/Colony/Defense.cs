using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>How hard the world is (chosen on a new game). Peaceful: no raids at all.</summary>
    public enum Difficulty : byte { Normal, Peaceful, Challenging }

    /// <summary>What the fighters do: hold round the rally point, chase raiders, or fall back.</summary>
    public enum Stance : byte { Defensive, Aggressive, Retreat }

    /// <summary>The village's defence settings, on the colony.</summary>
    public struct DefenseRules : IComponentData
    {
        public Difficulty Difficulty;
        public Stance Stance;
        /// <summary>Where the fighters gather (the banner when unset).</summary>
        public int3 Rally;
        public bool HasRally;
        /// <summary>The village alert: everyone who does not fight goes under a roof.</summary>
        public bool Alert;
    }

    /// <summary>O ponto de reunião marcado pelo jogador num posto ou numa cidade (sem ele, o marco): no assentamento, BASE-3.</summary>
    public struct SettlementRally : IComponentData
    {
        public int3 At;
    }

    /// <summary>Where the camp's band is: none out, gathering at the totem, or out (on the road, in the village, coming home).</summary>
    public enum BandPhase : byte { None, Gathering, Out }

    /// <summary>
    /// An orc camp (H1-1; EXTRA-11: an entity of its own, with its clan and number; see OrcCamps.All): a place with warriors, supply and alert
    /// (see <see cref="CampRules"/>). When the alert is high enough and there are warriors and
    /// supply for it, a band gathers at the totem and walks to the village; whoever comes back
    /// brings the loot and the captives home.
    /// </summary>
    public struct OrcCamp : IComponentData
    {
        /// <summary>O número dele (crescente, no save) e o clã.</summary>
        public int CampId;
        public ClanId Clan;
        /// <summary>O acampamento de frente: um por vez, o único perto da vila e o único sempre vivo.</summary>
        public bool Front;
        /// <summary>Longe da vila (o do clã que migrou): nunca é o de frente.</summary>
        public bool Far;
        /// <summary>Longe e sem ninguém por perto, é conta por hora: quando foi a última.</summary>
        public double LastAt;
        /// <summary>Longe, mas com o chão carregado para mandar um bando e recebê-lo de volta; e desde quando.</summary>
        public bool Awake;
        /// <summary>Longe, com o chão carregado por alguém (olhado uma vez por segundo; não vai no save).</summary>
        public bool Near;
        public double AwakeAt;
        /// <summary>O bando que está fora: quantos saíram, quantos caíram e se já levou algo.</summary>
        public int BandSize, BandLost;
        public bool BandTook;
        /// <summary>Bandos contra a vila desde o último com o chefe.</summary>
        public int SinceChief;
        /// <summary>Quando ele mandou o último ataque grande: com o alerta empatado, vai quem não vai há mais tempo.</summary>
        public double BigAt;
        /// <summary>O tamanho (EXTRA-11, 5.1), a obra em curso (0: nenhuma) e o próximo dia a contar.</summary>
        public CampTier Tier;
        public double WorkEnds, DayAt;
        /// <summary>Dias seguidos cheio, e dias seguidos quase sem gente.</summary>
        public int FullFor, LowFor;
        /// <summary>A última vez que o depósito queimou, e de que tamanho é a paliçada que está no chão.</summary>
        public double BurntAt;
        public CampTier Fence;
        public int Radius => CampTiers.Radius(Tier);
        public int2 Location;
        /// <summary>The totem's cell, once the camp stands on the ground.</summary>
        public int3 Center;
        /// <summary>O ponto de ronda no caminho até a vila (CampRules.BeatOf; zero: o próprio acampamento).</summary>
        public int3 Beat;
        /// <summary>Bands launched (the camp learns from them: Combat.Strength).</summary>
        public int Raids;
        public int Warriors;
        public float Supply, Alert;
        public bool ChiefAlive;
        /// <summary>The chief dead: when a warrior takes its place.</summary>
        public double ChiefBackAt;
        /// <summary>When the camp next looks at growing a warrior.</summary>
        public double GrowAt;
        public BandPhase Band;
        /// <summary>When the gathering band leaves.</summary>
        public double DepartAt;
        /// <summary>The band out has reached the village (its warning is over).</summary>
        public bool BandArrived;
        /// <summary>No way to the village was found: not before then.</summary>
        public double RetryAt;
        /// <summary>The last time a villager saw the camp, and how many warriors it had then.</summary>
        public double SeenAt;
        public int SeenWarriors;
        /// <summary>Who saw it then (Villager.Id; 0: nobody known), for the camp's sheet.</summary>
        public int SeenBy;
        public bool Built;
        public bool RequestedLoad;
        /// <summary>Destroyed (H1-3): no camp now; another band settles elsewhere at ReturnAt.</summary>
        public bool Cleared;
        public double ReturnAt;
        /// <summary>The numbers were set (a camp made in a test without them stays as it was given).</summary>
        public bool Started;
    }

    /// <summary>Set on the colony when raiders overrun and capture the banner: game over.</summary>
    public struct ColonyDefeat : IComponentData
    {
        public double At;
    }

    /// <summary>A band gathering or on its way: when it should reach the village, how many, and whether the chief comes.</summary>
    public struct RaidWarning : IComponentData
    {
        /// <summary>De que acampamento vem (0: de nenhum).</summary>
        public int CampId;
        public double ArriveAt;
        public int Strength;
        public bool Chief;
    }

    /// <summary>The orcs: raiders steal and knock down whoever is in their way, climbers and
    /// diggers get through walls, the chief is tough, and the captor (sequestrador) carries a
    /// fallen villager off to the camp.</summary>
    public enum RaiderKind : byte { Raider, Climber, Digger, Chief, Captor }
    public enum RaiderState : byte { Approach, Flee, Gone }

    /// <summary>An orc raider: walks to a stockpile, takes what it can carry and runs for the edge.
    /// Knocked down by the guards, it drops what it took and runs.</summary>
    public struct Raider : IComponentData
    {
        /// <summary>O acampamento de onde é (0: o de frente). Patrulha, batedor, bando, guarnição: todos são dele.</summary>
        public int CampId;
        public RaiderKind Kind;
        public RaiderState State;
        public float3 Position;
        public float Heading;
        public float Health, MaxHealth;
        public int3 Home;
        public Item Loot;
        public int LootCount;
        public double StunnedUntil;
        public float WorkTimer;
        public float Stride, CaptureSeconds;
        /// <summary>A shut door or gate in its way that it walks up to and forces.</summary>
        public int3 Gate;
        public bool HasGate;
        public float ForceTimer;
        public double SmashAt;
        public bool Moving;
        public double StrikeUntil;
        public int Next;
        public bool HasPath;
        public double RepathAt;
        /// <summary>A fallen villager it is going for (to finish off, or the captor to carry away).</summary>
        public Entity Prey;
        /// <summary>The villager the captor is carrying off.</summary>
        public Entity Carrying;
        /// <summary>Its steps lead to the prey (not to a pile or home).</summary>
        public bool Hunting;
        /// <summary>The fighter who struck it last (the deed is theirs when it falls).</summary>
        public Entity StruckBy;
        public double PreyRetryAt;
        /// <summary>O cerco em que trabalha (RaidSystem.Besiege; 0: nenhum). Não vai ao save.</summary>
        public int Siege;
        /// <summary>Caiu para uma fera, e não para a vila: sem mérito, troféu nem favor. Não vai ao save.</summary>
        public bool FellToABeast;
        /// <summary>Há quantos segundos quer andar e tem alguém na frente (BodySpace). Não vai ao save.</summary>
        public float Held;

        public int3 Feet => (int3)math.floor(Position + new float3(0f, 0.01f, 0f));
    }

    [InternalBufferCapacity(0)]
    public struct RaiderStep : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>As escadas e os pisos que os invasores puseram. Acabado o ataque, o que fecha um caminho pronto fica
    /// (M-067: o jogador desmonta se quiser), e o que ficou pela metade sai.</summary>
    [InternalBufferCapacity(0)]
    public struct RaidEdit : IBufferElementData
    {
        public int3 Voxel;
        /// <summary>É de um caminho que ficou pronto.</summary>
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)] public bool Kept;
    }

    /// <summary>A villager who fell in a fight: lies there wounded. Treated in time (by the healer,
    /// or anyone with a bandage) they get up; untreated by DiesAt, they die. An orc standing over
    /// them with nobody defending them finishes them off.</summary>
    public struct KnockedOut : IComponentData
    {
        public double DiesAt;
        /// <summary>Seconds an orc has spent finishing them off.</summary>
        public float Finishing;
    }

    /// <summary>A villager carried off by a captor orc: while carried (Carrier set) they go where it
    /// goes; at the camp they wait to be ransomed or rescued, and are killed at KillAt.</summary>
    public struct Captive : IComponentData
    {
        /// <summary>O acampamento em cuja jaula está.</summary>
        public int CampId;
        public Entity Carrier;
        public double KillAt;
        public bool AtCamp;
        public bool Warned;
    }

    /// <summary>A placed piece raiders broke: unbuilt again until a villager mends it with a log,
    /// which nobody does while raiders are about.</summary>
    public struct Broken : IComponentData { }

    public static class Wreckage
    {
        public static bool Breakable(PartKind kind) =>
            kind is PartKind.Door or PartKind.Gate or PartKind.Bed or PartKind.Table or PartKind.SideTable or PartKind.Chair
            // H2-6: o suporte de armas (as armas caem no chão) e as máquinas de cerco (só o Engenheiro conserta).
            or PartKind.WeaponRack or PartKind.Ballista or PartKind.Catapult or PartKind.MayorDesk; // H3-1: a mesa quebrada para o despacho

        public static bool Break(EntityManager em, Entity part)
        {
            if (!em.Exists(part) || !em.HasComponent<MechanicalPart>(part)) return false;
            if (!Breakable(em.GetComponentData<MechanicalPart>(part).Kind) || !MechanicsSystem.IsBuilt(em, part)) return false;
            if (em.GetComponentData<MechanicalPart>(part).Kind == PartKind.WeaponRack) Militia.Spill(em, part);
            var mend = new ObjectBuild { Built = false, Cost1 = Item.Log, Need1 = 1 };
            if (em.HasComponent<ObjectBuild>(part)) em.SetComponentData(part, mend);
            else em.AddComponentData(part, mend);
            if (!em.HasComponent<Broken>(part)) em.AddComponent<Broken>(part);
            return true;
        }

        /// <summary>Is mending held back? Nothing is mended while raiders are about.</summary>
        public static bool Waits(EntityManager em, Entity part) => em.HasComponent<Broken>(part) && Defense.RaidersAround(em);

        public static void Mended(EntityManager em, Entity part)
        {
            if (em.HasComponent<Broken>(part)) em.RemoveComponent<Broken>(part);
            SyncBarriers(em);
        }

        /// <summary>Doors and gates that stand whole bar the raiders' way; broken or unfinished ones do not.</summary>
        public static void SyncBarriers(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicsState));
            if (q.IsEmpty) return;
            MechanicsState state = q.GetSingleton<MechanicsState>();
            state.Barriers.Clear();
            using var parts = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = parts.ToEntityArray(Allocator.Temp);
            var cells = new NativeList<int3>(16, Allocator.Temp);
            foreach (Entity e in all)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (!PartCatalog.Bars(p.Kind) || !MechanicsSystem.IsBuilt(em, e)) continue;
                cells.Clear();
                PartCatalog.PassableCells(p.Kind, p.Anchor, p.Orientation, cells);
                foreach (int3 cell in cells) if (state.Passable.Contains(cell)) state.Barriers.Add(cell);
            }
            cells.Dispose();
        }
    }

    /// <summary>What a fighter wears (from the smith): each piece makes them harder to knock down.</summary>
    public struct Equipment : IComponentData
    {
        public bool Helmet;
        public bool Vest;
        /// <summary>H4-3: o casaco de pele (no lugar do colete: protege do frio, não é armadura).</summary>
        public bool Coat;
        /// <summary>H4-6: o traje de salamandra (no lugar do colete ou do casaco): o calor do vulcão não pesa.</summary>
        public bool Suit;
        /// <summary>H4-6: a armadura de escamas de dragão (defesa +3; o calor e o sopro pela metade).</summary>
        public bool Scales;
        /// <summary>H4-5: o arco longo do arqueiro (alcance +2 sobre o arco, sem a besta).</summary>
        public bool Longbow;
        /// <summary>H4-4: a máscara de ervas (Miasma pela metade na mancha) e os dias de uso que restam.</summary>
        public bool Mask;
        public float MaskLeft;
        /// <summary>H4-4: o colete de escamas (no lugar do acolchoado): armadura +1,25 e Miasma 25% mais lento.</summary>
        public bool ScaleVest;
        /// <summary>H4-7: a lâmina estelar do Guarda (ataque 6,5); não se gasta.</summary>
        public bool StarBlade;
        /// <summary>H4-6: a espada de aço negro do Guarda (ataque 5,5), no lugar da de ferro.</summary>
        public bool BlackSword;
        /// <summary>H4-6: a flecha de obsidiana do Arqueiro (+1 de ataque): gasta no ataque de vila em que lutou.</summary>
        public bool ObsidianArrow;
    }

    /// <summary>The numbers of the fights.</summary>
    public static class Combat
    {
        public const float MeleeReach = 1.7f;
        /// <summary>Quem luta de perto para de andar a tanto do inimigo: corpo com corpo, sem um entrar no outro, e ao alcance do golpe.</summary>
        public const float StandReach = 1.62f;
        /// <summary>An orc with a guard (not an archer) this close stops to fight instead of walking on.</summary>
        public const float HoldReach = 2.6f;
        public const float BowReach = 7f;
        /// <summary>H4-5: o arco longo alcança tanto a mais que o arco.</summary>
        public const float LongbowBonus = 2f;

        /// <summary>Fights from a distance (the bow) rather than in melee. The sling is the militia's (H2-6, MilitiaRules).</summary>
        public static bool Ranged(Profession p) => p == Profession.Archer;
        /// <summary>The crossbow reaches further than the bow.</summary>
        public const float CrossbowReach = 9f;

        /// <summary>How far a fighter of this trade hits from.</summary>
        public static float Reach(Profession p, bool better) => better && p == Profession.Archer ? CrossbowReach : Reach(p);
        public static float Reach(Profession p) => p == Profession.Archer ? BowReach : MeleeReach;

        /// <summary>H2-6: luta (de ofício, ou miliciano armado e convocado).</summary>
        public static bool Fighter(EntityManager em, Entity v) =>
            Professions.Fights(em.GetComponentData<Villager>(v).Profession) || Militia.Fights(em, v) || Druids.Fights(em, v);

        /// <summary>H2-6: à distância, alcance e ataque de um lutador: os do ofício, ou os da arma de milícia.</summary>
        // H4-5: o Druida em forma de lobo ou urso luta de perto, com o ataque da forma (Druids).
        public static bool RangedOf(EntityManager em, Entity v, Profession p) =>
            Professions.Fights(p) ? Ranged(p) : !Druids.Fights(em, v) && Militia.Ranged(Militia.Of(em, v).Weapon);

        public static float ReachOf(EntityManager em, Entity v, Profession p, bool better) =>
            Professions.Fights(p) ? Reach(p, better) : Druids.Fights(em, v) ? MeleeReach : Militia.Reach(Militia.Of(em, v).Weapon);

        public static float AttackOf(EntityManager em, Entity v, Profession p, bool better) =>
            Professions.Fights(p) ? Armed(em, v, p, better)
            : Druids.Fights(em, v) ? Druids.Attack(em, v, p, better) : Militia.Attack(em, v);

        /// <summary>O ataque do ofício com a arma que ele tem: a lâmina estelar (H4-7) ou a espada de aço negro
        /// (H4-6). A conta de toda luta: isto, vezes a qualidade da arma (Pieces.GearFactor), mais o que soma
        /// (ArrowBonus, óleo, traços).</summary>
        public static float Armed(Profession p, bool better, in Equipment gear) =>
            p == Profession.Guard && gear.StarBlade ? WorldEventRules.StarBladeAttack
            : p == Profession.Guard && gear.BlackSword ? VolcanoRecipes.BlackSwordAttack
            : Attack(p, better);

        /// <summary>A lâmina que o Guarda usa no lugar da espada (default: a do ofício).</summary>
        public static Item BladeOf(Profession p, in Equipment gear) =>
            p != Profession.Guard ? default : gear.StarBlade ? Item.StarBlade : gear.BlackSword ? Item.BlackSword : default;

        /// <summary>H4-6: o que a flecha de obsidiana soma ao ataque do Arqueiro.</summary>
        public static float ArrowBonus(Profession p, in Equipment gear) => p == Profession.Archer && gear.ObsidianArrow ? VolcanoRecipes.ArrowAttack : 0f;

        public static float ArrowBonus(EntityManager em, Entity v) =>
            em.HasComponent<Equipment>(v) ? ArrowBonus(em.GetComponentData<Villager>(v).Profession, em.GetComponentData<Equipment>(v)) : 0f;

        public static float Armed(EntityManager em, Entity v, Profession p, bool better) =>
            Armed(p, better, em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default);

        /// <summary>Tem lâmina melhor que a espada de ferro (não vai buscar a de ferro).</summary>
        public static bool HasBlade(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Equipment>(v)) return false;
            Equipment gear = em.GetComponentData<Equipment>(v);
            return (gear.BlackSword || gear.StarBlade) && em.GetComponentData<Villager>(v).Profession == Profession.Guard;
        }

        /// <summary>H4-6: o ataque à vila acabou: quem lutou com a flecha de obsidiana gastou uma.</summary>
        public static void SpendArrow(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Equipment>(v)) return;
            Equipment gear = em.GetComponentData<Equipment>(v);
            if (!gear.ObsidianArrow || em.GetComponentData<Villager>(v).Profession != Profession.Archer) return;
            gear.ObsidianArrow = false;
            em.SetComponentData(v, gear);
        }

        /// <summary>The siege engines: how far they reach (the catapult also not too near) and how hard they hit.</summary>
        public static float EngineReach(PartKind kind) => kind == PartKind.Catapult ? 16f : 12f;
        public static float EngineMinReach(PartKind kind) => kind == PartKind.Catapult ? 4f : 0f;
        public static float EngineAttack(PartKind kind) => kind == PartKind.Catapult ? 3.5f : 4f;
        /// <summary>How long someone who fell lasts untreated (half a day).</summary>
        public const float BleedOutDays = 0.5f;
        /// <summary>Seconds an orc needs over an undefended fallen villager to kill them.</summary>
        public const float FinishSeconds = 5f;
        /// <summary>A fighter this close counts as defending a fallen villager.</summary>
        public const float DefendRadius = 6f;
        /// <summary>How far an orc looks for an undefended fallen villager to finish off.</summary>
        public const float PreyRadius = 12f;
        public const float PickUpSeconds = 2f;
        /// <summary>Days the orcs keep a captive before killing them.</summary>
        public const float CaptiveDays = 1.5f;
        public const int RansomCoins = 90;
        public const float RaiderSpeed = 3.2f;
        /// <summary>Hours of warning before a raid (more with a lookout on watch, up to three times).</summary>
        public const float WarningHours = 6f;

        // ------------------------------------------------------------------ the banner (H1-4)

        /// <summary>The capture meter (on the colony): full at this many seconds.</summary>
        public const float BannerCaptureSeconds = 30f;
        /// <summary>Who stands this near the banner counts for the meter (blocks)...</summary>
        public const float CaptureReach = 4f;
        /// <summary>...and the chief takes it only from this near.</summary>
        public const float ChiefAtBanner = 2f;
        /// <summary>The meter a second: up with the chief alone at the banner, down with only defenders (or nobody) by it.</summary>
        public const float CaptureUp = 1f, CaptureDown = 2f;
        /// <summary>The chief this near the banner is in the village (the warning, once).</summary>
        public const float ChiefInVillage = 30f;
        /// <summary>The meter is said in the log at these shares of it.</summary>
        public const float CaptureHalf = 0.5f, CaptureMost = 0.8f;
        /// <summary>Normal: days from the banner reaching the camp until the village falls.</summary>
        public const float BannerDays = 10f;
        /// <summary>Days on the ground with nobody picking it up: it is found and back in its place.</summary>
        public const float BannerGroundDays = 1f;
        /// <summary>Seconds to pick the banner up from the ground, and to raise it in its place.</summary>
        public const float BannerPickUpSeconds = 1f, BannerRaiseSeconds = 10f;
        /// <summary>A villager goes for the banner on the ground this near its place (farther: the day's wait brings it back).</summary>
        public const float BannerFetchReach = 48f;
        /// <summary>Everyone's mood while the banner is out ("A vila perdeu o estandarte").</summary>
        public const sbyte LostBannerMood = -15;
        /// <summary>The camp's alert does not go below this while the banner is out.</summary>
        public const float LostBannerAlert = 50f;

        public static float Attack(Profession p, bool ironSword = false) => p switch
        {
            Profession.Guard => ironSword ? 4.5f : 3f,
            Profession.Archer => ironSword ? 2.5f : 2f,
            Profession.Knight => 2f,
            _ => 0f,
        };

        /// <summary>How well someone stands blows: armour and the knight's shield on top of their trade.</summary>
        public static float Defense(Profession p, in Equipment gear) =>
            (p == Profession.Knight ? 3f : p == Profession.Guard ? 1.5f : 1f) + (gear.Helmet ? 1.5f : 0f) + (gear.Vest ? 0.75f : 0f)
            + (gear.Scales ? DragonRules.ScaleDefense : 0f) // H4-6
            + (gear.ScaleVest ? Hearth.Voxels.SwampRules.ScaleVestDefense : 0f); // H4-4

        public static float RaiderAttack(RaiderKind k) => k == RaiderKind.Chief ? 3f : k == RaiderKind.Captor ? 1.5f : 2f;
        public static float RaiderDefense(RaiderKind k) => k == RaiderKind.Chief ? 2f : k == RaiderKind.Captor ? 1.5f : 1f;
        public static float RaiderHealth(RaiderKind k) => k == RaiderKind.Chief ? 60f : k == RaiderKind.Captor ? 30f : 24f;

        /// <summary>Is there a clear line from a fighter's eyes to a raider's chest? Walls, ground and
        /// roofs in between block blows and shots alike.</summary>
        public static bool Sees(ref VoxelReader world, float3 fighter, float3 raider)
        {
            float3 from = fighter + new float3(0f, 2.2f, 0f), to = raider + new float3(0f, 1.5f, 0f);
            int steps = (int)math.ceil(math.distance(from, to) * 2f);
            for (int i = 1; i < steps; i++)
                if (world.IsSolid((int3)math.floor(math.lerp(from, to, i / (float)steps)))) return false;
            return true;
        }

        /// <summary>Damage a second from an attack on a defence.</summary>
        public static float Hit(float attack, float defense) => attack * 2f / (1f + defense);

        /// <summary>Health a villager loses a second to an orc's blows (health runs 0 to 1): a
        /// sturdy villager lasts longer. A guard stands a common orc for about a quarter minute,
        /// and beats it in a few seconds.</summary>
        public static float WoundRate(float attack, float defense, int stamina) => Hit(attack, defense) / (math.max(1, stamina) * WoundSpan);

        /// <summary>Stretches a villager's health over a fight: an average guard holds a common orc for
        /// some twenty seconds and takes eight to bring it down, so one guard is good for two orcs, not six.</summary>
        public const float WoundSpan = 1.2f;

        /// <summary>What each block of height over its target adds to a bow's or sling's reach, and the most it adds.</summary>
        public const float ReachPerBlockOfHeight = 0.5f, MostReachFromHeight = 4f;

        /// <summary>The camp learns from raids it has launched. Civilian growth does not raise danger.</summary>
        public static int Strength(int raids, Difficulty d)
        {
            int s = 1 + raids / 2;
            if (d == Difficulty.Challenging) s = (int)math.ceil(s * 1.5f);
            return math.clamp(s, 1, d == Difficulty.Challenging ? 9 : 6);
        }

        /// <summary>Segundos que um orc comum leva para abrir uma camada na altura do corpo (22/12, medidos
        /// para um bando sem escavador): madeira e palha, terra e areia, e o resto como pedra.</summary>
        public static float BreachSeconds(ushort block) =>
            Lava.Burns(block) || block == BlockIds.Web ? SiegeRules.WoodSeconds
            : CartSurface.Soft(block) || block == BlockIds.Farmland || block == BlockIds.Clay || block == BlockIds.Ash || block == BlockIds.Mud || block == BlockIds.CorruptMud
                ? SiegeRules.EarthSeconds : SiegeRules.StoneSeconds;

        /// <summary>O escavador abre tantas vezes mais rápido que os outros.</summary>
        public const float UnskilledDigging = 4f;
    }

    public static class Defense
    {
        /// <summary>Reage ao inimigo em vez de fugir: só quem luta pelo ofício, ou o miliciano armado e
        /// convocado (H2-6: o civil corajoso não luta mais sozinho).</summary>
        public static bool FacesThreat(EntityManager em, Entity v) => Combat.Fighter(em, v);

        public static bool Guard(EntityManager em, Entity v, double now)
        {
            if (!em.HasComponent<VillagerBody>(v) || em.HasComponent<KnockedOut>(v) || !FacesThreat(em, v)) return false;
            var body = em.GetComponentData<VillagerBody>(v);
            if (body.ThreatUntil <= now || body.GuardUntil > now) return false;
            body.GuardUntil = now + 10;
            em.SetComponentData(v, body);
            return true;
        }

        public static float Exposure(EntityManager em, Entity v, double now) =>
            em.GetComponentData<VillagerBody>(v).GuardUntil > now ? 0.5f : 1f;

        public static void WarnVictim(EntityManager em, Entity v, float3 enemy, string attacker, double now)
        {
            var body = em.GetComponentData<VillagerBody>(v);
            if (now < body.ThreatUntil)
            {
                body.ThreatUntil = now + 15;
                em.SetComponentData(v, body);
                return;
            }
            body.ThreatUntil = now + 15;
            em.SetComponentData(v, body);
            bool fights = FacesThreat(em, v);
            var name = em.GetComponentData<Villager>(v).Name;
            ColonyLog.Attack(em, $"{name} está sob ataque de {attacker}! " + (fights ? "Vai reagir." : "Vai tentar fugir."), body.Feet, v);
            em.World.GetExistingSystemManaged<VillagerSystem>()?.Alarm(v);
            if (!fights) Flee(em, v, enemy);
        }

        /// <summary>Corre para longe de quem o persegue (até uns 10 blocos).</summary>
        public static void Flee(EntityManager em, Entity v, float3 enemy)
        {
            var sim = em.World.GetExistingSystemManaged<VillagerSystem>();
            if (sim == null) return;
            var body = em.GetComponentData<VillagerBody>(v);
            var reader = VoxelReader.Create(em);
            float2 away = math.normalizesafe(body.Position.xz - enemy.xz, new float2(1, 0));
            for (int distance = 10; distance >= 3; distance -= 2)
                if (Nav.TryStandNear(ref reader, body.Feet.xz + (int2)math.round(away * distance), body.Feet.y, 2, out var goal))
                {
                    sim.OrderMove(v, goal, afraid: true);
                    return;
                }
        }

        public static DefenseRules Rules(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<DefenseRules>(colony) ? em.GetComponentData<DefenseRules>(colony) : default;
        }

        public static void SetRules(EntityManager em, DefenseRules rules)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<DefenseRules>(colony)) em.SetComponentData(colony, rules);
            else em.AddComponentData(colony, rules);
        }

        public static bool RaidersAround(EntityManager em)
        {
            // A group on the road (BASE-2), or fighting where it met another, is not a raid on the
            // village; nor are the orcs at their camp (H1-1).
            // H2-4: nem o bando num posto, nem a guarnição de um posto tomado.
            using var q = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Raider>() },
                None = new[] { ComponentType.ReadOnly<OrcPatrol>(), ComponentType.ReadOnly<OnJourney>(), ComponentType.ReadOnly<AtCamp>(),
                    ComponentType.ReadOnly<OrcScout>(), ComponentType.ReadOnly<PostRaider>(), ComponentType.ReadOnly<OrcGarrison>(),
                    ComponentType.ReadOnly<RoadBand>(), // H2-3: nem o bando de estrada
                    ComponentType.ReadOnly<EventOrc>(), // H4-7: nem os orcs de um evento (cratera, clã)
                    ComponentType.ReadOnly<TownRaider>() }, // H3-2: nem o bando contra uma vila vizinha
            });
            if (q.IsEmpty) return false;
            // H3-2: nem os soldados de guarda na vila inimiga deles.
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
                if (!em.HasComponent<NeighbourSoldier>(e) || !em.GetComponentData<NeighbourSoldier>(e).AtHome) return true;
            return false;
        }

        /// <summary>An orc that is no raid on the village: a patrol, the scout, one on the road, one at the camp.</summary>
        public static bool AwayFromTheVillage(EntityManager em, Entity orc) =>
            em.HasComponent<OrcPatrol>(orc) || em.HasComponent<OrcScout>(orc) || em.HasComponent<OnJourney>(orc) || em.HasComponent<AtCamp>(orc)
            || em.HasComponent<PostRaider>(orc) || em.HasComponent<OrcGarrison>(orc)
            || em.HasComponent<RoadBand>(orc) // H2-3: o bando de estrada
            || em.HasComponent<EventOrc>(orc) // H4-7: os orcs de um evento
            || em.HasComponent<TownRaider>(orc) || (em.HasComponent<NeighbourSoldier>(orc) && em.GetComponentData<NeighbourSoldier>(orc).AtHome); // H3-2

        /// <summary>O ponto de reunião de um assentamento: o da vila (o marcado, ou o estandarte); o
        /// de um posto ou cidade é o marcado lá, ou o marco dele (H2-4, BASE-3).</summary>
        public static int3 RallyPoint(EntityManager em, Entity settlement)
        {
            if (settlement != Entity.Null && settlement != Colony.Ensure(em) && em.Exists(settlement) && em.HasComponent<Settlement>(settlement))
                return em.HasComponent<SettlementRally>(settlement) ? em.GetComponentData<SettlementRally>(settlement).At : em.GetComponentData<Settlement>(settlement).Centre;
            return RallyPoint(em);
        }

        /// <summary>
        /// O jogador marca o ponto de reunião do lugar em cuja área clicou (fora de todas, o da vila). Falso,
        /// e o motivo, num posto tomado ou numa ruína.
        /// </summary>
        public static bool SetRally(EntityManager em, int3 feet, out Entity place, out string why)
        {
            why = null;
            place = Settlements.Of(em, (float3)feet);
            if (place == Colony.Ensure(em))
            {
                DefenseRules r = Rules(em);
                r.Rally = feet;
                r.HasRally = true;
                SetRules(em, r);
                return true;
            }
            SettlementKind kind = em.GetComponentData<Settlement>(place).Kind;
            if (kind == SettlementKind.Taken) why = $"os orcs tomaram {Settlements.Name(em, place)}";
            else if (kind == SettlementKind.Ruin) why = "ninguém mora na ruína";
            if (why != null) return false;
            if (em.HasComponent<SettlementRally>(place)) em.SetComponentData(place, new SettlementRally { At = feet });
            else em.AddComponentData(place, new SettlementRally { At = feet });
            return true;
        }

        public static int3 RallyPoint(EntityManager em)
        {
            DefenseRules r = Rules(em);
            if (r.HasRally) return r.Rally;
            using var q = em.CreateEntityQuery(typeof(ColonyBanner));
            return q.IsEmpty ? int3.zero : q.GetSingleton<ColonyBanner>().Cell;
        }

        /// <summary>The cozy way out: pay the orcs a toll in coins while the band gathers, and it
        /// breaks up and goes back to the tents (the camp grows calmer; no supply is spent).</summary>
        public const int TollCoins = 60;

        /// <summary>O pedágio desta fase (0: não aceitam).</summary>
        public static int Toll(EntityManager em) => ThreatRules.TollCoins(Fame.Phase(em));

        public static bool PayToll(EntityManager em, out string why)
        {
            why = null;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<RaidWarning>(colony)) { why = "não há ataque a caminho"; return false; }
            bool stands = OrcCamps.Of(em, em.GetComponentData<RaidWarning>(colony).CampId, out Entity home, out OrcCamp camp);
            if (camp.Band == BandPhase.Out) { why = "o bando já saiu do acampamento"; return false; }
            int price = Toll(em);
            if (price <= 0) { why = "os orcs não aceitam mais pedágio"; return false; }
            Treasury t = em.GetComponentData<Treasury>(colony);
            if (t.Coins < price) { why = $"faltam moedas ({price})"; return false; }
            t.Coins -= price;
            em.SetComponentData(colony, t);
            em.RemoveComponent<RaidWarning>(colony);
            if (stands)
            {
                OrcCamps.BreakUp(em, camp.CampId);
                camp.Band = BandPhase.None;
                OrcCamps.AddAlert(ref camp, -CampRules.AlertPerToll);
                em.SetComponentData(home, camp);
            }
            ColonyLog.Post(em, $"Pagamos o pedágio dos orcs ({price} moedas): o bando se desfez e voltou às tendas.", MessageKind.Danger);
            return true;
        }

        /// <summary>A villager falls in a fight: wounded on the ground, to be treated before DiesAt.</summary>
        public static void KnockDown(EntityManager em, Entity v, double now)
        {
            if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) return;
            if (em.HasComponent<NeighbourDead>(v)) return;
            if (em.HasComponent<NeighbourFolk>(v)) { NeighbourCaravans.Fell(em, v); return; } // H2-3: o de fora não fica caído

            em.AddComponentData(v, new KnockedOut { DiesAt = now + Combat.BleedOutDays * WorldTime.DayLength });
            Alchemy.DropCarried(em, v, em.GetComponentData<VillagerBody>(v).Feet); // H4-2: a dose que levava fica no chão
            Militia.Drop(em, v, em.GetComponentData<VillagerBody>(v).Feet); // H2-6: a arma de milícia também
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(0.05f, math.min(n.Health, 0.1f));
            em.SetComponentData(v, n);
            em.SetComponentData(v, new PathState());
            int hours = (int)math.round(Combat.BleedOutDays * 24f);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} caiu com ferimentos graves! Precisa do curandeiro ou de ataduras em até {hours} horas, ou morre.", MessageKind.Danger, null, v);
        }

        /// <summary>Can this villager treat a wounded one? The healer always; anyone else with a
        /// bandage in the stockpiles.</summary>
        public static bool CanTreat(EntityManager em, Entity helper) =>
            em.GetComponentData<Villager>(helper).Profession == Profession.Healer || Druids.Heals(em, helper) || InPiles(em, Item.Bandage) > 0;

        static int InPiles(EntityManager em, Item item)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles) n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), item);
            return n;
        }

        /// <summary>Treat a fallen villager: they get up (a bandage is used unless the healer did it).
        /// False when the helper had nothing to treat them with.</summary>
        public static bool Treat(EntityManager em, Entity v, Entity helper)
        {
            if (!em.HasComponent<KnockedOut>(v)) return true;
            bool healer = helper != Entity.Null && em.Exists(helper) && (em.GetComponentData<Villager>(helper).Profession == Profession.Healer || Druids.Heals(em, helper)); // H4-5: o Druida cura como um curandeiro
            if (!healer && !Trade.TakeFromStock(em, Item.Bandage, 1)) return false;
            HelpUp(em, v);
            Lives.OnRaisedUp(em, v, helper); // H3-4: the scar, and a tie with who helped
            return true;
        }

        /// <summary>Up again, wounds dressed.</summary>
        public static void HelpUp(EntityManager em, Entity v)
        {
            if (!em.HasComponent<KnockedOut>(v)) return;
            em.RemoveComponent<KnockedOut>(v);
            if (em.HasComponent<WorkFirst>(v)) em.RemoveComponent<WorkFirst>(v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(n.Health, 0.35f);
            em.SetComponentData(v, n);
            VillagerBody b = em.GetComponentData<VillagerBody>(v);
            b.Sleeping = false;
            em.SetComponentData(v, b);
        }

        /// <summary>
        /// A villager dies: what they carried, their tools and gear drop where they were (Belongings), their bed and their place as
        /// mayor are free, a partner is widowed, things they had claimed are let go, and the whole
        /// village mourns for days. Then they are gone.
        /// </summary>
        public static void Die(EntityManager em, Entity v, string how)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v)) return;
            Villager me = em.GetComponentData<Villager>(v);
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;
            if (em.HasComponent<Carrying>(v))
            {
                ExtraLoad.Unload(em, v, at);
                Carrying c = em.GetComponentData<Carrying>(v);
                if (c.Count > 0)
                {
                    StockpileOps.Drop(em, c.Item, c.Count, at, c.From);
                    em.SetComponentData(v, new Carrying());
                    Pieces.Fell(em, v, c.Item, c.Count, at); // Ofícios: o registro fica onde caiu
                }
            }
            Belongings.Leave(em, v); // a ferramenta do ofício, as armas e a roupa: no chão, ou com o grupo em viagem
            using (var q = em.CreateEntityQuery(typeof(BedOwner)))
            using (var beds = q.ToEntityArray(Allocator.Temp))
                foreach (Entity bed in beds)
                    if (em.GetComponentData<BedOwner>(bed).OwnerId == me.Id) em.SetComponentData(bed, new BedOwner());
            Rings.OnDeath(em, v, at); // EXTRA-10: antes de o casamento se desfazer
            if (em.HasComponent<Family>(v))
            {
                Entity partner = ColonyLog.Find(em, em.GetComponentData<Family>(v).PartnerId);
                if (partner != Entity.Null && em.Exists(partner) && em.HasComponent<Family>(partner)) em.RemoveComponent<Family>(partner);
            }
            if (Mayors.MayorId(em) == me.Id) Mayors.Appoint(em, 0);
            Lives.OnDeath(em, v, how); // H3-4: the book, family mourning, friends
            if (Governance.OfVillage(em, v)) Governance.OnLoss(em); // H3-3: a promessa Vila segura
            Militia.OnLost(em, v); // H2-6: a milícia convocada perde o "Defendeu a vila"
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in items)
                {
                    GroundItem g = em.GetComponentData<GroundItem>(e);
                    if (g.ReservedBy != v) continue;
                    g.ReservedBy = Entity.Null;
                    em.SetComponentData(e, g);
                }
            em.DestroyEntity(v);
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(Thought)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity other in all)
                    if (!em.GetComponentData<Villager>(other).IsTrader) Thoughts.Add(em, other, ThoughtKind.Mourning, now);
            ColonyLog.Post(em, $"{me.Name} morreu: {how}. A vila está de luto.", MessageKind.Danger, at);
        }

        /// <summary>The villagers held at the orc camp.</summary>
        public static List<Entity> Captives(EntityManager em, int campId = 0)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(typeof(Captive));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Captive c = em.GetComponentData<Captive>(v);
                if (c.AtCamp && (campId == 0 || OrcCamps.Same(em, c.CampId, campId))) list.Add(v);
            }
            return list;
        }

        /// <summary>O resgate de um cativo: o preço do acampamento em que está.</summary>
        public static int Ransom(EntityManager em, Entity v) =>
            em.HasComponent<Captive>(v) && OrcCamps.Of(em, em.GetComponentData<Captive>(v).CampId, out _, out OrcCamp camp) ? CampTiers.RansomCoins(camp.Tier) : Combat.RansomCoins;

        /// <summary>Pay the orcs for a captive: they come home, weak but alive.</summary>
        public static bool PayRansom(EntityManager em, Entity v, out string why)
        {
            why = null;
            if (!em.Exists(v) || !em.HasComponent<Captive>(v) || !em.GetComponentData<Captive>(v).AtCamp) { why = "não está com os orcs"; return false; }
            Entity colony = Colony.Ensure(em);
            int price = Ransom(em, v);
            Treasury t = em.GetComponentData<Treasury>(colony);
            if (t.Coins < price) { why = $"faltam moedas ({price})"; return false; }
            t.Coins -= price;
            em.SetComponentData(colony, t);
            Release(em, v);
            Lives.OnCaptivesFreed(em, null, new[] { v }); // H3-4
            ColonyLog.Post(em, $"Pagamos o resgate ({price} moedas): {em.GetComponentData<Villager>(v).Name} voltou para casa.", MessageKind.Villager, null, v);
            return true;
        }

        /// <summary>A captive back at the banner, weak.</summary>
        public static void Release(EntityManager em, Entity v)
        {
            if (em.HasComponent<Captive>(v)) em.RemoveComponent<Captive>(v);
            if (em.HasComponent<KnockedOut>(v)) em.RemoveComponent<KnockedOut>(v);
            int3 home = RallyPoint(em);
            VoxelReader reader = VoxelReader.Create(em);
            if (Nav.TryStandNear(ref reader, home.xz + new int2(1, 1), home.y, 6, out int3 feet)) home = feet;
            VillagerBody b = em.GetComponentData<VillagerBody>(v);
            b.Position = VillagerBody.Centre(home);
            b.Sleeping = false;
            em.SetComponentData(v, b);
            em.SetComponentData(v, new PathState());
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(n.Health, 0.3f);
            n.Food = math.max(n.Food, 0.3f);
            em.SetComponentData(v, n);
        }

        /// <summary>Is this camp (0: the front one) standing, not destroyed?</summary>
        public static bool CampStands(EntityManager em, int campId = 0) => OrcCamps.Stands(em, campId);
    }

    /// <summary>
    /// The orc camp and its raids: scheduled, announced, walked in from the wild; raiders steal and
    /// run, fight the guards who stop them, climb or dig through walls when there is no way in.
    /// Orcs who fall run off; villagers who fall are wounded (see KnockedOut), a captor carries
    /// one away (see Captive), and an orc over someone nobody defends finishes them.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class RaidSystem : SystemBase
    {
        WildFaunaSystem _fauna;
        Random _random = new Random(6151);
        readonly List<int3> _goals = new List<int3>();
        readonly List<int3> _path = new List<int3>();

        protected override void OnCreate()
        {
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            double now = time.Seconds;
            DefenseRules rules = Defense.Rules(em);
            int3 banner = SystemAPI.GetSingleton<ColonyBanner>().Cell;
            if (em.HasComponent<ColonyDefeat>(colony)) return;

            if (rules.Difficulty != Difficulty.Peaceful) CampsLife(banner, rules, dt * em.GetComponentData<ColonyClock>(colony).EffectiveCalendarRate, time);
            UpdateRaiders(colony, banner, dt, now);
            BannerLife(colony, banner, rules, dt, now); // H1-4: the meter, the banner carried off, the days without it
            if (em.HasComponent<ColonyDefeat>(colony)) return;
            TrackLife(banner, now);
            CarryCaptives();
            RecoverKnockedOut(now);
            UpdateCaptives(now);
        }

        // ------------------------------------------------------------------ the camp and its band

        readonly List<int3> _route = new List<int3>();
        readonly List<Entity> _members = new List<Entity>();
        double _nextLook;
        /// <summary>Neste quadro passou mais um segundo (o que cada acampamento olha uma vez por segundo).</summary>
        bool _second;

        /// <summary>A vida de cada acampamento (EXTRA-11): o de frente é fundado, ou refundado depois de destruído;
        /// todos têm chão, números, bando e patrulha próprios.</summary>
        void CampsLife(int3 banner, DefenseRules rules, float dt, in WorldTime time)
        {
            EntityManager em = EntityManager;
            double now = time.Seconds;
            Entity front = OrcCamps.FrontEntity(em);
            if (front == Entity.Null) FoundCamp(banner, now);
            bool cleared = front != Entity.Null && em.GetComponentData<OrcCamp>(front).Cleared;
            if (cleared) Refound(front, banner, now);
            _second = now >= _nextLook || now < _nextLook - 2.0;
            if (_second)
            {
                _nextLook = now + 1.0;
                Threats.Watch(em, now);
                Fame.Daily(em, time.Day, now);
            }
            _ledger = false;
            foreach (Entity camp in OrcCamps.All(em))
            {
                if (cleared && camp == front) continue; // instalado agora: vive a partir do quadro seguinte
                if (em.GetComponentData<OrcCamp>(camp).Far && !FarCampLife(camp, rules, now)) continue; // em números, por hora
                MaintainCampAndPatrols(camp, banner);
                CampLife(camp, banner, rules, dt, now);
                PatrolLife(camp, banner, time);
            }
        }

        /// <summary>The camp is put down once, round the banner, where a band walks to the village from (FindSite).</summary>
        void FoundCamp(int3 banner, double now)
        {
            EntityManager em = EntityManager;
            if (FindSite(banner, null, out int2 at) != SiteAnswer.Found) return;
            OrcCamp camp = OrcCamps.Founded(at, now);
            camp.Beat = _siteBeat;
            OrcCamps.Put(em, camp);
        }

        /// <summary>
        /// A camp destroyed (H1-3): once its day comes, another band settles elsewhere, at least
        /// CampRules.NewCampFarFromOld from the old one (by the same rule as the first), with three
        /// warriors, little supply and alert, and a new chief. Nowhere to go: it looks again a day later.
        /// </summary>
        void Refound(Entity home, int3 banner, double now)
        {
            EntityManager em = EntityManager;
            OrcCamp old = em.GetComponentData<OrcCamp>(home);
            if (!old.Cleared || old.ReturnAt <= 0 || now < old.ReturnAt) return;
            // H4-7: com o acampamento do clã de pé, nenhum bando se instala (a regra só vale com zero acampamentos).
            if (Migration.ClanCampStands(em)) { old.ReturnAt = 0; em.SetComponentData(home, old); return; }
            SiteAnswer answer = FindSite(banner, old.Location, out int2 at);
            if (answer == SiteAnswer.Waiting) return;
            if (answer == SiteAnswer.Found)
            {
                OrcCamp camp = OrcCamps.Founded(at, now);
                camp.Warriors = CampRules.NewBandWarriors;
                camp.Supply = CampRules.NewBandSupply;
                camp.Alert = CampRules.NewBandAlert;
                camp.Raids = old.Raids;
                camp.Beat = _siteBeat;
                // Outro bando, outro acampamento: número novo, para nada do antigo valer nele.
                Entity colony = Colony.Ensure(em);
                CampCounter counter = em.GetComponentData<CampCounter>(colony);
                camp.CampId = counter.Next++;
                em.SetComponentData(colony, counter);
                camp.Front = true;
                camp.Clan = old.Clan;
                em.SetComponentData(home, camp);
                ColonyLog.Post(em, "Outro bando de orcs foi visto na região.", MessageKind.Danger);
                return;
            }
            old.ReturnAt = now + WorldTime.DayLength;
            em.SetComponentData(home, old);
        }

        /// <summary>
        /// The camp's numbers run on (the alert a little every day, a warriors every two days when
        /// there is supply for it, a new chief six days after the last fell, works near it noticed,
        /// villagers who see it); and its band: gathering when the camp is ready, leaving when the
        /// warning is over, followed until it is home again.
        /// </summary>
        void CampLife(Entity home, int3 banner, DefenseRules rules, float dt, double now)
        {
            EntityManager em = EntityManager;
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            if (!camp.Started) return; // a camp set down by hand (tests) keeps what it was given
            float perDay = rules.Difficulty == Difficulty.Challenging ? CampRules.AlertPerDayChallenging : CampRules.AlertPerDay;
            OrcCamps.AddAlert(ref camp, perDay * dt / WorldTime.DayLength / TownStances.RaidSpacing(em));
            CampTiers.Grow(ref camp, now);
            CampDays(ref camp, now);
            if (_second) Seen(ref camp, now); // (works near the camp are noticed by its patrol now: H1-2)
            em.SetComponentData(home, camp);
            PostsLife(home, dt); // H2-4: os postos que o acampamento conhece

            switch (camp.Band)
            {
                case BandPhase.None:
                    if (GatherForPost(home, now)) break; // H2-4: alerta de 50 a 74, a um posto
                    if (camp.Built && now >= camp.RetryAt && camp.Alert >= CampRules.GatherAlert
                        && camp.Warriors >= CampRules.GatherWarriors && camp.Supply >= CampRules.GatherSupply
                        && OrcCamps.MayGather(em, camp)) // com dois acampamentos, ataca o de mais alerta, nunca os dois juntos
                        Gather(home, banner, rules, now);
                    break;
                case BandPhase.Gathering:
                    if (now < camp.DepartAt || DepartForPost(home, now)) break;
                    if (Fame.On(em) && Threats.HeldBack(em)) Postpone(home, camp);
                    else Depart(home, banner, now);
                    break;
                case BandPhase.Out:
                    if (!FollowPostBand(home, now)) FollowBand(home, now);
                    break;
            }
        }

        /// <summary>A villager near the camp sees how many warriors it has (the defence strip shows it).</summary>
        void Seen(ref OrcCamp camp, double now)
        {
            if (!camp.Built) return;
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(),
                ComponentType.Exclude<Captive>());
            using var bodies = q.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            using var who = q.ToComponentDataArray<Villager>(Allocator.Temp);
            for (int i = 0; i < bodies.Length; i++)
            {
                if (math.distance(bodies[i].Position, VillagerBody.Centre(camp.Center)) > CampRules.SeenReach) continue;
                camp.SeenAt = now;
                camp.SeenWarriors = camp.Warriors;
                camp.SeenBy = who[i].Id;
                return;
            }
        }

        /// <summary>Where the band makes for: ground to stand on by the banner.</summary>
        bool VillageGoal(int3 banner, out int3 goal)
        {
            // Sem chão de pé junto dele (fechado em pedra, num pilar), vale a célula do estandarte: o bando
            // vai até onde chega a pé e abre caminho dali.
            goal = banner;
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            VoxelReader reader = VoxelReader.Create(EntityManager);
            if (reader.IsLoaded(banner) && Nav.TryStandNear(ref reader, banner.xz + new int2(1, 1), banner.y, 6, out int3 near)) goal = near;
            if (travel == null) return false;
            if (travel.GroundAt(goal, out int3 ground)) goal = ground;
            return true;
        }

        /// <summary>Where the orcs coming home make for: ground by the totem.</summary>
        int3 HomeFeet(in OrcCamp camp)
        {
            VoxelReader reader = VoxelReader.Create(EntityManager);
            if (reader.IsLoaded(camp.Center) && Nav.TryStandNear(ref reader, camp.Center.xz + new int2(1, 0), camp.Center.y, CampRules.GatherRing + 1, out int3 near))
                return near;
            return camp.Center;
        }

        /// <summary>
        /// The band gathers at the totem: the warriors nearest it (as many as the camp's strength,
        /// leaving two on guard), the chief every third time; the village is warned now. With no way
        /// into the village the route goes as near as the walk gets, however far (CampRules.AnyDistance):
        /// from there the band makes its way in (Besiege).
        /// </summary>
        void Gather(Entity home, int3 banner, DefenseRules rules, double now)
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            float hour = WorldTime.DayLength / 24f;
            int phase = Fame.Phase(em);
            bool wants = phase < ThreatRules.BudgetFrom ? (camp.Raids + 1) % CampRules.ChiefEvery == 0
                : ThreatRules.BannerBand(camp.SinceChief, math.hash(new int2(camp.CampId, camp.Raids)));
            int size = ThreatRules.BandSize(phase, camp.Raids, rules.Difficulty, camp.Warriors - CampRules.GuardsLeft, wants && camp.ChiefAlive);
            var warriors = new List<(Entity e, float d)>();
            Entity chief = Entity.Null;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<AtCamp>(), ComponentType.Exclude<Warband>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (!OrcCamps.Same(em, r.CampId, camp.CampId)) continue;
                    if (r.Kind == RaiderKind.Chief) chief = e;
                    else warriors.Add((e, math.distance(r.Position, VillagerBody.Centre(camp.Center))));
                }
            warriors.Sort((a, b) => a.d.CompareTo(b.d));
            if (camp.Far && warriors.Count < size) return; // acordou agora: a gente dele ainda está saindo das tendas
            size = math.min(size, warriors.Count);
            if (size < 1) return;
            bool withChief = chief != Entity.Null && camp.ChiefAlive && wants && camp.WorkEnds <= 0; // em obra, o chefe fica

            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            int3 from = em.GetComponentData<Raider>(warriors[0].e).Feet;
            // A checagem da rota corre em segundo plano: o bando só se reúne quando ela volta. Sem
            // escalar (F-001); diante da barreira sem abertura, até onde chega mais perto.
            RouteAnswer answer = RouteAnswer.None;
            if (VillageGoal(banner, out int3 goal) && travel != null)
            {
                answer = travel.RouteLater(home, from, goal, _route, nearWithin: CampRules.AnyDistance);
                if (answer == RouteAnswer.Waiting) return;
            }
            if (answer != RouteAnswer.Found)
            {
                UnityEngine.Debug.LogWarning($"[Orcs] no way on foot from the camp at {camp.Center} towards the village at {banner}: no band gathers");
                camp.RetryAt = now + CampRules.NoRouteRetryHours * hour;
                em.SetComponentData(home, camp);
                return;
            }
            // Until it leaves the road by the village.
            int off = _route.Count - 1;
            for (int i = 0; i < _route.Count; i++)
                if (math.distance((float3)_route[i], (float3)goal) <= CampRules.EnterVillageReach) { off = i; break; }
            float blocks = 0f;
            for (int i = 0; i + 1 <= off; i++)
                blocks += Travel.StepLength(_route[math.max(i - 1, 0)], _route[i], _route[i + 1], _route[math.min(i + 2, _route.Count - 1)]);
            double road = blocks / Combat.RaiderSpeed;

            for (int i = 0; i < size; i++) Enlist(warriors[i].e, Fame.On(em) ? ThreatRules.Role(phase, i) : BandKind(i), now);
            if (withChief) Enlist(chief, RaiderKind.Chief, now);
            double warn = (ThreatRules.WarnHours(phase) * WatchFactor() + TownPaths.ExtraWarningHours(em)) * hour; // H3-3: Bastião avisa 3 horas mais cedo
            camp.Band = BandPhase.Gathering;
            camp.BigAt = now;
            camp.DepartAt = now + warn;
            em.SetComponentData(home, camp);
            var w = new RaidWarning { CampId = camp.CampId, ArriveAt = camp.DepartAt + road, Strength = size, Chief = withChief };
            if (em.HasComponent<RaidWarning>(colony)) em.SetComponentData(colony, w);
            else em.AddComponentData(colony, w);
            float hours = (float)((w.ArriveAt - now) / hour);
            ColonyLog.Post(em, $"Os orcs do clã {ClanRules.Name(camp.Clan)} estão se reunindo. Batedores avisam: {w.Strength} {(w.Strength == 1 ? "orc vem" : "orcs vêm")} em umas {hours:0} horas. " +
                (w.Chief ? "O chefe também vem tomar o estandarte." + (rules.Difficulty == Difficulty.Challenging ? " Se conseguir, a vila cai!" : "") : "Guardas a postos, ou pague o pedágio."), MessageKind.Danger, camp.Center);
        }

        /// <summary>What each of the band is, as the raids always were: a raider, a climber, a captor, a digger, and again.</summary>
        internal static RaiderKind BandKind(int i) => (i % 4) switch
        {
            1 => RaiderKind.Climber,
            2 => RaiderKind.Captor,
            3 => RaiderKind.Digger,
            _ => RaiderKind.Raider,
        };

        /// <summary>A warrior joins the band: it takes up its part and goes to the totem.</summary>
        void Enlist(Entity e, RaiderKind kind, double now)
        {
            EntityManager em = EntityManager;
            Raider r = em.GetComponentData<Raider>(e);
            float whole = r.MaxHealth > 0f ? r.Health / r.MaxHealth : 1f;
            r.Kind = kind;
            r.MaxHealth = Combat.RaiderHealth(kind);
            r.Health = r.MaxHealth * whole;
            r.State = RaiderState.Approach;
            r.HasPath = false;
            em.SetComponentData(e, r);
            em.AddComponent<Warband>(e);
            AtCamp home = em.GetComponentData<AtCamp>(e);
            home.NextAt = now; // to the totem at once
            em.SetComponentData(e, home);
        }

        /// <summary>Um dragão ataca, ou a lava chega: o bando que ainda não partiu fica mais um dia.</summary>
        void Postpone(Entity home, OrcCamp camp)
        {
            EntityManager em = EntityManager;
            camp.DepartAt += WorldTime.DayLength;
            em.SetComponentData(home, camp);
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<RaidWarning>(colony)) return;
            RaidWarning w = em.GetComponentData<RaidWarning>(colony);
            w.ArriveAt += WorldTime.DayLength;
            em.SetComponentData(colony, w);
            ColonyLog.Post(em, "Os orcs adiaram o ataque por um dia.", MessageKind.Danger, camp.Center);
        }

        /// <summary>The warning is over: the band leaves the camp on the road to the village (BASE-2), and the camp spends for it.</summary>
        void Depart(Entity home, int3 banner, double now)
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            _members.Clear();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Warband>(), ComponentType.ReadOnly<AtCamp>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) if (OrcCamps.Same(em, em.GetComponentData<Raider>(e).CampId, camp.CampId)) _members.Add(e);
            // The nearest the totem first: the road starts where it stands.
            float3 totem = VillagerBody.Centre(camp.Center);
            _members.Sort((a, b) => math.distance(em.GetComponentData<Raider>(a).Position, totem).CompareTo(math.distance(em.GetComponentData<Raider>(b).Position, totem)));
            string why = "ninguém";
            if (_members.Count == 0 || !VillageGoal(banner, out int3 goal)
                || !Travel.Send(em, _members, goal, TravelFaction.Orcs, "a vila", TravelErrand.Raid, out _, out why))
            {
                UnityEngine.Debug.LogWarning($"[Orcs] the band could not leave the camp at {camp.Center} for {banner} ({why}): it breaks up");
                OrcCamps.BreakUp(em, camp.CampId);
                if (em.HasComponent<RaidWarning>(colony)) em.RemoveComponent<RaidWarning>(colony);
                camp.Band = BandPhase.None;
                camp.RetryAt = now + CampRules.NoRouteRetryHours * WorldTime.DayLength / 24.0;
                em.SetComponentData(home, camp);
                return;
            }
            foreach (Entity e in _members)
            {
                em.RemoveComponent<AtCamp>(e);
                Raider r = em.GetComponentData<Raider>(e);
                r.Home = camp.Center;
                r.HasPath = false;
                em.SetComponentData(e, r);
            }
            bool chief = false;
            foreach (Entity e in _members) chief |= em.GetComponentData<Raider>(e).Kind == RaiderKind.Chief;
            camp.Band = BandPhase.Out;
            camp.BandArrived = false;
            camp.Raids++;
            camp.SinceChief = chief ? 0 : camp.SinceChief + 1;
            camp.BandSize = _members.Count;
            camp.BandLost = 0;
            camp.BandTook = false;
            OrcCamps.AddAlert(ref camp, -CampRules.AlertPerBand);
            OrcCamps.AddSupply(ref camp, -CampRules.SupplyPerBand);
            em.SetComponentData(home, camp);
            // H1-4: the chief out is the first of its three warnings (with a pause).
            if (chief) ColonyLog.Attack(em, "O chefe saiu do acampamento com o bando: vem tomar o estandarte.", camp.Center);
            else ColonyLog.Post(em, "O bando saiu do acampamento.", MessageKind.Danger, camp.Center);
        }

        /// <summary>The band out: its arrival at the village (the warning is over, the alarm goes up),
        /// and its end, once nobody of it is left out (home, or fallen).</summary>
        void FollowBand(Entity home, double now)
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            List<Entity> band = OrcCamps.BandOut(em, camp.CampId);
            if (band.Count == 0)
            {
                // Vencido: perdeu metade, ou foi embora sem levar nada (nem o estandarte).
                bool banner = Banners.Of(em).Place is BannerPlace.Chief or BannerPlace.Camp;
                if (camp.BandSize > 0 && camp.BandArrived && (camp.BandLost * 2 >= camp.BandSize || (!camp.BandTook && !banner))) Fame.Win(em, NotorietyRules.PerBand);
                camp.BandSize = 0;
                camp.Band = BandPhase.None;
                camp.BandArrived = false;
                em.SetComponentData(home, camp);
                if (em.HasComponent<RaidWarning>(colony)) em.RemoveComponent<RaidWarning>(colony);
                return;
            }
            if (camp.BandArrived) return;
            Entity first = Entity.Null;
            bool chief = false, captor = false;
            foreach (Entity e in band)
            {
                Raider r = em.GetComponentData<Raider>(e);
                chief |= r.Kind == RaiderKind.Chief;
                captor |= r.Kind == RaiderKind.Captor;
                if (first == Entity.Null && !em.HasComponent<OnJourney>(e) && r.State == RaiderState.Approach && !ByTheCamp(r)) first = e;
            }
            if (first == Entity.Null) return;
            camp.BandArrived = true;
            em.SetComponentData(home, camp);
            if (em.HasComponent<RaidWarning>(colony)) em.RemoveComponent<RaidWarning>(colony);
            foreach (Entity e in band)
            {
                if (em.HasComponent<OnJourney>(e)) continue;
                Raider r = em.GetComponentData<Raider>(e);
                r.Home = r.Feet; // as far as it can run without the road
                em.SetComponentData(e, r);
            }
            // With the chief, the pause waits for it to come within reach of the banner (H1-4: BannerLife).
            if (chief) ColonyLog.Post(em, "Os orcs chegaram, com o chefe.", MessageKind.Danger, em.GetComponentData<Raider>(first).Feet);
            else ColonyLog.Attack(em, captor ? "Os orcs chegaram, e um deles é sequestrador: não deixe ninguém caído sem proteção!"
                                      : "Orcs à vista! Proteja os estoques.", em.GetComponentData<Raider>(first).Feet);
        }

        /// <summary>
        /// An orc of the band that runs (hurt, done stealing, with a captive): home to the camp on
        /// the road. By the totem, it is in the camp (OrcCamps.Enter). With no way home on foot,
        /// it stays where it is and tries again now and then (nothing teleports).
        /// True while this is what it does.
        /// </summary>
        bool GoHome(Entity e, ref Raider r, double now)
        {
            EntityManager em = EntityManager;
            if (!OrcCamps.Of(em, r.CampId, out _, out OrcCamp camp) || !camp.Built) return false;
            int3 home = HomeFeet(camp);
            if (ByTheCamp(r) || math.distance(r.Position.xz, VillagerBody.Centre(home).xz) <= CampRules.EnterCampReach + 1f)
            {
                em.SetComponentData(e, r);
                OrcCamps.Enter(em, e, now);
                r = em.GetComponentData<Raider>(e);
                return true;
            }
            if (now < r.RepathAt) return true;
            r.RepathAt = now + 10.0;
            _members.Clear();
            _members.Add(e);
            em.SetComponentData(e, r);
            if (Travel.Send(em, _members, home, TravelFaction.Orcs, "o acampamento", TravelErrand.Return, out _, out string why))
            {
                r = em.GetComponentData<Raider>(e);
                return true;
            }
            UnityEngine.Debug.LogWarning($"[Orcs] an orc at {r.Feet} has no way home to the camp at {camp.Center} ({why}): it waits");
            return true;
        }

        /// <summary>Is an orc inside its camp (within its ring round the totem), where orcs coming home are in it?</summary>
        bool ByTheCamp(in Raider r)
        {
            if (!OrcCamps.Of(EntityManager, r.CampId, out _, out OrcCamp camp) || !camp.Built) return false;
            float3 at = r.Position;
            float3 totem = VillagerBody.Centre(camp.Center);
            return math.distance(at.xz, totem.xz) <= camp.Radius + 1f && math.abs(at.y - totem.y) <= 4f;
        }

        /// <summary>A villager carried off on the road goes where the captor goes.</summary>
        void CarryCaptives()
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Travelling>());
            if (q.IsEmpty) return;
            using var orcs = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in orcs)
            {
                if (r.Carrying == Entity.Null || !em.Exists(r.Carrying) || !em.HasComponent<VillagerBody>(r.Carrying)) continue;
                VillagerBody b = em.GetComponentData<VillagerBody>(r.Carrying);
                b.Position = r.Position;
                em.SetComponentData(r.Carrying, b);
            }
        }

        /// <summary>How many times earlier a raid is seen: by the highest lookout on watch.</summary>
        float WatchFactor()
        {
            EntityManager em = EntityManager;
            float factor = 1f;
            VoxelReader world = VoxelReader.Create(em);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
                if (Lookouts.OnWatch(em, v, out int3 post))
                    factor = math.max(factor, Lookouts.WarningFactor(Lookouts.Height(ref world, post)));
            return factor;
        }

        /// <summary>Archers on watch at a post: how much farther their bows reach from up there.</summary>
        readonly Dictionary<Entity, float> _watchReach = new Dictionary<Entity, float>();
        readonly List<int> _aim = new List<int>();
        readonly List<float> _engineHit = new List<float>();
        readonly List<bool> _better = new List<bool>();
        /// <summary>H2-6: o lutador desta vez atira de longe (arco, ou a funda da milícia).</summary>
        readonly List<bool> _rangedFighter = new List<bool>();

        public Entity Spawn(int3 at, RaiderKind kind, int campId = 0)
        {
            EntityManager em = EntityManager;
            Entity e = em.CreateEntity(typeof(Raider), typeof(RaiderStep));
            em.SetName(e, "Raider");
            float hp = Combat.RaiderHealth(kind);
            em.SetComponentData(e, new Raider
            {
                CampId = campId, Kind = kind, Position = VillagerBody.Centre(at) + new float3(_random.NextFloat(-0.3f, 0.3f), 0, _random.NextFloat(-0.3f, 0.3f)),
                Health = hp, MaxHealth = hp, Home = at,
            });
            return e;
        }

        // ------------------------------------------------------------------ the camp on the ground

        /// <summary>
        /// The camp on the ground, once its area is loaded: the totem at the free spot nearest its
        /// place, the fire, the depot, the cage and the tents, drawn with their models. Then kept: a
        /// tent for every two warriors, the depot's piles by the supply, and the orcs who live there
        /// (the patrol is theirs: PatrolLife).
        /// </summary>
        void MaintainCampAndPatrols(Entity home, int3 banner)
        {
            EntityManager em = EntityManager;
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            VoxelReader world = VoxelReader.Create(em);
            if (!camp.Built)
            {
                var ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                int y = TerrainGenerator.SurfaceHeight(camp.Location.x, camp.Location.y, ctx) + 1;
                // O chão de lá pode ter sido cavado ou aterrado longe da altura gerada: com a área
                // carregada, vale o chão mais alto onde se fica de pé na coluna.
                if (!Nav.TryStandNear(ref world, camp.Location, y, CampRules.CenterSearch, out int3 center)
                    && world.IsLoaded(new int3(camp.Location.x, y, camp.Location.y)))
                    for (int h = y + CampRules.EditedGroundSearch; h >= y - CampRules.EditedGroundSearch && center.Equals(default(int3)); h--)
                        if (Nav.IsWalkable(ref world, new int3(camp.Location.x, h, camp.Location.y))) center = new int3(camp.Location.x, h, camp.Location.y);
                if (center.Equals(default(int3)))
                {
                    // The camp's ground is kept loaded by its stream anchor (StreamAnchorSystem); only a
                    // world without anchors (bare test worlds) asks for it here, once.
                    if (!camp.RequestedLoad)
                    {
                        camp.RequestedLoad = true;
                        em.SetComponentData(home, camp);
                        if (SystemAPI.HasSingleton<DataOnlyColumns>()) return;
                        VoxelWorldConfig cfg = SystemAPI.GetSingleton<VoxelWorldConfig>();
                        int2 col = new int2(
                            (int)math.floor((float)camp.Location.x / cfg.SubchunkSize.x),
                            (int)math.floor((float)camp.Location.y / cfg.SubchunkSize.z));
                        VoxelWorldBootstrap.RequestLoadAroundSurface(em, cfg, col - 1, col + 1, 1);
                    }
                    return;
                }
                camp.Built = true;
                camp.RequestedLoad = true;
                camp.Center = center;
                em.SetComponentData(home, camp);
                if (camp.Started) Lay(camp, banner, ref world);
                ColonyLog.Post(em, $"Batedores localizaram um acampamento orc na região: é do clã {ClanRules.Name(camp.Clan)}.", MessageKind.Danger, center);
            }
            int3 at = camp.Center;
            if (camp.Center.Equals(int3.zero)) at = new int3(camp.Location.x, TerrainGenerator.SurfaceHeight(camp.Location.x, camp.Location.y, VoxelWorldBootstrap.TerrainContextOf(em)) + 1, camp.Location.y);
            if (!world.IsLoaded(at)) return;
            if (camp.Far && !Ground(home, ref camp, banner, ref world)) return;
            if (camp.Started)
            {
                if (_second && OrcCamps.Structure(em, CampStructureKind.Totem, out _, camp.CampId)) Lay(camp, banner, ref world);
                if (_second) KeepFence(home, ref camp, banner, ref world);
                if (_second) MendDepot(camp, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
                KeepTents(camp, banner, ref world);
                KeepDepot(camp);
                KeepResidents(camp, ref world);
            }
        }

        /// <summary>The camp's frame: forward towards the village, and to the side.</summary>
        static void Frame(in OrcCamp camp, int3 banner, out float2 forward, out float2 side)
        {
            forward = math.normalizesafe((float2)(banner.xz - camp.Center.xz), new float2(1, 0));
            side = new float2(-forward.y, forward.x);
        }

        static int2 Offset(in OrcCamp camp, float2 forward, float2 side, float f, float s) =>
            camp.Center.xz + (int2)math.round(forward * f + side * s);

        /// <summary>Where each tent goes (forward, side), behind the totem.</summary>
        static readonly float2[] TentSpots = { new float2(-6, -4), new float2(-6, 4), new float2(-1, -6), new float2(-1, 6),
            // Do estabelecido para cima (7, 9 e 12 tendas).
            new float2(-9, 0), new float2(4, -8), new float2(4, 8), new float2(-12, -6), new float2(-12, 6), new float2(-14, 0), new float2(8, -13), new float2(8, 13) };

        /// <summary>Ground at a column near a height: feet on something solid with room for a body.</summary>
        static bool GroundAt(ref VoxelReader world, int2 xz, int nearY, out int3 feet)
        {
            for (int d = 0; d <= 4; d++)
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    feet = new int3(xz.x, nearY + d * sign, xz.y);
                    if (world.IsLoaded(feet) && world.IsSolid(feet - new int3(0, 1, 0)) && !world.IsSolid(feet) && !world.IsSolid(feet + new int3(0, 1, 0)))
                        return true;
                    if (d == 0) break;
                }
            feet = default;
            return false;
        }

        Entity Structure(int campId, CampStructureKind kind, int3 cell, int slot = 0)
        {
            Entity e = EntityManager.CreateEntity(typeof(CampStructure));
            EntityManager.SetName(e, "CampStructure");
            EntityManager.SetComponentData(e, new CampStructure { CampId = campId, Kind = kind, Cell = cell, Health = CampRules.StructureHealth, Slot = slot });
            return e;
        }

        /// <summary>The structures that stand once (tents and the depot's piles are kept by the warriors
        /// and the supply). They are drawn with their models (OrcSigns): no blocks are put down, and
        /// the camp has no border (decided 19/12).</summary>
        void Lay(in OrcCamp camp, int3 banner, ref VoxelReader world)
        {
            Frame(camp, banner, out float2 f, out float2 s);
            int campId = camp.CampId;
            int3 c = camp.Center;
            // As colunas em volta carregam uma por quadro: o que não coube agora é posto quando o chão dele vier.
            bool Missing(CampStructureKind kind) => !OrcCamps.Structure(EntityManager, kind, out _, campId);
            if (Missing(CampStructureKind.Totem)) Structure(campId, CampStructureKind.Totem, c);
            if (Missing(CampStructureKind.Fire) && GroundAt(ref world, Offset(camp, f, s, 0, 3), c.y, out int3 fire)) Structure(campId, CampStructureKind.Fire, fire);
            if (Missing(CampStructureKind.Depot) && GroundAt(ref world, Offset(camp, f, s, -3, -3), c.y, out int3 depot)) Structure(campId, CampStructureKind.Depot, depot);
            if (Missing(CampStructureKind.Cage) && GroundAt(ref world, Offset(camp, f, s, -3, 3), c.y, out int3 cage)) Structure(campId, CampStructureKind.Cage, cage);
        }

        /// <summary>A tent for every two warriors: put up when they grow, taken down when they fall.</summary>
        void KeepTents(in OrcCamp camp, int3 banner, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            int want = OrcCamps.Tents(camp.Warriors, camp.Tier);
            var standing = new Dictionary<int, Entity>();
            using (var q = em.CreateEntityQuery(typeof(CampStructure)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    CampStructure s = em.GetComponentData<CampStructure>(e);
                    if (s.Kind == CampStructureKind.Tent && s.CampId == camp.CampId) standing[s.Slot] = e;
                }
            // O lugar sem chão (à beira de um barranco) é pulado, e a tenda vai no seguinte.
            int up_ = standing.Count;
            for (int slot = TentSpots.Length - 1; slot >= 0 && up_ > want; slot--)
                if (standing.TryGetValue(slot, out Entity spare)) { em.DestroyEntity(spare); up_--; }
            Frame(camp, banner, out float2 f, out float2 side);
            for (int slot = 0; slot < TentSpots.Length && up_ < want; slot++)
            {
                float2 spot = TentSpots[slot];
                if (standing.ContainsKey(slot) || math.cmax(math.abs(spot)) >= camp.Radius
                    || !GroundAt(ref world, Offset(camp, f, side, spot.x, spot.y), camp.Center.y, out int3 cell)) continue;
                Structure(camp.CampId, CampStructureKind.Tent, cell, slot);
                up_++;
            }
        }

        /// <summary>The depot shows its piles: none when supply is scant, one, two when plenty.</summary>
        void KeepDepot(in OrcCamp camp)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToEntityArray(Allocator.Temp);
            int want = OrcCamps.Piles(camp.Supply);
            foreach (Entity e in all)
            {
                CampStructure s = em.GetComponentData<CampStructure>(e);
                if (s.Kind != CampStructureKind.Depot || s.CampId != camp.CampId || s.Level == want) continue;
                s.Level = s.Burnt ? 0 : want;
                em.SetComponentData(e, s);
            }
        }

        /// <summary>The orcs who live in the camp: every warrior not out with the band, and the chief.
        /// One more stands among the tents when a warrior joins; one less when one falls.</summary>
        void KeepResidents(in OrcCamp camp, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            int home = 0, out_ = 0;
            bool chief = false;
            Entity spare = Entity.Null;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (!OrcCamps.Same(em, r.CampId, camp.CampId)) continue;
                    bool at = em.HasComponent<AtCamp>(e), band = em.HasComponent<Warband>(e);
                    if (r.Kind == RaiderKind.Chief) { chief |= at || band; continue; }
                    if (at && !band) { home++; spare = e; }
                    // Fora: o bando (reunindo-se também), a patrulha e o batedor (H1-2), a guarnição de um posto
                    // tomado (H2-4) e o bando de estrada (H2-3).
                    else if (band || em.HasComponent<OrcPatrol>(e) || em.HasComponent<OrcScout>(e) || em.HasComponent<OrcGarrison>(e) || em.HasComponent<RoadBand>(e)) out_++;
                }
            out_ += TownRaids.OrcsOut(em, camp.CampId); // H3-2: o bando contra uma vila vizinha
            int want = math.min(CampTiers.MostBodies, math.max(0, camp.Warriors - out_));
            if (home > want && spare != Entity.Null) em.DestroyEntity(spare); // one at a time
            else if (home < want) Settle(camp, RaiderKind.Raider, ref world);
            if (!chief && camp.ChiefAlive) Settle(camp, RaiderKind.Chief, ref world);
        }

        void Settle(in OrcCamp camp, RaiderKind kind, ref VoxelReader world)
        {
            int2 xz = camp.Center.xz + new int2(_random.NextInt(-4, 5), _random.NextInt(-4, 5));
            if (!Nav.TryStandNear(ref world, xz, camp.Center.y, 4, out int3 spot)) return;
            Entity e = Spawn(spot, kind, camp.CampId);
            EntityManager.AddComponentData(e, new AtCamp { Spot = spot });
        }

        /// <summary>An orc at the camp: the band waits round the totem; the rest by day among the tents, at night round the fire.</summary>
        void CampWalk(Entity e, ref Raider r, Entity colony, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            AtCamp home = em.GetComponentData<AtCamp>(e);
            if (now >= home.NextAt || now < home.NextAt - 2 * CampRules.IdleSeconds)
            {
                home.NextAt = now + CampRules.IdleSeconds * _random.NextFloat(0.5f, 1.5f);
                OrcCamps.Of(em, r.CampId, out _, out OrcCamp camp);
                int3 around = camp.Center;
                int reach = CampRules.GatherRing;
                if (!em.HasComponent<Warband>(e))
                {
                    bool night = em.GetComponentData<WorldTime>(colony).IsNight;
                    if (night && OrcCamps.Structure(em, CampStructureKind.Fire, out CampStructure fire, camp.CampId)) around = fire.Cell;
                    else if (!night) around = RandomTent(around, camp.CampId);
                    reach = 3;
                }
                int2 xz = around.xz + new int2(_random.NextInt(-reach, reach + 1), _random.NextInt(-reach, reach + 1));
                if (Nav.TryStandNear(ref world, xz, around.y, 2, out int3 spot))
                {
                    // The structures put no block down: a spot inside one (a tent, the depot) is moved
                    // out of it, to the first free spot round it (no more draws: the camp's chances stay as they were).
                    for (int ring = 2; ring <= 3 && OrcCamps.OnAStructure(em, spot); ring++)
                        foreach (int2 dir in Round)
                        {
                            if (Nav.TryStandNear(ref world, spot.xz + dir * ring, spot.y, 2, out int3 moved) && !OrcCamps.OnAStructure(em, moved)) { spot = moved; break; }
                        }
                    home.Spot = spot;
                }
                em.SetComponentData(e, home);
                r.HasPath = false;
            }
            GoTo(e, ref r, home.Spot, dt, now, ref world);
        }

        /// <summary>
        /// The village attacks the camp (H1-3): every orc at home goes for the nearest attacker on
        /// their feet within the camp or as far beyond it as the orcs chase (CampRules.ChaseBlocks).
        /// The blows are traded as in the village. False when there is nobody to go for.
        /// </summary>
        bool DefendCamp(Entity e, ref Raider r, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            if (!CampAssaults.Has(em, out _, out CampAssault assault) || !OrcCamps.Of(em, r.CampId, out _, out OrcCamp camp) || !OrcCamps.Same(em, assault.CampId, camp.CampId)) return false;
            float3 totem = VillagerBody.Centre(camp.Center);
            Entity foe = Entity.Null;
            float best = float.MaxValue;
            float3 foeAt = default;
            foreach (var s in _standing)
            {
                if (!em.HasComponent<Assaulting>(s.v) || em.GetComponentData<Assaulting>(s.v).Freed) continue;
                if (math.distance(s.at.xz, totem.xz) > camp.Radius + CampRules.ChaseBlocks) continue;
                float d = math.distance(s.at, r.Position);
                if (d < best) { best = d; foe = s.v; foeAt = s.at; }
            }
            if (foe == Entity.Null) return false;
            if (best > Combat.MeleeReach) GoTo(e, ref r, (int3)math.floor(foeAt + new float3(0f, 0.01f, 0f)), dt, now, ref world);
            else FaceAndStrike(ref r, foeAt, now);
            return true;
        }

        static readonly int2[] Round = { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1), new int2(1, 1), new int2(-1, 1), new int2(1, -1), new int2(-1, -1) };

        int3 RandomTent(int3 otherwise, int campId)
        {
            using var q = EntityManager.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToComponentDataArray<CampStructure>(Allocator.Temp);
            int tents = 0;
            foreach (CampStructure s in all) if (s.Kind == CampStructureKind.Tent && s.CampId == campId) tents++;
            if (tents == 0) return otherwise;
            int pick = _random.NextInt(tents);
            foreach (CampStructure s in all)
                if (s.Kind == CampStructureKind.Tent && s.CampId == campId && pick-- == 0) return s.Cell;
            return otherwise;
        }

        // ------------------------------------------------------------------ raiders

        void UpdateRaiders(Entity colony, int3 banner, float dt, double now)
        {
            EntityManager em = EntityManager;
            // Orcs on the road (BASE-2) are not in the world: no fight, no walk of their own.
            using var q = em.CreateEntityQuery(ComponentType.ReadWrite<Raider>(), ComponentType.Exclude<Travelling>());
            if (now >= _nextBarrierSync)
            {
                _nextBarrierSync = now + 1.0;
                Wreckage.SyncBarriers(em);
            }
            if (q.IsEmpty)
            {
                CleanUpRaidEdits(colony);
                _toldOfWreckage = _toldOfBreach = _toldOfLadders = _toldOfPassage = false;
                return;
            }
            using NativeArray<Entity> raiders = q.ToEntityArray(Allocator.Temp);
            bool bannerHome = Banners.AtHome(em);
            bool hasActiveRaid = false;
            foreach (Entity re in raiders)
                if (!Defense.AwayFromTheVillage(em, re) || em.HasComponent<PostRaider>(re)) { hasActiveRaid = true; break; }
            if (!hasActiveRaid) { CleanUpRaidEdits(colony); _toldOfWreckage = _toldOfBreach = _toldOfLadders = _toldOfPassage = false; }
            VoxelReader world = VoxelReader.Create(em);
            world.Barred = true;
            var fighters = new List<(Entity v, float3 at, Profession p, Equipment gear)>();
            _standing.Clear();
            _fallen.Clear();
            using (var vq = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = vq.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Villager villager = em.GetComponentData<Villager>(v);
                    // H2-3: os de fora da caravana vizinha lutam e apanham como os da vila.
                    if ((villager.IsTrader && !em.HasComponent<NeighbourFolk>(v)) || em.HasComponent<Captive>(v) || em.HasComponent<Travelling>(v)) continue;
                    float3 at = em.GetComponentData<VillagerBody>(v).Position;
                    // EXTRA-4: o caído que alguém leva para fora da luta não fica no chão para ser levado.
                    if (em.HasComponent<KnockedOut>(v)) { if (!em.HasComponent<CarriedOut>(v)) _fallen.Add((v, at)); continue; }
                    _standing.Add((v, at));
                    if (Travel.Escaping(em, v)) continue; // largou a luta: apanha, e não bate
                    if (em.HasComponent<VillagerTask>(v) && em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Dodge) continue; // saindo de uma área marcada: idem
                    // H2-6: e a milícia armada; H4-5: e o Druida em forma de lobo ou urso.
                    if (Professions.Fights(villager.Profession) || Militia.Fights(em, v) || Druids.Fights(em, v))
                        fighters.Add((v, at, villager.Profession, em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default));
                }
            _watchReach.Clear();
            foreach (var f in fighters)
                if (f.p == Profession.Archer && Lookouts.OnWatch(em, f.v, out int3 post))
                    _watchReach[f.v] = Lookouts.ReachBonus(Lookouts.Height(ref world, post));

            _sim ??= World.GetExistingSystemManaged<VillagerSystem>();
            _space ??= World.GetExistingSystemManaged<Hearth.Fighting.BodySpaceSystem>();
            _stepNow = now / Hearth.Fighting.CombatClock.Rate(em);
            // Each fighter fights one raider at a time: the nearest within reach that it can see.
            // Each engine likewise shoots at the nearest in its range.
            _aim.Clear();
            _better.Clear();
            _rangedFighter.Clear();
            _engineHit.Clear();
            Hearth.Fighting.BodyTable sizes = Hearth.Fighting.CombatBodies.Table;
            // A mesma medida de quem encosta (VillagerSystem.FarFrom): com duas, cada um parava achando que alcançava, e ninguém batia.
            bool bodies = Hearth.Fighting.CombatSheets.Ready;
            var spots = new NativeArray<float3>(raiders.Length, Allocator.Temp);
            var facingOf = new NativeArray<float>(raiders.Length, Allocator.Temp);
            var shapeOf = new NativeArray<Hearth.Fighting.BodyShape>(raiders.Length, Allocator.Temp);
            for (int i = 0; i < raiders.Length; i++)
            {
                Raider o = em.GetComponentData<Raider>(raiders[i]);
                spots[i] = o.Position;
                facingOf[i] = o.Heading;
                shapeOf[i] = Hearth.Fighting.CombatBodies.Of(sizes, o.Kind);
            }
            // BASE-5, 3.16: com um dos seus no meio, o arqueiro segura a flecha. O veterano procura outro lugar; o novato espera.
            bool lines = _sim?.TacticsOn == true;
            var alliesAt = new NativeArray<float3>(lines ? fighters.Count : 0, Allocator.Temp);
            for (int i = 0; i < alliesAt.Length; i++) alliesAt[i] = fighters[i].at;
            _sim?.HoldingFire.Clear();
            int shooting = -1;
            foreach (var f in fighters)
            {
                shooting++;
                bool better = em.GetComponentData<Villager>(f.v).IronSword;
                float reach = Combat.ReachOf(em, f.v, f.p, better) + (_watchReach.TryGetValue(f.v, out float up) ? up : 0f)
                    + (f.p == Profession.Archer && !better && f.gear.Longbow ? Combat.LongbowBonus : 0f); // H4-5
                int aim = -1;
                bool blocked = false;
                float nearest = reach;
                bool ranged = Combat.RangedOf(em, f.v, f.p);
                _rangedFighter.Add(ranged);
                if (lines && _sim.OrderOf(f.v, out var order) && (order.Looking || order.Move == Hearth.Fighting.FightMove.Flinch))
                {
                    _aim.Add(-1);
                    _better.Add(better);
                    continue;
                }
                Entity target = _sim?.TacticsOn == true && em.HasComponent<VillagerTask>(f.v) && em.GetComponentData<VillagerTask>(f.v) is { Kind: TaskKind.Defend } fight ? fight.Entity : Entity.Null;
                for (int i = 0; i < spots.Length; i++)
                {
                    float d = math.distance(f.at, spots[i]);
                    if (bodies && !ranged && d < 6f) d = Hearth.Fighting.CombatBodies.Reach(f.at, spots[i], facingOf[i], shapeOf[i]) - Hearth.Fighting.CombatBodies.Thick(shapeOf[i]);
                    // BASE-5, 3.16: quem tem um alvo escolhido bate nele, se o alcança e vê; senão, no mais perto.
                    // From up on a wall or a tower a bow carries farther.
                    float high = ranged ? math.clamp((f.at.y - spots[i].y) * Combat.ReachPerBlockOfHeight, 0f, Combat.MostReachFromHeight) : 0f;
                    bool chosen = raiders[i] == target && d - high <= reach;
                    if ((d - high > nearest && !chosen) || !Combat.Sees(ref world, f.at, spots[i])) continue;
                    if (lines && ranged && high <= 0.5f && Hearth.Fighting.TacticsJob.Blocked(alliesAt, shooting, f.at, spots[i])) { blocked = true; continue; }
                    nearest = chosen ? float.MinValue : d - high;
                    aim = i;
                }
                if (blocked && aim < 0) _sim.HoldingFire.Add(f.v);
                _aim.Add(aim);
                _better.Add(better);
            }
            // The siege engines shoot when loaded, and only with their crew standing at them.
            for (int i = 0; i < raiders.Length; i++) _engineHit.Add(0f);
            using (var eq = em.CreateEntityQuery(typeof(EngineCrew), typeof(MechanicalPart)))
            using (var engines = eq.ToEntityArray(Allocator.Temp))
                foreach (Entity engine in engines)
                {
                    MechanicalPart part = em.GetComponentData<MechanicalPart>(engine);
                    EngineCrew crew = em.GetComponentData<EngineCrew>(engine);
                    if (crew.Flying && now >= crew.LandsAt)
                    {
                        // The shot lands now, on whoever is there now: the stone on everyone on
                        // the mark, the bolt on the raider nearest where it was aimed.
                        bool stone = part.Kind == PartKind.Catapult;
                        float power = Combat.EngineAttack(part.Kind) * SiegeEngines.BaseReload(part.Kind) * (stone ? SiegeEngines.CatapultSpread : 1f);
                        // H4-6: com pote incendiário no estoque, a catapulta o atira: queima a madeira num raio de 2.
                        if (stone && Trade.TakeFromStock(em, Item.FirePot, 1)) Fire.Ignite(em, (int3)math.floor(crew.ShotTo), VolcanoRecipes.PotBurnRadius, now);
                        int struckOne = -1;
                        float nearestOne = stone ? SiegeEngines.AimRadius : EngineCrew.BoltSplash;
                        for (int i = 0; i < spots.Length; i++)
                        {
                            float d = math.distance(spots[i], crew.ShotTo);
                            if (d > nearestOne) continue;
                            if (stone) _engineHit[i] += power;
                            else { nearestOne = d; struckOne = i; }
                        }
                        if (struckOne >= 0) _engineHit[struckOne] += power;
                        crew.Flying = false;
                        em.SetComponentData(engine, crew);
                    }
                    if (!SiegeEngines.Is(part.Kind) || now < crew.ReadyAt || !MechanicsSystem.IsBuilt(em, engine)) continue;
                    if (!SiegeEngines.Manned(em, part, crew, out Entity loader, out Entity shooter)) continue;
                    float3 muzzle = SiegeEngines.Muzzle(part);
                    bool shot = false;
                    float3 struck = muzzle;
                    if (part.Kind == PartKind.Catapult)
                    {
                        // The stone lands on the mark, over whatever stands between: everyone there is hit.
                        if (!crew.HasAim) continue;
                        float3 mark = VillagerBody.Centre(crew.Aim);
                        struck = mark;
                        for (int i = 0; i < spots.Length; i++)
                        {
                            if (math.distance(spots[i], mark) > SiegeEngines.AimRadius) continue;
                            shot = true;
                        }
                    }
                    else
                    {
                        // The bolt goes to the nearest raider in reach with a clear line.
                        int aim = -1;
                        float nearest = Engineers.Reach(em, engine) + SiegeEngines.AimBonus(em, shooter); // H2-6: mão do mestre, lente
                        for (int i = 0; i < spots.Length; i++)
                        {
                            float d = math.distance(muzzle, spots[i]);
                            if (d > nearest || !Combat.Sees(ref world, muzzle - new float3(0f, 1.2f, 0f), spots[i])) continue;
                            nearest = d;
                            aim = i;
                        }
                        if (aim >= 0)
                        {
                            struck = spots[aim];
                            shot = true;
                        }
                    }
                    if (!shot) continue;
                    crew.ReadyAt = now + SiegeEngines.ReloadSeconds(em, part.Kind, loader);
                    crew.ShotAt = now; crew.ShotFrom = muzzle; crew.ShotTo = struck; crew.HasShot = true; crew.Flying = true;
                    crew.LandsAt = now + math.distance(muzzle, struck) / (part.Kind == PartKind.Catapult ? EngineCrew.StoneSpeed : EngineCrew.BoltSpeed);
                    em.SetComponentData(engine, crew);
                    int learned = SiegeEngines.Taught(em, part) ? 2 : 1;
                    SiegeEngines.Practise(em, shooter, learned);
                    if (loader != shooter) SiegeEngines.Practise(em, loader, learned);
                }
            spots.Dispose();

            MarkPlaces(raiders);
            _fauna ??= World.GetExistingSystemManaged<WildFaunaSystem>();
            for (int index = 0; index < raiders.Length; index++)
            {
                Entity e = raiders[index];
                // A fresh look at the world for each: the one before may have changed it (an orc
                // home or gone, a route planned on the road) and the reader's cache with it.
                world = VoxelReader.Create(em);
                world.Barred = true;
                _stepper = e;
                _stepWorld = world;
                Raider r = em.GetComponentData<Raider>(e);
                float3 before = r.Position;
                r.Moving = false;
                bool stunned = now < r.StunnedUntil;

                // The fight: the fighters aiming at it hit; it hits back the nearest one in melee reach.
                bool hurt = false, engaged = false;
                int facing = -1;
                float facingAt = Combat.MeleeReach;
                // H2-3: quem luta no bando de estrada vai até quem defende (não para no caminho).
                bool presses = em.HasComponent<RoadBand>(e) && em.GetComponentData<RoadBand>(e).Role == RoadBandRole.Fight;
                for (int fi = 0; fi < fighters.Count; fi++)
                {
                    var f = fighters[fi];
                    float d = math.distance(f.at, r.Position);
                    if (!_rangedFighter[fi] && d <= Combat.HoldReach && !presses) engaged = true; // held by the guard coming at it
                    // Quem interrompeu o ataque continua ao alcance do orc.
                    if (_aim[fi] != index)
                    {
                        if (!lines || d > Combat.MeleeReach || d >= facingAt ||
                            !_sim.OrderOf(f.v, out var mind) || !(mind.Looking || mind.Move == Hearth.Fighting.FightMove.Flinch)
                            || !Combat.Sees(ref world, r.Position, f.at)) continue;
                        facingAt = d;
                        facing = fi;
                        continue;
                    }
                    r.Health -= Combat.Hit(Combat.AttackOf(em, f.v, f.p, _better[fi]) * Pieces.GearFactor(em, f.v, weapon: true) + Combat.ArrowBonus(em, f.v) + VillagerTraits.OrcAttack(em.GetComponentData<Villager>(f.v)) + Alchemy.AttackBonus(em, f.v, living: true), War.RaiderDefense(em, e, r.Kind)) * dt;
                    if (!Professions.Fights(f.p) && Militia.Fights(em, f.v)) Militia.Practise(em, f.v, dt, Settlements.HomeOf(em, f.v)); // H2-6: aprende como guarda
                    r.StruckBy = f.v;
                    hurt = true;
                    if (bodies) d = Hearth.Fighting.CombatBodies.Reach(r.Position, f.at, em.GetComponentData<VillagerBody>(f.v).Heading, sizes.Villager) - Hearth.Fighting.CombatBodies.Thick(shapeOf[index]);
                    float seems = d - (_sim?.ThreatOf(f.v) ?? 0f); // a linha de frente chama a atenção
                    if (d <= Combat.MeleeReach && seems <= facingAt && em.Exists(f.v) && !em.HasComponent<KnockedOut>(f.v)) { facingAt = seems; facing = fi; }
                }
                bool blind = DruidSpells.Blind(em, e); // EXTRA-13: cercado pela Revoada, erra o golpe
                if (!stunned && !blind && facing >= 0)
                {
                    var f = fighters[facing];
                    FaceAndStrike(ref r, f.at, now);
                    engaged = true; // a fighter on it in melee: it stands and fights
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(f.v);
                    Villager fv = em.GetComponentData<Villager>(f.v);
                    // A ameaça precisa chegar à tática para que a segunda linha possa se cobrir.
                    if (lines)
                    {
                        VillagerBody defending = em.GetComponentData<VillagerBody>(f.v);
                        defending.ThreatUntil = math.max(defending.ThreatUntil, now + 1.0);
                        em.SetComponentData(f.v, defending);
                    }
                    n.Health -= Combat.WoundRate(War.RaiderAttack(em, e, r.Kind), Druids.DefenseOf(em, f.v, f.p, f.gear) * Pieces.GearFactor(em, f.v, weapon: false) + VillagerTraits.DefenseBonus(fv) + Alchemy.DefenseBonus(em, f.v), fv.Stats.MaxHealth) / Druids.HealthFactor(em, f.v) * dt * (lines ? Defense.Exposure(em, f.v, now) : 1f);
                    if (n.Health <= 0.1f) { n.Health = 0.1f; em.SetComponentData(f.v, n); Defense.KnockDown(em, f.v, now); }
                    else em.SetComponentData(f.v, n);
                }
                // What the engines landed on it this moment.
                if (_engineHit[index] > 0f)
                {
                    r.Health -= Combat.Hit(_engineHit[index], War.RaiderDefense(em, e, r.Kind));
                    hurt = true;
                }
                // No fighter at hand: it hits whoever else stands within reach.
                if (!hurt && !stunned && !blind && r.State == RaiderState.Approach) HitBystander(ref r, dt, now);
                if (r.Health <= 0f)
                {
                    Defeated(e, r, now);
                    continue;
                }
                // H2-3: o bando de estrada não foge ferido: luta até não ter inimigo de pé, e a pilha só cai com ele morto.
                bool roadBand = em.HasComponent<RoadBand>(e);
                if (hurt && !roadBand && r.Kind != RaiderKind.Chief && r.Health < r.MaxHealth * 0.3f && r.State == RaiderState.Approach)
                {
                    r.State = RaiderState.Flee; // badly hurt: it runs
                    r.HasPath = false;
                }
                if (hurt && !roadBand && r.LootCount > 0 && r.Health < r.MaxHealth * 0.3f)
                {
                    // Too hurt to hold on to what it stole: it drops it and runs.
                    StockpileOps.Drop(em, r.Loot, r.LootCount, r.Feet);
                    Pieces.Recovered(em, r.Loot, r.LootCount, Settlements.Of(em, (float3)r.Feet)); // Ofícios: a peça cai com o saque
                    r.LootCount = 0;
                }

                // Snares and traps: whoever steps in one is down for a while.
                if (hurt || engaged || stunned) r.CaptureSeconds = 0f;
                if (stunned) { em.SetComponentData(e, r); continue; }
                if (TrapAt(r.Feet))
                {
                    r.CaptureSeconds = 0f;
                    r.StunnedUntil = now + 10.0;
                    em.SetComponentData(e, r);
                    continue;
                }

                // BASE-5, 3.14: uma fera em cima dele ou de um dos seus: para e revida (o dano é da fauna, pela conta única).
                float3 beast = default;
                float touch = 0f;
                if (!engaged && (_fauna != null && _fauna.HoldsRaider(e, out beast, out touch) || WildSpells.Holds(em, e, out beast, out touch)))
                {
                    if (math.distance(r.Position, beast) <= touch) FaceAndStrike(ref r, beast, now);
                    else
                    {
                        GoTo(e, ref r, (int3)math.floor(beast), dt, now, ref world);
                        float gone = math.distance(before, r.Position);
                        r.Moving = gone > 0.0001f;
                        r.Stride += gone * 3.4f;
                    }
                    em.SetComponentData(e, r);
                    continue;
                }

                if (engaged)
                {
                    // H2-4: no posto, preso por um lutador fora do alcance do golpe (na diagonal), chega mais perto.
                    if (!hurt && facing < 0 && (em.HasComponent<OrcGarrison>(e) || em.HasComponent<PostRaider>(e))) CloseOnFighter(ref r, fighters, dt, ref world);
                    em.SetComponentData(e, r);
                    continue; // held in the fight
                }
                if (em.HasComponent<EventOrc>(e))
                    EventOrcWalk(e, ref r, dt, now, ref world); // H4-7: a cratera, o clã em viagem, o acampamento do clã
                else if (em.HasComponent<OrcPatrol>(e))
                    PatrolWalk(e, ref r, colony, dt, now, ref world);
                else if (em.HasComponent<OrcScout>(e))
                    ScoutWalk(e, ref r, dt, now, ref world);
                else if (em.HasComponent<RoadBand>(e))
                    RoadBandWalk(e, ref r, dt, now, ref world); // H2-3: o bando de estrada
                else if (em.HasComponent<AtCamp>(e))
                {
                    if (!DefendCamp(e, ref r, dt, now, ref world)) CampWalk(e, ref r, colony, dt, now, ref world);
                }
                else if (em.HasComponent<OrcGarrison>(e))
                    GarrisonWalk(e, ref r, dt, now, ref world); // H2-4: de guarda num posto tomado
                else if (em.HasComponent<NeighbourSoldier>(e) && SoldierWalk(e, ref r, colony, banner, dt, now, ref world, bannerHome))
                {
                    // H3-2: soldado de vila inimiga (de guarda em casa, ou indo ao estandarte).
                }
                else if (em.HasComponent<TownRaider>(e))
                {
                    // H3-2: o bando que ataca uma vila vizinha; ferido, foge e some.
                    if (r.State == RaiderState.Flee) r.State = RaiderState.Gone;
                    else TownRaidWalk(e, ref r, dt, now, ref world);
                }
                else if (em.HasComponent<PostRaider>(e) && r.State == RaiderState.Approach && !em.HasComponent<OnJourney>(e))
                {
                    // H2-4: o bando num posto (os caídos primeiro, como na vila).
                    if (!Hunt(e, ref r, dt, now, ref world, fighters)) PostWalk(e, ref r, dt, now, ref world);
                }
                else if ((r.State == RaiderState.Flee || ByTheCamp(r)) && em.HasComponent<Warband>(e) && !em.HasComponent<OnJourney>(e) && GoHome(e, ref r, now))
                {
                    // On its way home (or in the camp now).
                }
                else if (r.Kind == RaiderKind.Chief && r.State == RaiderState.Approach && !em.HasComponent<OnJourney>(e) && bannerHome && !em.HasComponent<NeighbourSoldier>(e))
                {
                    TakeBanner(e, ref r, banner, dt, now, ref world);
                }
                else if (em.HasComponent<NeighbourSoldier>(e) && !em.HasComponent<OnJourney>(e))
                    Walk(e, ref r, colony, banner, dt, now, ref world); // H3-2: o soldado saqueia (não leva cativo)
                else if (!Hunt(e, ref r, dt, now, ref world, fighters))
                {
                    // An orc of a travelling group: back to the road, or at the enemy where they met
                    // (BASE-2); one running home with the band fights there too, cornered.
                    bool journey = em.HasComponent<OnJourney>(e);
                    if ((r.State == RaiderState.Approach || journey) && Travel.Steer(em, e, r.Position, out int3 goal)) GoTo(e, ref r, goal, dt, now, ref world);
                    else if (!journey) Walk(e, ref r, colony, banner, dt, now, ref world);
                }
                float distance = math.distance(before, r.Position);
                r.Moving = distance > 0.0001f;
                r.Stride += distance * 3.4f;
                if (r.Carrying != Entity.Null && em.Exists(r.Carrying))
                {
                    // The captive goes where the captor goes.
                    VillagerBody b = em.GetComponentData<VillagerBody>(r.Carrying);
                    b.Position = r.Position;
                    em.SetComponentData(r.Carrying, b);
                }
                if (r.State == RaiderState.Gone)
                {
                    if (r.LootCount > 0)
                        ColonyLog.Post(em, $"{(em.HasComponent<NeighbourSoldier>(e) ? "Um soldado inimigo" : "Um orc")} fugiu com {r.LootCount} {ItemCatalog.Name(r.Loot).ToLowerInvariant()}.", MessageKind.Danger);
                    if (r.Carrying != Entity.Null && em.Exists(r.Carrying)) TakenToTheCamp(r.Carrying, now, r.CampId);
                    em.DestroyEntity(e);
                    if (r.LootCount > 0) Pieces.OrcsGone(em); // Ofícios: a peça some com quem fugiu do mapa
                    continue;
                }
                em.SetComponentData(e, r);
            }
            if (_space == null) KeepApart(dt, now); // mundos sem a simulação de corpos
        }

        bool TrapAt(int3 cell)
        {
            Entity part = MechanicsApi.PartAt(EntityManager, cell);
            return part != Entity.Null && EntityManager.HasComponent<MechanicalPart>(part) && EntityManager.GetComponentData<MechanicalPart>(part).Kind == PartKind.Trap;
        }

        readonly List<(Entity v, float3 at)> _standing = new List<(Entity, float3)>();
        readonly List<(Entity v, float3 at)> _fallen = new List<(Entity, float3)>();

        /// <summary>An orc with no fighter on it hits the nearest villager standing within reach.</summary>
        void HitBystander(ref Raider r, float dt, double now)
        {
            EntityManager em = EntityManager;
            Entity best = Entity.Null;
            float bestD = Combat.MeleeReach;
            foreach (var p in _standing)
            {
                if (math.distancesq(p.at, r.Position) > 9f) continue;
                float d = _space == null ? math.distance(p.at, r.Position) : Hearth.Fighting.CombatBodies.Reach(r.Position, p.at, em.Exists(p.v) ? em.GetComponentData<VillagerBody>(p.v).Heading : 0f, Hearth.Fighting.CombatBodies.Table.Villager) - Hearth.Fighting.CombatBodies.Thick(Hearth.Fighting.CombatBodies.Of(Hearth.Fighting.CombatBodies.Table, r.Kind));
                if (d <= bestD && em.Exists(p.v) && !em.HasComponent<KnockedOut>(p.v)) { bestD = d; best = p.v; }
            }
            if (best == Entity.Null) return;
            var civilian = em.GetComponentData<Villager>(best);
            // H2-6: o civil não revida (só o lutador e a milícia armada, que já estão na luta).
            if (!Professions.Fights(civilian.Profession)) Defense.WarnVictim(em, best, r.Position, "um orc", now);
            FaceAndStrike(ref r, em.GetComponentData<VillagerBody>(best).Position, now);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(best);
            n.Health -= Combat.WoundRate(Combat.RaiderAttack(r.Kind), 1f, em.GetComponentData<Villager>(best).Stats.MaxHealth) * dt * Defense.Exposure(em, best, now);
            if (n.Health <= 0.1f) { n.Health = 0.1f; em.SetComponentData(best, n); Defense.KnockDown(em, best, now); }
            else em.SetComponentData(best, n);
        }

        static void FaceAndStrike(ref Raider r, float3 target, double now)
        {
            float3 delta = target - r.Position;
            r.Heading = math.atan2(delta.x, delta.z);
            r.StrikeUntil = now + 0.35;
        }

        /// <summary>Is a fighter standing near this fallen villager?</summary>
        static bool Defended(float3 at, List<(Entity v, float3 at, Profession p, Equipment gear)> fighters)
        {
            foreach (var f in fighters) if (math.distance(f.at, at) <= Combat.DefendRadius) return true;
            return false;
        }

        /// <summary>
        /// The fallen: the captor goes for anyone lying wounded and carries them off; any other orc
        /// goes for someone lying near with no fighter by them, and kills them. True while busy with
        /// that this frame (walking there, or at it); false to get on with the stockpiles.
        /// </summary>
        bool Hunt(Entity e, ref Raider r, float dt, double now, ref VoxelReader world, List<(Entity v, float3 at, Profession p, Equipment gear)> fighters)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<RaiderStep> steps = em.GetBuffer<RaiderStep>(e);
            if (r.State != RaiderState.Approach || r.Carrying != Entity.Null || _fallen.Count == 0) return StopHunting(ref r, steps);
            bool captor = r.Kind == RaiderKind.Captor && !CageFull(r.CampId);
            Entity prey = Entity.Null;
            float3 preyAt = default;
            float bestD = captor ? 48f : Combat.PreyRadius;
            foreach (var f in _fallen)
            {
                if (!em.Exists(f.v) || !em.HasComponent<KnockedOut>(f.v)) continue;
                float d = math.distance(f.at, r.Position);
                if (d > bestD) continue;
                if (!captor && Defended(f.at, fighters)) continue;
                bestD = d;
                prey = f.v;
                preyAt = f.at;
            }
            if (prey == Entity.Null || (prey == r.Prey && !r.Hunting && now < r.PreyRetryAt)) return StopHunting(ref r, steps);

            if (math.distance(r.Position.xz, preyAt.xz) <= 1.6f && math.abs(r.Position.y - preyAt.y) <= 2.5f)
            {
                r.Prey = prey;
                if (captor)
                {
                    r.WorkTimer += dt;
                    if (r.WorkTimer >= Combat.PickUpSeconds) Capture(e, ref r, prey, steps);
                    return true;
                }
                KnockedOut down = em.GetComponentData<KnockedOut>(prey);
                down.Finishing += dt;
                if (down.Finishing < Combat.FinishSeconds)
                {
                    em.SetComponentData(prey, down);
                    return true;
                }
                StopHunting(ref r, steps);
                Defense.Die(em, prey, "os orcs atacaram quando não havia ninguém por perto para defender");
                return true;
            }
            if (!r.Hunting || prey != r.Prey || now >= r.RepathAt)
            {
                r.Prey = prey;
                r.RepathAt = now + 2.0;
                r.WorkTimer = 0f;
                int3 feet = (int3)math.floor(preyAt + new float3(0f, 0.01f, 0f));
                _goals.Clear();
                Nav.WorkSpots(ref world, feet, _goals);
                _goals.Add(feet);
                if (!FindPath(r.Feet, ref world, steps, ref r))
                {
                    StopHunting(ref r, steps);
                    r.Prey = prey;
                    r.PreyRetryAt = now + 6.0; // no way there now: the piles, and a look again later
                    return false;
                }
                r.Hunting = true;
            }
            Step(ref r, steps, dt);
            if (r.Next >= steps.Length) r.RepathAt = now + 1.0; // as near as it gets: look again soon
            return true;
        }

        bool StopHunting(ref Raider r, DynamicBuffer<RaiderStep> steps)
        {
            if (r.Hunting)
            {
                r.Hunting = false;
                r.HasPath = false;
                steps.Clear();
                r.Next = 0;
            }
            r.Prey = Entity.Null;
            return false;
        }

        /// <summary>A jaula do acampamento dele está cheia (EXTRA-11, 11): ele luta em vez de levar mais alguém.</summary>
        bool CageFull(int campId)
        {
            EntityManager em = EntityManager;
            return Fame.On(em) && OrcCamps.Of(em, campId, out _, out OrcCamp camp) && Defense.Captives(em, camp.CampId).Count >= CampTiers.CageHolds(camp.Tier);
        }

        /// <summary>The captor picks a fallen villager up and runs for the camp with them.</summary>
        void Capture(Entity e, ref Raider r, Entity prey, DynamicBuffer<RaiderStep> steps)
        {
            EntityManager em = EntityManager;
            StopHunting(ref r, steps);
            em.RemoveComponent<KnockedOut>(prey);
            em.AddComponentData(prey, new Captive { Carrier = e, CampId = OrcCamps.IdOf(em, r.CampId) });
            Alchemy.Lose(em, prey); // H4-2: a dose vai com ele e se perde
            em.SetComponentData(prey, new PathState());
            r.Carrying = prey;
            r.WorkTimer = 0f;
            r.State = RaiderState.Flee;
            r.HasPath = false;
            Lives.OnTaken(em, prey); // H3-4: friends feel it
            Militia.OnLost(em, prey); // H2-6
            ColonyLog.Post(em, $"Um orc sequestrador está levando {em.GetComponentData<Villager>(prey).Name}! Derrube o orc antes que fuja.", MessageKind.Danger, r.Feet, prey);
        }

        /// <summary>The captor got away some other way than the road home: the captive is held in
        /// the camp's cage, to be ransomed or rescued in time.</summary>
        void TakenToTheCamp(Entity v, double now, int campId)
        {
            EntityManager em = EntityManager;
            int hours = OrcCamps.Hold(em, v, now, campId);
            if (OrcCamps.Of(em, campId, out _, out OrcCamp camp) && camp.Built)
            {
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Position = VillagerBody.Centre(OrcCamps.CageCell(em, campId));
                em.SetComponentData(v, b);
            }
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} foi parar na jaula dos orcs! Pague o resgate ({Defense.Ransom(em, v)} moedas) ou mande lutadores. Quem não for salvo em {hours} horas morre.", MessageKind.Danger, null, v);
        }

        /// <summary>Captives at the camp: a warning when time is short, death when it runs out. One
        /// whose captor is gone some other way is at the camp too.</summary>
        void UpdateCaptives(double now)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(Captive));
            if (q.IsEmpty) return;
            using var held = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in held)
            {
                if (!em.Exists(v)) continue;
                Captive c = em.GetComponentData<Captive>(v);
                if (!c.AtCamp)
                {
                    if (c.Carrier != Entity.Null && em.Exists(c.Carrier)) continue;
                    TakenToTheCamp(v, now, c.CampId);
                    continue;
                }
                if (now >= c.KillAt)
                {
                    Defense.Die(em, v, "o resgate não chegou a tempo no acampamento orc");
                    continue;
                }
                if (!c.Warned && c.KillAt - now < WorldTime.DayLength / 4.0)
                {
                    c.Warned = true;
                    em.SetComponentData(v, c);
                    ColonyLog.Post(em, $"Restam poucas horas para resgatar {em.GetComponentData<Villager>(v).Name} do acampamento orc.", MessageKind.Danger, null, v);
                }
            }
        }

        /// <summary>Brought down: what it took drops where it fell, a captive with it (still wounded);
        /// the chief leaves its banner as a trophy. The camp counts one less.</summary>
        void Defeated(Entity e, in Raider r, double now)
        {
            EntityManager em = EntityManager;
            int3 at = r.Feet;
            if (r.LootCount > 0)
            {
                StockpileOps.Drop(em, r.Loot, r.LootCount, at);
                Pieces.Recovered(em, r.Loot, r.LootCount, Settlements.Of(em, (float3)at)); // Ofícios: a peça cai com o saque
            }
            if (!r.FellToABeast)
            {
                Deeds.Add(em, r.StruckBy, DeedKind.Beaten);
                AncientForests.FoeKilled(em, r.Position); // H4-5: orc morto dentro da floresta, +3
            }
            if (r.Carrying != Entity.Null && em.Exists(r.Carrying))
            {
                Entity v = r.Carrying;
                em.RemoveComponent<Captive>(v);
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Position = VillagerBody.Centre(at);
                em.SetComponentData(v, b);
                Defense.KnockDown(em, v, now);
            }
            if (em.HasComponent<EventOrc>(e) && Migration.OfClan(em.GetComponentData<EventOrc>(e).Kind))
            {
                // H4-7: um orc do clã (em viagem): o clã perde 1, não o acampamento de H1-1.
                Migration.ClanOrcFell(em, e);
                ColonyLog.Post(em, "Um orc do clã foi morto.", MessageKind.Danger, at);
                em.DestroyEntity(e);
                return;
            }
            if (em.HasComponent<NeighbourSoldier>(e))
            {
                // H3-2: um soldado de vila inimiga (com o estandarte, ele cai ali); a vila dele perde 1.
                if (em.HasComponent<BannerTaker>(e)) Banners.ChiefFell(em, at, now);
                War.SoldierFell(em, e, at, now);
                em.DestroyEntity(e);
                return;
            }
            if (r.Kind == RaiderKind.Chief)
            {
                Banners.ChiefFell(em, at, now); // carrying the village's banner: it drops here (H1-4)
                if (r.FellToABeast) ColonyLog.Post(em, "O chefe orc caiu para uma fera.", MessageKind.Info, at);
                else
                {
                    StockpileOps.Drop(em, Item.Trophy, 1, at);
                    ColonyLog.Post(em, "O chefe orc foi derrotado, deixando o estandarte: um troféu para a vila!", MessageKind.Goal, at);
                    TownStances.OnVictory(em);
                }
            }
            else if (r.FellToABeast) ColonyLog.Post(em, r.LootCount > 0 ? "Uma fera matou um orc, que largou o que roubou." : "Uma fera matou um orc.", MessageKind.Info, at);
            else ColonyLog.Post(em, r.LootCount > 0 ? "Um orc foi morto e largou o que roubou." : "Um orc foi morto.", MessageKind.Danger, at);
            // The camp has one warrior less (the chief: a new one in some days), wherever it fell.
            if (em.HasComponent<Warband>(e) && OrcCamps.Of(em, r.CampId, out Entity from, out OrcCamp its) && its.BandSize > 0)
            {
                its.BandLost++;
                em.SetComponentData(from, its);
            }
            OrcCamps.Fallen(em, r.Kind, now, r.CampId);
            if (em.HasComponent<OrcPatrol>(e)) PatrolFell(now, r.CampId);
            em.DestroyEntity(e);
        }

        /// <summary>
        /// The chief makes for the banner and stands by it (with walls in the way it breaks
        /// through, as anyone). Only a chief takes it, and the taking is the colony's meter
        /// (H1-4: BannerLife), which runs on who stands round the banner, not on the chief's blows.
        /// </summary>
        void TakeBanner(Entity e, ref Raider r, int3 banner, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            if (math.distance(r.Position, VillagerBody.Centre(banner)) <= 1.5f) return; // there: it holds the spot
            var steps = em.GetBuffer<RaiderStep>(e);
            if (r.HasGate && r.Next >= steps.Length)
            {
                ForceGate(ref r, dt, now);
                return;
            }
            if (AtSiege(r, steps) && Besiege(e, ref r, banner, dt, now, ref world)) return;
            if (MayPlan(r, steps, now))
            {
                _goals.Clear();
                _goals.Add(banner);
                r.RepathAt = now + 3.0;
                r.HasGate = false;
                if (!FindPath(r.Feet, ref world, steps, ref r) && !ToTheGate(ref world, steps, ref r)
                    && !Besiege(e, ref r, banner, dt, now, ref world) && !ComeCloser(ref r, banner, em.GetBuffer<RaiderStep>(e), ref world))
                {
                    NoWay(ref r, em.GetBuffer<RaiderStep>(e)); // tenta de novo daqui a pouco (ninguém fica fora de alcance)
                    return;
                }
                steps = em.GetBuffer<RaiderStep>(e);
                if (r.Next >= steps.Length) NoWay(ref r, steps); // no cerco, sem ter de andar agora
            }
            Step(ref r, steps, dt);
        }

        /// <summary>To the nearest pile with something in it; there, take what it can carry; then back
        /// home and away. With no way in, the band makes one (Besiege).</summary>
        void Walk(Entity e, ref Raider r, Entity colony, int3 banner, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<RaiderStep> steps = em.GetBuffer<RaiderStep>(e);
            if (r.State == RaiderState.Approach && r.Next >= steps.Length && r.HasGate)
            {
                ForceGate(ref r, dt, now);
                return;
            }
            if (r.State == RaiderState.Approach) SmashNearby(ref r, now);
            steps = em.GetBuffer<RaiderStep>(e);
            if (r.State == RaiderState.Approach && AtSiege(r, steps) && Besiege(e, ref r, banner, dt, now, ref world)) return;
            steps = em.GetBuffer<RaiderStep>(e);
            if (r.State == RaiderState.Approach && r.Next >= steps.Length)
            {
                // Arrived (or no path yet): at a pile, steal; else plan the way to one.
                Entity pile = NearestPileWithItems(r.Position, out int3 pileCell);
                // Empty stockpiles do not make a raid vanish at the edge of the map.
                int3 destination = pile == Entity.Null ? banner : pileCell;
                if (math.distance(r.Position, VillagerBody.Centre(destination)) < 1.8f)
                {
                    if (pile == Entity.Null) { r.State = RaiderState.Flee; r.HasPath = false; }
                    else Steal(ref r, pile, em.HasComponent<NeighbourSoldier>(e));
                }
                else if (now >= r.RepathAt)
                {
                    r.RepathAt = now + 4.0;
                    _goals.Clear();
                    Nav.WorkSpots(ref world, destination, _goals);
                    _goals.Add(destination);
                    if (!FindPath(r.Feet, ref world, steps, ref r) && !ToTheGate(ref world, steps, ref r)
                        && !Besiege(e, ref r, destination, dt, now, ref world))
                        ComeCloser(ref r, destination, em.GetBuffer<RaiderStep>(e), ref world); // sem plano agora: tenta de novo daqui a pouco
                    steps = em.GetBuffer<RaiderStep>(e);
                }
            }
            if (r.State == RaiderState.Flee && !r.HasPath)
            {
                _goals.Clear();
                _goals.Add(r.Home);
                if (!FindPath(r.Feet, ref world, steps, ref r) || r.Feet.Equals(r.Home)) { r.State = RaiderState.Gone; return; }
            }
            if (r.Next < steps.Length) Step(ref r, steps, dt);
            else if (r.State == RaiderState.Flee) r.State = RaiderState.Gone; // home: away into the wild
        }

        /// <summary>É hora de procurar caminho? Quando algo mudou (HasPath apagado), quando acabou de andar o
        /// que tinha, ou no prazo (RepathAt). Sem saída (NoWay), só no prazo: nunca a cada quadro.</summary>
        static bool MayPlan(in Raider r, DynamicBuffer<RaiderStep> steps, double now) =>
            !r.HasPath || now >= r.RepathAt || (steps.Length > 0 && r.Next >= steps.Length);

        /// <summary>Procurou e não achou (ou não tem de andar): fica sem passos até o prazo.</summary>
        static void NoWay(ref Raider r, DynamicBuffer<RaiderStep> steps)
        {
            steps.Clear();
            r.Next = 0;
            r.HasPath = true;
        }

        /// <summary>Walks to a cell (as near as it can get), planning again now and then; there, it stands.</summary>
        void GoTo(Entity e, ref Raider r, int3 goal, float dt, double now, ref VoxelReader world)
        {
            DynamicBuffer<RaiderStep> steps = EntityManager.GetBuffer<RaiderStep>(e);
            if (math.distance(r.Position.xz, VillagerBody.Centre(goal).xz) <= Combat.MeleeReach * 0.5f && math.abs(r.Position.y - goal.y) <= 2.5f) return;
            if (MayPlan(r, steps, now))
            {
                r.RepathAt = now + 1.5;
                _goals.Clear();
                Nav.WorkSpots(ref world, goal, _goals);
                _goals.Add(goal);
                if (!FindPath(r.Feet, ref world, steps, ref r)) { NoWay(ref r, steps); return; }
            }
            Step(ref r, steps, dt);
        }

        void Step(ref Raider r, DynamicBuffer<RaiderStep> steps, float dt)
        {
            NoRoomAhead(ref r, steps);
            while (r.Held > 0f && r.Next + 1 < steps.Length && Narrows.Past(r.Position, steps[r.Next].Cell, steps[r.Next + 1].Cell)) r.Next++;
            if (_space != null && r.Next < steps.Length && !_space.Narrows.MayStep(_stepper, r.Position, steps[r.Next].Cell, steps[math.min(r.Next + 1, steps.Length - 1)].Cell, ref _stepWorld, _stepNow))
            {
                // A vez na porta é de outro: abre espaço para ele.
                if (_space.Narrows.BackOff(r.Position, out float2 away)) Hearth.Fighting.CombatGround.Step(ref _stepWorld, ref r.Position, away, Combat.RaiderSpeed * dt * 0.6f, 1);
                return;
            }
            float budget = Combat.RaiderSpeed * dt;
            while (budget > 0f && r.Next < steps.Length)
            {
                float3 target = VillagerBody.Centre(steps[r.Next].Cell);
                float3 d = target - r.Position;
                float dist = math.length(d);
                if (dist <= budget) { r.Position = target; budget -= dist; r.Next++; }
                else { r.Position += d / dist * budget; budget = 0f; }
                if (math.lengthsq(d.xz) > 1e-6f) r.Heading = math.atan2(d.x, d.z);
            }
        }

        /// <summary>No way in and no wall within arm's reach yet: it walks as near the target as it
        /// can get, along the line between them, and breaks in from there.</summary>
        bool ComeCloser(ref Raider r, int3 target, DynamicBuffer<RaiderStep> steps, ref VoxelReader world)
        {
            float2 back = math.normalizesafe((float2)(r.Feet.xz - target.xz));
            float far = math.distance((float2)r.Feet.xz, (float2)target.xz);
            for (int tries = 0, d = 3; tries < 8 && d < far - 2f; tries++, d += 3)
            {
                if (!Nav.TryStandNear(ref world, target.xz + (int2)math.round(back * d), target.y, 3, out int3 near)) continue;
                _goals.Clear();
                _goals.Add(near);
                if (FindPath(r.Feet, ref world, steps, ref r)) return true;
            }
            return false;
        }

        /// <summary>No way round: is there one through a door or gate? Then it walks up to the first
        /// one shut in its path and forces it (ForceGate).</summary>
        bool ToTheGate(ref VoxelReader world, DynamicBuffer<RaiderStep> steps, ref Raider r)
        {
            world.Barred = false;
            bool through = FindPath(r.Feet, ref world, steps, ref r);
            world.Barred = true;
            if (!through) return false;
            for (int i = 0; i < steps.Length; i++)
            {
                if (!world.IsBarrier(steps[i].Cell)) continue;
                r.Gate = steps[i].Cell;
                r.HasGate = true;
                r.ForceTimer = 0f;
                steps.ResizeUninitialized(i);
                return true;
            }
            // Nothing shut on the way after all (it was forced meanwhile): walk it.
            return true;
        }

        /// <summary>At a shut door or gate: seconds of work, then it is broken and stands open until
        /// a villager mends it.</summary>
        void ForceGate(ref Raider r, float dt, double now)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(MechanicsState));
            MechanicsState state = q.GetSingleton<MechanicsState>();
            if (!state.Barriers.Contains(r.Gate) || !state.Occupancy.TryGetValue(r.Gate, out Entity part) || !em.Exists(part))
            {
                r.HasGate = false; // another raider got through first
                r.RepathAt = now;
                return;
            }
            MechanicalPart gate = em.GetComponentData<MechanicalPart>(part);
            if (r.ForceTimer == 0f)
                ColonyLog.Attack(em, gate.Kind == PartKind.Gate ? "Os orcs estão arrombando o portão!" : "Os orcs estão arrombando uma porta!", r.Gate);
            FaceAndStrike(ref r, VillagerBody.Centre(r.Gate), now);
            r.ForceTimer += dt;
            if (r.ForceTimer < PartCatalog.ForceSeconds(gate.Kind, gate.OpeningStyle) * TownPaths.ForceFactor(em)) return; // H3-3: Bastião
            Wreckage.Break(em, part);
            Wreckage.SyncBarriers(em);
            r.HasGate = false;
            r.RepathAt = now;
        }

        /// <summary>Raiders wreck what they pass: a bed, a table, a chair within arm's reach.</summary>
        void SmashNearby(ref Raider r, double now)
        {
            if (now < r.SmashAt) return;
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(MechanicsState));
            if (q.IsEmpty) return;
            MechanicsState state = q.GetSingleton<MechanicsState>();
            int3 feet = r.Feet;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = 0; dy <= 1; dy++)
            {
                int3 cell = feet + new int3(dx, dy, dz);
                if (!state.Occupancy.TryGetValue(cell, out Entity part) || !em.Exists(part)) continue;
                PartKind kind = em.GetComponentData<MechanicalPart>(part).Kind;
                if (PartCatalog.Bars(kind) || !Wreckage.Break(em, part)) continue;
                r.SmashAt = now + 3.0;
                FaceAndStrike(ref r, VillagerBody.Centre(cell), now);
                if (!_toldOfWreckage)
                {
                    _toldOfWreckage = true;
                    ColonyLog.Post(em, "Os orcs estão quebrando o que encontram pela frente.", MessageKind.Danger, cell);
                }
                return;
            }
        }

        bool _toldOfWreckage;
        VillagerSystem _sim;
        Hearth.Fighting.BodySpaceSystem _space;
        /// <summary>Quem dá o passo agora, para a vez nas passagens.</summary>
        Entity _stepper;
        VoxelReader _stepWorld;
        double _stepNow;
        double _nextBarrierSync;

        bool FindPath(int3 from, ref VoxelReader world, DynamicBuffer<RaiderStep> steps, ref Raider r)
        {
            LeaveTaken(from);
            if (!Nav.FindPath(ref world, from, _goals, _path)) return false;
            steps.Clear();
            foreach (int3 c in _path) steps.Add(new RaiderStep { Cell = c });
            r.Next = 0;
            r.HasPath = true;
            return true;
        }

        Entity NearestPileWithItems(float3 at, out int3 cell)
        {
            EntityManager em = EntityManager;
            cell = default;
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p);
                int full = -1;
                for (int i = 0; i < slots.Length && full < 0; i++) if (slots[i].Count > 0) full = i;
                if (full < 0) continue;
                Stockpile pile = em.GetComponentData<Stockpile>(p);
                int3 goal = pile.Container != Entity.Null ? pile.Min : pile.SlotCell(full);
                float d = math.distancesq(at, goal);
                if (d < bestD) { bestD = d; best = p; cell = goal; }
            }
            return best;
        }

        /// <summary>Take the fullest stack's worth it can carry (up to six) and turn for home.</summary>
        void Steal(ref Raider r, Entity pile, bool soldier = false)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
            int best = -1;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count > 0 && (best < 0 || ItemCatalog.Value(slots[i].Item) * slots[i].Count > ItemCatalog.Value(slots[best].Item) * slots[best].Count)) best = i;
            if (best >= 0)
            {
                Item item = slots[best].Item;
                // H3-2: o soldado vizinho leva uma pilha.
                int took = StockpileOps.Withdraw(slots, item, soldier ? OutpostRules.StackSize : r.Kind == RaiderKind.Chief ? 10 : 6);
                r.Loot = item;
                r.LootCount = took; // the stock's total is recounted from the piles
                StockFlows.TakeFrom(em, pile, item, FlowCause.Lost, took);
                Pieces.Stolen(em, Settlements.Of(em, (float3)em.GetComponentData<Stockpile>(pile).Min), item, took); // Ofícios: a peça vai com o saque
            }
            r.State = RaiderState.Flee;
            r.HasPath = false;
        }

        bool _toldOfBreach;

        /// <summary>When the raid is over (nobody of it on the road home either), the raiders' ladders
        /// and passages come down.</summary>
        void CleanUpRaidEdits(Entity colony)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<RaidEdit>(colony) || em.GetBuffer<RaidEdit>(colony).Length == 0) return;
            using (var q = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(Raider), typeof(OnJourney) },
                Any = new ComponentType[] { typeof(Warband), typeof(NeighbourSoldier), typeof(PostRaider) },
            }))
                if (!q.IsEmpty) return;
            using NativeArray<RaidEdit> placed = em.GetBuffer<RaidEdit>(colony).ToNativeArray(Allocator.Temp);
            em.GetBuffer<RaidEdit>(colony).Clear();
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
            VoxelReader world = VoxelReader.Create(em);
            int3? left = null;
            foreach (RaidEdit e in placed)
                if (!world.IsLoaded(e.Voxel)) em.GetBuffer<RaidEdit>(colony).Add(e);
                else if (e.Kept) { if (world.Block(e.Voxel) is BlockIds.Ladder or CampRules.Timber or BlockIds.StoneDark) left = e.Voxel; }
                else if (world.Block(e.Voxel) is BlockIds.Ladder or CampRules.Timber or BlockIds.StoneDark) edits.Add(new VoxelEditRequest { Voxel = e.Voxel, Block = BlockIds.Air });
            if (left.HasValue) ColonyLog.Post(em, "Os orcs foram embora, e a passagem que abriram continua lá.", MessageKind.Danger, left.Value);
        }

        // ------------------------------------------------------------------ the knocked down

        void RecoverKnockedOut(double now)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(KnockedOut));
            if (q.IsEmpty) return;
            using var down = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in down)
            {
                if (!em.Exists(v)) continue;
                if (now >= em.GetComponentData<KnockedOut>(v).DiesAt)
                {
                    Defense.Die(em, v, "não resistiu aos ferimentos, sem tratamento");
                    continue;
                }
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Sleeping = true; // lying where they fell
                em.SetComponentData(v, b);
            }
        }
    }
}
