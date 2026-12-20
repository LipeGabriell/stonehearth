using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Telas do fundo escolhidas em 20/12. Luz A: a chave "luz" junto do nível e a legenda (claro,
    /// penumbra, escuro, quantos estão no escuro); o desenho é LightOverlayRenderSystem.
    /// Conhecimento A: as tábuas das ruínas em ordem. Porta da ruína A: a confirmação ao marcar a porta.
    /// </summary>
    public partial class GameUI
    {
        Button _lightButton;
        VisualElement _lightLegend;
        Label _darkCount;

        /// <summary>A chave junto do nível (vai no painel das camadas).</summary>
        Button BuildLightToggle()
        {
            _lightButton = Cozy.Btn("luz", ToggleLight, Cozy.BtnKind.Secondary, "icons/vela", small: true);
            _lightButton.name = "light-toggle";
            _lightButton.style.marginLeft = 4;
            return _lightButton;
        }

        public void ToggleLight()
        {
            LightOverlayRenderSystem.On = !LightOverlayRenderSystem.On;
            Sounds.Ui("click", 0.3f);
            RefreshLight();
        }

        /// <summary>A legenda no canto e a chave acesa enquanto a luz está ligada.</summary>
        void RefreshLight()
        {
            if (_lightButton == null) return;
            bool on = LightOverlayRenderSystem.On;
            _lightButton.style.backgroundColor = on ? Cozy.Mel : Cozy.Botao;
            _lightButton.style.color = on ? Cozy.Tinta : Cozy.Creme;
            if (_lightLegend == null)
            {
                _lightLegend = HudPanel(Cozy.Row(8), 12f, 8f);
                _lightLegend.name = "light-legend";
                _lightLegend.style.position = Position.Absolute;
                _lightLegend.style.left = 16;
                _lightLegend.style.top = 170;
                _lightLegend.Add(Cozy.Icon("icons/vela", Cozy.Mel, 18f));
                _lightLegend.Add(Cozy.Txt("Luz", 14f, Cozy.Creme));
                VisualElement Key(string text, Color fill)
                {
                    VisualElement chip = Cozy.Chip(text);
                    chip.style.backgroundColor = fill;
                    return chip;
                }
                _lightLegend.Add(Key("claro", new Color(0.94f, 0.76f, 0.31f, 0.5f)));
                _lightLegend.Add(Key("penumbra", new Color(0.94f, 0.76f, 0.31f, 0.2f)));
                _lightLegend.Add(Key("escuro", Cozy.Hex(0x16121A)));
                VisualElement dark = Cozy.Chip("", Cozy.ChipKind.Alarm);
                _darkCount = Cozy.Txt("", 12f, Cozy.Creme);
                dark.Add(_darkCount);
                _lightLegend.Add(dark);
                _hud.Add(_lightLegend);
            }
            _lightLegend.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) return;
            EntityManager em = Em;
            DeepLight light = DeepLight.For(em);
            var w = VoxelReader.Create(em);
            int n = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) if (light.InTheDark(em, ref w, v)) n++;
            _darkCount.text = $"{n} no escuro";
            _darkCount.parent.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ------------------------------------------------------------------ Conhecimento A

        public void OpenTablets() => OpenWindow("tabuas");

        void TabletsWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Tábuas das ruínas";
            DeepFinds finds = DeepKnowledge.Of(em);
            var row = Cozy.Row(10);
            row.style.justifyContent = Justify.Center;
            row.style.alignItems = Align.Stretch;
            for (int k = 1; k <= CaveRules.Tablets; k++)
            {
                var knowledge = (Knowledge)k;
                bool read = finds.TabletsIn >= k, next = finds.TabletsIn + 1 == k;
                VisualElement tablet = Cozy.Column();
                tablet.name = "tablet-" + knowledge;
                tablet.style.width = 140;
                tablet.style.alignItems = Align.Center;
                tablet.style.paddingLeft = tablet.style.paddingRight = tablet.style.paddingTop = tablet.style.paddingBottom = 10;
                tablet.style.backgroundColor = Cozy.Fundo;
                Cozy.Border(tablet, read ? Cozy.Mel : Cozy.Moldura, 2f);
                if (!read && !next) tablet.style.opacity = 0.5f;
                tablet.Add(Cozy.Icon("icons/book", read ? Cozy.Mel : Cozy.CremeSuave, 26f));
                Label name = Cozy.Txt(DeepKnowledge.Name(knowledge).Replace("Tábua do ", "").Replace("Tábua da ", ""), 13f, Cozy.Creme, wrap: true);
                name.style.unityTextAlign = TextAnchor.MiddleCenter;
                name.style.marginTop = 6;
                tablet.Add(name);
                Label gives = Cozy.Txt(DeepKnowledge.Gives(knowledge), 11f, Cozy.CremeSuave, wrap: true);
                gives.style.unityTextAlign = TextAnchor.MiddleCenter;
                gives.style.flexGrow = 1;
                gives.style.marginTop = 4;
                tablet.Add(gives);
                VisualElement state = read ? Cozy.Chip("lida", Cozy.ChipKind.Good) : next ? Cozy.Chip("próxima", Cozy.ChipKind.Honey) : Cozy.Chip("", Cozy.ChipKind.Plain, "icons/cadeado", Cozy.CremeSuave);
                state.style.marginTop = 6;
                tablet.Add(state);
                row.Add(tablet);
                if (k < CaveRules.Tablets)
                {
                    Label arrow = Cozy.Txt("▸", 14f, Cozy.CremeSuave);
                    arrow.style.alignSelf = Align.Center;
                    row.Add(arrow);
                }
            }
            Add(row);

            int ruins = 0;
            using (var q = em.CreateEntityQuery(typeof(WorldMapData)))
                if (!q.IsEmpty)
                {
                    WorldMap map = q.GetSingleton<WorldMapData>().Map;
                    for (int i = 0; map.DeepHalls.IsCreated && i < map.DeepHalls.Length; i++) if (map.DeepHalls[i].HasRuin) ruins++;
                }
            var foot = Cozy.Row(6);
            foot.style.marginTop = 14;
            foot.style.justifyContent = Justify.Center;
            foot.Add(Cozy.Chip($"{finds.TabletsIn} de {CaveRules.Tablets} lidas", Cozy.ChipKind.Plain, "icons/book", Cozy.CremeSuave));
            foot.Add(Cozy.Chip($"{ruins} {(ruins == 1 ? "ruína" : "ruínas")} no mundo", Cozy.ChipKind.Plain, "icons/mapa", Cozy.CremeSuave));
            int coming = finds.TabletsOut - finds.TabletsIn;
            if (coming > 0) foot.Add(Cozy.Chip($"{coming} {(coming == 1 ? "tábua" : "tábuas")} a caminho", Cozy.ChipKind.Honey));
            Add(foot);
        }

        // ------------------------------------------------------------------ Porta da ruína A

        System.Action _ruinOpen;
        int _ruinBlocks;

        /// <summary>Marcar para escavar a porta de uma ruína: antes, o aviso do que guarda o lugar.</summary>
        public void ConfirmRuinDoor(int blocks, System.Action open)
        {
            _ruinBlocks = blocks;
            _ruinOpen = open;
            OpenWindow("porta");
        }

        void RuinDoorWindow()
        {
            _windowTitle.text = "Algo guarda este lugar";
            var facts = Cozy.Row(6);
            float seconds = _ruinBlocks * CaveRules.MineSeconds(BlockIds.RuinDoor);
            facts.Add(Cozy.Chip($"{_ruinBlocks} {(_ruinBlocks == 1 ? "bloco" : "blocos")} · {seconds:0} s", Cozy.ChipKind.Plain, "items/pickaxe", Color.white));
            facts.Add(Cozy.Chip("sentinela", Cozy.ChipKind.Alarm));
            Add(facts);
            var buttons = Cozy.Row(8);
            buttons.style.marginTop = 12;
            Button open = Cozy.Btn("Abrir", () => { System.Action go = _ruinOpen; _ruinOpen = null; CloseWindow(); go?.Invoke(); }, Cozy.BtnKind.Alarm, "items/pickaxe", small: true);
            open.name = "ruin-open";
            buttons.Add(open);
            buttons.Add(Cozy.Btn("Deixar", () => { _ruinOpen = null; CloseWindow(); }, small: true));
            Add(buttons);
        }
    }
}
