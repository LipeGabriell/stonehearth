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
    /// rótulos de fase daquele mockup foram reprovados): uma linha sob a previsão com o nome do
    /// evento e em quantos dias; o clique abre uma ficha curta com onde e o que dá para fazer (com o
    /// custo e o efeito). O aviso com pausa é o do diário (Alerts.Warn). E uma linha no painel F9.
    /// </summary>
    public partial class GameUI
    {
        VisualElement _eventLine, _eventSheet;
        Label _eventText;
        float _eventTimer;
        string _eventShown;

        VisualElement BuildWorldEventLine()
        {
            _eventLine = HudPanel(Cozy.Row(0), 10f, 6f);
            _eventLine.style.marginTop = 6;
            _eventLine.style.alignItems = Align.Center;
            _eventLine.style.display = DisplayStyle.None;
            _eventLine.pickingMode = PickingMode.Position;
            _eventLine.Add(Cozy.Icon("icons/flag", Cozy.Terracotta, 18f));
            _eventText = Cozy.Txt("", 13f, Cozy.Mel);
            _eventText.style.marginLeft = 6;
            _eventText.pickingMode = PickingMode.Ignore;
            _eventLine.Add(_eventText);
            _eventLine.RegisterCallback<ClickEvent>(_ => ToggleEventSheet());
            return _eventLine;
        }

        /// <summary>A linha do evento (meio segundo de intervalo): some quando não há nada.</summary>
        void RefreshWorldEventLine()
        {
            if (_eventLine == null) return;
            _eventTimer -= Time.unscaledDeltaTime;
            if (_eventTimer > 0f) return;
            _eventTimer = 0.5f;
            EntityManager em = Em;
            double now = em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Seconds;
            string line = WorldEvents.Line(em, now);
            if (line == null && Meteors.Contests(em).Count > 0) line = "Vizinhos na cratera";
            if (line == null && Migration.ClanCamp(em, out ClanCamp camp)) line = $"Acampamento do clã: {camp.Warriors} guerreiros";
            _eventLine.style.display = line == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (line == null) { if (_eventSheet != null) { _eventSheet.RemoveFromHierarchy(); _eventSheet = null; } return; }
            if (line != _eventShown) { _eventShown = line; _eventText.text = line; if (_eventSheet != null) RenderEventSheet(); }
        }

        void ToggleEventSheet()
        {
            if (_eventSheet != null) { _eventSheet.RemoveFromHierarchy(); _eventSheet = null; return; }
            _eventSheet = Cozy.Panel(new VisualElement(), 10f);
            _eventSheet.style.position = Position.Absolute;
            _eventSheet.style.right = 12;
            _eventSheet.style.top = 150;
            _eventSheet.style.width = 340;
            _eventSheet.pickingMode = PickingMode.Position;
            _root.Add(_eventSheet);
            RenderEventSheet();
        }

        void RenderEventSheet()
        {
            if (_eventSheet == null) return;
            _eventSheet.Clear();
            EntityManager em = Em;
            double now = em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Seconds;
            WorldEventState s = WorldEvents.Of(em);
            void Line(string text, Color color) { var l = Cozy.Txt(text, 13f, color); l.style.marginTop = 4; l.style.whiteSpace = WhiteSpace.Normal; _eventSheet.Add(l); }
            void Act(string text, System.Func<string> act)
            {
                Button b = Cozy.Btn(text, () => { string why = act(); if (why != null) ColonyLog.Post(Em, why, MessageKind.Info); RenderEventSheet(); }, Cozy.BtnKind.Secondary, small: true);
                b.style.marginTop = 4;
                b.style.alignSelf = Align.FlexStart;
                _eventSheet.Add(b);
            }
            if (s.Phase != WorldEventPhase.Idle)
            {
                _eventSheet.Add(Cozy.Text(WorldEvents.Name(s.Kind), 15f, Cozy.Honey, bold: true));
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
                        Act($"Interceptar o clã · {fighters} lutadores · carroças: {WorldEventRules.CartFood} comida, {WorldEventRules.CartIron} ferro",
                            () => Migration.Intercept(em, now, out string why) ? null : why);
                        break;
                    }
                }
            }
            foreach (int crater in Meteors.Contests(em))
            {
                int k = crater;
                _eventSheet.Add(Cozy.Text("Vizinhos na cratera", 15f, Cozy.Honey, bold: true));
                Act($"Ceder · relação +{WorldEventRules.CedeRelation:0.00}", () => Meteors.Choose(em, k, CraterChoice.Cede) ? null : "já resolvido");
                Act("Dividir · metade do minério para cada", () => Meteors.Choose(em, k, CraterChoice.Divide) ? null : "já resolvido");
                Act($"Tomar · relação {WorldEventRules.TakeRelation:0.00}", () => Meteors.Choose(em, k, CraterChoice.Take) ? null : "já resolvido");
            }
            if (Migration.ClanCamp(em, out ClanCamp camp))
            {
                _eventSheet.Add(Cozy.Text("Acampamento do clã", 15f, Cozy.Honey, bold: true));
                Line($"{camp.Warriors} guerreiros · {WorldEvents.Direction(em, (float2)camp.Location)}", Cozy.Creme);
                Act($"Atacar · {Migration.FreeFighters(em).Count} lutadores", () => Migration.AttackCamp(em, out string why) ? null : why);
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
                WorldEventState s = WorldEvents.Of(em);
                double now = em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Seconds;
                if (s.Phase == WorldEventPhase.Signs) { s.EventAt = now; WorldEvents.Set(em, s); }
            });
        }
    }
}
