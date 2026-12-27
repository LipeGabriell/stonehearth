using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números do que o gelo abre (H4-3): a caixa de gelo, a câmara fria e o gelo que derrete.</summary>
    public static class ColdStoreRules
    {
        public const int IceBoxLogs = 3;
        /// <summary>A comida numa pilha a até tantos blocos da caixa de gelo (com gelo) não estraga.</summary>
        public const float IceBoxReach = 3f;
        /// <summary>A caixa gasta 1 gelo a cada tantos dias; cabem tantos nela.</summary>
        public const float IceDays = 3f;
        public const int IceBoxCapacity = 3;
        public const int ChamberBricks = 8, ChamberCrystals = 2;
        public const float ChamberReach = 5f;
        /// <summary>Gelo em estoque comum, fora do bioma Frio, derrete em tantos dias.</summary>
        public static float IceMeltDays => 1f / Spoilage.PerDay(Item.Ice);
        public const float FillSeconds = 2f;
    }

    /// <summary>O gelo dentro de uma caixa de gelo (peça), e quando o bloco de agora acaba.</summary>
    public struct IceBox : IComponentData
    {
        public int Ice;
        public double MeltAt;
    }

    /// <summary>
    /// Guardar comida sem estragar (H4-3): a caixa de gelo, com gelo, conserva a comida das pilhas a
    /// até 3 blocos e gasta 1 gelo a cada 3 dias; a câmara fria conserva a até 5 sem gastar nada.
    /// O gelo em estoque comum derrete em 3 dias fora do bioma Frio (perto de uma delas, não).
    /// </summary>
    public static class ColdStore
    {
        /// <summary>O gelo da caixa no tempo: cada bloco dura 3 dias.</summary>
        public static void Melt(ref IceBox box, double now)
        {
            while (box.Ice > 0 && now >= box.MeltAt)
            {
                box.Ice--;
                box.MeltAt = box.Ice > 0 ? box.MeltAt + ColdStoreRules.IceDays * WorldTime.DayLength : 0;
            }
        }

        /// <summary>Gelo posto na caixa (o primeiro bloco começa a durar agora).</summary>
        public static int AddIce(EntityManager em, Entity box, int count, double now)
        {
            if (!em.Exists(box)) return 0;
            IceBox b = em.HasComponent<IceBox>(box) ? em.GetComponentData<IceBox>(box) : default;
            Melt(ref b, now);
            int put = math.min(count, ColdStoreRules.IceBoxCapacity - b.Ice);
            if (put <= 0) return 0;
            if (b.Ice == 0) b.MeltAt = now + ColdStoreRules.IceDays * WorldTime.DayLength;
            b.Ice += put;
            if (em.HasComponent<IceBox>(box)) em.SetComponentData(box, b);
            else em.AddComponentData(box, b);
            return put;
        }

        public static int IceIn(EntityManager em, Entity box, double now)
        {
            if (!em.HasComponent<IceBox>(box)) return 0;
            IceBox b = em.GetComponentData<IceBox>(box);
            Melt(ref b, now);
            return b.Ice;
        }

        /// <summary>As caixas com gelo e as câmaras frias construídas agora (o gelo de cada caixa posto em dia).</summary>
        public static void Keepers(EntityManager em, double now, List<(float3 At, float Reach)> keepers)
        {
            keepers.Clear();
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.IceBox && p.Kind != PartKind.ColdChamber) continue;
                if (!MechanicsSystem.IsBuilt(em, e)) continue;
                if (p.Kind == PartKind.ColdChamber)
                {
                    keepers.Add((new float3(p.Anchor.x + 1f, p.Anchor.y, p.Anchor.z + 1f), ColdStoreRules.ChamberReach));
                    continue;
                }
                if (!em.HasComponent<IceBox>(e)) continue;
                IceBox b = em.GetComponentData<IceBox>(e);
                Melt(ref b, now);
                em.SetComponentData(e, b);
                if (b.Ice > 0) keepers.Add((new float3(p.Anchor.x + 0.5f, p.Anchor.y, p.Anchor.z + 0.5f), ColdStoreRules.IceBoxReach));
            }
        }

        /// <summary>Esta pilha (o bloco dela) está ao alcance de uma caixa com gelo ou de uma câmara fria.</summary>
        public static bool Kept(List<(float3 At, float Reach)> keepers, int3 cell)
        {
            var c = new float3(cell.x + 0.5f, cell.y, cell.z + 0.5f);
            foreach (var k in keepers)
            {
                float3 d = c - k.At;
                if (math.abs(d.x) <= k.Reach + 0.5f && math.abs(d.z) <= k.Reach + 0.5f && math.abs(d.y) <= k.Reach) return true;
            }
            return false;
        }

        /// <summary>O bioma Frio onde fica uma pilha (lá o gelo não derrete).</summary>
        public static bool ColdPlace(EntityManager em, int3 cell)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            return !q.IsEmpty && TerrainGenerator.Column(cell.x, cell.z, VoxelWorldBootstrap.TerrainContextOf(em)).Biome == Biome.Cold;
        }
    }

    /// <summary>O que a caixa de gelo salva: o gelo dentro e quando o bloco de agora acaba (pela posição).</summary>
    [System.Serializable]
    public class ColdStoreSave
    {
        [System.Serializable] public class BoxDto { public int x, y, z, ice; public double meltAt; }
        public List<BoxDto> boxes = new List<BoxDto>();

        public static ColdStoreSave Capture(EntityManager em)
        {
            var save = new ColdStoreSave();
            using var q = em.CreateEntityQuery(typeof(MechanicalPart), typeof(IceBox));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                int3 a = em.GetComponentData<MechanicalPart>(e).Anchor;
                IceBox b = em.GetComponentData<IceBox>(e);
                save.boxes.Add(new BoxDto { x = a.x, y = a.y, z = a.z, ice = b.Ice, meltAt = b.MeltAt });
            }
            return save;
        }

        public static void Restore(EntityManager em, ColdStoreSave save)
        {
            if (save == null) return;
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (BoxDto b in save.boxes)
                foreach (Entity e in all)
                {
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    if (p.Kind != PartKind.IceBox || !p.Anchor.Equals(new int3(b.x, b.y, b.z))) continue;
                    var box = new IceBox { Ice = b.ice, MeltAt = b.meltAt };
                    if (em.HasComponent<IceBox>(e)) em.SetComponentData(e, box);
                    else em.AddComponentData(e, box);
                }
        }
    }
}
