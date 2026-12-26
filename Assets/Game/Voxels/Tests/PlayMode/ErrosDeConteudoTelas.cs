using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// Os erros da seção 6 de BASE-6 que aparecem na tela, no jogo de verdade, com as capturas das telas
    /// mudadas. Junta tudo o que está errado antes de falhar: um erro não esconde o outro. Só usa o que
    /// já existia antes dos consertos.
    /// </summary>
    public class ErrosDeConteudoTelas
    {
        RenderTexture _scene, _ui;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.AutoStartSeed = null;
            Time.captureFramerate = 0;
            if (_scene != null) _scene.Release();
            if (_ui != null) _ui.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        static Texture2D Read(RenderTexture from)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = from;
            var image = new Texture2D(from.width, from.height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
            image.Apply();
            RenderTexture.active = before;
            return image;
        }

        IEnumerator Capture(string name)
        {
            for (int i = 0; i < 6; i++) yield return null;
            Texture2D scene = Read(_scene), ui = Read(_ui);
            Color[] a = scene.GetPixels(), b = ui.GetPixels();
            for (int i = 0; i < a.Length; i++) a[i] = Color.Lerp(a[i], new Color(b[i].r, b[i].g, b[i].b, 1f), b[i].a);
            scene.SetPixels(a);
            scene.Apply();
            string dir = System.Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name), scene.EncodeToPNG());
            Object.Destroy(scene);
            Object.Destroy(ui);
        }

        static IEnumerator Seconds(float s) { for (float end = Time.unscaledTime + s; Time.unscaledTime < end;) yield return null; }

        static bool Shows(VisualElement root, string text) => root.Query<TextElement>().Where(l => l.text != null && l.text.Contains(text)).First() != null;

        static Button ButtonOf(VisualElement root, string text) => root.Query<Button>().Where(b => b.text == text || b.Query<TextElement>().Where(l => l.text == text).First() != null).First();

        static void Click(VisualElement e)
        {
            using var click = new NavigationSubmitEvent { target = e };
            e.SendEvent(click);
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator TheScreensThatWereWrong()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "o jogo começou");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            typeof(GameUI).GetMethod("SetSpeed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(GameUI.Instance, new object[] { 0f });
            for (int i = 0; i < 20; i++) yield return null;
            VisualElement root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            var wrong = new List<string>();

            // ---------------- E9: a janela do armazém e o estoque da Cidade com os mesmos grupos
            Entity pile;
            using (var q = em.CreateEntityQuery(typeof(Stockpile)))
            using (var piles = q.ToEntityArray(Allocator.Temp)) pile = piles[0];
            foreach (Item item in new[] { Item.ClayBrick, Item.Crossbow, Item.FurCoat, Item.HealingPotion, Item.SkyIronBar, Item.Relic, Item.Leather, Item.Vase })
                StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), item, 1);
            for (int i = 0; i < 10; i++) yield return null;
            GameUI.Instance.OpenStorage(pile);
            GameUI.Instance.SendMessage("ShowStorageItems");
            for (int i = 0; i < 10; i++) yield return null;
            var kinds = new List<string>();
            foreach (string k in new[] { "Comida", "Madeira", "Madeira e plantas", "Materiais", "Pedra e minério", "Pedra e metal", "Tecido e couro", "Ferramentas", "Ferramentas e armas", "Roupas e armaduras", "Poções e ingredientes", "Móveis", "Móveis e objetos", "Outros" })
                if (ButtonOf(root, k) != null) kinds.Add(k);
            yield return Capture("armazem.png");
            GameUI.Instance.CloseWindow();
            GameUI.Instance.OpenWindow("cidade", "Estoque");
            for (int i = 0; i < 10; i++) yield return null;
            if (kinds.Count == 0) wrong.Add("E9: nenhum grupo na janela do armazém");
            foreach (string k in kinds)
                if (root.Query<Label>().Where(l => l.text == k).First() == null) wrong.Add($"E9: o grupo \"{k}\" do armazém não existe no estoque da Cidade");
            yield return Capture("cidade-estoque.png");
            GameUI.Instance.CloseWindow();

            // ---------------- E4: a ficha de quem tem podridão, febre e resfriado
            Entity sick;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp)) sick = all[0];
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            foreach (IllnessKind kind in new[] { IllnessKind.Rot, IllnessKind.Fever, IllnessKind.Cold })
            {
                Illness ill = kind == IllnessKind.Cold ? Colds.Cold(em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds) : Colds.Fever(day);
                ill.Kind = kind;
                if (em.HasComponent<Illness>(sick)) em.SetComponentData(sick, ill); else em.AddComponentData(sick, ill);
                GameUI.Instance.OpenSheet(sick);
                GameUI.Instance.SendMessage("ShowSheetTab", "Agora");
                for (int i = 0; i < 10; i++) yield return null;
                VisualElement strip = root.Q("sheet-illness");
                string name = kind == IllnessKind.Rot ? "Podridão" : kind == IllnessKind.Fever ? "Febre" : "Resfriado";
                if (strip == null) wrong.Add($"E4: sem a faixa da doença ({name})");
                else
                {
                    if (!Shows(strip, name)) wrong.Add($"E4: a faixa de quem tem {name} diz outra doença");
                    if (kind != IllnessKind.Cold && Shows(strip, "passa em")) wrong.Add($"E4: a {name} não passa sozinha");
                    if (kind != IllnessKind.Cold && !Shows(strip, "dia 1")) wrong.Add($"E4: a {name} sem o dia em que está");
                }
                yield return Capture($"ficha-{kind.ToString().ToLowerInvariant()}.png");
            }
            em.RemoveComponent<Illness>(sick);
            GameUI.Instance.CloseWindow();

            // ---------------- os avisos do canto depois de quarenta linhas
            for (int i = 0; i < 60; i++) ColonyLog.Post(em, $"Linha {i} do diário.");
            for (int i = 0; i < 5; i++) yield return null;
            ColonyLog.Post(em, "Um aviso depois de sessenta linhas.");
            yield return Seconds(1f);
            if (!Shows(root, "Um aviso depois de sessenta linhas.")) wrong.Add("Avisos: depois de 40 linhas, o canto não mostra mais nada");
            yield return Capture("avisos.png");

            // ---------------- a janela refeita guarda a confirmação pedida
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chest, banner + new int3(3, 0, -3), 0, out Entity chest, built: true, check: false));
            for (int i = 0; i < 10; i++) yield return null;
            GameUI.Instance.OpenStorage(chest);
            for (int i = 0; i < 5; i++) yield return null;
            Button remove = ButtonOf(root, "Excluir");
            if (remove == null) wrong.Add("Janela: sem o botão Excluir");
            else
            {
                Click(remove);
                for (int i = 0; i < 3; i++) yield return null;
                if (ButtonOf(root, "Excluir sem recuperar") == null) wrong.Add("Janela: Excluir não pede confirmação");
                yield return Seconds(3f);
                if (ButtonOf(root, "Excluir sem recuperar") == null) wrong.Add("Janela: a confirmação de excluir sumiu quando a janela se refez");
                yield return Capture("confirmar-excluir.png");
            }
            // Com o botão do mouse apertado dentro dela, a janela espera.
            GameUI.Instance.CloseWindow();
            GameUI.Instance.OpenStorage(chest);
            for (int i = 0; i < 5; i++) yield return null;
            Button held = ButtonOf(root, "Mover");
            if (held != null)
            {
                using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = held.worldBound.center }))
                {
                    down.target = held;
                    held.SendEvent(down);
                }
                yield return Seconds(3f);
                if (held.panel == null) wrong.Add("Janela: refeita com o botão do mouse apertado, o que estava na mão some");
                using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = new Vector2(2, 2) }))
                {
                    up.target = held;
                    held.SendEvent(up);
                }
            }
            GameUI.Instance.CloseWindow();

            // ---------------- E8: o lampião de cristal acende
            int3 spot = banner + new int3(-5, 0, 4);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.CrystalLamp, spot, 0, out _, built: true, check: false));
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            time.Seconds = System.Math.Floor(time.Seconds / WorldTime.DayLength) * WorldTime.DayLength + 23.0 / 24.0 * WorldTime.DayLength;
            em.SetComponentData(Colony.Ensure(em), time);
            for (int i = 0; i < 30; i++) yield return null;
            bool lit = false;
            foreach (Light l in Resources.FindObjectsOfTypeAll<Light>()) // as luzes do jogo são DontSave: a busca comum não as vê
                lit |= l.type == LightType.Point && l.enabled && l.intensity > 0.3f && Vector3.Distance(l.transform.position, new Vector3(spot.x + 0.5f, spot.y + 1.2f, spot.z + 0.5f)) < 1.5f;
            if (!lit) wrong.Add("E8: o lampião de cristal não acende luz na tela");
            yield return Capture("lampiao-de-cristal.png");

            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }
    }
}
