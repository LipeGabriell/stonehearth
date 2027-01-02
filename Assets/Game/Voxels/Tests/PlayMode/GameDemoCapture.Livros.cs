using System;
using System.Collections;
using System.IO;
using System.Linq;
using Hearth.Client;
using Hearth.Village;
using NUnit.Framework;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    public partial class GameDemoCapture
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator LivrosDeSalvamento()
        {
            string root = Environment.GetEnvironmentVariable("HEARTH_TEST_SAVE_ROOT");
            Assert.IsNotEmpty(root, "A rodada precisa de uma pasta descartável.");
            Assert.IsFalse(Directory.Exists(root), "Use uma pasta exclusiva para esta rodada.");
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            GameBootstrap.AutoStartSeed = null;
            for (int i = 0; i < 12; i++) yield return null;
            GameBootstrap.CurrentName = "Pedra Mansa";
            Assert.IsTrue(GameBootstrap.Save());
            Assert.IsTrue(GameBootstrap.Save(auto: true));
            Assert.IsTrue(GameBootstrap.Save(auto: true));
            for (int i = 0; i < 4; i++) yield return null;
            BindBookCapture();
            string other = SaveSlots.Save(World.DefaultGameObjectInjectionWorld.EntityManager, root, "Vila do Rio");
            SaveSlots.SaveAuto(World.DefaultGameObjectInjectionWorld.EntityManager, root, "Vila do Rio");
            var versions = SaveSlots.Versions(root, "Pedra Mansa");
            Assert.AreEqual(3, versions.Count);
            Assert.AreEqual(2, versions.Count(s => s.Auto));
            Assert.AreEqual(2, SaveSlots.Versions(root, "Vila do Rio").Count);
            string manual = versions.First(s => !s.Auto).Folder;
            Assert.IsTrue(File.Exists(Path.Combine(manual, SaveSlots.ThumbFile)));
            File.Delete(Path.Combine(versions.First(s => s.Auto).Folder, SaveSlots.ThumbFile));

            GameUI.Instance.TogglePause();
            BookClick(name: "pausa-acao-versões");
            Assert.AreEqual(3, BooksRoot().Q<ScrollView>("lista-versoes").contentContainer.Children().OfType<Button>().Count());
            BookClick("Automático");
            Assert.IsTrue(BooksRoot().Q("previa-versao").Query<Label>().ToList().Any(label => label.text == "Sem miniatura"));
            BookClick("Manual");
            Assert.IsTrue(BooksRoot().Q("previa-versao").Query<Image>().ToList().Any(image => image.image != null), "O salvamento manual tem uma miniatura da vila.");
            yield return Capture("versoes-pausa.png");
            BookClick("Carregar");
            BookClick("Cancelar");
            Assert.IsTrue(GameBootstrap.Playing && GameUI.Instance.Paused);
            BookClick("‹  Voltar");

            BookClick(name: "pausa-acao-como-jogar");
            Assert.IsNotNull(BooksRoot().Q("guia-da-vila"));
            yield return Capture("guia.png");
            BookClick("‹  Voltar");
            BookClick(name: "pausa-acao-atalhos");
            yield return Capture("atalhos.png");
            string originalBindings = KeyBindings.Map.Save();
            yield return TrocarAtalhoDaCidade();
            BookClick("‹  Voltar");
            Assert.AreEqual(originalBindings, KeyBindings.Map.Save(), "Voltar descarta o rascunho.");

            string original = File.ReadAllText(Path.Combine(manual, "colony.json"));
            BookClick(name: "pausa-acao-salvar-como…");
            BooksRoot().Q<TypeBox>().value = "Pédra Mansa";
            BookClick("Salvar");
            yield return Capture("substituir.png");
            BookClick("Editar nome");
            Assert.AreEqual("Pédra Mansa", BooksRoot().Q<TypeBox>().value);
            Assert.AreEqual(original, File.ReadAllText(Path.Combine(manual, "colony.json")));
            BookClick("Salvar");
            BookClick("Substituir");
            Assert.AreEqual("Pedra Mansa", GameBootstrap.CurrentName);
            Assert.AreEqual(3, SaveSlots.Versions(root, "Pedra Mansa").Count);

            string obstruction = Path.Combine(root, "arquivo-em-vez-de-pasta");
            File.WriteAllText(obstruction, "falha de teste");
            try
            {
                Environment.SetEnvironmentVariable("HEARTH_TEST_SAVE_ROOT", obstruction);
                BookClick(name: "pausa-acao-salvar-e-ir-ao-menu");
                yield return Capture("falha-salvar.png");
                BookClick("Tentar novamente");
                Assert.IsTrue(GameBootstrap.Playing && GameUI.Instance.Paused);
                BookClick("‹  Voltar à pausa");
                Assert.IsNotNull(BooksRoot().Q<Button>("pausa-acao-salvar-e-ir-ao-menu"));
                BookClick(name: "pausa-acao-salvar-e-ir-ao-menu");
            }
            finally { Environment.SetEnvironmentVariable("HEARTH_TEST_SAVE_ROOT", root); }

            BookClick("Salvar como…");
            BooksRoot().Q<TypeBox>().value = "Pedra Serena";
            BookClick("Salvar");
            for (int i = 0; i < 24; i++) yield return null;
            Assert.IsFalse(GameBootstrap.Playing);
            Assert.IsTrue(SaveSlots.Newest(root, "Pedra Serena").HasValue);
            Assert.IsTrue(GameSave.Exists(manual));
            Assert.IsTrue(GameSave.Exists(other));
            BindBookCapture();

            BookClick("Mundos");
            Button trash = BooksRoot().Query<Button>().ToList().First(button => button.tooltip == "Excluir mundo");
            SubmitBook(trash);
            Button confirm = BooksRoot().Query<Button>().ToList().First(button => button.text == "Excluir mundo");
            Assert.IsFalse(confirm.enabledInHierarchy, "O clique duplo ainda não pode confirmar.");
            yield return Capture("confirmar-exclusao.png");
            BookClick("‹  Cancelar");
            Assert.IsTrue(GameSave.Exists(manual));
            Assert.IsTrue(GameSave.Exists(other));
            ContextualWorlds();

            BookClick("Versões");
            BookClick("Manual");
            yield return Capture("versoes-mundos.png");
            BookClick("Automático");
            BookClick("Carregar");
            for (int i = 0; i < 300 && GameUI.Instance.WorldGenTitle != "Arrumando a vila…"; i++) yield return null;
            yield return Capture("livro-viagem.png");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "Abriu o salvamento automático pelo livro.");
            Assert.AreEqual("Pedra Mansa", GameBootstrap.CurrentName);

            GameBootstrap.OpenVersion(manual);
            yield return null;
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "O salvamento manual também restaura a vila.");

            // Corrupt only the test manual version and exercise the actual menu return.
            File.WriteAllText(Path.Combine(manual, "colony.json"), "{");
            GameBootstrap.OpenVersion(manual);
            for (int i = 0; i < 24; i++) yield return null;
            BindBookCapture();
            Assert.IsFalse(GameBootstrap.Playing);
            yield return Capture("livro-erro.png");
            BookClick("‹  Voltar ao menu");
            for (int i = 0; i < 24; i++) yield return null;
            BookClick("Mundos");
            ContextualWorlds();
            trash = BooksRoot().Query<Button>().ToList().First(button => button.tooltip == "Excluir mundo");
            SubmitBook(trash);
            // O botao libera 350 ms depois de a janela aparecer; num quadro lento, meio segundo fixo nao bastava.
            confirm = BooksRoot().Query<Button>().ToList().First(button => button.text == "Excluir mundo");
            for (float limit = Time.realtimeSinceStartup + 30f; !confirm.enabledInHierarchy && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.IsTrue(confirm.enabledInHierarchy, "O botao de excluir libera sozinho.");
            BookClick("Excluir mundo");
            Assert.IsEmpty(SaveSlots.Versions(root, "Pedra Mansa"));
            Assert.IsTrue(GameSave.Exists(other));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator AtalhoAplicadoNoGuia()
        {
            RequireIsolatedPreferences();
            Assert.AreEqual("I", KeyBindings.Map.Get(GameAction.City));
            Assert.AreEqual("C", KeyBindings.Map.Get(GameAction.Citizens));
            yield return OpenShortcutBook();
            yield return TrocarAtalhoDaCidade();

            BookClick("Aplicar");
            Assert.AreEqual("C", KeyBindings.Map.Get(GameAction.City));
            Assert.AreEqual("I", KeyBindings.Map.Get(GameAction.Citizens));
            Assert.IsTrue(BooksRoot().Query<Label>().ToList().Any(label => label.text == "Alterações aplicadas."));
            yield return Capture("atalho-aplicado.png");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator AtalhoCarregadoAposReiniciar()
        {
            RequireIsolatedPreferences();
            // This case runs in a new Unity process using the same disposable product name.
            Assert.AreEqual("C", KeyBindings.Map.Get(GameAction.City));
            Assert.AreEqual("I", KeyBindings.Map.Get(GameAction.Citizens));
            yield return OpenShortcutBook();
            AssertBookKey("Cidade", "C");
            AssertBookKey("Moradores", "I");
            yield return Capture("atalho-apos-reiniciar.png");
        }

        static void RequireIsolatedPreferences()
        {
            string product = Environment.GetEnvironmentVariable("HEARTH_TEST_PREFS_PRODUCT");
            Assert.IsNotEmpty(product);
            Assert.That(product, Does.StartWith("aconchego-teste-atalhos-"));
            Assert.AreEqual(product, Application.productName, "PlayerPrefs deve usar o perfil descartável.");
            Assert.IsNotEmpty(Environment.GetEnvironmentVariable("HEARTH_TEST_SAVE_ROOT"));
        }

        IEnumerator OpenShortcutBook()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            GameBootstrap.AutoStartSeed = null;
            BindBookCapture();
            GameUI.Instance.TogglePause();
            BookClick(name: "pausa-acao-atalhos");
        }

        static void AssertBookKey(string action, string key)
        {
            var guide = BooksRoot().Q("guia-da-vila");
            Label row = guide.Query<Label>().ToList().Find(label => label.text == action);
            Assert.IsNotNull(row, action);
            Assert.IsTrue(row.parent.Children().OfType<Label>().Any(label => label.text == key), $"{action}: {key}");
        }

        static IEnumerator TrocarAtalhoDaCidade()
        {
            var key = (Key)Enum.Parse(typeof(Key), KeyBindings.Map.Get(GameAction.Citizens));
            var background = InputSystem.settings.backgroundBehavior;
            var editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                BookClick("Trocar");
                Assert.IsTrue(GameUI.Instance.Rebinding);
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return null;
                yield return null;
                Assert.IsTrue(BooksRoot().Query<Label>().ToList().Any(label => label.text.Contains("era de “Moradores”")));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            }
        }

        static void ContextualWorlds()
        {
            // A vila com mais versões pode ficar em outra página. Coloque-a na primeira para a captura.
            SaveSlots.SetSlot(SaveSlots.Root, 0, "Pedra Mansa");
            typeof(GameBootstrap).GetMethod("ShowWorlds", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).Invoke(GameBootstrap.Instance, null);
        }

        void BindBookCapture()
        {
            _scene ??= new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _ui ??= new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
        }

        static VisualElement BooksRoot() => GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;

        static void BookClick(string text = null, string name = null)
        {
            Button button = name == null ? BooksRoot().Query<Button>().ToList().Find(b => b.text == text) : BooksRoot().Q<Button>(name);
            Assert.IsNotNull(button, text ?? name);
            SubmitBook(button);
        }

        static void SubmitBook(Button button)
        {
            using var press = NavigationSubmitEvent.GetPooled();
            press.target = button;
            button.SendEvent(press);
        }
    }
}

