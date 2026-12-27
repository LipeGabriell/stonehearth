using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The small menus over the bar (Colher, Zonas, Defesa), laid out as Stonehearth's: one strip
    /// of square tool icons, the chosen tool's palette under it (only what it needs), and a line of
    /// state at the foot (the season and the rain, the danger).
    /// </summary>
    public partial class GameUI
    {
        static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>The body of a strip menu: the cloth round it (Cozy.PainelTecido) is its frame.</summary>
        VisualElement StripPanel(float width)
        {
            VisualElement panel = Cozy.Column();
            panel.style.width = width;
            panel.pickingMode = PickingMode.Position;
            return panel;
        }

        /// <summary>A square tool of the strip: icon, a short name under it, the shortcut in the tooltip.</summary>
        static VisualElement StripTool(string label, VisualElement icon, bool on, System.Action pick, string tip, string key = null)
        {
            VisualElement b = Cozy.Tile(70f, 62f, pick, chosen: on);
            b.style.marginRight = 4;
            b.style.paddingTop = 5;
            icon.pickingMode = PickingMode.Ignore;
            icon.style.marginRight = 0;
            b.Add(icon);
            Label name = Cozy.Txt(label, 11f, on ? Cozy.Mel : Cozy.Creme);
            name.pickingMode = PickingMode.Ignore;
            name.style.whiteSpace = WhiteSpace.NoWrap;
            b.Add(name);
            b.tooltip = tip + (string.IsNullOrEmpty(key) ? "" : $" ({key})");
            return b;
        }

        static VisualElement StripGap()
        {
            var gap = new VisualElement();
            gap.style.width = 1;
            gap.style.height = 44;
            gap.style.marginLeft = gap.style.marginRight = 5;
            gap.style.backgroundColor = Cozy.MadeiraClara;
            return gap;
        }

        /// <summary>The palette box under the strip: a title, a line saying what to do, then rows.</summary>
        static VisualElement StripPalette(string title, string tip)
        {
            var box = Cozy.Column();
            box.style.marginTop = 8;
            box.style.backgroundColor = Cozy.Fundo;
            Cozy.Border(box, Cozy.Moldura, 2f, 5f);
            box.style.paddingLeft = box.style.paddingRight = 10;
            box.style.paddingTop = box.style.paddingBottom = 8;
            box.Add(Cozy.Heading(title, 16f));
            if (!string.IsNullOrWhiteSpace(tip))
                box.Add(Cozy.Txt(tip, 12f, Cozy.CremeSuave, wrap: true));
            return box;
        }

        /// <summary>A line of state at the foot of a strip menu.</summary>
        static VisualElement StripFoot()
        {
            var foot = Cozy.Row(6);
            foot.style.alignItems = Align.Center;
            foot.style.marginTop = 8;
            foot.style.paddingTop = 6;
            foot.style.borderTopWidth = 1;
            foot.style.borderTopColor = Cozy.MadeiraClara;
            foot.style.flexWrap = Wrap.Wrap;
            return foot;
        }

        // ------------------------------------------------------------------ colher

        /// <summary>Harvest, as Stonehearth's: fell, gather, dig, plant; the tool in hand framed.</summary>
        void HarvestMenu()
        {
            ToolController tools = ToolController.Instance;
            Tool now = tools != null ? tools.Current : Tool.Select;
            VisualElement panel = StripPanel(530f);
            panel.Add(Cozy.SectionHead("Coleta"));
            var strip = Cozy.Row(0);
            strip.Add(StripTool("Priorizar", Cozy.Icon("icons/urgente", Color.white, 24f), now == Tool.PriorityHaul, () => PickHarvest(Tool.PriorityHaul),
                "Arraste sobre os itens no chão para recolhê-los primeiro."));
            strip.Add(StripTool("Cortar", Cozy.Icon("icons/lumber", Color.white, 24f), now == Tool.Chop, () => PickHarvest(Tool.Chop),
                "Passe sobre as árvores e clique (ou arraste): os lenhadores cortam e as toras vão ao estoque.", KeyBindings.Label(GameAction.Chop)));
            strip.Add(StripTool("Colher", Cozy.Icon("icons/berries", Color.white, 24f), now == Tool.Forage, () => PickHarvest(Tool.Forage),
                "Arbustos, cogumelos e frutíferas maduras: os moradores colhem e levam ao estoque."));
            strip.Add(StripTool("Ervas", Cozy.Icon("icons/sapling", Color.white, 24f), now == Tool.HerbArea, () => PickHarvest(Tool.HerbArea),
                "Arraste a área onde o herborista colhe ervas primeiro."));
            strip.Add(StripGap());
            strip.Add(StripTool("Escavar", Cozy.Icon("icons/ore", Color.white, 24f), now == Tool.Mine, () => PickHarvest(Tool.Mine),
                $"Arraste uma caixa: os mineradores escavam (rocha dá 1 pedra a cada {BuildCredit.RockPerStone} blocos).", KeyBindings.Label(GameAction.Mine)));
            strip.Add(StripGap());
            strip.Add(StripTool("Plantar", Cozy.Icon("icons/sapling", Color.white, 24f), now == Tool.PlantTree, () => PickHarvest(Tool.PlantTree),
                "Clique no chão: um fazendeiro praticante planta uma muda do estoque."));
            panel.Add(strip);

            string tip = now switch
            {
                Tool.PlantTree => $"Mudas no estoque: {Colony.Stock(Em).Get(Item.Sapling)}",
                Tool.HerbArea => $"Ervas no estoque: {Colony.Stock(Em).Get(Item.Herbs)}",
                _ => null,
            };
            if (tip != null)
            {
                VisualElement foot = StripFoot();
                foot.Add(Cozy.Txt(tip, 12f, Cozy.CremeSuave));
                panel.Add(foot);
            }
            _submenu.Add(panel);
        }

        void PickHarvest(Tool tool)
        {
            PickTool(tool);
            OpenSubmenu("colher");
        }

        // ------------------------------------------------------------------ zonas

        /// <summary>Zones, as Stonehearth's: stockpile, field, pasture, coop on the strip; a field's
        /// crops as a palette; the season and the rain at the foot.</summary>
        void ZonesMenu()
        {
            EntityManager em = Em;
            ToolController tools = ToolController.Instance;
            Tool now = tools != null ? tools.Current : Tool.Select;
            if (now == Tool.Stockpile) _zoneKind = "estoque";
            else if (now == Tool.Field) _zoneKind = "campo";
            else if (now == Tool.Pasture) _zoneKind = "pasto";
            else if (now == Tool.Coop) _zoneKind = "galinheiro";
            else if (now == Tool.HuntingArea) _zoneKind = "caca";
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            Weather weather = WeatherSystem.Of(em);
            float weatherGrowth = WeatherSystem.GrowthFactor(weather, time.Seconds);

            VisualElement panel = StripPanel(640f);
            panel.Add(Cozy.SectionHead("Zonas"));
            var strip = Cozy.Row(0);
            void Zone(string key, string label, string icon, Tool tool, string tip, string shortcut = null) =>
                strip.Add(StripTool(label, Cozy.Icon(icon, Color.white, 24f), _zoneKind == key, () => { _zoneKind = key; PickTool(tool); OpenSubmenu("zonas"); }, tip, shortcut));
            Zone("estoque", "Estoque", "icons/zone_stock", Tool.Stockpile, "Arraste no chão: onde os carregadores guardam os itens.", KeyBindings.Label(GameAction.Stockpile));
            Zone("campo", "Campo", "icons/zone_field", Tool.Field, "Arraste no chão: o fazendeiro planta a cultura escolhida.", KeyBindings.Label(GameAction.Field));
            strip.Add(StripGap());
            Zone("pasto", "Pasto", "icons/farm", Tool.Pasture, "Arraste no chão a área das ovelhas (lã). Não precisa de cerca.");
            Zone("galinheiro", "Galinheiro", "icons/farm", Tool.Coop, "Arraste no chão a área das galinhas (ovos). Não precisa de cerca.");
            Zone("caca", "Caça", "icons/flag", Tool.HuntingArea, "Arraste para definir onde o caçador abate cervos e coelhos.");
            panel.Add(strip);
            if (_zoneKind == "caca" && em.HasComponent<HuntingArea>(colony))
                panel.Add(Cozy.Btn("Remover área de caça", () =>
                {
                    if (Em.HasComponent<HuntingArea>(colony)) Em.RemoveComponent<HuntingArea>(colony);
                    OpenSubmenu("zonas");
                }, small: true));
            if (_zoneKind == "caca" && em.HasComponent<HuntingArea>(colony))
            {
                // EXTRA-1 E: spare the females (only males are taken); the region's males and females.
                HuntingArea area = em.GetComponentData<HuntingArea>(colony);
                var spare = Cozy.Row(6);
                spare.style.alignItems = Align.Center;
                spare.style.marginTop = 6;
                spare.Add(Cozy.Btn(area.SpareFemales ? "Poupar fêmeas: sim" : "Poupar fêmeas: não", () =>
                {
                    HuntingArea h = Em.GetComponentData<HuntingArea>(colony);
                    h.SpareFemales = !h.SpareFemales;
                    Em.SetComponentData(colony, h);
                    OpenSubmenu("zonas");
                }, area.SpareFemales ? Cozy.BtnKind.Primary : Cozy.BtnKind.Ghost, small: true));
                string line = Hunting.RegionLine(em, colony, area, out bool onlyFemales);
                spare.Add(Cozy.Txt(area.SpareFemales && onlyFemales ? line + " · só fêmeas por aqui" : line, 12f, Cozy.CremeSuave));
                panel.Add(spare);
            }

            if (_zoneKind == "campo")
            {
                VisualElement box = StripPalette("Cultura", null);
                var crops = Cozy.Row(0);
                crops.style.flexWrap = Wrap.Wrap;
                crops.style.marginTop = 6;
                Crop chosen = tools != null ? tools.FieldCrop : Crop.Wheat;
                float growth = Seasons.Growth(time.Season) * weatherGrowth;
                for (int c = 0; c < Crops.Count; c++)
                {
                    var crop = (Crop)c;
                    Item yield = Crops.Yield(crop, out int count);
                    bool liked = crop != Crop.Fallow && Crops.Likes(crop) == time.Season;
                    float days = growth <= 0f ? 0f : Crops.DaysToGrow(crop) / (growth * (liked ? 1.5f : 1f));
                    Crop pick = crop;
                    VisualElement tile = Cozy.Tile(64f, 70f, () =>
                    {
                        if (ToolController.Instance != null) ToolController.Instance.FieldCrop = pick;
                        PickTool(Tool.Field);
                        OpenSubmenu("zonas");
                    }, chosen: crop == chosen);
                    tile.style.marginRight = 5;
                    tile.style.marginBottom = 4;
                    tile.style.paddingTop = 5;
                    VisualElement icon = crop == Crop.Fallow ? Cozy.Icon("icons/wood", Color.white, 24f) : Cozy.ItemIcon(yield, 24f);
                    icon.pickingMode = PickingMode.Ignore;
                    tile.Add(icon);
                    Label n = Cozy.Txt(Capital(Crops.Name(crop)), 10f, crop == chosen ? Cozy.Mel : Cozy.Creme);
                    n.pickingMode = PickingMode.Ignore;
                    tile.Add(n);
                    Label m = Cozy.Txt(crop == Crop.Fallow ? "—" : growth <= 0f ? "parado" : $"{days.ToString("0.0", PtBr)} d", 9f, liked ? Cozy.Mel : Cozy.CremeSuave);
                    m.pickingMode = PickingMode.Ignore;
                    var time_ = Cozy.Row(2);
                    time_.style.alignItems = Align.Center;
                    time_.style.marginBottom = 0;
                    time_.pickingMode = PickingMode.Ignore;
                    time_.Add(m);
                    if (liked && growth > 0f) time_.Add(Cozy.Icon("icons/estrela", Cozy.Mel, 10f)); // a estação preferida
                    tile.Add(time_);
                    tile.tooltip = crop == Crop.Fallow ? "O campo descansa: nada é plantado nem colhido."
                        : $"{Capital(Crops.Name(crop))}: {Crops.DaysToGrow(crop).ToString("0.##", PtBr)} dias no ritmo normal"
                          + (growth > 0f ? $", agora uns {days.ToString("0.0", PtBr)}." : "; no inverno nada cresce.")
                          + $" Rende {ItemCatalog.CountName(yield, count)} por quadrado. Na estação preferida ({WorldTime.SeasonName(Crops.Likes(crop)).ToLowerInvariant()}), cresce 50% mais rápido.";
                    crops.Add(tile);
                }
                box.Add(crops);
                panel.Add(box);
            }
            else if (_zoneKind == "estoque")
            {
                int2 most = ToolController.MaxSize(Tool.Stockpile).Value;
                panel.Add(StripPalette("Estoque", $"até {most.x} × {most.y} · {Stockpile.SlotCapacity} por quadrado"));
            }
            else if (_zoneKind == "pasto" || _zoneKind == "galinheiro")
                panel.Add(StripPalette(_zoneKind == "pasto" ? "Pasto" : "Galinheiro",
                    $"até {Pens.LongestSide} × {Pens.LongestSide} · 1 animal a cada {(_zoneKind == "pasto" ? 8 : 4)} quadrados"));

            // The season and the rain.
            VisualElement foot = StripFoot();
            VisualElement season = Cozy.Chip(WorldTime.SeasonName(time.Season), Cozy.ChipKind.Plain, SeasonIcon(time.Season));
            season.tooltip = Seasons.Growth(time.Season) <= 0f ? "No inverno nada cresce nem se planta"
                : Seasons.Growth(time.Season) < 1f ? $"As plantações crescem {Cozy.Change(Seasons.Growth(time.Season))}" : "Estação boa para plantar";
            foot.Add(season);
            float factor = weatherGrowth;
            string wet = weather.Raining ? "chovendo" : factor > 1f ? "chão molhado" : factor < 1f ? "seco" : "sem chuva";
            VisualElement rain = Cozy.Chip(wet + (factor != 1f ? " · " + Cozy.Change(factor) : ""), factor > 1f ? Cozy.ChipKind.Good : factor < 1f ? Cozy.ChipKind.Bad : Cozy.ChipKind.Plain,
                weather.Raining || factor > 1f ? "icons/chuva" : "icons/sol");
            rain.tooltip = "Na chuva e por 6 h depois, as plantações crescem 50% mais rápido. Após 3 dias sem chuva, 30% mais devagar.";
            foot.Add(rain);
            panel.Add(foot);
            _submenu.Add(panel);
        }

        // ------------------------------------------------------------------ defesa

        /// <summary>H2-6: uma linha de milícia por assentamento: marcados, armados, sem arma, armas no
        /// suporte por tipo, horas convocada, e Convocar ou Dispensar (apagado com o motivo).</summary>
        void MilitiaRows(VisualElement panel)
        {
            EntityManager em = Em;
            foreach (Entity place in Settlements.Ordered(em))
            {
                if (!em.Exists(place)) continue;
                SettlementKind kind = em.HasComponent<Settlement>(place) ? em.GetComponentData<Settlement>(place).Kind : SettlementKind.Village;
                if (kind == SettlementKind.Ruin || kind == SettlementKind.Taken) continue;
                Militia.Tally t = Militia.Count(em, place);
                if (place != Settlements.Village(em) && t.Marked == 0 && !t.Called) continue;
                var row = Cozy.Row(6);
                row.style.alignItems = Align.Center;
                row.style.marginTop = 4;
                row.Add(Cozy.Text($"Milícia · {Settlements.Name(em, place)}", 12f, Cozy.Creme, bold: true));
                row.Add(Cozy.Chip($"{t.Marked} marcados", Cozy.ChipKind.Plain));
                if (t.Called)
                {
                    row.Add(Cozy.Chip($"{t.Armed} armados" + (t.Arming > 0 ? $" · {t.Arming} indo" : ""), Cozy.ChipKind.Good));
                    if (t.Unarmed > 0) row.Add(Cozy.Chip($"{t.Unarmed} sem arma", Cozy.ChipKind.Bad));
                    float hours = Militia.HoursCalled(em, place);
                    row.Add(Cozy.Chip($"{hours.ToString("0.#", PtBr)} h convocada", hours >= MilitiaRules.VigilHours ? Cozy.ChipKind.Bad : Cozy.ChipKind.Info));
                }
                row.Add(Cozy.Chip($"{t.Spears} lanças · {t.Slings} fundas no suporte", Cozy.ChipKind.Plain));
                Entity target = place;
                if (t.Called)
                    row.Add(Cozy.Button("Dispensar", () => { Militia.Dismiss(Em, target); OpenSubmenu("defesa"); }, Cozy.CreamDark, 12f));
                else
                {
                    string why = Militia.CannotCall(em, place);
                    Button call = Cozy.Button("Convocar milícia", () =>
                    {
                        if (!Militia.Call(Em, target, out string reason) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + reason + ".";
                        OpenSubmenu("defesa");
                    }, why == null ? Cozy.Terracotta : Cozy.CreamDark, 12f);
                    call.SetEnabled(why == null);
                    call.tooltip = why != null ? Capital(why) + "." : "Param o trabalho, pegam arma no suporte e vão ao ponto de reunião.";
                    row.Add(call);
                }
                panel.Add(row);
            }
        }

        /// <summary>Defence, as Stonehearth's party bar: the alert, the stance, the rally point and
        /// the lookouts on the strip; the danger (and the toll, the captives) under it.</summary>
        void DefenseMenu()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            DefenseRules rules = Defense.Rules(em);
            int fighters = 0;
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in all)
                    if (Combat.Attack(v.Profession) > 0f && !v.Retired && !v.IsTrader) fighters++;

            VisualElement panel = StripPanel(560f);
            panel.Add(Cozy.SectionHead("Defesa", extra: $"{fighters} {(fighters == 1 ? "combatente" : "combatentes")}"));
            var strip = Cozy.Row(0);
            strip.Add(StripTool(rules.Alert ? "Em alerta" : "Alerta", Cozy.Icon("icons/flag", rules.Alert ? Cozy.Telha : Color.white, 24f), rules.Alert, () =>
            {
                DefenseRules r = Defense.Rules(Em);
                r.Alert = !r.Alert;
                Defense.SetRules(Em, r);
                ToolController.Instance.Message = r.Alert ? "Alerta: quem não luta procura abrigo." : "Alerta encerrado: todos voltam à rotina.";
                OpenSubmenu("defesa");
            }, rules.Alert ? "Encerrar alerta e voltar à rotina." : "Soar alerta para quem não luta procurar abrigo."));
            strip.Add(StripGap());
            foreach ((string label, Stance stance, string icon, string tip) in new[]
            {
                ("Defender", Stance.Defensive, "icons/people", "Ficam perto do ponto de reunião e enfrentam os orcs que chegam."),
                ("Atacar", Stance.Aggressive, "items/sword", "Perseguem os orcs pelo mapa."),
                ("Recuar", Stance.Retreat, "icons/house", "Voltam ao ponto de reunião e evitam lutar."),
            })
            {
                Stance chosen = stance;
                strip.Add(StripTool(label, Cozy.Icon(icon, Color.white, 24f), rules.Stance == stance, () =>
                {
                    DefenseRules r = Defense.Rules(Em);
                    r.Stance = chosen;
                    Defense.SetRules(Em, r);
                    OpenSubmenu("defesa");
                }, tip));
            }
            strip.Add(StripGap());
            int3 rally = Defense.RallyPoint(em);
            strip.Add(StripTool("Reunir", Cozy.Icon("icons/flag", Color.white, 24f), ToolController.Instance != null && ToolController.Instance.Current == Tool.Rally, () => UseTool(Tool.Rally),
                rules.HasRally ? $"Ponto atual: {rally.x}, {rally.z}. Clique no mapa para mudar." : "Os guardas se reúnem no estandarte. Clique no mapa para marcar outro ponto."));
            int posts = Lookouts.Of(em).Length;
            strip.Add(StripTool($"Vigia {posts}/{Lookouts.Most}", Cozy.Icon("icons/tower", Color.white, 24f), ToolController.Instance != null && ToolController.Instance.Current == Tool.Lookout, () => UseTool(Tool.Lookout),
                "Marque o alto de uma torre: um arqueiro sobe para vigiar; quanto mais alto, mais cedo avista e mais longe atira."));
            var patrolButton = StripTool("Patrulhas", Cozy.Icon("icons/people", Color.white, 24f), false, () => OpenPatrolMap(1),
                "Defina pontos e escolha quem faz a ronda.");
            patrolButton.name = "patrol-editor";
            strip.Add(patrolButton);
            panel.style.width = 612;
            panel.Add(strip);
            MilitiaRows(panel);

            // The danger.
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            bool warning = em.HasComponent<RaidWarning>(colony);
            bool raiders = Defense.RaidersAround(em);
            bool danger = warning || raiders;
            // O acampamento de que a faixa fala: o do ataque anunciado, o escolhido ou o de frente.
            if (!OrcCamps.Stands(em, _attackCamp)) _attackCamp = 0;
            int subject = warning && em.GetComponentData<RaidWarning>(colony).CampId != 0 ? em.GetComponentData<RaidWarning>(colony).CampId : _attackCamp;
            bool stands = OrcCamps.Of(em, subject, out _, out OrcCamp camp);
            var known = new List<OrcCamp>();
            foreach (Entity e in OrcCamps.All(em)) { OrcCamp k = em.GetComponentData<OrcCamp>(e); if (k.Built) known.Add(k); }
            bool campKnown = rules.Difficulty != Difficulty.Peaceful && (stands && camp.Built);
            string title, detail;
            bool chief = false;
            if (warning)
            {
                RaidWarning incoming = em.GetComponentData<RaidWarning>(colony);
                float hours = math.max(0f, (float)((incoming.ArriveAt - time.Seconds) / (WorldTime.DayLength / 24.0)));
                title = "Ataque anunciado";
                chief = incoming.Chief;
                string side = stands && camp.Built ? " " + CompassWord((float2)(camp.Center.xz - Defense.RallyPoint(em).xz)) : "";
                detail = $"{incoming.Strength} {(incoming.Strength == 1 ? "orc" : "orcs")}{side} {(incoming.Strength == 1 ? "chega" : "chegam")} em {hours.ToString("0.#", PtBr)} h" + (incoming.Chief ? ", com o chefe." : ".");
            }
            else if (raiders)
            {
                title = "Ataque em andamento";
                detail = null;
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<OrcPatrol>(), ComponentType.Exclude<AtCamp>(), ComponentType.Exclude<OnJourney>(), ComponentType.Exclude<OrcScout>());
                using var attackers = q.ToComponentDataArray<Raider>(Allocator.Temp);
                foreach (Raider raider in attackers)
                    if (raider.Kind == RaiderKind.Chief && raider.State == RaiderState.Approach) { chief = true; break; }
            }
            else if (rules.Difficulty == Difficulty.Peaceful) { title = "Ataques desativados"; detail = null; }
            else if (campKnown)
            {
                title = "Patrulhas orcs na região";
                detail = "Evite mandar moradores para perto do acampamento até ter guardas.";
            }
            else { title = "Sem ataque anunciado"; detail = null; }
            // The camp's numbers are on its own sheet now (Acampamento A): "Ver acampamento" opens it.
            VisualElement box = StripPalette(title, detail);
            if (campKnown) box.Insert(1, ClanArt.Tag(camp.Clan));
            if (danger)
            {
                box.style.backgroundColor = Cozy.TelhaEscura;
                Cozy.Border(box, Cozy.Terracotta, 2f);
            }
            if (chief && Banners.AtHome(em))
                box.Add(Cozy.Txt($"Sozinho junto do estandarte, o chefe o toma em {Combat.BannerCaptureSeconds:0} s; alguém de pé a {Combat.CaptureReach:0} blocos segura a captura.", 12f, Cozy.Creme, wrap: true));
            // H1-4: the meter, or where the banner is (the bar at the top of the screen waits for a mockup).
            string bannerLine = Banners.Summary(em, time.Seconds);
            if (bannerLine != null) box.Add(Cozy.Txt(bannerLine, 12f, Cozy.Creme, wrap: true));
            var actions = Cozy.Row(4);
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginTop = 4;
            if (warning)
            {
                Treasury treasury = em.GetComponentData<Treasury>(colony);
                Button toll = Cozy.Button($"Adiar 2 dias · {Defense.TollCoins} moedas", () =>
                {
                    if (!Defense.PayToll(Em, out string why)) ToolController.Instance.Message = "Falha ao pagar pedágio. " + Capital(why) + ".";
                    OpenSubmenu("defesa");
                }, Cozy.Terracotta, 11f);
                toll.SetEnabled(treasury.Coins >= Defense.TollCoins);
                toll.tooltip = $"Paga {Defense.TollCoins} moedas aos orcs para adiar o ataque. Tesouro: {treasury.Coins}.";
                actions.Add(toll);
            }
            if (campKnown)
            {
                actions.Add(Cozy.Button("Ver acampamento", () =>
                {
                    var terrain = VoxelWorldBootstrap.TerrainContextOf(Em);
                    int y = TerrainGenerator.SurfaceHeight(camp.Location.x, camp.Location.y, terrain);
                    CloseSubmenu();
                    Rig?.MoveTo(new Vector3(camp.Location.x + 0.5f, y + 1f, camp.Location.y + 0.5f));
                    OpenCamp(camp.CampId);
                }, Cozy.CreamDark, 11f));
            }
            // Mais de um acampamento conhecido: qual a faixa mostra (e qual se ataca).
            if (known.Count > 1 && !warning && !CampAssaults.Out(em))
                foreach (OrcCamp other in known)
                {
                    if (other.CampId == camp.CampId) continue;
                    int id = other.CampId;
                    actions.Add(Cozy.Button(ClanRules.Name(other.Clan), () => { _attackCamp = id; OpenSubmenu("defesa"); }, ClanArt.Cloth(other.Clan), 11f));
                }
            List<Entity> captives = Defense.Captives(em);
            if (captives.Count > 0)
            {
                double hour = WorldTime.DayLength / 24.0;
                foreach (Entity captive in captives)
                {
                    Entity who = captive;
                    string name = em.GetComponentData<Villager>(who).Name.ToString();
                    double left = (em.GetComponentData<Captive>(who).KillAt - time.Seconds) / hour;
                    Button ransom = Cozy.Button($"Resgatar {name} · {Combat.RansomCoins} moedas · {math.max(0, left):0} h", () =>
                    {
                        if (!Defense.PayRansom(Em, who, out string why)) ToolController.Instance.Message = "Não deu: " + why + ".";
                        OpenSubmenu("defesa");
                    }, Cozy.CreamDark, 11f);
                    ransom.tooltip = $"Liberta {name} antes que o prazo termine.";
                    actions.Add(ransom);
                }
            }
            if (actions.childCount > 0) box.Add(actions);
            if (campKnown || CampAssaults.Out(em)) AttackLines(box, em, time.Seconds, camp.CampId);
            AmbushLines(box, em); // H2-3: emboscadas na estrada, com Mandar ajuda
            if (Banners.Lost(em))
            {
                // H1-4: where the banner is, to go and see.
                actions.Add(Cozy.Button("Ver estandarte", () =>
                {
                    BannerState now = Banners.Of(Em);
                    float3 at = now.Place is BannerPlace.Ground or BannerPlace.Camp ? VillagerBody.Centre(now.Cell) : now.At;
                    CloseSubmenu();
                    Rig?.MoveTo(new Vector3(at.x, at.y + 1f, at.z));
                }, Cozy.CreamDark, 11f));
                if (actions.parent == null) box.Add(actions);
            }
            panel.Add(box);

            _submenu.Add(panel);
        }

        static readonly CampObjective[] AllObjectives = { CampObjective.FreeCaptives, CampObjective.Loot, CampObjective.BurnDepot, CampObjective.Totem, CampObjective.Banner };

        /// <summary>The objectives offered: "Retomar o estandarte" only while the banner is at the camp (H1-4).</summary>
        static List<CampObjective> Objectives(EntityManager em, int campId)
        {
            var list = new List<CampObjective>();
            foreach (CampObjective o in AllObjectives)
                if (o != CampObjective.Banner || Banners.AtTheCamp(em, campId)) list.Add(o);
            return list;
        }

        /// <summary>
        /// The attack on the orc camp (H1-3), in lines of the defence strip until the camp's sheet
        /// has its mockup: with no group out, a button for each objective (every fighter fit to go
        /// goes) and who cannot go and why; with the group out, who is in it with their health, the
        /// objective and how far its work is, another objective, and Recuar.
        /// </summary>
        /// <summary>O acampamento escolhido na faixa de Defesa (0: o de frente).</summary>
        int _attackCamp;

        void AttackLines(VisualElement box, EntityManager em, double now, int campId)
        {
            var row = Cozy.Row(4);
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 4;
            if (!CampAssaults.Has(em, out _, out CampAssault a))
            {
                string blocked = CampAssaults.Blocked(em, campId);
                foreach (CampObjective o in Objectives(em, campId))
                {
                    CampObjective chosen = o;
                    string why = blocked ?? CampAssaults.Unworkable(em, o, campId) ?? (o == CampObjective.Totem ? CampAssaults.TotemBlock(em, campId) : null);
                    Button b = Cozy.Button($"Atacar: {CampAssaults.Name(o)}", () =>
                    {
                        string no = null;
                        // EXTRA-2: pelo caminho traçado, se houver.
                        if (!WithWay("ataque", () => CampAssaults.Send(Em, CampAssaults.Ready(Em), chosen, out no, campId))) ToolController.Instance.Message = "Não deu: " + no + ".";
                        else _wayDrafts.Remove("ataque");
                        OpenSubmenu("defesa");
                    }, Cozy.Sage, 11f);
                    // The totem may be chosen with the chief there (the group fights it first); the rest only when it can be done.
                    b.SetEnabled(blocked == null && CampAssaults.Unworkable(em, o, campId) == null);
                    if (why != null) b.tooltip = Capital(why) + ".";
                    row.Add(b);
                }
                box.Add(row);
                // EXTRA-2: traçar o caminho do ataque.
                if (OrcCamps.Of(em, campId, out _, out OrcCamp camp) && camp.Built)
                    box.Add(WayButton("ataque", "acampamento orc", Defense.RallyPoint(em), CampAssaults.Approach(em, camp), false, () => OpenSubmenu("defesa")));
                var who = new List<string>();
                foreach (var (v, why) in CampAssaults.Fighters(em))
                    who.Add($"{em.GetComponentData<Villager>(v).Name}{(why == null ? "" : $" ({why})")}");
                if (who.Count > 0) box.Add(Cozy.Txt("Lutadores: " + string.Join(", ", who) + ".", 11f, Cozy.Creme, wrap: true));
                if (blocked != null) box.Add(Cozy.Txt(Capital(blocked) + ".", 11f, Cozy.Creme, wrap: true));
                return;
            }
            var members = new List<string>();
            foreach (Entity v in CampAssaults.Members(em))
            {
                string name = em.GetComponentData<Villager>(v).Name.ToString();
                if (em.GetComponentData<Assaulting>(v).Freed) { members.Add($"{name} (solto)"); continue; }
                float health = em.GetComponentData<VillagerNeeds>(v).Health;
                members.Add(em.HasComponent<KnockedOut>(v) ? $"{name} (caído)" : $"{name} {health * 100f:0}%");
            }
            string phase = a.Phase == AssaultPhase.Going ? "a caminho" : a.Phase == AssaultPhase.Fighting ? "no acampamento" : a.Retreating ? "recuando" : "voltando";
            string work = "";
            if (CampAssaults.Seconds(a.Objective) > 0f && CampAssaults.Spot(em, a.Objective, out _)) work = $" · {CampAssaults.Progress(em, a.Objective) * 100f:0}%";
            string block = a.Objective == CampObjective.Totem && a.Phase == AssaultPhase.Fighting ? CampAssaults.TotemBlock(em) : null;
            box.Add(Cozy.Txt($"Ataque ao acampamento ({phase}): {CampAssaults.Name(a.Objective)}{work}{(block != null ? " · " + block : "")}.", 12f, Cozy.Creme, wrap: true));
            box.Add(Cozy.Txt(string.Join(", ", members) + ".", 11f, Cozy.Creme, wrap: true));
            if (a.Phase == AssaultPhase.Homeward) return;
            foreach (CampObjective o in Objectives(em, a.CampId))
            {
                if (o == a.Objective) continue;
                CampObjective chosen = o;
                Button b = Cozy.Button($"Trocar: {CampAssaults.Name(o)}", () =>
                {
                    if (!CampAssaults.Choose(Em, chosen, out string no)) ToolController.Instance.Message = "Não deu: " + no + ".";
                    OpenSubmenu("defesa");
                }, Cozy.CreamDark, 11f);
                string why = CampAssaults.Unworkable(em, o);
                b.SetEnabled(why == null);
                if (why != null) b.tooltip = Capital(why) + ".";
                row.Add(b);
            }
            row.Add(Cozy.Button("Recuar", () => { CampAssaults.Retreat(Em); OpenSubmenu("defesa"); }, Cozy.Terracotta, 11f));
            box.Add(row);
        }
    }
}
