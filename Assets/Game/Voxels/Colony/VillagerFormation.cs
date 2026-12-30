using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A formação no ponto de reunião: quem espera ali (guardas, milícia) tem a sua célula, em fileiras
    /// de cinco com um passo entre um e outro, do lado do ponto com mais chão livre. Antes todos iam à
    /// mesma célula e ficavam um dentro do outro.
    /// </summary>
    public partial class VillagerSystem
    {
        const int FormationWidth = 5, FormationRows = 12;
        /// <summary>De um lugar ao outro, para o lado e para trás (blocos): um aldeão tem quase 2,4 de uma mão à outra.</summary>
        const int FormationStep = 3, FormationDepth = 2;
        /// <summary>A primeira fileira fica a tantos blocos do ponto de reunião.</summary>
        const int FormationFront = 2;
        /// <summary>Um lugar sem dono por tantos segundos fica livre para outro.</summary>
        const double FormationKeep = 12.0;

        struct FormationPost
        {
            public int3 Rally, Spot;
            public double Until;
        }

        readonly Dictionary<Entity, FormationPost> _posts = new Dictionary<Entity, FormationPost>();
        /// <summary>O lado de cada ponto de reunião (0 a 3) e até quando essa escolha vale.</summary>
        readonly Dictionary<int3, (int Side, double Until)> _formationSide = new Dictionary<int3, (int, double)>();
        /// <summary>Lugares a que não se chega andando, até quando não tentar.</summary>
        readonly Dictionary<int3, double> _badPosts = new Dictionary<int3, double>();
        readonly List<Entity> _oldPosts = new List<Entity>();

        static int2 FormationCell(int side, int row, int place)
        {
            // Do meio para as pontas: 0, 1, -1, 2, -2.
            int along = (place + 1) / 2 * ((place & 1) == 1 ? 1 : -1) * FormationStep, away = FormationFront + row * FormationDepth;
            return side switch { 0 => new int2(along, away), 1 => new int2(along, -away), 2 => new int2(away, along), _ => new int2(-away, along) };
        }

        /// <summary>O lugar deste aldeão na formação de um ponto de reunião (o mesmo enquanto ele ficar).</summary>
        bool Post(Entity v, int3 rally, out int3 spot)
        {
            spot = default;
            if (_posts.TryGetValue(v, out FormationPost mine) && mine.Rally.Equals(rally) && !_badPosts.ContainsKey(mine.Spot)
                && Nav.IsWalkable(ref _w, mine.Spot))
            {
                mine.Until = _now + FormationKeep;
                _posts[v] = mine;
                spot = mine.Spot;
                return true;
            }
            _posts.Remove(v);
            _oldPosts.Clear();
            foreach (var p in _posts) if (p.Value.Until < _now || p.Value.Until > _now + 2 * FormationKeep || !EntityManager.Exists(p.Key)) _oldPosts.Add(p.Key);
            foreach (Entity gone in _oldPosts) _posts.Remove(gone);
            if (_badPosts.Count > 0 && _oldPosts.Count > 0) _badPosts.Clear(); // o chão pode ter mudado
            int side = FormationSide(rally);
            for (int k = 0; k < FormationWidth * FormationRows; k++)
            {
                if (!FormationPlace(rally, side, k, out int3 at) || _badPosts.ContainsKey(at)) continue;
                bool taken = false;
                foreach (var p in _posts) if (p.Value.Spot.Equals(at)) { taken = true; break; }
                if (taken) continue;
                _posts[v] = new FormationPost { Rally = rally, Spot = at, Until = _now + FormationKeep };
                spot = at;
                return true;
            }
            return false;
        }

        bool FormationPlace(int3 rally, int side, int k, out int3 at) =>
            Nav.TryStandNear(ref _w, rally.xz + FormationCell(side, k / FormationWidth, k % FormationWidth), rally.y, 2, out at) && !OnAStockpile(at);

        /// <summary>O lado com mais lugares nas três primeiras fileiras (na dúvida, o de antes na ordem).</summary>
        int FormationSide(int3 rally)
        {
            if (_formationSide.TryGetValue(rally, out var known) && known.Until >= _now && known.Until <= _now + 120.0) return known.Side;
            int best = 0, most = -1;
            for (int side = 0; side < 4; side++)
            {
                int n = 0;
                for (int k = 0; k < FormationWidth * 3; k++) if (FormationPlace(rally, side, k, out _)) n++;
                if (n > most) { most = n; best = side; }
            }
            _formationSide[rally] = (best, _now + 60.0);
            return best;
        }

        bool OnAStockpile(int3 at)
        {
            using var q = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Stockpile>());
            using var piles = q.ToComponentDataArray<Stockpile>(Allocator.Temp);
            foreach (Stockpile p in piles)
                if (at.x >= p.Min.x && at.z >= p.Min.z && at.x < p.Min.x + p.Size.x && at.z < p.Min.z + p.Size.y && math.abs(at.y - p.Min.y) <= 2) return true;
            return false;
        }

        /// <summary>
        /// Vai para o seu lugar na formação (ou já está nele). False quando não há lugar nem caminho, e ele
        /// está longe do ponto de reunião: faz outra coisa.
        /// </summary>
        bool TakePost(Entity v, float3 at, int3 rally, float near)
        {
            if (Post(v, rally, out int3 spot))
            {
                if (math.distance(at.xz, VillagerBody.Centre(spot).xz) <= 0.6f && math.abs(at.y - spot.y) <= 1f) return true;
                if (StartWalk(v, spot)) return true;
                _badPosts[spot] = _now;
                _posts.Remove(v);
            }
            if (math.distance(at, (float3)rally) <= near) return true;
            return Nav.TryStandNear(ref _w, rally.xz + new int2(1, 1), rally.y, 4, out int3 beside) && StartWalk(v, beside);
        }
    }
}
