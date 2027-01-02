using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A aparência de uma árvore de elementos recém-montada, resumida num número: duas montagens com o mesmo número
    /// mostram exatamente a mesma coisa. Entra tudo o que o código da interface escolhe (textos, dicas, estilos,
    /// imagens, ligado ou apagado, e o que as pinturas próprias usam). O que não dá para ler conta como diferente:
    /// na dúvida, a janela é trocada.
    /// </summary>
    public struct WindowLook
    {
        ulong _hash;
        static ulong s_never;

        public static ulong Of(params VisualElement[] roots)
        {
            WindowLook look = New();
            var all = new List<VisualElement>();
            foreach (VisualElement e in roots) look.Words(e, all);
            foreach (VisualElement e in all) look.Styles(e);
            return look.Value;
        }

        public static WindowLook New() => new WindowLook { _hash = 14695981039346656037UL };

        public ulong Value => _hash;

        public void Add(ulong v)
        {
            _hash = (_hash ^ v) * 0x9E3779B97F4A7C15UL;
            _hash ^= _hash >> 32;
        }

        public void Add(string s)
        {
            if (s == null) { Add(0x51UL); return; }
            Add((ulong)s.Length + 0x100UL);
            for (int i = 0; i < s.Length; i++) _hash = (_hash ^ s[i]) * 1099511628211UL;
        }

        void Add(int v) => Add((ulong)(uint)v);
        void Add(bool v) => Add(v ? 2UL : 1UL);
        void Add(float v) => Add((ulong)(uint)BitConverter.SingleToInt32Bits(v));
        void Add(Color c) { Add(c.r); Add(c.g); Add(c.b); Add(c.a); }
        void Same(object o) => Add(o == null ? 0 : RuntimeHelpers.GetHashCode(o));
        /// <summary>Não dá para comparar: esta montagem não é igual a nenhuma outra.</summary>
        void Never() => Add(++s_never ^ 0xA5A5A5A500000000UL);

        /// <summary>O elemento, os de dentro e o que está escrito neles: rápido de ler, e é onde quase toda mudança
        /// aparece. Em `all`, todos eles, na ordem.</summary>
        public void Words(VisualElement e, List<VisualElement> all)
        {
            all?.Add(e);
            Same(e.GetType());
            Add(e.name);
            Add(e.tooltip);
            Add(e.enabledSelf);
            Add((int)e.pickingMode);
            if (e is TextElement text) Add(text.text);
            int n = e.hierarchy.childCount;
            Add(n);
            for (int i = 0; i < n; i++) Words(e.hierarchy[i], all);
        }

        /// <summary>As cores, medidas, imagens e pinturas deste elemento (só dele): demorado de ler.</summary>
        public void Styles(VisualElement e)
        {
            if (e is Image image) { Same(image.image); Same(image.sprite); Add((int)image.scaleMode); Add(image.tintColor); }
            Style(e.style);
            Paint(e, e.GetType());
        }

        // ------------------------------------------------------------------ estilos

        void L(StyleLength s) { Add((int)s.keyword); Add(s.value.value); Add((int)s.value.unit); }
        void F(StyleFloat s) { Add((int)s.keyword); Add(s.value); }
        void I(StyleInt s) { Add((int)s.keyword); Add(s.value); }
        void C(StyleColor s) { Add((int)s.keyword); Add(s.value); }
        void E<T>(StyleEnum<T> s) where T : struct, IConvertible { Add((int)s.keyword); Add(UnsafeUtility.EnumToInt(s.value)); }
        void L(Length l) { Add(l.value); Add((int)l.unit); }

        /// <summary>Todo estilo que o código da interface escreve. Um estilo novo entra aqui também (WindowLookTests confere).</summary>
        void Style(IStyle s)
        {
            L(s.width); L(s.height); L(s.minWidth); L(s.minHeight); L(s.maxWidth); L(s.maxHeight);
            L(s.marginLeft); L(s.marginRight); L(s.marginTop); L(s.marginBottom);
            L(s.paddingLeft); L(s.paddingRight); L(s.paddingTop); L(s.paddingBottom);
            L(s.left); L(s.right); L(s.top); L(s.bottom);
            L(s.flexBasis); F(s.flexGrow); F(s.flexShrink);
            E(s.flexDirection); E(s.flexWrap); E(s.alignItems); E(s.alignSelf); E(s.justifyContent);
            E(s.position); E(s.display); E(s.visibility); E(s.overflow); F(s.opacity);
            C(s.backgroundColor); C(s.color); C(s.unityBackgroundImageTintColor);
            C(s.borderLeftColor); C(s.borderRightColor); C(s.borderTopColor); C(s.borderBottomColor);
            F(s.borderLeftWidth); F(s.borderRightWidth); F(s.borderTopWidth); F(s.borderBottomWidth);
            L(s.borderTopLeftRadius); L(s.borderTopRightRadius); L(s.borderBottomLeftRadius); L(s.borderBottomRightRadius);
            L(s.fontSize); L(s.letterSpacing); E(s.unityTextAlign); E(s.unityFontStyleAndWeight); E(s.whiteSpace); E(s.textOverflow);
            I(s.unitySliceLeft); I(s.unitySliceRight); I(s.unitySliceTop); I(s.unitySliceBottom); F(s.unitySliceScale);
            StyleBackground image = s.backgroundImage;
            Add((int)image.keyword); Same(image.value.texture); Same(image.value.sprite); Same(image.value.renderTexture); Same(image.value.vectorImage);
            StyleFontDefinition font = s.unityFontDefinition;
            Add((int)font.keyword); Same(font.value.font); Same(font.value.fontAsset);
            StyleTextShadow shadow = s.textShadow;
            Add((int)shadow.keyword); Add(shadow.value.offset.x); Add(shadow.value.offset.y); Add(shadow.value.blurRadius); Add(shadow.value.color);
            StyleTranslate move = s.translate;
            Add((int)move.keyword); L(move.value.x); L(move.value.y);
            StyleScale scale = s.scale;
            Add((int)scale.keyword); Add(scale.value.value.x); Add(scale.value.value.y);
            StyleRotate turn = s.rotate;
            Add((int)turn.keyword); Add(turn.value.angle.value); Add((int)turn.value.angle.unit);
            StyleTransformOrigin origin = s.transformOrigin;
            Add((int)origin.keyword); L(origin.value.x); L(origin.value.y);
        }

        // ------------------------------------------------------------------ pinturas próprias

        static readonly Dictionary<Type, FieldInfo[]> s_fields = new Dictionary<Type, FieldInfo[]>();

        /// <summary>O que uma pintura própria usa: os valores que ela guardou ao ser montada.</summary>
        void Paint(VisualElement e, Type kind)
        {
            Action<MeshGenerationContext> paint = e.generateVisualContent;
            if (paint == null) return;
            // Um texto ou uma imagem da Unity se pinta do que já foi lido acima.
            if (ReferenceEquals(paint.Target, e) && !Ours(kind)) return;
            foreach (Delegate one in paint.GetInvocationList())
            {
                if (ReferenceEquals(one.Target, e) && !Ours(one.Method.DeclaringType)) continue;
                Same(one.Method);
                if (one.Target != null) Held(one.Target, e, 0);
            }
        }

        static bool Ours(Type t) => t.Assembly == typeof(WindowLook).Assembly;

        void Held(object o, VisualElement owner, int depth)
        {
            switch (o)
            {
                case null: Add(0UL); return;
                case string s: Add(s); return;
                case float f: Add(f); return;
                case int i: Add(i); return;
                case bool b: Add(b); return;
                case Color c: Add(c); return;
                case Vector2 v: Add(v.x); Add(v.y); return;
                case UnityEngine.Object u: Same(u); return;
            }
            Type t = o.GetType();
            if (t.IsEnum) { Add(Convert.ToInt32(o)); return; }
            // O próprio dono, no alto: o que ele guarda em campos dele. Visto de dentro de uma pintura, é só ele mesmo.
            if (o is VisualElement && !(depth == 0 && ReferenceEquals(o, owner)))
            {
                if (ReferenceEquals(o, owner)) Add(0x77UL); else Never();
                return;
            }
            if (depth > 4) { Never(); return; }
            if (o is IList list && (t.IsArray || Plain(t)))
            {
                Add(list.Count);
                for (int i = 0; i < list.Count; i++) Held(list[i], owner, depth + 1);
                return;
            }
            if (!Ours(t) || o is Delegate || o is MonoBehaviour) { Never(); return; }
            for (Type at = t; at != null && Ours(at); at = at.BaseType)
                foreach (FieldInfo field in FieldsOf(at)) Held(field.GetValue(o), owner, depth + 1);
        }

        static bool Plain(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>);

        static FieldInfo[] FieldsOf(Type t)
        {
            if (!s_fields.TryGetValue(t, out FieldInfo[] fields))
                s_fields[t] = fields = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            return fields;
        }
    }
}
