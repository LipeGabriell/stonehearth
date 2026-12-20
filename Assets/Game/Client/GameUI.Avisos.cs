using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Avisos A (escolhido em 20/12): uma pilha só, sob o relógio, com os avisos ativos que pedem
    /// decisão: emboscada, posto atacado ou tomado, o estandarte (sendo tomado, com o chefe, com os
    /// orcs) e a seca próxima. Vermelho para ataque, mel para o resto. O aviso abre a janela dele uma
    /// vez e pausa; fechada, ele fica como linha na pilha (um clique reabre) até acabar.
    /// O estandarte com os orcs (Estandarte Dias A) é a linha maior da pilha, com os dias e Retomar.
    /// </summary>
    public partial class GameUI
    {
        struct Aviso
        {
            public string Key, Title, Sub, Chip, Icon, Window;
            public bool Red, Meter, Days;
            public float Fill;
            public int3 Spot;
            public Entity Post;
        }

        readonly List<Aviso> _avisos = new List<Aviso>();
        readonly HashSet<string> _avisoOpened = new HashSet<string>();
        readonly HashSet<string> _avisoLive = new HashSet<string>();
        VisualElement _avisoStack, _bannerTag;
        string _avisoShown;
        /// <summary>A velocidade de antes da pausa de um aviso (0: nenhum aviso pausou).</summary>
        float _alarmResume;
        int _droughtOn = -1;
        int3 _alarmSpot;
        Entity _alarmPost;

        /// <summary>As chaves dos avisos ativos (os testes de captura as leem).</summary>
        public IEnumerable<string> AvisoKeys { get { foreach (Aviso a in _avisos) yield return a.Key; } }

        /// <summary>A janela de uma emboscada num ponto (os testes de captura a abrem direto).</summary>
        public void OpenAmbush(int3 spot)
        {
            _alarmSpot = spot;
            OpenWindow("emboscada");
        }

        static bool IsAlarm(string kind) => kind is "emboscada" or "posto-atacado" or "posto-tomado" or "seca" or "atacar" or "atacar-fora" or "milicia";

        /// <summary>As fichas que ficam ao lado do que mostram no mundo (não no meio da tela).</summary>
        static bool BesideWorld(string kind) => kind is "posto-tomado" or "atacar-fora" or "maquina";

        static float AlarmWidth(string kind) => kind switch
        {
            "emboscada" => 620,
            "posto-atacado" => 640,
            "posto-tomado" => 440,
            "seca" => 420,
            "atacar" => 980,
            "atacar-fora" => 430,
            "milicia" => 720,
            _ => 900,
        };

        VisualElement BuildAvisos()
        {
            _avisoStack = Cozy.Column();
            _avisoStack.style.width = 320;
            _avisoStack.pickingMode = PickingMode.Ignore;
            // Estandarte Medidor B: o medidor sobre o estandarte no mundo enquanto é tomado.
            _bannerTag = Cozy.Column();
            _bannerTag.pickingMode = PickingMode.Ignore;
            _bannerTag.style.position = Position.Absolute;
            _bannerTag.style.width = 200;
            _bannerTag.style.backgroundColor = Cozy.Barra;
            Cozy.Border(_bannerTag, Cozy.AlarmeVivo, 2f);
            _bannerTag.style.paddingLeft = _bannerTag.style.paddingRight = 8;
            _bannerTag.style.paddingTop = _bannerTag.style.paddingBottom = 6;
            _bannerTag.style.display = DisplayStyle.None;
            _hud.Add(_bannerTag);
            return _avisoStack;
        }

        // ------------------------------------------------------------------ quais avisos

        void CollectAvisos(EntityManager em, List<Aviso> into)
        {
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;

            // Emboscadas na estrada (carroça nossa ou caravana vizinha perto de nós).
            var sides = new List<Entity>();
            List<Entity> carts = Carts.All(em);
            foreach (Entity m in Ambushes.Meetings(em))
            {
                Ambushes.Sides(em, m, sides);
                int orcs = 0, ours = 0;
                bool village = false, neighbour = false;
                foreach (Entity g in sides)
                {
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    if (t.Faction == TravelFaction.Village) village = true;
                    if (t.Faction == TravelFaction.Neighbour) neighbour = true;
                    foreach (TravelMember x in em.GetBuffer<TravelMember>(g, true))
                    {
                        if (!Travel.Standing(em, x.Member)) continue;
                        if (t.Faction == TravelFaction.Orcs) orcs++;
                        else ours++;
                    }
                }
                if (!village && !neighbour) continue;
                int3 spot = em.GetComponentData<TravelMeeting>(m).Cell;
                if (neighbour && !village && Ambushes.SettlementDistance(em, VillagerBody.Centre(spot)) > CartRules.NeighbourHelpReach) continue;
                bool cart = false;
                foreach (Entity c in carts) if (Ambushes.MeetingOf(em, c) == m) cart = true;
                into.Add(new Aviso
                {
                    Key = $"emb:{spot.x},{spot.y},{spot.z}", Red = true, Icon = "icons/espadas", Window = "emboscada", Spot = spot,
                    Title = cart ? "Carroça emboscada" : neighbour && !village ? "Caravana vizinha em apuros" : "Emboscada na estrada",
                    Sub = $"{orcs} {(orcs == 1 ? "orc" : "orcs")} · {(cart ? "escolta" : "nossos")} {ours}", Chip = "ajuda",
                });
            }

            // Postos atacados e tomados.
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                string name = Outposts.Name(em, post);
                if (p.Phase == OutpostPhase.Founded && PostRaids.UnderAttack(em, post))
                {
                    PostThreat t = PostRaids.Threat(em, post);
                    string sub = t.EmptySince > 0 ? $"tomado em {math.max(0, (int)math.ceil(OutpostRules.TakeSeconds - (now - t.EmptySince)))} s" : "sob ataque";
                    into.Add(new Aviso { Key = $"atk:{p.Site.x},{p.Site.z}", Red = true, Icon = "icons/espadas", Window = "posto-atacado", Post = post, Spot = p.Site, Title = $"{name} atacado", Sub = sub, Chip = "reforço" });
                }
                else if (p.Phase == OutpostPhase.Taken)
                {
                    int left = PostRaids.DaysLeft(em, post, now);
                    into.Add(new Aviso { Key = $"tom:{p.Site.x},{p.Site.z}", Red = true, Icon = "icons/flag", Window = "posto-tomado", Post = post, Spot = p.Site, Title = $"{name} tomado", Sub = $"levam tudo em {left} {(left == 1 ? "dia" : "dias")}", Chip = "retomar" });
                }
            }

            // O estandarte.
            BannerState s = Banners.Of(em);
            if (s.Place == BannerPlace.Home && s.Capture > 0f)
                into.Add(new Aviso { Key = "med", Red = true, Meter = true, Icon = "icons/flag", Fill = s.Capture / Combat.BannerCaptureSeconds, Spot = Banners.HomeCell(em), Title = "Tomando" });
            else if (s.Place == BannerPlace.Chief)
                into.Add(new Aviso { Key = "chefe", Red = true, Icon = "icons/flag", Title = "Estandarte com o chefe", Sub = "a caminho do acampamento", Chip = "ver" });
            else if (Banners.AtTheCamp(em))
            {
                int days = s.Deadline > 0 ? (int)math.ceil(math.max(0.0, s.Deadline - now) / WorldTime.DayLength) : (int)Combat.BannerDays;
                into.Add(new Aviso { Key = "dias", Red = true, Days = true, Icon = "icons/flag", Window = "atacar", Title = "Estandarte com os orcs", Sub = $"faltam {days} {(days == 1 ? "dia" : "dias")}", Fill = days, Chip = "retomar" });
            }

            // A seca prevista (hoje conta como "em 0 dias": só se avisa a partir de amanhã).
            Weather w = WeatherSystem.Of(em);
            if (!w.Drought && _droughtOn >= 1 && _droughtOn < _forecastDryness.Length)
            {
                int rivers = Mathf.RoundToInt(WeatherRules.SpringFactor(_forecastDryness[_droughtOn]) * 100f);
                into.Add(new Aviso { Key = "seca", Icon = "icons/sol", Window = "seca", Title = _droughtOn == 1 ? "Seca amanhã" : $"Seca em {_droughtOn} dias", Sub = $"rios a {rivers}%", Chip = "ver" });
            }
        }

        // ------------------------------------------------------------------ a pilha

        void RefreshAvisos()
        {
            EntityManager em = Em;
            _avisos.Clear();
            CollectAvisos(em, _avisos);
            _avisoLive.Clear();
            foreach (Aviso a in _avisos) _avisoLive.Add(a.Key);
            _avisoOpened.RemoveWhere(k => !_avisoLive.Contains(k));

            bool alarmOpen = WindowOpen && IsAlarm(_windowKind);
            // Uma vez: o aviso novo abre a sua janela e pausa (um de cada vez).
            if (!alarmOpen && !Paused && !_defeatShown)
                foreach (Aviso a in _avisos)
                {
                    if (_avisoOpened.Contains(a.Key)) continue;
                    _avisoOpened.Add(a.Key);
                    if (a.Red && a.Window != null)
                    {
                        float scale = em.GetComponentData<ColonyClock>(Colony.Ensure(em)).TimeScale;
                        if (scale > 0f) { _alarmResume = scale; SetSpeed(0f); }
                        OpenAviso(a);
                        alarmOpen = true;
                    }
                    else if (a.Red) OpenAviso(a); // sem janela: a câmera vai até lá
                    break;
                }
            // Fechada a janela, o jogo volta à velocidade de antes.
            if (_alarmResume > 0f && !alarmOpen)
            {
                if (em.GetComponentData<ColonyClock>(Colony.Ensure(em)).TimeScale <= 0f && !Paused) SetSpeed(_alarmResume);
                _alarmResume = 0f;
            }

            var sig = new System.Text.StringBuilder();
            foreach (Aviso a in _avisos) sig.Append(a.Key).Append('|').Append(a.Sub).Append('|').Append(Mathf.RoundToInt(a.Fill * 30f)).Append(';');
            string shown = sig.ToString();
            if (shown == _avisoShown) return;
            _avisoShown = shown;
            _avisoStack.Clear();
            foreach (Aviso a in _avisos) _avisoStack.Add(a.Days ? DaysCard(em, a) : AvisoRow(a));
        }

        VisualElement AvisoRow(Aviso a)
        {
            var row = Cozy.Row(0);
            row.style.marginTop = 6;
            row.style.marginBottom = 0;
            row.style.alignItems = Align.Center;
            row.style.paddingLeft = row.style.paddingRight = 8;
            row.style.paddingTop = row.style.paddingBottom = 6;
            row.style.backgroundColor = Cozy.Fundo;
            Cozy.Border(row, a.Red ? Cozy.AlarmeVivo : Cozy.Mel, 2f);
            row.pickingMode = PickingMode.Position;
            row.tooltip = a.Meter ? "Ir até o estandarte" : "Abrir de novo";
            Aviso self = a;
            row.RegisterCallback<ClickEvent>(_ => OpenAviso(self));
            VisualElement icon = Cozy.Icon(a.Icon, a.Red ? Cozy.Telha : Cozy.Mel, 24f);
            icon.style.marginRight = 8;
            row.Add(icon);
            if (a.Meter)
            {
                row.Add(Cozy.Meter(a.Fill, Cozy.AlarmeVivo, 12f, 120f));
                return row;
            }
            var text = Cozy.Column();
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            text.pickingMode = PickingMode.Ignore;
            text.Add(Cozy.Text(a.Title, 12f, Cozy.Creme, bold: true));
            if (a.Sub != null) text.Add(Cozy.Txt(a.Sub, 12f, Cozy.CremeSuave));
            row.Add(text);
            if (a.Chip != null) row.Add(Cozy.Chip(a.Chip));
            return row;
        }

        /// <summary>Estandarte Dias A, como linha da pilha: os dias em quadrados, o que a vila perde e Retomar.</summary>
        VisualElement DaysCard(EntityManager em, Aviso a)
        {
            int left = (int)a.Fill, total = (int)Combat.BannerDays;
            var card = Cozy.Column();
            card.style.marginTop = 6;
            card.style.paddingLeft = card.style.paddingRight = 12;
            card.style.paddingTop = card.style.paddingBottom = 8;
            card.style.backgroundColor = Cozy.Barra;
            Cozy.Border(card, Cozy.AlarmeVivo, 2f);
            card.pickingMode = PickingMode.Position;
            var head = Cozy.Row(0);
            head.style.alignItems = Align.Center;
            head.style.marginBottom = 8;
            VisualElement icon = Cozy.Icon(a.Icon, Cozy.Telha, 20f);
            icon.style.marginRight = 6;
            head.Add(icon);
            Label title = Cozy.Text(a.Title, 13f, Cozy.Creme, bold: true);
            title.style.flexGrow = 1;
            head.Add(title);
            head.Add(Cozy.Text($"{left} {(left == 1 ? "dia" : "dias")}", 13f, Cozy.AlarmeVivo, bold: true));
            card.Add(head);
            var squares = Cozy.Row(0);
            squares.style.marginBottom = 8;
            for (int i = 0; i < total; i++)
            {
                var sq = new VisualElement { pickingMode = PickingMode.Ignore };
                sq.style.width = sq.style.height = 22;
                sq.style.marginRight = 4;
                sq.style.backgroundColor = i < total - left ? Cozy.AlarmeVivo : Cozy.Fundo;
                Cozy.Border(sq, Cozy.Moldura, 2f);
                squares.Add(sq);
            }
            card.Add(squares);
            var lose = Cozy.Row(0);
            lose.style.flexWrap = Wrap.Wrap;
            lose.style.marginBottom = 4;
            foreach (string what in new[] { $"ânimo {Combat.LostBannerMood}".Replace("-", "−"), "sem novos moradores", "título parado" })
            {
                VisualElement chip = Cozy.Chip(what, Cozy.ChipKind.Alarm);
                chip.style.marginRight = 4;
                chip.style.marginBottom = 4;
                lose.Add(chip);
            }
            card.Add(lose);
            Button retake = Cozy.Btn("Retomar o estandarte", () => OpenAviso(a), Cozy.BtnKind.Alarm, "icons/espadas", iconTint: Cozy.Creme);
            card.Add(retake);
            return card;
        }

        /// <summary>Abrir (de novo) o que o aviso mostra.</summary>
        void OpenAviso(Aviso a)
        {
            EntityManager em = Em;
            switch (a.Window)
            {
                case "emboscada":
                    _alarmSpot = a.Spot;
                    OpenWindow("emboscada");
                    return;
                case "posto-atacado":
                case "posto-tomado":
                    _alarmPost = a.Post;
                    OpenWindow(a.Window);
                    return;
                case "atacar":
                    OpenAttack(CampObjective.Banner);
                    return;
                case "seca":
                    OpenWindow("seca");
                    return;
            }
            if (a.Key == "med")
            {
                int3 c = Banners.HomeCell(em);
                Rig?.MoveTo(new Vector3(c.x + 0.5f, c.y + 1f, c.z + 0.5f));
            }
            else if (a.Key == "chefe")
            {
                Entity chief = Banners.Chief(em);
                if (chief != Entity.Null) { float3 p = em.GetComponentData<Raider>(chief).Position; Rig?.MoveTo(new Vector3(p.x, p.y + 1f, p.z)); }
            }
        }

        // ------------------------------------------------------------------ por quadro

        /// <summary>O medidor sobre o estandarte e as fichas que ficam ao lado do que mostram.</summary>
        void UpdateAlarmSheets()
        {
            EntityManager em = Em;
            BannerState s = Banners.Of(em);
            bool taking = s.Place == BannerPlace.Home && s.Capture > 0f;
            int3 home = Banners.HomeCell(em);
            if (taking && WorldToPanel(new Vector3(home.x + 0.5f, home.y + 4f, home.z + 0.5f), out Vector2 at))
            {
                _bannerTag.style.display = DisplayStyle.Flex;
                _bannerTag.style.left = at.x - 100f;
                _bannerTag.style.top = at.y - 70f;
                string key = Mathf.FloorToInt(s.Capture).ToString();
                if (_bannerTag.userData as string != key)
                {
                    _bannerTag.userData = key;
                    _bannerTag.Clear();
                    var line = Cozy.Row(0);
                    line.style.marginBottom = 4;
                    Label word = Cozy.Text("Tomando", 12f, Cozy.AlarmeVivo, bold: true);
                    word.style.flexGrow = 1;
                    line.Add(word);
                    line.Add(Cozy.Text($"{Mathf.FloorToInt(s.Capture)} / {Combat.BannerCaptureSeconds:0} s", 12f, Cozy.Creme, bold: true));
                    _bannerTag.Add(line);
                    _bannerTag.Add(Cozy.Meter(s.Capture / Combat.BannerCaptureSeconds, Cozy.AlarmeVivo, 12f));
                }
            }
            else _bannerTag.style.display = DisplayStyle.None;

            if (!WindowOpen || !BesideWorld(_windowKind)) return;
            int3 spot;
            if (_windowKind == "posto-tomado")
            {
                if (_alarmPost == Entity.Null || !em.Exists(_alarmPost)) return;
                spot = em.GetComponentData<Outpost>(_alarmPost).Site;
            }
            else if (_windowKind == "maquina")
            {
                if (_engine == Entity.Null || !em.Exists(_engine) || !em.HasComponent<Hearth.Voxels.Mechanics.MechanicalPart>(_engine)) return;
                spot = em.GetComponentData<Hearth.Voxels.Mechanics.MechanicalPart>(_engine).Anchor;
            }
            else
            {
                if (!OrcCamps.Has(em, out _, out OrcCamp camp) || !camp.Built) return;
                spot = camp.Center;
            }
            float left = 0f, top = 0f;
            if (WorldToPanel(new Vector3(spot.x + 0.5f, spot.y + 1f, spot.z + 0.5f), out Vector2 panel))
            {
                left = panel.x + 110f;
                top = panel.y - 120f;
            }
            float width = _root.layout.width > 0f ? _root.layout.width : 1600f, height = _root.layout.height > 0f ? _root.layout.height : 900f;
            float ww = _window.layout.width > 0f ? _window.layout.width : 440f, wh = _window.layout.height > 0f ? _window.layout.height : 300f;
            _window.style.left = math.clamp(left, 12f, math.max(12f, width - ww - 12f));
            _window.style.top = math.clamp(top, 80f, math.max(80f, height - wh - 120f));
        }

        // ------------------------------------------------------------------ peças das janelas

        /// <summary>O topo da janela em vermelho (as janelas de ataque).</summary>
        void AlarmHeader() => _windowTitle.parent.style.backgroundColor = Cozy.Hex(0x7A2A22);

        void AlarmWindow()
        {
            switch (_windowKind)
            {
                case "emboscada": AmbushWindow(); break;
                case "posto-atacado": PostAttackedWindow(); break;
                case "posto-tomado": PostTakenWindow(); break;
                case "seca": DroughtWindow(); break;
                case "atacar": AttackWindow(); break;
                case "atacar-fora": AttackOutWindow(); break;
                case "milicia": MilitiaWindow(); break;
            }
        }

        /// <summary>Quem a janela marcou para ir (Emboscada B, Posto atacado B, Atacar A).</summary>
        readonly HashSet<Entity> _picked = new HashSet<Entity>();
        string _pickedFor;

        /// <summary>Uma janela nova de escolha começa com todos os prontos marcados.</summary>
        void PickFor(string key, List<Entity> ready)
        {
            if (_pickedFor != key)
            {
                _pickedFor = key;
                _picked.Clear();
                foreach (Entity v in ready) _picked.Add(v);
                return;
            }
            _picked.RemoveWhere(v => !ready.Contains(v));
        }

        /// <summary>Uma linha de lutador: a marca, o retrato, o nome, a vida (opcional) e uma etiqueta.</summary>
        VisualElement FighterRow(Entity v, bool first, bool fit, bool health, string chip, Cozy.ChipKind kind)
        {
            EntityManager em = Em;
            Villager who = em.GetComponentData<Villager>(v);
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.alignItems = Align.Center;
            row.style.paddingLeft = row.style.paddingRight = 10;
            row.style.paddingTop = row.style.paddingBottom = 6;
            if (!first)
            {
                row.style.borderTopWidth = 2;
                row.style.borderTopColor = Cozy.Divisor;
            }
            bool on = fit && _picked.Contains(v);
            Label box = Cozy.Text(on ? "✓" : "", 14f, Cozy.Tinta, bold: true);
            box.style.width = box.style.height = 22;
            box.style.marginRight = 8;
            box.style.unityTextAlign = TextAnchor.MiddleCenter;
            box.pickingMode = PickingMode.Ignore;
            box.style.backgroundColor = on ? Cozy.Mel : Cozy.Fundo;
            Cozy.Border(box, Cozy.MadeiraClara, 2f);
            row.Add(box);
            var face = new VisualElement();
            face.style.width = face.style.height = 30;
            face.style.marginRight = 8;
            face.style.alignItems = Align.Center;
            face.style.justifyContent = Justify.Center;
            face.style.backgroundColor = Cozy.Madeira;
            Cozy.Border(face, Cozy.Moldura, 2f);
            face.Add(Cozy.ProfessionIcon(who.Profession, 24f));
            row.Add(face);
            Label name = Cozy.Text(who.Name.ToString(), 13f, Cozy.Creme, bold: true);
            name.style.width = 90;
            row.Add(name);
            if (health)
            {
                float h = em.HasComponent<VillagerNeeds>(v) ? em.GetComponentData<VillagerNeeds>(v).Health : 0f;
                VisualElement bar = Cozy.Meter(em.HasComponent<KnockedOut>(v) ? 0f : h, Cozy.Telha, 12f);
                bar.style.marginRight = 10;
                row.Add(bar);
            }
            else row.Add(Cozy.Grow());
            if (chip != null) row.Add(Cozy.Chip(chip, kind));
            if (!fit) row.style.opacity = 0.42f;
            else
            {
                row.pickingMode = PickingMode.Position;
                row.RegisterCallback<ClickEvent>(_ =>
                {
                    if (!_picked.Remove(v)) _picked.Add(v);
                    RenderWindow();
                });
            }
            return row;
        }

        static string PtMinutes(float minutes)
        {
            if (minutes < 60f) return $"{math.max(1, Mathf.RoundToInt(minutes))} min";
            float hours = minutes / 60f;
            return hours < 10f ? $"{hours.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))} h" : $"{Mathf.RoundToInt(hours)} h";
        }

        /// <summary>Uma fila de etiquetas que quebra a linha.</summary>
        static VisualElement ChipLine(params VisualElement[] chips)
        {
            var line = Cozy.Row(0);
            line.style.flexWrap = Wrap.Wrap;
            line.style.marginBottom = 8;
            foreach (VisualElement c in chips)
            {
                if (c == null) continue;
                c.style.marginRight = 6;
                c.style.marginBottom = 4;
                line.Add(c);
            }
            return line;
        }
    }
}
