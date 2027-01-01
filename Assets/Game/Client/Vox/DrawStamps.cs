using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Client
{
    /// <summary>
    /// Um número que só muda quando o que se vê de alguma coisa muda: os sistemas de desenho o comparam com o do quadro
    /// anterior e, igual, mandam o que já estava pronto.
    /// </summary>
    [BurstCompile]
    public static class DrawStamps
    {
        public static ulong Mix(ulong h, ulong v) => (h ^ v ^ (v >> 29)) * 1099511628211UL + 0x9E3779B97F4A7C15UL;
        public static ulong Mix(ulong h, int v) => Mix(h, (ulong)(uint)v);
        public static ulong Mix(ulong h, float v) => Mix(h, (ulong)math.asuint(v));
        public static ulong Mix(ulong h, int3 v) => Mix(Mix(Mix(h, v.x), v.y), v.z);
        public static ulong Mix(ulong h, Entity e) => Mix(Mix(h, e.Index), e.Version);
        public static long Key(Entity e) => (long)e.Index << 32 | (uint)e.Version;
        public static long Key(int2 v) => (long)v.x << 32 | (uint)v.y;

        /// <summary>Os blocos de alguns subchunks: muda com cada edição neles, e quando entram ou saem do mundo.</summary>
        public static ulong Blocks(ulong h, int3[] subchunks, in NativeHashMap<int3, Entity> loaded, ref ComponentLookup<SubchunkVersion> versions)
        {
            foreach (int3 sub in subchunks)
                h = loaded.TryGetValue(sub, out Entity e) && versions.TryGetComponent(e, out SubchunkVersion v) ? Mix(Mix(h, e), (ulong)v.EditVersion) : Mix(h, 7);
            return h;
        }

        /// <summary>As coisas largadas no chão: qual, quantas e onde.</summary>
        [BurstCompile]
        public static void Goods(in NativeArray<Entity> entities, in NativeArray<GroundItem> items, ref ulong h)
        {
            for (int i = 0; i < items.Length; i++)
                h = Mix(Mix(Mix(Mix(h, entities[i]), (int)items[i].Item), items[i].Count), items[i].Cell);
        }

        /// <summary>O que há em cada vaga de uma pilha.</summary>
        [BurstCompile]
        public static void Slots(in NativeArray<StockpileSlot> slots, ref ulong h)
        {
            for (int i = 0; i < slots.Length; i++) h = Mix(Mix(h, (int)slots[i].Item), slots[i].Count);
        }

        /// <summary>
        /// Como cada célula da lavoura é desenhada: 255 fora dela; senão, o modelo (0 a estaca, 1 nenhum, 2 a 5 da muda à
        /// madura) mais oito vezes a terra (0 sem monte, 1 seca, 2 normal, 3 regada).
        /// </summary>
        [BurstCompile]
        public static void Crops(in NativeArray<FieldCell> cells, ref NativeArray<byte> looks, ref ulong h)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                FieldCell c = cells[i];
                int look = 255;
                if (c.Stage != CropStage.Outside)
                {
                    look = c.Stage switch
                    {
                        CropStage.Untilled => 0, CropStage.Tilled => 1, CropStage.Ripe => 5,
                        _ => c.Growth < 0.3f ? 2 : c.Growth < 0.65f ? 3 : 4,
                    };
                    if (c.Stage != CropStage.Untilled) look += c.NeedsWater ? 8 : c.WaterDays > 0f ? 24 : 16;
                }
                looks[i] = (byte)look;
                h = Mix(h, look);
            }
        }
    }

    /// <summary>As peças postas no mundo, no que o desenho lê delas: onde, como viradas, de que feitio, prontas ou quebradas.</summary>
    [BurstCompile]
    struct PartStampJob : IJobChunk
    {
        [ReadOnly] public EntityTypeHandle Entities;
        [ReadOnly] public ComponentTypeHandle<MechanicalPart> Parts;
        [ReadOnly] public ComponentTypeHandle<ObjectBuild> Builds;
        [ReadOnly] public ComponentTypeHandle<Broken> Wrecks;
        public NativeReference<ulong> Stamp;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            ulong h = Stamp.Value;
            NativeArray<Entity> entities = chunk.GetNativeArray(Entities);
            NativeArray<MechanicalPart> parts = chunk.GetNativeArray(ref Parts);
            bool builds = chunk.Has(ref Builds);
            NativeArray<ObjectBuild> build = builds ? chunk.GetNativeArray(ref Builds) : default;
            h = DrawStamps.Mix(h, chunk.Has(ref Wrecks) ? 1 : 2);
            for (int i = 0; i < parts.Length; i++)
            {
                MechanicalPart p = parts[i];
                h = DrawStamps.Mix(DrawStamps.Mix(h, entities[i]), p.Anchor);
                h = DrawStamps.Mix(h, (ulong)p.Kind | (ulong)p.Orientation << 8 | (ulong)p.OpeningStyle << 16 | (ulong)p.Closed << 24
                    | (!builds || build[i].Built ? 1UL : 0UL) << 40);
            }
            Stamp.Value = h;
        }
    }
}
