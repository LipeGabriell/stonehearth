using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>As sete poções da H4-2, o elixir de calor (H4-3) e as duas da floresta ancestral (H4-5). Salvas pelo número.</summary>
    public enum Potion : byte { Healing, Fever, Sight, Oil, Vigor, Stoneskin, Fertilizer, Warmth, MoonTea, SapBalm, Antidote, Incense, BladePoison, BloodTonic }

    /// <summary>
    /// Quando cada poção é usada (H4-2): ninguém bebe por capricho. Cada poção tem as suas regras
    /// possíveis (<see cref="Alchemy.Options"/>); a primeira é a padrão. Salva pelo número.
    /// </summary>
    public enum PotionRule : byte
    {
        /// <summary>Guardar: só por ordem direta.</summary>
        Keep,
        /// <summary>Cura e tônico de febre: o curandeiro usa ao tratar.</summary>
        Healer,
        /// <summary>Cura: cada lutador leva 1 dose no aviso de ataque e bebe abaixo de 30%.</summary>
        FightersCarry,
        /// <summary>Elixir de visão: quem entra em salão profundo bebe 1 antes.</summary>
        BeforeDeep,
        /// <summary>Óleo: os lutadores de ofício passam na arma no aviso de ataque.</summary>
        FightersOil,
        /// <summary>Óleo: os lutadores e a milícia convocada (H2-6).</summary>
        FightersAndMilitiaOil,
        /// <summary>Pele de pedra: lutadores corpo a corpo bebem com o inimigo a 20 blocos.</summary>
        MeleeNear,
        /// <summary>Adubo: o lavrador aplica nos canteiros marcados pelo jogador.</summary>
        FarmerFields,
        /// <summary>H4-3, elixir de calor: quem fica "Com frio" (Calor abaixo de 50) e sente frio bebe 1.</summary>
        WhenFreezing,
        /// <summary>H4-5, chá da lua: quem vai dormir bebe antes.</summary>
        BeforeSleep,
        /// <summary>H4-4, antídoto: quem entra na mancha leva 1 dose e bebe com Miasma 80.</summary>
        EnterBlight,
        /// <summary>H4-4, incenso: o carregador acende uma dose em cada lamparina, poste e fogueira do pântano (a até 60 dele) sem incenso.</summary>
        AtLights,
    }

    /// <summary>Os números da alquimia (H4-2).</summary>
    public static class AlchemyRules
    {
        public static readonly int Count = System.Enum.GetValues(typeof(Potion)).Length;
        /// <summary>H4-4: o antídoto que quem entra na mancha leva é bebido com o Miasma a tanto.</summary>
        public const float AntidoteAtMiasma = 80f;
        /// <summary>H4-4: veneno de lâmina e tônico de sangue duram 1 dia; o tônico devolve 2% da vida por minuto de jogo.</summary>
        public const float BladePoisonDays = 1f, BloodTonicDays = 1f, BloodTonicPerMinute = 0.02f;
        /// <summary>Do nível Experiente (600) em diante, cada receita rende 1 dose a mais.</summary>
        public const int BonusDoseLevel = 2;
        public const string NoRoof = "a bancada de alquimia precisa de teto";
        public const string NoFlask = "sem frasco";
        /// <summary>Quanto da vida a poção de cura devolve (e com quanto o caído se levanta).</summary>
        public const float HealShare = 0.5f;
        /// <summary>Abaixo disto o curandeiro dá a poção a um ferido, e o lutador bebe a que leva.</summary>
        public const float WoundedBelow = 0.3f;
        /// <summary>Segundos de beber (ou de passar o óleo, ou de dar a poção).</summary>
        public const float DrinkSeconds = 3f;
        /// <summary>Quanto duram os efeitos que duram, em dias de jogo; a pele de pedra, 10 minutos.</summary>
        public const float SightDays = 1f, OilDays = 1f, VigorDays = 1f;
        public const float StoneskinSeconds = 600f;
        /// <summary>H4-3: o elixir de calor tira do nível de frio (somando com a roupa), por um dia.</summary>
        public const int WarmthLevels = 2;
        public const float WarmthDays = 1f;
        public const float OilAttack = 1f;
        public const float VigorWork = 1.2f, HangoverWork = 0.9f;
        public const float HangoverDays = 1f, HangoverAgainDays = 2f;
        public const float StoneskinDefense = 1.5f, StoneskinWalk = 0.85f;
        /// <summary>A regra da pele de pedra: o inimigo a tantos blocos.</summary>
        public const float StoneskinEnemyReach = 20f;
        /// <summary>Cada dose de adubo cobre tantos blocos de canteiro.</summary>
        public const int FertilizerCells = 9;
        public const float FertilizerGrowth = 1.5f;
        public const float FertilizeSeconds = 6f;
        /// <summary>Com a alquimia liberada, a chance de o pedido diário de um vizinho ser de poções, e quantas.</summary>
        public const float PotionRequestChance = 0.25f;
        public const int PotionRequestMin = 2, PotionRequestMax = 4;
    }

    /// <summary>O efeito que dura de uma poção, num aldeão (um por vez).</summary>
    public struct PotionEffect : IComponentData
    {
        public Potion Kind;
        /// <summary>Segundos do mundo em que acaba.</summary>
        public double Until;
    }

    /// <summary>A ressaca do tônico de vigor: trabalho 10% mais lento de From a Until.</summary>
    public struct Hangover : IComponentData
    {
        public double From, Until;
    }

    /// <summary>Doses que um aldeão leva consigo (um lutador com a cura, um grupo em viagem).
    /// Caiu, deixa no chão; levado pelos orcs, perde.</summary>
    public struct CarriedPotion : IComponentData
    {
        public Potion Kind;
        public int Count;
    }

    /// <summary>Ordem direta da ficha ("Dar poção"): ele anda até o estoque, pega e bebe.</summary>
    public struct PotionOrder : IComponentData
    {
        public Potion Kind;
    }

    /// <summary>A regra de uso e a reserva de uma poção, na colônia: uma linha por <see cref="Potion"/>, no número
    /// dela. A lista tem o tamanho do enum, sem limite.</summary>
    [InternalBufferCapacity(0)]
    public struct PotionSetting : IBufferElementData
    {
        public byte Rule;
        public int Reserve;
        /// <summary>Doses que um grupo que sai leva (GroupPotions).</summary>
        public int PerGroup;
    }

    public static class Alchemy
    {
        public static readonly Potion[] All = { Potion.Healing, Potion.Fever, Potion.Sight, Potion.Oil, Potion.Vigor, Potion.Stoneskin, Potion.Fertilizer, Potion.Warmth, Potion.MoonTea, Potion.SapBalm,
            Potion.Antidote, Potion.Incense, Potion.BladePoison, Potion.BloodTonic };

        public static Item ItemOf(Potion p) => p switch
        {
            Potion.Healing => Item.HealingPotion,
            Potion.Fever => Item.FeverTonic,
            Potion.Sight => Item.SightElixir,
            Potion.Oil => Item.CrawlerOil,
            Potion.Vigor => Item.VigorTonic,
            Potion.Stoneskin => Item.StoneskinPotion,
            Potion.Warmth => Item.WarmthElixir,
            Potion.MoonTea => Item.MoonTea,
            Potion.SapBalm => Item.SapBalm,
            Potion.Antidote => Item.Antidote,
            Potion.Incense => Item.RepellentIncense,
            Potion.BladePoison => Item.BladePoison,
            Potion.BloodTonic => Item.BloodTonic,
            _ => Item.Fertilizer,
        };

        /// <summary>A poção de um item (o mapeamento explícito: as da H4-5 não são contíguas às da H4-2).</summary>
        public static bool Of(Item item, out Potion p)
        {
            p = default;
            // H4-3 e H4-5: o elixir de calor, o chá da lua e o bálsamo não ficam junto das outras (124 a 130): mapeados à parte.
            switch (item)
            {
                case Item.WarmthElixir: p = Potion.Warmth; return true;
                case Item.MoonTea: p = Potion.MoonTea; return true;
                case Item.SapBalm: p = Potion.SapBalm; return true;
                // H4-4: as quatro do pântano (175 a 189, mapeadas à parte).
                case Item.Antidote: p = Potion.Antidote; return true;
                case Item.RepellentIncense: p = Potion.Incense; return true;
                case Item.BladePoison: p = Potion.BladePoison; return true;
                case Item.BloodTonic: p = Potion.BloodTonic; return true;
            }
            if (item < Item.HealingPotion || item > Item.Fertilizer) return false;
            p = (Potion)(item - Item.HealingPotion);
            return true;
        }

        public static string Name(Potion p) => ItemCatalog.Name(ItemOf(p));

        /// <summary>Um efeito que dura (cura e tônico de febre são na hora; o adubo vai ao canteiro).</summary>
        public static bool Lasting(Potion p) => p is Potion.Sight or Potion.Oil or Potion.Vigor or Potion.Stoneskin or Potion.Warmth or Potion.MoonTea or Potion.SapBalm
            or Potion.BladePoison or Potion.BloodTonic;

        /// <summary>O adubo vai ao canteiro; o incenso (H4-4) se queima numa lamparina, poste ou fogueira.</summary>
        public static bool Drinkable(Potion p) => p != Potion.Fertilizer && p != Potion.Incense;

        /// <summary>O efeito, numa linha (o que a poção dá).</summary>
        public static string Effect(Potion p) => p switch
        {
            Potion.Healing => $"+{AlchemyRules.HealShare * 100f:0}% de vida; o caído levanta",
            Potion.Fever => "cura a febre, ou um cercado doente",
            Potion.Sight => $"o escuro não pesa · {AlchemyRules.SightDays:0} dia",
            Potion.Oil => $"ataque +{AlchemyRules.OilAttack:0} contra criaturas vivas · {AlchemyRules.OilDays:0} dia",
            Potion.Vigor => $"trabalho +{(AlchemyRules.VigorWork - 1f) * 100f:0}%, sem sono · {AlchemyRules.VigorDays:0} dia; depois −{(1f - AlchemyRules.HangoverWork) * 100f:0}% por 1 dia",
            Potion.Stoneskin => $"defesa +{AlchemyRules.StoneskinDefense:0.#}, passo −{(1f - AlchemyRules.StoneskinWalk) * 100f:0}% · {AlchemyRules.StoneskinSeconds / 60f:0} min",
            Potion.Warmth => $"frio −{AlchemyRules.WarmthLevels}, somado à roupa · {AlchemyRules.WarmthDays:0} dia",
            Potion.MoonTea => $"bebido antes de dormir: descansa em metade do tempo e acorda com \"Sonhou bem\" (+5)",
            Potion.SapBalm => $"a vida volta inteira em {ForestRules.BalmHours:0} hora; cura a podridão",
            Potion.Antidote => "Miasma a zero; cura a podridão e o veneno de aranha",
            Potion.Incense => $"numa lamparina, poste ou fogueira: criaturas do pântano e lobos a {SwampRules.IncenseReach:0} blocos; sem febre do brejo · {SwampRules.IncenseDays:0} dia",
            Potion.BladePoison => $"na arma: a criatura viva do pântano perde {SwampRules.BladePoisonPerSecond:0} de vida por segundo, por {SwampRules.BladePoisonSeconds:0} s depois do golpe · {AlchemyRules.BladePoisonDays:0} dia",
            Potion.BloodTonic => $"+{AlchemyRules.BloodTonicPerMinute * 100f:0}% de vida por minuto · {AlchemyRules.BloodTonicDays:0} dia",
            _ => $"próxima colheita +{(AlchemyRules.FertilizerGrowth - 1f) * 100f:0}% · {AlchemyRules.FertilizerCells} blocos",
        };

        // ------------------------------------------------------------------ regras e reservas

        public static PotionRule[] Options(Potion p) => p switch
        {
            Potion.Healing => new[] { PotionRule.Healer, PotionRule.FightersCarry, PotionRule.Keep },
            Potion.Fever => new[] { PotionRule.Healer, PotionRule.Keep },
            Potion.Sight => new[] { PotionRule.Keep, PotionRule.BeforeDeep },
            Potion.Oil => new[] { PotionRule.Keep, PotionRule.FightersOil, PotionRule.FightersAndMilitiaOil },
            Potion.Stoneskin => new[] { PotionRule.Keep, PotionRule.MeleeNear },
            Potion.Fertilizer => new[] { PotionRule.Keep, PotionRule.FarmerFields },
            Potion.Warmth => new[] { PotionRule.Keep, PotionRule.WhenFreezing },
            Potion.MoonTea => new[] { PotionRule.Keep, PotionRule.BeforeSleep },
            Potion.SapBalm => new[] { PotionRule.Healer, PotionRule.Keep },
            Potion.Antidote => new[] { PotionRule.Healer, PotionRule.EnterBlight, PotionRule.Keep },
            Potion.Incense => new[] { PotionRule.Keep, PotionRule.AtLights },
            Potion.BladePoison => new[] { PotionRule.Keep, PotionRule.FightersOil },
            _ => new[] { PotionRule.Keep },
        };

        public static string RuleName(PotionRule r) => r switch
        {
            PotionRule.Healer => "o curandeiro usa ao tratar",
            PotionRule.FightersCarry => "lutadores levam 1 no aviso",
            PotionRule.BeforeDeep => "bebe antes do salão profundo",
            PotionRule.FightersOil => "lutadores, no aviso",
            PotionRule.FightersAndMilitiaOil => "lutadores e milícia, no aviso",
            PotionRule.MeleeNear => $"corpo a corpo, inimigo a {AlchemyRules.StoneskinEnemyReach:0}",
            PotionRule.FarmerFields => "lavrador, canteiros marcados",
            PotionRule.WhenFreezing => "bebe ao ficar com frio",
            PotionRule.BeforeSleep => "antes de dormir",
            PotionRule.EnterBlight => $"quem entra na mancha leva 1; bebe com Miasma {AlchemyRules.AntidoteAtMiasma:0}",
            PotionRule.AtLights => "acender nas luzes do pântano",
            _ => "guardar",
        };

        /// <summary>O que vale para uma poção: o que foi escolhido, ou a primeira regra dela e reserva nenhuma.</summary>
        static PotionSetting Setting(EntityManager em, Potion p)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<PotionSetting>(colony))
            {
                DynamicBuffer<PotionSetting> all = em.GetBuffer<PotionSetting>(colony, true);
                if ((int)p < all.Length) return all[(int)p];
            }
            return new PotionSetting { Rule = (byte)Options(p)[0] };
        }

        static void Set(EntityManager em, Potion p, PotionSetting setting)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<PotionSetting>(colony)) em.AddBuffer<PotionSetting>(colony);
            DynamicBuffer<PotionSetting> all = em.GetBuffer<PotionSetting>(colony);
            while (all.Length <= (int)p) all.Add(new PotionSetting { Rule = (byte)Options((Potion)all.Length)[0] });
            all[(int)p] = setting;
        }

        public static PotionRule Rule(EntityManager em, Potion p) => (PotionRule)Setting(em, p).Rule;

        public static void SetRule(EntityManager em, Potion p, PotionRule rule)
        {
            if (System.Array.IndexOf(Options(p), rule) < 0) return;
            PotionSetting s = Setting(em, p);
            s.Rule = (byte)rule;
            Set(em, p, s);
        }

        /// <summary>A próxima regra da poção, em roda (o botão do painel).</summary>
        public static void NextRule(EntityManager em, Potion p)
        {
            PotionRule[] options = Options(p);
            int at = System.Array.IndexOf(options, Rule(em, p));
            SetRule(em, p, options[(at + 1) % options.Length]);
        }

        /// <summary>"Guardar N": nenhuma regra automática gasta abaixo disto.</summary>
        public static int Reserve(EntityManager em, Potion p) => Setting(em, p).Reserve;

        public static void SetReserve(EntityManager em, Potion p, int n)
        {
            PotionSetting s = Setting(em, p);
            s.Reserve = math.max(0, n);
            Set(em, p, s);
        }

        /// <summary>"No grupo N": quantas doses um grupo que sai leva.</summary>
        public static int PerGroup(EntityManager em, Potion p) => Setting(em, p).PerGroup;

        public static void SetPerGroup(EntityManager em, Potion p, int n)
        {
            PotionSetting s = Setting(em, p);
            s.PerGroup = GroupPotions.Useful(p) ? math.max(0, n) : 0;
            Set(em, p, s);
        }

        // ------------------------------------------------------------------ bancada

        /// <summary>A bancada de alquimia está sob teto (cada bloco dela tem algo sólido por cima).</summary>
        public static bool Roofed(EntityManager em, ref VoxelReader w, Entity bench)
        {
            if (!em.Exists(bench) || !em.HasComponent<MechanicalPart>(bench)) return false;
            MechanicalPart p = em.GetComponentData<MechanicalPart>(bench);
            var cells = new NativeList<int3>(4, Allocator.Temp);
            PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
            bool roofed = true;
            foreach (int3 c in cells)
                if (c.y == p.Anchor.y && !Nav.IsSheltered(ref w, c)) { roofed = false; break; }
            cells.Dispose();
            return roofed;
        }

        /// <summary>Alguma bancada de alquimia construída e sob teto.</summary>
        public static bool AnyBenchRoofed(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            VoxelReader w = VoxelReader.Create(em);
            foreach (Entity e in parts)
                if (em.GetComponentData<MechanicalPart>(e).Kind == PartKind.AlchemyBench && MechanicsSystem.IsBuilt(em, e) && Roofed(em, ref w, e)) return true;
            return false;
        }

        // ------------------------------------------------------------------ efeitos

        public static bool Active(EntityManager em, Entity v, Potion p) =>
            em.HasComponent<PotionEffect>(v) && em.GetComponentData<PotionEffect>(v).Kind == p;

        /// <summary>Por que este aldeão não bebe esta poção agora (null: pode).</summary>
        public static string CannotDrink(EntityManager em, Entity v, Potion p)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v)) return "não está aqui";
            if (!Drinkable(p)) return "o adubo vai ao canteiro";
            string name = em.GetComponentData<Villager>(v).Name.ToString();
            if ((p == Potion.Healing || p == Potion.SapBalm) && !em.HasComponent<KnockedOut>(v) && em.GetComponentData<VillagerNeeds>(v).Health >= 0.999f)
                return $"{name} está com a vida cheia";
            if (p == Potion.Fever && !Colds.IsSick(em, v)) return $"{name} não está doente";
            if (p == Potion.Antidote && Swamps.MiasmaOf(em, v) <= 0f && !Swamps.NeedsAntidote(em, v)) return $"{name} não tem Miasma, podridão nem veneno";
            if (Lasting(p) && em.HasComponent<PotionEffect>(v))
                return $"{name} ainda está sob {Name(em.GetComponentData<PotionEffect>(v).Kind).ToLowerInvariant()}";
            return null;
        }

        /// <summary>A dose foi bebida (ou dada, ou passada na arma): o efeito entra, e o frasco cai aos
        /// pés de quem a usou, para voltar ao estoque.</summary>
        public static void Apply(EntityManager em, Entity v, Potion p, double now, int3 flaskAt)
        {
            StockpileOps.Drop(em, Item.Flask, 1, flaskAt);
            // Ofícios: a dose de qualidade (a melhor do assentamento vai primeiro) cura e dura mais.
            float made = CraftQualities.Effect(Pieces.Use(em, Settlements.HomeOf(em, v), ItemOf(p)));
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            switch (p)
            {
                case Potion.Healing:
                    if (em.HasComponent<KnockedOut>(v))
                    {
                        Defense.HelpUp(em, v);
                        n = em.GetComponentData<VillagerNeeds>(v);
                        n.Health = math.max(n.Health, math.min(1f, AlchemyRules.HealShare * made));
                    }
                    else n.Health = math.min(1f, n.Health + AlchemyRules.HealShare * made);
                    em.SetComponentData(v, n);
                    return;
                case Potion.Fever:
                    if (Colds.IsSick(em, v) && !Colds.HasRot(em, v)) // H4-4: a podridão só sai com o antídoto ou com tratamento
                    {
                        string who = em.GetComponentData<Villager>(v).Name.ToString();
                        bool fever = Colds.HasFever(em, v);
                        Colds.Recover(em, v, now);
                        if (fever) ColonyLog.Post(em, $"{who} sarou da febre com o tônico.", MessageKind.Villager, null, v);
                    }
                    return;
                case Potion.Fertilizer:
                case Potion.Incense:
                    return;
                case Potion.Antidote:
                    Swamps.Antidote(em, v, now); // H4-4: na hora
                    return;
            }
            double until = now + made * (p switch
            {
                // H4-5: o chá da lua vale até acordar (um dia no máximo); o bálsamo, a hora em que a vida volta.
                Potion.MoonTea => WorldTime.DayLength,
                Potion.SapBalm => ForestRules.BalmHours * WorldTime.DayLength / 24f,
                Potion.Sight => AlchemyRules.SightDays * WorldTime.DayLength,
                Potion.Oil => AlchemyRules.OilDays * WorldTime.DayLength,
                Potion.Vigor => AlchemyRules.VigorDays * WorldTime.DayLength,
                Potion.Warmth => AlchemyRules.WarmthDays * WorldTime.DayLength,
                Potion.BladePoison => AlchemyRules.BladePoisonDays * WorldTime.DayLength,
                Potion.BloodTonic => AlchemyRules.BloodTonicDays * WorldTime.DayLength,
                _ => AlchemyRules.StoneskinSeconds,
            });
            var effect = new PotionEffect { Kind = p, Until = until };
            if (em.HasComponent<PotionEffect>(v)) em.SetComponentData(v, effect);
            else em.AddComponentData(v, effect);
            if (p == Potion.Vigor)
            {
                // Tomado na ressaca: o efeito entra, e a ressaca seguinte dura 2 dias.
                bool hungOver = InHangover(em, v, now);
                float days = hungOver ? AlchemyRules.HangoverAgainDays : AlchemyRules.HangoverDays;
                var h = new Hangover { From = until, Until = until + days * WorldTime.DayLength };
                if (em.HasComponent<Hangover>(v)) em.SetComponentData(v, h);
                else em.AddComponentData(v, h);
            }
        }

        public static bool InHangover(EntityManager em, Entity v, double now)
        {
            if (!em.HasComponent<Hangover>(v)) return false;
            Hangover h = em.GetComponentData<Hangover>(v);
            return now >= h.From && now < h.Until;
        }

        /// <summary>O tempo passa: o efeito acaba na hora marcada (o elixir de visão no fundo deixa a
        /// pessoa no escuro, que procura o claro como quem fica sem vela), a ressaca também.</summary>
        public static void Tick(EntityManager em, Entity v, double now, ref VoxelReader w)
        {
            if (em.HasComponent<PotionEffect>(v))
            {
                PotionEffect e = em.GetComponentData<PotionEffect>(v);
                if (now >= e.Until)
                {
                    em.RemoveComponent<PotionEffect>(v);
                    if (e.Kind == Potion.Sight && !em.HasComponent<CandleWanted>(v))
                    {
                        DeepLight light = DeepLight.For(em);
                        if (light.InTheDark(em, ref w, v)) em.AddComponentData(v, new CandleWanted { Out = true });
                    }
                }
            }
            if (em.HasComponent<Hangover>(v) && now >= em.GetComponentData<Hangover>(v).Until) em.RemoveComponent<Hangover>(v);
        }

        /// <summary>O ritmo de trabalho pelas poções: vigor +20%, ressaca −10%.</summary>
        public static float WorkFactor(EntityManager em, Entity v, double now) =>
            Active(em, v, Potion.Vigor) ? AlchemyRules.VigorWork : InHangover(em, v, now) ? AlchemyRules.HangoverWork : 1f;

        public static bool Wakeful(EntityManager em, Entity v) => Active(em, v, Potion.Vigor);

        /// <summary>Com o elixir de visão o escuro não pesa (mas o rastejante ainda vê quem está fora do claro).</summary>
        public static bool SeesInDark(EntityManager em, Entity v) => Active(em, v, Potion.Sight);

        /// <summary>Óleo na arma: +1 contra criatura viva (orc, rastejante, lobo, urso), nunca contra a sentinela.</summary>
        public static float AttackBonus(EntityManager em, Entity v, bool living) =>
            living && Active(em, v, Potion.Oil) ? AlchemyRules.OilAttack : 0f;

        public static float DefenseBonus(EntityManager em, Entity v) =>
            Active(em, v, Potion.Stoneskin) ? AlchemyRules.StoneskinDefense : DruidSpells.OakDefenseOf(em, v); // EXTRA-13: as duas não somam

        public static float WalkFactor(EntityManager em, Entity v) =>
            Active(em, v, Potion.Stoneskin) ? AlchemyRules.StoneskinWalk : 1f;

        /// <summary>H4-3: quanto o elixir de calor tira do nível de frio (soma com a roupa).</summary>
        public static int WarmthBonus(EntityManager em, Entity v) =>
            Active(em, v, Potion.Warmth) ? AlchemyRules.WarmthLevels : 0;

        // ------------------------------------------------------------------ doses levadas

        /// <summary>Caiu: a dose que levava fica no chão.</summary>
        public static void DropCarried(EntityManager em, Entity v, int3 at)
        {
            GroupPotions.Drop(em, v, at);
            if (!em.HasComponent<CarriedPotion>(v)) return;
            CarriedPotion c = em.GetComponentData<CarriedPotion>(v);
            if (c.Count > 0) StockpileOps.Drop(em, ItemOf(c.Kind), c.Count, at);
            em.RemoveComponent<CarriedPotion>(v);
        }

        /// <summary>Levado pelos orcs: a dose vai com ele e se perde.</summary>
        public static void Lose(EntityManager em, Entity v)
        {
            GroupPotions.Lose(em, v);
            if (em.HasComponent<CarriedPotion>(v)) em.RemoveComponent<CarriedPotion>(v);
        }

        public static void Carry(EntityManager em, Entity v, Potion p, int count)
        {
            int had = em.HasComponent<CarriedPotion>(v) && em.GetComponentData<CarriedPotion>(v).Kind == p ? em.GetComponentData<CarriedPotion>(v).Count : 0;
            var c = new CarriedPotion { Kind = p, Count = had + count };
            if (em.HasComponent<CarriedPotion>(v)) em.SetComponentData(v, c);
            else em.AddComponentData(v, c);
        }

        // ------------------------------------------------------------------ ordem direta

        /// <summary>"Dar poção" na ficha: recusada com o motivo, ou ele vai buscar e beber.</summary>
        public static bool Order(EntityManager em, Entity v, Potion p, out string why)
        {
            why = CannotDrink(em, v, p);
            if (why == null && Colony.Stock(em).Get(ItemOf(p)) <= 0) why = $"sem {Name(p).ToLowerInvariant()} no estoque";
            if (why == null && !VillagerSystem.CanDirect(em, v)) why = "não pode agora";
            if (why != null) return false;
            var order = new PotionOrder { Kind = p };
            if (em.HasComponent<PotionOrder>(v)) em.SetComponentData(v, order);
            else em.AddComponentData(v, order);
            return true;
        }

        // ------------------------------------------------------------------ adubo

        /// <summary>Espalha uma dose de adubo no canteiro: até 9 blocos ainda sem adubo. 0 (e o
        /// motivo) se o canteiro já está todo adubado.</summary>
        public static int Fertilize(EntityManager em, Entity field, out string why)
        {
            why = null;
            if (!em.Exists(field) || !em.HasBuffer<FieldCell>(field)) { why = "o canteiro sumiu"; return 0; }
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            int done = 0;
            for (int i = 0; i < cells.Length && done < AlchemyRules.FertilizerCells; i++)
            {
                FieldCell c = cells[i];
                if (c.Fertilized) continue;
                c.Fertilized = true;
                cells[i] = c;
                done++;
            }
            if (done == 0) why = "o canteiro já está adubado";
            return done;
        }

        public static bool NeedsFertilizer(EntityManager em, Entity field)
        {
            if (!em.HasComponent<Field>(field) || !em.GetComponentData<Field>(field).FertilizeMarked) return false;
            foreach (FieldCell c in em.GetBuffer<FieldCell>(field, true))
                if (!c.Fertilized) return true;
            return false;
        }

        /// <summary>H4-6: espalha uma cinza no canteiro: até 9 blocos sem adubo e sem cinza.</summary>
        public static int SpreadAsh(EntityManager em, Entity field)
        {
            if (!em.Exists(field) || !em.HasBuffer<FieldCell>(field)) return 0;
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            int done = 0;
            for (int i = 0; i < cells.Length && done < VolcanoRecipes.AshPlotBlocks; i++)
            {
                FieldCell c = cells[i];
                if (c.Fertilized || c.Ashen) continue;
                c.Ashen = true;
                cells[i] = c;
                done++;
            }
            return done;
        }

        /// <summary>H4-6: o campo marcado ainda tem bloco sem adubo nem cinza.</summary>
        public static bool NeedsAsh(EntityManager em, Entity field)
        {
            if (!em.HasComponent<Field>(field) || !em.GetComponentData<Field>(field).FertilizeMarked) return false;
            foreach (FieldCell c in em.GetBuffer<FieldCell>(field, true))
                if (!c.Fertilized && !c.Ashen) return true;
            return false;
        }

        public static void MarkField(EntityManager em, Entity field, bool on)
        {
            if (!em.HasComponent<Field>(field)) return;
            Field f = em.GetComponentData<Field>(field);
            f.FertilizeMarked = on;
            em.SetComponentData(field, f);
        }

        // ------------------------------------------------------------------ vizinhos

        /// <summary>Com a alquimia liberada, um vizinho às vezes pede poções em vez do de sempre.</summary>
        public static bool NeighbourAsks(EntityManager em, ref Random random, out Item item, out int count)
        {
            item = default;
            count = 0;
            if (!DeepKnowledge.AlchemyUnlocked(em) || random.NextFloat() >= AlchemyRules.PotionRequestChance) return false;
            item = random.NextBool() ? Item.HealingPotion : Item.FeverTonic;
            count = random.NextInt(AlchemyRules.PotionRequestMin, AlchemyRules.PotionRequestMax + 1);
            return true;
        }
    }

    /// <summary>O que a H4-2 salva na colônia: regras e reservas (o efeito de cada aldeão, a dose
    /// levada e o canteiro adubado vão com o aldeão e com o canteiro).</summary>
    [System.Serializable]
    public class AlchemySave
    {
        public bool set;
        public List<int> rules = new List<int>(), reserves = new List<int>(), perGroup = new List<int>();

        public static AlchemySave Capture(EntityManager em)
        {
            var save = new AlchemySave();
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<PotionSetting>(colony)) return save;
            save.set = true;
            foreach (PotionSetting s in em.GetBuffer<PotionSetting>(colony, true)) { save.rules.Add(s.Rule); save.reserves.Add(s.Reserve); save.perGroup.Add(s.PerGroup); }
            return save;
        }

        public static void Restore(EntityManager em, AlchemySave save)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasBuffer<PotionSetting>(colony)) em.RemoveComponent<PotionSetting>(colony);
            if (save == null || !save.set) return;
            foreach (Potion p in Alchemy.All)
            {
                if ((int)p < save.rules.Count) Alchemy.SetRule(em, p, (PotionRule)save.rules[(int)p]);
                else Alchemy.SetRule(em, p, Alchemy.Options(p)[0]);
                if ((int)p < save.reserves.Count) Alchemy.SetReserve(em, p, save.reserves[(int)p]);
                if ((int)p < save.perGroup.Count) Alchemy.SetPerGroup(em, p, save.perGroup[(int)p]);
            }
        }
    }
}
