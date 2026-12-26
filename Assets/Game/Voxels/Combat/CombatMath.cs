using Unity.Burst;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// Quem luta, em números: tudo o que a conta precisa saber de um dos lados. Um lutador de ficha e um
    /// aldeão viram a mesma coisa aqui; o que é só de aldeão (degrau, qualidade, título, poção) fica
    /// neutro nos outros. Os campos seguem os passos da conta (BASE-5, 3.6).
    /// </summary>
    public struct CombatNumbers
    {
        // O ataque: base, degrau e decreto, qualidade da arma, título e marca, poção, estados e fase.
        public float Attack, AttackStep, WeaponFactor, AttackOnOrcs, Oil, AttackPlus, AttackTimes;
        // A defesa: base, qualidade da proteção, cicatriz, poção, estados e fase.
        public float Defense, ArmorFactor, Scar, Stoneskin, DefensePlus, DefenseTimes;
        /// <summary>A vida máxima em pontos (aldeão: Resistência × 1,2 × fator da forma).</summary>
        public float Points;
        /// <summary>"Defender-se": 0,5 enquanto vale, senão 1.</summary>
        public float Exposure;
        /// <summary>O multiplicador do dano por elemento.</summary>
        public float4 Resist;
        public Nature Nature;
        public CombatTraits Traits;
        /// <summary>O ataque e a defesa só do ofício, e quanto a forma do Druida multiplica a vida: o que as contas herdadas usam.</summary>
        public float TradeAttack, TradeDefense, FormFactor;
        public Inherited Inherited;

        public bool Is(CombatTraits t) => (Traits & t) != 0;

        /// <summary>Um lutador sem nada de especial.</summary>
        public static CombatNumbers Plain(float points, float attack, float defense) => new CombatNumbers
        {
            Points = points, Attack = attack, Defense = defense, TradeAttack = attack, TradeDefense = defense,
            WeaponFactor = 1f, AttackTimes = 1f, ArmorFactor = 1f, DefenseTimes = 1f, Exposure = 1f, Resist = 1f, FormFactor = 1f, Inherited = Inherited.None,
        };

        /// <summary>A ficha, com as camadas já somadas.</summary>
        public static CombatNumbers Of(in FighterBlob f, float health, float attack, float defense)
        {
            CombatNumbers n = Plain(health, attack, defense);
            n.Resist = f.Resist;
            n.Nature = f.Nature;
            n.Inherited = f.Inherited;
            return n;
        }

        /// <summary>O ataque e a defesa somados contra um alvo qualquer (sem título nem óleo, que dependem dele).</summary>
        public float PlainAttack => ((Attack + AttackStep) * WeaponFactor + AttackPlus) * AttackTimes;
        public float PlainDefense => (Defense * ArmorFactor + Scar + Stoneskin + DefensePlus) * DefenseTimes;
    }

    [System.Flags]
    public enum CombatTraits : byte
    {
        None = 0,
        /// <summary>Um aldeão (ou alguém de fora que luta como um).</summary>
        Person = 1,
        /// <summary>Um aldeão que não luta.</summary>
        Civilian = 2,
        Orc = 4,
        /// <summary>Lobo de guarda, boi, mascote.</summary>
        Animal = 8,
        Militia = 16,
        DruidForm = 32,
        Retired = 64,
        Hunter = 128,
    }

    /// <summary>Um acerto, em números (o efeito de dano da ficha).</summary>
    public struct Blow
    {
        /// <summary>Quantos segundos de golpe ele vale; ou a parte da vida máxima, se maior que zero.</summary>
        public float Weight, Share;
        public Element Element;
        public bool IgnoresDefense;

        public static Blow Of(in EffectBlob e, float seconds = 1f) => new Blow { Weight = e.Weight * seconds, Share = e.Share * seconds, Element = e.Element, IgnoresDefense = e.IgnoresDefense };
    }

    /// <summary>A conta aberta: o ataque e a defesa que valeram, o dano em pontos e em parte da vida.</summary>
    public struct BlowResult
    {
        public float Attack, Defense, Points, Share;
    }

    /// <summary>
    /// A conta única do dano (BASE-5, 3.6). Só números entram e saem: roda em Burst e nos testes sem
    /// mundo. Quem escreve vida por causa de golpe passa por aqui.
    /// </summary>
    [BurstCompile]
    public static class CombatMath
    {
        /// <summary>Pontos de vida que cada ponto de Resistência dá a um aldeão.</summary>
        public const float PointsPerStamina = 1.2f;

        /// <summary>Dano por segundo de um ataque numa defesa.</summary>
        public static float PerSecond(float attack, float defense) => attack * 2f / (1f + defense);

        public static BlowResult Resolve(in CombatNumbers who, in CombatNumbers target, in Blow blow)
        {
            Inherited mine = who.Inherited, theirs = target.Inherited;
            var r = new BlowResult();

            // Passos 1 e 2: a base, com o que a conta antiga deste alvo deixava de fora.
            float attack = who.Attack, step = who.AttackStep;
            if (who.Is(CombatTraits.Person))
            {
                if (theirs.NoRetired && who.Is(CombatTraits.Retired)) return r;
                InheritedCount counts = who.Is(CombatTraits.Militia) ? theirs.Militia : who.Is(CombatTraits.DruidForm) ? theirs.Druid : InheritedCount.Counts;
                if (counts == InheritedCount.LeftOut) return r;
                if (counts == InheritedCount.HitsForNothing) { attack = 0f; step = 0f; }
                else if (theirs.NoStarBlade && !who.Is(CombatTraits.Militia | CombatTraits.DruidForm)) attack = who.TradeAttack;
            }
            if (mine.AttackOnCivilians >= 0f && target.Is(CombatTraits.Civilian)) attack = mine.AttackOnCivilians;
            if (mine.AttackOnAnimals >= 0f && target.Is(CombatTraits.Animal)) attack = mine.AttackOnAnimals;
            // Passo 3: a qualidade. Passo 4: título e marca. Passo 5: poção. Passo 6: estados e fase.
            attack = (attack + step) * who.WeaponFactor;
            if (target.Is(CombatTraits.Orc) || theirs.CountsAsOrc) attack += who.AttackOnOrcs;
            if (target.Nature == Nature.Living && !(theirs.HunterWithoutOil && who.Is(CombatTraits.Hunter))) attack += who.Oil;
            attack = (attack + who.AttackPlus) * who.AttackTimes;

            float defense = mine.NoForm ? target.TradeDefense : target.Defense;
            if (theirs.DefenseUsed >= 0f) defense = theirs.DefenseUsed;
            if (theirs.DefenseFromAnimals >= 0f && who.Is(CombatTraits.Animal)) defense = theirs.DefenseFromAnimals;
            defense = defense * target.ArmorFactor + (mine.NoScar ? 0f : target.Scar) + (mine.NoStoneskin ? 0f : target.Stoneskin);
            defense = (defense + target.DefensePlus) * target.DefenseTimes;
            if (mine.TargetDefense >= 0f && target.Is(CombatTraits.Person)) defense = mine.TargetDefense;
            if (mine.CivilianDefense >= 0f && target.Is(CombatTraits.Civilian)) defense = mine.CivilianDefense;
            if (blow.IgnoresDefense || blow.Share > 0f) defense = 0f;

            float points = mine.NoForm ? target.Points / target.FormFactor : target.Points;
            float damage = blow.Share > 0f ? blow.Share * points : PerSecond(attack, defense) * blow.Weight;
            damage *= (mine.IgnoresGuarding ? 1f : target.Exposure) * target.Resist[(int)blow.Element];
            r.Attack = attack;
            r.Defense = defense;
            r.Points = damage;
            r.Share = damage / math.max(1e-6f, points);
            return r;
        }

        /// <summary>
        /// A vida que sobra (de 0 a 1) depois de um acerto num aldeão, e se ele cai. O golpe por peso para
        /// em <paramref name="fallsAt"/> e derruba ali; o por fração vai até zero.
        /// </summary>
        public static float PersonAfter(float health, float loss, float fallsAt, bool byShare, out bool falls)
        {
            float left = math.max(byShare ? 0f : fallsAt, health - loss);
            falls = left <= fallsAt;
            return left;
        }

        /// <summary>O que sobra depois de um estado (veneno, fogo): para no piso dele e não derruba.</summary>
        public static float AfterAilment(float health, float loss, float stopsAt) => math.max(stopsAt, health - loss);
    }
}
