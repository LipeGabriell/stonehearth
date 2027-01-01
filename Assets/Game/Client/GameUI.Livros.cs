using System;
using System.Collections.Generic;
using System.IO;
using Hearth.Village;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        static readonly Color LedgerPaper = Cozy.Hex(0xFBE9BE);
        static readonly Color LedgerTeal = Cozy.Hex(0x19565C);
        static readonly Color LedgerRed = Cozy.Hex(0x863721);
        Action _pauseBack;
        VisualElement _travelFill;

        static VisualElement LedgerCanvas(VisualElement host, int width, int height)
        {
            var root = new VisualElement();
            root.style.width = width;
            root.style.height = height;
            root.style.flexShrink = 0;
            host.Add(root);
            void Fit()
            {
                float factor = Mathf.Min(1f, host.contentRect.width * .97f / width, host.contentRect.height * .97f / height);
                if (factor > 0) root.style.scale = new Scale(new Vector3(factor, factor, 1));
            }
            EventCallback<GeometryChangedEvent> resize = _ => Fit();
            host.RegisterCallback(resize);
            root.RegisterCallback<DetachFromPanelEvent>(_ => host.UnregisterCallback(resize));
            Fit();
            return root;
        }

        static VisualElement LedgerPaperAt(VisualElement host, int x, int y, int width, int height)
        {
            var paper = new VisualElement();
            paper.style.backgroundColor = LedgerPaper;
            Cozy.Border(paper, Cozy.Hex(0x683B26), 7, 7);
            AtlasAt(host, paper, x, y, width, height);
            var trim = SettingsBlock(Color.clear);
            Cozy.Border(trim, SettingsEdge, 2);
            AtlasAt(paper, trim, 5, 5, width - 24, height - 24);
            return paper;
        }

        static void LedgerBook(VisualElement root, int x, int y, int width, int height)
        {
            var book = Illustration("AtlasLivro", width, height);
            book.scaleMode = ScaleMode.StretchToFill;
            AtlasAt(root, book, x, y, width, height);
        }

        static Button LedgerButton(VisualElement host, string label, Action click, Color tone, int x, int y, int width)
        {
            var button = AtlasButton(label, click, tone, tone == Cozy.Mel ? Cozy.Tinta : Cozy.Creme);
            button.style.fontSize = 20;
            AtlasAt(host, button, x, y, width, 48);
            return button;
        }

        static Label LedgerHeading(VisualElement host, string value, int x, int y, int width, int height, int size, Color color)
        {
            var label = size >= 28 ? Cozy.Title(value, size, color) : SettingsLabel(value, size, color);
            label.pickingMode = PickingMode.Ignore;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.whiteSpace = WhiteSpace.Normal;
            AtlasAt(host, label, x, y, width, height);
            return label;
        }

        static void LedgerPhoto(VisualElement host, Texture2D texture, int x, int y, int width, int height, string missing = "Sem miniatura")
        {
            var frame = SettingsBlock(Cozy.Hex(0xE4CCA0));
            Cozy.Border(frame, SettingsInk, 3);
            AtlasAt(host, frame, x, y, width, height);
            if (texture == null)
            {
                LedgerHeading(frame, missing, 0, 0, width - 6, height - 6, width < 140 ? 11 : 18, Cozy.TintaSuave);
                return;
            }
            frame.Add(new Image { image = texture, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore,
                style = { flexGrow = 1 } });
        }

        static void CurrentLedgerPhoto(VisualElement owner, VisualElement host, int x, int y, int width, int height)
        {
            var holder = new VisualElement { pickingMode = PickingMode.Ignore };
            AtlasAt(host, holder, x, y, width, height);
            LedgerPhoto(holder, null, 0, 0, width, height);
            GameBootstrap.RequestPicture(texture =>
            {
                if (owner.panel == null) { Destroy(texture); return; }
                holder.Clear();
                LedgerPhoto(holder, OwnPicture(owner, texture), 0, 0, width, height);
            });
        }

        static Texture2D OwnPicture(VisualElement owner, Texture2D texture)
        {
            if (texture != null) owner.RegisterCallback<DetachFromPanelEvent>(_ => Destroy(texture));
            return texture;
        }

        static string SaveDate(SaveInfo info, string format = "dd/MM/yyyy HH:mm") =>
            info.Saved == DateTime.MinValue ? "" : info.Saved.ToLocalTime().ToString(format);

        static string SaveFacts(SaveInfo info) =>
            info.Day > 0 ? $"Dia {info.Day}  •  {info.People} moradores" : $"{info.People} moradores";

        static VisualElement LedgerModal(VisualElement host)
        {
            var veil = new VisualElement { pickingMode = PickingMode.Position };
            veil.style.position = Position.Absolute;
            veil.style.left = veil.style.top = veil.style.right = veil.style.bottom = 0;
            veil.style.alignItems = Align.Center;
            veil.style.justifyContent = Justify.Center;
            veil.style.backgroundColor = new Color(.05f, .06f, .06f, .64f);
            var background = new List<VisualElement>(host.Children());
            foreach (VisualElement item in background) item.SetEnabled(false);
            veil.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                foreach (VisualElement item in background) item.SetEnabled(true);
            });
            host.Add(veil);
            return veil;
        }

        void ShowDeleteWorld(WorldSlot slot, Action delete)
        {
            var modal = LedgerModal(_menu);
            var root = LedgerCanvas(modal, 630, 530);
            var paper = LedgerPaperAt(root, 0, 0, 630, 530);
            var info = slot.Save.Value;
            AtlasAt(paper, Illustration("FaixaVinho", 68, 84), 274, 8, 68, 84);
            AtlasAt(paper, Cozy.Icon("uiicons/lixeira", Cozy.Creme, 31), 292, 23, 31, 31);
            LedgerHeading(paper, "Excluir mundo?", 32, 99, 552, 58, 37, LedgerRed);
            LedgerPhoto(paper, slot.Picture, 64, 173, 135, 91);
            LedgerHeading(paper, info.Village, 208, 168, 345, 44, 26, SettingsInk);
            LedgerHeading(paper, $"{SaveFacts(info)}  •  {SaveDate(info)}", 208, 212, 345, 45, 16, SettingsInk);
            LedgerHeading(paper, $"O progresso de “{info.Village}” será apagado.", 35, 278, 546, 44, 20, SettingsInk);
            var note = LedgerHeading(paper, "Não será possível desfazer essa ação.", 35, 322, 546, 50, 18, LedgerRed);
            var cancel = LedgerButton(paper, "‹  Cancelar", modal.RemoveFromHierarchy, LedgerTeal, 85, 397, 205);
            bool deleting = false;
            var confirm = LedgerButton(paper, "Excluir mundo", () =>
            {
                if (deleting) return;
                deleting = true;
                cancel.SetEnabled(false);
                try { delete(); }
                catch (IOException) { Failed(); }
                catch (UnauthorizedAccessException) { Failed(); }
            }, LedgerRed, 320, 397, 205);
            confirm.SetEnabled(false);
            confirm.schedule.Execute(() => confirm.SetEnabled(true)).StartingIn(350);
            modal.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                evt.StopPropagation();
                modal.RemoveFromHierarchy();
            }, TrickleDown.TrickleDown);
            cancel.Focus();

            void Failed()
            {
                note.text = "Não foi possível concluir a exclusão. Confira o acesso aos arquivos.";
                deleting = false;
                cancel.SetEnabled(true);
            }
        }

        public void ShowVersions(List<SaveInfo> saves, Action<string> load, Action back, bool paused = false)
        {
            VisualElement host;
            if (paused)
            {
                _pause.Clear();
                _pauseBack = back;
                host = _pause;
            }
            else
            {
                MenuBackdrop(true);
                host = _menu;
            }

            int width = paused ? 510 : 1120;
            int height = paused ? 725 : 528;
            // A folha da pausa se mantém no lado direito, inclusive quando o painel é reduzido.
            var root = LedgerCanvas(host, paused ? 1420 : width, height);
            var paper = LedgerPaperAt(root, paused ? 894 : 0, 0, width, height);
            LedgerHeading(paper, "Versões da vila", 22, 16, width - 58, 54, 34, SettingsInk);
            var list = new ScrollView(ScrollViewMode.Vertical) { name = "lista-versoes" };
            Cozy.StyleScroll(list);
            list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            int listWidth = paused ? 446 : 462;
            AtlasAt(paper, list, 24, paused ? 427 : 87, listWidth, paused ? 206 : 348);
            int previewX = paused ? 26 : 530;
            int previewY = paused ? 80 : 89;
            int previewWidth = paused ? 428 : 525;
            int previewHeight = paused ? 226 : 244;
            var preview = new VisualElement { name = "previa-versao" };
            AtlasAt(paper, preview, previewX, previewY, previewWidth, 340);
            var photos = new Texture2D[saves.Count];
            var rows = new List<Button>();
            int selected = 0;
            bool opened = false;
            for (int i = 0; i < saves.Count; i++)
            {
                int index = i;
                SaveInfo save = saves[i];
                photos[i] = OwnPicture(root, GameBootstrap.LoadPicture(save.Folder));
                var button = AtlasButton(save.Auto ? "Automático" : "Manual", () => Select(index), Cozy.Mel, SettingsInk);
                button.style.height = 64;
                button.style.flexShrink = 0;
                button.style.paddingLeft = 112;
                button.style.paddingRight = 112;
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                button.style.marginBottom = 6;
                button.tooltip = SaveDate(save);
                LedgerPhoto(button, photos[i], 6, 5, 91, 48, "—");
                LedgerHeading(button, SaveDate(save, "dd/MM HH:mm"), listWidth - 122, 6, 102, 45, 14, LedgerTeal);
                button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = Color.Lerp(RowColor(index), Color.white, .18f));
                button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = RowColor(index));
                rows.Add(button);
                list.Add(button);
            }
            if (saves.Count == 0)
                list.Add(Cozy.Text("Ainda não há versões salvas para esta vila.", 20, SettingsInk));
            else Select(0);
            int buttonsX = paused ? 48 : 583;
            int buttonsY = paused ? 648 : 415;
            LedgerButton(paper, "‹  Voltar", back, LedgerTeal, buttonsX, buttonsY, 183);
            var open = LedgerButton(paper, "Carregar", () =>
            {
                if (opened) return;
                string folder = saves[selected].Folder;
                if (paused) ConfirmPausedLoad(folder, load, back);
                else { opened = true; load(folder); }
            }, Cozy.Mel, buttonsX + 211, buttonsY, 183);
            open.SetEnabled(saves.Count > 0);

            Color RowColor(int index) => index == selected ? Cozy.Hex(0xE9C980) : Cozy.Hex(0xEFD8A6);

            void Select(int index)
            {
                selected = index;
                for (int i = 0; i < rows.Count; i++)
                    rows[i].style.backgroundColor = RowColor(i);
                var info = saves[index];
                preview.Clear();
                LedgerPhoto(preview, photos[index], 0, 0, previewWidth, previewHeight);
                LedgerHeading(preview, info.Village, 0, previewHeight + 4, previewWidth, 48, 30, LedgerTeal);
                LedgerHeading(preview, $"{SaveFacts(info)}  •  {SaveDate(info)}", 0, previewHeight + 53, previewWidth, 32, 16, SettingsInk);
            }
        }

        void ShowPausedVersions() =>
            ShowVersions(SaveSlots.Versions(SaveSlots.Root, GameBootstrap.CurrentName), GameBootstrap.OpenVersion, ShowPauseCard, paused: true);

        void ConfirmPausedLoad(string folder, Action<string> load, Action back)
        {
            var modal = LedgerModal(_pause);
            var root = LedgerCanvas(modal, 610, 252);
            var paper = LedgerPaperAt(root, 0, 0, 610, 252);
            void Cancel()
            {
                modal.RemoveFromHierarchy();
                _pauseBack = back;
            }
            _pauseBack = Cancel;
            LedgerHeading(paper, "Carregar esta versão?", 20, 23, 555, 53, 33, SettingsInk);
            LedgerHeading(paper, "O progresso da partida atual desde o último salvamento será perdido.", 43, 83, 510, 70, 20, SettingsInk);
            LedgerButton(paper, "Cancelar", Cancel, LedgerTeal, 95, 165, 180).Focus();
            bool opening = false;
            LedgerButton(paper, "Carregar", () =>
            {
                if (opening) return;
                opening = true;
                load(folder);
            }, Cozy.Mel, 320, 165, 180);
        }

        void SaveAndLeave()
        {
            if (GameBootstrap.Save()) GameBootstrap.ReturnAfterPicture();
            else ShowSaveFailure();
        }

        void ShowSaveFailure()
        {
            ShowPauseCard();
            var modal = LedgerModal(_pause);
            var root = LedgerCanvas(modal, 896, 491);
            var paper = LedgerPaperAt(root, 0, 0, 896, 491);
            _pauseBack = ShowPauseCard;
            CurrentLedgerPhoto(root, paper, 41, 73, 331, 285);
            LedgerHeading(paper, GameBootstrap.CurrentName, 38, 358, 334, 48, 28, SettingsInk);
            LedgerHeading(paper, "Partida pausada", 38, 405, 334, 27, 17, LedgerTeal);
            AtlasAt(paper, Illustration("FaixaVinho", 67, 85), 605, 6, 67, 85);
            AtlasAt(paper, Cozy.Icon("icons/aviso", Cozy.Mel, 34), 621, 23, 34, 34);
            LedgerHeading(paper, "Falha ao salvar", 409, 98, 460, 54, 39, LedgerRed);
            LedgerHeading(paper, "A vila continua aberta e pausada.", 419, 151, 438, 39, 22, SettingsInk);
            LedgerHeading(paper, "Confira o espaço livre no disco e tente de novo.", 419, 192, 438, 49, 19, SettingsInk);
            LedgerButton(paper, "Tentar novamente", SaveAndLeave, Cozy.Mel, 498, 261, 280);
            LedgerButton(paper, "Salvar como…", () => ShowSaveAs(leave: true), LedgerTeal, 498, 322, 280);
            LedgerButton(paper, "‹  Voltar à pausa", ShowPauseCard, Cozy.Madeira, 498, 383, 280);
        }

        void ShowSaveAs(string text = null, bool leave = false, string error = "")
        {
            _pause.Clear();
            Action back = leave ? ShowSaveFailure : ShowPauseCard;
            _pauseBack = back;
            var root = LedgerCanvas(_pause, 540, 300);
            var paper = LedgerPaperAt(root, 0, 0, 540, 300);
            LedgerHeading(paper, "Salvar como", 23, 26, 480, 57, 34, SettingsInk);
            var field = Cozy.Field(text ?? GameBootstrap.CurrentName, 32);
            AtlasAt(paper, field, 49, 99, 428, 48);
            var note = LedgerHeading(paper, error, 49, 151, 428, 43, 18, LedgerRed);
            LedgerButton(paper, "‹  Voltar", back, LedgerTeal, 65, 209, 170);
            LedgerButton(paper, "Salvar", () =>
            {
                string name = field.value.Trim();
                if (name.Length == 0) { note.text = "Digite um nome para a vila."; return; }
                SaveInfo? existing = SaveSlots.FindName(SaveSlots.Root, name);
                if (existing.HasValue) ShowReplaceSave(name, existing.Value, leave);
                else FinishSaveAs(name, leave, replace: false);
            }, Cozy.Mel, 287, 209, 170);
        }

        void FinishSaveAs(string name, bool leave, bool replace)
        {
            if (!GameBootstrap.SaveAs(name, replace))
            {
                ShowSaveAs(name, leave, "Não foi possível gravar. Confira o acesso ao disco.");
                return;
            }
            if (leave) GameBootstrap.ReturnAfterPicture();
            else ShowPauseCard();
        }

        void ShowReplaceSave(string typed, SaveInfo saved, bool leave)
        {
            ShowPauseCard();
            var modal = LedgerModal(_pause);
            var root = LedgerCanvas(modal, 906, 580);
            var paper = LedgerPaperAt(root, 0, 0, 906, 580);
            Action edit = () => ShowSaveAs(typed, leave);
            _pauseBack = edit;
            int left = 64, right = 478, photoWidth = 350;
            var current = SaveSlots.Describe(Em, GameBootstrap.CurrentName);
            AtlasAt(paper, Illustration("FaixaVinho", 67, 83), 414, 7, 67, 83);
            AtlasAt(paper, Cozy.Icon("icons/disquete", Cozy.Creme, 32), 431, 23, 32, 32);
            LedgerHeading(paper, $"Substituir “{saved.Village}”?", 43, 95, 807, 62, 37, SettingsInk);
            LedgerHeading(paper, "Versão salva", left, 156, photoWidth, 35, 22, LedgerTeal);
            LedgerHeading(paper, "Partida atual", right, 156, photoWidth, 35, 22, LedgerTeal);
            LedgerPhoto(paper, OwnPicture(root, GameBootstrap.LoadPicture(saved.Folder)), left, 195, photoWidth, 173);
            CurrentLedgerPhoto(root, paper, right, 195, photoWidth, 173);
            LedgerHeading(paper, $"{SaveFacts(saved)}  •  {SaveDate(saved, "HH:mm")}", left, 372, photoWidth, 46, 17, SettingsInk);
            LedgerHeading(paper, SaveFacts(current), right, 372, photoWidth, 46, 17, SettingsInk);
            string warning = saved.Auto
                ? "A partida atual será gravada como versão manual. O salvamento automático continua disponível."
                : $"A versão manual salva será substituída. A partida atual está no dia {current.Day}.";
            LedgerHeading(paper, warning, 60, 422, 772, 58, 20, LedgerRed);
            LedgerButton(paper, "Editar nome", edit, LedgerTeal, 206, 495, 220).Focus();
            bool writing = false;
            LedgerButton(paper, "Substituir", () =>
            {
                if (writing) return;
                writing = true;
                FinishSaveAs(typed, leave, replace: true);
            }, LedgerRed, 465, 495, 220);
        }

        public void ShowLoading(string text, Action back = null, string detail = null) =>
            DrawTravel(null, text, back, detail);

        public void ShowWorldGen(WorldGenMap map, string title) => DrawTravel(map, title, null, null);

        void DrawTravel(WorldGenMap map, string text, Action back, string detail)
        {
            MenuBackdrop(true);
            var root = LedgerCanvas(_menu, 1320, 592);
            LedgerBook(root, 0, 0, 1320, 592);
            var view = new Image
            {
                image = map != null ? map.Texture : Resources.Load<Texture2D>("Inicio"),
                scaleMode = map != null ? ScaleMode.ScaleToFit : ScaleMode.ScaleAndCrop,
                pickingMode = PickingMode.Ignore,
            };
            view.style.backgroundColor = Cozy.Hex(0xD6BF94);
            Cozy.Border(view, SettingsInk, 4);
            AtlasAt(root, view, 90, 54, 465, 483);
            AtlasAt(root, Cozy.Icon(back == null ? "icons/arvore" : "icons/disquete", LedgerTeal, 62), 953, 80, 62, 62);
            LedgerHeading(root, back == null ? "Um novo vale" : text, 715, 156, 530, 110, 39, SettingsInk);
            _genTitle = LedgerHeading(root, back == null ? text : detail, 720, 278, 520, 76, 27, LedgerTeal);
            _travelFill = null;
            _genDetail = null;
            if (back != null) LedgerButton(root, "‹  Voltar ao menu", back, Cozy.Mel, 861, 380, 246);
            else
            {
                var track = SettingsBlock(Cozy.Hex(0xD6BF94));
                Cozy.Border(track, SettingsInk, 2);
                AtlasAt(root, track, 770, 363, 422, 19);
                _travelFill = SettingsBlock(LedgerTeal);
                _travelFill.style.width = 0;
                _travelFill.style.height = Length.Percent(100);
                track.Add(_travelFill);
                _genDetail = LedgerHeading(root, "", 720, 390, 520, 47, 19, SettingsInk);
                LedgerHeading(root, "Use a roda do mouse para aproximar a câmera.", 720, 477, 520, 42, 17, SettingsInk);
            }
        }

        public void SetTravelProgress(string title, int done, int total, string units = "etapas prontas")
        {
            SetWorldGenText(title, $"{done} de {total} {units}");
            if (_travelFill != null && total > 0)
                _travelFill.style.width = Length.Percent(Mathf.Clamp01((float)done / total) * 100);
        }
    }
}

