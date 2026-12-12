using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>Where the tutorial is and which guides have shown (one bit each). Once shown, a
    /// guide never comes back by itself; it stays in the list to read again.</summary>
    public struct GuideState : IComponentData
    {
        public int Shown;
        /// <summary>Tutorial steps done, one bit each.</summary>
        public int StepsDone;
        public bool TutorialDismissed;
    }

    /// <summary>
    /// The opening tutorial (until the village makes food, stone and wood) and the guides that
    /// show up when the village gets to them (an experienced carpenter: power; a miner: the
    /// underground…).
    /// </summary>
    public static class Guides
    {
        public struct Entry
        {
            public string Title, Text;
        }

        public static readonly Entry[] Steps =
        {
            new Entry { Title = "Dê um ofício", Text = "Abra a ficha de um morador (clique nele) e escolha um ofício: o machado faz um lenhador, a enxada um fazendeiro." },
            new Entry { Title = "Marque árvores", Text = "Em Colher › Cortar árvores, arraste sobre árvores: o lenhador as derruba e traz as toras." },
            new Entry { Title = "Plante um campo", Text = "Em Zonas › Campo de trigo, arraste num chão de terra: o fazendeiro planta e colhe." },
            new Entry { Title = "Planeje uma casa", Text = "Em Construir, escolha uma casa e clique no chão: os moradores trazem o material e levantam as paredes." },
        };

        public static readonly Entry[] All =
        {
            new Entry { Title = "Debaixo da terra", Text = "Um minerador abre caminho com Escavar. [ e ] cortam a vista em camadas; cavernas só aparecem quando alguém passa por lá." },
            new Entry { Title = "Força das águas", Text = "Um carpinteiro experiente já monta uma roda d'água: sob água que cai, ela gira eixos que movem moinho e serraria." },
            new Entry { Title = "O ferreiro", Text = "Um minerador experiente pode virar ferreiro (martelo): na forja, minério e carvão viram barras; na bigorna, ferramentas de ferro." },
            new Entry { Title = "Viajantes", Text = "Uma vila bonita atrai viajantes. Uma barraca de venda vende o que estiver nela; uma cama marcada \"para viajantes\" os faz pernoitar." },
            new Entry { Title = "Onde gastar o ouro", Text = "Com moedas sobrando: uma festa da colheita anima todos, um mestre ensina um ofício em dobro, uma cidade amiga aceita encomendas raras." },
            new Entry { Title = "Treinar", Text = "Um boneco de treino ou uma bancada de aprendiz deixam quem está à toa praticar o ofício, até ficar experiente." },
        };

        static bool Any<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(typeof(T));
            return !q.IsEmpty;
        }

        static bool SomeVillager(EntityManager em, System.Func<Villager, bool> test)
        {
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToComponentDataArray<Villager>(Allocator.Temp);
            foreach (Villager v in all) if (!v.IsTrader && test(v)) return true;
            return false;
        }

        static int People(EntityManager em)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToComponentDataArray<Villager>(Allocator.Temp);
            foreach (Villager v in all) if (!v.IsTrader) n++;
            return n;
        }

        /// <summary>Is a tutorial step done?</summary>
        public static bool StepDone(EntityManager em, int step)
        {
            switch (step)
            {
                case 0: return SomeVillager(em, v => v.Profession != Profession.Worker);
                case 1:
                {
                    Entity colony = Colony.Ensure(em);
                    if (em.HasBuffer<HarvestOrder>(colony) && em.GetBuffer<HarvestOrder>(colony).Length > 0) return true;
                    return Colony.Stock(em).Get(Item.Log) > 10;
                }
                case 2: return Any<Field>(em);
                default:
                {
                    using var q = em.CreateEntityQuery(typeof(ConstructionSite));
                    using var sites = q.ToComponentDataArray<ConstructionSite>(Allocator.Temp);
                    foreach (ConstructionSite s in sites) if (!s.Mining) return true;
                    return false;
                }
            }
        }

        /// <summary>Has the village got to a guide?</summary>
        public static bool Ready(EntityManager em, int guide)
        {
            switch (guide)
            {
                case 0: return SomeVillager(em, v => v.Profession == Profession.Miner);
                case 1: return SomeVillager(em, v => v.Profession == Profession.Carpenter && Professions.Level(v.Experience) >= 1);
                case 2: return SomeVillager(em, v => v.Profession == Profession.Miner && Professions.Level(v.Experience) >= 1);
                case 3: return Travellers.Beauty(em) >= 5f;
                case 4: return em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins >= 250;
                default: return People(em) >= 6;
            }
        }

        public static GuideState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<GuideState>(colony) ? em.GetComponentData<GuideState>(colony) : default;
        }

        public static void Set(EntityManager em, GuideState state)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<GuideState>(colony)) em.SetComponentData(colony, state);
            else em.AddComponentData(colony, state);
        }

        /// <summary>The next tutorial step not yet done (-1 when the tutorial is over or dismissed).</summary>
        public static int CurrentStep(in GuideState s)
        {
            if (s.TutorialDismissed) return -1;
            for (int i = 0; i < Steps.Length; i++) if ((s.StepsDone & (1 << i)) == 0) return i;
            return -1;
        }

        /// <summary>Tick off the steps done and show each guide the village has got to, once.</summary>
        public static void Update(EntityManager em)
        {
            GuideState s = Of(em);
            for (int i = 0; i < Steps.Length; i++)
            {
                if ((s.StepsDone & (1 << i)) != 0 || !StepDone(em, i)) continue;
                s.StepsDone |= 1 << i;
                if (!s.TutorialDismissed && CurrentStep(s) < 0)
                    ColonyLog.Post(em, "Tutorial concluído: a vila já se vira. Os guias aparecem quando chegar a hora.", MessageKind.Goal);
            }
            for (int g = 0; g < All.Length; g++)
            {
                if ((s.Shown & (1 << g)) != 0 || !Ready(em, g)) continue;
                s.Shown |= 1 << g;
                ColonyLog.Post(em, $"Guia novo: {All[g].Title} (leia em Cidade › Metas).", MessageKind.Goal);
            }
            Set(em, s);
        }
    }

    /// <summary>Looks at the tutorial and the guides every few seconds.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(MilestoneSystem))]
    public partial class GuideSystem : SystemBase
    {
        int _frames;

        protected override void OnCreate() => RequireForUpdate<ColonyBanner>();

        protected override void OnUpdate()
        {
            if (_frames++ % 90 != 0) return;
            Guides.Update(EntityManager);
        }
    }
}
