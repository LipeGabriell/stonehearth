using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// A forma de um lugar do mundo (berço, pântano, maciço gelado, floresta ancestral, vulcão, deserto, vila):
    /// a única resposta a "este ponto está dentro?", para o gerador, os sistemas do jogo e as telas. Ninguém mede
    /// a distância até o centro por conta própria: quem quer saber se está dentro, quão fundo ou quão perto da
    /// borda pergunta aqui, e assim o contorno pode mudar num lugar só. Sem nada gerenciado (Burst).
    ///
    /// Hoje a forma é um disco. O território do dragão e a mancha da corrupção não passam por aqui: são
    /// alcances de regra de jogo, em volta de um ponto, e não terreno.
    /// </summary>
    public struct PlaceShape
    {
        public float2 Centre;
        /// <summary>O raio do disco com a mesma área do lugar.</summary>
        public float Radius;

        public PlaceShape(float2 centre, float radius)
        {
            Centre = centre;
            Radius = radius;
        }

        /// <summary>Quão longe do meio o ponto está, na medida da forma: 0 no centro e Radius em toda a borda.
        /// É o que dá as faixas em volta de um lugar (1,5 raio, 60 blocos além da borda).</summary>
        public float Far(float2 p) => math.distance(p, Centre);

        public bool Contains(float2 p) => math.distancesq(p, Centre) <= Radius * Radius;

        /// <summary>Blocos até a borda: negativo dentro, positivo fora.</summary>
        public float Edge(float2 p) => Far(p) - Radius;

        /// <summary>Nada da forma passa de tanto do centro (para varrer a caixa dela ou descartar o que está longe).</summary>
        public float Reach => Radius;

        /// <summary>O ponto numa direção (unitária) a esta parte do caminho do centro à borda (1: na borda),
        /// mais tantos blocos.</summary>
        public float2 Toward(float2 direction, float share, float beyond = 0f) => Centre + direction * (Radius * share + beyond);
    }
}
