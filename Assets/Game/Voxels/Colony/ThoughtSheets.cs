using System;
using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Voxels.Construction;

namespace Hearth.Village
{
    /// <summary>O que a ficha de um pensamento diz.</summary>
    public struct ThoughtSheet
    {
        public string Name, Comment;
        /// <summary>Em centésimos de ânimo.</summary>
        public sbyte Mood;
        /// <summary>Quanto dura a lembrança (0: estado, dura enquanto a causa durar).</summary>
        public float Days;
        public bool Fear;
        /// <summary>O desenho do balão: um item, ou um caminho ("icons/people", "pixel/heart") com a cor.</summary>
        public Item? IconItem;
        public string Icon, Tint;
    }

    /// <summary>
    /// As fichas de pensamento (BASE-6, P1): uma por <see cref="ThoughtKind"/>, com tudo que antes estava em
    /// seis listas. Quando o pensamento aparece continua em código (Thoughts.Add e Thoughts.Set).
    /// </summary>
    public static class ThoughtSheets
    {
        public const string Kind = "pensamento";

        /// <summary>Os glifos em pixels que um pensamento pode usar (o cliente os desenha).</summary>
        public static readonly string[] Glyphs = { "pixel/heart", "pixel/sleep", "pixel/snow" };
        /// <summary>As cores da paleta que um ícone pode ter.</summary>
        public static readonly string[] Tints = { "framboesa", "tinta", "tinta-suave", "mel", "terracota", "azul-frio", "original" };

        static readonly SheetShape s_shape = new SheetShape("pensamento", "O que um aldeão tem na cabeça, e quanto isso pesa no ânimo dele. Quando ele aparece é regra em código.")
            .Text("nome", "O que o jogador lê na ficha do aldeão.", required: true)
            .Whole("humor", "Centésimos de ânimo: 10 soma 0,10.", required: true, min: -100, max: 100)
            .Number("dias", "Quanto dura a lembrança. Zero: dura enquanto a causa durar.", max: 100)
            .Text("fala", "O que ele pode dizer dela no diário.")
            .Text("icone", "O desenho do balão: um item pelo nome do código (Stew), um desenho (icons/people, uiicons/fever) ou um glifo (pixel/heart, pixel/sleep, pixel/snow).", or: "pixel/heart")
            .Choice("cor", "A cor do desenho ou do glifo (\"original\" deixa o desenho com as dele). O item já tem a dele.", () => Tints, "framboesa")
            .Bool("medo", "Conta como medo ou luto quando a assembleia pesa a promessa de segurança.");

        static readonly string[] s_ids = SheetNames<ThoughtKind>.AllBut(ThoughtKind.None);

        public static SheetDomain Domain() => new SheetDomain
        {
            Name = "pensamentos",
            About = "Um pensamento novo pede o nome no enum `ThoughtKind`, a ficha aqui e a linha de código que o faz aparecer.",
            Kinds = new[] { new SheetKind { Name = Kind, Paths = new[] { "pensamentos/" }, Shape = s_shape, Ids = () => s_ids, Check = Check } },
            Build = Build,
        };

        static void Check(SheetSet set, Sheet s, SheetReport report)
        {
            if (!s.Full.Has("fala")) report.Warn(s.Full, s.Id, "sem fala: este pensamento nunca vai ao diário");
            string icon = s.View.Str("icone");
            if (icon.StartsWith("icons/", StringComparison.Ordinal) || icon.StartsWith("uiicons/", StringComparison.Ordinal) || Array.IndexOf(Glyphs, icon) >= 0) return;
            string[] items = SheetNames<Item>.All;
            if (Array.IndexOf(items, icon) < 0) report.Error(s.Full.Get("icone"), s.Id, $"\"icone\" não conhece \"{icon}\".{SheetReport.Suggest(icon, items)}");
            else if (s.Full.Has("cor")) report.Error(s.Full.Get("cor"), s.Id, "\"cor\" não vale com um item no ícone");
        }

        // ------------------------------------------------------------------ em uso

        static ThoughtSheet[] s_rows;
        static readonly ThoughtSheet s_none = new ThoughtSheet { Name = "", Comment = "", Icon = "pixel/heart", Tint = "framboesa" };

        static Action Build(SheetSet set, SheetReport report)
        {
            var rows = new ThoughtSheet[256];
            for (int i = 0; i < rows.Length; i++) rows[i] = s_none;
            foreach (Sheet s in set.All(Kind))
            {
                SheetView v = s.View;
                string icon = v.Str("icone");
                bool item = icon.IndexOf('/') < 0;
                rows[(int)SheetNames<ThoughtKind>.Of(s.Id)] = new ThoughtSheet
                {
                    Name = v.Str("nome"), Comment = v.Str("fala"), Mood = (sbyte)v.Int("humor"), Days = v.Num("dias"), Fear = v.Flag("medo"),
                    IconItem = item ? SheetNames<Item>.Of(icon) : (Item?)null, Icon = item ? null : icon, Tint = v.Str("cor"),
                };
            }
            return () => s_rows = rows;
        }

        /// <summary>A ficha de um pensamento (vazia para "nenhum").</summary>
        public static ref readonly ThoughtSheet Of(ThoughtKind kind)
        {
            if (s_rows == null) SheetLibrary.Need("pensamento");
            return ref s_rows[(int)kind];
        }
    }
}
