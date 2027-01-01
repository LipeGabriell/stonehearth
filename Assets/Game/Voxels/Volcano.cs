using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>Um túnel de lava: do ponto A na encosta ao B no interior, largo (raio 4), de chão plano.</summary>
    public struct VolcanoTunnel
    {
        public float3 A, B;
        public float Radius;
        /// <summary>O túnel que leva ao ninho.</summary>
        public bool ToNest;
    }

    /// <summary>
    /// H4-6 · o vulcão da planta (BASE-4), achado uma vez quando o mapa é feito: o cone de basalto
    /// com faixas de cinza, a cratera com o lago de lava e a boca permanente, o lado baixo da borda
    /// de onde desce o rio de lava, os túneis, o ninho sob a cratera, os cristais ígneos, as
    /// fumarolas e as bocas das encostas (adormecidas). O gerador põe o cone na coluna
    /// (<see cref="VolcanoShape"/>) e os veios e cristais como blocos fixos (<see cref="WorldMap.DeepProps"/>).
    /// </summary>
    public struct VolcanoSite
    {
        public bool Has;
        /// <summary>No mundo novo a encosta já está no terreno, gasta pela água: aqui só a cratera, a borda e a vala da lava.</summary>
        public bool Baked;
        /// <summary>O contorno: quem pergunta se um ponto está dentro pergunta a ele.</summary>
        public PlaceShape Shape;
        public float2 Centre { get => Shape.Centre; set => Shape.Centre = value; }
        public float BaseRadius { get => Shape.Radius; set => Shape.Radius = value; }
        /// <summary>O território do dragão: um alcance em volta do vulcão, sempre redondo.</summary>
        public float Territory;
        /// <summary>O chão em volta (a base do cone) e o alto da borda.</summary>
        public int BaseY, PeakY;
        public float CraterRadius;
        /// <summary>O fundo da cratera (bloco sólido mais baixo) e o alto do lago (lava até aqui).</summary>
        public int CraterFloor, LakeTop;
        /// <summary>O lado baixo da borda (direção) e a altura dela ali (um acima do lago).</summary>
        public float2 Notch;
        public int RimLow;
        /// <summary>A boca permanente, no fundo da cratera.</summary>
        public int3 Vent;
        public FixedList512Bytes<VolcanoTunnel> Tunnels;
        /// <summary>O chão do ninho no meio (onde fica o tesouro), seu raio e altura.</summary>
        public int3 Nest;
        public float NestRadius;
        public int NestHeight;
        public FixedList512Bytes<int3> Crystals;
        public FixedList512Bytes<int3> Fumaroles;
        public FixedList128Bytes<int3> SlopeVents;
        /// <summary>O rio de lava: de onde sai na borda até onde para, pelo lado baixo.</summary>
        public int3 RiverStart, RiverEnd;

        public float RimRadius => CraterRadius + VolcanoRules.RimThickness;
    }

    /// <summary>Os números do vulcão gerado (H4-6, Parte B).</summary>
    public static class VolcanoRules
    {
        public const int HeightMin = 70, HeightMax = 100;
        public const float CraterMin = 20f, CraterMax = 30f;
        /// <summary>A borda tem tanto de espessura; a cratera desce tanto abaixo dela; o lado baixo, tanto.</summary>
        public const float RimThickness = 4f;
        public const int CraterDepth = 14, NotchDepth = 6;
        /// <summary>O anel de terra de cinza em volta do cone, quase sem árvores.</summary>
        public const float AshRing = 60f;
        /// <summary>O rio de lava desce tanto pelo lado baixo; a vala dele, tanto de fundo e de meia largura.</summary>
        public const int RiverLength = 80, TroughDepth = 2;
        public const float TroughHalf = 1.5f;
        /// <summary>A lava do rio gerado: rasa, não anda de lado, esfria em 1 dia.</summary>
        public const byte RiverAmount = 11;
        public const int TunnelsMin = 3, TunnelsMax = 5;
        public const float TunnelRadius = 4f;
        public const float NestRadius = 30f;
        public const int NestHeight = 20, NestPools = 4, PoolRadius = 2;
        public const int CrystalsMin = 8, CrystalsMax = 14;
        public const int FumarolesMin = 10, FumarolesMax = 20;
        public const int ObsidianVeins = 6, BlackIronVeins = 4, VeinSize = 3;
        public const int SlopeVents = 3;
        /// <summary>Faixas de cinza no cone: uma faixa de tanto a cada tanto de altura.</summary>
        public const int AshBandEvery = 9, AshBandThick = 2;
        /// <summary>A curva da encosta (côncava: íngreme no alto).</summary>
        public const float ProfilePower = 1.6f;
    }

    public static class VolcanoShape
    {
        /// <summary>0 fora; 1 o anel de cinza; 2 o cone; 3 a cratera.</summary>
        public const byte None = 0, Ring = 1, Cone = 2, Crater = 3;

        public static byte ZoneAt(in VolcanoSite s, float2 p)
        {
            if (!s.Has) return None;
            // A cratera é redonda; o pé do cone segue o contorno.
            if (math.distance(p, s.Centre) < s.CraterRadius) return Crater;
            float d = s.Shape.Far(p);
            if (d < s.BaseRadius) return Cone;
            if (d < s.BaseRadius + VolcanoRules.AshRing) return Ring;
            return None;
        }

        /// <summary>Quanto o ponto está do lado baixo (1 na direção do entalhe, 0 longe dele).</summary>
        static float NotchWeight(in VolcanoSite s, float2 p)
        {
            float2 dir = math.normalizesafe(p - s.Centre);
            float c = math.dot(dir, s.Notch);
            return math.smoothstep(0.93f, 0.995f, c);
        }

        /// <summary>A altura do chão do cone num ponto (sem o terreno): a bacia da cratera, a borda, a encosta.</summary>
        public static int ConeSurface(in VolcanoSite s, float2 p)
        {
            float d = math.distance(p, s.Centre);
            float rim = math.lerp(s.PeakY, s.RimLow, NotchWeight(s, p));
            if (d < s.CraterRadius)
            {
                float t = d / s.CraterRadius;
                return (int)math.floor(math.lerp(s.CraterFloor, s.RimLow, t * t));
            }
            if (d < s.RimRadius) return (int)math.floor(rim);
            float along = d;
            d = math.max(s.RimRadius, s.Shape.Far(p));
            float u = math.saturate((d - s.RimRadius) / math.max(1f, s.BaseRadius - s.RimRadius));
            float h = s.BaseY + (rim - s.BaseY) * math.pow(1f - u, VolcanoRules.ProfilePower);
            // A vala do rio de lava, pelo lado baixo.
            if (InRiverBand(s, p, along, out float lateral))
                h -= lateral <= VolcanoRules.TroughHalf ? VolcanoRules.TroughDepth : VolcanoRules.TroughDepth * 0.5f;
            return (int)math.floor(h);
        }

        /// <summary>O chão do vulcão num ponto dele: o cone calculado ou, no mundo novo, a encosta que está no terreno.</summary>
        public static int Ground(in VolcanoSite s, in WorldMap map, float2 p) =>
            s.Baked && map.Blocks.Made && math.distance(p, s.Centre) >= s.RimRadius ? map.Blocks.Ground[map.Blocks.Index((int2)math.floor(p))] : ConeSurface(s, p);

        static bool InRiverBand(in VolcanoSite s, float2 p, float d, out float lateral)
        {
            float2 rel = p - s.Centre;
            float along = math.dot(rel, s.Notch);
            lateral = math.abs(math.dot(rel, new float2(-s.Notch.y, s.Notch.x)));
            return along >= s.RimRadius && along <= s.RimRadius + VolcanoRules.RiverLength + 4 && lateral <= VolcanoRules.TroughHalf + 1f && d >= s.RimRadius;
        }

        /// <summary>Muda a coluna do gerador para o cone (o chão sobe, sem água nem caverna em cima).</summary>
        public static void Column(in VolcanoSite s, float2 p, ref int surface, ref int waterTop, ref int caveHeight, ref byte caveKind, out byte zone)
        {
            zone = ZoneAt(s, p);
            if (zone < Cone) return;
            if (s.Baked && math.distance(p, s.Centre) >= s.RimRadius)
            {
                // A encosta é a do terreno; só a vala do rio de lava entra nela.
                if (InRiverBand(s, p, math.distance(p, s.Centre), out float side) && side <= VolcanoRules.TroughHalf + 0.5f) surface -= VolcanoRules.TroughDepth;
                waterTop = math.min(waterTop, surface);
                caveHeight = 0;
                caveKind = 0;
                return;
            }
            int cone = ConeSurface(s, p);
            // A cratera é escavada; a encosta cobre o terreno (o que for mais alto fica, perto da base).
            surface = zone == Crater || s.Baked ? cone : math.max(surface, cone);
            waterTop = math.min(waterTop, surface);
            caveHeight = 0;
            caveKind = 0;
        }

        /// <summary>O bloco do cone a uma altura: basalto com faixas de cinza.</summary>
        public static ushort ConeBlock(int y)
        {
            int k = ((y % VolcanoRules.AshBandEvery) + VolcanoRules.AshBandEvery) % VolcanoRules.AshBandEvery;
            return k < VolcanoRules.AshBandThick ? BlockIds.Ash : BlockIds.Basalt;
        }

        /// <summary>Dentro do ninho (o salão sob a cratera), aberto.</summary>
        public static bool InNest(in VolcanoSite s, int3 v)
        {
            if (v.y <= s.Nest.y - 1 || v.y > s.Nest.y + s.NestHeight) return false;
            float2 d = (float2)v.xz + 0.5f - ((float2)s.Nest.xz + 0.5f);
            float r = math.lengthsq(d) / (s.NestRadius * s.NestRadius);
            float h = (v.y - (s.Nest.y - 1)) / (float)s.NestHeight;
            return r + h * h < 1f;
        }

        /// <summary>O ponto do túnel mais perto e a distância de lado, para o chão plano.</summary>
        public static bool InTunnel(in VolcanoSite s, int3 v)
        {
            float3 c = (float3)v + new float3(0.5f, 0f, 0.5f);
            for (int i = 0; i < s.Tunnels.Length; i++)
            {
                VolcanoTunnel t = s.Tunnels[i];
                float2 ab = t.B.xz - t.A.xz;
                float len = math.length(ab);
                if (len < 0.01f) continue;
                float u = math.saturate(math.dot(c.xz - t.A.xz, ab) / (len * len));
                float2 on = t.A.xz + ab * u;
                if (math.distance(on, c.xz) > t.Radius) continue;
                float floor = math.floor(math.lerp(t.A.y, t.B.y, u));
                if (c.y >= floor && c.y < floor + t.Radius * 1.5f) return true;
            }
            return false;
        }

        /// <summary>A boca do túnel dá no ar livre: do lado de fora, em algum ponto, o chão da encosta corta o vão dele.</summary>
        public static bool TunnelOpen(in VolcanoTunnel t, in TerrainContext ctx)
        {
            float2 along = math.normalizesafe(t.A.xz - t.B.xz);
            int floor = (int)math.floor(t.A.y);
            for (float k = -t.Radius; k <= t.Radius; k += 1f)
            {
                int2 p = (int2)math.floor(t.A.xz + along * k);
                int surface = TerrainGenerator.Column(p.x, p.y, ctx).Surface;
                if (surface >= floor - CharacterScale.MaxClimb - 1 && surface < floor + CharacterScale.BodyCells) return true;
            }
            return false;
        }

        /// <summary>As poças de lava do chão do ninho (um bloco de fundo).</summary>
        public static bool InNestPool(in VolcanoSite s, int3 v, out int pool)
        {
            pool = -1;
            if (v.y != s.Nest.y - 1) return false;
            for (int i = 0; i < VolcanoRules.NestPools; i++)
            {
                float a = i * (2f * math.PI / VolcanoRules.NestPools) + 0.6f;
                float2 at = (float2)s.Nest.xz + new float2(math.cos(a), math.sin(a)) * s.NestRadius * 0.55f;
                if (math.distance((float2)v.xz + 0.5f, at) <= VolcanoRules.PoolRadius) { pool = i; return true; }
            }
            return false;
        }

        /// <summary>O que o interior do vulcão (ninho, túneis, poças) faz num bloco gerado.</summary>
        public static ushort Carve(in VolcanoSite s, int3 v, ushort block)
        {
            if (InNestPool(s, v, out _)) return BlockIds.Air;
            if (InNest(s, v) || InTunnel(s, v)) return BlockIds.Air;
            // O chão do ninho é de basalto.
            if (v.y == s.Nest.y - 1 && math.distance((float2)v.xz, (float2)s.Nest.xz) < s.NestRadius && block != BlockIds.Air) return BlockIds.Basalt;
            return block;
        }

        public static bool InCrater(in VolcanoSite s, int3 v) =>
            s.Has && math.distance((float2)v.xz + 0.5f, s.Centre) < s.CraterRadius && v.y > s.CraterFloor - 1 && v.y <= s.PeakY + 3;

        /// <summary>O interior do vulcão (cratera, túneis, ninho): lugar quente.</summary>
        public static bool Interior(in VolcanoSite s, int3 v) =>
            s.Has && (InCrater(s, v) || InNest(s, v) || InTunnel(s, v));

        /// <summary>No cone ou no anel não nasce árvore nem arbusto.</summary>
        public static bool NoTrees(in VolcanoSite s, float2 p) => ZoneAt(s, p) != None;
    }

    /// <summary>A lava gerada do vulcão: o lago da cratera (com a boca no fundo), o rio que esfria e as poças do ninho.</summary>
    public static class VolcanoLava
    {
        public static void Seed(in VolcanoSite s, in TerrainContext ctx, NativeHashMap<int3, LavaCell> cells, NativeList<LavaVent> vents, NativeParallelHashSet<int3> active,
            double now, int3 subchunkSize, NativeParallelHashSet<int3> changed)
        {
            if (!s.Has) return;
            int r = (int)math.ceil(s.CraterRadius);
            int2 c = (int2)math.floor(s.Centre);
            for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
            {
                float2 p = new float2(c.x + x, c.y + z) + 0.5f;
                if (math.distance(p, s.Centre) >= s.CraterRadius) continue;
                int floor = TerrainGenerator.Column(c.x + x, c.y + z, ctx).Surface;
                for (int y = floor + 1; y <= s.LakeTop; y++) Put(new int3(c.x + x, y, c.y + z), LavaRules.Max);
            }
            vents.Add(new LavaVent { Voxel = s.Vent, RatePerStep = LavaRules.CraterVentRate, Always = true });
            for (int i = 0; i < s.SlopeVents.Length; i++)
                vents.Add(new LavaVent { Voxel = s.SlopeVents[i], RatePerStep = LavaRules.OpenVentRate });

            // O rio: uma camada rasa pela vala do lado baixo, até uns 80 blocos.
            float2 side = new float2(-s.Notch.y, s.Notch.x);
            for (int k = 0; k <= VolcanoRules.RiverLength; k++)
            for (int w = -1; w <= 1; w++)
            {
                float2 p = s.Centre + s.Notch * (s.RimRadius + 0.5f + k) + side * w;
                int2 col = (int2)math.floor(p);
                int floor = TerrainGenerator.Column(col.x, col.y, ctx).Surface;
                Put(new int3(col.x, floor + 1, col.y), VolcanoRules.RiverAmount);
            }
            // As poças do chão do ninho.
            int nr = (int)math.ceil(s.NestRadius);
            for (int z = -nr; z <= nr; z++)
            for (int x = -nr; x <= nr; x++)
            {
                var v = new int3(s.Nest.x + x, s.Nest.y - 1, s.Nest.z + z);
                if (VolcanoShape.InNestPool(s, v, out _)) Put(v, LavaRules.Max);
            }

            void Put(int3 v, byte amount)
            {
                cells[v] = new LavaCell { Amount = amount, Fed = now, Moved = now };
                changed.Add(VoxelMath.WorldToSubchunk(v, subchunkSize));
            }
        }
    }
}

