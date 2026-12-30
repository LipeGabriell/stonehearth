using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// O que os testes das telas portadas do guia têm em comum: o jogo de verdade parado, os cliques pela
    /// tela, a captura e a conferência de que nada sai cortado, sobreposto ou fora da janela.
    /// </summary>
    public abstract class TelasBase
    {
        protected RenderTexture _scene, _ui;
        protected bool _bench;
        protected EntityManager _em;
        protected VisualElement _root;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            DebugBench.Enabled = _bench;
            GameBootstrap.AutoStartSeed = null;
            Time.captureFramerate = 0;
            if (_scene != null) _scene.Release();
            if (_ui != null) _ui.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        protected void Screen(int w, int h)
        {
            if (_scene != null) _scene.Release();
            if (_ui != null) _ui.Release();
            _scene = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            _ui = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
        }

        protected static readonly BindingFlags Inside = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        protected static void Call(string method, params object[] with) => typeof(GameUI).GetMethod(method, Inside).Invoke(GameUI.Instance, with);
        protected static void Set(string field, object value) => typeof(GameUI).GetField(field, Inside).SetValue(GameUI.Instance, value);
        protected static T Get<T>(string field) => (T)typeof(GameUI).GetField(field, Inside).GetValue(GameUI.Instance);
        protected static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        protected void Bench(string line)
        {
            BenchResult r = DebugBench.Run(_em, line, Object.FindAnyObjectByType<GameBootstrap>().Banner);
            Assert.IsTrue(r.Ok, line + ": " + r.Text);
        }

        protected static int RecipeOf(Item item) => Recipes.Making(item);

        protected IEnumerator StartVillage()
        {
            _bench = DebugBench.Enabled;
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "o jogo começou");
            DebugBench.Enabled = true;
            _em = World.DefaultGameObjectInjectionWorld.EntityManager;
            _root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            Screen(1600, 900);
            DevControls.SetHour(9.7f);
            Call("SetSpeed", 0f);
            yield return Frames(10);
        }

        protected void Trade(Entity v, Profession p, int xp)
        {
            var who = _em.GetComponentData<Hearth.Village.Villager>(v);
            who.Profession = p;
            who.Experience = xp;
            _em.SetComponentData(v, who);
        }

        protected int IdOf(Entity v) => _em.GetComponentData<Hearth.Village.Villager>(v).Id;

        /// <summary>Uma peça pronta no primeiro lugar livre perto do estandarte.</summary>
        protected Entity Station(PartKind kind, int3 from)
        {
            for (int r = 0; r < 14; r++)
                for (int x = -r; x <= r; x++)
                    for (int z = -r; z <= r; z++)
                    {
                        if (math.max(math.abs(x), math.abs(z)) != r) continue;
                        if (MechanicsApi.TryPlace(_em, kind, from + new int3(x, 0, z), 0, out Entity e, built: true, check: false) == PlaceError.None) return e;
                    }
            Assert.Fail("sem lugar para " + kind);
            return Entity.Null;
        }

        protected static void Click(VisualElement e, string what)
        {
            Assert.IsNotNull(e, what);
            Assert.IsTrue(e.enabledInHierarchy, what + " está apagado");
            Assert.Greater(e.worldBound.width, 1f, what + " não está na tela");
            if (e is Button)
            {
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = e;
                e.SendEvent(submit);
                return;
            }
            using var click = ClickEvent.GetPooled();
            click.target = e;
            e.SendEvent(click);
        }

        protected IEnumerator Press(string name)
        {
            // A janela se refaz sozinha: espera o elemento novo ter lugar na tela.
            for (int i = 0; i < 20 && !(_root.Q(name)?.worldBound.width > 1f); i++) yield return null;
            Click(_root.Q(name), name);
            yield return Frames(5);
        }

        protected static void Pointer(VisualElement at, EventType kind, Vector2 where)
        {
            var source = new Event { type = kind, button = 0, mousePosition = where, clickCount = 1 };
            using EventBase e = kind == EventType.MouseDown ? PointerDownEvent.GetPooled(source)
                : kind == EventType.MouseUp ? PointerUpEvent.GetPooled(source) : (EventBase)PointerMoveEvent.GetPooled(source);
            e.target = at;
            at.SendEvent(e);
        }

        protected string TextOf(string name)
        {
            VisualElement e = _root.Q(name);
            Assert.IsNotNull(e, name);
            TextElement t = e as TextElement;
            if (t != null && !string.IsNullOrEmpty(t.text)) return t.text;
            var all = new List<string>();
            e.Query<TextElement>().ForEach(l => { if (!string.IsNullOrEmpty(l.text)) all.Add(l.text); });
            return string.Join("|", all);
        }

        /// <summary>Texto cortado, fora da janela, ou um por cima do outro, no que se vê da janela aberta.</summary>
        protected void NothingCut(string screen, List<string> wrong, bool scrolls = false, VisualElement of = null)
        {
            VisualElement window = of ?? Get<VisualElement>("_window");
            VisualElement list = _root.Q("artesao-lista") ?? _root.Q("lista-receitas") ?? _root.Q("estacao-lista");
            var seen = new List<(string Text, Rect At, bool InList)>();
            window.Query<TextElement>().ForEach(l =>
            {
                if (string.IsNullOrEmpty(l.text) || l.resolvedStyle.display == DisplayStyle.None || l.resolvedStyle.visibility == Visibility.Hidden) return;
                for (VisualElement up = l; up != null && up != window; up = up.hierarchy.parent) if (up.resolvedStyle.display == DisplayStyle.None) return;
                Rect at = l.worldBound;
                if (at.width < 1f || at.height < 1f) { wrong.Add($"{screen}: \"{l.text}\" sem espaço"); return; }
                // Fora do que a rolagem mostra: não se vê.
                Rect seenAt = at;
                for (ScrollView s = l.GetFirstAncestorOfType<ScrollView>(); s != null; s = s.GetFirstAncestorOfType<ScrollView>())
                {
                    Rect port = s.contentViewport.worldBound;
                    if (at.yMax <= port.yMin + 1f || at.yMin >= port.yMax - 1f) return;
                    seenAt = Rect.MinMaxRect(at.xMin, Mathf.Max(seenAt.yMin, port.yMin), at.xMax, Mathf.Min(seenAt.yMax, port.yMax)); // só a parte que se vê
                }
                if (l.resolvedStyle.whiteSpace == WhiteSpace.NoWrap)
                {
                    Vector2 size = l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                    if (size.x > l.contentRect.width + 1.5f) wrong.Add($"{screen}: \"{l.text}\" cortado ({l.contentRect.width:0} de {size.x:0})");
                }
                else
                {
                    Vector2 size = l.MeasureTextSize(l.text, l.contentRect.width, VisualElement.MeasureMode.Exactly, 0f, VisualElement.MeasureMode.Undefined);
                    if (size.y > l.contentRect.height + 3f) wrong.Add($"{screen}: \"{l.text}\" cortado embaixo ({l.contentRect.height:0} de {size.y:0})");
                }
                Rect frame = window.worldBound;
                if (at.xMin < frame.xMin - 1f || at.xMax > frame.xMax + 1f || seenAt.yMax > frame.yMax + 1f) wrong.Add($"{screen}: \"{l.text}\" fora da janela");
                seen.Add((l.text, seenAt, list != null && list.Contains(l)));
            });
            for (int i = 0; i < seen.Count; i++)
                for (int j = i + 1; j < seen.Count; j++)
                {
                    if (seen[i].InList != seen[j].InList) continue; // a lista aberta fica por cima, de propósito
                    float w = math.min(seen[i].At.xMax, seen[j].At.xMax) - math.max(seen[i].At.xMin, seen[j].At.xMin);
                    float h = math.min(seen[i].At.yMax, seen[j].At.yMax) - math.max(seen[i].At.yMin, seen[j].At.yMin);
                    if (w > 2f && h > 6f) wrong.Add($"{screen}: \"{seen[i].Text}\" sobre \"{seen[j].Text}\"");
                }
            // O pedido cabe sem rolar.
            ScrollView orderCard = _root.Q<ScrollView>("rolagem-pedido");
            if (orderCard != null && orderCard.contentContainer.layout.height > orderCard.contentViewport.layout.height + 1.5f)
                wrong.Add($"{screen}: o pedido rola ({orderCard.contentContainer.layout.height:0} em {orderCard.contentViewport.layout.height:0})");
            Rect all = window.worldBound;
            if (all.yMin < GameUI.TopoLivre - 2f) wrong.Add($"{screen}: a janela entra no HUD de cima ({all.yMin:0})");
            Rect bar = _root.Q("bar-cidade").worldBound;
            if (all.yMax > bar.yMin + 1f) wrong.Add($"{screen}: a janela cobre a barra ({all.yMax:0} e {bar.yMin:0})");
            ScrollView body = of == null ? Get<ScrollView>("_windowBody") : GameUI.Instance.PainelDoMenu.Rolagem;
            if (!scrolls && body.contentContainer.layout.height > body.contentViewport.layout.height + 1.5f)
                wrong.Add($"{screen}: a janela inteira rola ({body.contentContainer.layout.height:0} em {body.contentViewport.layout.height:0})");
        }

        protected static Texture2D Read(RenderTexture from)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = from;
            var image = new Texture2D(from.width, from.height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
            image.Apply();
            RenderTexture.active = before;
            return image;
        }

        protected IEnumerator Capture(string name)
        {
            yield return Frames(5);
            Texture2D scene = Read(_scene), ui = Read(_ui);
            Color[] a = scene.GetPixels(), b = ui.GetPixels();
            for (int i = 0; i < a.Length; i++) a[i] = Color.Lerp(a[i], new Color(b[i].r, b[i].g, b[i].b, 1f), b[i].a);
            scene.SetPixels(a);
            scene.Apply();
            string dir = System.Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), scene.EncodeToPNG());
            Object.Destroy(scene);
            Object.Destroy(ui);
        }

        /// <summary>A tela se refaz sozinha: um elemento que acabou de entrar ainda não tem medida (NaN) até o fim do
        /// quadro. Espera todos terem a deles, para a conferência olhar o que o jogador vê.</summary>
        protected static IEnumerator Measured(VisualElement of)
        {
            for (int i = 0; i < 20; i++)
            {
                bool missing = false;
                of.Query<TextElement>().ForEach(l => missing |= float.IsNaN(l.layout.width) || float.IsNaN(l.worldBound.width));
                if (!missing) yield break;
                yield return null;
            }
        }

        /// <summary>Um menu aberto sobre a barra (e o cartão acima dele): a conferência e a captura.</summary>
        protected IEnumerator MenuShot(string name, List<string> wrong, bool scrolls = false)
        {
            yield return Frames(6);
            yield return Measured(GameUI.Instance.PainelDoMenu);
            int before = wrong.Count;
            NothingCut(name, wrong, scrolls, GameUI.Instance.PainelDoMenu);
            VisualElement above = _root.Q("menu-acima");
            if (above != null && above.childCount > 0) NothingCut(name + " (acima)", wrong, scrolls, above);
            for (int i = before; i < wrong.Count; i++) Debug.Log("[telas] " + wrong[i]);
            yield return Capture(name);
        }

        protected IEnumerator Shot(string name, List<string> wrong, bool scrolls = false)
        {
            yield return Frames(6);
            yield return Measured(Get<VisualElement>("_window"));
            int before = wrong.Count;
            NothingCut(name, wrong, scrolls);
            for (int i = before; i < wrong.Count; i++) Debug.Log("[telas] " + wrong[i]);
            yield return Capture(name);
        }
    }
}
