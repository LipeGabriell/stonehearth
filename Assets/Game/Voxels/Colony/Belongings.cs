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
        /// <summary>Ofícios: a qualidade e a autoria da peça (Record.Count 0: comum, sem registro).</summary>
        public Piece Record;
    }

    /// <summary>
    /// O que era de quem morreu: a ferramenta do ofício, as ferramentas de trabalho, as armas e a roupa.
    /// Fica no chão onde morreu, para alguém recolher; em viagem, vai com quem do grupo ainda estiver de
    /// pé, e sem ninguém fica no lugar.
    /// </summary>
    public static class Belongings
    {
        static List<(Item Item, int Count)> Worn(EntityManager em, Entity v)
        {
            var list = new List<(Item, int)>();
            void Add(bool has, Item item) { if (has) list.Add((item, 1)); }
            Villager me = em.GetComponentData<Villager>(v);
            if (me.IsTrader) return list;
            if (Professions.Tool(me.Profession, out Item tool) && (me.IronSword || !Combat.PlainGivenUp(em, v, me.Profession)))
                list.Add((me.IronSword && Professions.BetterWeapon(me.Profession, int.MaxValue, out Item better) ? better : tool, 1));
            if (em.HasComponent<ToolGrade>(v))
            {
                ToolGrade t = em.GetComponentData<ToolGrade>(v);
                Add(t.Pickaxe, Item.Pickaxe); Add(t.Axe, Item.Axe);
                Add(t.IronPickaxe, Item.IronPickaxe); Add(t.IronAxe, Item.IronAxe);
                Add(t.BlackPickaxe, Item.BlackPickaxe); Add(t.BlackAxe, Item.BlackAxe);
            }
            if (em.HasComponent<Equipment>(v))
            {
                Equipment g = em.GetComponentData<Equipment>(v);
                Add(g.Helmet, Item.Helmet); Add(g.Vest, Item.Vest); Add(g.Coat, Item.FurCoat); Add(g.Suit, Item.SalamanderSuit);
                Add(g.Scales, Item.ScaleArmor); Add(g.ScaleVest, Item.ScaleVest); Add(g.Longbow, Item.Longbow);
                Add(g.StarBlade, Item.StarBlade); Add(g.BlackSword, Item.BlackSword); Add(g.ObsidianArrow, Item.ObsidianArrow);
                Add(g.Mask, Item.HerbMask);
            }
            Add(me.Profession == Profession.Druid, Item.DruidStaff);
            Add(me.Lantern, Item.Lantern);
            Add(em.HasComponent<HaulGear>(v) && em.GetComponentData<HaulGear>(v).Cart, Item.Wheelbarrow);
            if (em.HasComponent<Militiaman>(v) && em.GetComponentData<Militiaman>(v).Weapon != MilitiaWeapon.None)
                list.Add((Militia.ItemOf(em.GetComponentData<Militiaman>(v).Weapon), 1));
            if (em.HasBuffer<PotionBag>(v)) foreach (PotionBag b in em.GetBuffer<PotionBag>(v, true)) list.Add((Alchemy.ItemOf(b.Kind), b.Count));
            if (em.HasComponent<CarriedPotion>(v) && em.GetComponentData<CarriedPotion>(v).Count > 0)
                list.Add((Alchemy.ItemOf(em.GetComponentData<CarriedPotion>(v).Kind), em.GetComponentData<CarriedPotion>(v).Count));
            return list;
        }

        /// <summary>Tudo o que era dele, cada peça com o registro dela (que sai do buffer dele), e o que trazia de um companheiro.</summary>
        static List<ComradeGear> Take(EntityManager em, Entity v)
        {
            var things = new List<ComradeGear>();
            foreach ((Item item, int count) in Worn(em, v))
            {
                int left = count;
                for (; left > 0 && Pieces.Take(em, v, item, best: true, out Piece one); left--)
                    things.Add(new ComradeGear { Item = item, Count = 1, Record = one });
                if (left > 0) things.Add(new ComradeGear { Item = item, Count = left });
            }
            if (em.HasBuffer<ComradeGear>(v))
                foreach (ComradeGear c in em.GetBuffer<ComradeGear>(v, true)) things.Add(c);
            return things;
        }

        /// <summary>No chão, com o registro no lugar (assentamento) onde caiu.</summary>
        static void Lay(EntityManager em, in ComradeGear thing, int3 at)
        {
            StockpileOps.Drop(em, thing.Item, thing.Count, at);
            if (thing.Record.Count > 0) Pieces.Add(em, Settlements.Of(em, at), thing.Record);
            if (thing.Item == Item.DruidStaff) Druids.StaffFell(em);
        }

        /// <summary>Quem morre deixa tudo: com o grupo de viagem, ou no chão. Diz quem levou (Null: ninguém).</summary>
        public static Entity Leave(EntityManager em, Entity v)
        {
            List<ComradeGear> things = Take(em, v);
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
                    foreach (ComradeGear thing in things) load.Add(thing);
                    return bearer;
                }
                // Na estrada o corpo não está no mundo: fica no ponto da rota onde o grupo está.
                if (em.HasComponent<Travelling>(v) && em.HasBuffer<TravelStep>(group) && em.GetBuffer<TravelStep>(group, true).Length > 0)
                {
                    DynamicBuffer<TravelStep> route = em.GetBuffer<TravelStep>(group, true);
                    at = route[math.clamp((int)em.GetComponentData<TravelGroup>(group).Progress, 0, route.Length - 1)].Cell;
                }
            }
            foreach (ComradeGear thing in things) Lay(em, thing, at);
            return Entity.Null;
        }

        /// <summary>Deixa o ofício no lugar onde está (o rito do Mago, o do Druida): a ferramenta, ou a arma
        /// melhor, e o que só serve a quem luta ficam no chão. Quem chama grava o ofício novo e solta as peças (Pieces.Shed).</summary>
        public static void LeaveTrade(EntityManager em, Entity v, ref Villager who)
        {
            if (!em.HasComponent<VillagerBody>(v)) return;
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;
            if (Professions.Tool(who.Profession, out Item tool) && (who.IronSword || !Combat.PlainGivenUp(em, v, who.Profession)))
                StockpileOps.Drop(em, who.IronSword && Professions.BetterWeapon(who.Profession, int.MaxValue, out Item better) ? better : tool, 1, at);
            who.IronSword = false;
            Loadout.Free(em, v, GearSlot.Weapon);
            Loadout.Free(em, v, GearSlot.OffHand);
            if (!em.HasComponent<Equipment>(v)) return;
            Equipment gear = em.GetComponentData<Equipment>(v);
            if (gear.BlackSword) StockpileOps.Drop(em, Item.BlackSword, 1, at);
            if (gear.StarBlade) StockpileOps.Drop(em, Item.StarBlade, 1, at);
            if (gear.Longbow) StockpileOps.Drop(em, Item.Longbow, 1, at);
            if (gear.ObsidianArrow) StockpileOps.Drop(em, Item.ObsidianArrow, 1, at);
            gear.BlackSword = gear.StarBlade = gear.Longbow = gear.ObsidianArrow = false;
            em.SetComponentData(v, gear);
        }

        /// <summary>De volta da viagem: larga aos pés o que trouxe do companheiro, para o estoque.</summary>
        public static bool Unload(EntityManager em, Entity v)
        {
            if (!em.HasBuffer<ComradeGear>(v) || em.HasComponent<OnJourney>(v) || em.HasComponent<Travelling>(v)) return false;
            using NativeArray<ComradeGear> load = em.GetBuffer<ComradeGear>(v).ToNativeArray(Allocator.Temp);
            em.RemoveComponent<ComradeGear>(v);
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            foreach (ComradeGear c in load) Lay(em, c, feet);
            return load.Length > 0;
        }
    }
}
