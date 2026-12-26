using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// A forma de um lugar do mundo (berço, pântano, maciço gelado, floresta ancestral, vulcão, deserto, vila):
    /// a única resposta a "este ponto está dentro?", para o gerador, os sistemas do jogo e as telas. Ninguém mede
    /// a distância até o centro por conta própria: quem quer saber se está dentro, quão fundo ou quão perto da
    /// borda pergunta aqui, e assim o contorno pode mudar num lugar só. Sem nada gerenciado (Burst).
    ///
    /// Um disco, ou (no mundo novo) um contorno irregular: a distância do meio à borda em 32 direções, ligadas por
    /// retas. O território do dragão e a mancha da corrupção não passam por aqui: são alcances de regra de jogo, em
    /// volta de um ponto, e não terreno.
    /// </summary>
    public struct PlaceShape
    {
        public float2 Centre;
        /// <summary>O raio do disco com a mesma área do lugar.</summary>
        public float Radius;
        /// <summary>A borda em cada direção, um byte cada, em partes de Radius (tudo 0: um disco).</summary>
        ulong _a, _b, _c, _d;

        public const int Directions = 32;
        /// <summary>Um degrau da medida guardada: a borda vai até 3 raios.</summary>
        const float Step = 3f / 255f;

        public PlaceShape(float2 centre, float radius)
        {
            Centre = centre;
            Radius = radius;
            _a = _b = _c = _d = 0;
        }

        public bool IsDisc => (_a | _b | _c | _d) == 0;

        /// <summary>A borda na direção k (k × 11,25°, de +x para +z), em blocos.</summary>
        public void SetRim(int k, float blocks)
        {
            ulong value = (ulong)math.clamp((int)math.round(blocks / math.max(Radius, 1f) / Step), 1, 255) << ((k & 7) * 8), clear = ~(0xFFul << ((k & 7) * 8));
            switch (k >> 3)
            {
                case 0: _a = (_a & clear) | value; break;
                case 1: _b = (_b & clear) | value; break;
                case 2: _c = (_c & clear) | value; break;
                default: _d = (_d & clear) | value; break;
            }
        }

        float Share(int k)
        {
            k &= Directions - 1;
            ulong word = (k >> 3) switch { 0 => _a, 1 => _b, 2 => _c, _ => _d };
            return ((word >> ((k & 7) * 8)) & 0xFF) * Step;
        }

        /// <summary>Do meio até a borda, numa direção (não precisa ser unitária).</summary>
        public float Rim(float2 direction)
        {
            if (IsDisc) return Radius;
            float at = math.atan2(direction.y, direction.x) * (Directions / (2f * math.PI));
            if (at < 0f) at += Directions;
            int k = (int)at;
            return Radius * math.lerp(Share(k), Share(k + 1), at - k);
        }

        /// <summary>Quão longe do meio o ponto está, na medida da forma: 0 no centro e Radius em toda a borda.
        /// É o que dá as faixas em volta de um lugar (1,5 raio, 60 blocos além da borda).</summary>
        public float Far(float2 p) => IsDisc ? math.distance(p, Centre) : math.distance(p, Centre) * Radius / math.max(1f, Rim(p - Centre));

        public bool Contains(float2 p)
        {
            float rim = Rim(p - Centre);
            return math.distancesq(p, Centre) <= rim * rim;
        }

        /// <summary>Blocos até a borda: negativo dentro, positivo fora.</summary>
        public float Edge(float2 p) => math.distance(p, Centre) - Rim(p - Centre);

        /// <summary>Nada da forma passa de tanto do centro (para varrer a caixa dela ou descartar o que está longe).</summary>
        public float Reach
        {
            get
            {
                if (IsDisc) return Radius;
                float most = 0f;
                for (int k = 0; k < Directions; k++) most = math.max(most, Share(k));
                return most * Radius;
            }
        }

        /// <summary>O ponto numa direção (unitária) a esta parte do caminho do centro à borda (1: na borda),
        /// mais tantos blocos.</summary>
        public float2 Toward(float2 direction, float share, float beyond = 0f) => Centre + direction * (Rim(direction) * share + beyond);
    }
}
