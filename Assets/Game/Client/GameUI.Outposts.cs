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
    public partial class GameUI
    {
        string _outpostNotice;
        int _outpostRegionIndex;
        Entity _outpostSelected;

        VisualElement OutpostPanel()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            var panel = Section("Postos avançados");
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Outpost>());
            using var posts = q.ToEntityArray(Allocator.Temp);
            using var config = em.CreateEntityQuery(ComponentType.ReadOnly<VoxelWorldConfig>());
            if (config.IsEmpty) return panel;

            var regions = new List<int2>();
            var choices = new List<string>();
            if (em.HasBuffer<KnownRegion>(colony))
            {
                var occupied = new HashSet<int2>();
                foreach (Entity post in posts) occupied.Add(Outposts.Region(em.GetComponentData<Outpost>(post)));
                VoxelWorldConfig cfg = config.GetSingleton<VoxelWorldConfig>();
                int2 size = cfg.WorldSizeInColumns * cfg.SubchunkSize.xz;
                int2 home = em.HasComponent<ColonyBanner>(colony)
                    ? Regions.Of(em.GetComponentData<ColonyBanner>(colony).Cell.xz) : new int2(-1);
                var known = em.GetBuffer<KnownRegion>(colony, true);
                foreach (KnownRegion record in known)
                {
                    int2 r = record.Region;
                    if (r.Equals(home) || math.any(r < 0) || math.any(r * Regions.Size >= size) || occupied.Contains(r)) continue;
                    regions.Add(r);
                }
                // Nearest candidates come first, so the first route can be short.
                regions.Sort((a, b) => math.csum(math.abs(a - home)).CompareTo(math.csum(math.abs(b - home))));
                foreach (int2 r in regions) choices.Add(RegionName(r));
            }
            if (_outpostNotice != null) panel.Add(Cozy.Txt(_outpostNotice, 12f, Cozy.Mel, wrap: true));
            var actions = Cozy.Row(6f);
            actions.style.flexWrap = Wrap.Wrap;
            actions.Add(Cozy.Button("Mapa e expedições", () => SelectTab("Mapa"), Cozy.CreamDark, 11f));
            if (choices.Count > 0)
            {
                _outpostRegionIndex = Mathf.Clamp(_outpostRegionIndex, 0, choices.Count - 1);
                var pick = new DropdownField(choices, _outpostRegionIndex);
                pick.RegisterValueChangedCallback(evt => _outpostRegionIndex = choices.IndexOf(evt.newValue));
                actions.Add(pick);
                actions.Add(Cozy.Button("Ver local", () =>
                {
                    if (Outposts.TrySite(Em, regions[_outpostRegionIndex], out int3 cell, out string why))
                        ShowOutpostLocation(cell);
                    else { _outpostNotice = why; RenderWindow(); }
                }, Cozy.CreamDark, 11f));
                actions.Add(Cozy.Button($"Fundar · {Outposts.BuildLogs} toras e 1 carrinho de mão", () =>
                {
                    if (Outposts.Found(Em, regions[_outpostRegionIndex], out Entity e, out string why))
                    {
                        _outpostSelected = e;
                        _outpostNotice = null;
                    }
                    else _outpostNotice = why;
                    RenderWindow();
                }, Cozy.Sage, 11f));
            }
            else if (posts.Length == 0)
                panel.Add(Cozy.Txt("Envie um cartógrafo para mapear uma região e fundar um posto mineiro.", 12f, Cozy.CremeSuave, wrap: true));
            panel.Add(actions);

            if (posts.Length == 0) return panel;
            var tabs = Cozy.Row(6f);
            tabs.style.flexWrap = Wrap.Wrap;
            if (!em.Exists(_outpostSelected) || !em.HasComponent<Outpost>(_outpostSelected)) _outpostSelected = posts[0];
            foreach (Entity e in posts)
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                tabs.Add(Cozy.Button((p.Satellite ? "Cidade " : "Posto ") + RegionName(Outposts.Region(p)),
                    () => { _outpostSelected = e; _outpostNotice = null; RenderWindow(); },
                    e == _outpostSelected ? Cozy.Sage : Cozy.CreamDark, 11f));
            }
            panel.Add(tabs);
            RenderOutpost(panel, _outpostSelected);
            return panel;
        }

        static string RegionName(int2 region) => $"{region.x + 1}, {region.y + 1}";

        void RenderOutpost(VisualElement panel, Entity e)
        {
            EntityManager em = Em;
            Outpost p = em.GetComponentData<Outpost>(e);
            var crew = em.GetBuffer<OutpostCrew>(e, true);
            int count = crew.Length, capacity = p.Satellite ? 6 : 4;
            var (row, left, right) = Columns();
            var supply = Section(p.Satellite ? "Cidade satélite" : "Posto mineiro", "Estoque, extração e rota deste assentamento.");
            string status = p.AmbushUntil > 0 ? "Emboscada! Aproxime um combatente da carroça."
                : p.Contested ? "Patrulha orc: transporte suspenso"
                : p.RouteBlocked ? "Sem rota. Abra uma passagem seca com degraus de até 1 voxel."
                : p.Trip == 1 ? "Carroça a caminho do posto"
                : p.Trip == 2 ? "Carroça voltando à vila" : "Carroça na vila";
            supply.Add(Cozy.Txt(status, 12f, p.Contested || p.RouteBlocked || p.AmbushUntil > 0 ? Cozy.Telha : Cozy.Creme, wrap: true));
            supply.Add(Line("Escolta", em.Exists(p.Escort) ? em.GetComponentData<Villager>(p.Escort).Name.ToString() : "Sem escolta"));
            if (p.LostCargo > 0) supply.Add(Line("Itens saqueados", p.LostCargo.ToString(), Cozy.Telha));
            supply.Add(Line("Rações", p.Food.ToString(), p.Food == 0 ? Cozy.Telha : Cozy.Creme));
            supply.Add(Line("Picaretas", p.Tools.ToString(), p.Tools == 0 ? Cozy.Telha : Cozy.Creme));
            if (p.CargoFood + p.CargoTools > 0)
                supply.Add(Line("Suprimentos em trânsito", $"{p.CargoFood} rações · {p.CargoTools} picaretas"));
            foreach (OutpostGoods g in em.GetBuffer<OutpostGoods>(e, true))
                if (g.Stored + g.Cargo > 0)
                    supply.Add(Line(ItemCatalog.Name(g.Item), $"{g.Stored} no posto · {g.Cargo} na carroça"));
            supply.Add(Line("Entregas à vila", $"{p.Deliveries} viagens · {p.Delivered} recursos"));
            if (p.DepositEmpty) supply.Add(Cozy.Txt("Jazida esgotada.", 12f, Cozy.Telha));
            supply.Add(Cozy.Button("Ir ao posto", () => ShowOutpostLocation(p.Site), Cozy.CreamDark, 11f));
            if (p.AmbushUntil > 0) supply.Add(RescueCart(p.CartCell));
            if (p.Trip != 0) supply.Add(Cozy.Button("Ver carroça", () => ShowOutpostLocation(p.CartCell), Cozy.CreamDark, 11f));
            if (!p.Satellite)
            {
                string blocked = Outposts.CharterBlocked(em, e);
                if (blocked != null) supply.Add(Cozy.Txt(blocked, 11f, Cozy.CremeSuave, wrap: true));
                Button charter = Cozy.Button("Fundar cidade satélite", () =>
                {
                    Outposts.Charter(Em, e, out _outpostNotice);
                    RenderWindow();
                }, Cozy.Sage, 11f);
                charter.SetEnabled(blocked == null);
                supply.Add(charter);
            }
            left.Add(supply);

            var roster = Section($"Equipe fixa · {count}/{capacity}");
            roster.Add(Cozy.Txt("Com a carroça na vila, escolha um combatente da equipe para proteger a carga.", 11f, Cozy.CremeSuave, wrap: true));
            foreach (OutpostCrew member in crew)
            {
                Entity v = member.Villager;
                if (!em.Exists(v)) continue;
                Villager villager = em.GetComponentData<Villager>(v);
                var person = Cozy.Row(6f);
                bool mayor = p.Mayor == v;
                person.Add(Cozy.Txt(villager.Name.ToString() + (mayor ? " · Prefeitura" : ""), 12f, Cozy.Creme));
                if (p.Satellite && !mayor)
                    person.Add(Cozy.Button("Nomear", () => { Outposts.Appoint(Em, e, v); RenderWindow(); }, Cozy.CreamDark, 10f));
                person.style.flexWrap = Wrap.Wrap;
                if (p.Trip == 0 && Outposts.CanEscort(em, e, v))
                    person.Add(Cozy.Button(p.Escort == v ? "Retirar escolta" : "Escoltar", () =>
                    {
                        Outposts.SetEscort(Em, e, p.Escort == v ? Entity.Null : v);
                        RenderWindow();
                    }, Cozy.Sage, 10f));
                if (p.Escort != v || p.Trip == 0)
                    person.Add(Cozy.Button("Chamar de volta", () => { Outposts.Recall(Em, e, v); RenderWindow(); }, Cozy.CreamDark, 10f));
                roster.Add(person);
            }
            if (count < capacity)
            {
                using var query = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>());
                using var villagers = query.ToEntityArray(Allocator.Temp);
                var names = new List<string>();
                var workers = new List<Entity>();
                foreach (Entity v in villagers)
                {
                    if (!Outposts.CanAssign(em, v)) continue;
                    Villager villager = em.GetComponentData<Villager>(v);
                    names.Add($"{villager.Name} · {Professions.Name(villager.Profession)}");
                    workers.Add(v);
                }
                if (workers.Count > 0)
                {
                    var worker = new DropdownField(names, 0);
                    roster.Add(worker);
                    roster.Add(Cozy.Button("Designar morador", () =>
                    {
                        if (worker.index >= 0 && worker.index < workers.Count) Outposts.Assign(Em, e, workers[worker.index]);
                        RenderWindow();
                    }, Cozy.Sage, 11f));
                }
                else roster.Add(Cozy.Txt("Nenhum morador disponível.", 11f, Cozy.CremeSuave));
            }
            right.Add(roster);
            panel.Add(row);
        }

        Button RescueCart(int3 cell) => Cozy.Button("Enviar ajuda", () =>
        {
            Entity who = RoadFight.SendHelp(Em, cell);
            if (who == Entity.Null)
            {
                ColonyLog.Post(Em, "Nenhum combatente disponível.", MessageKind.Work, cell);
                return;
            }
            ShowOutpostLocation(cell);
        }, Cozy.Sage, 11f);

        void ShowOutpostLocation(int3 cell)
        {
            Rig?.ToSurface();
            Rig?.MoveTo(new Vector3(cell.x + 0.5f, cell.y, cell.z + 0.5f));
            CloseWindow();
        }
    }
}
