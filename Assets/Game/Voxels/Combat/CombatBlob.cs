using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>O que um lado faz com outro. <see cref="Hunts"/> é a caça por fome (BASE-5, 3.14).</summary>
    public enum SideAnswer : byte { Ignores, FightsBack, Attacks, Hunts }

    /// <summary>De que é feito: diz se o óleo vale (só em quem é vivo).</summary>
    public enum Nature : byte { Living, Stone, Ice, Dead }

    public enum Element : byte { Physical, Fire, Ice, Poison }

    public enum ShapeKind : byte { Self, Melee, Projectile, Cone, Circle, Line }

    /// <summary>Onde a forma se apoia: em quem golpeia, no alvo, ou em vários alvos.</summary>
    public enum ShapeCentre : byte { Self, Target, Targets }

    public enum EffectKind : byte { Damage, State, Push, Summon, Zone }

    /// <summary>Os cérebros genéricos. O nome de cada um está em <see cref="CombatBrains"/>.</summary>
    public enum BrainKind : byte
    {
        /// <summary>Não anda nem escolhe golpe; só faz o que mandam (o boneco de treino).</summary>
        Still,
        /// <summary>Fica no lugar dele; ataca quem entra no raio, ou quem o feriu, e persegue até um limite.</summary>
        Territory,
    }

    /// <summary>Como a milícia ou o Druida em forma entra na conta contra este lutador (bloco herdado).</summary>
    public enum InheritedCount : byte { Counts, HitsForNothing, LeftOut }

    /// <summary>Um trecho de uma das listas do blob.</summary>
    public struct BlobSpan
    {
        public ushort Start, Count;
    }

    /// <summary>
    /// As diferenças da conta antiga que a migração tem de repetir (BASE-5, 3.6): só números e chaves, uma
    /// por esquisitice da tabela 2.4. Ficha nova não pode ter este bloco, e a fase 7 apaga os campos um a um.
    /// Valores negativos querem dizer "não usa".
    /// </summary>
    public struct Inherited
    {
        // Quando ele bate em gente.
        public float TargetDefense, CivilianDefense;
        public float AttackOnCivilians;
        public bool IgnoresGuarding, NoScar, NoStoneskin, NoForm;
        // Quando gente bate nele.
        public InheritedCount Militia, Druid;
        public bool NoRetired, HunterWithoutOil, CountsAsOrc;
        // Entre ele e os bichos.
        public float DefenseUsed, AttackOnAnimals, DefenseFromAnimals;

        public static Inherited None => new Inherited { TargetDefense = -1f, CivilianDefense = -1f, AttackOnCivilians = -1f, DefenseUsed = -1f, AttackOnAnimals = -1f, DefenseFromAnimals = -1f };
    }

    public struct FighterBlob
    {
        public byte Side;
        public Nature Nature;
        public BrainKind Brain;
        public float Health, Attack, Defense, Radius, Pace;
        /// <summary>O passo de quem só passeia (bichos).</summary>
        public float Calm;
        /// <summary>Do meio do corpo ao focinho: até onde dois se aproximam sem um entrar no outro.</summary>
        public float Front;
        /// <summary>O espaço que ele ocupa no chão.</summary>
        public BodyShape Shape;
        /// <summary>O multiplicador do dano por elemento (fisico, fogo, gelo, veneno).</summary>
        public float4 Resist;
        public float TerritoryRadius, ChaseTo;
        /// <summary>Ataca a fera ou o orc que chega a tanto dele (0: não liga).</summary>
        public float FoesNear;
        /// <summary>A arrancada: blocos por segundo e quantos segundos aguenta.</summary>
        public float Run, Breath;
        public PreyBlob Prey;
        public HuntBlob Hunt;
        /// <summary>O tamanho do desenho (1: o do modelo).</summary>
        public float Scale;
        public BlobSpan Strikes, Phases, Drops;
        public Inherited Inherited;
    }

    /// <summary>Quem é caçado: a que distância percebe e como foge.</summary>
    public struct PreyBlob
    {
        public float Sees, SeesStalker, Herd, HurtTimes;
    }

    /// <summary>Quem caça para comer. Tempos em segundos da ficha.</summary>
    public struct HuntBlob
    {
        public float Reach, Stalk, Pounce, GivesUp, Rest, KeepsFrom, Eats;
        public byte Tries;
    }

    /// <summary>Uma camada: soma e multiplica por cima da ficha, na hora de criar.</summary>
    public struct LayerBlob
    {
        public float HealthTimes, AttackTimes, DefensePlus, Scale;
        public BlobSpan Strikes;
    }

    public struct StrikeBlob
    {
        public float From, To;
        /// <summary>O aviso, em segundos (0: na hora).</summary>
        public float Warn;
        public float Cooldown;
        /// <summary>Quanto recua depois de acertar, em segundos (a mordida do lobo).</summary>
        public float Back;
        public byte Priority;
        /// <summary>Sem marcar o acerto: fere pelo tempo do passo, enquanto dura.</summary>
        public bool Continuous;
        public ShapeKind Shape;
        public ShapeCentre Centre;
        public float Length, Width, Height, Radius, Slack;
        /// <summary>O cosseno da metade da abertura do cone.</summary>
        public float ConeCos;
        public byte Count;
        public float Spread;
        /// <summary>Blocos por segundo do projétil (0: chega na hora) e se ele passa por cima do que há no meio.</summary>
        public float Speed;
        public bool OverWalls;
        /// <summary>Fere todos na forma, também o próprio lado.</summary>
        public bool HitsEveryone;
        public bool WallProtects, ShelterProtects;
        /// <summary>Avança pela forma a tantos blocos por segundo (0: não avança), e o estado que ganha se um bloco o parar.</summary>
        public float Advance;
        public ushort BumpState;
        public float BumpSeconds;
        public BlobSpan Effects;

        public bool SingleTarget => Shape == ShapeKind.Melee;
        /// <summary>Tem área para desenhar no chão e da qual se pode sair.</summary>
        public bool HasArea => Shape == ShapeKind.Circle || Shape == ShapeKind.Line || Shape == ShapeKind.Cone || (Shape == ShapeKind.Projectile && Radius > 0f);
    }

    public struct EffectBlob
    {
        public EffectKind Kind;
        // Dano.
        public float Weight, Share, FallsAt;
        public Element Element;
        public bool IgnoresDefense;
        // Estado, área, invocação: o índice da ficha.
        public ushort Ref;
        public float Seconds;
        /// <summary>Blocos do empurrão; raio da invocação; largura da área.</summary>
        public float Blocks;
        /// <summary>Quantos invoca; quantas células a área pode ter.</summary>
        public ushort Count, Most;
    }

    public struct PhaseBlob
    {
        public float HealthAt;
        public bool Once;
        /// <summary>O golpe usado na hora em que a fase começa.</summary>
        public ushort Uses;
        public float CooldownTimes;
    }

    public struct DropBlob
    {
        public ushort Item, Count;
    }

    public struct StateBlob
    {
        public float Seconds, SharePerSecond, StopsAt;
        public Element Element;
        /// <summary>Não anda nem bate.</summary>
        public bool Stops;
    }

    public struct ZoneBlob
    {
        public ushort State;
        public float StateSeconds;
    }

    /// <summary>
    /// Todas as fichas de combate em números, lidas em Burst. As listas são planas: um lutador aponta
    /// para o trecho dele. Os índices são os do <see cref="Hearth.Sheets.SheetSet"/> desta carga.
    /// </summary>
    public struct CombatBlob
    {
        public BlobArray<FighterBlob> Fighters;
        public BlobArray<LayerBlob> Layers;
        public BlobArray<StrikeBlob> Strikes;
        public BlobArray<EffectBlob> Effects;
        public BlobArray<ushort> StrikeLists;
        public BlobArray<PhaseBlob> Phases;
        public BlobArray<DropBlob> Drops;
        public BlobArray<StateBlob> States;
        public BlobArray<ZoneBlob> Zones;
        /// <summary>O que cada lado (linha) faz com cada lado (coluna).</summary>
        public BlobArray<SideAnswer> Sides;
        public int SideCount;
        /// <summary>O espaço de quem ainda não tem ficha (tamanhos.json).</summary>
        public BlobArray<BodyShape> Sizes;

        public SideAnswer Answer(byte who, byte toWhom) => Sides[who * SideCount + toWhom];

        /// <summary>Um fere o outro quando se encontram: algum dos dois ataca, e quem foi atacado revida.</summary>
        public bool Hostile(byte a, byte b) => Answer(a, b) == SideAnswer.Attacks || (Answer(b, a) == SideAnswer.Attacks && Answer(a, b) == SideAnswer.FightsBack);
    }
}
