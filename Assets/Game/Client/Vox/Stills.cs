using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Os modelos do que está parado (a cerca, a mesa, a pilha de toras): cada coisa é desenhada uma vez, as cópias
    /// dela ficam guardadas, e só quando a coisa muda é que são refeitas. Por quadro, resta mandar as listas prontas.
    /// Uso: Begin; para cada coisa, se Same disser que mudou, desenhar com VoxArt.Draw e Done; End tira as que
    /// sumiram. Num quadro em que nada mudou, basta Show.
    /// </summary>
    public sealed class Stills
    {
        /// <summary>As cópias de um modelo, e de quem é cada uma.</summary>
        internal sealed class Pile
        {
            public Mesh Mesh;
            public bool Shadows;
            public Bounds Box;
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>();
            public readonly List<(Thing Thing, int Piece)> Of = new List<(Thing, int)>();
        }

        internal sealed class Thing
        {
            public long Key;
            public ulong Stamp;
            public int Seen;
            public readonly List<(Pile Pile, int At)> Pieces = new List<(Pile, int)>();
        }

        readonly Dictionary<(Mesh, bool), Pile> _piles = new Dictionary<(Mesh, bool), Pile>();
        readonly Dictionary<long, Thing> _things = new Dictionary<long, Thing>();
        readonly List<long> _gone = new List<long>();
        readonly Func<long, string> _owner;
        Thing _drawing;
        int _round;

        internal Dictionary<(Mesh, bool), Pile>.ValueCollection Piles => _piles.Values;
        public int Count => _things.Count;

        /// <summary>owner: o nome de uma coisa para o ClipProbe (sem ele, "other").</summary>
        public Stills(Func<long, string> owner = null) => _owner = owner;

        /// <summary>Uma volta por todas as coisas começa.</summary>
        public void Begin() => _round++;

        /// <summary>A coisa está como da última vez? Se não, tudo o que VoxArt.Draw desenhar até Done passa a ser ela.</summary>
        public bool Same(long key, ulong stamp)
        {
            if (!_things.TryGetValue(key, out Thing thing)) _things[key] = thing = new Thing { Key = key, Stamp = ~stamp };
            thing.Seen = _round;
            if (thing.Stamp == stamp) return true;
            Empty(thing);
            thing.Stamp = stamp;
            _drawing = thing;
            VoxArt.Into = this;
            return false;
        }

        public void Done()
        {
            _drawing = null;
            VoxArt.Into = null;
        }

        /// <summary>O que não passou por Same nesta volta não existe mais.</summary>
        public void End()
        {
            _gone.Clear();
            foreach (Thing thing in _things.Values)
                if (thing.Seen != _round) _gone.Add(thing.Key);
            foreach (long key in _gone)
            {
                Empty(_things[key]);
                _things.Remove(key);
            }
        }

        internal void Add(Mesh mesh, in Matrix4x4 matrix, bool shadows)
        {
            if (!_piles.TryGetValue((mesh, shadows), out Pile pile))
                _piles[(mesh, shadows)] = pile = new Pile { Mesh = mesh, Shadows = shadows, Box = mesh.bounds };
            _drawing.Pieces.Add((pile, pile.Matrices.Count));
            pile.Matrices.Add(matrix);
            pile.Of.Add((_drawing, _drawing.Pieces.Count - 1));
        }

        /// <summary>Tira as cópias de uma coisa: a última de cada lista ocupa o lugar da que sai.</summary>
        static void Empty(Thing thing)
        {
            for (int i = thing.Pieces.Count - 1; i >= 0; i--)
            {
                (Pile pile, int at) = thing.Pieces[i];
                int last = pile.Matrices.Count - 1;
                if (at != last)
                {
                    pile.Matrices[at] = pile.Matrices[last];
                    (Thing moved, int piece) = pile.Of[at] = pile.Of[last];
                    moved.Pieces[piece] = (pile, at);
                }
                pile.Matrices.RemoveAt(last);
                pile.Of.RemoveAt(last);
            }
            thing.Pieces.Clear();
        }

        /// <summary>O contorno branco em volta de uma destas coisas, neste quadro.</summary>
        public void Highlight(long key)
        {
            if (!_things.TryGetValue(key, out Thing thing)) return;
            foreach ((Pile pile, int at) in thing.Pieces) Client.Highlight.Add(pile.Mesh, pile.Matrices[at]);
        }

        /// <summary>Entram neste quadro, como estão.</summary>
        public void Show()
        {
            if (ClipProbe.Recording)
            {
                foreach (Thing thing in _things.Values)
                {
                    ClipProbe.Owner = _owner?.Invoke(thing.Key) ?? "other";
                    foreach ((Pile pile, int at) in thing.Pieces) VoxArt.Note(pile.Mesh, pile.Matrices[at]);
                }
                ClipProbe.Owner = "other";
            }
            VoxArt.Show(this);
        }
    }
}
