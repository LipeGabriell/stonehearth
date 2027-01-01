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
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in all)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(p);
                if (part.Kind != PartKind.Bed) continue;
                if (InRoom(room, part.Anchor)) beds.Add(p);
            }
        }

        static bool InRoom(in RoomSpec room, int3 a) =>
            a.x > room.Corner.x && a.x < room.Corner.x + room.Size.x - 1 && a.z > room.Corner.z && a.z < room.Corner.z + room.Size.y - 1
            && a.y > room.Corner.y && a.y <= room.Corner.y + room.WallHeight * 2 + 2; // a second storey too

        /// <summary>The name a house goes by: its own, else after the one who sleeps in all its beds.</summary>
        public static string HouseName(EntityManager em, Entity house, List<Entity> beds)
        {
            if (em.HasComponent<HouseName>(house))
            {
                string own = em.GetComponentData<HouseName>(house).Value.ToString();
                if (own.Length > 0) return own;
            }
            var sleepers = new List<int>();
            foreach (Entity b in beds)
                if (em.HasComponent<BedOwner>(b) && em.GetComponentData<BedOwner>(b).OwnerId > 0) sleepers.Add(em.GetComponentData<BedOwner>(b).OwnerId);
            string couple = Lives.CoupleHouseName(em, sleepers); // H3-4: the house a couple sleeps in
            if (couple != null) return couple;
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
                ObjectIdentity("Casa", SheetIcon("icons/house"), "Casa removida");
                return;
            }
            Entity house = _house;
            BuildingSpec spec = em.GetComponentData<BuildingSpec>(house);
            RoomSpec room = spec.Room;
            BedsIn(em, room, _houseBeds);
            string beds = _houseBeds.Count == 0 ? "Sem camas" : _houseBeds.Count == 1 ? "1 cama" : $"{_houseBeds.Count} camas";
            ObjectIdentity(HouseName(em, house, _houseBeds), SheetIcon("icons/house"), beds);

            if (_renamingHouse)
            {
                var row = Cozy.Row(6);
                string typed = $"nome:{house.Index}:{house.Version}";
                var field = new TypeBox(Kept(typed, em.HasComponent<HouseName>(house) ? em.GetComponentData<HouseName>(house).Value.ToString() : ""), 40);
                field.name = "house-name";
                field.style.width = 240;
                field.Changed += text => Keep(typed, text);
                row.Add(field);
                row.Add(Cozy.Btn("Salvar nome", () =>
                {
                    var name = new FixedString64Bytes();
                    name.CopyFromTruncated(field.value.Trim());
                    if (Em.HasComponent<HouseName>(house)) Em.SetComponentData(house, new HouseName { Value = name });
                    else Em.AddComponentData(house, new HouseName { Value = name });
                    _renamingHouse = false;
                    _kept.Remove(typed);
                    RenderWindow();
                }, Cozy.BtnKind.Primary, small: true));
                Add(row);
            }

            Add(Cozy.Txt($"{room.Size.x} × {room.Size.y}" + (spec.Storeys >= 2 ? " · 2 andares" : ""), 13f, Cozy.Creme));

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
                string beauty = !found ? "Cômodo aberto"
                    : info.Stars == 0 ? "Decoração simples"
                    : new string('★', info.Stars) + $" · {info.BeautyPoints:0.#} pontos de decoração";
                string where = floors == 1 ? "" : storey == 0 ? "Térreo · " : "Andar de cima · ";
                Label pretty = Cozy.Txt(where + beauty, 12f, found && info.Stars > 0 ? Cozy.Mel : Cozy.CremeSuave);
                pretty.tooltip = found ? "A decoração melhora o ânimo de quem dorme no cômodo."
                    : "Feche o cômodo com paredes, portas e telhado.";
                Add(pretty);
            }

            // Who lives here: each bed and whose it is (a click opens the bed to give it).
            var people = Cozy.Row(4);
            people.style.flexWrap = Wrap.Wrap;
            foreach (Entity b in _houseBeds)
            {
                Entity bed = b;
                int id = em.HasComponent<BedOwner>(bed) ? em.GetComponentData<BedOwner>(bed).OwnerId : 0;
                Entity who = id > 0 ? ColonyLog.Find(em, id) : Entity.Null;
                string label = id == Travellers.BedForTravellers ? "Viajantes" : who != Entity.Null ? em.GetComponentData<Villager>(who).Name.ToString() : "Cama livre";
                Button btn = Cozy.Button(label, () => OpenBed(bed), who != Entity.Null ? Cozy.Sage : Cozy.CreamDark, 12f);
                btn.tooltip = "Abrir ficha da cama";
                people.Add(btn);
            }
            if (_houseBeds.Count > 0)
            {
                Add(Cozy.Txt("Camas", 12f, Cozy.CremeSuave));
                Add(people);
            }

            var buttons = Cozy.Row(6);
            buttons.style.marginTop = 10;
            buttons.style.flexWrap = Wrap.Wrap;
            bool sure = _demolishAsked == house;
            Button down = Cozy.Btn(sure ? "Confirmar desmontagem" : "Desmontar", () =>
            {
                if (_demolishAsked != house) { _demolishAsked = house; RenderWindow(); return; }
                _demolishAsked = Entity.Null;
                PlanCheck check = ConstructionApi.SubmitDemolish(Em, house, out _);
                if (ToolController.Instance != null)
                    ToolController.Instance.Message = check.Ok ? "Desmontagem marcada. O piso e os móveis ficam."
                        : check.Problem == PlanProblem.Floating ? "Há algo apoiado na casa." : "Falha ao desmontar · " + check;
                if (check.Ok) { _window.style.display = DisplayStyle.None; _windowKind = ""; }
                else RenderWindow();
            }, sure ? Cozy.BtnKind.Danger : Cozy.BtnKind.Ghost, "icons/lixeira", small: true);
            down.tooltip = $"Desmonta paredes e telhado. Recupera 1 unidade a cada {BuildCredit.BlocksPerResource} blocos.";
            buttons.Add(Cozy.Btn("Renomear", () => { _renamingHouse = !_renamingHouse; RenderWindow(); },
                Cozy.BtnKind.Secondary, "icons/pincel", small: true));
            buttons.Add(Cozy.Btn("Salvar planta", () =>
            {
                string name = HouseName(Em, house, _houseBeds);
                Blueprints.Write(Blueprints.FromRooms(name, new[] { room }));
                if (ToolController.Instance != null) ToolController.Instance.Message = $"Planta “{name}” salva. Veja em Construir › Plantas.";
            }, Cozy.BtnKind.Secondary, "icons/disquete", small: true));
            buttons.Add(down);
            Add(buttons);
        }
    }
}
