using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>As garantias do mundo (BASE-4, 22/12): em qualquer semente, tamanho e relevo de jogo, todo
    /// objetivo do jogador é possível.</summary>
    public class WorldGuaranteesTests
    {
        const int Seeds = 40;
        /// <summary>O tamanho Grande leva mais que os 3 minutos padrão com a máquina ocupada.</summary>
        const int LongTest = 7200000;
        /// <summary>As notas de caça são lentas de tirar: só nas primeiras sementes de cada combinação.</summary>
        const int FaunaSeeds = 5;

        /// <summary>HEARTH_GUARANTEE_SEEDS muda quantas sementes por combinação (rodada curta ou longa).</summary>
        static int SeedCount => int.TryParse(Environment.GetEnvironmentVariable("HEARTH_GUARANTEE_SEEDS"), out int n) ? n : Seeds;

        static string Relief(byte style) => style == TerrainStyles.Highlands ? "Platôs amplos" : style == TerrainStyles.Geo ? "geração nova" : "Natural";

        [Test, Timeout(LongTest)]
        public void EveryGoal_CanBeCompleted_InEveryWorld(
            [Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size,
            [Values(TerrainStyles.Highlands, TerrainStyles.Natural, TerrainStyles.Geo)] byte style)
        {
            var missing = new Dictionary<string, List<string>>();
            var impossible = new Dictionary<WorldGoal, int>();
            var least = new int[WorldGuarantees.Table.Length];
            for (int i = 0; i < least.Length; i++) least[i] = int.MaxValue;
            int planFailed = 0, retried = 0, incomplete = 0, fewestSpots = int.MaxValue;
            double total = 0, slowest = 0, measured = 0;
            void Lacks(string what, string where)
            {
                if (!missing.TryGetValue(what, out List<string> list)) missing[what] = list = new List<string>();
                list.Add(where);
            }
            for (ulong seed = 1; seed <= (ulong)SeedCount; seed++)
            {
                using var map = WorldMap.Create(seed, new int2(WorldSizes.Side(size)), Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
                total += WorldMapTimes.Last.Total;
                slowest = math.max(slowest, WorldMapTimes.Last.Total);
                if (map.PlanAttempts > 1) retried++;
                if (map.PlanFailures != 0) { planFailed++; Lacks("a conferência da planta", $"{seed}:{map.PlanFailures}"); }
                // Na geração nova, todo destino tem caminho a pé, e quase toda a terra: os orcs sempre chegam à vila.
                if (style == TerrainStyles.Geo)
                {
                    int lost = Geo.GeoBridge.Unreached(map);
                    if (lost > 0) { Lacks("caminho a pé até um destino", $"{seed}:{lost}"); planFailed++; }
                    // De todo ponto das Terras da vila se sai a pé, e há lugar para o acampamento orc entre 153 e 246 blocos.
                    int stranded = Geo.GeoBridge.Stranded(map), spots = Geo.GeoBridge.CampSpots(map, out int2 worst);
                    fewestSpots = math.min(fewestSpots, spots);
                    if (stranded > 0) { Lacks("saída a pé das Terras da vila", $"{seed}:{stranded} colunas"); planFailed++; }
                    if (spots < Geo.GeoBridge.CampLeast) { Lacks("lugar do acampamento orc", $"{seed}:{spots} em {worst}"); planFailed++; }
                }
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int[] found = WorldGuarantees.Measure(map, TerrainGenerator.SeedOffset(seed));
                measured += clock.Elapsed.TotalMilliseconds;
                for (int i = 0; i < found.Length; i++) least[i] = math.min(least[i], found[i]);
                var goals = new HashSet<WorldGoal>();
                foreach (WorldGuarantees.Line line in WorldGuarantees.Missing(found, size))
                {
                    Lacks(line.Name, $"{seed}:{found[(int)line.Need]}");
                    goals.Add(line.Goal);
                }
                // O que não está no mapa, mas sai dele: a vila de pastores (o gado) e a caça.
                TerrainContext ctx = TerrainContext.For(seed, map);
                bool herders = false;
                foreach (TownKinds.Planned town in TownKinds.Lay(ctx, seed)) herders |= town.Kind == TownKind.Herders;
                if (!herders) { Lacks("vila de pastores (gado)", seed.ToString()); goals.Add(WorldGoal.Base); }
                if (seed <= FaunaSeeds)
                {
                    int2 game = Prey(map, ctx, seed, PlaceKind.Cradle), goats = Prey(map, ctx, seed, PlaceKind.FrozenMassif);
                    if (math.any(game < new int2(20, 6))) { Lacks("caça no berço", $"{seed}:{game}"); goals.Add(WorldGoal.Base); }
                    if (goats.y < 4) { Lacks("cabra-montês (pele grossa)", $"{seed}:{goats.y}"); goals.Add(WorldGoal.Mountains); }
                }
                foreach (WorldGoal g in goals) impossible[g] = impossible.TryGetValue(g, out int n) ? n + 1 : 1;
                if (goals.Count > 0 || map.PlanFailures != 0) incomplete++;
            }
            var report = new StringBuilder($"[Garantias] {size}, {Relief(style)}: {SeedCount} sementes, {incomplete} mundos incompletos; planta refeita em {retried}, sem planta válida em {planFailed}; "
                                           + $"mapa {total / SeedCount:F0} ms em média, {slowest:F0} o mais lento, uma conta {measured / SeedCount:F0} ms\n");
            foreach (WorldGoal g in WorldGuarantees.Goals)
                report.Append($"  {WorldGuarantees.Name(g)}: impossível em {(impossible.TryGetValue(g, out int n) ? n : 0)}\n");
            foreach (KeyValuePair<string, List<string>> m in missing) report.Append($"  FALTA {m.Key} em {m.Value.Count}: {string.Join(" ", m.Value)}\n");
            foreach (WorldGuarantees.Line line in WorldGuarantees.Table)
                report.Append($"    {line.Goal} · {line.Name}: mínimo {line.Least(size)}, menor visto {least[(int)line.Need]}\n");
            if (style == TerrainStyles.Geo) report.Append($"  acampamento orc: {fewestSpots} de {Geo.GeoBridge.CampRings.Length * Geo.GeoBridge.CampAngles} lugares no pior estandarte; o último sorteio: {Geo.GeoDraft.Times}\n");
            Debug.Log(report.ToString());
            Assert.AreEqual(0, incomplete, report.ToString());
            if (style == TerrainStyles.Geo) Assert.AreEqual(0, planFailed, report.ToString());
        }

        /// <summary>Coelhos (x) e cervos (y) que as regiões de um lugar da planta sustentam.</summary>
        static int2 Prey(in WorldMap map, in TerrainContext ctx, ulong seed, PlaceKind kind)
        {
            Assert.IsTrue(WorldPlan.TryFind(map.Plan, kind, out PlanPlace place));
            int2 lo = Regions.Of((int2)(place.Centre - place.Shape.Reach)), hi = Regions.Of((int2)(place.Centre + place.Shape.Reach)), prey = 0;
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
                if (place.Shape.Contains(Regions.Centre(new int2(x, z))))
                    prey += Fauna.Cap(Regions.Rate(new int2(x, z), ctx, seed).Fauna);
            return prey;
        }

        /// <summary>As 8 tentativas falham (gancho de teste), e com `broken` a planta nem empurra o relevo: o
        /// conserto entrega um mundo completo mesmo assim, e o mesmo mundo nas duas vezes.</summary>
        [Test, Timeout(LongTest)]
        public void WhenEveryTryFails_TheMendedWorldIsStillWhole(
            [Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size,
            [Values(TerrainStyles.Highlands, TerrainStyles.Natural)] byte style, [Values(false, true)] bool broken)
        {
            int2 side = new int2(WorldSizes.Side(size));
            var bad = new List<string>();
            try
            {
                WorldPlanTest.FailTries = WorldPlanRules.MaxAttempts;
                WorldPlanTest.NoPush = broken;
                foreach (ulong seed in new ulong[] { 7, 42 })
                {
                    using var map = WorldMap.Create(seed, side, Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
                    Assert.IsTrue(map.PlanMended, $"semente {seed}: as tentativas se esgotaram");
                    Debug.Log($"[Garantias] conserto {size}, {Relief(style)}, semente {seed}, {(broken ? "sem empurrão" : "com empurrão")}: falhas {map.PlanFailures}; {WorldMapTimes.Last}");
                    if (map.PlanFailures != 0) bad.Add($"semente {seed}: falhas {map.PlanFailures}, {WorldGuarantees.Describe(map, TerrainGenerator.SeedOffset(seed))}");
                    if (size != WorldSize.Small || seed != 7) continue;
                    using var again = WorldMap.Create(seed, side, Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
                    for (int i = 0; i < map.Height.Length; i++) Assert.AreEqual(map.Height[i], again.Height[i], "o conserto é sempre o mesmo");
                }
            }
            finally
            {
                WorldPlanTest.FailTries = 0;
                WorldPlanTest.NoPush = false;
            }
            Assert.IsEmpty(bad, "mundos que o conserto não completou");
        }

        /// <summary>Os mapas para conferir com os olhos (Platôs amplos): biomas, lugares, vilas, cavernas abertas e
        /// ruínas, em HEARTH_CAPTURE_DIR.</summary>
        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        public void Maps_WithTheBiomesAndPlaces_ForTheEye(WorldSize size)
        {
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            foreach (ulong seed in new ulong[] { 3, 777, 12345 })
            {
                using var map = WorldMap.Create(seed, new int2(WorldSizes.Side(size)), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Highlands);
                string path = Path.Combine(dir, $"mundo-{WorldSizes.Name(size)}-{seed}.png");
                Texture2D picture = Paint(map, TerrainContext.For(seed, map));
                File.WriteAllBytes(path, picture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(picture);
                Debug.Log($"[Garantias] mapa {path}; tentativas {map.PlanAttempts}, falhas {map.PlanFailures}");
                Assert.AreEqual(0, map.PlanFailures);
            }
        }

        static Texture2D Paint(in WorldMap map, in TerrainContext ctx)
        {
            const int Side = 768;
            int step = map.Size.x * WorldMap.CellSize / Side;
            using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(ctx, int2.zero, new int2(Side), step, Allocator.TempJob);
            var pixels = new Color32[Side * Side];
            for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++)
            {
                TerrainColumn c = columns[x + z * Side], w = columns[math.max(0, x - 1) + math.min(Side - 1, z + 1) * Side];
                float3 colour = c.Volcano == VolcanoShape.Crater ? new float3(.9f, .25f, .05f) : c.Volcano == VolcanoShape.Cone ? new float3(.22f, .2f, .22f)
                    : c.Volcano == VolcanoShape.Ring ? new float3(.42f, .4f, .4f) : c.Swamp != 0 ? new float3(.38f, .32f, .18f)
                    : c.HasWater ? new float3(.2f, .42f, .75f) : c.SnowCap ? new float3(.97f, .98f, 1f)
                    : c.Biome == Biome.Desert ? new float3(.9f, .78f, .45f) : c.Biome == Biome.Cold ? new float3(.62f, .8f, .85f)
                    : c.Mossy ? new float3(.12f, .38f, .2f) : new float3(.42f, .66f, .3f);
                if (c.Rocky && !c.SnowCap && c.Volcano == 0) colour = math.lerp(colour, new float3(.55f), .6f);
                colour *= math.clamp(1f + (c.Surface - w.Surface) * 0.02f, 0.7f, 1.2f);
                colour = math.saturate(colour);
                pixels[x + z * Side] = new Color(colour.x, colour.y, colour.z);
            }
            void Dot(float2 at, int r, Color32 ink)
            {
                int2 m = (int2)(at / step);
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int2 p = m + new int2(dx, dz);
                    if (math.all(p >= 0) && math.all(p < Side)) pixels[p.x + p.y * Side] = ink;
                }
            }
            void Ring(float2 at, float r, Color32 ink)
            {
                for (int k = 0; k < 720; k++) Dot(at + new float2(math.cos(k * math.PI / 360f), math.sin(k * math.PI / 360f)) * r, 0, ink);
            }
            foreach (PlanPlace q in map.Plan)
            {
                if (q.IsTown) { Dot(q.Centre, 5, new Color32(255, 140, 0, 255)); continue; }
                Ring(q.Centre, q.Radius, q.Kind == PlaceKind.Cradle ? new Color32(255, 255, 0, 255) : new Color32(255, 0, 0, 255));
                if (q.Territory > 0f) Ring(q.Centre, q.Territory, new Color32(120, 0, 0, 255));
            }
            var open = new NativeArray<bool>(map.Caverns.Length, Allocator.Temp);
            var way = new NativeArray<bool>(map.DeepHalls.Length, Allocator.Temp);
            CaveWays.FromTheSurface(map, open, way);
            for (int i = 0; i < open.Length; i++) if (open[i]) Dot(map.Caverns[i].Centre, 1, new Color32(0, 0, 0, 255));
            for (int i = 0; i < way.Length; i++) if (map.DeepHalls[i].HasRuin) Dot(map.DeepHalls[i].Centre, 3, way[i] ? new Color32(255, 0, 255, 255) : new Color32(90, 0, 90, 255));
            open.Dispose();
            way.Dispose();
            var picture = new Texture2D(Side, Side, TextureFormat.RGBA32, false);
            picture.SetPixels32(pixels);
            picture.Apply(false, false);
            return picture;
        }

        /// <summary>De onde sai cada insumo que nenhuma receita faz: a linha da tabela que o garante.</summary>
        static readonly Dictionary<Item, WorldNeed> Sources = new Dictionary<Item, WorldNeed>
        {
            { Item.Log, WorldNeed.Trees }, { Item.Stone, WorldNeed.Cradle }, { Item.Clay, WorldNeed.Clay },
            { Item.Coal, WorldNeed.Coal }, { Item.CopperOre, WorldNeed.Copper }, { Item.TinOre, WorldNeed.Tin },
            { Item.IronOre, WorldNeed.Iron }, { Item.GoldOre, WorldNeed.Gold }, { Item.SilverOre, WorldNeed.Silver },
            { Item.Apple, WorldNeed.FruitTrees }, { Item.Berries, WorldNeed.Bushes }, { Item.Herbs, WorldNeed.Bushes },
            { Item.Mushroom, WorldNeed.Caverns }, { Item.Fish, WorldNeed.River },
            // Da lavoura e da colmeia (tora e trigo), no chão do berço.
            { Item.Grain, WorldNeed.Cradle }, { Item.Carrot, WorldNeed.Cradle }, { Item.Turnip, WorldNeed.Cradle }, { Item.Pumpkin, WorldNeed.Cradle },
            { Item.Flax, WorldNeed.Cradle }, { Item.Dye, WorldNeed.Cradle }, { Item.Honey, WorldNeed.Cradle }, { Item.Wax, WorldNeed.Cradle },
            // Da caça e do cercado: galinha e ovelha vêm de um vizinho; a vaca, da vila de pastores.
            { Item.Hide, WorldNeed.Cradle }, { Item.Egg, WorldNeed.Cradle }, { Item.Wool, WorldNeed.Cradle }, { Item.Milk, WorldNeed.Towns },
            // Cavernas profundas.
            { Item.Crystal, WorldNeed.Crystal }, { Item.GlowMushroom, WorldNeed.GlowMushrooms }, { Item.CrawlerGland, WorldNeed.Nests },
            { Item.BlindFish, WorldNeed.BlindFish }, { Item.StoneHeart, WorldNeed.OpenRuins },
            // Montanhas.
            { Item.ThickPelt, WorldNeed.GoatGround }, { Item.GiantBearPelt, WorldNeed.BearDen },
            { Item.GlacialCrystal, WorldNeed.GlacialCrystal }, { Item.Snowflower, WorldNeed.Snowflowers },
            // Vulcão.
            { Item.SalamanderHide, WorldNeed.Volcano }, { Item.DragonScale, WorldNeed.Volcano }, { Item.IgneousCore, WorldNeed.Volcano },
            { Item.Obsidian, WorldNeed.Obsidian }, { Item.BlackIronOre, WorldNeed.BlackIron }, { Item.Sulfur, WorldNeed.Sulfur },
            { Item.IgneousCrystal, WorldNeed.IgneousCrystal },
            // Floresta ancestral.
            { Item.AncientLog, WorldNeed.AncientTrees }, { Item.Sap, WorldNeed.AncientTrees }, { Item.Moonflower, WorldNeed.Moonflowers },
            // Pântano.
            { Item.Peat, WorldNeed.Mud }, { Item.Resin, WorldNeed.Willows }, { Item.SwampFlower, WorldNeed.SwampFlowers },
            { Item.ToxicFungus, WorldNeed.ToxicFungus }, { Item.WitchWeed, WorldNeed.WitchWeed }, { Item.Essence, WorldNeed.Pools },
            { Item.ScaledHide, WorldNeed.Mud }, { Item.Silk, WorldNeed.Willows },
            // Eventos.
            { Item.SkyIronOre, WorldNeed.MeteorGround }, { Item.StarShard, WorldNeed.MeteorGround },
        };

        /// <summary>As receitas varridas: todo insumo que só vem do mundo tem uma linha na tabela de garantias.
        /// Uma receita nova com um insumo que ninguém garante cai aqui.</summary>
        [Test]
        public void EveryIngredientThatOnlyTheWorldGives_HasAGuarantee()
        {
            var made = new HashSet<Item>();
            foreach (RecipeDef r in Recipes.All) made.Add(r.Out);
            var loose = new List<string>();
            foreach (RecipeDef r in Recipes.All)
            {
                if (r.N1 > 0 && !made.Contains(r.In1) && !Sources.ContainsKey(r.In1)) loose.Add($"{r.In1} ({r.Name})");
                if (r.N2 > 0 && !made.Contains(r.In2) && !Sources.ContainsKey(r.In2)) loose.Add($"{r.In2} ({r.Name})");
            }
            Assert.IsEmpty(loose, "insumo que só vem do mundo, sem garantia");
            for (int i = 0; i < WorldGuarantees.Table.Length; i++) Assert.AreEqual((WorldNeed)i, WorldGuarantees.Table[i].Need, "a tabela na ordem dos nomes");
            foreach (WorldSize size in WorldSizes.Playable)
                Assert.GreaterOrEqual(DeepRules.Ruins(size), CaveRules.Tablets, "uma ruína para cada tábua, em qualquer tamanho");
        }
    }
}
