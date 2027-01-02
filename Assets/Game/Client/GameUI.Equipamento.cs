using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A aba Equipamentos da ficha (I-005; prancha ficha-equipamentos): os seis espaços em volta da pessoa, à direita a
    /// peça em uso e a selecionada com o que cada uma dá, embaixo o que o estoque tem para aquele espaço. Selecionar só
    /// mostra a prévia; Equipar confirma, e ela vai buscar a peça. O espaço escolhido deixa de trocar sozinho até voltar
    /// ao automático (Loadout.cs).
    /// </summary>
    public partial class GameUI
    {
        /// <summary>O espaço aberto (a ferramenta é um só na tela: a picareta e o machado).</summary>
        static GearSlot s_gearSlot = GearSlot.Weapon;
        /// <summary>A peça selecionada na lista (null: nenhuma, mostra a em uso).</summary>
        (Item Item, Piece Record)? _gearTry;

        static bool IsTool(GearSlot s) => s is GearSlot.Pickaxe or GearSlot.Axe;
        static string GearSlotName(GearSlot s) => IsTool(s) ? "Ferramenta" : Loadout.Name(s);

        VisualElement SheetGearTab(EntityManager em, Entity v, Villager villager)
        {
            Worn now = Worn.Of(em, v);
            if (_gearTry.HasValue && Loadout.Wears(now, _gearTry.Value.Item, _gearTry.Value.Record)) _gearTry = null; // já vestiu
            GearSlot slot = s_gearSlot;
            if (_gearTry.HasValue && Loadout.SlotOf(_gearTry.Value.Item, out GearSlot of)) slot = of;
            Worn tried = Worn.Of(em, v);
            if (_gearTry.HasValue) Loadout.Put(ref tried, _gearTry.Value.Item, _gearTry.Value.Record);

            var root = Cozy.Column();
            root.name = "ficha-equipamentos";
            root.style.height = SheetHeight();
            root.style.marginBottom = -14; // como na aba Vida: o respiro do fim da janela já está no pé
            var top = Cozy.Row(0);
            top.style.flexGrow = 1;
            top.style.flexShrink = 1;
            top.style.minHeight = 0;
            top.style.marginBottom = 8;
            top.style.alignItems = Align.Stretch;
            top.Add(GearStage(em, v, villager, now, tried));
            top.Add(GearCompare(em, v, slot, now, tried));
            root.Add(top);
            root.Add(GearList(em, v, slot, now));
            return root;
        }

        // ------------------------------------------------------------------ a pessoa e os espaços

        VisualElement GearStage(EntityManager em, Entity v, Villager villager, in Worn now, in Worn tried)
        {
            var stage = Cozy.Row(0);
            stage.name = "equip-palco";
            stage.style.width = Length.Percent(50);
            stage.style.flexShrink = 0;
            stage.style.marginRight = 10;
            stage.style.marginBottom = 0;
            stage.style.paddingLeft = stage.style.paddingRight = 12;
            stage.style.alignItems = Align.Center;
            stage.style.justifyContent = Justify.SpaceBetween;
            stage.style.backgroundColor = Cozy.Hex(0x59603F);
            Cozy.Border(stage, SheetEdge, 2f);
            stage.Add(GearColumn(em, v, now, GearSlot.Weapon, GearSlot.OffHand, GearSlot.Pickaxe));

            var middle = Cozy.Column();
            middle.style.flexGrow = 1;
            middle.style.flexShrink = 1;
            middle.style.height = Length.Percent(100);
            middle.style.alignItems = Align.Center;
            middle.style.justifyContent = Justify.Center;
            VillagerModel.Gear gear = VillagerModel.GearOf(em, v, villager.Profession, villager.IsTrader);
            VillagerModel.Dress(ref gear, tried.Gear);
            Texture2D body = VoxPortrait.Person(villager.VisualLook, villager.Profession, villager.IsTrader, gear);
            // Um quadrado no meio do palco, do tamanho que couber.
            var figure = new Image { name = "equip-previa", image = body, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            figure.style.flexGrow = 1;
            figure.style.flexShrink = 1;
            figure.style.flexBasis = 0;
            figure.style.alignSelf = Align.Stretch;
            figure.style.minHeight = 0;
            middle.Add(figure);
            Label said = Cozy.Txt(_gearTry.HasValue ? "Prévia em " + villager.Name : "Em uso", 13f, Cozy.Creme);
            said.style.marginBottom = 8;
            said.style.flexShrink = 0;
            middle.Add(said);
            stage.Add(middle);
            stage.Add(GearColumn(em, v, now, GearSlot.Head, GearSlot.Body, GearSlot.Accessory));
            return stage;
        }

        VisualElement GearColumn(EntityManager em, Entity v, in Worn now, params GearSlot[] slots)
        {
            var column = Cozy.Column();
            column.style.flexShrink = 0;
            column.style.justifyContent = Justify.Center;
            foreach (GearSlot s in slots) column.Add(GearTile(em, v, now, s));
            return column;
        }

        VisualElement GearTile(EntityManager em, Entity v, in Worn now, GearSlot s)
        {
            bool open = s == s_gearSlot || IsTool(s) && IsTool(s_gearSlot);
            var tile = new VisualElement { name = "equip-espaco-" + GearSlotName(s) };
            tile.style.width = 104;
            tile.style.height = 82;
            tile.style.marginTop = tile.style.marginBottom = 4;
            tile.style.alignItems = Align.Center;
            tile.style.justifyContent = Justify.Center;
            Color rest = open ? Cozy.Mel : Cozy.Hex(0x46302A);
            tile.style.backgroundColor = rest;
            Color edge = open ? Cozy.Creme : SheetEdge;
            var art = Cozy.Row(0);
            art.style.marginBottom = 0;
            art.style.height = 46;
            art.style.alignItems = Align.Center;
            art.pickingMode = PickingMode.Ignore;
            string tip = "";
            foreach (GearSlot one in IsTool(s) ? new[] { GearSlot.Pickaxe, GearSlot.Axe } : new[] { s })
            {
                if (!Loadout.In(now, one, out Item item)) continue;
                VisualElement icon = Cozy.ItemIcon(item, IsTool(s) ? 36f : 44f);
                icon.style.marginRight = 0;
                art.Add(icon);
                Piece record = Loadout.RecordOf(now, item);
                tip += (tip.Length > 0 ? "\n" : "") + Capital(record.Count > 0 ? Pieces.Describe(record) : ItemCatalog.Name(item));
                if (record.Count > 0 && !IsTool(s) && !open) edge = Cozy.CorQualidade(record.Quality);
            }
            Cozy.Border(tile, edge, 2f);
            if (tip.Length == 0) art.Add(Cozy.Txt("vazio", 14f, open ? Cozy.Tinta : Cozy.CremeSuave));
            tile.Add(art);
            Label name = Cozy.Txt(GearSlotName(s), 14f, open ? Cozy.Tinta : Cozy.Creme);
            name.pickingMode = PickingMode.Ignore;
            tile.Add(name);
            bool picked = Loadout.Picked(em, v, s) || IsTool(s) && Loadout.Picked(em, v, GearSlot.Axe);
            if (picked)
            {
                // Um ponto no canto: este espaço quem escolhe é o jogador.
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.style.position = Position.Absolute;
                dot.style.right = dot.style.top = 5;
                dot.style.width = dot.style.height = 8;
                dot.style.backgroundColor = open ? Cozy.Tinta : Cozy.Mel;
                tile.Add(dot);
            }
            tile.tooltip = (tip.Length > 0 ? tip : GearSlotName(s) + ": nada") + (picked ? "\nEscolhido por você: não troca sozinho." : "");
            tile.pickingMode = PickingMode.Position;
            Color over = Color.Lerp(rest, Color.white, 0.12f);
            tile.RegisterCallback<PointerEnterEvent>(_ => tile.style.backgroundColor = over);
            tile.RegisterCallback<PointerLeaveEvent>(_ => tile.style.backgroundColor = rest);
            tile.RegisterCallback<ClickEvent>(_ =>
            {
                Sounds.Ui("click", 0.3f);
                s_gearSlot = s;
                _gearTry = null;
                RenderWindow();
            });
            return tile;
        }

        // ------------------------------------------------------------------ a comparação

        VisualElement GearCompare(EntityManager em, Entity v, GearSlot slot, in Worn now, in Worn tried)
        {
            VisualElement box = SheetBox(null, "equip-comparacao");
            box.style.flexGrow = 1;
            box.style.flexShrink = 1;
            box.style.minWidth = 0;
            box.style.marginBottom = 0;
            box.style.paddingTop = 10;
            var cards = Cozy.Row(0);
            cards.style.marginBottom = 8;
            cards.style.flexShrink = 0;
            cards.style.alignItems = Align.Stretch;
            bool has = Loadout.In(now, slot, out Item worn);
            cards.Add(GearCard("Em uso", "equip-em-uso", has ? worn : (Item?)null, has ? Loadout.RecordOf(now, worn) : default, Cozy.Hex(0x9B6B45), _gearTry.HasValue ? 8 : 0));
            if (_gearTry.HasValue) cards.Add(GearCard("Selecionada", "equip-selecionada", _gearTry.Value.Item, _gearTry.Value.Record, Cozy.Mel, 0));
            box.Add(cards);

            List<Loadout.Trait> was = Loadout.Traits(now, slot), will = Loadout.Traits(tried, slot);
            // O que nenhuma das duas dá não diz nada: fica de fora (a primeira linha, sempre).
            for (int i = 0; i < was.Count; i++)
                if (i == 0 || was[i].Value != 0f || will[i].Value != 0f) box.Add(GearRow(was[i], will[i], _gearTry.HasValue));
            box.Add(Cozy.Grow());
            box.Add(GearActions(em, v, slot, now));
            return box;
        }

        static VisualElement GearCard(string title, string name, Item? item, Piece record, Color edge, float right)
        {
            var card = new VisualElement { name = name };
            card.style.flexGrow = 1;
            card.style.flexShrink = 1;
            card.style.flexBasis = 0;
            card.style.minWidth = 0;
            card.style.marginRight = right;
            card.style.alignItems = Align.Center;
            card.style.backgroundColor = Cozy.Hex(0x453528);
            card.style.borderBottomWidth = 3;
            card.style.borderBottomColor = edge;
            card.style.paddingTop = 6;
            card.style.paddingBottom = 6;
            card.style.paddingLeft = card.style.paddingRight = 6;
            card.Add(Cozy.Txt(title, 13f, Cozy.CremeSuave));
            if (!item.HasValue)
            {
                Label none = Cozy.Txt("Nada neste espaço", 16f, Cozy.CremeSuave);
                none.style.marginTop = 18;
                none.style.marginBottom = 18;
                card.Add(none);
                return card;
            }
            VisualElement icon = Cozy.ItemIcon(item.Value, 42f);
            icon.style.marginRight = 0;
            card.Add(icon);
            Label what = Cozy.Title(ItemCatalog.Name(item.Value), 19f);
            what.style.whiteSpace = WhiteSpace.Normal;
            what.style.unityTextAlign = TextAnchor.MiddleCenter;
            what.style.alignSelf = Align.Stretch; // na largura do cartão: na do próprio texto, o arredondamento quebraria a linha
            what.style.paddingTop = what.style.paddingBottom = 0;
            card.Add(what);
            CraftQuality quality = record.Count > 0 ? record.Quality : CraftQuality.Common;
            card.Add(Cozy.Txt(Cozy.NomeQualidade(quality), 15f, Cozy.CorQualidade(quality)));
            card.Add(Cozy.Txt(MakerLine(record), 13f, Cozy.CremeSuave));
            return card;
        }

        /// <summary>"Osvaldo Ribeiro · Mestre", ou que o autor não ficou guardado.</summary>
        static string MakerLine(in Piece p) =>
            p.Count > 0 && p.MakerName.Length > 0 ? $"{p.MakerName} · {Capital(TradeLevels.Name(p.MakerLevel))}"
            : p.Count > 0 ? "Achada no mundo" : "Sem autor registrado";

        static string TraitText(in Loadout.Trait t) => t.Format switch
        {
            "%" => $"{Mathf.RoundToInt(t.Value * 100f)}%",
            "n" => Mathf.RoundToInt(t.Value).ToString(),
            _ => t.Value.ToString("0.0", PtBr),
        };

        static VisualElement GearRow(in Loadout.Trait was, in Loadout.Trait will, bool compare)
        {
            var row = Cozy.Row(0);
            row.name = "equip-linha-" + was.Name;
            row.style.marginBottom = 0;
            row.style.height = 25;
            row.style.flexShrink = 0;
            row.style.paddingLeft = row.style.paddingRight = 8;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = Cozy.Hex(0x5E483A);
            row.style.backgroundColor = Cozy.Hex(0x2A211C);
            Label name = Cozy.Txt(was.Name, 15f);
            name.style.flexGrow = 1;
            row.Add(name);
            Label Cell(string text, Color ink, float width)
            {
                Label l = Cozy.Txt(text, 15f, ink);
                l.style.width = width;
                l.style.flexShrink = 0;
                l.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(l);
                return l;
            }
            Cell(TraitText(was), compare ? Cozy.CremeSuave : Cozy.Creme, 62f);
            if (!compare) return row;
            VisualElement arrow = Cozy.Simbolo(Cozy.Sinal.Direita, Cozy.CremeSuave, 12f);
            arrow.style.marginLeft = 16;
            row.Add(arrow);
            Cell(TraitText(will), Cozy.Creme, 62f);
            float gain = will.Value - was.Value;
            Loadout.Trait change = was;
            change.Value = Mathf.Abs(gain);
            bool same = TraitText(will) == TraitText(was);
            Cell(same ? "igual" : (gain > 0f ? "+" : "−") + TraitText(change), same ? Cozy.CremeSuave : gain > 0f ? Cozy.Ganho : Cozy.Falta, 74f).name = "equip-ganho-" + was.Name;
            return row;
        }

        VisualElement GearActions(EntityManager em, Entity v, GearSlot slot, Worn now)
        {
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.marginTop = 8;
            row.style.flexShrink = 0;
            bool picked = Loadout.PickOf(em, v, slot, out GearPick pick);
            bool has = Loadout.In(now, slot, out Item worn);
            string who = em.GetComponentData<Villager>(v).Name.ToString();
            void Act(string name, string text, System.Action act, Cozy.BotaoTipo kind, bool on = true, string tip = null)
            {
                Button b = Cozy.BotaoGuia(text, () =>
                {
                    if (!Em.Exists(v)) return;
                    act();
                    RenderWindow();
                }, kind, altura: 40f, tamanho: 16f, ligado: on);
                b.name = name;
                b.tooltip = tip;
                b.style.flexGrow = 1;
                b.style.flexShrink = 1;
                b.style.marginRight = 0;
                if (row.childCount > 0) b.style.marginLeft = 8;
                row.Add(b);
            }
            if (_gearTry.HasValue)
            {
                (Item item, Piece record) = _gearTry.Value;
                bool second = record.Count > 0 && record.Quality == CraftQuality.Legendary && Loadout.OtherLegendary(now, slot, out _);
                Act("equip-equipar", "Equipar " + ItemCatalog.Name(item).ToLowerInvariant(), () =>
                {
                    if (Loadout.Choose(Em, v, item, record, out string why)) _gearTry = null;
                    else if (ToolController.Instance != null) ToolController.Instance.Message = $"Não deu para equipar: {why}.";
                }, Cozy.BotaoTipo.Confirmar, !second, second ? "Cada pessoa usa uma lendária só." : $"{who} vai buscar a peça no estoque, e a de agora volta para lá.");
                Act("equip-desistir", "Desistir", () => _gearTry = null, Cozy.BotaoTipo.Normal);
                return row;
            }
            if (picked)
            {
                string said = pick.Done ? (pick.Bare ? "Vazio por sua escolha" : "Escolhida por você")
                    : pick.Bare ? "Vai tirar quando puder" : "Vai buscar: " + ItemCatalog.Name(pick.Item).ToLowerInvariant();
                Label l = Cozy.Txt(said, 15f, Cozy.Mel);
                l.name = "equip-escolha";
                l.style.flexGrow = 1;
                l.style.flexShrink = 1;
                row.Add(l);
                Act("equip-automatico", "Voltar ao automático", () => Loadout.Free(Em, v, slot), Cozy.BotaoTipo.Normal, tip: $"{who} volta a escolher sozinho o que usar neste espaço.");
                return row;
            }
            if (has && slot != GearSlot.Weapon && Loadout.CanChange(em, v, slot))
                Act("equip-tirar", "Tirar " + ItemCatalog.Name(worn).ToLowerInvariant(), () => Loadout.ChooseBare(Em, v, slot), Cozy.BotaoTipo.Normal, tip: "A peça volta ao estoque, e o espaço fica vazio até você mudar.");
            else if (has || Loadout.CanChange(em, v, slot)) row.Add(Cozy.Txt(has ? "Escolha outra peça na lista para comparar." : "Escolha uma peça na lista para ver a prévia.", 14f, Cozy.CremeSuave, wrap: true));
            return row;
        }

        // ------------------------------------------------------------------ o que há no estoque

        VisualElement GearList(EntityManager em, Entity v, GearSlot slot, in Worn now)
        {
            var list = new ScrollView(ScrollViewMode.Vertical) { name = "equip-lista" };
            Cozy.StyleScroll(list);
            list.style.flexShrink = 0;
            list.contentContainer.style.flexDirection = FlexDirection.Row;
            list.contentContainer.style.flexWrap = Wrap.Wrap;
            int others = 0;
            foreach (GearSlot one in IsTool(slot) ? new[] { GearSlot.Pickaxe, GearSlot.Axe } : new[] { slot })
            {
                if (Loadout.In(now, one, out Item worn))
                    list.Add(GearOption(worn, Loadout.RecordOf(now, worn), "Em uso", !_gearTry.HasValue && one == slot, () => { s_gearSlot = one; _gearTry = null; }));
                foreach (Loadout.Option o in Loadout.Options(em, v, one))
                {
                    Loadout.Option option = o;
                    bool on = _gearTry.HasValue && _gearTry.Value.Item == o.Item && (o.Record.Count == 0 ? _gearTry.Value.Record.Count == 0 : o.Record.SameAs(_gearTry.Value.Record));
                    list.Add(GearOption(o.Item, o.Record, o.Count > 1 ? o.Count + " no estoque" : "No estoque", on, () => { s_gearSlot = one; _gearTry = (option.Item, option.Record); }));
                    others++;
                }
            }
            // Uma fileira; com mais peças, a de baixo aparece pela metade e mostra que dá para rolar.
            list.style.height = list.contentContainer.childCount > 4 ? 90 : 64;
            if (others > 0) return list;
            Label none = Cozy.Txt(Loadout.CanChange(em, v, slot) ? "O estoque não tem outra peça para este espaço." : NoUseHere(slot), 15f, Cozy.CremeSuave, wrap: true);
            none.name = "equip-sem-peca";
            none.style.marginTop = 8;
            none.style.marginLeft = 4;
            list.Add(none);
            return list;
        }

        static string NoUseHere(GearSlot slot) => slot switch
        {
            GearSlot.Weapon => "Só o Guarda e o Arqueiro trocam de arma aqui. Na milícia, a arma vem do suporte.",
            GearSlot.OffHand => "Só o Arqueiro leva algo neste espaço: as flechas de obsidiana.",
            _ => "Ninguém com este ofício usa este espaço.",
        };

        VisualElement GearOption(Item item, Piece record, string note, bool on, System.Action pick)
        {
            CraftQuality quality = record.Count > 0 ? record.Quality : CraftQuality.Common;
            var card = Cozy.Row(0);
            card.name = $"equip-peca-{item}-{(int)quality}" + (note == "Em uso" ? "-uso" : "");
            card.style.width = Length.Percent(24);
            card.style.height = 56;
            card.style.flexShrink = 0;
            card.style.marginRight = 8;
            card.style.marginBottom = 7;
            card.style.paddingLeft = 8;
            card.style.paddingRight = 6;
            card.style.alignItems = Align.Center;
            Color rest = on ? Cozy.Hex(0x6B4A32) : Cozy.Hex(0x46302A);
            card.style.backgroundColor = rest;
            Cozy.Border(card, on ? Cozy.Mel : SheetEdge, 2f);
            card.Add(Cozy.ItemIcon(item, 40f));
            var text = Cozy.Column();
            text.style.flexShrink = 1;
            text.style.minWidth = 0;
            text.Add(Cozy.Curto(Cozy.Txt(ItemCatalog.Name(item), 15f)));
            var line = Cozy.Row(0);
            line.style.marginBottom = 0;
            Label q = Cozy.Txt(Cozy.NomeQualidade(quality), 13f, Cozy.CorQualidade(quality));
            q.style.marginRight = 9;
            line.Add(q);
            line.Add(Cozy.Txt(note, 13f, Cozy.CremeSuave));
            text.Add(line);
            card.Add(text);
            card.tooltip = Capital(record.Count > 0 ? Pieces.Describe(record) : ItemCatalog.Name(item) + ", de qualidade comum");
            card.pickingMode = PickingMode.Position;
            Color over = Color.Lerp(rest, Color.white, 0.10f);
            card.RegisterCallback<PointerEnterEvent>(_ => card.style.backgroundColor = over);
            card.RegisterCallback<PointerLeaveEvent>(_ => card.style.backgroundColor = rest);
            card.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); pick(); RenderWindow(); });
            return card;
        }
    }
}
