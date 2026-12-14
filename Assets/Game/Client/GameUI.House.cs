using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A finished house's window (a click on it): its name, who lives there (the beds in it and
    /// whose they are), how many it sleeps, and how nice it is inside (the furniture's beauty, in
    /// stars, as each room is scored). Renaming it and keeping it as a blueprint.
    /// </summary>
    public partial class GameUI
    {
        Entity _house;
        bool _renamingHouse;
        Entity _demolishAsked;

        public void OpenHouse(Entity house)
        {
            _house = house;
            _renamingHouse = false;
            OpenWindow("casa");
        }

        /// <summary>The beds standing inside a house's footprint.</summary>
        static void BedsIn(EntityManager em, in RoomSpec room, List<Entity> beds)
        {
            beds.Clear();
            int top = room.Corner.y + room.WallHeight * 2 + 2; // a second storey too
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in all)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(p);
                if (part.Kind != PartKind.Bed) continue;
                int3 a = part.Anchor;
                if (a.x > room.Corner.x && a.x < room.Corner.x + room.Size.x - 1 && a.z > room.Corner.z && a.z < room.Corner.z + room.Size.y - 1
                    && a.y > room.Corner.y && a.y <= top)
                    beds.Add(p);
            }
        }

        /// <summary>The name a house goes by: its own, else after the one who sleeps in all its beds.</summary>
        public static string HouseName(EntityManager em, Entity house, List<Entity> beds)
        {
            if (em.HasComponent<HouseName>(house))
            {
                string own = em.GetComponentData<HouseName>(house).Value.ToString();
                if (own.Length > 0) return own;
            }
            int owner = -1;
            foreach (Entity b in beds)
            {
                int id = em.HasComponent<BedOwner>(b) ? em.GetComponentData<BedOwner>(b).OwnerId : 0;
                owner = owner == -1 ? id : owner == id ? id : 0;
            }
            Entity who = owner > 0 ? ColonyLog.Find(em, owner) : Entity.Null;
            return who != Entity.Null ? "Casa de " + em.GetComponentData<Villager>(who).Name : "Casa";
        }

        readonly List<Entity> _houseBeds = new List<Entity>();

        void HouseWindow()
        {
            EntityManager em = Em;
            if (_house == Entity.Null || !em.Exists(_house) || !em.HasComponent<BuildingSpec>(_house))
            {
                _windowTitle.text = "Casa";
                Add(Cozy.Text("Esta casa já não existe.", 13f, Cozy.InkSoft));
                return;
            }
            Entity house = _house;
            BuildingSpec spec = em.GetComponentData<BuildingSpec>(house);
            RoomSpec room = spec.Room;
            BedsIn(em, room, _houseBeds);
            _windowTitle.text = HouseName(em, house, _houseBeds);

            if (_renamingHouse)
            {
                var row = Cozy.Row(6);
                var field = new TextField { value = em.HasComponent<HouseName>(house) ? em.GetComponentData<HouseName>(house).Value.ToString() : "" };
                field.maxLength = 40;
                field.style.width = 240;
                row.Add(field);
                row.Add(Cozy.Button("Ok", () =>
                {
                    var name = new FixedString64Bytes();
                    name.CopyFromTruncated(field.value.Trim());
                    if (Em.HasComponent<HouseName>(house)) Em.SetComponentData(house, new HouseName { Value = name });
                    else Em.AddComponentData(house, new HouseName { Value = name });
                    _renamingHouse = false;
                    RenderWindow();
                }, Cozy.Honey, 12f));
                Add(row);
            }

            // Size, and how many it sleeps.
            var facts = Cozy.Row(10);
            facts.style.alignItems = Align.Center;
            facts.Add(Cozy.Text($"{room.Size.x}×{room.Size.y}" + (spec.Storeys >= 2 ? " · 2 andares" : ""), 13f, Cozy.Creme, bold: true));
            facts.Add(Cozy.ItemIcon(Item.Bed, 20f));
            facts.Add(Cozy.Text(_houseBeds.Count == 0 ? "sem camas" : _houseBeds.Count == 1 ? "1 cama" : $"{_houseBeds.Count} camas", 13f, Cozy.Creme));
            Add(facts);

            // How nice it is, floor by floor, scored as the villagers feel it.
            VoxelReader reader = VoxelReader.Create(em);
            int floors = spec.Storeys >= 2 ? 2 : 1;
            for (int storey = 0; storey < floors; storey++)
            {
                int feetY = storey == 0 ? room.Corner.y + 1 : BuildPlanner.UpperOf(room).Corner.y + 1;
                bool found = false;
                RoomInfo info = default;
                for (int z = room.Corner.z + 1; z < room.Corner.z + room.Size.y - 1 && !found; z++)
                for (int x = room.Corner.x + 1; x < room.Corner.x + room.Size.x - 1 && !found; x++)
                {
                    var cell = new int3(x, feetY, z);
                    if (reader.IsLoaded(cell) && !reader.IsSolid(cell)) found = Rooms.Find(em, ref reader, cell, out info);
                }
                string beauty = !found ? "aberto (falta parede, porta ou telhado fechando)"
                    : info.Stars == 0 ? "simples · móveis e enfeites dão estrelas"
                    : new string('★', info.Stars) + $" · {info.BeautyPoints:0.#} pontos de decoração";
                string where = floors == 1 ? "" : storey == 0 ? "Térreo: " : "Andar de cima: ";
                Label pretty = Cozy.Text(where + beauty, 12f, found && info.Stars > 0 ? Cozy.Honey : Cozy.InkSoft);
                pretty.tooltip = "Cada móvel e enfeite soma pontos, divididos pelo tamanho do piso. Quarto bonito dá bom ânimo a quem dorme nele.";
                Add(pretty);
            }

            // Who lives here: each bed and whose it is (a click opens the bed to give it).
            Add(Cozy.Text("Moradores", 12f, Cozy.InkSoft));
            var people = Cozy.Row(4);
            people.style.flexWrap = Wrap.Wrap;
            foreach (Entity b in _houseBeds)
            {
                Entity bed = b;
                int id = em.HasComponent<BedOwner>(bed) ? em.GetComponentData<BedOwner>(bed).OwnerId : 0;
                Entity who = id > 0 ? ColonyLog.Find(em, id) : Entity.Null;
                string label = id == Travellers.BedForTravellers ? "Viajantes" : who != Entity.Null ? em.GetComponentData<Villager>(who).Name.ToString() : "Cama livre";
                Button btn = Cozy.Button(label, () => OpenBed(bed), who != Entity.Null ? Cozy.Sage : Cozy.CreamDark, 12f);
                btn.tooltip = "Abrir a cama para dar a alguém";
                people.Add(btn);
            }
            if (_houseBeds.Count == 0) people.Add(Cozy.Text("Ninguém: ponha camas dentro (Colocar).", 12f, Cozy.InkSoft));
            Add(people);

            var buttons = Cozy.Row(6);
            buttons.style.marginTop = 10;
            bool sure = _demolishAsked == house;
            Button down = Cozy.Button(sure ? "Confirmar: desmontar" : "Desmontar", () =>
            {
                if (_demolishAsked != house) { _demolishAsked = house; RenderWindow(); return; }
                _demolishAsked = Entity.Null;
                PlanCheck check = ConstructionApi.SubmitDemolish(Em, house, out _);
                if (ToolController.Instance != null)
                    ToolController.Instance.Message = check.Ok ? "A casa vai ser desmontada; o material volta para o estoque (o piso e os móveis ficam)."
                        : check.Problem == PlanProblem.Floating ? "Não dá: algo apoiado nela ficaria no ar." : "Não deu: " + check;
                if (check.Ok) { _window.style.display = DisplayStyle.None; _windowKind = ""; }
                else RenderWindow();
            }, sure ? Cozy.Terracotta : Cozy.CreamDark, 12f);
            down.tooltip = "Desmonta paredes e telhado (devolve 1 a cada 4 blocos). Salve a planta antes para reconstruir do seu jeito.";
            buttons.Add(down);
            buttons.Add(Cozy.Button("Renomear", () => { _renamingHouse = !_renamingHouse; RenderWindow(); }, Cozy.CreamDark, 12f));
            buttons.Add(Cozy.Button("Salvar planta", () =>
            {
                string name = HouseName(Em, house, _houseBeds);
                Blueprints.Write(Blueprints.FromRooms(name, new[] { room }));
                if (ToolController.Instance != null) ToolController.Instance.Message = $"Planta “{name}” salva. Veja em Construir › Plantas.";
            }, Cozy.CreamDark, 12f));
            Add(buttons);
        }
    }
}
