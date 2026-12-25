using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    [BurstCompile]
    partial struct CropGrowthJob : IJobEntity
    {
        [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
        [ReadOnly] public NativeHashMap<VoxelDeltaKey, byte> KeptWater;
        [ReadOnly] public NativeHashMap<VoxelDeltaKey, ushort> Edits;
        [ReadOnly] public BufferLookup<WaterCell> WaterCells;
        [ReadOnly] public WorldMap Map;
        public VoxelWorldConfig Config;
        public Season Season;
        public float Days, WeatherFactor;
        /// <summary>H4-5: onde há muda ancestral crescida (a lavoura a até 10 blocos cresce 20% mais), e se
        /// as fadas cuidam da lavoura dentro da floresta (Amiga em diante).</summary>
        [ReadOnly] public NativeArray<float3> Shade;
        public bool Fairies;
        /// <summary>H4-7: a cinza da erupção (centro do vulcão e raio; 0 sem cinza que freie a lavoura).</summary>
        public float2 AshAt;
        public float AshReach;


        void Execute(in Field field, DynamicBuffer<FieldCell> cells)
        {
            float growth = Days * Crops.Speed(field.Crop, Season);
            if (growth <= 0f) return;
            for (int i = 0; i < cells.Length; i++)
            {
                FieldCell cell = cells[i];
                if (cell.Stage != CropStage.Growing) continue;
                cell.WaterDays = math.max(0f,cell.WaterDays-Days);
                bool dry = WeatherFactor < 1f;
                cell.NeedsWater = dry && cell.WaterDays <= 0f && !(field.Size.x > 0 && Irrigated(field.Ground(i)));
                float factor = dry && !cell.NeedsWater ? 1f : WeatherFactor;
                // H4-7: sob a cinza, metade; o canteiro que ficou sob ela, depois, 25% mais rápido.
                float ash = AshReach > 0f && field.Size.x > 0 && math.distancesq((float2)field.Ground(i).xz, AshAt) <= AshReach * AshReach ? WorldEventRules.AshGrowth : 1f;
                cell.Growth += growth * factor * ash * Fed(cell) * (field.Size.x > 0 ? Tended(field.Ground(i)) : 1f);
                if (cell.Growth >= 1f)
                {
                    cell.Growth = 1f;
                    cell.Stage = CropStage.Ripe;
                }
                cells[i] = cell;
            }
        }

        /// <summary>O adubo do canteiro: o alquímico ou a cinza, o maior dos dois (não multiplicam).</summary>
        static float Fed(in FieldCell cell) =>
            math.max(cell.Fertilized ? AlchemyRules.FertilizerGrowth : 1f, cell.Ashen ? WorldEventRules.AshBonus : 1f);

        /// <summary>H4-5: a sombra da árvore antiga e as fadas (o maior dos dois, não somados).</summary>
        float Tended(int3 ground)
        {
            float k = 1f;
            float reach = ForestRules.ShadeReach * ForestRules.ShadeReach;
            for (int s = 0; s < Shade.Length; s++)
                if (math.distancesq(Shade[s].xz, (float2)ground.xz + 0.5f) <= reach) { k = ForestRules.ShadeGrowth; break; }
            if (Fairies && Map.Forest.Contains((float2)ground.xz + 0.5f)) k = math.max(k, ForestRules.FairyGrowth);
            return k;
        }

        bool Irrigated(int3 ground)
        {
            // A ditch can be level with the soil or cut one voxel deeper. Only its live water counts.
            for (int i = 0; i < 4; i++)
            {
                int sign = i < 2 ? 1 : -1;
                int3 side = ground + (i % 2 == 0 ? new int3(sign, 0, 0) : new int3(0, 0, sign));
                if (HasWater(side) || HasWater(side - new int3(0, 1, 0))) return true;
            }
            return false;
        }

        bool HasWater(int3 at)
        {
            if (!VoxelMath.IsVoxelInWorld(at, Config)) return false;
            int3 sub = VoxelMath.WorldToSubchunk(at, Config.SubchunkSize);
            int index = VoxelMath.LocalIndex(at - sub * Config.SubchunkSize, Config.SubchunkSize);
            if (Loaded.TryGetValue(sub, out Entity entity))
            {
                if (!WaterCells.HasBuffer(entity)) return false;
                DynamicBuffer<WaterCell> cells = WaterCells[entity];
                return index < cells.Length && cells[index].Amount >= Water.Max / 2;
            }
            // Keep distant fields growing from the same water snapshot used to reload the channel.
            var key = new VoxelDeltaKey(sub, index);
            if (KeptWater.TryGetValue(key, out byte kept)) return kept >= Water.Max / 2;
            TerrainColumn column = TerrainGenerator.Column(at.x, at.z, TerrainContext.For(Config.Seed, Map));
            bool water = TerrainGenerator.WaterAt(at.y, column) != 0
                || (column.HasCaveWater && at.y > column.CaveFloor && at.y <= column.CaveWaterTop);
            if (!water) return false;
            return Edits.TryGetValue(key, out ushort block) ? block == BlockIds.Air
                : TerrainGenerator.BlockAt(at.y, column, Config.MinY) == BlockIds.Air;
        }
    }
}
