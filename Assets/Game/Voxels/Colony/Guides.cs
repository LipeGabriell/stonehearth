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
            new Entry { Title = "Escolha um fazendeiro", Text = "Na ficha de um morador, escolha o ofício de fazendeiro." },
            new Entry { Title = "Junte madeira", Text = "Marque árvores para cortar. As toras servem para erguer a primeira casa." },
            new Entry { Title = "Prepare a primeira safra", Text = "Marque um campo na terra. Perto da água, ele resiste melhor à seca." },
            new Entry { Title = "Termine o primeiro abrigo", Text = "Comece com um cômodo de 5 × 5. Confirme a planta e abasteça a obra com toras até o telhado ficar pronto." },
            new Entry { Title = "Mapeie a fronteira", Text = "Dê uma bússola a um caçador praticante para torná-lo cartógrafo. Envie-o pelo mapa e aguarde a volta." },
        };

        public static readonly Entry[] All =
        {
            new Entry { Title = "Debaixo da terra", Text = "Em Colher › Escavar, marque uma área. Qualquer morador autorizado a minerar pode abrir caminho; [ e ] mudam a camada visível." },
            new Entry { Title = "Força das águas", Text = "Um carpinteiro praticante já monta uma roda d'água: sob água que cai, ela gira eixos que movem moinho e serraria." },
            new Entry { Title = "O ferreiro", Text = "O ferreiro usa minério e toras na fornalha de fundição. Para forjar ferramentas, coloque uma bigorna perto da forja." },
            new Entry { Title = "Viajantes", Text = "Viajantes visitam vilas bonitas. Eles compram o que estiver na barraca de venda e passam a noite se houver uma cama marcada \"para viajantes\"." },
            new Entry { Title = "Onde gastar o ouro", Text = "Com moedas sobrando, você pode dar uma festa da colheita, chamar um mestre para ensinar um ofício em dobro ou encomendar itens raros a uma cidade amiga." },
            new Entry { Title = "Treinar", Text = "Quem está sem trabalho pratica o ofício num boneco de treino ou numa bancada de aprendiz, até quase ficar experiente." },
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
                case 0: return SomeVillager(em, v => v.Profession == Profession.Farmer);
                case 1:
                {
                    Entity colony = Colony.Ensure(em);
                    if (em.HasBuffer<HarvestOrder>(colony))
                        foreach (var order in em.GetBuffer<HarvestOrder>(colony)) if (order.Kind == HarvestKind.Tree) return true;
                    return Colony.Stock(em).Get(Item.Log) > 10;
                }
                case 2: return Any<Field>(em);
                case 3: return Milestones.Met(em, 1);
                case 4:
                    var home = Colony.Ensure(em);
                    return em.HasBuffer<KnownRegion>(home) && em.GetBuffer<KnownRegion>(home, true).Length > 0;
                default: return false;
            }
        }

        /// <summary>Has the village got to a guide?</summary>
        public static bool Ready(EntityManager em, int guide)
        {
            switch (guide)
            {
                case 0: return Any<ConstructionSite>(em);
                case 1: return SomeVillager(em, v => v.Profession == Profession.Carpenter && Professions.Level(v.Experience) >= 1);
                case 2: return SomeVillager(em, v => v.Profession == Profession.Smith && Professions.Level(v.Experience) >= 1);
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
                    ColonyLog.Post(em, "Tutorial concluído.", MessageKind.Goal);
            }
            for (int g = 0; g < All.Length; g++)
            {
                if ((s.Shown & (1 << g)) != 0 || !Ready(em, g)) continue;
                s.Shown |= 1 << g;
                ColonyLog.Post(em, $"Guia novo: {All[g].Title}", MessageKind.Goal);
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
            // A primeira vez já no começo; depois, cada sistema no seu quadro, para não caírem todos juntos.
            if (_frames++ != 0 && (_frames + 30) % 90 != 0) return;
            Guides.Update(EntityManager);
        }
    }
}
