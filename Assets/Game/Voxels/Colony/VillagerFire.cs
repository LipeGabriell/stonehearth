using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A obra da fogueira (EXTRA-10), de corpo inteiro: cada material é buscado na pilha e entregue
    /// junto da fogueira; com tudo ali, um construtor trabalha no lugar. O fogo segue aceso.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>A fogueira neste quadro (lida uma vez).</summary>
        VillageFire _fire;
        float3 _fireAt;
        bool _hasFire;

        void FireFrame()
        {
            _fire = VillageFires.Of(EntityManager);
            _hasFire = EntityManager.HasComponent<ColonyBanner>(_colony);
            _fireAt = _hasFire ? VillageSpots.Campfire(EntityManager) : default;
        }

        /// <summary>Quem leva cada material e quem trabalha: uma marca por função, no lugar da fogueira.</summary>
        static int3 FireMark(int3 cell, int role) => cell + new int3(0, -1000 - role, 0);

        const int FireWorker = FireRules.Materials;

        bool TryFireWork(Entity v)
        {
            if (!_fire.Building || !_hasFire || HomeOf(v) != _colony) return false;
            EntityManager em = EntityManager;
            int3 cell = VillageFires.Cell(em);
            if (Unreachable(cell)) return false;
            VillageFire f = VillageFires.Of(em); // alguém pode ter entregado neste mesmo quadro
            FireBill bill = FireRules.Bill(f.Level + 1);
            for (int i = 0; i < FireRules.Materials; i++)
            {
                int missing = VillageFires.Missing(f, i);
                if (missing <= 0) continue;
                Item item = bill.ItemAt(i);
                if (!Available(v, item, 1) || IsReserved(FireMark(cell, i), v)) continue;
                Entity part = VillageFires.Part(em);
                if (part == Entity.Null || !Reserve(FireMark(cell, i), v)) return false;
                int count = math.min(math.min(missing, CarryLimitFor(v, item)), StockOf(_colony).Get(item) + (Carried(v).Item == item ? Carried(v).Count : 0));
                Begin(v, new VillagerTask { Kind = TaskKind.BuildFire, Index = i, Item = item, Count = math.max(1, count), Entity = part, Target = cell },
                    "levando " + ItemCatalog.Name(item).ToLowerInvariant() + " à fogueira");
                return true;
            }
            if (!VillageFires.AllDelivered(f) || IsReserved(FireMark(cell, FireWorker), v)) return false;
            Entity place = VillageFires.Part(em);
            if (place == Entity.Null || !Reserve(FireMark(cell, FireWorker), v)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.BuildFire, Index = FireWorker, Entity = place, Target = cell, Step = 2 }, "indo trabalhar na fogueira");
            return true;
        }

        void DoFireWork(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            VillageFire f = VillageFires.Of(em);
            if (!f.Building || !em.Exists(task.Entity)) { Finish(v); return; }
            bool carrying = task.Index < FireWorker;
            if (carrying && VillageFires.Missing(f, task.Index) <= 0) { Finish(v); return; } // o que leva volta ao estoque
            if (task.Step <= 1)
            {
                if (!Fetch(v, ref task, task.Item, task.Count)) return;
                Next(v, ref task, 2);
                return;
            }
            if (task.Step == 2)
            {
                if (!WalkToStation(v, task.Entity, task.Target)) { Fail(v, task.Target, "sem caminho até a fogueira"); return; }
                Next(v, ref task, 3, carrying ? 2f : 0f);
                return;
            }
            int3 facing = StationFacing(v, task.Entity, task.Target);
            if (carrying)
            {
                if (!Work(v, ref task, facing)) return;
                Carrying c = Carried(v);
                if (c.Item == task.Item && c.Count > 0)
                {
                    int put = math.min(c.Count, VillageFires.Missing(f, task.Index));
                    f.Add(task.Index, put);
                    VillageFires.Set(em, f);
                    SetCarried(v, c.Item, c.Count - put);
                }
                Finish(v);
                return;
            }
            if (!VillageFires.AllDelivered(f)) { Finish(v); return; }
            Face(v, facing);
            SetStatus(v, "construindo a " + FireRules.Name(f.Level + 1).ToLowerInvariant());
            f.Done += _dt * WorkSpeed(v) / FireRules.Bill(f.Level + 1).Seconds;
            if (f.Done < 1f) { VillageFires.Set(em, f); return; }
            VillageFires.Finish(em, v);
            Finish(v);
        }

        /// <summary>O que a obra da fogueira ainda pede entra na conta dos materiais da vila (pedidos automáticos).</summary>
        void AddFireNeeds(Dictionary<(Entity Place, Item Item), int> need)
        {
            VillageFire f = VillageFires.Of(EntityManager);
            if (!f.Building) return;
            FireBill bill = FireRules.Bill(f.Level + 1);
            for (int i = 0; i < FireRules.Materials; i++)
            {
                int missing = VillageFires.Missing(f, i);
                if (missing <= 0) continue;
                need.TryGetValue((_colony, bill.ItemAt(i)), out int n);
                need[(_colony, bill.ItemAt(i))] = n + missing;
            }
        }

        /// <summary>Um lugar em roda da fogueira para sentar: fora dela, e a um passo da borda quando ela já é de pedra.</summary>
        int2 AroundFire(int2 centre)
        {
            if (_fire.Level < FireRules.Stone && !_fire.Building)
            {
                int2 near = centre + _random.NextInt2(-2, 3);
                if (math.all(near == centre)) near.x += 2; // not in the fire
                return near;
            }
            const int ring = FireRules.Half + 2;
            int along = _random.NextInt(-FireRules.Half - 1, FireRules.Half + 2);
            return centre + _random.NextInt(4) switch
            {
                0 => new int2(ring, along),
                1 => new int2(-ring, along),
                2 => new int2(along, ring),
                _ => new int2(along, -ring),
            };
        }
    }
}
