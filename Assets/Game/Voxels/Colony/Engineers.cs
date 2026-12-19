using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// H2-6: a montagem de uma máquina de cerco pelo Engenheiro, guardada na peça: quanto já foi
    /// montado (de 0 a 1, para outro Engenheiro continuar de onde parou), o nível de quem a montou
    /// (a "mão do mestre"), a ordem de desmontar e a lente de cristal (H4-1).
    /// </summary>
    public struct EngineBuild : IComponentData
    {
        public float Progress;
        public byte MasterLevel;
        public bool Dismantling;
        public float DismantleProgress;
        /// <summary>H4-1: a lente montada na balista; LensOrdered: o jogador mandou montar.</summary>
        public bool Lens, LensOrdered;
        public float LensProgress;
    }

    /// <summary>Os números do Engenheiro (H2-6).</summary>
    public static class EngineerRules
    {
        /// <summary>Montagem no lugar: balista 40 s, catapulta 60 s.</summary>
        public const float BallistaSeconds = 40f, CatapultSeconds = 60f;
        /// <summary>Cada nível tira 10% do tempo de montar, até 30%.</summary>
        public const float SpeedPerLevel = 0.1f;
        /// <summary>Cada nível de quem montou dá +5% de alcance, até +15%.</summary>
        public const float ReachPerLevel = 0.05f;
        public const int MostLevels = 3;
        /// <summary>
        /// LEITURA ASSUMIDA: o jogo tem três faixas (iniciante, experiente, especialista); a
        /// especificação conta até o nível 3. O terceiro nível é o "mestre", com esta experiência.
        /// </summary>
        public const int MasterAt = 1200;
        /// <summary>Desmontar leva metade do tempo de montar.</summary>
        public const float DismantleShare = 0.5f;
        /// <summary>LEITURA ASSUMIDA: montar a lente na balista leva 10 s.</summary>
        public const float LensSeconds = 10f;
        /// <summary>Experiência por montagem, conserto e desmontagem.</summary>
        public const int AssembleExperience = 20, MendExperience = 8, DismantleExperience = 10, LensExperience = 5;

        public const string NeedsEngineer = "precisa de um Engenheiro";

        /// <summary>O nível de 0 a 3: experiente, especialista e mestre.</summary>
        public static int Rank(int experience) =>
            math.min(MostLevels, Professions.Level(experience) + (experience >= MasterAt ? 1 : 0));

        public static float BaseSeconds(PartKind kind) => kind == PartKind.Catapult ? CatapultSeconds : BallistaSeconds;

        public static float Seconds(PartKind kind, int level) =>
            BaseSeconds(kind) * (1f - SpeedPerLevel * math.clamp(level, 0, MostLevels));

        public static float ReachFactor(int masterLevel) => 1f + ReachPerLevel * math.clamp(masterLevel, 0, MostLevels);
    }

    public static class Engineers
    {
        public static EngineBuild Of(EntityManager em, Entity part) =>
            em.HasComponent<EngineBuild>(part) ? em.GetComponentData<EngineBuild>(part) : default;

        public static void Set(EntityManager em, Entity part, EngineBuild b)
        {
            if (em.HasComponent<EngineBuild>(part)) em.SetComponentData(part, b);
            else em.AddComponentData(part, b);
        }

        /// <summary>Alcance da máquina: o do tipo, com a mão do mestre e a lente.</summary>
        public static float Reach(EntityManager em, Entity engine)
        {
            MechanicalPart part = em.GetComponentData<MechanicalPart>(engine);
            EngineBuild b = Of(em, engine);
            float reach = Combat.EngineReach(part.Kind) * EngineerRules.ReachFactor(b.MasterLevel);
            if (b.Lens && part.Kind == PartKind.Ballista) reach *= DeepKnowledge.LensReach;
            return reach;
        }

        /// <summary>Há algum Engenheiro na vila (nem de passagem, nem levado)?</summary>
        public static bool Any(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.Profession == Profession.Engineer && !who.IsTrader && !who.Retired && !em.HasComponent<Captive>(v)) return true;
            }
            return false;
        }

        /// <summary>O que falta para a máquina andar (null: nada): o material, ou o Engenheiro.</summary>
        public static string Waiting(EntityManager em, Entity engine)
        {
            if (!em.HasComponent<MechanicalPart>(engine) || !SiegeEngines.Is(em.GetComponentData<MechanicalPart>(engine).Kind)) return null;
            if (!em.HasComponent<ObjectBuild>(engine)) return null;
            ObjectBuild b = em.GetComponentData<ObjectBuild>(engine);
            if (b.Built) return Of(em, engine).Dismantling && !Any(em) ? EngineerRules.NeedsEngineer : null;
            if (b.Have1 < b.Need1 || b.Have2 < b.Need2) return null; // falta material: os carregadores trazem
            return Any(em) ? null : EngineerRules.NeedsEngineer;
        }

        /// <summary>Desmontar (ou desistir de desmontar): o Engenheiro vai lá e o material volta inteiro.</summary>
        public static bool OrderDismantle(EntityManager em, Entity engine, bool on, out string why)
        {
            why = null;
            if (!em.Exists(engine) || !em.HasComponent<MechanicalPart>(engine) || !SiegeEngines.Is(em.GetComponentData<MechanicalPart>(engine).Kind))
            { why = "não é máquina de cerco"; return false; }
            EngineBuild b = Of(em, engine);
            b.Dismantling = on;
            if (!on) b.DismantleProgress = 0f;
            Set(em, engine, b);
            if (on && !MechanicsSystem.IsBuilt(em, engine))
            {
                // Ainda não montada: desmontar é só devolver o que chegou.
                Finish(em, engine);
            }
            return true;
        }

        /// <summary>A desmontagem acabou: o material volta inteiro ao chão (e a lente), a equipe é liberada, a peça sai.</summary>
        public static void Finish(EntityManager em, Entity engine)
        {
            MechanicalPart part = em.GetComponentData<MechanicalPart>(engine);
            int3 at = part.Anchor;
            if (MechanicsSystem.IsBuilt(em, engine))
            {
                ObjectBuild bill = ObjectCosts.For(part.Kind);
                if (bill.Need1 > 0) StockpileOps.Drop(em, bill.Cost1, bill.Need1, at);
                if (bill.Need2 > 0) StockpileOps.Drop(em, bill.Cost2, bill.Need2, at);
            }
            else if (em.HasComponent<ObjectBuild>(engine))
            {
                ObjectBuild b = em.GetComponentData<ObjectBuild>(engine);
                if (b.Have1 > 0) StockpileOps.Drop(em, b.Cost1, b.Have1, at);
                if (b.Have2 > 0) StockpileOps.Drop(em, b.Cost2, b.Have2, at);
            }
            if (Of(em, engine).Lens) StockpileOps.Drop(em, Item.CrystalLens, 1, at);
            if (em.HasComponent<EngineCrew>(engine)) em.RemoveComponent<EngineCrew>(engine); // a equipe é liberada
            MechanicsApi.Remove(em, engine);
            ColonyLog.Post(em, $"A {PartCatalog.Name(part.Kind)} foi desmontada; o material ficou no chão.", MessageKind.Work, at);
        }

        /// <summary>H4-1: montar a lente de cristal na balista (o Engenheiro leva a lente do estoque).</summary>
        public static bool OrderLens(EntityManager em, Entity engine, out string why)
        {
            why = null;
            if (!em.Exists(engine) || em.GetComponentData<MechanicalPart>(engine).Kind != PartKind.Ballista) { why = "só na balista"; return false; }
            EngineBuild b = Of(em, engine);
            if (b.Lens) { why = "já tem lente"; return false; }
            if (!MechanicsSystem.IsBuilt(em, engine)) { why = "a balista ainda não está montada"; return false; }
            if (Colony.Stock(em).Get(Item.CrystalLens) <= 0) { why = "sem lente de cristal no estoque"; return false; }
            b.LensOrdered = true;
            Set(em, engine, b);
            return true;
        }
    }
}
