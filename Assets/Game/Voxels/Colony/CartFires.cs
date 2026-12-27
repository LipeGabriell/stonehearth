using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Uma carroça em chamas: some no fim, com a carga.</summary>
    public struct BurningCart : IComponentData
    {
        public double Until;
    }

    /// <summary>
    /// A carroça é de madeira e queima como as peças (H4-6): a até 1 bloco de lava, ou onde o fogo do Mago, do
    /// pote ou do dragão pega. Arde 10 s e some, com a carga; o boi se solta. Só a parada: em viagem ela passa,
    /// e o dragão tem a regra dele para quem está na estrada.
    /// </summary>
    public static class CartFires
    {
        internal static bool Parked(EntityManager em, in Cart c) => c.Group == Entity.Null || !em.Exists(c.Group);

        internal static void Light(EntityManager em, Entity cart, double now)
        {
            if (!em.HasComponent<BurningCart>(cart)) em.AddComponentData(cart, new BurningCart { Until = now + LavaRules.BurnSeconds });
        }

        /// <summary>Acende as carroças paradas a até tanto de algum dos pontos.</summary>
        public static void Ignite(EntityManager em, NativeArray<int3> centres, int radius, double now)
        {
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if (!Parked(em, c)) continue;
                bool hit = false;
                foreach (int3 centre in centres) hit |= math.distancesq((float3)c.Cell, (float3)centre) <= (radius + 1) * (radius + 1) + 0.01f;
                if (hit) Light(em, cart, now);
            }
        }

        /// <summary>De quarto em quarto de segundo: as que a lava toca pegam fogo; as que acabaram de arder somem.</summary>
        public static void Step(EntityManager em, in LavaState lava, double now)
        {
            foreach (Entity cart in Carts.All(em))
            {
                if (em.HasComponent<BurningCart>(cart))
                {
                    if (em.GetComponentData<BurningCart>(cart).Until <= now) Gone(em, cart);
                    continue;
                }
                Cart c = em.GetComponentData<Cart>(cart);
                if (lava.Cells.Count > 0 && Parked(em, c) && Lava.Near(lava.Cells, c.Cell, c.Cell + new int3(0, 1, 0), LavaRules.BurnReach)) Light(em, cart, now);
            }
        }

        static void Gone(EntityManager em, Entity cart)
        {
            Cart c = em.GetComponentData<Cart>(cart);
            if (!Parked(em, c)) { em.RemoveComponent<BurningCart>(cart); return; } // saiu a tempo
            if (c.Ox != Entity.Null) Carts.FreeOx(em, c.Ox);
            // A carga da linha de um posto fica no posto, não na carroça: a que ia nela queima junto. A da
            // fundação volta para a lista do que falta carregar.
            if (c.Owner != Entity.Null && em.Exists(c.Owner) && em.HasComponent<Outpost>(c.Owner))
            {
                bool founding = em.GetComponentData<Outpost>(c.Owner).Phase == OutpostPhase.Loading;
                var lost = new List<OutpostCargo>();
                foreach (OutpostCargo x in em.GetBuffer<OutpostCargo>(c.Owner)) lost.Add(x);
                em.GetBuffer<OutpostCargo>(c.Owner).Clear();
                if (founding)
                {
                    DynamicBuffer<OutpostManifest> missing = em.GetBuffer<OutpostManifest>(c.Owner);
                    foreach (OutpostCargo x in lost) missing.Add(new OutpostManifest { Item = x.Item, Count = x.Count });
                }
            }
            em.DestroyEntity(cart);
            ColonyLog.Post(em, "O fogo queimou uma carroça, com a carga.", MessageKind.Danger, c.Cell);
        }
    }
}
