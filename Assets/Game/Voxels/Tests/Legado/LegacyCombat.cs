using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// O retrato das contas de dano de antes das fichas (BASE-5, seção 2), copiadas uma a uma dos
    /// sistemas e reduzidas a aritmética: nenhuma chama o jogo nem lê constante dele, porque as duas
    /// coisas vão mudar. Os números estão escritos aqui de propósito, com as esquisitices da tabela
    /// 2.4 (D1 a D30) dentro. Não corrija nada neste arquivo: ele é a régua da migração, e sai na fase 7.
    /// Só acompanha o que for decidido para a luta de hoje: em 26/12 a lâmina estelar, a espada de aço negro e a
    /// flecha de obsidiana passaram a valer em toda luta (a D2 acabou), com a qualidade da arma que está na mão.
    /// Vida de aldeão vai de 0 a 1; a dos outros, em pontos. "Por segundo" quer dizer: o sistema
    /// multiplica pelo tempo do passo.
    /// </summary>
    public static class LegacyCombat
    {
        public enum Trade : byte { Worker, Guard, Archer, Knight, Trapper }
        public enum Militia : byte { None, Spear, Sling }
        public enum Form : byte { Human, Wolf, Bear }
        public enum Orc : byte { Raider, Climber, Digger, Chief, Captor }
        public enum Beast : byte { Wolf, SnowWolf, Bear, GiantBear, MossBoar }
        public enum Swamp : byte { Lizard, Frog, Spider, Drowned }
        public enum Volcano : byte { Beetle, BeetleCurled, Salamander, FireElemental }

        /// <summary>Um aldeão reduzido ao que as contas liam dele.</summary>
        public struct Person
        {
            public Trade Trade;
            /// <summary>Espada de ferro (Guarda) ou besta (Arqueiro).</summary>
            public bool Better;
            public bool StarBlade, BlackSword, ObsidianArrow, Longbow, Helmet, Vest, ScaleVest, Scales;
            /// <summary>Fatores da qualidade: a arma na mão e a melhor proteção que leva (1 a 1,5).</summary>
            public float WeaponQuality, ArmorQuality;
            /// <summary>A qualidade da espada que ficou guardada enquanto ele usa a lâmina: não entra em conta nenhuma.</summary>
            public float StoredSword;
            public Militia Militia;
            public int MilitiaRank;
            public bool RecruitDecree;
            public Form Form;
            public bool Oil, Stoneskin, BladePoison;
            public bool Scar, OrcTitle, FreedMark;
            /// <summary>"Defender-se" apertado há menos de 10 s.</summary>
            public bool Guarding;
            public bool Retired;
            public int Stamina;

            public static Person Of(Trade t, int stamina = 35) =>
                new Person { Trade = t, Stamina = stamina, WeaponQuality = 1f, ArmorQuality = 1f };

            public bool Fights => Trade == Trade.Guard || Trade == Trade.Archer || Trade == Trade.Knight;
            public bool DruidFights => Form != Form.Human;
            public bool MilitiaFights => Militia != Militia.None;
        }

        // ------------------------------------------------------------------ a fórmula (Combat, em Defense.cs)

        public static float Hit(float attack, float defense) => attack * 2f / (1f + defense);
        public static float WoundRate(float attack, float defense, int stamina) => Hit(attack, defense) / (math.max(1, stamina) * 1.2f);

        // ------------------------------------------------------------------ gente

        /// <summary>Combat.Attack(Profession, bool).</summary>
        public static float TradeAttack(in Person p) => p.Trade switch
        {
            Trade.Guard => p.StarBlade ? 6.5f : p.BlackSword ? 5.5f : p.Better ? 4.5f : 3f,
            Trade.Archer => p.Better ? 2.5f : 2f,
            Trade.Knight => 2f,
            _ => 0f,
        };

        /// <summary>Militia.Attack.</summary>
        public static float MilitiaAttack(in Person p) =>
            (p.Militia == Militia.Sling ? 1f : p.Militia == Militia.Spear ? 1.5f : 0f) + 0.25f * math.min(4, p.MilitiaRank) + (p.RecruitDecree ? 0.5f : 0f);

        /// <summary>Druids.Attack: a forma ou o ofício (a milícia não entra).</summary>
        public static float DruidAttack(in Person p) => p.Form == Form.Wolf ? 4f : p.Form == Form.Bear ? 5f : TradeAttack(p);

        /// <summary>Combat.AttackOf: a conta completa, com a forma e a milícia.</summary>
        public static float FullAttack(in Person p) =>
            p.Fights ? TradeAttack(p) : p.DruidFights ? DruidAttack(p) : MilitiaAttack(p);

        /// <summary>Combat.Defense(Profession, Equipment).</summary>
        public static float TradeDefense(in Person p) =>
            (p.Trade == Trade.Knight ? 3f : p.Trade == Trade.Guard ? 1.5f : 1f) + (p.Helmet ? 1.5f : 0f) + (p.Vest ? 0.75f : 0f)
            + (p.Scales ? 3f : 0f) + (p.ScaleVest ? 1.25f : 0f);

        /// <summary>Druids.DefenseOf.</summary>
        public static float FormDefense(in Person p) => p.Form == Form.Bear ? 2f : TradeDefense(p);

        /// <summary>Druids.HealthFactor.</summary>
        public static float FormHealth(in Person p) => p.Form == Form.Wolf ? 1.5f : p.Form == Form.Bear ? 2.5f : 1f;

        /// <summary>Combat.ArrowBonus: a flecha de obsidiana, por cima da qualidade.</summary>
        static float Arrow(in Person p) => p.Trade == Trade.Archer && p.ObsidianArrow ? 1f : 0f;
        static float Oil(in Person p, bool living) => living && p.Oil ? 1f : 0f;
        static float Stoneskin(in Person p) => p.Stoneskin ? 1.5f : 0f;
        static float Scar(in Person p) => p.Scar ? 0.25f : 0f;
        static float OrcAttack(in Person p) => (p.OrcTitle ? 0.5f : 0f) + (p.FreedMark ? 0.5f : 0f);
        static float Exposure(in Person p) => p.Guarding ? 0.5f : 1f;

        // ------------------------------------------------------------------ orcs e soldados (RaidSystem)

        public static float RaiderAttack(Orc k) => k == Orc.Chief ? 3f : k == Orc.Captor ? 1.5f : 2f;
        public static float RaiderDefense(Orc k) => k == Orc.Chief ? 2f : k == Orc.Captor ? 1.5f : 1f;
        public static float RaiderHealth(Orc k) => k == Orc.Chief ? 60f : k == Orc.Captor ? 30f : 24f;
        /// <summary>War.RaiderAttack e RaiderDefense: o soldado vizinho no lugar do orc.</summary>
        public static float WarAttack(Orc k, bool soldier) => soldier ? 3f : RaiderAttack(k);
        public static float WarDefense(Orc k, bool soldier, bool helm) => soldier ? 1.5f + (helm ? 1.5f : 0f) : RaiderDefense(k);

        /// <summary>UpdateRaiders: o que o orc (ou soldado) perde por segundo para um lutador que o mira.</summary>
        public static float OrcFromFighter(in Person p, Orc k, bool soldier, bool helm) =>
            Hit(FullAttack(p) * p.WeaponQuality + Arrow(p) + OrcAttack(p) + Oil(p, true), WarDefense(k, soldier, helm));

        /// <summary>UpdateRaiders: o que o lutador perde por segundo para o orc que o encara (D9: "Defender-se" não conta).</summary>
        public static float FighterFromOrc(in Person p, Orc k, bool soldier) =>
            WoundRate(WarAttack(k, soldier), FormDefense(p) * p.ArmorQuality + Scar(p) + Stoneskin(p), p.Stamina) / FormHealth(p);

        /// <summary>HitBystander: o que perde por segundo quem está perto de um orc sem lutador (D1, D12).</summary>
        public static float BystanderFromOrc(in Person p, Orc k) => WoundRate(RaiderAttack(k), 1f, p.Stamina) * Exposure(p);

        /// <summary>O virote e a pedra (de uma vez, no orc onde caem); hits = quantos tiros no mesmo quadro.</summary>
        public static float OrcFromEngine(bool catapult, Orc k, bool soldier, bool helm, int hits = 1) =>
            Hit((catapult ? 3.5f * 9f * 0.5f : 4f * 4f) * hits, WarDefense(k, soldier, helm));

        // ------------------------------------------------------------------ bichos (WildFauna.cs)

        public static float BeastAttack(Beast b) => b switch
        {
            Beast.Wolf => 1.5f, Beast.SnowWolf => 1.5f * 1.3f, Beast.Bear => 2.5f, Beast.GiantBear => 5f, _ => 3f,
        };

        /// <summary>WildMovementJob: por segundo; só o ofício e o caçador (D2, D3, D5), defesa 0,5 até no gigante (D14).</summary>
        public static float BeastFromPerson(in Person p, Beast b)
        {
            if (p.Trade != Trade.Trapper && !p.Fights) return 0f;
            float attack = p.Trade == Trade.Trapper ? 1.5f * p.WeaponQuality : TradeAttack(p) * p.WeaponQuality + Arrow(p) + (p.Oil ? 1f : 0f);
            return Hit(attack, b == Beast.MossBoar ? 1f : 0.5f);
        }

        /// <summary>Quem é mordido e luta sem ser do ofício nem caçador revida isto (vezes o peso da mordida).</summary>
        public static float BeastRetort(float weight) => 0.65f * weight;

        /// <summary>A mordida (lobo: peso 1,8; urso e javali: o tempo do passo), sempre contra defesa 1 (D1).</summary>
        public static float PersonFromBeast(in Person p, Beast b, float weight) =>
            WoundRate(BeastAttack(b), 1f, p.Stamina) / FormHealth(p) * weight * Exposure(p);

        // ------------------------------------------------------------------ floresta ancestral

        /// <summary>TakeHits, por segundo: ofício ou forma do Druida; a milícia não conta (D3).</summary>
        public static float GuardianFromPerson(in Person p) =>
            p.Fights || p.DruidFights ? Hit(DruidAttack(p) * p.WeaponQuality + Arrow(p) + Oil(p, true), 2f) : 0f;

        /// <summary>Hurt: a pancada do guardião.</summary>
        public static float PersonFromGuardian(in Person p) =>
            WoundRate(4f, FormDefense(p) * p.ArmorQuality + Stoneskin(p), p.Stamina) / FormHealth(p) * 1.8f * Exposure(p);

        /// <summary>Defend, por segundo: o guardião do pacto no orc, e o orc nele pela metade (D12, D27).</summary>
        public static float OrcFromGuardian(Orc k) => Hit(4f, RaiderDefense(k));
        public static float GuardianFromOrc(Orc k) => Hit(RaiderAttack(k), 2f) * 0.5f;

        // ------------------------------------------------------------------ pântano

        public static float SwampAttack(Swamp s) => s == Swamp.Lizard ? 2.5f : 2f;
        public static float SwampDefense(Swamp s) => s == Swamp.Frog ? 0.5f : 1f;

        /// <summary>TakeHits, por segundo: o miliciano entra com ataque 0 (só o óleo fere); o caçador, no
        /// lagarto e no sapo; o veneno de lâmina soma 1 por segundo em quem é vivo (D13).</summary>
        public static float SwampFromPerson(in Person p, Swamp s)
        {
            bool hunter = p.Trade == Trade.Trapper && (s == Swamp.Lizard || s == Swamp.Frog);
            if (!p.Fights && !p.MilitiaFights && !p.DruidFights && !hunter) return 0f;
            bool living = s != Swamp.Drowned;
            float attack = (hunter ? 1.5f : DruidAttack(p)) * p.WeaponQuality + Arrow(p) + Oil(p, living);
            return Hit(attack, SwampDefense(s)) + (living && p.BladePoison ? 1f : 0f);
        }

        public static float PersonFromSwamp(in Person p, Swamp s) =>
            WoundRate(SwampAttack(s), FormDefense(p) * p.ArmorQuality + Stoneskin(p), p.Stamina) / FormHealth(p) * 2.4f * Exposure(p);

        // ------------------------------------------------------------------ cavernas

        /// <summary>Creatures, por segundo: ofício e caçador; o óleo não vale na pedra (D29).</summary>
        public static float CaveFromPerson(in Person p, bool sentinel)
        {
            if (p.Trade != Trade.Trapper && !p.Fights) return 0f;
            return Hit((p.Trade == Trade.Trapper ? 1.5f : TradeAttack(p)) * p.WeaponQuality + Arrow(p) + Oil(p, !sentinel), sentinel ? 3f : 0.5f);
        }

        /// <summary>A mordida: a forma do Druida não conta, nem na defesa nem na vida.</summary>
        public static float PersonFromCave(in Person p, bool sentinel) =>
            WoundRate(sentinel ? 4f : 2f, TradeDefense(p) * p.ArmorQuality + Stoneskin(p), p.Stamina) * 1.8f * Exposure(p);

        // ------------------------------------------------------------------ maciço

        /// <summary>TakeBlows, por segundo: só o ofício, e o aposentado não bate (D23).</summary>
        public static float MassifFromPerson(in Person p, bool troll) =>
            !p.Fights || p.Retired ? 0f : Hit(TradeAttack(p) * p.WeaponQuality + Arrow(p) + Oil(p, troll), troll ? 2f : 1f);

        /// <summary>Wound: soco do troll (4 × 1 s), pedra (3,5 × 2 s), elemental (3 × 2 s). Sem "Defender-se" (D9).</summary>
        public static float PersonFromMassif(in Person p, float attack, float seconds) =>
            WoundRate(attack, TradeDefense(p) * p.ArmorQuality + Stoneskin(p), p.Stamina) * seconds;

        // ------------------------------------------------------------------ vulcão

        public static float VolcanoDefense(Volcano v) => v == Volcano.Beetle ? 3f : v == Volcano.BeetleCurled ? 5f : 1f;

        /// <summary>TakeBlows, por segundo: miliciano e Druida em forma entram com ataque 0 (D3, D5).</summary>
        public static float VolcanoFromPerson(in Person p, Volcano v) =>
            !p.Fights && !p.MilitiaFights && !p.DruidFights ? 0f : Hit(TradeAttack(p) * p.WeaponQuality + Arrow(p) + Oil(p, true), VolcanoDefense(v));

        public static float PersonFromVolcano(in Person p, bool elemental) =>
            WoundRate(elemental ? 4f : 2.5f, TradeDefense(p) * p.ArmorQuality + Stoneskin(p), p.Stamina);

        // ------------------------------------------------------------------ dragões

        /// <summary>GroundFight, por segundo: miliciano e Druida, ataque 0.</summary>
        public static float RubroFromPerson(in Person p) =>
            !p.Fights && !p.MilitiaFights && !p.DruidFights ? 0f : Hit(TradeAttack(p) * p.WeaponQuality + Arrow(p) + Oil(p, true), 4f);

        /// <summary>A mordida (8) ou a cauda (4), sem peso, sem "Defender-se".</summary>
        public static float PersonFromRubro(in Person p, bool tail) =>
            WoundRate(tail ? 4f : 8f, TradeDefense(p) * p.ArmorQuality + Stoneskin(p), p.Stamina);

        /// <summary>Sopro (0,4), mergulho (0,25), magma (0,35 por área) e rastro (0,1 por segundo): fração da vida; as escamas, metade.</summary>
        public static float PersonFromDragonFire(in Person p, float share) => share * (p.Scales ? 0.5f : 1f);

        /// <summary>O errante: a forma e a milícia valem; a mordida pesa 1,5 e ignora a pele de pedra (D15).</summary>
        public static float WandererFromPerson(in Person p) =>
            !p.Fights && !p.MilitiaFights && !p.DruidFights ? 0f : Hit(FullAttack(p) * p.WeaponQuality + Arrow(p) + Oil(p, true), 4f);

        public static float PersonFromWanderer(in Person p) => WoundRate(8f, TradeDefense(p) * p.ArmorQuality, p.Stamina) * 1.5f;

        /// <summary>A balista contra dragão: 4 por segundo, sem defesa (D24).</summary>
        public const float DragonFromBallista = 4f;

        // ------------------------------------------------------------------ lobo de guarda, boi, mascote

        /// <summary>GuardWolves.Fight, por segundo: o gigante bate como urso e o das neves como lobo (D14).</summary>
        public static float GuardWolfFromBeast(bool bear) => Hit(bear ? 2.5f : 1.5f, 0.5f);
        public static float GuardWolfFromOrc(Orc k) => Hit(RaiderAttack(k), 0.5f);
        public static float BeastFromGuardWolf(bool named) => Hit(1.5f + (named ? 0.5f : 0f), 0.5f);
        public static float OrcFromGuardWolf(bool named, Orc k) => Hit(1.5f + (named ? 0.5f : 0f), RaiderDefense(k));
        /// <summary>OxenFightBack, por segundo.</summary>
        public static float OxFromWolf() => Hit(1.5f, 0.5f);
        public static float WolfFromOx() => Hit(3f, 0.5f);
        /// <summary>Pets.Think, por segundo (a conta corre de 1 em 1 s).</summary>
        public static float PetFrom(float attack) => Hit(attack, 0.5f);

        // ------------------------------------------------------------------ Mago de Fogo

        /// <summary>A lança: 6 pontos, sem defesa (D26).</summary>
        public const float Lance = 6f;
        /// <summary>O muro: 30% da vida, no aldeão com piso de 5%.</summary>
        public const float WallShare = 0.3f;

        // ------------------------------------------------------------------ pisos (D19)

        /// <summary>O que sobra da vida depois do golpe, e se cai: o golpe comum para em 10% e derruba ali.</summary>
        public static float AfterBlow(float health, float loss, out bool falls)
        {
            float left = math.max(0.1f, health - loss);
            falls = left <= 0.1f;
            return left;
        }

        /// <summary>O fogo do dragão vai a 0 e derruba em 2%.</summary>
        public static float AfterDragonFire(float health, float loss, out bool falls)
        {
            float left = math.max(0f, health - loss);
            falls = left <= 0.02f;
            return left;
        }

        /// <summary>Veneno (1% por segundo), queimadura (5% por segundo) e muro: param em 5% e não derrubam.</summary>
        public static float AfterAilment(float health, float loss) => math.max(0.05f, health - loss);
    }
}
