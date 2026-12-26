using System.Runtime.InteropServices;
using Hearth.Sheets;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    // Os índices de ficha (Sheet, Strike, State...) são os da carga em uso (CombatSheets.Set). Para fora
    // da memória (save, log, comando) vai sempre o texto do id. Chaves de sim e não são [MarshalAs(U1)]
    // porque estes componentes entram em jobs.

    /// <summary>
    /// Quem luta pelas fichas. O <see cref="Id"/> cresce e vai no save: é por ele que um lutador cita
    /// outro e que se desempata. O número do aldeão é o Villager.Id, sempre menor que <see cref="FirstId"/>.
    /// </summary>
    public struct Fighter : IComponentData
    {
        public const int FirstId = 1 << 20;

        public int Id;
        public ushort Sheet;
        public ushort Layer0, Layer1, Layer2;
        public byte Side;
        /// <summary>As fases já ligadas, uma por bit, e a última (0: nenhuma; 1: a primeira da ficha).</summary>
        public byte PhasesDone, Phase;
        /// <summary>Quem o invocou (0: ninguém).</summary>
        public int Owner;
        /// <summary>Multiplica as recargas (a fase muda).</summary>
        public float CooldownTimes;

        public ushort Layer(int i) => i == 0 ? Layer0 : i == 1 ? Layer1 : Layer2;
    }

    /// <summary>A vida, em pontos.</summary>
    public struct Vitals : IComponentData
    {
        public float Health, MaxHealth;
        public float Share => MaxHealth > 0f ? Health / MaxHealth : 0f;
    }

    public enum CombatPosture : byte { Ground, Air, Fallen }

    public struct CombatBody : IComponentData
    {
        public float3 Position;
        public float Heading, Radius;
        public CombatPosture Posture;
        [MarshalAs(UnmanagedType.U1)] public bool Moving;
        /// <summary>Quanto já andou, para as pernas do desenho.</summary>
        public float Stride;
        /// <summary>O lugar dele (o cérebro de território volta para cá).</summary>
        public float3 Home;
    }

    /// <summary>Ficha, camadas e fase nos números da conta. Refeito ao criar, ao recarregar e ao mudar de fase.</summary>
    public struct FighterNumbers : IComponentData
    {
        public CombatNumbers Value;
    }

    /// <summary>
    /// Os atributos já somados, para quem decide (alvo, papel, telas): refeitos só quando algo muda.
    /// Vale para lutador de ficha e, por <see cref="CombatVillagers.StatsOf"/>, para aldeão.
    /// </summary>
    public struct FighterStats : IComponentData
    {
        /// <summary>Vida máxima em pontos, defesa somada, e o alcance do golpe que chega mais longe.</summary>
        public float Health, Defense, Reach;
        /// <summary>O dano por segundo do melhor golpe num alvo sem defesa.</summary>
        public float Damage;
        /// <summary>Blocos por segundo.</summary>
        public float Pace;
        /// <summary>Pontos de cura por segundo que dá aos outros.</summary>
        public float Heal;
    }

    /// <summary>
    /// O que o cérebro quer. <see cref="Wake"/> é a decisão acordada por evento: apanhou, o alvo caiu ou
    /// sumiu, uma área foi marcada em cima dele. Acordado, escolhe no mesmo quadro, sem esperar
    /// <see cref="NextLook"/>.
    /// </summary>
    public struct CombatIntent : IComponentData
    {
        /// <summary>Quem ele quer acertar (0: ninguém).</summary>
        public int Target;
        [MarshalAs(UnmanagedType.U1)] public bool Wake;
        [MarshalAs(UnmanagedType.U1)] public bool InDanger;
        public double NextLook;
        /// <summary>Quem o feriu por último, e quando.</summary>
        public int HurtBy;
        public double HurtAt;
        /// <summary>A célula reservada para ele em volta do alvo.</summary>
        public int3 Place;
        [MarshalAs(UnmanagedType.U1)] public bool HasPlace;
        /// <summary>O último aldeão que ele mirou, e quando o faz correr de novo.</summary>
        public int AimedAt;
        public double NextAim;
        /// <summary>Um golpe mandado (comando, fase): sai assim que ele estiver livre, sem olhar recarga nem distância.</summary>
        public ushort Ordered;
        [MarshalAs(UnmanagedType.U1)] public bool OrderedAt;
        public float3 OrderPoint;

        public static CombatIntent Idle => new CombatIntent { Ordered = SheetIds.None, Wake = true };
    }

    /// <summary>O golpe em andamento: em aviso até <see cref="Ends"/>, ou avançando pela faixa.</summary>
    public struct Casting : IComponentData
    {
        public ushort Strike;
        public int Target;
        /// <summary>Onde a forma se apoia e para onde vai, fixados no começo do aviso.</summary>
        public float3 At;
        public float2 Dir;
        public double Starts, Ends;
        [MarshalAs(UnmanagedType.U1)] public bool Advancing;
        /// <summary>Quanto já avançou pela faixa, e quem já foi atingido neste avanço.</summary>
        public float Gone;
        public FixedList64Bytes<int> Struck;
        /// <summary>Os sorteios já feitos: o próximo sai do hash deste contador, nunca de um gerador.</summary>
        public uint Rolls;

        public bool Active => Strike != SheetIds.None;
        public float Progress(double now) => Ends > Starts ? math.saturate((float)((now - Starts) / (Ends - Starts))) : 1f;
        public static Casting None => new Casting { Strike = SheetIds.None };
    }

    /// <summary>Um estado em alguém. Nasce com o lutador: pôr e tirar não muda a estrutura de ninguém.</summary>
    [InternalBufferCapacity(4)]
    public struct ActiveState : IBufferElementData
    {
        public ushort State;
        public double Until;
        public int By;
    }

    [InternalBufferCapacity(4)]
    public struct Cooldown : IBufferElementData
    {
        public ushort Strike;
        public double ReadyAt;
    }

    /// <summary>As áreas marcadas de um golpe que tem mais de uma.</summary>
    [InternalBufferCapacity(0)]
    public struct GroundMark : IBufferElementData
    {
        public float3 Centre;
    }

    /// <summary>Uma área que ficou no chão: põe o estado dela em quem é inimigo do dono e pisa.</summary>
    public struct GroundZone : IComponentData
    {
        public ushort Zone;
        public double Until;
        public int Owner;
        public byte Side;
    }

    [InternalBufferCapacity(16)]
    public struct ZoneCell : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>Uma pedra ou flecha no ar. Não vai no save (BASE-5, 7.1).</summary>
    public struct Projectile : IComponentData
    {
        public ushort Strike;
        public int Owner;
        public byte Side;
        public float3 From, To;
        public double Starts, Lands;
        /// <summary>Os números de quem atirou, na hora do tiro.</summary>
        public CombatNumbers Numbers;
    }

    /// <summary>A luta deste mundo: o contador de ids e as chaves da bancada. Uma entidade só.</summary>
    public struct CombatWorld : IComponentData
    {
        public int NextId;
        /// <summary>Sem recarga nem condição (só a bancada liga).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool FreeStrikes;
    }

    /// <summary>Um estado num aldeão, pelo Villager.Id. Fica aqui, e não no aldeão, para não mudar a
    /// estrutura dele no meio da luta.</summary>
    [InternalBufferCapacity(0)]
    public struct PersonState : IBufferElementData
    {
        public int Id;
        public ushort State;
        public double Until;
        public int By;
    }
}
