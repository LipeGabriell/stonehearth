using System;
using System.Collections.Generic;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>
    /// Ofícios (lote 1) no save: as peças notáveis com quem as guarda. O guardião vai pela chave que sobrevive ao save: o assentamento pela ordem de
    /// Settlements.Ordered, a carroça pelo Id, o aldeão pelo Id, o posto pelo lugar do marco.
    /// </summary>
    [Serializable]
    public class PiecesSave
    {
        public const int Settlement = 0, Cart = 1, Villager = 2, Outpost = 3, Orcs = 4, Town = 5;

        [Serializable]
        public class PieceDto
        {
            public int holderKind, holderKey; public GameSave.V3 holderSite; public string holderName;
            public int item, quality, makerLevel, makerTrade, makerId, count; public bool signed; public string makerName;
        }

        /// <summary>Uma coisa que alguém traz de um companheiro morto (quality −1: sem registro).</summary>
        [Serializable]
        public class LoadDto
        {
            public int item, n, quality = -1, makerLevel, makerTrade, makerId; public bool signed; public string makerName;
            public LoadDto() { }
            public LoadDto(in ComradeGear g)
            {
                item = (int)g.Item; n = g.Count;
                if (g.Record.Count <= 0) return;
                quality = (int)g.Record.Quality; makerLevel = g.Record.MakerLevel; makerTrade = (int)g.Record.MakerTrade; makerId = g.Record.MakerId;
                signed = g.Record.Signed != 0; makerName = g.Record.MakerName.ToString();
            }

            public ComradeGear Gear()
            {
                var g = new ComradeGear { Item = (Item)item, Count = n };
                if (quality < 0) return g;
                g.Record = new Piece
                {
                    Item = g.Item, Quality = (CraftQuality)quality, MakerLevel = (byte)makerLevel, MakerTrade = (Profession)makerTrade, MakerId = makerId,
                    Count = 1, Signed = (byte)(signed ? 1 : 0),
                };
                g.Record.MakerName.CopyFromTruncated(makerName ?? "");
                return g;
            }
        }

        public List<PieceDto> pieces = new List<PieceDto>();

        public static PiecesSave Capture(EntityManager em)
        {
            var save = new PiecesSave();
            List<Entity> settlements = Settlements.Ordered(em);
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Piece>()))
            using (var holders = q.ToEntityArray(Allocator.Temp))
                foreach (Entity h in holders)
                {
                    int kind, key = 0;
                    var site = default(GameSave.V3);
                    string townName = null;
                    if (em.HasComponent<Cart>(h)) { kind = Cart; key = em.GetComponentData<Cart>(h).Id; }
                    else if (em.HasComponent<Hearth.Village.Villager>(h)) { kind = Villager; key = em.GetComponentData<Hearth.Village.Villager>(h).Id; }
                    else if (em.HasComponent<OrcLootPieces>(h)) kind = Orcs;
                    else if (em.HasComponent<Hearth.Village.Town>(h)) { kind = Town; townName = em.GetComponentData<Hearth.Village.Town>(h).Name.ToString(); }
                    else if (em.HasComponent<Hearth.Village.Outpost>(h)) { kind = Outpost; site = new GameSave.V3(em.GetComponentData<Hearth.Village.Outpost>(h).Site); }
                    else { kind = Settlement; key = settlements.IndexOf(h); if (key < 0) continue; }
                    foreach (Piece p in em.GetBuffer<Piece>(h, true))
                        save.pieces.Add(new PieceDto
                        {
                            holderKind = kind, holderKey = key, holderSite = site, holderName = townName, item = (int)p.Item, quality = (int)p.Quality,
                            makerLevel = p.MakerLevel, makerTrade = (int)p.MakerTrade, makerId = p.MakerId, count = p.Count,
                            signed = p.Signed != 0, makerName = p.MakerName.ToString(),
                        });
                }
            return save;
        }

        /// <summary>Depois dos assentamentos, carroças, postos, aldeões e pedidos.</summary>
        public static void Restore(EntityManager em, PiecesSave save)
        {
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Piece>()))
            using (var holders = q.ToEntityArray(Allocator.Temp))
                foreach (Entity h in holders) em.GetBuffer<Piece>(h).Clear();
            if (save == null) return;
            List<Entity> settlements = Settlements.Ordered(em);
            var carts = new Dictionary<int, Entity>();
            var people = new Dictionary<int, Entity>();
            var posts = new Dictionary<Unity.Mathematics.int3, Entity>();
            var towns = new Dictionary<string, Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Hearth.Village.Town>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) towns[em.GetComponentData<Hearth.Village.Town>(e).Name.ToString()] = e;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Cart>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) carts[em.GetComponentData<Cart>(e).Id] = e;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Hearth.Village.Villager>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) people[em.GetComponentData<Hearth.Village.Villager>(e).Id] = e;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Hearth.Village.Outpost>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) posts[em.GetComponentData<Hearth.Village.Outpost>(e).Site] = e;
            foreach (PieceDto d in save.pieces)
            {
                if (d.count <= 0 || !ItemCatalog.IsDefined((Item)d.item)) continue;
                Entity holder = d.holderKind switch
                {
                    Cart => carts.TryGetValue(d.holderKey, out Entity c) ? c : Entity.Null,
                    Villager => people.TryGetValue(d.holderKey, out Entity v) ? v : Entity.Null,
                    Outpost => posts.TryGetValue(d.holderSite.I, out Entity o) ? o : Entity.Null,
                    Orcs => Pieces.Orcs(em),
                    Town => d.holderName != null && towns.TryGetValue(d.holderName, out Entity t) ? t : Entity.Null,
                    _ => d.holderKey >= 0 && d.holderKey < settlements.Count ? settlements[d.holderKey] : Entity.Null,
                };
                if (holder == Entity.Null) continue;
                var p = new Piece
                {
                    Item = (Item)d.item, Quality = (CraftQuality)d.quality, MakerLevel = (byte)d.makerLevel, MakerTrade = (Profession)d.makerTrade,
                    MakerId = d.makerId, Count = d.count, Signed = (byte)(d.signed ? 1 : 0),
                };
                p.MakerName.CopyFromTruncated(d.makerName ?? "");
                Pieces.Add(em, holder, p);
            }
        }
    }
}
