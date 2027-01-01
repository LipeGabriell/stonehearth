using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>As poções que um membro de um grupo leva para o grupo usar (H4-2, em viagem). Caiu, ficam no chão;
    /// levado pelos orcs, perdem-se; de volta em casa, vão para o estoque.</summary>
    [InternalBufferCapacity(0)]
    public struct PotionBag : IBufferElementData
    {
        public Potion Kind;
        public int Count;
    }

    /// <summary>
    /// Poções em viagem (H4-2): o jogador diz, poção por poção, quantas doses um grupo leva. Vale para o grupo de
    /// ataque, a ajuda, o socorro, o reforço, a escolta e a expedição (que já leva uma cura por pessoa). Cada
    /// um busca a sua parte na pilha antes da estrada. Longe de casa valem as mesmas regras de uso.
    /// </summary>
    public static class GroupPotions
    {
        /// <summary>As que servem na estrada: as que as regras de uso gastam longe de casa.</summary>
        public static readonly Potion[] Kinds = { Potion.Healing, Potion.Oil, Potion.BladePoison, Potion.Stoneskin, Potion.Antidote };

        public static bool Useful(Potion p) => System.Array.IndexOf(Kinds, p) >= 0;

        /// <summary>O grupo que sai leva as doses escolhidas (o que houver acima da reserva), repartidas entre todos.</summary>
        public static void Pack(EntityManager em, Entity group, IReadOnlyList<Entity> members, bool expedition = false)
        {
            if (group == Entity.Null || !em.Exists(group) || members.Count == 0) return;
            int next = 0;
            foreach (Potion p in Kinds)
            {
                if (expedition && p == Potion.Healing) continue; // uma por pessoa, sempre (Journeys)
                int want = Alchemy.PerGroup(em, p);
                if (want <= 0) continue;
                Entity place = TravelPacks.PlaceOf(em, members[0]);
                int n = math.min(want, TravelPacks.Free(em, Alchemy.ItemOf(p), place) - Alchemy.Reserve(em, p));
                var share = new int[members.Count];
                for (int i = 0; i < n; i++) share[next++ % members.Count]++;
                for (int i = 0; i < share.Length; i++) TravelPacks.Add(em, group, members[i], place, Alchemy.ItemOf(p), share[i], PackInto.Potion);
            }
        }

        public static void Put(EntityManager em, Entity v, Potion p, int count)
        {
            if (count <= 0) return;
            DynamicBuffer<PotionBag> bag = em.HasBuffer<PotionBag>(v) ? em.GetBuffer<PotionBag>(v) : em.AddBuffer<PotionBag>(v);
            for (int i = 0; i < bag.Length; i++)
                if (bag[i].Kind == p) { bag[i] = new PotionBag { Kind = p, Count = bag[i].Count + count }; return; }
            bag.Add(new PotionBag { Kind = p, Count = count });
        }

        /// <summary>Quantas doses desta poção ele leva consigo (a do lutador ou as do grupo).</summary>
        public static int Carried(EntityManager em, Entity v, Potion p)
        {
            int n = 0;
            if (em.HasComponent<CarriedPotion>(v) && em.GetComponentData<CarriedPotion>(v).Kind == p) n += math.max(0, em.GetComponentData<CarriedPotion>(v).Count);
            if (em.HasBuffer<PotionBag>(v)) foreach (PotionBag b in em.GetBuffer<PotionBag>(v, true)) if (b.Kind == p) n += b.Count;
            return n;
        }

        /// <summary>Gasta uma das que leva consigo; falso se não leva nenhuma.</summary>
        public static bool Use(EntityManager em, Entity v, Potion p)
        {
            if (em.HasComponent<CarriedPotion>(v))
            {
                CarriedPotion c = em.GetComponentData<CarriedPotion>(v);
                if (c.Kind == p && c.Count > 0)
                {
                    if (--c.Count <= 0) em.RemoveComponent<CarriedPotion>(v);
                    else em.SetComponentData(v, c);
                    return true;
                }
            }
            if (!em.HasBuffer<PotionBag>(v)) return false;
            DynamicBuffer<PotionBag> bag = em.GetBuffer<PotionBag>(v);
            for (int i = 0; i < bag.Length; i++)
            {
                if (bag[i].Kind != p || bag[i].Count <= 0) continue;
                if (bag[i].Count > 1) bag[i] = new PotionBag { Kind = p, Count = bag[i].Count - 1 };
                else bag.RemoveAt(i);
                if (em.GetBuffer<PotionBag>(v).Length == 0) em.RemoveComponent<PotionBag>(v);
                return true;
            }
            return false;
        }

        /// <summary>Põe no chão tudo o que levava para o grupo.</summary>
        public static void Drop(EntityManager em, Entity v, int3 at)
        {
            if (!em.HasBuffer<PotionBag>(v)) return;
            var left = new List<PotionBag>();
            foreach (PotionBag b in em.GetBuffer<PotionBag>(v, true)) left.Add(b);
            em.RemoveComponent<PotionBag>(v);
            foreach (PotionBag b in left) if (b.Count > 0) StockpileOps.Drop(em, Alchemy.ItemOf(b.Kind), b.Count, at, FlowCause.Moved);
        }

        public static void Lose(EntityManager em, Entity v)
        {
            if (em.HasBuffer<PotionBag>(v)) em.RemoveComponent<PotionBag>(v);
        }

        /// <summary>De volta (ou o grupo não saiu): as doses que sobraram vão para o estoque do lugar.</summary>
        public static bool Unpack(EntityManager em, Entity v)
        {
            if (!em.HasBuffer<PotionBag>(v) || em.HasComponent<OnJourney>(v) || em.HasComponent<Assaulting>(v) || em.HasComponent<AmbushHelp>(v)
                || em.HasComponent<PostRelief>(v) || em.HasComponent<TownRescue>(v) || TravelPacks.PlaceOf(em, v) == Entity.Null) return false;
            Drop(em, v, em.GetComponentData<VillagerBody>(v).Feet);
            return true;
        }

        /// <summary>O que um grupo leva, somado (a ficha do grupo).</summary>
        public static List<(Potion Kind, int Count)> Of(EntityManager em, Entity group)
        {
            var list = new List<(Potion, int)>();
            if (!em.HasBuffer<TravelMember>(group)) return list;
            foreach (Potion p in Alchemy.All)
            {
                int n = 0;
                foreach (TravelMember m in em.GetBuffer<TravelMember>(group, true)) if (em.Exists(m.Member)) n += Carried(em, m.Member, p);
                if (n > 0) list.Add((p, n));
            }
            return list;
        }

        /// <summary>Para o save: pares (poção, doses).</summary>
        public static int[] Capture(EntityManager em, Entity v)
        {
            if (!em.HasBuffer<PotionBag>(v)) return null;
            DynamicBuffer<PotionBag> bag = em.GetBuffer<PotionBag>(v, true);
            var data = new int[bag.Length * 2];
            for (int i = 0; i < bag.Length; i++) { data[2 * i] = (int)bag[i].Kind; data[2 * i + 1] = bag[i].Count; }
            return data;
        }

        public static void Restore(EntityManager em, Entity v, int[] data)
        {
            if (data == null) return;
            for (int i = 0; i + 1 < data.Length; i += 2) Put(em, v, (Potion)data[i], data[i + 1]);
        }
    }
}
