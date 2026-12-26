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
    /// H3-2, telas PROVISÓRIAS (os mockups Vizinho-A/B, Proposta-A e Guerra-A ainda não foram
    /// escolhidos): na ficha da vila vizinha, o chefe e o temperamento, a relação e a faixa, o que
    /// está aberto (tratado, aliança, queixa, rixa, guerra), as propostas com quem leva, o presente,
    /// o socorro e os moradores conhecidos; no quadro do personagem vizinho, a ficha curta, a
    /// resposta ao enviado e a ordem de ataque com a confirmação.
    /// </summary>
    public partial class GameUI
    {
        Entity _emissary;
        Entity _attackAsked;

        /// <summary>A parte da diplomacia na ficha da vila vizinha.</summary>
        void DiplomacyDetail(Entity town, VisualElement into)
        {
            EntityManager em = Em;
            if (!em.Exists(town) || !em.HasComponent<Town>(town)) return;
            Town t = em.GetComponentData<Town>(town);
            TownDiplomacy d = Diplomacy.Of(em, town);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            TownBand band = Diplomacy.Band(t, d, now);

            VisualElement who = Section("Chefe e relação");
            who.Add(Line("Chefe", $"{d.Chief} · {Diplomacy.TemperName(d.Temper)}"));
            who.Add(Line("Temperamento", Diplomacy.TemperEffect(d.Temper)));
            who.Add(Line("Relação", $"{t.Relation:+0.00;−0.00;0.00} · {Diplomacy.BandName(band)}", t.Relation >= 0 ? Cozy.Broto : Cozy.Telha));
            who.Add(Line("Abre", Diplomacy.BandOpens(band)));
            if (d.Destroyed) who.Add(Line("Estado", "arrasada para sempre", Cozy.Telha));
            else if (now < d.RuinUntil) who.Add(Line("Estado", $"arrasada pelos orcs · volta em {Days(d.RuinUntil - now)}", Cozy.Telha));
            into.Add(who);

            // O que está aberto.
            VisualElement open = Section("Em aberto");
            if (t.Treaty) open.Add(Line("Tratado", $"há {Diplomacy.TreatyDays(d, now):0} dias", Cozy.Broto));
            if (d.Alliance) open.Add(Line("Aliança", "guardas vêm quando a vila é atacada", Cozy.Broto));
            if (d.Complaint != ComplaintState.None)
            {
                string state = d.Complaint switch
                {
                    ComplaintState.Coming => "enviado a caminho",
                    ComplaintState.Open => "esperando resposta",
                    ComplaintState.Rent => $"foro · −{Land.RentOf(d)} moedas por dia",
                    ComplaintState.Share => ShareCollectors.Of(em, town) != Entity.Null ? "divisão · buscando a parte" : $"divisão · coleta em {Days(d.ShareNext - now)}",
                    ComplaintState.Ignored => $"ignorada · −{DiplomacyRules.ComplaintIgnoredPerDay:0.00} por dia",
                    _ => $"ultimato · guerra em {Days(d.UltimatumUntil - now)}",
                };
                open.Add(Line("Queixa de terra", state, d.Complaint is ComplaintState.Ignored or ComplaintState.Ultimatum ? Cozy.Telha : (Color?)null));
            }
            if (d.FeudWith != Entity.Null && em.Exists(d.FeudWith))
                open.Add(Line("Rixa", $"com {em.GetComponentData<Town>(d.FeudWith).Name} · {Days(d.FeudUntil - now)}{(d.Mediated ? " · mediada" : "")} · negociar: −{DiplomacyRules.FeudTrade:0.00} com a outra", Cozy.Telha));
            if (d.Enemy && !d.Destroyed)
            {
                open.Add(Line("Guerra", $"{War.Available(t, d)} soldados · bando em {Days(d.NextWarBand - now)}", Cozy.Telha));
                if (War.HasBandOut(em, town)) open.Add(Line("Bando de guerra", "a caminho", Cozy.Telha));
            }
            if (TownRaids.Of(em, town, out TownRaid raid))
                open.Add(Line("Orcs a caminho", $"{raid.Orcs} · chegam em {Hours(raid.ArriveAt - now)}{(raid.HelpSent ? " · socorro mandado" : "")}", Cozy.Telha));
            BannerState bs = Banners.Of(em);
            if (bs.Place == BannerPlace.Town && bs.Town == town) open.Add(Line("Nosso estandarte", $"guardado lá · {Days(bs.Deadline - now)}", Cozy.Telha));
            Entity envoy = Envoys.OnTheWay(em, town);
            if (envoy != Entity.Null) open.Add(Line("Enviado", em.HasComponent<Envoy>(envoy) ? "na vila" : "a caminho"));
            if (open.childCount > 1) into.Add(open);

            if (d.Destroyed) return;

            // A resposta ao enviado que está no estandarte.
            if (envoy != Entity.Null && em.HasComponent<Envoy>(envoy) && em.GetComponentData<Envoy>(envoy).Arrived && !em.GetComponentData<Envoy>(envoy).Leaving)
                into.Add(EnvoyBox(envoy));

            if (d.Enemy)
            {
                VisualElement war = Section("Guerra");
                Entity target = town;
                Button attack = Cozy.Button($"Atacar {t.Name} · lutadores livres", () =>
                {
                    string why = null;
                    string key = "guerra:" + Em.GetComponentData<Town>(target).Name; // EXTRA-2: pelo caminho traçado, se houver
                    if (WithWay(key, () => War.SendAssault(Em, target, out why))) _wayDrafts.Remove(key);
                    else if (ToolController.Instance != null) ToolController.Instance.Message = why + ".";
                    RenderWindow();
                }, Cozy.Terracotta, 11f);
                war.Add(attack);
                war.Add(WayButton("guerra:" + t.Name, t.Name.ToString(), Defense.RallyPoint(em), Trade.TownGate(em, t), false, RenderWindow));
                into.Add(war);
                return;
            }

            // As propostas, com quem leva.
            VisualElement deal = Section("Propostas");
            Entity carrier = Carrier();
            var pick = Cozy.Row(4);
            pick.style.alignItems = Align.Center;
            pick.Add(Cozy.Txt("Quem leva:", 11f, Cozy.CremeSuave));
            pick.Add(Cozy.Button(carrier != Entity.Null ? em.GetComponentData<Hearth.Village.Villager>(carrier).Name.ToString() + " ▸" : "ninguém livre", () => { _emissary = NextCarrier(_emissary); RenderWindow(); }, Cozy.CreamDark, 11f));
            deal.Add(pick);
            foreach (Proposal p in new[] { Proposal.Treaty, Proposal.Alliance, Proposal.PayRent, Proposal.Share, Proposal.BreakTreaty, Proposal.Mediate })
            {
                string no = Envoys.Refusal(em, town, p, now);
                if (no != null && p is Proposal.PayRent or Proposal.Share or Proposal.Mediate or Proposal.BreakTreaty) continue; // só o que cabe agora
                Proposal chosen = p;
                Entity target = town;
                var row = Cozy.Row(4);
                row.style.alignItems = Align.Center;
                Button send = Cozy.Button(Envoys.ProposalName(p), () =>
                {
                    string why = null;
                    string key = "emissario:" + Em.GetComponentData<Town>(target).Name; // EXTRA-2: pelo caminho traçado, se houver
                    if (!WithWay(key, () => Envoys.Send(Em, target, Carrier(), chosen, out why)) && ToolController.Instance != null) ToolController.Instance.Message = why + ".";
                    else if (why == null) _wayDrafts.Remove(key);
                    RenderWindow();
                }, Cozy.Sage, 11f);
                send.SetEnabled(no == null && carrier != Entity.Null);
                row.Add(send);
                row.Add(Cozy.Txt(no ?? ProposalEffect(p, d), 10f, no == null ? Cozy.Creme : Cozy.Telha));
                deal.Add(row);
            }
            // EXTRA-2: o caminho do emissário.
            if (carrier != Entity.Null)
                deal.Add(WayButton("emissario:" + t.Name, t.Name.ToString(), em.GetComponentData<VillagerBody>(carrier).Feet, Trade.TownGate(em, t), false, RenderWindow));
            // O presente vai por carroça.
            Item gift = GiftItem(t);
            foreach (int value in new[] { DiplomacyRules.MediationGift, 100 })
            {
                int count = math.max(1, (int)math.ceil(value / math.max(1f, Diplomacy.GiftValue(gift, 1))));
                int worth = Diplomacy.GiftValue(gift, count);
                Entity target = town;
                Item item = gift;
                var row = Cozy.Row(4);
                row.style.alignItems = Align.Center;
                Button give = Cozy.Button($"Presente · {ItemCatalog.CountName(gift, count)}", () =>
                {
                    if (!Trade.SendGift(Em, target, item, count, out string why) && ToolController.Instance != null) ToolController.Instance.Message = why + ".";
                    RenderWindow();
                }, Cozy.CreamDark, 11f);
                give.SetEnabled(!t.OnRoad && Colony.Stock(em).Get(gift) >= count);
                row.Add(give);
                row.Add(Cozy.Txt($"{worth} moedas de valor · +{Diplomacy.GiftGain(worth, d.Temper):0.00}", 10f, Cozy.Creme));
                deal.Add(row);
            }
            foreach (Item precious in new[] { Item.Relic, Item.Jewel })
            {
                // H4-1: a relíquia (200 de presente) e a joia vão de presente uma de cada vez.
                if (Colony.Stock(em).Get(precious) <= 0) continue;
                Entity target = town;
                Item item = precious;
                var row = Cozy.Row(4);
                row.style.alignItems = Align.Center;
                Button give = Cozy.Button($"Presente · {ItemCatalog.CountName(precious, 1)}", () =>
                {
                    if (!Trade.SendGift(Em, target, item, 1, out string why) && ToolController.Instance != null) ToolController.Instance.Message = why + ".";
                    RenderWindow();
                }, Cozy.CreamDark, 11f);
                give.SetEnabled(!t.OnRoad);
                row.Add(give);
                row.Add(Cozy.Txt($"{Diplomacy.GiftValue(precious, 1)} moedas de valor · +{Diplomacy.GiftGain(Diplomacy.GiftValue(precious, 1), d.Temper):0.00}", 10f, Cozy.Creme));
                deal.Add(row);
            }
            if (raid.Town == town && TownRaids.Of(em, town, out _) && !raid.HelpSent)
            {
                Entity target = town;
                deal.Add(Cozy.Button($"Mandar socorro · +{DiplomacyRules.HelpInTime:0.00} se chega a tempo", () =>
                {
                    TownRaids.Answer(Em, target, true, Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds);
                    RenderWindow();
                }, Cozy.Terracotta, 11f));
            }
            into.Add(deal);

            // Os moradores conhecidos.
            if (em.HasBuffer<TownResident>(town))
            {
                VisualElement folk = Section("Moradores conhecidos");
                DynamicBuffer<TownResident> list = em.GetBuffer<TownResident>(town);
                for (int i = 0; i < list.Length; i++)
                {
                    TownResident r = list[i];
                    string what = r.Gone ? "fora · aprendiz em " + Days(r.GoneUntil - now)
                        : $"{Residents.RoleName(r)} · nível {r.Level}" + (r.Makes != default ? $" · {ItemCatalog.Name(r.Makes).ToLowerInvariant()}" : "")
                          + (r.Friendship > 0f ? $" · amizade {r.Friendship:0.00}" : "") + (r.Bought > 0 ? $" · comprou {r.Bought}" : "");
                    folk.Add(Line(r.Name.ToString(), what, r.Friendship >= DiplomacyRules.ArtisanFriendFrom ? Cozy.Broto : (Color?)null));
                }
                into.Add(folk);
            }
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

        /// <summary>Quem leva a proposta: o escolhido, se ainda pode; senão o primeiro adulto livre.</summary>
        Entity Carrier()
        {
            if (_emissary != Entity.Null && Envoys.CanCarry(Em, _emissary, out _)) return _emissary;
            _emissary = NextCarrier(Entity.Null);
            return _emissary;
        }

        Entity NextCarrier(Entity after)
        {
            using var q = Em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            var free = new List<Entity>();
            foreach (Entity v in all) if (Envoys.CanCarry(Em, v, out _)) free.Add(v);
            if (free.Count == 0) return Entity.Null;
            int i = free.IndexOf(after);
            return free[(i + 1) % free.Count];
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
                var row = Cozy.Row(4);
                row.style.alignItems = Align.Center;
                row.Add(Cozy.Button(a.Label, () => { Envoys.Answer(Em, envoy, answer); RenderWindow(); },
                    answer == EnvoyAnswer.Ignore ? Cozy.CreamDark : Cozy.Sage, 11f));
                row.Add(Cozy.Txt(a.Effect, 10f, Cozy.Creme));
                box.Add(row);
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
