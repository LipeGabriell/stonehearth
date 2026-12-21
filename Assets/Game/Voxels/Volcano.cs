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
        public float2 Centre;
        public float BaseRadius, Territory;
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
            float d = math.distance(p, s.Centre);
            if (d < s.CraterRadius) return Crater;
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
            float u = math.saturate((d - s.RimRadius) / math.max(1f, s.BaseRadius - s.RimRadius));
            float h = s.BaseY + (rim - s.BaseY) * math.pow(1f - u, VolcanoRules.ProfilePower);
            // A vala do rio de lava, pelo lado baixo.
            if (InRiverBand(s, p, d, out float lateral))
                h -= lateral <= VolcanoRules.TroughHalf ? VolcanoRules.TroughDepth : VolcanoRules.TroughDepth * 0.5f;
            return (int)math.floor(h);
        }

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
            int cone = ConeSurface(s, p);
            // A cratera é escavada; a encosta cobre o terreno (o que for mais alto fica, perto da base).
            surface = zone == Crater ? cone : math.max(surface, cone);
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
        public static void Seed(in VolcanoSite s, NativeHashMap<int3, LavaCell> cells, NativeList<LavaVent> vents, NativeParallelHashSet<int3> active,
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
                int floor = VolcanoShape.ConeSurface(s, p);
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
                int floor = VolcanoShape.ConeSurface(s, (float2)col + 0.5f);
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
