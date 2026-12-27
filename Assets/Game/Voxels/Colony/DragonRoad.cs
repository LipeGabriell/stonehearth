using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O dragão e a estrada (H4-6, EXTRA-1): a carroça em viagem que ele ataca do ar, e o boi que ele leva.</summary>
    public partial class DragonSystem
    {
        /// <summary>O voo em que cada carroça já teve a sua chance (uma por voo).</summary>
        readonly Dictionary<Entity, double> _seenFrom = new Dictionary<Entity, double>();
        float _roadLook;
        /// <summary>Os testes escolhem a sorte.</summary>
        public float CaravanChance = DragonRules.CaravanChance;

        /// <summary>Em voo, a carroça da vila que viaja no território dele tem 20% de chance de ser atacada.</summary>
        void Caravans(EntityManager em, in DragonData d, float dt)
        {
            _roadLook -= dt;
            if (_roadLook > 0f) return;
            _roadLook = 1f;
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if (c.Group == Entity.Null || !em.Exists(c.Group) || !em.HasComponent<TravelCart>(c.Group)) continue;
                if (em.GetComponentData<TravelGroup>(c.Group).State == TravelState.Planning || !Dragon.InTerritory(d, ((float3)c.Cell).xz)) continue;
                if (_seenFrom.TryGetValue(cart, out double flight) && flight == d.Since) continue;
                _seenFrom[cart] = d.Since;
                // A sorte sai do voo e da carroça: carregar o jogo no meio do voo não sorteia de novo.
                if (new Random(math.hash(new uint3((uint)c.Id, (uint)(long)d.Since, 0xD2A6u)) | 1u).NextFloat() >= CaravanChance) continue;
                Attack(em, d, cart, c);
            }
        }

        static void Attack(EntityManager em, in DragonData d, Entity cart, in Cart c)
        {
            int lost = 0;
            var burnt = new List<Item>();
            foreach (CartLoad l in em.GetBuffer<CartLoad>(cart, true)) if (Burns(l.Item) && !burnt.Contains(l.Item)) burnt.Add(l.Item);
            foreach (Item item in burnt) lost += Carts.Take(em, cart, item, int.MaxValue);
            if (c.Owner != Entity.Null && em.Exists(c.Owner) && em.HasBuffer<OutpostCargo>(c.Owner))
            {
                // A linha do posto: a carga fica no posto.
                DynamicBuffer<OutpostCargo> cargo = em.GetBuffer<OutpostCargo>(c.Owner);
                for (int i = cargo.Length - 1; i >= 0; i--)
                {
                    if (!Burns(cargo[i].Item)) continue;
                    lost += cargo[i].Count;
                    cargo.RemoveAt(i);
                }
            }
            string what = lost > 0 ? ": a madeira e a comida da carga queimaram" : "";
            Alerts.Warn(em, $"{d.Name} atacou a carroça na estrada{what}.", c.Cell);
            em.World.GetExistingSystemManaged<TravelSystem>()?.DriverRuns(c.Group, c.Cell);
        }

        /// <summary>O que o sopro queima numa carga: madeira e comida.</summary>
        static bool Burns(Item item) => item == Item.Log || ItemCatalog.IsFood(item);

        /// <summary>As carroças paradas na faixa do sopro.</summary>
        static void BreathOnCarts(EntityManager em, float3 centre, float2 along, double now)
        {
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                if (CartFires.Parked(em, c) && InStrip(centre, along, VillagerBody.Centre(c.Cell))) CartFires.Light(em, cart, now);
            }
        }

        /// <summary>O boi de uma carroça parada no território, sem teto de pedra: ele o leva (EXTRA-1).</summary>
        static bool TakeOx(EntityManager em, in DragonData d)
        {
            VoxelReader w = VoxelReader.Create(em);
            foreach (Entity cart in Carts.All(em))
            {
                Cart c = em.GetComponentData<Cart>(cart);
                bool still = c.Group == Entity.Null || !em.Exists(c.Group) || em.GetComponentData<TravelGroup>(c.Group).State == TravelState.Stopped;
                if (!still || !Carts.HasOx(em, c) || !Dragon.InTerritory(d, ((float3)c.Cell).xz) || StoneRoofed(ref w, c.Cell)) continue;
                Entity ox = c.Ox;
                Animal a = em.GetComponentData<Animal>(ox);
                Carts.FreeOx(em, ox);
                em.DestroyEntity(ox);
                HerdNames.Gone(em, a.KeeperId, a.Name, killed: true, c.Cell);
                ColonyLog.Post(em, $"{d.Name} levou o boi da carroça.", MessageKind.Danger, c.Cell);
                return true;
            }
            return false;
        }
    }
}
