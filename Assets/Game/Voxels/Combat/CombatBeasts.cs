using System;
using Hearth.Sheets;
using Hearth.Village;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// O bicho do mundo (<see cref="WildAnimal"/>) na ficha dele: os números da conta, a mordida e os passos.
    /// Quem anda continua sendo o job da fauna; quem diz quanto dói, a que distância e de quanto em quanto
    /// tempo é a ficha. Os tempos são os da ficha (segundos na tela).
    /// </summary>
    public struct BeastCard
    {
        public CombatNumbers Numbers;
        /// <summary>A mordida: alcance, quantos segundos de golpe vale, de quanto em quanto tempo e quanto recua depois.</summary>
        public float Reach, Weight, Every, Back;
        /// <summary>Fere pelo tempo enquanto está ao alcance (a patada do urso), sem marcar cada mordida.</summary>
        public bool Continuous;
        /// <summary>Ataca quem chega a tanto dele.</summary>
        public float Notice;
        /// <summary>Blocos por segundo: passeando, e atrás de alguém.</summary>
        public float Calm, Pace;
        /// <summary>A arrancada e o fôlego dela; o tamanho do corpo; a que distância enfrenta fera e orc.</summary>
        public float Run, Breath, Radius, Front, FoesNear;
        public byte Side;
        public BodyShape Shape;
        public PreyBlob Prey;
        public HuntBlob Hunt;

        public Blow Blow(float dt) => new Blow { Weight = Continuous ? Weight * dt : Weight };
    }

    /// <summary>As fichas dos bichos, por espécie e variante. A tabela é refeita quando as fichas são recarregadas.</summary>
    public static class Beasts
    {
        const int Kinds = 6, Variants = 4;
        static NativeArray<BeastCard> s_table;
        static int s_version = -1;
        static bool s_hooked;

        public static int IndexOf(WildAnimalKind kind, byte variant) => (int)kind * Variants + variant;

        /// <summary>A ficha de cada bicho ("" onde a variante não existe: vale a comum).</summary>
        public static string SheetOf(WildAnimalKind kind, byte variant) => kind switch
        {
            WildAnimalKind.Wolf => variant == FaunaVariant.Snow ? "lobo-das-neves" : "lobo",
            WildAnimalKind.Bear => variant == FaunaVariant.Giant ? "urso-gigante" : "urso",
            WildAnimalKind.MossBoar => "javali-de-musgo",
            WildAnimalKind.Deer => variant == FaunaVariant.Goat ? "cabra-montes" : "cervo",
            WildAnimalKind.WhiteDeer => "cervo-branco",
            _ => variant == FaunaVariant.Snow ? "lebre-das-neves" : "coelho",
        };

        /// <summary>A tabela em uso, para os jobs (só leitura; não a guarde de um quadro para o outro).</summary>
        public static NativeArray<BeastCard> Table
        {
            get
            {
                if (!CombatSheets.Ready) throw new InvalidOperationException("As fichas de combate não carregaram:\n" + SheetLibrary.LastReport?.Text(5));
                if (s_version == CombatSheets.Version && s_table.IsCreated) return s_table;
                if (!s_table.IsCreated) s_table = new NativeArray<BeastCard>(Kinds * Variants, Allocator.Persistent);
                for (int k = 0; k < Kinds; k++)
                for (byte v = 0; v < Variants; v++) s_table[IndexOf((WildAnimalKind)k, v)] = Read(SheetOf((WildAnimalKind)k, v));
                s_version = CombatSheets.Version;
                if (!s_hooked)
                {
                    s_hooked = true;
                    AppDomain.CurrentDomain.DomainUnload += (_, _) => { if (s_table.IsCreated) s_table.Dispose(); };
                }
                return s_table;
            }
        }

        public static BeastCard Of(WildAnimalKind kind, byte variant = FaunaVariant.Normal) => Table[IndexOf(kind, variant)];
        public static BeastCard Of(in WildAnimal a) => Of(a.Kind, a.Variant);
        public static float Health(WildAnimalKind kind, byte variant = FaunaVariant.Normal) => Of(kind, variant).Numbers.Points;

        static BeastCard Read(string id)
        {
            ushort sheet = CombatSheets.IndexOf(CombatSheets.Fighter, id);
            if (sheet == SheetIds.None) throw new InvalidOperationException($"Falta a ficha do bicho \"{id}\" em Fichas/combate/lutadores.");
            ref CombatBlob db = ref CombatSheets.Blob.Value;
            FighterBlob f = db.Fighters[sheet];
            var c = new BeastCard { Numbers = CombatNumbers.Of(f, f.Health, f.Attack, f.Defense), Notice = f.TerritoryRadius, Calm = f.Calm, Pace = f.Pace, Run = f.Run, Breath = f.Breath, Radius = f.Radius, Front = f.Front, Shape = f.Shape, FoesNear = f.FoesNear, Side = f.Side, Prey = f.Prey, Hunt = f.Hunt };
            for (int i = 0; i < f.Strikes.Count; i++)
            {
                StrikeBlob s = db.Strikes[db.StrikeLists[f.Strikes.Start + i]];
                if (s.Shape != ShapeKind.Melee) continue;
                c.Reach = s.Length;
                c.Every = s.Cooldown;
                c.Back = s.Back;
                c.Continuous = s.Continuous;
                for (int k = 0; k < s.Effects.Count; k++)
                    if (db.Effects[s.Effects.Start + k].Kind == EffectKind.Damage) c.Weight = db.Effects[s.Effects.Start + k].Weight;
                break;
            }
            return c;
        }

        /// <summary>Um bicho da vila (lobo de guarda, boi, mascote) nos números da conta.</summary>
        public static CombatNumbers Tame(float attack, float defense, float points)
        {
            CombatNumbers n = CombatNumbers.Plain(points, attack, defense);
            n.Traits = CombatTraits.Animal;
            return n;
        }
    }
}
