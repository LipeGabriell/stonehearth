using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>De que a roupa de corpo tem de proteger agora. Na ordem: o de maior número ganha.</summary>
    public enum BodyDanger : byte { None = 0, Blight = 1, Cold = 2, Heat = 3, Fight = 4 }

    /// <summary>
    /// A regra da roupa de corpo, num lugar só: uma por vez (colete, casaco de pele, traje de
    /// salamandra, armadura de escamas ou colete de escamas). Quem põe uma tira a outra, que cai aos
    /// pés e volta ao estoque; a qualidade e o autor dela voltam com ela (<see cref="Pieces"/>, que
    /// segue o que a pessoa de fato veste). Elmo e máscara não contam: vão por cima de qualquer uma.
    /// </summary>
    public static class BodyClothing
    {
        public static readonly Item[] All = { Item.Vest, Item.FurCoat, Item.SalamanderSuit, Item.ScaleArmor, Item.ScaleVest };

        /// <summary>Horas do jogo que um perigo novo tem de durar para valer uma troca. Em ataque e no
        /// quente do vulcão troca na hora; passado o perigo, a roupa dele fica por meio dia.</summary>
        public static double LastsHours(BodyDanger d) => d switch
        {
            BodyDanger.Fight or BodyDanger.Heat => 0.0,
            BodyDanger.None => 12.0,
            _ => 1.0,
        };

        public static bool Is(Item item) => System.Array.IndexOf(All, item) >= 0;

        public static bool Has(in Equipment g, Item item) => item switch
        {
            Item.Vest => g.Vest,
            Item.FurCoat => g.Coat,
            Item.SalamanderSuit => g.Suit,
            Item.ScaleArmor => g.Scales,
            Item.ScaleVest => g.ScaleVest,
            _ => false,
        };

        public static void Set(ref Equipment g, Item item, bool on)
        {
            switch (item)
            {
                case Item.Vest: g.Vest = on; break;
                case Item.FurCoat: g.Coat = on; break;
                case Item.SalamanderSuit: g.Suit = on; break;
                case Item.ScaleArmor: g.Scales = on; break;
                case Item.ScaleVest: g.ScaleVest = on; break;
            }
        }

        /// <summary>A roupa de corpo que a pessoa veste (false: nenhuma).</summary>
        public static bool Worn(in Equipment g, out Item item)
        {
            foreach (Item i in All) if (Has(g, i)) { item = i; return true; }
            item = default;
            return false;
        }

        /// <summary>Quanto uma roupa serve contra um perigo (0: nada). Sem perigo, quem luta fica com a
        /// que defende mais, e aos outros tanto faz.</summary>
        public static float Worth(Item item, BodyDanger d, bool fights) => d switch
        {
            BodyDanger.Fight => Armour(item),
            BodyDanger.Heat => item == Item.SalamanderSuit ? 2f : item == Item.ScaleArmor ? 1f : 0f,
            BodyDanger.Cold => item == Item.FurCoat ? FrostRules.CoatLevels : item == Item.Vest ? FrostRules.VestLevels : 0f,
            BodyDanger.Blight => item == Item.ScaleVest ? 1f : 0f,
            _ => fights ? Armour(item) : 0f,
        };

        /// <summary>A defesa que a roupa dá.</summary>
        public static float Armour(Item item)
        {
            var g = new Equipment();
            Set(ref g, item, true);
            return Combat.Defense(Profession.Worker, g) - Combat.Defense(Profession.Worker, default);
        }

        /// <summary>
        /// Veste a peça: a que estava sai e cai aos pés, para voltar ao estoque. False quando ela não é
        /// roupa de corpo ou já está vestida (então ninguém gasta outra). As peças de qualidade seguem
        /// depois, por quem chama (<see cref="Follow"/>).
        /// </summary>
        public static bool Wear(EntityManager em, Entity v, Item item, ref Equipment gear)
        {
            if (!Is(item) || Has(gear, item)) return false;
            int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
            foreach (Item old in All)
            {
                if (!Has(gear, old)) continue;
                Set(ref gear, old, false);
                StockpileOps.Drop(em, old, 1, feet);
                Villager who = em.GetComponentData<Villager>(v);
                float lost = Armour(old) - Armour(item);
                if (lost > 0f && Professions.Fights(who.Profession))
                    ColonyLog.Post(em, $"{who.Name} trocou de roupa: tirou {ItemCatalog.Name(old).ToLowerInvariant()} e vestiu {ItemCatalog.Name(item).ToLowerInvariant()}. A defesa cai {lost.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}.",
                        MessageKind.Villager, null, v);
            }
            Set(ref gear, item, true);
            return true;
        }

        /// <summary>Os registros de qualidade e autor seguem a roupa: os do que saiu voltam ao lugar dele, e o da peça posta vem.</summary>
        public static void Follow(EntityManager em, Entity v, Item put)
        {
            foreach (Piece p in Pieces.Of(em, v)) Pieces.Unequip(em, v, p.Item);
            if (put != default && CraftQualities.IsGear(put)) Pieces.Equip(em, v, put);
        }
    }

    public partial class VillagerSystem
    {
        /// <summary>O perigo que cada um sente e desde quando: a roupa só troca quando ele muda e dura.</summary>
        readonly System.Collections.Generic.Dictionary<Entity, (BodyDanger Kind, double Since)> _bodyDanger
            = new System.Collections.Generic.Dictionary<Entity, (BodyDanger, double)>();
        /// <summary>Num ataque, só troca de roupa quem está a mais que isto do inimigo mais perto.</summary>
        public const float DressAwayFromEnemies = 40f;

        BodyDanger DangerOf(Entity v, bool fights)
        {
            EntityManager em = EntityManager;
            if (fights && (_raid || _defense.Alert || LocalEnemyFor(v))) return BodyDanger.Fight;
            if (em.HasComponent<HeatFelt>(v) && em.GetComponentData<HeatFelt>(v).Hot) return BodyDanger.Heat;
            if (em.HasComponent<Warmth>(v) && em.GetComponentData<Warmth>(v).Level > 0) return BodyDanger.Cold;
            if (em.HasComponent<Miasma>(v))
            {
                Miasma m = em.GetComponentData<Miasma>(v);
                if (m.Inside || m.Value > 0f) return BodyDanger.Blight;
            }
            return BodyDanger.None;
        }

        /// <summary>
        /// A roupa de corpo que a pessoa vai buscar: a do estoque que mais protege do perigo de agora,
        /// se protege mais que a que ela veste. Sem ganho, ninguém pede peça.
        /// </summary>
        bool BodyClothingFor(Entity v, out Item want)
        {
            want = default;
            EntityManager em = EntityManager;
            if (em.HasComponent<Child>(v) || CoolingDown(v, TaskKind.Equip) || Loadout.Picked(em, v, GearSlot.Body)) return false;
            bool trade = Professions.Fights(em.GetComponentData<Villager>(v).Profession);
            bool fights = trade || Militia.Fights(em, v); // a milícia convocada também se protege
            BodyDanger danger = DangerOf(v, fights);
            if (!_bodyDanger.TryGetValue(v, out var was) || was.Kind != danger) _bodyDanger[v] = was = (danger, _now);
            if (danger == BodyDanger.Heat && Heat.Suited(em, v)) return false; // o Mago de Fogo também
            if (danger == BodyDanger.Cold && em.GetComponentData<Warmth>(v).Felt <= 0) return false; // já não sente frio
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            float best = 0f;
            if (BodyClothing.Worn(gear, out Item on))
            {
                if (_now - was.Since < BodyClothing.LastsHours(danger) * WorldTime.DayLength / 24.0) return false;
                best = BodyClothing.Worth(on, danger, fights);
            }
            bool found = false;
            foreach (Item item in BodyClothing.All)
            {
                if (item == Item.ScaleArmor && !trade) continue; // a de dragão fica para quem luta de ofício
                float worth = BodyClothing.Worth(item, danger, fights);
                if (worth <= best || !Available(v, item, 1)) continue;
                best = worth;
                want = item;
                found = true;
            }
            return found;
        }

        /// <summary>Vai buscar e vestir a roupa que o perigo de agora pede.</summary>
        bool TryDress(Entity v)
        {
            if (!BodyClothingFor(v, out Item want)) return false;
            Begin(v, new VillagerTask { Kind = TaskKind.Equip, Item = want, Count = 1 }, "vestindo " + ItemCatalog.Name(want).ToLowerInvariant());
            return true;
        }

        /// <summary>Num ataque, a armadura ganha: quem ainda está longe do inimigo a veste antes de lutar.</summary>
        bool TryArmour(Entity v) => Carried(v).Count == 0 && BodyClothingFor(v, out _) && FarFromEnemies(v) && TryDress(v);

        /// <summary>Nenhum orc nem bicho inimigo a menos de <see cref="DressAwayFromEnemies"/>.</summary>
        bool FarFromEnemies(Entity v)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            float near = DressAwayFromEnemies * DressAwayFromEnemies;
            using (var q = Lookup.Of<Raider>(em))
            using (var raiders = q.ToComponentDataArray<Raider>(Unity.Collections.Allocator.Temp))
                foreach (Raider r in raiders) if (math.distancesq(r.Position, at) < near) return false;
            foreach (Entity local in _localEnemies)
                if (EnemyPosition(local, out float3 enemy) && math.distancesq(enemy, at) < near) return false;
            return true;
        }
    }
}
