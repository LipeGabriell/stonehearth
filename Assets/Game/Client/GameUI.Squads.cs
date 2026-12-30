using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Os esquadrões na faixa de Defesa (BASE-5, 3.16): um por linha, com quantos são, o entrosamento e as vitórias.
    /// Aberto, mostra quem está nele e quem está livre; um clique põe ou tira.
    /// </summary>
    public partial class GameUI
    {
        int _squadOpen;

        void SquadRows(VisualElement panel)
        {
            if (!TacticsRules.On) return;
            EntityManager em = Em;
            var free = new List<(Entity v, Villager who)>();
            var members = new Dictionary<int, List<(Entity v, Villager who)>>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Villager who = em.GetComponentData<Villager>(v);
                    int squad = Squads.Of(em, who.Id, out _);
                    if (squad != 0)
                    {
                        if (!members.TryGetValue(squad, out var l)) members[squad] = l = new List<(Entity, Villager)>();
                        l.Add((v, who));
                    }
                    else if (Squads.Eligible(em, v)) free.Add((v, who));
                }
            using NativeArray<Squad> squads = Squads.All(em).ToNativeArray(Allocator.Temp);
            if (squads.Length == 0 && free.Count < Squads.Fewest) return; // vila pequena: não há esquadrão

            void Again() => OpenSubmenu("defesa");
            foreach (Squad s in squads)
            {
                int id = s.Id;
                members.TryGetValue(id, out var crew);
                int count = crew?.Count ?? 0;
                float bond = Squads.Bond(em, id);
                var row = Cozy.Row(6);
                row.name = "esquadrao-" + id;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 4;
                row.style.flexWrap = Wrap.Wrap;
                var name = Cozy.Text(s.Name.ToString(), 12f, Cozy.Creme, bold: true);
                name.style.marginRight = 8;
                row.Add(name);
                row.Add(Cozy.Chip(count == 1 ? "1 integrante" : $"{count} integrantes", Cozy.ChipKind.Plain));
                VisualElement together = Cozy.Chip($"entrosamento {Squads.BondName(bond)}", bond >= 50f ? Cozy.ChipKind.Good : Cozy.ChipKind.Info);
                together.tooltip = $"{bond:0} de 100. Sobe a cada luta ganha juntos. Quem é novo começa baixo.";
                row.Add(together);
                if (s.Wins > 0) row.Add(Cozy.Chip(s.Wins == 1 ? "1 vitória" : $"{s.Wins} vitórias", Cozy.ChipKind.Plain));
                bool open = _squadOpen == id;
                Button see = Cozy.Button(open ? "Fechar" : "Quem está nele", () => { _squadOpen = open ? 0 : id; Again(); }, Cozy.CreamDark, 12f);
                see.name = "esquadrao-abrir-" + id;
                row.Add(see);
                if (open)
                {
                    Button end = Cozy.Button("Desfazer", () => { Squads.Disband(Em, id); _squadOpen = 0; Again(); }, Cozy.Terracotta, 12f);
                    end.tooltip = "O entrosamento deste esquadrão se perde.";
                    row.Add(end);
                }
                panel.Add(row);
                if (!open) continue;
                panel.Add(People(crew, "Clique para tirar do esquadrão.", v => { Squads.Leave(Em, Em.GetComponentData<Villager>(v).Id); Again(); }));
                if (free.Count == 0 || count >= Squads.Most) continue;
                panel.Add(Cozy.Text("Livres", 12f, Cozy.CremeSuave));
                panel.Add(People(free, "Clique para entrar no esquadrão.", v => { Squads.Join(Em, id, Em.GetComponentData<Villager>(v).Id); Again(); }));
            }
            if (free.Count < Squads.Fewest) return;
            var make = Cozy.Row(6);
            make.style.alignItems = Align.Center;
            make.style.marginTop = 4;
            make.Add(Cozy.Text($"{free.Count} moradores sem esquadrão", 12f, Cozy.CremeSuave));
            Button form = Cozy.Button("Montar esquadrões", () => { Squads.Suggest(Em); Again(); }, Cozy.Sage, 12f);
            form.name = "esquadrao-montar";
            form.tooltip = "Reparte quem está livre em grupos de uns dez, com gente de frente, de longe e curandeiro em cada um.";
            make.Add(form);
            panel.Add(make);
        }

        VisualElement People(List<(Entity v, Villager who)> people, string tip, System.Action<Entity> click)
        {
            var box = Cozy.Row(4);
            box.style.flexWrap = Wrap.Wrap;
            if (people == null) return box;
            foreach ((Entity v, Villager who) in people)
            {
                Entity self = v;
                FightRole role = VillagerSystem.RoleOf(Em, v, out string why);
                var tile = Cozy.Row(4);
                tile.style.alignItems = Align.Center;
                tile.style.marginRight = 8;
                tile.style.marginBottom = 3;
                VisualElement face = Portraits.Element(who.VisualLook, who.Profession, 30f);
                face.pickingMode = PickingMode.Ignore;
                tile.Add(face);
                var text = Cozy.Column();
                text.Add(Cozy.Text(who.Name.ToString(), 12f, Cozy.Creme));
                text.Add(Cozy.Text($"{Squads.RoleName(role)}, {TradeLevels.Name(VillagerSystem.ReflexLevel(Em, v))}", 10f, Cozy.CremeSuave));
                text.pickingMode = PickingMode.Ignore;
                tile.Add(text);
                tile.tooltip = why + " " + tip;
                tile.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); if (Em.Exists(self)) click(self); });
                box.Add(tile);
            }
            return box;
        }

        /// <summary>O balão de um chamado: o desenho e a palavra.</summary>
        void ShowCall(BalloonCue cue, Mind mind, VisualElement content, float now)
        {
            if (!GameSettings.FightCalls) return;
            (int glyph, string word, Color tint) = (FightCall)cue.Value switch
            {
                FightCall.Swap => (PixelScript.Swap, "Troca!", Cozy.Honey),
                FightCall.Watch => (PixelScript.Cry, "Cuidado!", Cozy.Terracotta),
                FightCall.Here => (PixelScript.Down, "Aqui!", Cozy.Honey),
                FightCall.Hurt => (PixelScript.Heart, "Ferido!", Cozy.Berry),
                _ => (PixelScript.Back, "Recuar!", Cozy.Terracotta),
            };
            // Troca, Cuidado e Recuar têm o desenho aprovado; Aqui e Ferido ainda usam o de letra.
            string drawing = (FightCall)cue.Value switch { FightCall.Swap => "chamado_troca", FightCall.Watch => "chamado_cuidado", FightCall.FallBack => "chamado_recuar", _ => null };
            content.Add(drawing != null ? Cozy.Icon("icones/" + drawing, Color.white, 36f) : PixelScript.Element(glyph, tint, Px));
            content.Add(Gap(Cozy.Text(word, 20f, BalloonInk, bold: true)));
            Show(cue.Who, mind, BalloonShape.Speech, tint, content, 6, 1.5f, now);
        }
    }
}