namespace Hearth.Voxels
{
    /// <summary>Acha o vulcão da planta e põe os blocos fixos dele (cristais, veios, enxofre) no mapa.</summary>
    public static class VolcanoGen
    {
        /// <summary>A boca dos túneis: a tanto do raio da base; o ângulo mínimo até outro túnel e o do rio (cosseno).</summary>
        const float MouthAt = 0.78f, MouthApart = 0.45f, MouthNotch = 0.85f;
        const int MouthTurns = 72;

        /// <summary>
        /// Garantias (25/12): com um morro mais alto que o cone na frente, o túnel do ninho nascia enterrado e não havia
        /// como chegar ao dragão. A boca gira em volta do cone até dar no ar livre; se em lado nenhum dá, sobe até o
        /// chão que houver.
        /// </summary>
        static void OpenNestTunnel(ref VolcanoSite s, in WorldMap map, float2 seedOffset)
        {
            WorldMap with = map;
            with.Volcano = s;
            var ctx = new TerrainContext { SeedOffset = seedOffset, Map = with };
            VolcanoTunnel first = s.Tunnels[0];
            if (VolcanoShape.TunnelOpen(first, ctx)) return;
            float2 was = math.normalizesafe(first.A.xz - s.Centre);
            for (int k = 1; k < MouthTurns; k++)
            {
                // Dos lados mais perto do sorteado para os mais longe.
                float turn = (k % 2 == 0 ? -1f : 1f) * ((k + 1) / 2) * (2f * math.PI / MouthTurns);
                math.sincos(turn, out float sn, out float cs);
                var dir = new float2(was.x * cs - was.y * sn, was.x * sn + was.y * cs);
                bool free = math.dot(dir, s.Notch) <= MouthNotch;
                for (int t = 1; t < s.Tunnels.Length && free; t++)
                    free = math.dot(dir, math.normalizesafe(s.Tunnels[t].A.xz - s.Centre)) < math.cos(MouthApart);
                if (!free) continue;
                VolcanoTunnel turned = NestTunnel(s, map, dir);
                if (!VolcanoShape.TunnelOpen(turned, ctx)) continue;
                s.Tunnels[0] = turned;
                return;
            }
            int2 mouth = (int2)math.floor(first.A.xz);
            first.A.y = TerrainGenerator.Column(mouth.x, mouth.y, ctx).Surface - 1;
            s.Tunnels[0] = first;
        }

