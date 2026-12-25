using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O que alguém do grupo traz de quem morreu na viagem: larga em casa, ao chegar.</summary>
    [InternalBufferCapacity(0)]
    public struct ComradeGear : IBufferElementData
    {
        public Item Item;
        public int Count;
    }

    /// <summary>
    /// O que era de quem morreu: a ferramenta do ofício, as ferramentas de trabalho, as armas e a roupa.
    /// Fica no chão onde morreu, para alguém recolher; em viagem, vai com quem do grupo ainda estiver de
    /// pé, e sem ninguém fica no lugar.
    /// </summary>
    public static class Belongings
    {
        public static List<(Item Item, int Count)> Of(EntityManager em, Entity v)
        {
            var list = new List<(Item, int)>();
            void Add(bool has, Item item) { if (has) list.Add((item, 1)); }
            Villager me = em.GetComponentData<Villager>(v);
            if (me.IsTrader) return list;
            if (Professions.Tool(me.Profession, out Item tool))
                list.Add((me.IronSword && Professions.BetterWeapon(me.Profession, int.MaxValue, out Item better) ? better : tool, 1));
            if (em.HasComponent<ToolGrade>(v))
            {
                ToolGrade t = em.GetComponentData<ToolGrade>(v);
                Add(t.IronPickaxe, Item.IronPickaxe); Add(t.IronAxe, Item.IronAxe);
                Add(t.BlackPickaxe, Item.BlackPickaxe); Add(t.BlackAxe, Item.BlackAxe);
            }
            if (em.HasComponent<Equipment>(v))
            {
                // A máscara de ervas em uso não volta: já está gasta.
                Equipment g = em.GetComponentData<Equipment>(v);
                Add(g.Helmet, Item.Helmet); Add(g.Vest, Item.Vest); Add(g.Coat, Item.FurCoat); Add(g.Suit, Item.SalamanderSuit);
                Add(g.Scales, Item.ScaleArmor); Add(g.ScaleVest, Item.ScaleVest); Add(g.Longbow, Item.Longbow);
                Add(g.StarBlade, Item.StarBlade); Add(g.BlackSword, Item.BlackSword); Add(g.ObsidianArrow, Item.ObsidianArrow);
            }
            Add(me.Lantern, Item.Lantern);
            Add(em.HasComponent<HaulGear>(v) && em.GetComponentData<HaulGear>(v).Cart, Item.Wheelbarrow);
            if (em.HasComponent<Militiaman>(v) && em.GetComponentData<Militiaman>(v).Weapon != MilitiaWeapon.None)
                list.Add((Militia.ItemOf(em.GetComponentData<Militiaman>(v).Weapon), 1));
            if (em.HasComponent<CarriedPotion>(v) && em.GetComponentData<CarriedPotion>(v).Count > 0)
                list.Add((Alchemy.ItemOf(em.GetComponentData<CarriedPotion>(v).Kind), em.GetComponentData<CarriedPotion>(v).Count));
            if (em.HasBuffer<ComradeGear>(v))
                foreach (ComradeGear c in em.GetBuffer<ComradeGear>(v, true)) list.Add((c.Item, c.Count));
            return list;
        }

        /// <summary>Quem morre deixa tudo: com o grupo de viagem, ou no chão. Diz quem levou (Null: ninguém).</summary>
        public static Entity Leave(EntityManager em, Entity v)
        {
            List<(Item Item, int Count)> things = Of(em, v);
            if (things.Count == 0) return Entity.Null;
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;
            Entity group = em.HasComponent<OnJourney>(v) ? em.GetComponentData<OnJourney>(v).Group
                : em.HasComponent<Travelling>(v) ? em.GetComponentData<Travelling>(v).Group : Entity.Null;
            if (group != Entity.Null && em.Exists(group) && em.HasBuffer<TravelMember>(group))
            {
                foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true))
                {
                    if (m.Member == v || !em.Exists(m.Member) || !em.HasComponent<Villager>(m.Member)
                        || em.HasComponent<KnockedOut>(m.Member) || em.HasComponent<Captive>(m.Member)) continue;
                    Entity bearer = m.Member;
                    DynamicBuffer<ComradeGear> load = em.HasBuffer<ComradeGear>(bearer) ? em.GetBuffer<ComradeGear>(bearer) : em.AddBuffer<ComradeGear>(bearer);
                    foreach ((Item item, int count) in things) load.Add(new ComradeGear { Item = item, Count = count });
                    return bearer;
                }
                // Na estrada o corpo não está no mundo: fica no ponto da rota onde o grupo está.
                if (em.HasComponent<Travelling>(v) && em.HasBuffer<TravelStep>(group) && em.GetBuffer<TravelStep>(group, true).Length > 0)
                {
                    DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(group, true);
                    at = route[math.clamp((int)em.GetComponentData<TravelGroup>(group).Progress, 0, route.Length - 1)].Cell;
                }
            }
            foreach ((Item item, int count) in things) StockpileOps.Drop(em, item, count, at);
            return Entity.Null;
        }

        /// <summary>De volta da viagem: larga aos pés o que trouxe do companheiro, para o estoque.</summary>
        public static bool Unload(EntityManager em, Entity v)
        {
            if (!em.HasBuffer<ComradeGear>(v) || em.HasComponent<OnJourney>(v) || em.HasComponent<Travelling>(v)) return false;
            using NativeArray<ComradeGear> load = em.GetBuffer<ComradeGear>(v).ToNativeArray(Allocator.Temp);
            em.RemoveComponent<ComradeGear>(v);
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            foreach (ComradeGear c in load) StockpileOps.Drop(em, c.Item, c.Count, feet);
            return load.Length > 0;
        }
    }
}
