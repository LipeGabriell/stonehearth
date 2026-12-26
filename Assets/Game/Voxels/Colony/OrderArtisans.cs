using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>
    /// Ofícios (lote 1): cada pedido de fabricação é Automático (um profissional disponível e apto
    /// pega) ou reservado a um artesão escolhido. Reservado, só ele o faz: ninguém o substitui em
    /// silêncio. Se o escolhido deixa de poder fazê-lo (morreu, foi embora, trocou de ofício, se
    /// aposentou, mora em outro lugar, não tem o nível), o pedido fica parado com o motivo e um aviso
    /// no diário, e o jogador troca à mão. Indisponível só por um tempo (dormindo, ocupado, em
    /// viagem), o pedido espera por ele. O que fazer com a indisponibilidade permanente está
    /// pendente (specs/MECANICAS-APROVADAS-ASTRA.md): por ora, nada automático.
    /// </summary>
    public static class OrderArtisans
    {
        /// <summary>Um artesão apto a um pedido, com as chances de cada qualidade nas mãos dele.</summary>
        public struct Candidate
        {
            public Entity Villager;
            public int Id;
            public string Name;
            public int Level;
            /// <summary>Comum, Incomum, Rara, Épica (vazio quando a receita não tem qualidade).</summary>
            public float[] Chances;
        }

        /// <summary>Os moradores do lugar do pedido que podem fazê-lo (ofício, nível), do maior nível para o menor.</summary>
        public static List<Candidate> Candidates(EntityManager em, Entity order)
        {
            var list = new List<Candidate>();
            if (!em.Exists(order) || !em.HasComponent<ProductionOrder>(order)) return list;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            return Candidates(em, Recipes.All[o.Recipe], PlaceOf(em, o));
        }

        /// <summary>Os aptos a uma receita num lugar, antes de existir o pedido (a janela da oficina).</summary>
        public static List<Candidate> Candidates(EntityManager em, in RecipeDef r, Entity place)
        {
            List<Candidate> list = Artisans(em, r, place);
            for (int i = list.Count - 1; i >= 0; i--) if (list[i].Level < r.MinLevel) list.RemoveAt(i);
            return list;
        }

        /// <summary>Quem é do ofício da receita e mora no lugar, com nível para ela ou não, do maior nível para o menor.</summary>
        public static List<Candidate> Artisans(EntityManager em, in RecipeDef r, Entity place)
        {
            var list = new List<Candidate>();
            bool single = Settlements.Ordered(em).Count <= 1;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.IsTrader || who.Retired || who.Profession != r.Profession) continue;
                int level = Professions.Level(who.Experience);
                if (!single && Settlements.HomeOf(em, v) != place) continue;
                list.Add(new Candidate { Villager = v, Id = who.Id, Name = who.Name.ToString(), Level = level, Chances = ChancesAt(r, level) });
            }
            list.Sort((a, b) => b.Level != a.Level ? b.Level.CompareTo(a.Level) : a.Id.CompareTo(b.Id));
            return list;
        }

        /// <summary>As chances de Comum, Incomum, Rara e Épica de quem tem este nível (vazio sem qualidade).</summary>
        public static float[] ChancesAt(in RecipeDef r, int level)
        {
            if (!CraftQualities.Applies(r)) return System.Array.Empty<float>();
            var c = new float[4];
            for (int q = 0; q < 4; q++) c[q] = CraftQualities.Chance(level, (CraftQuality)q);
            return c;
        }

        /// <summary>Reserva o pedido a um artesão (id 0: Automático). Os lotes já na fila de outros voltam ao pedido.</summary>
        public static void Reserve(EntityManager em, Entity order, int artisanId, string name = null)
        {
            if (!em.Exists(order) || !em.HasComponent<ProductionOrder>(order)) return;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            o.ArtisanId = artisanId;
            o.ArtisanName = default;
            if (artisanId != 0)
            {
                Entity v = ColonyLog.Find(em, artisanId);
                string n = name ?? (v != Entity.Null ? em.GetComponentData<Villager>(v).Name.ToString() : "");
                o.ArtisanName.CopyFromTruncated(n);
            }
            o.ArtisanWarned = false;
            o.Blocked = default;
            if (artisanId != 0)
            {
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadWrite<QueuedCraft>());
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all)
                {
                    if (em.GetComponentData<Villager>(v).Id == artisanId) continue;
                    DynamicBuffer<QueuedCraft> queue = em.GetBuffer<QueuedCraft>(v);
                    for (int i = queue.Length - 1; i >= 0; i--)
                    {
                        if (queue[i].Order != order) continue;
                        queue.RemoveAt(i);
                        o.Assigned = System.Math.Max(0, o.Assigned - 1);
                    }
                }
            }
            em.SetComponentData(order, o);
        }

        public static bool Reserved(in ProductionOrder o) => o.ArtisanId != 0;

        /// <summary>
        /// Por que o artesão escolhido não pode fazer o pedido (null: pode, mesmo que agora esteja
        /// dormindo, ocupado ou em viagem, e o pedido o espera).
        /// </summary>
        public static string Unavailable(EntityManager em, in ProductionOrder o, Entity place, bool single)
        {
            if (o.ArtisanId == 0) return null;
            RecipeDef r = Recipes.All[o.Recipe];
            string name = o.ArtisanName.Length > 0 ? o.ArtisanName.ToString() : "o artesão escolhido";
            Entity v = ColonyLog.Find(em, o.ArtisanId);
            if (v == Entity.Null) return $"{name} não está mais na vila";
            Villager who = em.GetComponentData<Villager>(v);
            if (who.IsTrader) return $"{name} não está mais na vila";
            if (who.Retired) return $"{name} se aposentou";
            string trade = Professions.Name(r.Profession).ToLowerInvariant();
            if (who.Profession != r.Profession) return $"{name} não é mais {trade}";
            if (Professions.Level(who.Experience) < r.MinLevel) return $"{name} ainda não é {trade} {TradeLevels.Name(r.MinLevel)}";
            if (!single && !em.HasComponent<Travelling>(v) && !em.HasComponent<OnJourney>(v) && Settlements.HomeOf(em, v) != place)
                return $"{name} mora em outro lugar";
            return null;
        }

        /// <summary>Os insumos de um lote: item, quanto há no estoque do lugar, quanto o lote pede.</summary>
        public static List<(Item item, int have, int need)> Inputs(EntityManager em, Entity order)
        {
            var list = new List<(Item, int, int)>();
            if (!em.Exists(order) || !em.HasComponent<ProductionOrder>(order)) return list;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            RecipeDef r = Recipes.All[o.Recipe];
            ColonyStock stock = Settlements.Stock(em, PlaceOf(em, o));
            list.Add((r.In1, stock.Get(r.In1), r.N1));
            if (r.N2 > 0) list.Add((r.In2, stock.Get(r.In2), r.N2));
            if (r.Alchemy) list.Add((Item.Flask, stock.Get(Item.Flask), r.OutCount));
            return list;
        }

        /// <summary>O assentamento de um pedido (o da vila, sem outro).</summary>
        public static Entity PlaceOf(EntityManager em, in ProductionOrder o) =>
            o.Settlement != Entity.Null && em.Exists(o.Settlement) && em.HasComponent<Settlement>(o.Settlement) ? o.Settlement : Settlements.Village(em);
    }
}
