using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Para onde vai o que um membro busca no estoque antes de partir.</summary>
    public enum PackInto : byte
    {
        /// <summary>Na mão (as toras da escada, BASE-2).</summary>
        Hands,
        /// <summary>No farnel (as provisões da expedição, H2-6).</summary>
        Lunch,
        /// <summary>A tenda do grupo a pé (H4-3).</summary>
        Tent,
        /// <summary>As toras da tenda (o fogo dela, H4-3).</summary>
        TentLogs,
        /// <summary>A dose de cura que cada um da expedição leva consigo (H4-2).</summary>
        Dose,
        /// <summary>As toras e a barra do conserto na estrada (EXTRA-8): vão com o Engenheiro (FieldMend).</summary>
        Repair,
        /// <summary>As poções que o grupo leva (H4-2, GroupPotions).</summary>
        Potion,
    }

    /// <summary>Por que uma busca está parada (0: não está).</summary>
    public enum PackBlock : byte { None, Missing, NoWay }

    /// <summary>
    /// Lacunas M-003, M-004 e M-005 ("tudo é físico"): o que um membro de um grupo a pé ainda tem
    /// de buscar no estoque antes de pegar a estrada. Fica no grupo; quem busca anda até a pilha,
    /// tira de lá e leva. Enquanto houver, o grupo não sai do lugar de partida. O que está na
    /// lista conta como reservado: outro grupo não parte contando com ele.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct TravelPack : IBufferElementData
    {
        public Entity Member;
        /// <summary>O assentamento de onde o grupo parte: é do estoque dele que isto sai (e lá que está reservado).</summary>
        public Entity Place;
        public Item Item;
        public int Count;
        public PackInto Into;
        /// <summary>Por que está parada, e desde quando (o grupo desiste depois de PackRules.GiveUpSeconds).</summary>
        public PackBlock Blocked;
        public double BlockedSince;
    }

    /// <summary>Uma busca no save (o membro pelo número de morador).</summary>
    [System.Serializable]
    public class PackSave
    {
        public int villager, item, count, into, blocked;
        public double blockedSince;
        /// <summary>Parte de um posto ou de uma cidade (o do centro dado); senão, da vila.</summary>
        public bool post;
        public GameSave.V3 centre;
    }

    public static class PackRules
    {
        /// <summary>Uma busca parada (sem o item no estoque, sem caminho até ele), ou alguém do grupo
        /// impedido de ir (de cama com febre, com os orcs, caído) por tanto tempo de jogo
        /// faz o grupo desistir de partir, com o motivo no diário: duas horas do jogo.</summary>
        public const double GiveUpSeconds = WorldTime.DayLength / 12.0;
    }

    public static class TravelPacks
    {
        /// <summary>
        /// O assentamento de onde alguém parte: o posto ou a cidade em que está, ou a vila se está na
        /// área do estandarte. Null longe de casa (num acampamento, numa vila vizinha): ali não há
        /// estoque da vila de onde tirar nada.
        /// </summary>
        public static Entity PlaceOf(EntityManager em, Entity member)
        {
            float3 at = Travel.PositionOf(em, member);
            Entity place = Settlements.Of(em, at), village = Settlements.Village(em);
            if (place != village) return SettlementRules.Lived(em.GetComponentData<Settlement>(place).Kind) ? place : Entity.Null;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<StreamAnchor>());
            if (q.IsEmpty) return village;
            int2 column = Settlements.ColumnOf(at, Settlements.ColumnSize(em));
            bool banner = false;
            foreach (StreamAnchor a in em.GetBuffer<StreamAnchor>(q.GetSingletonEntity(), true))
            {
                if (a.Kind != AnchorKind.Banner) continue;
                banner = true;
                if (math.cmax(math.abs(column - a.Column)) <= a.Radius) return village;
            }
            return banner ? Entity.Null : village;
        }

        /// <summary>Quanto de um item as listas dos grupos que partem da vila ainda vão buscar.</summary>
        public static int Pending(EntityManager em, Item item) => Pending(em, item, Settlements.Village(em));

        /// <summary>Quanto de um item as listas de todos os grupos que partem deste assentamento ainda vão buscar (o que está reservado).</summary>
        public static int Pending(EntityManager em, Item item, Entity place)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<TravelPack>());
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity g in all)
                foreach (TravelPack p in em.GetBuffer<TravelPack>(g, true))
                    if (p.Item == item && p.Place == place) n += p.Count;
            return n;
        }

        /// <summary>O que o estoque da vila tem de um item fora do que os grupos já vão buscar.</summary>
        public static int Free(EntityManager em, Item item) => Free(em, item, Settlements.Village(em));

        /// <summary>O que o estoque de um assentamento tem de um item fora do que os grupos que partem dele já vão buscar.</summary>
        public static int Free(EntityManager em, Item item, Entity place) =>
            place == Entity.Null ? 0 : math.max(0, Trade.Count(em, item, place) - Pending(em, item, place));

        /// <summary>De onde sai o que este membro ainda vai buscar; Null se não tem o que buscar.</summary>
        public static Entity PlaceToPack(EntityManager em, Entity member)
        {
            if (!em.HasComponent<OnJourney>(member) || em.HasComponent<Travelling>(member)) return Entity.Null;
            return Next(em, em.GetComponentData<OnJourney>(member).Group, member, out _, out TravelPack p) ? p.Place : Entity.Null;
        }

        public static void Add(EntityManager em, Entity group, Entity member, Entity place, Item item, int count, PackInto into)
        {
            if (count <= 0 || !em.Exists(group)) return;
            DynamicBuffer<TravelPack> list = em.HasBuffer<TravelPack>(group) ? em.GetBuffer<TravelPack>(group) : em.AddBuffer<TravelPack>(group);
            list.Add(new TravelPack { Member = member, Place = place, Item = item, Count = count, Into = into });
        }

        /// <summary>Ainda tem o que buscar antes de partir.</summary>
        public static bool Packing(EntityManager em, Entity group, Entity member)
        {
            if (!em.Exists(group) || !em.HasBuffer<TravelPack>(group)) return false;
            foreach (TravelPack p in em.GetBuffer<TravelPack>(group, true)) if (p.Member == member) return true;
            return false;
        }

        /// <summary>A próxima busca de um membro: farnel e tenda antes, o que vai na mão por último
        /// (buscar outra coisa com a mão cheia a largaria).</summary>
        public static bool Next(EntityManager em, Entity group, Entity member, out int index, out TravelPack pack)
        {
            index = -1;
            pack = default;
            if (!em.Exists(group) || !em.HasBuffer<TravelPack>(group)) return false;
            DynamicBuffer<TravelPack> list = em.GetBuffer<TravelPack>(group, true);
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Member != member) continue;
                if (index < 0 || (list[index].Into == PackInto.Hands && list[i].Into != PackInto.Hands)
                    || (list[index].Into == PackInto.TentLogs && list[i].Into == PackInto.Tent))
                    index = i;
            }
            if (index < 0) return false;
            pack = list[index];
            return true;
        }

        public static void Set(EntityManager em, Entity group, int index, in TravelPack pack)
        {
            DynamicBuffer<TravelPack> list = em.GetBuffer<TravelPack>(group);
            if (index >= 0 && index < list.Length) list[index] = pack;
        }

        /// <summary>
        /// Um membro trouxe <paramref name="count"/> do item da busca <paramref name="index"/>: vai para
        /// onde ela manda (a mão já tem o que veio da pilha; o farnel e a tenda tiram da mão).
        /// </summary>
        public static void Took(EntityManager em, Entity group, Entity member, int index, int count)
        {
            DynamicBuffer<TravelPack> list = em.GetBuffer<TravelPack>(group);
            if (index < 0 || index >= list.Length || count <= 0) return;
            TravelPack p = list[index];
            switch (p.Into)
            {
                case PackInto.Lunch:
                {
                    // O farnel é de uma comida só: a outra que estava nele (um lanche do trabalho) fica no
                    // chão, para o estoque, e não vira a comida nova.
                    Lunch had = em.HasComponent<Lunch>(member) ? em.GetComponentData<Lunch>(member) : default;
                    Item left = default;
                    if (had.Count > 0 && had.Food != p.Item)
                    {
                        left = had.Food;
                        StockpileOps.Drop(em, had.Food, had.Count, em.GetComponentData<VillagerBody>(member).Feet);
                        had = default;
                    }
                    var lunch = new Lunch { Food = p.Item, Count = (byte)math.min(byte.MaxValue, had.Count + count) };
                    if (em.HasComponent<Lunch>(member)) em.SetComponentData(member, lunch);
                    else em.AddComponentData(member, lunch);
                    Empty(em, member, p.Item, count);
                    if (left != default) Pieces.Unequip(em, member, left); // Ofícios: a refeição de qualidade fica com a que voltou
                    Pieces.Pack(em, member, p.Item, count); // Ofícios: as melhores peças vão no farnel
                    break;
                }
                case PackInto.Dose:
                    Alchemy.Carry(em, member, Potion.Healing, count);
                    Empty(em, member, p.Item, count);
                    break;
                case PackInto.Repair:
                {
                    FieldMend mend = em.HasComponent<FieldMend>(group) ? em.GetComponentData<FieldMend>(group) : default;
                    if (p.Item == Item.Log) mend.Logs += count; else mend.Iron += count;
                    if (em.HasComponent<FieldMend>(group)) em.SetComponentData(group, mend);
                    else em.AddComponentData(group, mend);
                    Empty(em, member, p.Item, count);
                    break;
                }
                case PackInto.Potion:
                    if (Alchemy.Of(p.Item, out Potion kind)) GroupPotions.Put(em, member, kind, count);
                    Empty(em, member, p.Item, count);
                    break;
                case PackInto.Tent:
                    if (!em.HasComponent<TravelTent>(group)) em.AddComponentData(group, new TravelTent());
                    Empty(em, member, p.Item, count);
                    break;
                case PackInto.TentLogs:
                {
                    TravelTent tent = em.HasComponent<TravelTent>(group) ? em.GetComponentData<TravelTent>(group) : default;
                    tent.Logs += count;
                    if (em.HasComponent<TravelTent>(group)) em.SetComponentData(group, tent);
                    else em.AddComponentData(group, tent);
                    Empty(em, member, p.Item, count);
                    break;
                }
            }
            list = em.GetBuffer<TravelPack>(group);
            p.Count -= count;
            p.Blocked = PackBlock.None;
            p.BlockedSince = 0;
            if (p.Count <= 0) list.RemoveAt(index);
            else list[index] = p;
        }

        /// <summary>Tira da mão o que foi para o farnel ou para a tenda.</summary>
        static void Empty(EntityManager em, Entity member, Item item, int count)
        {
            Carrying c = em.GetComponentData<Carrying>(member);
            if (c.Item != item) return;
            c.Count = math.max(0, c.Count - count);
            if (c.Count == 0) c = new Carrying();
            em.SetComponentData(member, c);
        }

        /// <summary>
        /// O grupo não partiu: o que alguém da expedição já tinha posto no farnel, e a dose de cura, ficam
        /// aos pés dele, para o estoque. (O que está na mão ele mesmo guarda; a tenda, Frost.UnpackTent.)
        /// </summary>
        public static void Unpack(EntityManager em, Entity member)
        {
            if (!em.Exists(member) || !em.HasComponent<VillagerBody>(member)) return;
            int3 feet = em.GetComponentData<VillagerBody>(member).Feet;
            if (em.HasComponent<Lunch>(member))
            {
                Lunch lunch = em.GetComponentData<Lunch>(member);
                if (lunch.Count > 0) StockpileOps.Drop(em, lunch.Food, lunch.Count, feet);
                em.SetComponentData(member, new Lunch());
                if (lunch.Count > 0) Pieces.Unequip(em, member, lunch.Food); // Ofícios
            }
            if (em.HasComponent<CarriedPotion>(member) && em.GetComponentData<CarriedPotion>(member).Kind == Potion.Healing) Alchemy.DropCarried(em, member, feet);
        }

        /// <summary>O que impede alguém de ir com o grupo agora (null: nada; comer e dormir não impedem).</summary>
        public static string HeldBy(EntityManager em, Entity member)
        {
            if (em.HasComponent<Captive>(member)) return "está com os orcs";
            if (em.HasComponent<KnockedOut>(member)) return "está caído, com ferimentos graves";
            if (Colds.HasFever(em, member)) return "está de cama, com febre";
            return VillagerSystem.CanDirect(em, member) ? null : "não pode ir agora";
        }

        /// <summary>Tira a busca (o que era opcional e acabou, ou quem saiu do grupo).</summary>
        public static void Drop(EntityManager em, Entity group, int index)
        {
            if (!em.HasBuffer<TravelPack>(group)) return;
            DynamicBuffer<TravelPack> list = em.GetBuffer<TravelPack>(group);
            if (index >= 0 && index < list.Length) list.RemoveAt(index);
        }

        /// <summary>Tira as buscas de quem não está mais de pé no grupo (morto, caído).</summary>
        public static void Forget(EntityManager em, Entity group)
        {
            if (!em.HasBuffer<TravelPack>(group)) return;
            DynamicBuffer<TravelPack> list = em.GetBuffer<TravelPack>(group);
            for (int i = list.Length - 1; i >= 0; i--)
                if (!em.Exists(list[i].Member) || em.HasComponent<KnockedOut>(list[i].Member)) list.RemoveAt(i);
        }

        /// <summary>A busca parada há mais tempo que PackRules.GiveUpSeconds, e o motivo; null: nenhuma.</summary>
        public static string GiveUp(EntityManager em, Entity group, double now)
        {
            if (!em.HasBuffer<TravelPack>(group)) return null;
            foreach (TravelPack p in em.GetBuffer<TravelPack>(group, true))
            {
                if (p.Blocked == PackBlock.None || now - p.BlockedSince < PackRules.GiveUpSeconds) continue;
                return Why(p);
            }
            return null;
        }

        /// <summary>O motivo de uma busca parada, como o diário e o balão dizem.</summary>
        public static string Why(in TravelPack p)
        {
            string what = ItemCatalog.CountName(p.Item, p.Count);
            string why = p.Blocked == PackBlock.NoWay ? $"sem caminho até o estoque para buscar {what}" : $"{(p.Count == 1 ? "falta" : "faltam")} {what} no estoque";
            return p.Into switch
            {
                PackInto.Hands => why + " para a escada",
                PackInto.Lunch => why + " para as provisões",
                PackInto.Dose or PackInto.Potion => why + " para levar",
                PackInto.Repair => why + " para o conserto",
                _ => why + " para a tenda",
            };
        }

        /// <summary>Para o save: as buscas de um grupo (o membro pelo número de morador).</summary>
        public static List<PackSave> Capture(EntityManager em, Entity group)
        {
            var list = new List<PackSave>();
            if (!em.HasBuffer<TravelPack>(group)) return list;
            foreach (TravelPack p in em.GetBuffer<TravelPack>(group, true))
            {
                if (!em.Exists(p.Member) || !em.HasComponent<Villager>(p.Member)) continue;
                list.Add(new PackSave
                {
                    villager = em.GetComponentData<Villager>(p.Member).Id, item = (int)p.Item, count = p.Count, into = (int)p.Into,
                    blocked = (int)p.Blocked, blockedSince = p.BlockedSince,
                    post = p.Place != Settlements.Village(em),
                    centre = new GameSave.V3(em.Exists(p.Place) && em.HasComponent<Settlement>(p.Place) ? em.GetComponentData<Settlement>(p.Place).Centre : default),
                });
            }
            return list;
        }

        /// <summary>O posto ou a cidade com este centro (Null: não há mais).</summary>
        static Entity PostAt(EntityManager em, int3 centre)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>());
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
            {
                Settlement s = em.GetComponentData<Settlement>(e);
                if (s.Kind != SettlementKind.Village && s.Centre.Equals(centre)) return e;
            }
            return Entity.Null;
        }

        public static void Restore(EntityManager em, Entity group, List<PackSave> saved)
        {
            if (saved == null || saved.Count == 0) return;
            DynamicBuffer<TravelPack> list = em.HasBuffer<TravelPack>(group) ? em.GetBuffer<TravelPack>(group) : em.AddBuffer<TravelPack>(group);
            foreach (PackSave s in saved)
            {
                Entity member = ColonyLog.Find(em, s.villager);
                if (member == Entity.Null) continue;
                list = em.GetBuffer<TravelPack>(group);
                list.Add(new TravelPack
                {
                    Member = member, Place = s.post ? PostAt(em, s.centre.I) : Settlements.Village(em), Item = (Item)s.item, Count = s.count, Into = (PackInto)s.into,
                    Blocked = (PackBlock)s.blocked, BlockedSince = s.blockedSince,
                });
            }
        }
    }
}
