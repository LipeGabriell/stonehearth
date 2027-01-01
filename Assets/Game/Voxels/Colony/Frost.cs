using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números do frio (H4-3, Parte A).</summary>
    public static class FrostRules
    {
        public const int MaxLevel = 3;
        /// <summary>Daqui para cima há neve eterna: +1 de frio.</summary>
        public const int SnowLine = TerrainGenerator.SnowCapFrom;
        /// <summary>A até tantos blocos de fogo aceso, o frio vira 0.</summary>
        public const float FireReach = 5f;
        public const float Full = 100f;
        /// <summary>Calor por hora de jogo no nível sentido 0 (junto ao fogo, FirePerHour).</summary>
        public const float WarmPerHour = 20f, FirePerHour = 40f;
        public const float Level1PerHour = -4f, Level2PerHour = -10f, Level3PerHour = -20f;
        /// <summary>"Com frio" abaixo de 50, "Gelando" abaixo de 25, hipotermia a 0.</summary>
        public const float ChillyBelow = 50f, FreezingBelow = 25f;
        public const float ChillyWork = 0.9f, FreezingWork = 0.7f;
        /// <summary>Gelando: a chance de resfriado vezes tanto.</summary>
        public const float FreezingColdChance = 3f;
        /// <summary>Hipotermia: parte da vida perdida por hora.</summary>
        public const float HypothermiaPerHour = 0.05f;
        /// <summary>Com a vida até aqui, quem está em hipotermia cai (como ferido).</summary>
        public const float HypothermiaFallsAt = 0.05f;
        /// <summary>Quem foi se aquecer volta ao trabalho com tanto Calor (leitura assumida).</summary>
        public const float WarmUpUntil = 75f;
        /// <summary>Quanto a roupa tira do nível de frio.</summary>
        public const int VestLevels = 1, CoatLevels = 2;
        // Nevasca.
        /// <summary>Uma frente úmida no inverno (ou nos dias de borda no bioma Frio) é nevasca com esta chance.</summary>
        public const float BlizzardChance = 0.25f;
        public const float BlizzardMinHours = 12f, BlizzardMaxHours = 36f;
        /// <summary>Os últimos dias do outono e os primeiros da primavera também têm nevasca.</summary>
        public const int ShoulderDays = 2;
        /// <summary>Na nevasca, onde o frio de base é 1 ou mais: o passo.</summary>
        public const float BlizzardWalk = 0.6f;
        // Tenda.
        /// <summary>A lona cobre tantos blocos para cada lado do mastro (3 × 3).</summary>
        public const int TentReach = 1;
        public const int TentPeople = 4;
        /// <summary>Uma tora acende o fogo da tenda por meio dia.</summary>
        public const float TentFireDays = 0.5f;
        /// <summary>Toras que um grupo em viagem leva com a tenda.</summary>
        public const int TravelTentLogs = 2;
        public const float StokeSeconds = 2f;

        public static float PerHour(int felt, bool nearFire) => felt switch
        {
            <= 0 => nearFire ? FirePerHour : WarmPerHour,
            1 => Level1PerHour,
            2 => Level2PerHour,
            _ => Level3PerHour,
        };
    }

    /// <summary>O que pesa no frio de um ponto, na hora.</summary>
    public struct FrostPlace
    {
        public bool ColdBiome, High, Winter, Night, Snowing, Blizzard, Sheltered, NearFire;
        /// <summary>O frio de base (bioma Frio ou acima da neve eterna): onde a noite e a nevasca pesam.</summary>
        public bool ColdGround => ColdBiome || High;
    }

    public enum WarmthBand : byte { Fine, Chilly, Freezing, Hypothermia }

    /// <summary>O Calor de um aldeão, de 0 a 100 (H4-3), atualizado uma vez por hora de jogo.</summary>
    public struct Warmth : IComponentData
    {
        public float Value;
        /// <summary>A última conta (segundos do mundo).</summary>
        public double Since;
        /// <summary>O nível sentido nela (o do lugar menos roupa e elixir).</summary>
        public sbyte Felt;
        /// <summary>O nível do lugar nela, antes da roupa.</summary>
        public sbyte Level;
        /// <summary>Estava em frio de base (para o passo na nevasca).</summary>
        public bool ColdGround;
        public bool NearFire;
    }

    /// <summary>A tenda armada (peça): o fogo dela queima até Until.</summary>
    public struct TentFire : IComponentData
    {
        public double Until;
    }

    /// <summary>A tenda que um grupo em viagem leva (BASE-2): armada quando a nevasca o para.</summary>
    public struct TravelTent : IComponentData
    {
        public int Logs;
        public bool Pitched;
        public double FireUntil;
    }

    /// <summary>O mundo do frio num quadro: estação, hora, tempo, fogos acesos e tendas armadas.</summary>
    public sealed class FrostWorld
    {
        public bool Winter, Night, Snowing, Blizzard, Raining;
        public double Now;
        public readonly List<float3> Fires = new List<float3>();
        public readonly List<(Entity Part, int3 Anchor, double FireUntil)> Tents = new List<(Entity, int3, double)>();
        public TerrainContext Terrain;
        public bool HasTerrain;
        /// <summary>H4-6: a lava conta como fogo (a até 3 blocos, e no interior do vulcão); o Mago aquece num raio de 8.</summary>
        public NativeHashMap<int3, LavaCell> Lava;
        public VolcanoSite Volcano;
        public readonly List<float3> Warmers = new List<float3>();
        /// <summary>EXTRA-10: a fogueira da vila acesa e até onde ela aquece (o nível dela).</summary>
        public float3 VillageFireAt;
        public float VillageFireReach;

        public static FrostWorld Gather(EntityManager em, double now, in WorldTime time, FrostWorld reuse = null)
        {
            FrostWorld f = reuse ?? new FrostWorld();
            f.Now = now;
            f.World = em.WorldUnmanaged.SequenceNumber;
            f.Winter = time.Season == Season.Winter;
            f.Night = time.IsNight;
            Weather weather = WeatherSystem.Of(em);
            f.Blizzard = weather.Kind == WeatherKind.Blizzard;
            f.Snowing = weather.Kind == WeatherKind.Snow || f.Blizzard;
            f.Raining = weather.Raining;
            Frost.Fires(em, now, f.Raining, f.Fires, f.Tents);
            f.VillageFireReach = Frost.HearthLit(em, f.Raining, out f.VillageFireAt) ? FireRules.WarmReach(VillageFires.Level(em)) : 0f;
            using (var q = Lookup.Of<VoxelWorldConfig, WorldMapData>(em))
            {
                f.HasTerrain = !q.IsEmpty;
                if (f.HasTerrain) f.Terrain = VoxelWorldBootstrap.TerrainContextOf(em);
                f.Volcano = f.HasTerrain ? f.Terrain.Map.Volcano : default;
            }
            f.Lava = Hearth.Voxels.Lava.TryState(em, out LavaState lava) ? lava.Cells : default;
            FireMages.Warmers(em, f.Warmers);
            return f;
        }

        public bool NearFire(float3 at)
        {
            foreach (float3 fire in Fires)
                if (math.distancesq(fire, at) <= FrostRules.FireReach * FrostRules.FireReach) return true;
            if (VillageFireReach > 0f && math.distancesq(VillageFireAt, at) <= VillageFireReach * VillageFireReach) return true;
            // H4-6: o calor da lava e do vulcão, e o Mago de Fogo (raio 8).
            foreach (float3 mage in Warmers)
                if (math.distancesq(mage.xz, at.xz) <= MageRules.WarmReach * MageRules.WarmReach) return true;
            if (Lava.IsCreated || Volcano.Has)
                return Heat.IsHot(Lava, Volcano, (int3)math.floor(at + new float3(0f, 0.01f, 0f)));
            return false;
        }

        /// <summary>Sob a lona de uma tenda armada (3 × 3 em volta do mastro).</summary>
        public bool InTent(int3 feet)
        {
            foreach (var t in Tents)
            {
                int3 d = feet - t.Anchor;
                if (math.abs(d.x) <= FrostRules.TentReach && math.abs(d.z) <= FrostRules.TentReach && d.y >= -1 && d.y <= 1) return true;
            }
            return false;
        }

        /// <summary>A coluna do gerador (o bioma) num ponto; sem mundo gerado, temperado.</summary>
        public bool ColdBiomeAt(int2 xz)
        {
            if (!HasTerrain) return false;
            // O bioma de um lugar não muda enquanto o mundo existe, e refazer a coluna inteira para saber dele é caro.
            if (_coldWorld != World || _cold.Count > 8192) { _cold.Clear(); _coldWorld = World; }
            if (!_cold.TryGetValue(xz, out bool cold)) _cold[xz] = cold = TerrainGenerator.Column(xz.x, xz.y, Terrain).Biome == Biome.Cold;
            return cold;
        }

        readonly Dictionary<int2, bool> _cold = new Dictionary<int2, bool>();
        ulong _coldWorld = ulong.MaxValue;
        /// <summary>De que mundo é este retrato (o número dele).</summary>
        public ulong World;
    }

    /// <summary>
    /// O frio como regra (H4-3, Parte A): o nível de frio de um ponto (0 a 3, calculado na hora), o
    /// que a roupa e o elixir tiram, e o que o nível sentido faz ao Calor de cada um.
    /// </summary>
    public static class Frost
    {
        const double Hour = WorldTime.DayLength / 24.0;

        /// <summary>O nível de frio de um ponto pela tabela da especificação, limitado a 3.</summary>
        public static int Level(in FrostPlace p)
        {
            if (p.NearFire) return 0;
            int n = 0;
            if (p.ColdBiome) n++;
            if (p.High) n++;
            if (p.Winter) n++;
            if (p.Night && p.ColdGround) n++;
            // Neve (e a nevasca fora do frio de base, que lá é neve comum) só soma fora do bioma Frio.
            if ((p.Snowing || p.Blizzard) && !p.ColdBiome) n++;
            if (p.Blizzard && p.ColdGround) n++;
            if (p.Sheltered) n--;
            return math.clamp(n, 0, FrostRules.MaxLevel);
        }

        /// <summary>O que a roupa tira: casaco 2, colete 1 (cada um usa uma).</summary>
        public static int Clothing(EntityManager em, Entity v)
        {
            if (!em.HasComponent<Equipment>(v)) return 0;
            Equipment gear = em.GetComponentData<Equipment>(v);
            return gear.Coat ? FrostRules.CoatLevels : gear.Vest ? FrostRules.VestLevels : 0;
        }

        /// <summary>Roupa e elixir de calor, somados.</summary>
        public static int Protection(EntityManager em, Entity v) => Clothing(em, v) + Alchemy.WarmthBonus(em, v);

        public static int Felt(int level, int protection) => math.max(0, level - protection);

        public static WarmthBand Band(float warmth) =>
            warmth <= 0f ? WarmthBand.Hypothermia : warmth < FrostRules.FreezingBelow ? WarmthBand.Freezing
            : warmth < FrostRules.ChillyBelow ? WarmthBand.Chilly : WarmthBand.Fine;

        public static float WorkFactor(float warmth) => Band(warmth) switch
        {
            WarmthBand.Chilly => FrostRules.ChillyWork,
            WarmthBand.Fine => 1f,
            _ => FrostRules.FreezingWork,
        };

        public static float WorkFactor(EntityManager em, Entity v) =>
            em.HasComponent<Warmth>(v) ? WorkFactor(em.GetComponentData<Warmth>(v).Value) : 1f;

        public static string BandName(WarmthBand b) => b switch
        {
            WarmthBand.Chilly => "Com frio",
            WarmthBand.Freezing => "Gelando",
            WarmthBand.Hypothermia => "Hipotermia",
            _ => "",
        };

        /// <summary>O Calor depois de tantas horas no nível sentido (e quantas delas a 0, a hipotermia).</summary>
        public static float Advance(float warmth, int felt, bool nearFire, double hours, out double hoursAtZero)
        {
            hoursAtZero = 0;
            float rate = FrostRules.PerHour(felt, nearFire);
            float next = (float)(warmth + rate * hours);
            if (rate < 0f && next <= 0f)
            {
                double toZero = warmth / -rate;
                hoursAtZero = math.max(0.0, hours - toZero);
                next = 0f;
            }
            return math.clamp(next, 0f, FrostRules.Full);
        }

        // ------------------------------------------------------------------ fogo e teto

        /// <summary>Peças que são fogo aceso para o frio: forno, fornalha, forja, forno de oleiro. (A fogueira da vila entra à parte, com o alcance do nível.)</summary>
        public static bool IsFire(PartKind kind) =>
            kind is PartKind.Oven or PartKind.Smelter or PartKind.Forge or PartKind.Kiln;

        /// <summary>
        /// Os fogos acesos agora (o meio de cada peça, a fogueira junto ao estandarte, as tendas com
        /// lenha) e as tendas armadas. Na chuva, um fogo sem nada por cima se apaga (deixa de contar).
        /// </summary>
        public static void Fires(EntityManager em, double now, bool raining, List<float3> fires, List<(Entity, int3, double)> tents)
        {
            fires.Clear();
            tents.Clear();
            VoxelReader w = VoxelReader.Create(em);
            using (var q = Lookup.Of<MechanicalPart>(em))
            using (var parts = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in parts)
                {
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    if (p.Kind == PartKind.Tent)
                    {
                        if (!MechanicsSystem.IsBuilt(em, e)) continue;
                        double until = em.HasComponent<TentFire>(e) ? em.GetComponentData<TentFire>(e).Until : 0;
                        tents.Add((e, p.Anchor, until));
                        // A lona é teto: a chuva não apaga o fogo da tenda.
                        if (until > now) fires.Add(new float3(p.Anchor.x + 0.5f, p.Anchor.y, p.Anchor.z + 0.5f));
                        continue;
                    }
                    if (!IsFire(p.Kind) || !MechanicsSystem.IsBuilt(em, e)) continue;
                    if (raining && !Sheltered(ref w, p.Anchor)) continue;
                    fires.Add(new float3(p.Anchor.x + 1f, p.Anchor.y, p.Anchor.z + 1f));
                }
            if (HearthLit(em, raining, out float3 hearth)) fires.Add(hearth);
        }

        /// <summary>A fogueira da vila está acesa (na chuva, só debaixo de um teto).</summary>
        public static bool HearthLit(EntityManager em, bool raining, out float3 at)
        {
            at = default;
            using (var bq = Lookup.Of<ColonyBanner>(em))
                if (bq.IsEmpty) return false;
            at = VillageSpots.Campfire(em);
            if (!raining) return true;
            VoxelReader w = VoxelReader.Create(em);
            return Sheltered(ref w, (int3)math.floor(at + new float3(0f, 0.01f, 0f)));
        }

        /// <summary>A chuva alcança este ponto (nada sólido por cima).</summary>
        static bool Sheltered(ref VoxelReader w, int3 cell) => w.IsLoaded(cell) && Nav.IsSheltered(ref w, cell);

        // ------------------------------------------------------------------ o nível num ponto

        /// <summary>O frio no ponto de um aldeão no mundo carregado.</summary>
        public static FrostPlace PlaceOf(FrostWorld f, ref VoxelReader w, int3 feet, float3 at)
        {
            var p = new FrostPlace
            {
                ColdBiome = f.ColdBiomeAt(feet.xz),
                High = feet.y >= FrostRules.SnowLine,
                Winter = f.Winter, Night = f.Night, Snowing = f.Snowing, Blizzard = f.Blizzard,
                NearFire = f.NearFire(at),
            };
            p.Sheltered = (w.IsLoaded(feet) && Nav.IsSheltered(ref w, feet)) || f.InTent(feet);
            // H4-6: lava a até 6 blocos de uma casa conta como fogo aceso para quem está dentro.
            if (!p.NearFire && p.Sheltered && f.Lava.IsCreated && Hearth.Voxels.Lava.Near(f.Lava, feet, feet, LavaRules.HouseFireReach)) p.NearFire = true;
            return p;
        }

        /// <summary>Tests and tools: the level at a cell of the loaded world now.</summary>
        public static int LevelAt(EntityManager em, int3 feet)
        {
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            FrostWorld f = FrostWorld.Gather(em, time.Seconds, time);
            VoxelReader w = VoxelReader.Create(em);
            FrostPlace p = PlaceOf(f, ref w, feet, new float3(feet.x + 0.5f, feet.y, feet.z + 0.5f));
            return Level(p);
        }

        /// <summary>O frio de base de uma coluna (bioma Frio ou acima da neve eterna).</summary>
        public static bool ColdGround(FrostWorld f, int3 feet) => feet.y >= FrostRules.SnowLine || f.ColdBiomeAt(feet.xz);

        // ------------------------------------------------------------------ viagem (BASE-2)

        /// <summary>A tenda e duas toras vão com um grupo da vila a pé. Lacuna M-004: o primeiro do
        /// grupo anda até a pilha e as pega antes de ir para a estrada (TravelPacks); o grupo só tem
        /// a tenda depois disso. Sem tenda livre no estoque, vai sem.</summary>
        public static void PackTent(EntityManager em, Entity group)
        {
            if (!em.Exists(group) || em.HasComponent<TravelTent>(group) || !em.HasBuffer<TravelMember>(group)) return;
            if (em.GetBuffer<TravelMember>(group).Length == 0) return;
            Entity carrier = em.GetBuffer<TravelMember>(group)[0].Member;
            Entity place = TravelPacks.PlaceOf(em, carrier); // do estoque de onde partem; longe de casa, nenhum
            if (TravelPacks.Free(em, Item.Tent, place) <= 0) return;
            TravelPacks.Add(em, group, carrier, place, Item.Tent, 1, PackInto.Tent);
            int logs = math.min(FrostRules.TravelTentLogs, TravelPacks.Free(em, Item.Log, place));
            TravelPacks.Add(em, group, carrier, place, Item.Log, logs, PackInto.TentLogs);
        }

        /// <summary>Chegou: a tenda (e a lenha que sobrou) fica aos pés de quem chegou, para o estoque de lá.</summary>
        public static void UnpackTent(EntityManager em, Entity group, int3 at)
        {
            if (!em.Exists(group) || !em.HasComponent<TravelTent>(group)) return;
            TravelTent t = em.GetComponentData<TravelTent>(group);
            StockpileOps.Drop(em, Item.Tent, 1, at);
            if (t.Logs > 0) StockpileOps.Drop(em, Item.Log, t.Logs, at);
            em.RemoveComponent<TravelTent>(group);
        }

        static readonly Dictionary<Entity, (int Cell, bool Cold)> s_groundOfGroup = new Dictionary<Entity, (int, bool)>();

        /// <summary>
        /// A nevasca prende um grupo em viagem num trecho de frio de base: ele para e espera, na
        /// tenda se tiver (armada na hora, com fogo enquanto houver tora). True enquanto prende.
        /// </summary>
        public static bool HoldsGroup(EntityManager em, Entity group, float progress, double now)
        {
            if (WeatherSystem.KindNow(em) != WeatherKind.Blizzard)
            {
                s_groundOfGroup.Remove(group);
                if (em.HasComponent<TravelTent>(group))
                {
                    TravelTent t = em.GetComponentData<TravelTent>(group);
                    if (t.Pitched) { t.Pitched = false; t.FireUntil = 0; em.SetComponentData(group, t); }
                }
                return false;
            }
            DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(group);
            if (route.Length == 0) return false;
            int routeIndex = math.clamp((int)progress, 0, route.Length - 1);
            int3 cell = route[routeIndex].Cell;
            if (!s_groundOfGroup.TryGetValue(group, out var known) || known.Cell != routeIndex)
            {
                bool cold = cell.y >= FrostRules.SnowLine;
                if (!cold)
                {
                    using var q = Lookup.Of<VoxelWorldConfig, WorldMapData>(em);
                    cold = !q.IsEmpty && TerrainGenerator.Column(cell.x, cell.z, VoxelWorldBootstrap.TerrainContextOf(em)).Biome == Biome.Cold;
                }
                known = (routeIndex, cold);
                s_groundOfGroup[group] = known;
            }
            if (!known.Cold) return false;
            if (em.HasComponent<TravelTent>(group))
            {
                TravelTent t = em.GetComponentData<TravelTent>(group);
                bool changed = !t.Pitched;
                t.Pitched = true;
                if (t.FireUntil <= now && t.Logs > 0)
                {
                    t.Logs--;
                    t.FireUntil = now + FrostRules.TentFireDays * WorldTime.DayLength;
                    changed = true;
                }
                if (changed) em.SetComponentData(group, t);
            }
            return true;
        }

        /// <summary>Esquece o que sabe de grupos que já não existem (tests, saves).</summary>
        public static void ForgetGroups() => s_groundOfGroup.Clear();

        /// <summary>O frio de um membro de grupo em viagem: o do ponto da rota onde está, com a tenda do grupo.</summary>
        public static FrostPlace PlaceOnRoad(EntityManager em, FrostWorld f, Entity v, float3 at, double now)
        {
            int3 feet = (int3)math.floor(at + new float3(0f, 0.01f, 0f));
            var p = new FrostPlace
            {
                ColdBiome = f.ColdBiomeAt(feet.xz), High = feet.y >= FrostRules.SnowLine,
                Winter = f.Winter, Night = f.Night, Snowing = f.Snowing, Blizzard = f.Blizzard,
            };
            if (em.HasComponent<OnJourney>(v))
            {
                Entity g = em.GetComponentData<OnJourney>(v).Group;
                if (em.Exists(g) && em.HasComponent<TravelTent>(g))
                {
                    TravelTent t = em.GetComponentData<TravelTent>(g);
                    p.Sheltered = t.Pitched;
                    p.NearFire = t.Pitched && t.FireUntil > now;
                }
            }
            return p;
        }

        // ------------------------------------------------------------------ tenda armada

        /// <summary>Uma tora no fogo da tenda: meio dia de fogo (a partir de agora, ou somado ao que resta).</summary>
        public static void Stoke(EntityManager em, Entity tent, double now)
        {
            if (!em.Exists(tent)) return;
            double from = em.HasComponent<TentFire>(tent) ? math.max(now, em.GetComponentData<TentFire>(tent).Until) : now;
            var fire = new TentFire { Until = from + FrostRules.TentFireDays * WorldTime.DayLength };
            if (em.HasComponent<TentFire>(tent)) em.SetComponentData(tent, fire);
            else em.AddComponentData(tent, fire);
        }

        public static bool TentLit(EntityManager em, Entity tent, double now) =>
            em.HasComponent<TentFire>(tent) && em.GetComponentData<TentFire>(tent).Until > now;
    }

    /// <summary>O que a Parte A salva na colônia além do aldeão: o fogo das tendas armadas (pela posição).</summary>
    [System.Serializable]
    public class FrostSave
    {
        [System.Serializable] public class TentDto { public int x, y, z; public double fireUntil; }
        public List<TentDto> tents = new List<TentDto>();
        /// <summary>O gelo de lago cortado que espera o inverno para se refazer.</summary>
        [System.Serializable] public class CutIceDto { public int x, y, z; public float winterHours; }
        public List<CutIceDto> cutIce = new List<CutIceDto>();

        public static FrostSave Capture(EntityManager em)
        {
            var save = new FrostSave();
            using var q = Lookup.Of<MechanicalPart, TentFire>(em);
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                int3 a = em.GetComponentData<MechanicalPart>(e).Anchor;
                save.tents.Add(new TentDto { x = a.x, y = a.y, z = a.z, fireUntil = em.GetComponentData<TentFire>(e).Until });
            }
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<CutLakeIce>(colony))
                foreach (CutLakeIce c in em.GetBuffer<CutLakeIce>(colony))
                    save.cutIce.Add(new CutIceDto { x = c.Cell.x, y = c.Cell.y, z = c.Cell.z, winterHours = c.WinterHours });
            return save;
        }

        /// <summary>Depois das peças: o fogo volta à tenda da mesma posição.</summary>
        public static void Restore(EntityManager em, FrostSave save)
        {
            Frost.ForgetGroups();
            if (save == null) return;
            DynamicBuffer<CutLakeIce> cuts = LakeIce.Buffer(em);
            cuts.Clear();
            if (save.cutIce != null)
                foreach (CutIceDto c in save.cutIce) cuts.Add(new CutLakeIce { Cell = new int3(c.x, c.y, c.z), WinterHours = c.winterHours });
            using var q = Lookup.Of<MechanicalPart>(em);
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (TentDto t in save.tents)
                foreach (Entity e in all)
                {
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    if (p.Kind != PartKind.Tent || !p.Anchor.Equals(new int3(t.x, t.y, t.z))) continue;
                    if (em.HasComponent<TentFire>(e)) em.SetComponentData(e, new TentFire { Until = t.fireUntil });
                    else em.AddComponentData(e, new TentFire { Until = t.fireUntil });
                }
        }
    }
}
