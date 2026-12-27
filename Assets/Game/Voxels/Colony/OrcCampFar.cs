using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números do acampamento longe da vila (EXTRA-11, 16).</summary>
    public static partial class CampRules
    {
        /// <summary>Longe e sem ninguém por perto, a conta é refeita a cada tantas horas do jogo (um acampamento por quadro).</summary>
        public const float LedgerHours = 1f;
        /// <summary>Acordado para mandar um bando que não sai, volta a dormir depois de tantas horas.</summary>
        public const float AwakeHours = 24f;
        /// <summary>Recém-adormecido, o chão dele ainda leva uns segundos para descarregar: patrulha e batedor só
        /// saem se, passado este tempo, o chão continua carregado (há alguém perto de verdade).</summary>
        public const double RestSeconds = 60.0;

        /// <summary>Longe, acordado só para mandar um bando ou recém-adormecido: ninguém mais sai.</summary>
        public static bool Resting(in OrcCamp camp, double now) => camp.Far && (camp.Awake || now - camp.AwakeAt < RestSeconds);
    }

    /// <summary>
    /// O acampamento longe da vila (EXTRA-11): enquanto ninguém está perto, é uma conta por hora
    /// (alerta, caça do dia, gente nova). Com o chão carregado por alguém, vive como o de frente, com
    /// tendas, patrulha, batedor, depósito e jaula. Para mandar um bando ele acorda: o chão dele fica
    /// carregado até o último voltar. Assim o bando, a volta para casa e o cativo são os de H1.
    /// </summary>
    public partial class RaidSystem
    {
        /// <summary>Neste quadro já se fez a conta de um acampamento longe.</summary>
        bool _ledger;

        /// <summary>Verdadeiro: vive como o de frente neste quadro. Falso: ficou em números.</summary>
        bool FarCampLife(Entity home, DefenseRules rules, double now)
        {
            EntityManager em = EntityManager;
            OrcCamp camp = em.GetComponentData<OrcCamp>(home);
            double hour = WorldTime.DayLength / 24.0;
            if (_second)
            {
                bool near = VoxelReader.Create(em).IsLoaded(camp.Center);
                if (near != camp.Near) { camp.Near = near; em.SetComponentData(home, camp); }
            }
            if (camp.Awake || camp.Near)
            {
                camp.LastAt = now;
                if (camp.Awake && _second)
                {
                    bool tired = camp.Band == BandPhase.None && now - camp.AwakeAt > CampRules.AwakeHours * hour;
                    if (tired) camp.RetryAt = math.max(camp.RetryAt, now + CampRules.NoRouteRetryHours * hour);
                    if (camp.Band != BandPhase.None || AnyOut(camp.CampId)) camp.AwakeAt = now;
                    else if (tired || !Wants(camp, now)) { camp.Awake = false; camp.AwakeAt = now; }
                }
                em.SetComponentData(home, camp);
                return true;
            }
            double since = now - camp.LastAt;
            if (_ledger || (since >= 0 && since < CampRules.LedgerHours * hour)) return false;
            _ledger = true;
            float days = (float)(math.max(0.0, since) / WorldTime.DayLength);
            camp.LastAt = now;
            float perDay = rules.Difficulty == Difficulty.Challenging ? CampRules.AlertPerDayChallenging : CampRules.AlertPerDay;
            OrcCamps.AddAlert(ref camp, perDay * days / TownStances.RaidSpacing(em));
            OrcCamps.AddSupply(ref camp, CampRules.SupplyPerHunt * days); // a caça que a patrulha traria
            Grow(ref camp, now);
            if (Wants(camp, now)) { camp.Awake = true; camp.AwakeAt = now; }
            em.SetComponentData(home, camp);
            // A gente dele volta a ser número (o cativo na jaula e as estruturas ficam).
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<AtCamp>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<Raider>(e).CampId == camp.CampId) em.DestroyEntity(e);
            return false;
        }

        /// <summary>Tem um bando a mandar agora (à vila, a um posto ou à estrada) e é a vez dele?</summary>
        bool Wants(in OrcCamp camp, double now)
        {
            EntityManager em = EntityManager;
            if (now < camp.RetryAt || !OrcCamps.MayGather(em, camp)) return false;
            if (OrcCamps.Ready(camp)) return true;
            if (camp.Alert < CampRules.RoadBandAlert || camp.Alert >= CampRules.GatherAlert) return false;
            if (camp.Alert >= CampRules.PostBandAlert && camp.Warriors >= CampRules.PostBandWarriors && PostRaids.Target(em, camp) != Entity.Null) return true;
            if (camp.Warriors < CampRules.RoadBandWarriors) return false;
            foreach (OrcRoadKnown k in Ambushes.Known(em))
                if (k.CampId == camp.CampId && CampRules.Near(camp, k.Cell.xz) <= CampRules.RoadBandReach) return true;
            return false;
        }

        /// <summary>Alguém dele está fora (bando, patrulha, batedor, estrada)? A guarnição de um posto não conta: ela fica lá.</summary>
        bool AnyOut(int campId)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<AtCamp>(), ComponentType.Exclude<OrcGarrison>(),
                ComponentType.Exclude<EventOrc>(), ComponentType.Exclude<TownRaider>());
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in all) if (r.CampId == campId && r.Health > 0f) return true;
            return false;
        }

        /// <summary>Um guerreiro novo quando há suprimento, e outro chefe dias depois de o último cair.</summary>
        static void Grow(ref OrcCamp camp, double now)
        {
            if (now >= camp.GrowAt)
            {
                camp.GrowAt = now + CampRules.GrowEveryDays * WorldTime.DayLength;
                if (camp.Supply >= CampRules.GrowSupply && camp.Warriors < CampRules.MostWarriors)
                {
                    camp.Warriors++;
                    OrcCamps.AddSupply(ref camp, -CampRules.WarriorCost);
                }
            }
            if (camp.ChiefAlive || camp.ChiefBackAt <= 0 || now < camp.ChiefBackAt || camp.Warriors <= 0) return;
            camp.Warriors--;
            camp.ChiefAlive = true;
            camp.ChiefBackAt = 0;
        }

        /// <summary>O acampamento que chegou como número, no chão: o totem no lugar livre mais perto e as estruturas,
        /// uma vez. Falso: não há onde pô-lo agora.</summary>
        bool Ground(Entity home, ref OrcCamp camp, int3 banner, ref VoxelReader world)
        {
            if (OrcCamps.Structure(EntityManager, CampStructureKind.Totem, out _, camp.CampId)) return true;
            if (!Nav.TryStandNear(ref world, camp.Center.xz, camp.Center.y, CampRules.CenterSearch, out int3 centre)) return false;
            camp.Center = centre;
            EntityManager.SetComponentData(home, camp);
            Lay(camp, banner, ref world);
            return true;
        }
    }
}