        /// <summary>O túnel que leva ao ninho, com a boca para este lado.</summary>
        static VolcanoTunnel NestTunnel(in VolcanoSite s, in WorldMap map, float2 dir)
        {
            float2 outside = s.Shape.Toward(dir, MouthAt), inside = s.Centre + dir * (s.NestRadius - 2f);
            return new VolcanoTunnel
            {
                A = new float3(outside.x, VolcanoShape.Ground(s, map, outside) - 1, outside.y),
                B = new float3(inside.x, s.Nest.y, inside.y), Radius = VolcanoRules.TunnelRadius, ToNest = true,
            };
        }

        public static void Build(ref WorldMap map, float2 seedOffset)
        {
            map.Volcano = default;
            if (!map.HasPlan || !map.DeepProps.IsCreated) return;
            if (!WorldPlan.TryFind(map.Plan, PlaceKind.Volcano, out PlanPlace place)) return;
            // Do lugar e da semente, só: não desloca nenhum sorteio do resto do mundo.
            var random = Random.CreateFromIndex(math.hash(new float3(place.Centre, place.Radius)) ^ math.hash(seedOffset) ^ 0x564F4C43u);
            var s = new VolcanoSite { Has = true, Shape = place.Shape, Territory = place.Territory };

            // A base: a altura média do chão no círculo da base.
            float sum = 0f;
            for (int i = 0; i < 16; i++)
            {
                float a = i * (2f * math.PI / 16f);
                sum += map.HeightAt(s.Shape.Toward(new float2(math.cos(a), math.sin(a)), 1f));
            }
            s.BaseY = (int)math.round(math.max(sum / 16f, WorldMap.SeaLevel + 4f));
            s.PeakY = s.BaseY + random.NextInt(VolcanoRules.HeightMin, VolcanoRules.HeightMax + 1);
            s.CraterRadius = random.NextFloat(VolcanoRules.CraterMin, VolcanoRules.CraterMax);
            s.CraterFloor = s.PeakY - VolcanoRules.CraterDepth;
            s.RimLow = s.PeakY - VolcanoRules.NotchDepth;
            s.LakeTop = s.RimLow - 1;
            if (map.Blocks.Made) Seat(ref s, map);
            float notch = random.NextFloat(0f, 2f * math.PI);
            s.Notch = new float2(math.cos(notch), math.sin(notch));
            s.Vent = new int3((int)math.floor(s.Centre.x), s.CraterFloor + 1, (int)math.floor(s.Centre.y));
            s.Nest = new int3((int)math.floor(s.Centre.x), s.BaseY + 2, (int)math.floor(s.Centre.y));
            s.NestRadius = VolcanoRules.NestRadius;
            s.NestHeight = VolcanoRules.NestHeight;
            s.RiverStart = Cell(s.Centre + s.Notch * (s.RimRadius + 0.5f));
            s.RiverEnd = Cell(s.Centre + s.Notch * (s.RimRadius + 0.5f + VolcanoRules.RiverLength));

            // Os túneis: o primeiro leva ao ninho; os outros descem a um fundo cego sob a cratera.
            int tunnels = random.NextInt(VolcanoRules.TunnelsMin, VolcanoRules.TunnelsMax + 1);
            float start = random.NextFloat(0f, 2f * math.PI);
            for (int t = 0; t < tunnels; t++)
            {
                float a = start + t * (2f * math.PI / tunnels);
                float2 dir = new float2(math.cos(a), math.sin(a));
                if (math.dot(dir, s.Notch) > MouthNotch) { a += 0.6f; dir = new float2(math.cos(a), math.sin(a)); } // longe do rio
                float2 outside = s.Shape.Toward(dir, MouthAt);
                var A = new float3(outside.x, VolcanoShape.Ground(s, map, outside) - 1, outside.y);
                if (t == 0) { s.Tunnels.Add(NestTunnel(s, map, dir)); continue; }
                float2 n = s.Centre + dir * (s.CraterRadius + 6f);
                var B = new float3(n.x, math.max(s.Nest.y + 4, A.y - 10), n.y);
                s.Tunnels.Add(new VolcanoTunnel { A = A, B = B, Radius = VolcanoRules.TunnelRadius });
            }

            OpenNestTunnel(ref s, map, seedOffset);

            // Os cristais ígneos: na parede do ninho e no fundo dos túneis cegos.
            int crystals = random.NextInt(VolcanoRules.CrystalsMin, VolcanoRules.CrystalsMax + 1);
            int deepEnds = s.Tunnels.Length - 1;
            int inNest = crystals - math.min(deepEnds, crystals / 3);
            float c0 = random.NextFloat(0f, 2f * math.PI);
            for (int i = 0; i < inNest; i++)
            {
                float a = c0 + i * (2f * math.PI / inNest);
                float2 at = (float2)s.Nest.xz + 0.5f + new float2(math.cos(a), math.sin(a)) * (s.NestRadius + 0.6f);
                var cell = new int3((int)math.floor(at.x), s.Nest.y, (int)math.floor(at.y));
                Put(ref map, cell, BlockIds.IgneousCrystal);
                s.Crystals.Add(cell);
            }
            for (int t = 1; t < s.Tunnels.Length && s.Crystals.Length < crystals; t++)
            {
                VolcanoTunnel tn = s.Tunnels[t];
                float2 along = math.normalizesafe(tn.B.xz - tn.A.xz);
                float2 at = tn.B.xz + along * (tn.Radius + 0.6f);
                var cell = new int3((int)math.floor(at.x), (int)math.floor(tn.B.y), (int)math.floor(at.y));
                Put(ref map, cell, BlockIds.IgneousCrystal);
                s.Crystals.Add(cell);
            }

            // O ferro negro, nas paredes dos túneis.
            for (int v = 0; v < VolcanoRules.BlackIronVeins; v++)
            {
                VolcanoTunnel tn = s.Tunnels[v % s.Tunnels.Length];
                float u = random.NextFloat(0.3f, 0.8f);
                float3 on = math.lerp(tn.A, tn.B, u);
                float2 side = math.normalizesafe(new float2(-(tn.B.z - tn.A.z), tn.B.x - tn.A.x)) * (random.NextBool() ? 1f : -1f);
                float2 wall = on.xz + side * (tn.Radius + 0.6f);
                for (int k = 0; k < VolcanoRules.VeinSize; k++)
                    Put(ref map, new int3((int)math.floor(wall.x), (int)math.floor(on.y) + 1 + k, (int)math.floor(wall.y)), BlockIds.BlackIron);
            }

            // A obsidiana, em veios à mostra na encosta; as fumarolas, com o enxofre em volta; as bocas das encostas.
            for (int v = 0; v < VolcanoRules.ObsidianVeins; v++)
            {
                int2 col = SlopePoint(ref random, s, 0.35f, 0.9f);
                int top = VolcanoShape.Ground(s, map, (float2)col + 0.5f);
                for (int k = 0; k < VolcanoRules.VeinSize; k++) Put(ref map, new int3(col.x, top - k, col.y), BlockIds.Obsidian);
            }
            int fumaroles = random.NextInt(VolcanoRules.FumarolesMin, VolcanoRules.FumarolesMax + 1);
            for (int f = 0; f < fumaroles; f++)
            {
                int2 col = SlopePoint(ref random, s, 0.3f, 0.85f);
                int top = VolcanoShape.Ground(s, map, (float2)col + 0.5f);
                s.Fumaroles.Add(new int3(col.x, top, col.y));
                for (int d = 0; d < 4; d++)
                {
                    int2 n = col + (d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1));
                    Put(ref map, new int3(n.x, VolcanoShape.Ground(s, map, (float2)n + 0.5f), n.y), BlockIds.Sulfur);
                }
            }
            for (int v = 0; v < VolcanoRules.SlopeVents; v++)
            {
                int2 col = SlopePoint(ref random, s, 0.45f, 0.6f);
                s.SlopeVents.Add(new int3(col.x, VolcanoShape.Ground(s, map, (float2)col + 0.5f) + 1, col.y));
            }
            map.Volcano = s;
        }

