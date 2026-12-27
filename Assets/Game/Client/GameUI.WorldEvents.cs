using System.Collections.Generic;
using Hearth.Village;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H4-7, provisório até as telas novas (Evento-A e Mapa-Ameacas-A estão com outra pessoa, e os
    /// rótulos de fase daquele mockup foram reprovados): um alerta na pilha do HUD B por evento (o
    /// nome e em quantos dias; a disputa de cada cratera e o acampamento do clã com chave própria);
    /// o clique abre a ficha lateral com onde e o que dá para fazer (com o custo e o efeito). O aviso
    /// com pausa é o do diário (Alerts.Warn). E uma linha no painel F9.
    /// </summary>
    public partial class GameUI
    {
        VisualElement _eventSheet;
        ScrollView _eventBody;
        float _eventAt;
        /// <summary>Os alertas dos eventos na pilha agora (chave → título mostrado).</summary>
        readonly Dictionary<string, string> _eventAlerts = new Dictionary<string, string>();
        readonly List<string> _eventGone = new List<string>();
        readonly Dictionary<string, string> _eventWanted = new Dictionary<string, string>();

        /// <summary>Os alertas dos eventos (meio segundo de intervalo): um por chave, só renova quando o título muda.</summary>
        void RefreshWorldEventLine()
        {
            if (Time.unscaledTime < _eventAt && _eventAt <= Time.unscaledTime + 1f) return;
            _eventAt = Time.unscaledTime + 0.35f; // relógio de parede: o HUD não é refeito a cada quadro
            EntityManager em = Em;
            double now = em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Seconds;
            _eventWanted.Clear();
            WorldEventState s = WorldEvents.Of(em);
            string line = WorldEvents.Line(em, now);
            if (line != null) _eventWanted["evento-mundial-" + s.Count] = line;
            foreach (int crater in Meteors.Contests(em)) _eventWanted["evento-cratera-" + crater] = "Vizinhos na cratera";
            if (Migration.ClanCamp(em, out OrcCamp camp)) _eventWanted["evento-cla"] = $"Acampamento {ClanRules.Name(camp.Clan)}: {camp.SeenWarriors} guerreiros";
            _eventGone.Clear();
            foreach (string key in _eventAlerts.Keys) if (!_eventWanted.ContainsKey(key)) _eventGone.Add(key);
            foreach (string key in _eventGone) { _eventAlerts.Remove(key); TirarAlerta(key); }
            bool changed = _eventGone.Count > 0;
            foreach (var kv in _eventWanted)
            {
                if (_eventAlerts.TryGetValue(kv.Key, out string shown) && shown == kv.Value) continue;
                _eventAlerts[kv.Key] = kv.Value;
                bool danger = kv.Key == "evento-cla" || (kv.Key.StartsWith("evento-mundial-") && s.Kind != WorldEventKind.Meteors);
                Alertar(kv.Key, "aviso", kv.Value, danger, double.MaxValue, OpenEventSheet);
                changed = true;
            }
            if (_eventWanted.Count == 0) CloseEventSheet();
            else if (changed && _eventSheet != null) RenderEventSheet();
        }

        void OpenEventSheet()
        {
            if (_eventSheet != null) { RenderEventSheet(); return; }
            _eventSheet = Cozy.FichaLateral("Evento", "aviso", CloseEventSheet, out _eventBody, out _);
            _root.Add(_eventSheet);
            RenderEventSheet();
        }

        void CloseEventSheet()
        {
            _eventSheet?.RemoveFromHierarchy();
            _eventSheet = null;
            _eventBody = null;
        }

        void RenderEventSheet()
        {
            if (_eventSheet == null) return;
            _eventBody.Clear();
            EntityManager em = Em;
            double now = em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Seconds;
            WorldEventState s = WorldEvents.Of(em);
            void Title(string text) { var l = Cozy.Text(text, 15f, Cozy.Honey, bold: true); l.style.marginTop = 8; _eventBody.Add(l); }
            void Line(string text, Color color) { var l = Cozy.Txt(text, 13f, color); l.style.marginTop = 4; l.style.whiteSpace = WhiteSpace.Normal; _eventBody.Add(l); }
            void Act(string text, System.Func<string> act, VisualElement cost = null)
            {
                var row = Cozy.Row(0);
                row.style.marginTop = 4;
                row.style.alignItems = Align.Center;
                Button b = Cozy.Btn(text, () => { string why = act(); if (why != null) ColonyLog.Post(Em, why, MessageKind.Info); RenderEventSheet(); }, Cozy.BtnKind.Secondary, small: true);
                b.style.marginRight = 8;
                row.Add(b);
                if (cost != null) row.Add(cost);
                _eventBody.Add(row);
            }
            if (s.Phase != WorldEventPhase.Idle)
            {
                Title(WorldEvents.Name(s.Kind));
                Line(WorldEvents.Line(em, now), Cozy.Creme);
                Line(WorldEvents.Direction(em, s.Where), Cozy.CremeSuave);
                switch (s.Kind)
                {
                    case WorldEventKind.Eruption:
                        if (s.Phase == WorldEventPhase.Event || s.Phase == WorldEventPhase.After)
                            Line($"Lavoura a até {WorldEventRules.AshRadius:0} do vulcão: metade do crescimento por {WorldEventRules.AshSlowDays:0} dias.", Cozy.CremeSuave);
                        break;
                    case WorldEventKind.Surge when Surge.SeedAlive(em) && Surge.Of(em).SeedCore:
                        Act($"Cortar a semente · {WorldEventRules.SeedSeconds:0} s de machado", () => Surge.OrderSeedCut(em, out string why) ? null : why);
                        break;
                    case WorldEventKind.Surge:
                        if (s.Phase == WorldEventPhase.Event && !Surge.SeedMode(em)) Line("Cortar uma raiz encerra o surto.", Cozy.CremeSuave);
                        break;
                    case WorldEventKind.Migration when s.Phase == WorldEventPhase.Event:
                    {
                        int fighters = Migration.FreeFighters(em).Count;
                        Act($"Interceptar o clã · carroças: {WorldEventRules.CartFood} comida, {WorldEventRules.CartIron} ferro",
                            () => Migration.Intercept(em, now, out string why) ? null : why,
                            Cozy.LinhaCusto(Cozy.Icone("espadas", 22f), "Lutadores livres", 1, fighters));
                        break;
                    }
                }
            }
            foreach (int crater in Meteors.Contests(em))
            {
                int k = crater;
                Title("Vizinhos na cratera");
                Act($"Ceder · relação +{WorldEventRules.CedeRelation:0.00}", () => Meteors.Choose(em, k, CraterChoice.Cede) ? null : "já resolvido");
                Act("Dividir · metade do minério para cada", () => Meteors.Choose(em, k, CraterChoice.Divide) ? null : "já resolvido");
                Act($"Tomar · relação {WorldEventRules.TakeRelation:0.00}", () => Meteors.Choose(em, k, CraterChoice.Take) ? null : "já resolvido");
            }
            if (Migration.ClanCamp(em, out OrcCamp camp))
            {
                Title("Acampamento " + ClanRules.Name(camp.Clan));
                Line($"{camp.SeenWarriors} guerreiros · {WorldEvents.Direction(em, (float2)camp.Location)}", Cozy.Creme);
                int id = camp.CampId;
                // Um acampamento como os outros: a ficha dele, com o objetivo na faixa de Defesa.
                Act("Ver acampamento", () => { CloseEventSheet(); OpenCamp(id); return null; });
            }
        }
        /// <summary>O painel F9: forçar um evento (começa pelos sinais).</summary>
        void DevWorldEvents(VisualElement row, System.Func<VisualElement, string, System.Action, Button> small)
        {
            foreach (WorldEventKind k in new[] { WorldEventKind.Eruption, WorldEventKind.Surge, WorldEventKind.WanderingDragon, WorldEventKind.Migration, WorldEventKind.Meteors })
            {
                WorldEventKind kind = k;
                small(row, WorldEvents.Name(k), () =>
                {
                    EntityManager em = Em;
                    double now = em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Seconds;
                    if (!WorldEvents.Force(em, kind, now)) ColonyLog.Post(em, "Já há um evento em curso.", MessageKind.Info);
                });
            }
            small(row, "pular fase", () =>
            {
                EntityManager em = Em;
                double now = em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Seconds;
                if (WorldEvents.Of(em).Phase == WorldEventPhase.Idle) { ColonyLog.Post(em, "Nenhum evento em curso.", MessageKind.Info); return; }
                WorldEvents.SkipPhase(em, now);
                DayNight.Snap();
            });
        }
    }
}
