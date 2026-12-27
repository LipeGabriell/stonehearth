using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>As magias do Druida e do Mago de Fogo (EXTRA-13). Salvas pelo número: as novas entram no fim.</summary>
    public enum Spell : byte
    {
        None = 0,
        Grow = 1, Calm = 2, WolfForm = 3, DeerForm = 4, OwlForm = 5, HealLand = 6, BearForm = 7,
        Fireball = 8, FireWall = 9, CoolLava = 10, CallLava = 11, CalmDragon = 12,
        FireLance = 13, EmberStep = 14, Roots = 15, OakSkin = 16, Thorns = 17, Flock = 18,
        AshAegis = 19, ForgeHeart = 20, SpiritPack = 21, Tempest = 22, Phoenix = 23,
    }

    /// <summary>Como uma magia sai: por ordem do jogador, sozinha, ou de jeito nenhum.</summary>
    public enum SpellMode : byte { Command, Auto, Off }

    /// <summary>Uma linha da tabela da EXTRA-13.</summary>
    public readonly struct SpellDef
    {
        public readonly Spell Spell;
        public readonly Profession Trade;
        /// <summary>O nível do ofício (TradeLevels) que a libera.</summary>
        public readonly int Level;
        public readonly string Name;
        /// <summary>Vigor ou Brasa.</summary>
        public readonly float Cost;
        /// <summary>O preparo, em segundos na tela em 1x.</summary>
        public readonly float Prep;
        /// <summary>Alcance em blocos (0: em si mesmo, ou no lugar).</summary>
        public readonly float Reach;
        /// <summary>A recarga em segundos do relógio do jogo (0: nenhuma); com <see cref="Screen"/>, em segundos na tela em 1x.</summary>
        public readonly double Recharge;
        public readonly bool Screen;
        /// <summary>Como começa quando o aldeão a aprende.</summary>
        public readonly SpellMode Start;
        /// <summary>Põe fogo no que toca: no automático, não sai perto da madeira da vila.</summary>
        public readonly bool Fire;
        /// <summary>Além do nível, pede algo que o aldeão viveu.</summary>
        public readonly bool Special;

        public SpellDef(Spell spell, Profession trade, int level, string name, float cost, float prep, float reach, double recharge = 0,
            SpellMode start = SpellMode.Command, bool fire = false, bool special = false, bool screen = false)
        {
            Spell = spell; Trade = trade; Level = level; Name = name; Cost = cost; Prep = prep; Reach = reach;
            Recharge = recharge; Start = start; Fire = fire; Special = special; Screen = screen;
        }
    }

    /// <summary>O que cada aldeão decidiu sobre as magias dele: o modo de cada uma e a reserva de energia.</summary>
    public struct Spellbook : IComponentData
    {
        /// <summary>Um bit por magia (o número dela): sai sozinha; não sai nem por ordem. Nenhum dos dois: sob comando.</summary>
        public uint Auto, Off;
        /// <summary>Sozinho, ele nunca gasta abaixo disto.</summary>
        public float Reserve;
        /// <summary>O que falta para o próximo ponto de experiência das formas (menos de 1).</summary>
        public float Practice;
        /// <summary>O Mago já viu o dragão no ninho (libera Acalmar o dragão, com o nível).</summary>
        public bool SawNest;

        public static Spellbook New
        {
            get
            {
                var b = new Spellbook { Reserve = Spells.StartReserve };
                foreach (SpellDef d in Spells.All) b.Set(d.Spell, d.Start);
                return b;
            }
        }

        public SpellMode Mode(Spell s) => (Off & Bit(s)) != 0 ? SpellMode.Off : (Auto & Bit(s)) != 0 ? SpellMode.Auto : SpellMode.Command;

        public void Set(Spell s, SpellMode mode)
        {
            Auto = mode == SpellMode.Auto ? Auto | Bit(s) : Auto & ~Bit(s);
            Off = mode == SpellMode.Off ? Off | Bit(s) : Off & ~Bit(s);
        }

        static uint Bit(Spell s) => 1u << (int)s;
    }

    /// <summary>Uma magia que ainda não pode sair de novo.</summary>
    [InternalBufferCapacity(2)]
    public struct SpellRecharge : IBufferElementData
    {
        public Spell Spell;
        /// <summary>No relógio do jogo.</summary>
        public double Until;
    }

    /// <summary>O preparo em curso. Interrompido, a magia e metade do custo se perdem.</summary>
    public struct SpellCasting : IComponentData
    {
        public Spell Spell;
        public int3 Cell;
        public Entity Target;
        /// <summary>O preparo inteiro e quanto já passou, em segundos na tela em 1x.</summary>
        public float Prep, Elapsed;
    }

    /// <summary>
    /// As regras comuns das magias (EXTRA-13, seção 1): o nível que as libera, a experiência por uso, os
    /// três modos, a reserva, a recarga e o fogo perto da vila. O que cada uma faz está em Druids e FireMages.
    /// </summary>
    public static class Spells
    {
        public const float StartReserve = 30f, ReserveStep = 10f, MostReserve = 90f;
        /// <summary>Uma ordem com menos que isto de recarga (relógio do jogo) é aceita: ele espera pronto e lança.</summary>
        public const double ShortWait = 3.0;
        /// <summary>A magia que não pegou em nada ensina um quarto do custo; interrompida, custa metade.</summary>
        public const float MissedShare = 0.25f, LostShare = 0.5f;
        /// <summary>Experiência por hora de luta ou de viagem em forma de bicho.</summary>
        public const float FormPracticePerHour = 5f;
        /// <summary>No automático, o fogo não chega a tantos blocos da madeira da vila.</summary>
        public const int FireMargin = 2;
        /// <summary>O muro de chamas sai sozinho com tantos inimigos vindo.</summary>
        public const int WallEnemies = 3;
        /// <summary>A bola de fogo toca a tanto do alvo (blocos).</summary>
        public const float BallRadius = 1.5f;

        /// <summary>As que já existem no jogo, na ordem da ficha.</summary>
        public static readonly SpellDef[] All =
        {
            new SpellDef(Spell.Grow, Profession.Druid, TradeLevels.Apprentice, "Fazer crescer", ForestRules.GrowCost, 3f, ForestRules.PowerReach, start: SpellMode.Auto),
            new SpellDef(Spell.Calm, Profession.Druid, TradeLevels.Apprentice, "Acalmar fera", ForestRules.CalmCost, 2f, ForestRules.PowerReach),
            new SpellDef(Spell.WolfForm, Profession.Druid, TradeLevels.Apprentice, "Forma de lobo", ForestRules.WolfCost, 1f, 0f),
            new SpellDef(Spell.DeerForm, Profession.Druid, TradeLevels.Practitioner, "Forma de cervo", ForestRules.DeerCost, 1f, 0f),
            new SpellDef(Spell.Roots, Profession.Druid, TradeLevels.Practitioner, "Raízes aprisionadoras", DruidSpells.RootsCost, DruidSpells.RootsPrep, DruidSpells.RootsReach, DruidSpells.RootsRecharge, SpellMode.Auto, screen: true),
            new SpellDef(Spell.OwlForm, Profession.Druid, TradeLevels.Experienced, "Forma de coruja", ForestRules.OwlCost, 1f, 0f),
            new SpellDef(Spell.Flock, Profession.Druid, TradeLevels.Experienced, "Revoada", DruidSpells.FlockCost, DruidSpells.FlockPrep, DruidSpells.FlockReach, DruidSpells.FlockRecharge, screen: true),
            new SpellDef(Spell.Thorns, Profession.Druid, TradeLevels.Experienced, "Espinheiros", DruidSpells.ThornCost, DruidSpells.ThornPrep, DruidSpells.ThornReach, DruidSpells.ThornRecharge, screen: true),
            new SpellDef(Spell.OakSkin, Profession.Druid, TradeLevels.Specialist, "Pele de carvalho", DruidSpells.OakCost, DruidSpells.OakPrep, DruidSpells.OakReach, DruidSpells.OakRecharge, SpellMode.Auto, screen: true),
            new SpellDef(Spell.HealLand, Profession.Druid, TradeLevels.Specialist, "Curar a terra", ForestRules.HealLandCost, 5f, ForestRules.PowerReach),
            new SpellDef(Spell.BearForm, Profession.Druid, TradeLevels.Specialist, "Forma de urso", ForestRules.BearCost, 1f, 0f),
            new SpellDef(Spell.SpiritPack, Profession.Druid, TradeLevels.Master, "Chamado da alcateia", WildSpells.PackCost, WildSpells.PackPrep, WildSpells.PackReach, WorldTime.DayLength),
            new SpellDef(Spell.Tempest, Profession.Druid, TradeLevels.Master, "Tempestade", WildSpells.StormCost, WildSpells.StormPrep, WildSpells.StormReach, 2.0 * WorldTime.DayLength),
            new SpellDef(Spell.Fireball, Profession.FireMage, TradeLevels.Apprentice, "Bola de fogo", MageRules.BallCost, MageRules.BallPrep, MageRules.BallReach, MageRules.BallSeconds, SpellMode.Auto, fire: true),
            new SpellDef(Spell.FireLance, Profession.FireMage, TradeLevels.Practitioner, "Lança de fogo", FireSpells.LanceCost, FireSpells.LancePrep, FireSpells.LanceReach, FireSpells.LanceRecharge, SpellMode.Auto, fire: true, screen: true),
            new SpellDef(Spell.EmberStep, Profession.FireMage, TradeLevels.Practitioner, "Passo de brasa", FireSpells.StepCost, FireSpells.StepPrep, FireSpells.StepReach, FireSpells.StepRecharge, SpellMode.Auto, screen: true),
            new SpellDef(Spell.FireWall, Profession.FireMage, TradeLevels.Experienced, "Muro de chamas", MageRules.WallCost, 2.5f, MageRules.WallReach, MageRules.WallSeconds, fire: true),
            new SpellDef(Spell.AshAegis, Profession.FireMage, TradeLevels.Experienced, "Égide de cinzas", FireSpells.AegisCost, FireSpells.AegisPrep, FireSpells.AegisReach, FireSpells.AegisRecharge, SpellMode.Auto, screen: true),
            new SpellDef(Spell.ForgeHeart, Profession.FireMage, TradeLevels.Specialist, "Coração da forja", FireSpells.HeartCost, FireSpells.HeartPrep, FireSpells.HeartReach, WorldTime.DayLength),
            new SpellDef(Spell.CoolLava, Profession.FireMage, TradeLevels.Specialist, "Esfriar a lava", MageRules.CoolCost, 4f, MageRules.CoolReach),
            new SpellDef(Spell.Phoenix, Profession.FireMage, TradeLevels.Master, "Voo da Fênix", FireSpells.PhoenixCost, FireSpells.PhoenixPrep, FireSpells.PhoenixReach, FireSpells.PhoenixDays * WorldTime.DayLength, fire: true),
            new SpellDef(Spell.CallLava, Profession.FireMage, TradeLevels.Master, "Chamar a lava", MageRules.CallCost, 5f, MageRules.CallReach, fire: true),
            new SpellDef(Spell.CalmDragon, Profession.FireMage, TradeLevels.Master, "Acalmar o dragão", MageRules.CalmCost, 8f, VolcanoRules.NestRadius, MageRules.CalmEveryDays * WorldTime.DayLength, special: true),
        };

        /// <summary>O maior número de magia em uso.</summary>
        public const Spell Last = Spell.Phoenix;

        static readonly SpellDef[] s_byNumber = ByNumber();

        static SpellDef[] ByNumber()
        {
            var all = new SpellDef[32];
            foreach (SpellDef d in All) all[(int)d.Spell] = d;
            return all;
        }

        public static ref readonly SpellDef Def(Spell s) => ref s_byNumber[(int)s];

        public static Spell Of(DruidPower p) => p switch
        {
            DruidPower.Grow => Spell.Grow,
            DruidPower.Calm => Spell.Calm,
            DruidPower.HealLand => Spell.HealLand,
            DruidPower.Wolf => Spell.WolfForm,
            DruidPower.Bear => Spell.BearForm,
            DruidPower.Deer => Spell.DeerForm,
            DruidPower.Owl => Spell.OwlForm,
            DruidPower.Roots => Spell.Roots,
            DruidPower.OakSkin => Spell.OakSkin,
            DruidPower.Thorns => Spell.Thorns,
            DruidPower.Flock => Spell.Flock,
            DruidPower.Pack => Spell.SpiritPack,
            DruidPower.Storm => Spell.Tempest,
            _ => Spell.None,
        };

        public static Spell Of(MagePower p) => p switch
        {
            MagePower.Ball => Spell.Fireball,
            MagePower.Wall => Spell.FireWall,
            MagePower.Cool => Spell.CoolLava,
            MagePower.Call => Spell.CallLava,
            MagePower.Lance => Spell.FireLance,
            MagePower.Step => Spell.EmberStep,
            MagePower.Aegis => Spell.AshAegis,
            MagePower.Heart => Spell.ForgeHeart,
            MagePower.Phoenix => Spell.Phoenix,
            _ => Spell.CalmDragon,
        };

        public static DruidPower DruidPowerOf(Spell s) => s switch
        {
            Spell.Grow => DruidPower.Grow,
            Spell.Calm => DruidPower.Calm,
            Spell.HealLand => DruidPower.HealLand,
            Spell.WolfForm => DruidPower.Wolf,
            Spell.BearForm => DruidPower.Bear,
            Spell.DeerForm => DruidPower.Deer,
            Spell.OwlForm => DruidPower.Owl,
            Spell.Roots => DruidPower.Roots,
            Spell.OakSkin => DruidPower.OakSkin,
            Spell.Thorns => DruidPower.Thorns,
            Spell.Flock => DruidPower.Flock,
            Spell.SpiritPack => DruidPower.Pack,
            Spell.Tempest => DruidPower.Storm,
            _ => DruidPower.Human,
        };

        public static MagePower MagePowerOf(Spell s) => s switch
        {
            Spell.Fireball => MagePower.Ball,
            Spell.FireWall => MagePower.Wall,
            Spell.CoolLava => MagePower.Cool,
            Spell.CallLava => MagePower.Call,
            Spell.FireLance => MagePower.Lance,
            Spell.EmberStep => MagePower.Step,
            Spell.AshAegis => MagePower.Aegis,
            Spell.ForgeHeart => MagePower.Heart,
            Spell.Phoenix => MagePower.Phoenix,
            _ => MagePower.Calm,
        };

        // ------------------------------------------------------------------ o livro de cada um

        public static bool Casts(EntityManager em, Entity v) => em.HasComponent<Druid>(v) || em.HasComponent<FireMage>(v);

        public static Spellbook Book(EntityManager em, Entity v) => em.HasComponent<Spellbook>(v) ? em.GetComponentData<Spellbook>(v) : Spellbook.New;

        public static void SetBook(EntityManager em, Entity v, in Spellbook b)
        {
            if (em.HasComponent<Spellbook>(v)) em.SetComponentData(v, b);
            else em.AddComponentData(v, b);
        }

        public static SpellMode Mode(EntityManager em, Entity v, Spell s) => Book(em, v).Mode(s);

        public static void SetMode(EntityManager em, Entity v, Spell s, SpellMode mode)
        {
            Spellbook b = Book(em, v);
            b.Set(s, mode);
            SetBook(em, v, b);
        }

        public static void SetReserve(EntityManager em, Entity v, float reserve)
        {
            Spellbook b = Book(em, v);
            b.Reserve = math.clamp(reserve, 0f, MostReserve);
            SetBook(em, v, b);
        }

        // ------------------------------------------------------------------ o que ele sabe

        /// <summary>O nível dele libera a magia? (A especial pede ainda o que ele viveu: <see cref="Lived"/>.)</summary>
        public static bool Reached(EntityManager em, Entity v, Spell s) =>
            Professions.Level(em.GetComponentData<Villager>(v).Experience) >= Def(s).Level;

        public static bool Lived(EntityManager em, Entity v, Spell s) => !Def(s).Special || Book(em, v).SawNest;

        /// <summary>A chave das que ainda não passaram na validação: um bit por magia. Fechada, ela não aparece na ficha,
        /// não sai sozinha e não aceita ordem. Abrir é tirar daqui.</summary>
        public static uint Held = Bit(Spell.FireLance) | Bit(Spell.EmberStep) | Bit(Spell.Roots) | Bit(Spell.Flock) | Bit(Spell.OakSkin) | Bit(Spell.Thorns)
            | Bit(Spell.AshAegis) | Bit(Spell.ForgeHeart) | Bit(Spell.SpiritPack) | Bit(Spell.Tempest) | Bit(Spell.Phoenix);

        static uint Bit(Spell s) => 1u << (int)s;
        public static bool IsHeld(Spell s) => (Held & Bit(s)) != 0;

        public static bool Knows(EntityManager em, Entity v, Spell s) => !IsHeld(s) && Reached(em, v, s) && Lived(em, v, s);

        // ------------------------------------------------------------------ energia e recarga

        public static float Energy(EntityManager em, Entity v) =>
            em.HasComponent<FireMage>(v) ? em.GetComponentData<FireMage>(v).Brasa : em.HasComponent<Druid>(v) ? em.GetComponentData<Druid>(v).Vigor : 0f;

        public static void Spend(EntityManager em, Entity v, float amount)
        {
            if (em.HasComponent<FireMage>(v))
            {
                FireMage m = em.GetComponentData<FireMage>(v);
                m.Brasa = math.max(0f, m.Brasa - amount);
                em.SetComponentData(v, m);
            }
            else if (em.HasComponent<Druid>(v))
            {
                Druid d = em.GetComponentData<Druid>(v);
                d.Vigor = math.max(0f, d.Vigor - amount);
                em.SetComponentData(v, d);
            }
        }

        /// <summary>Quanto falta da recarga, em segundos do relógio do jogo (0: pronta).</summary>
        public static double Left(EntityManager em, Entity v, Spell s, double now)
        {
            if (!em.HasBuffer<SpellRecharge>(v)) return 0;
            foreach (SpellRecharge r in em.GetBuffer<SpellRecharge>(v, true)) if (r.Spell == s) return math.max(0.0, r.Until - now);
            return 0;
        }

        public static void Recharge(EntityManager em, Entity v, Spell s, double now)
        {
            double wait = Def(s).Recharge * (Def(s).Screen ? Hearth.Fighting.CombatClock.Rate(em) : 1f);
            if (wait > 0) SetRecharge(em, v, s, now + wait);
        }

        public static void SetRecharge(EntityManager em, Entity v, Spell s, double until)
        {
            DynamicBuffer<SpellRecharge> all = em.HasBuffer<SpellRecharge>(v) ? em.GetBuffer<SpellRecharge>(v) : em.AddBuffer<SpellRecharge>(v);
            for (int i = 0; i < all.Length; i++)
                if (all[i].Spell == s) { all[i] = new SpellRecharge { Spell = s, Until = until }; return; }
            all.Add(new SpellRecharge { Spell = s, Until = until });
        }

        /// <summary>Por que a magia não sai agora, no que vale para todas (null: pode).</summary>
        public static string Cannot(EntityManager em, Entity v, Spell s, double now)
        {
            ref readonly SpellDef d = ref Def(s);
            if (IsHeld(s)) return "ainda não dá para usar";
            if (Mode(em, v, s) == SpellMode.Off) return "está desativada na ficha";
            if (!Reached(em, v, s)) return $"pede {TradeLevels.Name(d.Level)}";
            if (!Lived(em, v, s)) return "ainda não viu o dragão no ninho";
            float energy = Energy(em, v);
            if (energy < d.Cost) return d.Trade == Profession.FireMage ? $"pede {d.Cost:0} de Brasa" : $"Vigor {energy:0} (pede {d.Cost:0})";
            return Left(em, v, s, now) > ShortWait ? "ainda recarrega" : null;
        }

        /// <summary>Sozinho, ele pode usar esta agora: no automático, sabida, pronta, e a reserva fica inteira.</summary>
        /// <param name="urgent">Um aliado a menos de 30% de vida: a reserva deixa de valer.</param>
        public static bool AutoReady(EntityManager em, Entity v, Spell s, double now, bool urgent = false)
        {
            Spellbook b = Book(em, v);
            return b.Mode(s) == SpellMode.Auto && Energy(em, v) - Def(s).Cost >= (urgent ? 0f : b.Reserve) && Left(em, v, s, now) <= 0 && Cannot(em, v, s, now) == null;
        }

        // ------------------------------------------------------------------ usar

        /// <summary>A magia saiu e pegou: gasta, recarrega e ensina o que custou.</summary>
        public static void Done(EntityManager em, Entity v, Spell s, double now)
        {
            Spend(em, v, Def(s).Cost);
            Recharge(em, v, s, now);
            Learn(em, v, (int)math.round(Def(s).Cost));
        }

        /// <summary>Saiu e não pegou em nada (o alvo foi embora, o golpe errou): gasta igual e ensina um quarto.</summary>
        public static void Missed(EntityManager em, Entity v, Spell s, double now)
        {
            Spend(em, v, Def(s).Cost);
            Recharge(em, v, s, now);
            Learn(em, v, (int)math.round(Def(s).Cost * MissedShare));
        }

        /// <summary>Interrompida no preparo: metade do custo se perde.</summary>
        public static void Lost(EntityManager em, Entity v)
        {
            if (!em.HasComponent<SpellCasting>(v)) return;
            Spell s = em.GetComponentData<SpellCasting>(v).Spell;
            em.RemoveComponent<SpellCasting>(v);
            SpellTraces.Break(em, v);
            Spend(em, v, Def(s).Cost * LostShare);
            ColonyLog.Post(em, $"A magia de {em.GetComponentData<Villager>(v).Name} se perdeu no meio ({Def(s).Name}).", MessageKind.Work, null, v);
        }

        /// <summary>Experiência no ofício, com o que já vale para todo trabalho (mestre visitante, Curiosidade).</summary>
        public static void Learn(EntityManager em, Entity v, int amount)
        {
            if (amount <= 0) return;
            Villager who = em.GetComponentData<Villager>(v);
            int before = Professions.Level(who.Experience);
            amount *= Spending.ExperienceFor(em, who.Profession);
            if (math.hash(new int2(who.Id, who.Experience)) % 100u < (uint)(who.Stats.BonusExperienceChance * 100f)) amount++;
            who.Experience += amount;
            em.SetComponentData(v, who);
            VillagerSystem.LevelReached(em, v, before);
        }

        /// <summary>A forma de bicho ensina por hora de luta ou de viagem.</summary>
        public static void Practise(EntityManager em, Entity v, float hours)
        {
            Spellbook b = Book(em, v);
            b.Practice += FormPracticePerHour * hours;
            int whole = (int)b.Practice;
            b.Practice -= whole;
            SetBook(em, v, b);
            Learn(em, v, whole);
        }

        /// <summary>As magias que um nível novo liberou, com vírgula entre elas (null: nenhuma).</summary>
        public static string Learned(Profession trade, int before, int after, bool sawNest)
        {
            string names = null;
            foreach (SpellDef d in All)
                if (d.Trade == trade && d.Level > before && d.Level <= after && (!d.Special || sawNest))
                    names = names == null ? d.Name : names + ", " + d.Name;
            return names;
        }

        // ------------------------------------------------------------------ o fogo e a madeira da vila

        /// <summary>Bloco de madeira que a vila pôs (tronco e folha em pé são do mundo).</summary>
        public static bool VillageWood(ushort block) =>
            Lava.Burns(block) && block != BlockIds.Log && block != BlockIds.OakLeaves && block != BlockIds.PineLeaves;

        static readonly List<int3> s_line = new List<int3>(), s_area = new List<int3>();

        /// <summary>As células que o fogo da magia toca, lançada dali naquele alvo.</summary>
        public static void FireArea(EntityManager em, Spell s, float3 from, int3 target, List<int3> into)
        {
            into.Clear();
            switch (s)
            {
                case Spell.Fireball:
                    for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    for (int x = -1; x <= 1; x++)
                        if (x * x + y * y + z * z <= BallRadius * BallRadius) into.Add(target + new int3(x, y, z));
                    return;
                case Spell.FireWall:
                    FireMages.WallCells(from, target, s_line);
                    foreach (int3 c in s_line) for (int y = -1; y <= 2; y++) into.Add(c + new int3(0, y, 0));
                    return;
                case Spell.FireLance:
                    FireSpells.LanceCells(em, from, target, into);
                    return;
                case Spell.Phoenix:
                    FireSpells.FlightCells(from, target, into);
                    return;
                case Spell.CallLava:
                    if (!Lava.TryState(em, out LavaState lava)) return;
                    for (int i = 0; i < lava.Vents.Length; i++)
                        if (FireMages.Wakes(lava.Vents[i], target)) into.Add(lava.Vents[i].Voxel);
                    return;
            }
        }

        /// <summary>No automático: a área, com a folga, toca bloco ou peça de madeira da vila?</summary>
        public static bool NearVillageWood(EntityManager em, Spell s, float3 from, int3 target)
        {
            FireArea(em, s, from, target, s_area);
            if (s_area.Count == 0) return false;
            int3 lo = s_area[0], hi = s_area[0];
            foreach (int3 c in s_area) { lo = math.min(lo, c); hi = math.max(hi, c); }
            lo -= FireMargin;
            hi += FireMargin;
            VoxelReader w = VoxelReader.Create(em);
            for (int y = lo.y; y <= hi.y; y++)
            for (int z = lo.z; z <= hi.z; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var cell = new int3(x, y, z);
                if (VillageWood(w.Block(cell)) && Touches(cell)) return true;
            }
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<MechanicalPart>());
            using var parts = q.ToComponentDataArray<MechanicalPart>(Allocator.Temp);
            var cells = new NativeList<int3>(32, Allocator.Temp);
            bool near = false;
            for (int k = 0; k < parts.Length && !near; k++)
            {
                MechanicalPart p = parts[k];
                if (math.any(p.Anchor < lo - Fire.PartReach) || math.any(p.Anchor > hi + Fire.PartReach) || !Fire.Wooden(p)) continue;
                cells.Clear();
                PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
                for (int i = 0; i < cells.Length && !near; i++) near = Touches(cells[i]);
            }
            cells.Dispose();
            return near;
        }

        static bool Touches(int3 cell)
        {
            foreach (int3 c in s_area) if (math.cmax(math.abs(c - cell)) <= FireMargin) return true;
            return false;
        }

        /// <summary>O que vai pegar fogo se a magia sair por ordem (o alvo mostra em vermelho).</summary>
        public static void WillBurn(EntityManager em, Spell s, float3 from, int3 target, List<int3> into)
        {
            into.Clear();
            if (!Def(s).Fire) return;
            VoxelReader w = VoxelReader.Create(em);
            if (s == Spell.Fireball)
            {
                if (FireMages.WoodAt(ref w, target, out int3 hit)) into.Add(hit);
                return;
            }
            if (s == Spell.FireLance)
            {
                FireSpells.LanceLength(ref w, from, target, out _, out int3 end, out bool wood);
                if (wood) into.Add(end);
                return;
            }
            FireArea(em, s, from, target, s_area);
            int reach = s == Spell.CallLava ? LavaRules.BurnReach : 0;
            foreach (int3 c in s_area)
                for (int y = -reach; y <= reach; y++)
                for (int z = -reach; z <= reach; z++)
                for (int x = -reach; x <= reach; x++)
                    if (Lava.Burns(w.Block(c + new int3(x, y, z)))) into.Add(c + new int3(x, y, z));
        }
    }
}
