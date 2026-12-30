using System;

namespace Hearth.Village
{
    /// <summary>Os números do mapa, do minimapa e do chamar de volta (EXTRA-4). Todos de teste: ainda não foram jogados.</summary>
    public static class MapRules
    {
        /// <summary>O lado do minimapa, em pixels do painel.</summary>
        public const int MiniPixels = 200;
        /// <summary>As duas escalas do minimapa: blocos por ponto.</summary>
        public const int MiniNear = 2, MiniFar = 8;
        /// <summary>A câmera anda tantos blocos e o recorte do minimapa é refeito.</summary>
        public const int MiniRepaint = 8;
        /// <summary>Releitura da posição dos pinos, em segundos reais.</summary>
        public const float PinRefresh = 0.5f;
        /// <summary>Uma pintura nova dentro do recorte espera até tanto (segundos reais) para entrar nele.</summary>
        public const float PictureRefresh = 0.25f;
        /// <summary>O pino de um grupo dos outros some tanto depois da última vista (2 horas de jogo).</summary>
        public const double OtherFade = WorldTime.DayLength / 12.0;
        /// <summary>A célula da pintura, em blocos.</summary>
        public const int PaintCell = 4;
        /// <summary>Colunas de 16 × 16 pintadas por quadro, no máximo.</summary>
        public const int PaintPerFrame = 4;
        /// <summary>De quanto em quanto tempo (segundos reais) se olha em que coluna cada morador pisa.</summary>
        public const float FeetRefresh = 0.5f;
        /// <summary>Até onde os orcs perseguem quem saiu da luta (blocos, do lugar dela).</summary>
        public const float FleeChase = 20f;
        /// <summary>O mesmo bando não reabre o encontro com quem saiu dele por tanto (1 hora de jogo).</summary>
        public const double FleeGrace = WorldTime.DayLength / 24.0;
        /// <summary>Diferença abaixo disto (10 minutos de jogo, em segundos): só a mesma rota aparece.</summary>
        public const float SameRoute = WorldTime.DayLength / 144f;
        /// <summary>Pinos da vila, e pinos dos outros, desenhados de uma vez; os mais longe da câmera viram um número.</summary>
        public const int MostPins = 20;
        /// <summary>Um morador acordado vê um grupo dos outros a até tantos blocos (o mesmo que a patrulha orc vê);
        /// de vigia, a até OutpostRules.LookoutReach.</summary>
        public const float SightReach = PatrolRules.SightReach;
        /// <summary>A linha de carroça (posto, cidade) e a obra chamadas de volta só saem de novo depois de tanto:
        /// são ordens que se repetem sozinhas, e sem isto a carroça sairia outra vez ao chegar.
        /// PROVISÓRIO: a spec não dá número.</summary>
        public const double SendAgainAfter = WorldTime.DayLength;
    }

    /// <summary>As camadas do mapa, uma escolha só para o mapa grande e o minimapa (fica nas opções).</summary>
    [Flags]
    public enum MapLayers : byte { None = 0, Territory = 1, Neighbours = 2, Threats = 4, People = 8, All = 15 }

    /// <summary>O que um pino marca.</summary>
    public enum PinKind : byte { Banner, Outpost, City, Taken, Ruin, Town, Camp, WolfDen, BearDen, Forest, Known, Group, Cart, Other, BannerOut }

    /// <summary>A tarefa de um grupo em viagem, para o ícone do pino.</summary>
    public enum PinTask : byte { None, Cart, Expedition, Works, Assault, Help, Rescue, Embassy, Tribute, Move, Home, Raid, Patrol, Visitor, Clan, Mend }

    /// <summary>O estado de um grupo em viagem, numa palavra.</summary>
    public enum PinState : byte { Going, Returning, Planning, Eating, Sleeping, Fighting, Stopped, Exploring, Working }

    /// <summary>Por que está parado.</summary>
    public enum PinStop : byte { None, Cut, NoWood, Blizzard, NoDriver, NoWay, Broken, NeedsMending }
}
