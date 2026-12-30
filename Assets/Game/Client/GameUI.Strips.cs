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
    /// The defence menu over the bar, laid out as Stonehearth's: one strip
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
                Label title = Cozy.Text($"Milícia · {Settlements.Name(em, place)}", 12f, Cozy.Creme, bold: true);
                title.style.marginRight = 8;
                row.Add(title);
                row.Add(Cozy.Chip($"{t.Marked} marcados", Cozy.ChipKind.Plain));
                if (t.Called)
                {
                    row.Add(Cozy.Chip($"{t.Armed} armados" + (t.Arming > 0 ? $" · {t.Arming} indo" : ""), Cozy.ChipKind.Good));
                    if (t.Unarmed > 0) row.Add(Cozy.Chip($"{t.Unarmed} sem arma", Cozy.ChipKind.Bad));
                    float hours = Militia.HoursCalled(em, place);
                    row.Add(Cozy.Chip($"{hours.ToString("0.#", PtBr)} h convocada", hours >= TownPaths.VigilHours(Em) ? Cozy.ChipKind.Bad : Cozy.ChipKind.Info));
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
            NotorietyRows(panel, em);
            SquadRows(panel);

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
                detail = null;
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
            int price = Defense.Toll(em);
            if (warning && price > 0)
            {
                Treasury treasury = em.GetComponentData<Treasury>(colony);
                bool pays = treasury.Coins >= price;
                Button toll = Cozy.BotaoGuia($"Adiar 2 dias · {price} moedas", () =>
                {
                    if (!Defense.PayToll(Em, out string why)) ToolController.Instance.Message = "Falha ao pagar pedágio. " + Capital(why) + ".";
                    OpenSubmenu("defesa");
                }, altura: 32f, ligado: pays, tamanho: 13f);
                toll.style.marginRight = toll.style.marginBottom = 6;
                toll.tooltip = pays ? $"Paga {price} moedas aos orcs para adiar o ataque. Tesouro: {treasury.Coins}."
                    : $"Faltam {price - treasury.Coins} moedas. Tesouro: {treasury.Coins}.";
                actions.Add(toll);
            }
            if (campKnown)
            {
                Button see = Cozy.BotaoGuia("Ver acampamento", () =>
                {
                    var terrain = VoxelWorldBootstrap.TerrainContextOf(Em);
                    int y = TerrainGenerator.SurfaceHeight(camp.Location.x, camp.Location.y, terrain);
                    CloseSubmenu();
                    Rig?.MoveTo(new Vector3(camp.Location.x + 0.5f, y + 1f, camp.Location.y + 0.5f));
                    OpenCamp(camp.CampId);
                }, altura: 32f, tamanho: 13f);
                see.style.marginRight = see.style.marginBottom = 6;
                actions.Add(see);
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
                    Button ransom = Cozy.Button($"Resgatar {name} · {Defense.Ransom(em, who)} moedas · {math.max(0, left):0} h", () =>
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
        /// <summary>A linha do caminho até o acampamento: procurando, quantos blocos e quantas toras de escada. Quando a
        /// resposta muda, a faixa é refeita (os botões dependem dela).</summary>
        void CampWayLine(VisualElement box, int campId, CampWay shown)
        {
            string text = shown.State switch
            {
                CampWayState.Asking => "Caminho: procurando",
                CampWayState.NoWay => "Caminho: nenhum",
                _ => $"Caminho: {shown.Blocks:0} blocos" + (shown.Logs == 0 ? "" : $" · escada: {shown.Logs} {(shown.Logs == 1 ? "tora" : "toras")}, {TravelPacks.Free(Em, Item.Log)} no estoque"),
            };
            Label line = Cozy.Txt(text, 11f, shown.State == CampWayState.NoWay ? Cozy.Telha : Cozy.Creme, wrap: true);
            line.name = "camp-way";
            line.style.marginLeft = 8;
            line.schedule.Execute(() =>
            {
                CampWay now = CampAssaults.Way(Em, campId);
                if (now.State != shown.State || now.Logs != shown.Logs) OpenSubmenu("defesa");
            }).Every(400);
            box.Add(line);
        }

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
                // M-066: o caminho é procurado antes da ordem. Com um traçado pelo jogador, vale o dele (a ficha do caminho já diz).
                bool drawn = WayDraft("ataque") != null;
                CampWay way = drawn ? default : CampAssaults.Way(em, campId);
                string far = drawn ? null : CampAssaults.WayBlock(em, way, CampAssaults.Ready(em));
                blocked ??= far;
                foreach (CampObjective o in Objectives(em, campId))
                {
                    CampObjective chosen = o;
                    string why = blocked ?? CampAssaults.Unworkable(em, o, campId) ?? (o == CampObjective.Totem ? CampAssaults.TotemBlock(em, campId) : null);
                    Button b = Cozy.BotaoGuia($"Atacar: {CampAssaults.Name(o)}", () =>
                    {
                        string no = null;
                        // EXTRA-2: pelo caminho traçado, se houver.
                        if (!WithWay("ataque", () => CampAssaults.Send(Em, CampAssaults.Ready(Em), chosen, out no, campId))) ToolController.Instance.Message = "Não deu: " + no + ".";
                        else _wayDrafts.Remove("ataque");
                        OpenSubmenu("defesa");
                    }, altura: 32f, ligado: blocked == null && CampAssaults.Unworkable(em, o, campId) == null, tamanho: 13f);
                    b.style.marginRight = b.style.marginBottom = 6;
                    // The totem may be chosen with the chief there (the group fights it first); the rest only when it can be done.
                    if (why != null) b.tooltip = Capital(why) + ".";
                    row.Add(b);
                }
                box.Add(row);
                // EXTRA-2: traçar o caminho do ataque.
                if (OrcCamps.Of(em, campId, out _, out OrcCamp camp) && camp.Built)
                {
                    var line = Cozy.Row(8);
                    line.style.alignItems = Align.Center;
                    line.Add(WayButton("ataque", "acampamento orc", Defense.RallyPoint(em), CampAssaults.Approach(em, camp), false, () => OpenSubmenu("defesa")));
                    if (!drawn) CampWayLine(line, campId, way);
                    box.Add(line);
                }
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
