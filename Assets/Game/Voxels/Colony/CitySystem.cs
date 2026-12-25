using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H3-1: o dia de cada cidade, uma vez por segundo de jogo: o prefeito que falta (outro assume
    /// em 1 dia), o imposto e os dias de humor baixo e de pouca gente (na virada do dia), quem volta
    /// para a capital, a cidade que volta a ser posto, quem chega para morar, e os lotes. O despacho
    /// é das mãos do prefeito (VillagerCity), não daqui.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(OutpostSystem))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class CitySystem : SystemBase
    {
        double _next = double.MinValue;
        public const double Step = 1.0;
        EntityQuery _cities, _lots;

        protected override void OnCreate()
        {
            _cities = GetEntityQuery(ComponentType.ReadOnly<City>());
            _lots = GetEntityQuery(ComponentType.ReadOnly<CityLot>());
            RequireForUpdate<ColonyBanner>();
        }

        protected override void OnUpdate()
        {
            if (_cities.IsEmpty && _lots.IsEmpty) return;
            EntityManager em = EntityManager;
            Entity colony = SystemAPI.GetSingletonEntity<ColonyBanner>();
            if (em.HasComponent<ColonyDefeat>(colony)) return;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (now < _next && now >= _next - Step * 2) return;
            _next = now + Step;
            foreach (Entity post in Cities.All(em))
                if (em.Exists(post) && em.HasComponent<City>(post)) Life(post, now);
            Cities.SyncTags(em);
            Cities.CleanLots(em, now);
        }

        void Life(Entity post, double now)
        {
            EntityManager em = EntityManager;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase is OutpostPhase.Ruin or OutpostPhase.Lost) { Cities.Revoke(em, post, tell: false); return; }
            if (p.Phase != OutpostPhase.Founded) return; // tomada: nada anda até a retomada
            Mayor(post, now);
            int day = (int)math.floor(now / WorldTime.DayLength);
            for (int n = 0; n < 5 && em.Exists(post) && em.HasComponent<City>(post) && Cities.Get(em, post).DayCounted < day; n++)
                DayEnd(post, now);
            if (em.Exists(post) && em.HasComponent<City>(post)) Immigration(post, now);
        }

        /// <summary>Prefeito morto, levado ou que saiu: o jogador tem 1 dia para nomear outro; depois
        /// assume o adulto de maior Mente, com aviso.</summary>
        void Mayor(Entity post, double now)
        {
            EntityManager em = EntityManager;
            City c = Cities.Get(em, post);
            if (Cities.Mayor(em, post) != Entity.Null) { if (c.MayorLostAt > 0) { c.MayorLostAt = 0; em.SetComponentData(post, c); } return; }
            if (c.MayorLostAt <= 0)
            {
                c.MayorLostAt = now;
                em.SetComponentData(post, c);
                Outposts.Pause(em, $"{Outposts.Name(em, post)} ficou sem prefeito: nomeie outro em até 1 dia.", em.GetComponentData<Outpost>(post).Site);
                return;
            }
            if (now - c.MayorLostAt < CityRules.MayorPatience) return;
            Entity best = Entity.Null;
            int mind = -1, id = int.MaxValue;
            foreach (Entity v in Cities.Adults(em, post))
            {
                if (Cities.MayorBlocked(em, post, v) != null) continue;
                Villager who = em.GetComponentData<Villager>(v);
                if (who.Stats.Mind > mind || (who.Stats.Mind == mind && who.Id < id)) { best = v; mind = who.Stats.Mind; id = who.Id; }
            }
            if (best == Entity.Null) return;
            Cities.SetMayor(em, post, best, out _);
            Outposts.Pause(em, $"Ninguém foi nomeado: {em.GetComponentData<Villager>(best).Name} assumiu como prefeito de {Outposts.Name(em, post)}.",
                em.GetComponentData<Outpost>(post).Site);
        }

        /// <summary>A virada do dia: o imposto; humor baixo por 3 dias manda um por dia para a capital;
        /// menos de 3 moradores por 3 dias, volta a ser posto.</summary>
        void DayEnd(Entity post, double now)
        {
            EntityManager em = EntityManager;
            City c = Cities.Get(em, post);
            c.DayCounted++;
            em.SetComponentData(post, c);
            Cities.Tax(em, post, now);
            List<Entity> residents = Outposts.Residents(em, post);
            float mood = Cities.Mood(em, residents);
            c = Cities.Get(em, post);
            c.LowMoodDays = (byte)(residents.Count > 0 && mood < CityRules.UnhappyMood ? math.min(250, c.LowMoodDays + 1) : 0);
            c.FewDays = (byte)(residents.Count < CityRules.FewResidents ? math.min(250, c.FewDays + 1) : 0);
            if (c.LowMoodDays == 0) c.WarnedUnhappy = false;
            em.SetComponentData(post, c);
            if (c.LowMoodDays >= CityRules.UnhappyDays) Leave(post, residents);
            c = Cities.Get(em, post);
            if (c.FewDays >= CityRules.FewDays) Cities.Revoke(em, post);
        }

        /// <summary>A cidade infeliz: o morador de pior humor viaja para a capital e passa a morar lá.</summary>
        void Leave(Entity post, List<Entity> residents)
        {
            EntityManager em = EntityManager;
            Entity worst = Entity.Null;
            float low = float.MaxValue;
            foreach (Entity v in residents)
            {
                if (em.HasComponent<OnJourney>(v) || em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v)) continue;
                float m = em.GetComponentData<VillagerNeeds>(v).Mood;
                if (m < low) { low = m; worst = v; }
            }
            if (worst == Entity.Null || !Outposts.GoHome(em, post, worst, out _)) return;
            City c = Cities.Get(em, post);
            string text = $"{em.GetComponentData<Villager>(worst).Name} está infeliz em {Outposts.Name(em, post)} e voltou para a capital.";
            if (!c.WarnedUnhappy)
            {
                c.WarnedUnhappy = true;
                em.SetComponentData(post, c);
                Outposts.Pause(em, text, em.GetComponentData<Outpost>(post).Site);
            }
            else ColonyLog.Post(em, text, MessageKind.Danger, em.GetComponentData<Outpost>(post).Site, worst);
        }

        /// <summary>
        /// Imigrantes pela regra da vila, com o humor médio da cidade: a cada 1,5 dia, com humor e
        /// comida, até o teto da cidade (CityRules.MostResidents); não com humor baixo. Quem chega já mora na cidade e entra
        /// andando pela borda da área.
        /// </summary>
        void Immigration(Entity post, double now)
        {
            EntityManager em = EntityManager;
            City c = Cities.Get(em, post);
            if (now < c.NextImmigrant) return;
            c.NextImmigrant = now + CityRules.ImmigrantEvery;
            em.SetComponentData(post, c);
            if (c.LowMoodDays >= CityRules.UnhappyDays || Banners.Lost(em)) return;
            if (Outposts.Headcount(em, post) >= CityRules.MostResidents) return;
            List<Entity> residents = Outposts.Residents(em, post);
            if (residents.Count == 0) return;
            float needed = c.MayorId != 0 && c.MayorLostAt <= 0 ? Mayors.ImmigrationMoodWithMayor : Mayors.ImmigrationMood;
            if (Cities.Mood(em, residents) < needed) return;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (Settlements.Stock(em, p.Place).Food < residents.Count * CityRules.FoodPerNewcomer) return;
            // Sorteio derivado do lugar e do dia: não mexe na sequência dos outros sistemas.
            uint seed = math.max(1u, math.hash(new int4(p.Site, (int)math.floor(now / WorldTime.DayLength))));
            var roll = new Random(seed);
            float2 side = roll.NextFloat2Direction();
            VoxelReader reader = VoxelReader.Create(em);
            int2 edge = p.Site.xz + (int2)math.round(side * 14f);
            if (!Nav.TryStandNear(ref reader, edge, p.Site.y, 8, out int3 feet) && !Nav.TryStandNear(ref reader, p.Site.xz + new int2(2, 2), p.Site.y, 6, out feet)) return;
            string name = ColonySetup.RandomName(ref roll);
            Entity v = ColonySetup.SpawnVillager(em, name, feet, Profession.Worker, roll.NextUInt(1, uint.MaxValue));
            Villager who = em.GetComponentData<Villager>(v);
            who.Trait = (Trait)roll.NextInt(1, Traits.Count);
            em.SetComponentData(v, who);
            Settlements.SetHome(em, v, p.Place);
            Lives.GiveSurname(em, v);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} chegou para morar em {Outposts.Name(em, post)}.", MessageKind.Villager, feet, v);
        }
    }
}
