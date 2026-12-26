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
    /// H3-2, a diplomacia com as vilas vizinhas (aba Diplomacia de Vizinhos, GameUI.Vizinhos.cs): a
    /// relação e a faixa, as propostas e quem as leva, os presentes, o que está aberto (tratado, aliança,
    /// queixa, rixa, guerra), o enviado que espera resposta e os moradores conhecidos; e, no quadro do
    /// personagem vizinho, a ficha curta, a resposta ao enviado e a ordem de ataque com a confirmação.
    /// </summary>
    public partial class GameUI
    {
        Entity _emissary;
        Entity _attackAsked;

        /// <summary>A proposta escolhida na aba Diplomacia.</summary>
        Proposal _proposal = Proposal.Treaty;

        /// <summary>A aba Diplomacia de uma vila (prancha vizinhos-tratado): a relação e o que está aberto,
        /// as propostas para escolher, os presentes, e quem leva.</summary>
        void DiplomacyDetail(Entity town, VisualElement into)
        {
            EntityManager em = Em;
            if (!em.Exists(town) || !em.HasComponent<Town>(town)) return;
            Town t = em.GetComponentData<Town>(town);
            TownDiplomacy d = Diplomacy.Of(em, town);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;

            // A resposta ao enviado que está no estandarte vem primeiro.
            Entity envoy = Envoys.OnTheWay(em, town);
            if (!d.Destroyed && envoy != Entity.Null && em.HasComponent<Envoy>(envoy) && em.GetComponentData<Envoy>(envoy).Arrived && !em.GetComponentData<Envoy>(envoy).Leaving)
                into.Add(EnvoyBox(envoy));

            var columns = Cozy.Row(0);
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.FlexStart;
            VisualElement relation = RelationCard(town, t, d, now);
            relation.style.flexGrow = 1;
            relation.style.flexShrink = 1;
            relation.style.flexBasis = 0;
            relation.style.minWidth = 0;
            columns.Add(relation);
            into.Add(columns);
            VisualElement open = OpenMatters(town, t, d, now, envoy);
            if (d.Destroyed) { if (open != null) into.Add(open); return; }

            if (d.Enemy)
            {
                Entity target = town;
                var orders = Cozy.Row(0);
                orders.style.marginBottom = 0;
                orders.style.marginTop = 9;
                Button attack = Cozy.BotaoGuia($"Atacar {t.Name}", () =>
                {
                    string why = null;
                    string key = "guerra:" + Em.GetComponentData<Town>(target).Name; // EXTRA-2: pelo caminho traçado, se houver
                    if (WithWay(key, () => War.SendAssault(Em, target, out why))) _wayDrafts.Remove(key);
                    else Say(why);
                    RenderWindow();
                }, altura: 38f);
                attack.tooltip = "Vão os lutadores livres.";
                orders.Add(attack);
                orders.Add(Cozy.Space(8));
                orders.Add(WayButton("guerra:" + t.Name, t.Name.ToString(), Defense.RallyPoint(em), Trade.TownGate(em, t), false, RenderWindow));
                relation.Add(orders);
            }
            else
            {
                List<Entity> carriers = Carriers(em);
                Entity carrier = Carrier();
                bool any = ProposalRows(em, town, d, now, relation);
                GiftRows(em, town, t, d, relation);
                VisualElement who = CarrierCard(em, d, now, carriers, carrier);
                who.style.flexGrow = 1;
                who.style.flexShrink = 1;
                who.style.flexBasis = 0;
                who.style.minWidth = 0;
                who.style.marginLeft = 12;
                columns.Add(who);

                Entity target = town;
                Proposal chosen = _proposal;
                var send = Cozy.Row(0);
                send.name = "proposta-pe";
                send.style.marginBottom = 0;
                if (carrier != Entity.Null)
                {
                    bool kind = Compassionate(em, carrier, d, now);
                    send.Add(Cozy.Txt(em.GetComponentData<Hearth.Village.Villager>(carrier).Name + (kind ? $" · relação {t.Relation.ToString("0.00", PtBr)} para {Mathf.Min(1f, t.Relation + DiplomacyRules.EmissaryBonus).ToString("0.00", PtBr)}" : ""), 15f, Cozy.CremeSuave));
                    send.Add(Cozy.Space(12));
                    send.Add(WayButton("emissario:" + t.Name, t.Name.ToString(), em.GetComponentData<VillagerBody>(carrier).Feet, Trade.TownGate(em, t), false, RenderWindow));
                }
                send.Add(Cozy.Grow());
                Button go = Cozy.BotaoGuia("Enviar proposta", () =>
                {
                    string why = null;
                    string key = "emissario:" + Em.GetComponentData<Town>(target).Name; // EXTRA-2: pelo caminho traçado, se houver
                    if (!WithWay(key, () => Envoys.Send(Em, target, Carrier(), chosen, out why))) Say(why);
                    else if (why == null) _wayDrafts.Remove(key);
                    RenderWindow();
                }, Cozy.BotaoTipo.Escolhido, altura: 38f, ligado: any && carrier != Entity.Null);
                go.name = "proposta-enviar";
                send.Add(go);
                send.style.flexGrow = 1; // no pé da janela: fica à vista com a lista rolada
                Foot(send);
                if (TownRaids.Of(em, town, out TownRaid raid) && !raid.HelpSent)
                {
                    VisualElement help = Cozy.Placa();
                    help.Add(ActionRow("Mandar socorro", $"+{DiplomacyRules.HelpInTime.ToString("0.00", PtBr)} se chega a tempo", null,
                        () => TownRaids.Answer(Em, target, true, Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds)));
                    into.Add(help);
                }
            }
            if (open != null) into.Add(open);

            // Os moradores conhecidos.
            if (em.HasBuffer<TownResident>(town) && em.GetBuffer<TownResident>(town).Length > 0)
            {
                VisualElement folk = Section("Moradores conhecidos");
                foreach (TownResident r in em.GetBuffer<TownResident>(town))
                {
                    string what = r.Gone ? "Fora, aprendiz em " + Days(r.GoneUntil - now)
                        : $"{Capital(Residents.RoleName(r))} · nível {r.Level}" + (r.Makes != default ? $" · {ItemCatalog.Name(r.Makes).ToLowerInvariant()}" : "") + (r.Bought > 0 ? $" · comprou {r.Bought}" : "");
                    folk.Add(Cozy.Entrada(null, r.Name.ToString(), what, r.Friendship > 0f ? Cozy.Txt($"Amizade {r.Friendship.ToString("0.00", PtBr)}", 15f, r.Friendship >= DiplomacyRules.ArtisanFriendFrom ? Cozy.Ganho : Cozy.CremeSuave) : null, espaco: 3f));
                }
                into.Add(folk);
            }
        }

        /// <summary>O chefe, a relação e em que faixa ela está.</summary>
        VisualElement RelationCard(Entity town, in Town t, in TownDiplomacy d, double now)
        {
            TownBand band = Diplomacy.Band(t, d, now);
            VisualElement card = Cozy.Quadro(t.Name.ToString(), Cozy.Familia.Vizinhos, Diplomacy.BandShort(band));
            card.name = "relacao";
            card.Add(Cozy.Entrada(Cozy.Icon("icons/crown", Cozy.Mel, 32f), d.Chief.ToString(), $"{Capital(Diplomacy.TemperName(d.Temper))}: {Diplomacy.TemperEffect(d.Temper)}",
                Cozy.Txt(t.Relation.ToString("+0.00;−0.00;0.00", PtBr), 17f, t.Relation >= 0 ? Cozy.Ganho : Cozy.Falta)));
            var steps = Cozy.Row(0);
            steps.name = "faixas";
            steps.style.marginTop = 6;
            steps.style.marginBottom = 4;
            TownBand[] bands = d.Enemy ? new[] { TownBand.War } : new[] { TownBand.Rivals, TownBand.Wary, TownBand.Cordial, TownBand.Friends, TownBand.Alliance };
            TownBand at = band == TownBand.Treaty ? TownBand.Friends : band;
            for (int i = 0; i < bands.Length; i++)
            {
                bool here = bands[i] == at;
                Label step = Cozy.Txt(bands[i] == TownBand.Alliance ? "Aliados" : Diplomacy.BandShort(bands[i]), 13f, here ? Cozy.Hex(0x221E16) : Cozy.Creme);
                step.style.flexGrow = 1;
                step.style.unityTextAlign = TextAnchor.MiddleCenter;
                step.style.height = 30;
                step.style.backgroundColor = !here ? Cozy.Hex(0x594434) : bands[i] <= TownBand.Rivals ? Cozy.Falta : Cozy.Hex(0x84AC56);
                step.style.marginRight = i < bands.Length - 1 ? 5 : 0;
                step.tooltip = Capital(Diplomacy.BandOpens(bands[i])) + ".";
                step.pickingMode = PickingMode.Position;
                steps.Add(step);
            }
            card.Add(steps);
            card.Add(Cozy.Txt(Capital(Diplomacy.BandOpens(band)), 14f, Cozy.CremeSuave, wrap: true));
            if (d.Destroyed) card.Add(Line("Estado", "Arrasada para sempre", Cozy.Falta));
            else if (now < d.RuinUntil) card.Add(Line("Arrasada pelos orcs", $"Volta em {Days(d.RuinUntil - now)}", Cozy.Falta));
            return card;
        }

        /// <summary>O que está aberto com a vila (null: nada).</summary>
        VisualElement OpenMatters(Entity town, in Town t, in TownDiplomacy d, double now, Entity envoy)
        {
            EntityManager em = Em;
            VisualElement open = Section("Em aberto");
            int before = open.childCount;
            if (t.Treaty) open.Add(Line("Tratado", $"Há {Diplomacy.TreatyDays(d, now):0} dias", Cozy.Ganho));
            if (d.Alliance) open.Add(Line("Aliança", "Guardas vêm quando a vila é atacada", Cozy.Ganho));
            if (d.Complaint != ComplaintState.None)
            {
                string state = d.Complaint switch
                {
                    ComplaintState.Coming => "Enviado a caminho",
                    ComplaintState.Open => "Esperando resposta",
                    ComplaintState.Rent => $"Foro: −{Land.RentOf(d)} moedas por dia",
                    ComplaintState.Share => ShareCollectors.Of(em, town) != Entity.Null ? "Divisão: buscando a parte" : $"Divisão: coleta em {Days(d.ShareNext - now)}",
                    ComplaintState.Ignored => $"Ignorada: −{DiplomacyRules.ComplaintIgnoredPerDay.ToString("0.00", PtBr)} por dia",
                    _ => $"Ultimato: guerra em {Days(d.UltimatumUntil - now)}",
                };
                open.Add(Line("Queixa de terra", state, d.Complaint is ComplaintState.Ignored or ComplaintState.Ultimatum ? Cozy.Falta : (Color?)null));
            }
            if (d.FeudWith != Entity.Null && em.Exists(d.FeudWith))
                open.Add(Cozy.Entrada(null, $"Rixa com {em.GetComponentData<Town>(d.FeudWith).Name}{(d.Mediated ? ", mediada" : "")}", $"Negociar com uma: −{DiplomacyRules.FeudTrade.ToString("0.00", PtBr)} com a outra", Cozy.Txt(Days(d.FeudUntil - now), 16f, Cozy.Falta), espaco: 3f));
            if (d.Enemy && !d.Destroyed)
            {
                open.Add(Line("Guerra", $"{War.Available(t, d)} soldados · bando em {Days(d.NextWarBand - now)}", Cozy.Falta));
                if (War.HasBandOut(em, town)) open.Add(Line("Bando de guerra", "A caminho", Cozy.Falta));
            }
            if (TownRaids.Of(em, town, out TownRaid raid))
                open.Add(Line("Orcs a caminho", $"{raid.Orcs} · chegam em {Hours(raid.ArriveAt - now)}{(raid.HelpSent ? " · socorro mandado" : "")}", Cozy.Falta));
            BannerState bs = Banners.Of(em);
            if (bs.Place == BannerPlace.Town && bs.Town == town) open.Add(Line("Nosso estandarte", $"Guardado lá · {Days(bs.Deadline - now)}", Cozy.Falta));
            if (envoy != Entity.Null) open.Add(Line("Enviado", em.HasComponent<Envoy>(envoy) ? "Na vila" : "A caminho"));
            return open.childCount > before ? open : null;
        }

        /// <summary>As propostas para escolher; as que não cabem agora ficam com o motivo. True se a escolhida pode ir.</summary>
        bool ProposalRows(EntityManager em, Entity town, in TownDiplomacy d, double now, VisualElement card)
        {
            var can = new List<Proposal>();
            var shown = new List<(Proposal P, string No)>();
            foreach (Proposal p in new[] { Proposal.Treaty, Proposal.Alliance, Proposal.PayRent, Proposal.Share, Proposal.BreakTreaty, Proposal.Mediate })
            {
                string no = Envoys.Refusal(em, town, p, now);
                if (no != null && (p is Proposal.PayRent or Proposal.Share or Proposal.Mediate or Proposal.BreakTreaty)) continue; // só o que cabe agora
                shown.Add((p, no));
                if (no == null) can.Add(p);
            }
            if (!can.Contains(_proposal) && can.Count > 0) _proposal = can[0];
            foreach ((Proposal p, string no) in shown)
            {
                Proposal chosen = p;
                bool on = no == null && p == _proposal;
                VisualElement right = no != null ? Cozy.Icone("cadeado", 28f) : Cozy.Caixa(on, null);
                VisualElement row = Cozy.Entrada(Cozy.Icone(p == Proposal.Alliance ? "espadas" : p == Proposal.PayRent ? "coins" : "notepad", 32f), Envoys.ProposalName(p),
                    no != null ? Capital(no) : ProposalEffect(p, d), right, no != null ? Cozy.CremeSuave : Cozy.Ganho, 3f);
                row.name = "proposta-" + p;
                row.pickingMode = PickingMode.Position;
                if (no == null) row.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); _proposal = chosen; RenderWindow(); });
                card.Add(row);
            }
            return can.Contains(_proposal);
        }

        /// <summary>Os presentes vão por carroça: o item que a vila quer, em duas medidas, e as peças raras do estoque.</summary>
        void GiftRows(EntityManager em, Entity town, in Town t, in TownDiplomacy d, VisualElement card)
        {
            ColonyStock stock = Colony.Stock(em);
            Item gift = GiftItem(t);
            var offers = new List<(Item Item, int Count)>();
            foreach (int value in new[] { DiplomacyRules.MediationGift, 100 })
                offers.Add((gift, math.max(1, (int)math.ceil(value / math.max(1f, Diplomacy.GiftValue(gift, 1))))));
            // H4-1: a relíquia (200 de presente) e a joia vão de presente uma de cada vez.
            foreach (Item precious in new[] { Item.Relic, Item.Jewel }) if (stock.Get(precious) > 0) offers.Add((precious, 1));
            foreach ((Item item, int count) in offers)
            {
                int have = stock.Get(item), worth = Diplomacy.GiftValue(item, count);
                Item it = item;
                int n = count;
                Button give = Cozy.BotaoGuia("Enviar", () => { if (!Trade.SendGift(Em, town, it, n, out string why)) Say(why); RenderWindow(); }, altura: 32f, tamanho: 15f, ligado: !t.OnRoad && have >= count);
                give.tooltip = "Vai de carroça.";
                give.name = $"presente-{item}-{count}";
                var right = Cozy.Row(0);
                right.style.marginBottom = 0;
                Label part = Cozy.Parcial(count, have, 15f);
                part.style.marginRight = 10;
                right.Add(part);
                right.Add(give);
                card.Add(Cozy.Entrada(Cozy.ItemIcon(item, 32f), "Presente: " + ItemCatalog.CountName(item, count), $"Relação +{Diplomacy.GiftGain(worth, d.Temper).ToString("0.00", PtBr)}", right, espaco: 3f));
            }
        }

        /// <summary>Um emissário com Compaixão bastante soma na relação ao chegar (uma vez a cada tantos dias por vila).</summary>
        static bool Compassionate(EntityManager em, Entity who, in TownDiplomacy d, double now) =>
            em.GetComponentData<Hearth.Village.Villager>(who).Stats.Compassion >= DiplomacyRules.EmissaryCompassion
            && (d.CompassionAt <= 0 || now - d.CompassionAt >= DiplomacyRules.EmissaryBonusDays * WorldTime.DayLength);

        /// <summary>Quem pode levar, os de mais Compaixão primeiro.</summary>
        static List<Entity> Carriers(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            var free = new List<Entity>();
            foreach (Entity v in all) if (Envoys.CanCarry(em, v, out _)) free.Add(v);
            free.Sort((a, b) => em.GetComponentData<Hearth.Village.Villager>(b).Stats.Compassion.CompareTo(em.GetComponentData<Hearth.Village.Villager>(a).Stats.Compassion));
            return free;
        }

        VisualElement CarrierCard(EntityManager em, in TownDiplomacy d, double now, List<Entity> carriers, Entity chosen)
        {
            VisualElement card = Cozy.Quadro("Quem leva", Cozy.Familia.Vizinhos, "Compaixão");
            card.name = "quem-leva";
            ScrollView list = InnerScroll("quem-leva-lista");
            list.style.maxHeight = 330;
            foreach (Entity v in carriers)
            {
                Entity who = v;
                Hearth.Village.Villager person = em.GetComponentData<Hearth.Village.Villager>(v);
                var right = Cozy.Row(0);
                right.style.marginBottom = 0;
                if (Compassionate(em, v, d, now))
                {
                    Label gain = Cozy.Txt($"+{DiplomacyRules.EmissaryBonus.ToString("0.00", PtBr)}", 16f, Cozy.Ganho);
                    gain.style.marginRight = 12;
                    right.Add(gain);
                }
                right.Add(Cozy.Caixa(v == chosen, null));
                VisualElement row = Cozy.Entrada(Portraits.Element(person.VisualLook, person.Profession, 38f), Lives.FullName(em, v), $"Compaixão {person.Stats.Compassion}", right, espaco: 4f);
                row.name = "leva-" + person.Id;
                row.pickingMode = PickingMode.Position;
                row.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); _emissary = who; RenderWindow(); });
                list.Add(row);
            }
            if (carriers.Count == 0) list.Add(Cozy.Txt("Ninguém livre.", 16f, Cozy.Falta));
            card.Add(list);
            Label rule = Cozy.Txt($"O bônus vale ao chegar, uma vez a cada {DiplomacyRules.EmissaryBonusDays:0} dias por vila.", 14f, Cozy.CremeSuave, wrap: true);
            rule.style.marginTop = 7;
            card.Add(rule);
            return card;
        }

        static string ProposalEffect(Proposal p, in TownDiplomacy d) => p switch
        {
            Proposal.Treaty => "preços 10% melhores · um pedido por semana",
            Proposal.Alliance => $"guardas em ajuda · socorro ignorado −{DiplomacyRules.HelpIgnoredAlly:0.00}",
            Proposal.PayRent => $"−{Land.RentOf(d)} moedas por dia",
            Proposal.Share => $"1 de {DiplomacyRules.ShareOneIn} pilhas a cada {DiplomacyRules.ShareEveryDays:0} dias",
            Proposal.BreakTreaty => $"−{DiplomacyRules.TreatyBroken:0.00}",
            Proposal.Mediate => $"com as duas: +{DiplomacyRules.MediationGain:0.00} cada",
            _ => "",
        };

        static string Days(double seconds)
        {
            double days = math.max(0.0, seconds) / WorldTime.DayLength;
            return days < 1.0 ? Hours(seconds) : $"{days:0.#} {(days < 1.5 ? "dia" : "dias")}";
        }

        static string Hours(double seconds)
        {
            double hours = math.max(0.0, seconds) / (WorldTime.DayLength / 24.0);
            return $"{math.ceil(hours):0} h";
        }

        /// <summary>O item do presente: o que a vila quer, se há no estoque; senão o mais valioso dos comuns.</summary>
        Item GiftItem(in Town t)
        {
            ColonyStock stock = Colony.Stock(Em);
            foreach (Item i in new[] { t.Wants1, t.Wants2, Item.Bread, Item.Log, Item.Stone }) if (stock.Get(i) > 0) return i;
            return t.Wants1;
        }

        /// <summary>Quem leva a proposta: o escolhido, se ainda pode; senão o livre de mais Compaixão.</summary>
        Entity Carrier()
        {
            if (_emissary != Entity.Null && Envoys.CanCarry(Em, _emissary, out _)) return _emissary;
            List<Entity> free = Carriers(Em);
            _emissary = free.Count > 0 ? free[0] : Entity.Null;
            return _emissary;
        }

        /// <summary>A janela da proposta trazida pelo enviado: o pedido, as respostas e o que cada uma custa e dá.</summary>
        VisualElement EnvoyBox(Entity envoy)
        {
            EntityManager em = Em;
            Envoy e = em.GetComponentData<Envoy>(envoy);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            VisualElement box = Section($"Enviado · {Envoys.KindName(e.Kind)}");
            box.Add(Line("Espera a resposta", Hours(e.Until - now)));
            foreach (var a in Envoys.Answers(em, envoy))
            {
                EnvoyAnswer answer = a.Answer;
                box.Add(ActionRow(a.Label, a.Effect, null, () => Envoys.Answer(Em, envoy, answer)));
            }
            return box;
        }

        /// <summary>
        /// O quadro de quem é de uma vila vizinha (morador à vista, mercador, guarda, enviado): a
        /// ficha curta; a resposta ao enviado; a ordem de ataque, só sendo rivais, com a confirmação.
        /// Falso quando não é de vila nenhuma.
        /// </summary>
        bool DiplomacyUnitFrame(Entity v, VisualElement info)
        {
            EntityManager em = Em;
            int who = TownFolk.Resident(em, v, out Entity town);
            if (town == Entity.Null || !em.Exists(town) || !em.HasComponent<Town>(town)) return false;
            Town t = em.GetComponentData<Town>(town);
            string role = "de " + t.Name;
            if (who >= 0 && em.HasBuffer<TownResident>(town) && who < em.GetBuffer<TownResident>(town).Length)
            {
                TownResident r = em.GetBuffer<TownResident>(town)[who];
                role = $"{Residents.RoleName(r)} de {t.Name} · nível {r.Level}";
                info.Add(Cozy.Text(role, 12f, Cozy.InkSoft));
                string more = (r.Makes != default ? ItemCatalog.Name(r.Makes) : "") + $" · amizade {r.Friendship:0.00}" + (r.Bought > 0 ? $" · comprou {r.Bought}" : "");
                info.Add(Cozy.Text(more.TrimStart(' ', '·'), 11f, Cozy.InkSoft));
            }
            else info.Add(Cozy.Text(role, 12f, Cozy.InkSoft));
            if (em.HasComponent<Envoy>(v) && em.GetComponentData<Envoy>(v).Arrived && !em.GetComponentData<Envoy>(v).Leaving) info.Add(EnvoyBox(v));
            if (em.HasComponent<TraderVisit>(v)) info.Add(Cozy.Button("Negociar", () => OpenWindow("cidade", "Vizinhos"), Cozy.Honey, 12f));
            // A ordem de ataque: só existe sendo rivais (fora da Pacífica).
            if (War.MayAttack(em, town) && !em.HasComponent<WarTarget>(v))
            {
                bool asked = _attackAsked == v || Diplomacy.Enemy(em, town);
                Entity target = v;
                info.Add(Cozy.Button(asked ? (Diplomacy.Enemy(em, town) ? "Atacar" : War.Confirm(em, town) + " Confirmar") : "Atacar", () =>
                {
                    if (!War.OrderAttack(Em, target, asked, out string why)) _attackAsked = target;
                    else _attackAsked = Entity.Null;
                    RenderWindow();
                }, Cozy.Terracotta, 11f));
            }
            return true;
        }
    }
}
