using System;
using System.Collections;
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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>The real game played with the mouse: zones dragged, joined and taken away, trees and
    /// animals clicked. Saves pictures where HEARTH_CAPTURE_DIR says.</summary>
    public class ZoneMouseTests
    {
        Mouse _mouse;
        Keyboard _keyboard;
        Camera _cam;
        CameraRig _rig;
        EntityManager _em;
        InputSettings.BackgroundBehavior _background;
#if UNITY_EDITOR
        InputSettings.EditorInputBehaviorInPlayMode _editorInput;
#endif

        static World Game => World.DefaultGameObjectInjectionWorld;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
            GameBootstrap.AutoStartSeed = null;
            InputSystem.settings.backgroundBehavior = _background;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
#endif
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        static T Private<T>(object of, string field) =>
            (T)of.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(of);

        static string Window => Private<string>(GameUI.Instance, "_windowKind");

        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        IEnumerator Point(Vector3 world, bool down)
        {
            Vector3 at = _cam.WorldToScreenPoint(world);
            var state = new MouseState { position = new Vector2(at.x, at.y) };
            InputSystem.QueueStateEvent(_mouse, down ? state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left) : state);
            yield return Frames(2);
        }

        IEnumerator LookAt(Vector3 at, float distance, float pitch = 55f)
        {
            _rig.JumpTo(at);
            _rig.SetView(20f, pitch, distance);
            yield return Frames(60);
        }

        IEnumerator Click(Vector3 world)
        {
            yield return Point(world, false);
            yield return Frames(3);
            yield return Point(world, true);
            yield return Point(world, false);
        }

        IEnumerator Drag(Tool tool, int3 from, int3 to)
        {
            ToolController.Instance.SetTool(tool);
            yield return Point(Top(from), false);
            yield return Point(Top(from), true);
            yield return Point(Top(to), true);
            yield return Point(Top(to), false);
        }

        /// <summary>The middle of the ground's top under a cell.</summary>
        static Vector3 Top(int3 cell) => new Vector3(cell.x + 0.5f, cell.y, cell.z + 0.5f);

        IEnumerator Picture(string name)
        {
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) yield break;
            var scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            var ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            _cam.targetTexture = scene;
            GameUI.Instance.RenderTo(ui);
            yield return Frames(6);
            Texture2D a = Read(scene), b = Read(ui);
            Color[] pixels = a.GetPixels(), over = b.GetPixels();
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.Lerp(pixels[i], new Color(over[i].r, over[i].g, over[i].b, 1f), over[i].a);
            a.SetPixels(pixels);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name), a.EncodeToPNG());
            _cam.targetTexture = null;
            GameUI.Instance.RenderTo(null);
            yield return Frames(3);
            scene.Release();
            ui.Release();
        }

        static Texture2D Read(RenderTexture from)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = from;
            var t = new Texture2D(from.width, from.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
            t.Apply();
            RenderTexture.active = before;
            return t;
        }

        /// <summary>Level, free ground of a size near the banner.</summary>
        int3 FreeGround(int3 banner, int2 size)
        {
            for (int r = 8; r < 40; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                for (int dy = -4; dy <= 4; dy++)
                {
                    int3 min = banner + new int3(dx, dy, dz);
                    if (Array.TrueForAll(Zones.Free(_em, min, size), free => free)) return min;
                }
            }
            Assert.Fail("no level ground near the banner");
            return default;
        }

        int Count<T>() where T : unmanaged, IComponentData
        {
            using var q = _em.CreateEntityQuery(typeof(T));
            return q.CalculateEntityCount();
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator DraftHandles_MoveTurnAndUndo()
        {
            _background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            _em = Game.EntityManager;
            _cam = Camera.main;
            _rig = _cam.GetComponent<CameraRig>();
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Colony.SetClock(_em, new ColonyClock { TimeScale = 0f });
            var ground = FreeGround(banner, new int2(8, 8));
            yield return LookAt(Top(ground + new int3(4, 0, 4)), 30f);
            ConstructionApi.Drafting = true;
            Entity site;
            var room = RoomSpec.Cottage(ground + new int3(1,0,1));
            room.Size = new int2(5,6);
            try { Assert.IsTrue(ConstructionApi.SubmitRoom(_em, room, out site).Ok); }
            finally { ConstructionApi.Drafting = false; }
            var ui = GameUI.Instance;
            ui.GetType().GetMethod("OpenSubmenu", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(ui, new object[] { "construir" });
            yield return Frames(5);
            var menu = Private<VisualElement>(ui, "_submenu").Q<VisualElement>("construction-menu");
            Assert.IsNotNull(menu);
            Assert.GreaterOrEqual(menu.worldBound.xMin, 0f);
            Assert.LessOrEqual(menu.worldBound.xMax, menu.panel.visualTree.worldBound.xMax + 1f);
            yield return Picture("construction.png");
            ui.GetType().GetMethod("CloseSubmenu", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(ui, null);
            GameUI.Instance.OpenSite(site);
            yield return Frames(5);
            var handles = Private<VisualElement>(GameUI.Instance, "_draftHandles");
            Assert.AreEqual(DisplayStyle.Flex, handles.resolvedStyle.display);
            yield return Picture("draft.png");
            IEnumerator Press(Button button)
            {
                using (var evt = NavigationSubmitEvent.GetPooled())
                {
                    evt.target = button;
                    button.SendEvent(evt);
                }
                yield return Frames(6);
            }
            var up = Private<Button[]>(GameUI.Instance, "_handles")[3];
            Vector2 start = up.worldBound.center;
            void Pointer(EventType kind, Vector2 pos)
            {
                var source = new Event { type = kind, mousePosition = pos, button = 0 };
                using EventBase evt = kind == EventType.MouseDown ? PointerDownEvent.GetPooled(source)
                    : kind == EventType.MouseDrag ? PointerMoveEvent.GetPooled(source) : PointerUpEvent.GetPooled(source);
                evt.target = up;
                up.SendEvent(evt);
            }
            Pointer(EventType.MouseDown, start);
            Assert.IsTrue(GameUI.Instance.DraggingDraft);
            float scale = Private<Vector2>(GameUI.Instance, "_blocksPerPoint").magnitude;
            Vector2 end = start - Vector2.up * (2 / scale); // Panel Y increases downwards.
            Pointer(EventType.MouseDrag, end);
            Assert.AreEqual(2, GameUI.Instance.DraftOffset(site).y);
            Assert.AreEqual(room.Corner, _em.GetComponentData<BuildingSpec>(site).Room.Corner);
            Pointer(EventType.MouseUp, end);
            Assert.IsFalse(GameUI.Instance.DraggingDraft);
            Assert.AreEqual(room.Corner.y + 2, _em.GetComponentData<BuildingSpec>(site).Room.Corner.y, ToolController.Instance.Message);
            ToolController.Instance.UndoDraft();
            Assert.AreEqual(room.Corner, _em.GetComponentData<BuildingSpec>(site).Room.Corner);
            Pointer(EventType.MouseDown, start);
            Pointer(EventType.MouseDrag, end);
            GameUI.Instance.CancelDraftDrag();
            Pointer(EventType.MouseUp, end);
            Assert.AreEqual(room.Corner, _em.GetComponentData<BuildingSpec>(site).Room.Corner);
            yield return Press(up);
            Assert.AreEqual(room.Corner.y + 1, _em.GetComponentData<BuildingSpec>(site).Room.Corner.y, ToolController.Instance.Message);
            yield return Press(handles.Q<Button>("turn-plus"));
            Assert.AreEqual(room.Size.yx, _em.GetComponentData<BuildingSpec>(site).Room.Size);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.LeftCtrl, Key.Z));
            yield return Frames(2);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return Frames(2);
            Assert.AreEqual(room.Size, _em.GetComponentData<BuildingSpec>(site).Room.Size);
            GameUI.Instance.CloseWindow();
            yield return Frames(2);
            Assert.AreEqual(DisplayStyle.None, handles.resolvedStyle.display);

            using var residents = _em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var people = residents.ToEntityArray(Allocator.Persistent);
            Entity victim = people[0];
            var who = _em.GetComponentData<Villager>(victim);
            who.Stats.Spirit = 6;
            who.Profession = Profession.Guard; // só quem luta encara a ameaça (Defense.FacesThreat)
            _em.SetComponentData(victim, who);
            Entity colony = Colony.Ensure(_em);
            Colony.SetClock(_em, new ColonyClock { TimeScale = 2f });
            double now = _em.GetComponentData<WorldTime>(colony).Seconds;
            Defense.WarnVictim(_em, victim, (float3)banner, "um lobo", now);
            yield return Frames(4);
            var card = Private<VisualElement>(GameUI.Instance, "_dangerCard");
            Assert.IsNotNull(card?.panel);
            Assert.AreEqual(0f, _em.GetComponentData<ColonyClock>(colony).TimeScale);
            foreach (var action in card.Query<Button>().ToList())
                Assert.LessOrEqual(action.worldBound.xMax, card.worldBound.xMax);
            yield return Picture("perigo.png");
            var guard = card.Q<Button>("guard-victim");
            Assert.IsNotNull(guard);
            yield return Press(guard);
            Assert.AreEqual(2f, _em.GetComponentData<ColonyClock>(colony).TimeScale);
            Assert.AreEqual(0.5f, Defense.Exposure(_em, victim, now + 1));
            Assert.AreEqual(1f, Defense.Exposure(_em, victim, now + 12));
            Assert.IsNull(card.panel);
        }

        /// <summary>Interface lote 8, com o mouse: o cercado puxado com Shift (com o custo antes de soltar), o pasto de
        /// gado que pega o cercado inteiro com um clique, e o cursor que diz por que não dá.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Fences_AndPastures_TheCursorSaysItBeforeTheClick()
        {
            LogAssert.ignoreFailingMessages = true;
            _background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            _mouse = InputSystem.AddDevice<Mouse>();
            _mouse.MakeCurrent();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _keyboard.MakeCurrent();
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            _em = Game.EntityManager;
            _cam = Camera.main;
            _rig = _cam.GetComponent<CameraRig>();
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Colony.SetClock(_em, new ColonyClock { TimeScale = 0f });
            ToolController tools = ToolController.Instance;
            int3 ground = FreeGround(banner, new int2(12, 12));
            yield return LookAt(Top(ground + new int3(6, 0, 6)), 34f);

            // Shift e arrastar: 8 × 8 de cerca, 6 × 6 dentro. O custo e o que cabe antes de soltar.
            tools.PlaceKind = PartKind.Fence;
            tools.Orientation = 0;
            tools.SetTool(Tool.Place);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.LeftShift));
            yield return Point(Top(ground), false);
            yield return Point(Top(ground), true);
            yield return Point(Top(ground + new int3(7, 0, 7)), true);
            yield return Frames(3);
            StringAssert.Contains(ItemCatalog.CountName(ObjectCosts.For(PartKind.Fence).Cost1, 28 * ObjectCosts.For(PartKind.Fence).Need1), tools.Note, "o custo das 28 peças");
            StringAssert.Contains("6 × 6", tools.Note);
            yield return Picture("cerca-shift.png");
            yield return Point(Top(ground + new int3(7, 0, 7)), false);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return Frames(3);
            int fences = 0;
            using (var q = _em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var parts = q.ToComponentDataArray<MechanicalPart>(Allocator.Temp))
                foreach (MechanicalPart p in parts) if (p.Kind == PartKind.Fence) fences++;
            Assert.AreEqual(28, fences, "a cerca em volta do retângulo");

            // Gado: pequeno demais e em cima da cerca, o cursor diz; um clique dentro pega o cercado inteiro.
            tools.PastureKind = AnimalKind.Cattle;
            tools.SetTool(Tool.Pasture);
            int3 free = ground + new int3(9, 0, 1);
            yield return Point(Top(free), false);
            yield return Point(Top(free), true);
            yield return Point(Top(free + new int3(2, 0, 2)), true);
            yield return Frames(3);
            Assert.IsTrue(tools.NoteBad, tools.Note);
            StringAssert.Contains("4 × 4", tools.Note, "o gado precisa de 4 de lado");
            yield return Point(Top(free + new int3(2, 0, 2)), false);
            Assert.AreEqual(0, Count<Hearth.Village.Pen>(), "pequeno demais não vira pasto");
            yield return Point(Top(ground), false);
            yield return Frames(3);
            Assert.IsTrue(tools.NoteBad, "em cima da cerca não dá: " + tools.Note);
            yield return Point(Top(ground + new int3(3, 0, 3)), false);
            yield return Frames(3);
            Assert.IsFalse(tools.NoteBad, tools.Note);
            StringAssert.Contains("6 × 6", tools.Note);
            StringAssert.Contains("3 bovinos", tools.Note);
            yield return Picture("pasto-cercado.png");
            yield return Point(Top(ground + new int3(3, 0, 3)), true);
            yield return Point(Top(ground + new int3(3, 0, 3)), false);
            yield return Frames(3);
            using (var q = _em.CreateEntityQuery(typeof(Hearth.Village.Pen)))
            {
                Assert.AreEqual(1, q.CalculateEntityCount(), tools.Message);
                Hearth.Village.Pen p = q.GetSingleton<Hearth.Village.Pen>();
                Assert.AreEqual(AnimalKind.Cattle, p.Kind);
                Assert.AreEqual(new int2(6, 6), p.Size, "o cercado inteiro");
                Assert.AreEqual((ground + new int3(1, 0, 1)).xz, p.Min.xz);
            }

            // O estoque de um tipo só, e a conta do estoque enquanto se arrasta.
            tools.StockKind = ItemKind.Food;
            tools.SetTool(Tool.Stockpile);
            int3 store = ground + new int3(9, 0, 6);
            int piles = Count<Stockpile>();
            yield return Point(Top(store), false);
            yield return Point(Top(store), true);
            yield return Point(Top(store + new int3(1, 0, 2)), true);
            yield return Frames(3);
            StringAssert.Contains("120 itens", tools.Note);
            yield return Point(Top(store + new int3(1, 0, 2)), false);
            yield return Frames(3);
            Assert.AreEqual(piles + 1, Count<Stockpile>(), tools.Message);
            Stockpile made = _em.GetComponentData<Stockpile>(Zones.StockpileAt(_em, store));
            Assert.IsTrue(made.Accepts(Item.Bread));
            Assert.IsFalse(made.Accepts(Item.Log), "só comida");
            tools.StockKind = null;

            // Uma peça que não cabe: o motivo antes do clique; numa que cabe, o custo.
            tools.PlaceKind = PartKind.Workbench;
            tools.SetTool(Tool.Place);
            yield return Point(Top(ground), false);
            yield return Frames(3);
            Assert.IsTrue(tools.NoteBad, "em cima da cerca: " + tools.Note);
            yield return Point(Top(ground + new int3(10, 0, 10)), false);
            yield return Frames(3);
            Assert.IsFalse(tools.NoteBad, tools.Note);
            StringAssert.Contains("tem", tools.Note, "o custo e o que há");

            // O cômodo e o piso: a conta enquanto se arrasta.
            tools.HouseStoreys = 1;
            tools.SetTool(Tool.Floor);
            yield return Point(Top(free), false);
            yield return Point(Top(free), true);
            yield return Point(Top(free + new int3(2, 0, 3)), true);
            yield return Frames(3);
            Assert.IsFalse(tools.NoteBad, tools.Note);
            StringAssert.Contains("tem", tools.Note);
            yield return Picture("piso-custo.png");
            tools.SetTool(Tool.Select);
            yield return Point(Top(free + new int3(2, 0, 3)), false);
            Assert.AreEqual("", tools.Note, "sem ferramenta, sem nota");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheMouse_MakesJoinsAndRemovesZones_AndOpensTreesAndAnimals()
        {
            LogAssert.ignoreFailingMessages = true; // the item numbers have a gap that ItemCatalog reports
            _background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            _mouse = InputSystem.AddDevice<Mouse>();
            _mouse.MakeCurrent();
            if (Keyboard.current == null) _keyboard = InputSystem.AddDevice<Keyboard>(); // none in batch mode
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            _em = Game.EntityManager;
            _cam = Camera.main;
            _rig = _cam.GetComponent<CameraRig>();
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Colony.SetClock(_em, new ColonyClock { TimeScale = 0f });

            // A pasture, with no fence.
            int3 ground = FreeGround(banner, new int2(8, 8));
            yield return LookAt(Top(ground + new int3(4, 0, 4)), 30f);
            yield return Drag(Tool.Pasture, ground, ground + new int3(7, 0, 7));
            Assert.AreEqual(1, Count<Hearth.Village.Pen>(), ToolController.Instance.Message);
            Assert.AreEqual(0, Count<Animal>(), "EXTRA-7: o pasto nasce vazio");
            using (var q = _em.CreateEntityQuery(typeof(Hearth.Village.Pen))) Pens.Add(_em, q.GetSingletonEntity(), AnimalKind.Sheep, 11u);
            ToolController.Instance.SetTool(Tool.Select);
            float3 sheep;
            using (var q = _em.CreateEntityQuery(typeof(Animal)))
            using (var all = q.ToComponentDataArray<Animal>(Allocator.Temp)) sheep = all[0].Position;
            yield return Click((Vector3)sheep + Vector3.up * 0.35f);
            Assert.AreEqual("animal", Window, "a click on a sheep");
            yield return Picture("pasto-ovelha.png");
            GameUI.Instance.CloseWindow();
            using (var q = _em.CreateEntityQuery(typeof(Hearth.Village.Pen))) Pens.Remove(_em, q.GetSingletonEntity());

            // Two stockpiles side by side, one over a hole and dragged past where the ground is.
            int piles = Count<Stockpile>();
            VoxelWorldBootstrap.RequestEdit(_em, ground + new int3(1, -1, 1), BlockIds.Air);
            yield return Frames(5);
            yield return Drag(Tool.Stockpile, ground, ground + new int3(3, 0, 3));
            yield return Drag(Tool.Stockpile, ground + new int3(4, 0, 2), ground + new int3(7, 0, 7));
            Assert.AreEqual(piles + 2, Count<Stockpile>());
            Assert.AreEqual(Entity.Null, Zones.StockpileAt(_em, ground + new int3(1, 0, 1)), "no zone over the hole");
            ToolController.Instance.SetTool(Tool.Select);
            yield return Click(Top(ground + new int3(3, 0, 0)));
            Assert.AreEqual("armazem", Window, "a click on a stockpile");
            Entity a = Zones.StockpileAt(_em, ground), b = Zones.StockpileBeside(_em, a);
            Assert.AreNotEqual(Entity.Null, b);
            yield return Picture("estoques-lado-a-lado.png");
            Entity joined = Zones.JoinStockpiles(_em, a, b);
            GameUI.Instance.OpenStorage(joined);
            yield return Frames(3);
            Assert.AreEqual(piles + 1, Count<Stockpile>());
            yield return Picture("estoque-juntado.png");
            GameUI.Instance.CloseWindow();
            Zones.RemoveStockpile(_em, joined);
            yield return Frames(3);
            Assert.AreEqual(piles, Count<Stockpile>());

            // A field, clicked.
            yield return Drag(Tool.Field, ground + new int3(2, 0, 2), ground + new int3(6, 0, 6));
            ToolController.Instance.SetTool(Tool.Select);
            yield return Click(Top(ground + new int3(5, 0, 5)));
            Assert.AreEqual("campo", Window, "a click on a field");
            yield return Picture("campo.png");
            GameUI.Instance.CloseWindow();

            // The nearest tree: a click low on its trunk.
            DynamicBuffer<HarvestOrder> orders = _em.GetBuffer<HarvestOrder>(Colony.Ensure(_em));
            orders.Clear();
            ColonySetup.MarkNearbyTrees(_em, banner, 1);
            orders = _em.GetBuffer<HarvestOrder>(Colony.Ensure(_em));
            int3 tree = orders[0].Voxel;
            orders.Clear();
            Vector3 trunk = Top(tree) + Vector3.up;
            yield return LookAt(trunk, 14f, 20f);
            yield return Click(trunk);
            Assert.AreEqual("arvore", Window, "a click on a tree");
            yield return Picture("arvore.png");
            GameUI.Instance.CloseWindow();

            // A wild animal, if one is about.
            Entity wildlife = Entity.Null;
            using (var q = _em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                    if (_em.GetComponentData<WildAnimal>(e).Prey) { wildlife = e; break; }
            if (wildlife != Entity.Null)
            {
                yield return LookAt(_em.GetComponentData<WildAnimal>(wildlife).Position, 16f);
                if (_em.HasComponent<WildAnimal>(wildlife))
                {
                    var critter = _em.GetComponentData<WildAnimal>(wildlife);
                    yield return Click((Vector3)critter.Position + Vector3.up * (critter.Kind == WildAnimalKind.Deer ? 1.1f : 0.3f));
                    Assert.AreEqual("selvagem", Window, "a click on a wild animal");
                    yield return Picture("animal-selvagem.png");
                }
            }
            GameUI.Instance.CloseWindow();

            GameUI.Instance.SendMessage("OpenSubmenu", "colocar");
            yield return Frames(5);
            Assert.IsNull(TypeBox.Focused, "the search box waits for a click");
            yield return Picture("colocar-tudo.png");
        }
    }
}
