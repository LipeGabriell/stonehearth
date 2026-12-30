using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// O aldeão visto pela luta das fichas: a ponte da BASE-5 (seção 8). Lê o que ele leva (arma, peça,
    /// poção, marca, forma) e o põe nos números da conta. Enquanto as classes não viram ficha (fase 2), os
    /// valores saem das mesmas funções que o resto do jogo usa.
    /// </summary>
    public static class CombatVillagers
    {
        /// <summary>O que a luta guarda de um aldeão entre uma leitura e outra.</summary>
        public struct Card
        {
            public CombatNumbers Numbers;
            public float Reach;
            public bool Ranged;
            public BodyShape Shape;
            /// <summary>Quando ler de novo.</summary>
            public double Until;
        }

        public static CombatNumbers NumbersOf(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            bool trade = Professions.Fights(who.Profession), druid = !trade && Druids.Fights(em, v), militia = !trade && !druid && Militia.Fights(em, v);
            CombatNumbers n = CombatNumbers.Plain(0f, 0f, Druids.DefenseOf(em, v, who.Profession, gear));
            n.Traits = CombatTraits.Person | (who.Retired ? CombatTraits.Retired : 0);
            if (trade || druid)
            {
                n.Attack = Combat.AttackOf(em, v, who.Profession, who.IronSword);
                if (druid) n.Traits |= CombatTraits.DruidForm;
            }
            else if (militia)
            {
                n.Attack = Militia.Of(em, v).Weapon == MilitiaWeapon.Sling ? MilitiaRules.SlingAttack : MilitiaRules.SpearAttack;
                n.AttackStep = Militia.Attack(em, v) - n.Attack;
                n.Traits |= CombatTraits.Militia;
            }
            else if (who.Profession == Profession.Trapper)
            {
                n.Attack = SwampCreatureRules.HunterAttack;
                n.Traits |= CombatTraits.Hunter;
            }
            else n.Traits |= CombatTraits.Civilian;
            n.TradeDefense = Combat.Defense(who.Profession, gear);
            n.FormFactor = Druids.HealthFactor(em, v);
            n.Points = who.Stats.MaxHealth * CombatMath.PointsPerStamina * n.FormFactor;
            n.WeaponFactor = Pieces.GearFactor(em, v, weapon: true);
            n.ArmorFactor = Pieces.GearFactor(em, v, weapon: false);
            n.Ammo = Combat.ArrowBonus(who.Profession, gear);
            n.Oil = Alchemy.AttackBonus(em, v, living: true);
            n.Stoneskin = Alchemy.DefenseBonus(em, v);
            n.Scar = VillagerTraits.DefenseBonus(who);
            n.AttackOnOrcs = VillagerTraits.OrcAttack(who);
            if (gear.Scales) n.Resist[(int)Element.Fire] = 0.5f;
            return n;
        }

        public static Card CardOf(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            var c = new Card { Numbers = NumbersOf(em, v), Shape = CombatBodies.OfVillager(em, v, CombatBodies.Table) };
            bool fights = Combat.Fighter(em, v), hunter = who.Profession == Profession.Trapper;
            if (!fights && !hunter) return c;
            c.Ranged = hunter || Combat.RangedOf(em, v, who.Profession);
            c.Reach = hunter ? Combat.BowReach : Combat.ReachOf(em, v, who.Profession, who.IronSword);
            if (who.Profession == Profession.Archer && !who.IronSword && em.HasComponent<Equipment>(v) && em.GetComponentData<Equipment>(v).Longbow) c.Reach += Combat.LongbowBonus;
            return c;
        }

        /// <summary>Os atributos já somados de um aldeão, na mesma medida dos lutadores de ficha.</summary>
        public static FighterStats StatsOf(EntityManager em, Entity v)
        {
            Card c = CardOf(em, v);
            Villager who = em.GetComponentData<Villager>(v);
            return new FighterStats
            {
                Health = c.Numbers.Points, Defense = c.Numbers.PlainDefense, Reach = c.Reach, Damage = c.Reach > 0f ? CombatMath.PerSecond(c.Numbers.PlainAttack, 0f) : 0f,
                Pace = PaceOf(em, v, who),
            };
        }

/// <summary>O passo dele no plano, sem o chão nem a doença do momento.</summary>
        static float PaceOf(EntityManager em, Entity v, in Villager who) => VillagerRules.WalkSpeed * (who.Trait == Trait.Nimble ? 1.2f : 1f)
            * who.Stats.WalkFactor * VillagerTraits.WalkFactor(who) * Druids.WalkFactor(em, v) * Alchemy.WalkFactor(em, v);
    }
}
