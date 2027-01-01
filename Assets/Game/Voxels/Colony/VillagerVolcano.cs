using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>H4-6: a ordem de tirar uma peça do tesouro do dragão.</summary>
    public struct StealOrder : IComponentData { }

    /// <summary>H4-6: a ordem de amarrar um animal de rebanho no poste de oferenda.</summary>
    public struct TieOrder : IComponentData
    {
        public Entity Post;
        /// <summary>O animal que ele já puxa pela corda (Null: ainda vai buscar). A ordem fica até amarrar,
        /// e sobrevive a uma parada para comer, a uma queda e ao save.</summary>
        public Entity Animal;
    }

    /// <summary>H4-6: a ordem do rito (o aldeão escolhido, o altar).</summary>
    public struct RiteOrder : IComponentData { public Entity Altar; }

    /// <summary>H4-6: o rito em curso: desde quando, e onde fica o altar (o save acha a peça pela posição).</summary>
    public struct RiteState : IComponentData
    {
        public double Since;
        public int3 Altar;
        public bool Suited;
    }

    /// <summary>H4-6: um poder do Mago com alvo (a ordem do jogador).</summary>
    public struct MageOrder : IComponentData
    {
        public MagePower Power;
        public int3 Target;
        public Entity TargetEntity;
    }

    /// <summary>Os poderes do Mago, cada um uma ordem. A Bola é a lança de antes (EXTRA-13).</summary>
    public enum MagePower : byte { Ball, Wall, Cool, Call, Calm, Lance, Step, Aegis, Heart, Phoenix }

    /// <summary>
    /// H4-6, as ordens físicas do vulcão: entrar no ninho e tirar uma peça do tesouro; levar um
    /// animal ao poste de oferenda; ficar 3 dias junto ao altar (o rito); um poder do Mago (andar
    /// até o alcance e lançar).
    /// </summary>
    public partial class VillagerSystem
    {
        Unity.Mathematics.Random _volcanoRandom = new Unity.Mathematics.Random(0x51A7u);

        bool TryVolcanoOrder(Entity v)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<RiteState>(v) && em.GetComponentData<VillagerTask>(v).Kind != TaskKind.Rite)
            {
                RiteState r = em.GetComponentData<RiteState>(v);
                Begin(v, new VillagerTask { Kind = TaskKind.Rite, Target = r.Altar, Step = 2 }, "no rito, junto ao altar ígneo");
                return true;
            }
            if (em.HasComponent<StealOrder>(v))
            {
                em.RemoveComponent<StealOrder>(v);
                DragonData d = Dragon.State(em);
                if (!d.Set || Dragon.Treasure(em).Pieces == 0) return false;
                Begin(v, new VillagerTask { Kind = TaskKind.StealTreasure, Target = d.Nest }, "entrando no ninho do dragão");
                return true;
            }
            if (em.HasComponent<TieOrder>(v))
            {
                Entity post = em.GetComponentData<TieOrder>(v).Post;
                if (!Dragon.CanTie(em, post, out string no)) { EndTie(v, no); return false; }
                Begin(v, new VillagerTask { Kind = TaskKind.TieOffering, Entity = post, Target = em.GetComponentData<MechanicalPart>(post).Anchor }, "buscando um animal no cercado");
                return true;
            }
            if (em.HasComponent<RiteOrder>(v))
            {
                Entity altar = em.GetComponentData<RiteOrder>(v).Altar;
                // Antes de ir, veste o traje de salamandra que houver no estoque (sem ele o rito falha).
                if (!Heat.Suited(em, v) && Available(v, Item.SalamanderSuit, 1))
                {
                    if (CoolingDown(v, TaskKind.Equip)) return false;
                    Begin(v, new VillagerTask { Kind = TaskKind.Equip, Item = Item.SalamanderSuit, Count = 1 }, "vestindo o traje de salamandra");
                    return true;
                }
                em.RemoveComponent<RiteOrder>(v);
                if (!em.Exists(altar)) return false;
                Begin(v, new VillagerTask { Kind = TaskKind.Rite, Entity = altar, Target = em.GetComponentData<MechanicalPart>(altar).Anchor }, "indo ao altar ígneo");
                return true;
            }
            if (em.HasComponent<MageOrder>(v) && FireMage.Is(em, v))
            {
                MageOrder o = em.GetComponentData<MageOrder>(v);
                Begin(v, new VillagerTask { Kind = TaskKind.MagePower, Index = (int)o.Power, Target = o.Target, Entity = o.TargetEntity }, "o Mago vai lançar " + Spells.Def(Spells.Of(o.Power)).Name.ToLowerInvariant());
                em.RemoveComponent<MageOrder>(v);
                return true;
            }
            return MageIdle(v); // VillagerMagic.cs: no automático, o que ele faz em paz
        }

        /// <summary>A ordem de roubar: anda até o tesouro, tira uma peça (que pode acordá-lo) e a leva ao estoque.</summary>
        void DoSteal(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Nav.TryStandNear(ref _w, task.Target.xz + new int2(2, 0), task.Target.y, 4, out int3 spot) || !StartWalk(v, spot))
                { Fail(v, task.Target, "sem caminho até o tesouro"); return; }
                Next(v, ref task, 2, 4f);
                SetStatus(v, "tirando uma peça do tesouro");
                return;
            }
            if (!Work(v, ref task, task.Target)) return;
            if (!Dragon.Steal(em, out Item item, out bool woke, ref _volcanoRandom)) { Finish(v); return; }
            SetCarried(v, item, 1);
            if (woke) ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} acordou o dragão!", MessageKind.Danger, task.Target, v);
            Begin(v, new VillagerTask { Kind = TaskKind.Haul, Step = 2 }, "guardando " + ItemCatalog.Name(item).ToLowerInvariant());
        }

        /// <summary>A ordem da oferenda acabou sem amarrar: o animal volta sozinho ao cercado (Pens.Wander).</summary>
        void EndTie(Entity v, string why)
        {
            if (EntityManager.HasComponent<TieOrder>(v)) EntityManager.RemoveComponent<TieOrder>(v);
            ColonyLog.Post(EntityManager, "Oferenda não amarrada: " + why + ".", MessageKind.Work, null, v);
        }

        /// <summary>Vai ao cercado, põe a corda no animal mais perto do poste, anda com ele ao lado até lá e o
        /// amarra. Interrompido, retoma de onde parou (a ordem guarda o animal).</summary>
        void DoTieOffering(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<TieOrder>(v)) { Finish(v); return; }
            TieOrder order = em.GetComponentData<TieOrder>(v);
            if (!Dragon.CanTie(em, order.Post, out string no)) { EndTie(v, no); Finish(v); return; }
            bool led = em.Exists(order.Animal) && em.GetComponentData<Animal>(order.Animal).Offered && em.GetComponentData<Animal>(order.Animal).Yoke == v;
            if (!led && task.Step >= 3) { Next(v, ref task, 0); return; }
            if (task.Step <= 1)
            {
                if (led) { Next(v, ref task, 3); return; }
                Entity animal = Dragon.NearestOffering(em, order.Post);
                if (animal == Entity.Null) { EndTie(v, "não há animal de rebanho"); Finish(v); return; }
                Pen p = em.GetComponentData<Pen>(em.GetComponentData<Animal>(animal).Pen);
                if (!Nav.TryStandNear(ref _w, p.Min.xz - 1, p.Min.y, 3, out int3 spot) || !StartWalk(v, spot))
                { EndTie(v, "sem caminho até o cercado"); Fail(v, p.Min, "sem caminho até o cercado"); return; }
                order.Animal = animal;
                em.SetComponentData(v, order);
                Next(v, ref task, 2, 2f);
                SetStatus(v, "buscando um animal no cercado");
                return;
            }
            if (task.Step == 2)
            {
                if (!Work(v, ref task, em.Exists(order.Animal) ? (int3)math.floor(em.GetComponentData<Animal>(order.Animal).Position) : task.Target)) return;
                if (!em.Exists(order.Animal) || em.GetComponentData<Animal>(order.Animal).Yoke != Entity.Null) { Next(v, ref task, 0); return; }
                Animal a = em.GetComponentData<Animal>(order.Animal);
                a.Yoke = v;
                a.Offered = true;
                em.SetComponentData(order.Animal, a);
                Next(v, ref task, 3);
                return;
            }
            if (task.Step == 3)
            {
                if (!WalkToStation(v, order.Post, task.Target)) { EndTie(v, "sem caminho até o poste"); Fail(v, task.Target, "sem caminho até o poste"); return; }
                Next(v, ref task, 4, 4f);
                SetStatus(v, "levando um animal ao poste de oferenda");
                return;
            }
            // No poste: espera o animal chegar e o amarra.
            if (math.distance(em.GetComponentData<Animal>(order.Animal).Position, em.GetComponentData<VillagerBody>(v).Position) > 2.5f) return;
            SetStatus(v, "amarrando o animal no poste");
            if (!Work(v, ref task, task.Target)) return;
            if (Dragon.TieOffering(em, order.Post, order.Animal, out string why)) em.RemoveComponent<TieOrder>(v);
            else EndTie(v, why);
            Finish(v);
        }

        /// <summary>
        /// O rito: o escolhido deixa o ofício, leva 6 de comida e fica 3 dias junto ao altar. Sem o
        /// traje de salamandra, falha no primeiro dia e sai com 20% de vida; com ele, vira Mago de Fogo.
        /// </summary>
        void DoRite(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            if (task.Step <= 1)
            {
                if (!Altar.CanStartRite(em, task.Entity, out string why)) { Fail(v, task.Target, why); return; }
                if (!Fetch(v, ref task, BestFood(v), MageRules.RiteFood)) return;
                Next(v, ref task, 2);
                return;
            }
            if (!em.HasComponent<RiteState>(v))
            {
                if (!Nav.TryStandNear(ref _w, task.Target.xz + new int2(1, -1), task.Target.y, 4, out int3 spot) || !StartWalk(v, spot))
                { Fail(v, task.Target, "sem caminho até o altar"); return; }
                Altar.BeginRite(em, v, task.Target, _now);
                return;
            }
            SetStatus(v, "no rito, junto ao altar ígneo");
            if (Altar.Advance(em, v, _now)) Finish(v);
        }

        Item BestFood(Entity v)
        {
            foreach (Item food in ItemCatalog.Foods)
                if (Available(v, food, MageRules.RiteFood)) return food;
            return Item.Bread;
        }

        /// <summary>Um poder: anda até ter o alvo ao alcance, prepara e lança (a Brasa sai no fim do preparo).</summary>
        void DoMagePower(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            MagePower power = (MagePower)task.Index;
            Spell spell = Spells.Of(power);
            string name = Spells.Def(spell).Name;
            float reach = Spells.Def(spell).Reach;
            if (task.Step == 0)
            {
                Entity forge = power == MagePower.Heart ? FireSpells.ForgeAt(em, task.Target) : Entity.Null;
                if (forge != Entity.Null)
                {
                    // A forja é sólida: ele vai à frente dela, como quem trabalha ali.
                    if (math.distance(em.GetComponentData<VillagerBody>(v).Position, (float3)task.Target) > reach && !WalkToStation(v, forge, task.Target))
                    { Fail(v, task.Target, "sem caminho até a forja"); return; }
                }
                else if (power != MagePower.Calm && power != MagePower.Step && power != MagePower.Phoenix && math.distance(em.GetComponentData<VillagerBody>(v).Position, (float3)task.Target) > reach
                    && (!Nav.TryStandNear(ref _w, task.Target.xz, task.Target.y, 6, out int3 spot) || !StartWalk(v, spot)))
                { Fail(v, task.Target, "sem caminho até o alvo"); return; }
                Next(v, ref task, 1);
                return;
            }
            if (task.Step == 1)
            {
                string why = Spells.Cannot(em, v, spell, _now) ?? FireMages.NoTarget(em, v, power, task.Target, task.Entity);
                if (why != null) { ColonyLog.Post(em, $"{name}: {why}.", MessageKind.Work, task.Target, v); Finish(v); return; }
                if (Spells.Left(em, v, spell, _now) > 0) return; // falta pouco: espera ali
                StartCast(v, spell, task);
                Next(v, ref task, 2);
                SetStatus(v, "o Mago lança " + name.ToLowerInvariant());
                return;
            }
            if (power != MagePower.Calm) Face(v, task.Target);
            else Face(v, (int3)math.floor(Dragon.State(em).Position));
            if (!KeepCasting(v)) return;
            if (!FireMages.Cast(em, v, power, task.Target, task.Entity, _now, out string failed))
                ColonyLog.Post(em, $"{name}: {failed}.", MessageKind.Work, task.Target, v);
            Finish(v);
        }
    }
}
