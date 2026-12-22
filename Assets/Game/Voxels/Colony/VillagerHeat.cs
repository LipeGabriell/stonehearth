using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H4-6: o calor da lava e do vulcão em cada aldeão, a cada quadro. Com os pés numa célula de
    /// lava, perde 30% da vida por segundo e sai para a célula sem lava mais perto (cercado, fica
    /// e pede socorro); no quente sem traje de salamandra, perde 1% a cada 10 s e trabalha 20%
    /// mais devagar; o traje do estoque é vestido no lugar do colete ou do casaco.
    /// </summary>
    public partial class VillagerSystem
    {
        bool _lavaFrame;
        LavaState _lava;
        VolcanoSite _volcanoSite;

        void LavaFrame()
        {
            _lavaFrame = Lava.TryState(EntityManager, out _lava);
            using var q = EntityManager.CreateEntityQuery(typeof(WorldMapData));
            _volcanoSite = q.IsEmpty ? default : q.GetSingleton<WorldMapData>().Map.Volcano;
        }

        void UpdateHeat(Entity v)
        {
            EntityManager em = EntityManager;
            // O rito corre no relógio, esteja ele onde estiver (comendo, dormindo, a caminho do altar).
            if (em.HasComponent<RiteState>(v) && Altar.Advance(em, v, _now) && em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Rite) Finish(v);
            if (!_lavaFrame || (_lava.Cells.Count == 0 && !_volcanoSite.Has)) return;
            if (em.HasComponent<Travelling>(v) || em.HasComponent<Away>(v) || em.HasComponent<Captive>(v)) return;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            int3 feet = body.Feet;
            bool inLava = _lava.Cells.ContainsKey(feet);
            bool hot = inLava || Heat.IsHot(_lava.Cells, _volcanoSite, feet);
            bool had = em.HasComponent<HeatFelt>(v);
            if (!hot && !had) return;
            HeatFelt felt = had ? em.GetComponentData<HeatFelt>(v) : default;
            felt.Hot = hot;
            felt.InLava = inLava;
            if (hot)
            {
                VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
                float hurt = 0f;
                // O Mago anda a 1 bloco de lava sem se ferir; na lava mesmo, ninguém fica.
                if (inLava) hurt += LavaRules.HurtPerSecond * _dt;
                else if (!Heat.Suited(em, v))
                    hurt += Heat.HurtPerSecond * _dt * (em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).Scales ? 0.5f : 1f);
                if (hurt > 0f && !em.HasComponent<KnockedOut>(v))
                {
                    needs.Health = math.max(0f, needs.Health - hurt);
                    em.SetComponentData(v, needs);
                    if (needs.Health <= 0.02f) Defense.KnockDown(em, v, _now);
                }
            }
            if (inLava && !em.HasComponent<KnockedOut>(v)) LeaveLava(v, ref felt);
            if (!inLava) felt.Warned = false;
            if (had) em.SetComponentData(v, felt); else em.AddComponentData(v, felt);
        }

        /// <summary>Sai da lava: um passo para a célula sem lava ao lado, ou o caminho até a mais perto;
        /// cercado, fica onde está e pede socorro (um aviso).</summary>
        void LeaveLava(Entity v, ref HeatFelt felt)
        {
            EntityManager em = EntityManager;
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            int3 feet = body.Feet;
            int3 best = default;
            float bestD = float.MaxValue;
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
            {
                if (x == 0 && z == 0) continue;
                if (!Nav.TryStandNear(ref _w, feet.xz + new int2(x, z), feet.y, Nav.MaxClimb, out int3 spot)) continue;
                float d = math.lengthsq(new float3(x, spot.y - feet.y, z));
                if (d < bestD) { bestD = d; best = spot; }
            }
            if (bestD < float.MaxValue)
            {
                DropTask(v);
                em.SetComponentData(v, new PathState());
                body.Position = VillagerBody.Centre(best);
                em.SetComponentData(v, body);
                return;
            }
            if (Nav.TryRescue(ref _w, feet, out int3 rescue) && !rescue.Equals(feet) && math.distance((float3)rescue, (float3)feet) <= 4f && StartWalk(v, rescue))
                return;
            if (felt.Warned) return;
            felt.Warned = true;
            Alerts.Warn(em, $"{em.GetComponentData<Villager>(v).Name} está cercado pela lava e pede socorro: uma ponte de pedra ou o Mago.", feet, v);
        }

        /// <summary>Quem está no quente sem traje veste o traje de salamandra do estoque.</summary>
        bool TryDressForHeat(Entity v)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<HeatFelt>(v) || !em.GetComponentData<HeatFelt>(v).Hot || em.HasComponent<Child>(v)) return false;
            if (Heat.Suited(em, v) || CoolingDown(v, TaskKind.Equip) || !Available(v, Item.SalamanderSuit, 1)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Equip, Item = Item.SalamanderSuit, Count = 1 }, "vestindo o traje de salamandra");
            return true;
        }

        /// <summary>O traje no lugar do colete ou do casaco (que volta ao estoque).</summary>
        void PutOnSuit(Entity v, ref Equipment gear)
        {
            EntityManager em = EntityManager;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            if (gear.Coat) StockpileOps.Drop(em, Item.FurCoat, 1, feet);
            else if (gear.Vest) StockpileOps.Drop(em, Item.Vest, 1, feet);
            gear.Coat = false;
            gear.Vest = false;
            gear.Suit = true;
        }
    }
}