        /// <summary>O vulcão do mundo novo: a borda fica na altura que o cone tem ali.</summary>
        static void Seat(ref VolcanoSite s, in WorldMap map)
        {
            s.Baked = true;
            int top = int.MinValue;
            for (int k = 0; k < 48; k++)
            {
                float a = k * 2f * math.PI / 48f;
                top = math.max(top, map.Blocks.Ground[map.Blocks.Index((int2)math.floor(s.Centre + new float2(math.cos(a), math.sin(a)) * (s.RimRadius + 1.5f)))]);
            }
            s.PeakY = top + 1;
            s.CraterFloor = s.PeakY - VolcanoRules.CraterDepth;
            s.RimLow = s.PeakY - VolcanoRules.NotchDepth;
            s.LakeTop = s.RimLow - 1;
        }

        static int3 Cell(float2 p) => new int3((int)math.floor(p.x), 0, (int)math.floor(p.y));

        /// <summary>Um ponto da encosta entre duas frações do raio da base, longe do rio.</summary>
        static int2 SlopePoint(ref Random random, in VolcanoSite s, float from, float to)
        {
            for (int tries = 0; ; tries++)
            {
                float a = random.NextFloat(0f, 2f * math.PI);
                float2 dir = new float2(math.cos(a), math.sin(a));
                if (tries < 8 && math.dot(dir, s.Notch) > 0.9f) continue;
                float d = math.lerp(s.RimRadius + 4f, s.BaseRadius, random.NextFloat(from, to));
                return (int2)math.floor(s.Shape.Toward(dir, d / s.BaseRadius));
            }
        }

        static void Put(ref WorldMap map, int3 at, ushort block)
        {
            map.DeepProps[at] = block;
            map.DeepPropColumns.Add(at.xz);
        }
    }
}
