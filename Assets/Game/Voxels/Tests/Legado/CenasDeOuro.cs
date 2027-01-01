using System;
using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using L = Hearth.Voxels.Tests.LegacyCombat;
using Folha = Hearth.Voxels.Tests.OuroDeCombate.Folha;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// As 13 cenas fixas da BASE-5 (seção 8.1). Cada uma monta a luta num chão de teste, com relógio
    /// fixo e sem nada que dependa da máquina, e devolve o diário dela. As esquisitices da tabela 2.4
    /// entram de propósito: o miliciano que não fere o Rubro, o soldado que bate como orc em civil, o "Defender-se" que não funciona.
    /// Quando um lutador migrar para as fichas, muda aqui só como se lê a vida dele.
    /// Aqui, os dragões, os orcs, as máquinas e o Mago; as regiões e a fauna, em CenasDeOuro.Regioes.cs.
    /// </summary>
    static partial class CenasDeOuro
    {
        const int Floor = ArenaDeCombate.Floor;
        const float Curto = 1f / 30f, Longo = 0.25f;

        public static readonly (string Nome, Func<Folha> Rodar)[] Todas =
        {
            ("C1-rubro-caido", RubroCaido), ("C2-rubro-na-vila", RubroNaVila), ("C3-rubro-em-furia", RubroEmFuria), ("C4-rubro-preso", RubroPreso),
            ("C5-errante", Errante), ("C6-guardiao", Guardiao), ("C7-vulcao", Vulcao), ("C8-macico", Macico), ("C9-pantano", Pantano),
            ("C10-caverna", Caverna), ("C11-fauna", Fauna), ("C12-orcs", Orcs), ("C13-mago", Mago),
        };

        static L.Person P(L.Trade t, int stamina = 35) => L.Person.Of(t, stamina);

        static L.Person Guarda(bool espada = false, bool estelar = false, bool elmo = false, bool colete = false, bool escamas = false, bool defende = false, float arma = 1f, float peca = 1f)
        {
            L.Person p = P(L.Trade.Guard);
            p.Better = espada; p.StarBlade = estelar; p.Helmet = elmo; p.Vest = colete; p.Scales = escamas; p.Guarding = defende;
            p.WeaponQuality = arma; p.ArmorQuality = peca;
            return p;
        }

        static L.Person Miliciano(L.Militia arma, bool oleo = false)
        {
            L.Person p = P(L.Trade.Worker);
            p.Militia = arma; p.Oil = oleo;
            return p;
        }

        static L.Person Druida(L.Form forma) { L.Person p = P(L.Trade.Worker); p.Form = forma; return p; }
        static L.Person Besteiro() { L.Person p = P(L.Trade.Archer); p.Better = true; return p; }
        static L.Person Petrea() { L.Person p = Guarda(elmo: true, colete: true); p.Stoneskin = true; return p; }

        static int3 Em(int x, int z) => new int3(x, Floor, z);
        static string N(float v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        static string Lista<T>(EntityManager em, Func<T, string> texto) where T : unmanaged, IBufferElementData
        {
            Entity c = Colony.Ensure(em);
            if (!em.HasBuffer<T>(c)) return "";
            string s = "";
            foreach (T t in em.GetBuffer<T>(c)) s += (s.Length > 0 ? " " : "") + texto(t);
            return s;
        }

        /// <summary>Os ids de quem tem este estado agora.</summary>
        static string Quem<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<T>(), ComponentType.ReadOnly<Villager>());
            using var all = q.ToComponentDataArray<Villager>(Allocator.Temp);
            var ids = new List<int>();
            foreach (Villager v in all) ids.Add(v.Id);
            ids.Sort();
            return string.Join(" ", ids);
        }

        static void Pessoas(ArenaDeCombate a, OuroDeCombate o, params (string Nome, int3 Pes, L.Person P)[] gente)
        {
            foreach (var g in gente) o.Gente(a.Em, g.Nome, a.Gente(g.Nome, g.Pes, g.P));
        }

        static void Correr(ArenaDeCombate a, OuroDeCombate o, float segundos)
        {
            int n = (int)math.round(segundos / a.Dt);
            for (int i = 0; i < n; i++) { a.Passo(); o.Olhar(); }
        }

        // ------------------------------------------------------------------ o dragão do vulcão

        static ArenaDeCombate ComDragao(string nome, float dt, int3 ninho)
        {
            var a = new ArenaDeCombate(nome, dt);
            DragonFury.ForcedPick = null;
            Dragon.SetSite(a.Em, new float2(40f, 28f), 200f, ninho, 3);
            a.Luta<DragonSystem>();
            return a;
        }

        static void Rubro(ArenaDeCombate a, DragonState estado, float3 em, float vida, bool furia, float segundos = 200f)
        {
            DragonData d = Dragon.State(a.Em);
            d.State = estado; d.Health = vida; d.Fury = furia; d.FurySince = a.Now; d.Since = a.Now; d.Passes = 0;
            d.WoundedThisFight = true; // sem a conta da Ira no meio
            d.Target = em;
            d.Position = estado == DragonState.Raiding ? em + new float3(0f, 8f, 0f) : em;
            d.GroundedUntil = estado == DragonState.Grounded ? a.Now + segundos : 0;
            d.FlightEnds = a.Now + 5000; d.NextRoutine = double.MaxValue; d.NextBite = 0; d.NextBreath = a.Now + 4;
            Dragon.Save(a.Em, d);
        }

        static void OlharRubro(ArenaDeCombate a, OuroDeCombate o)
        {
            EntityManager em = a.Em;
            o.Acompanhar("rubro", () => Dragon.State(em).Health / DragonRules.Health);
            o.Observar("rubro está", () => Dragon.StateName(Dragon.State(em)) + (Dragon.State(em).Fury ? ", em fúria" : ""));
            o.Observar("rubro prepara", () =>
            {
                DragonFuryState f = DragonFury.Get(em);
                return f.Special == DragonSpecial.None ? "" : $"{f.Special} em {N(f.At.x)},{N(f.At.z)} rumo {N(f.Dir.x)},{N(f.Dir.y)}";
            });
            o.Observar("magma marcado", () => Lista<DragonMagmaMark>(em, m => $"{N(m.Centre.x)},{N(m.Centre.z)}"));
            o.Observar("chão em fogo", () => em.HasBuffer<DragonFireTrail>(Colony.Ensure(em)) && em.GetBuffer<DragonFireTrail>(Colony.Ensure(em)).Length > 0 ? "sim" : "");
            o.Observar("rubro desorientado", () => Dragon.State(em).StunnedUntil > a.Now ? "sim" : "");
            o.Observar("com medo", () => Lista<DragonDread>(em, m => m.Id.ToString()));
            o.Observar("matadores", () => Lista<DragonFighter>(em, m => m.Id.ToString()));
            o.Chao(em);
        }

        static Folha RubroCaido()
        {
            using ArenaDeCombate a = ComDragao("C1", Curto, Em(40, 28));
            var o = new OuroDeCombate("C1-rubro-caido", "mordida, cauda, cone, dano contínuo, fúria no chão e fuga em 25% (D2, D3, D4, D5, D9, D17, D18)", Curto);
            Rubro(a, DragonState.Grounded, VillagerBody.Centre(Em(31, 24)), 600f, false);
            // Um degrau atrás dele: quem está mais alto apanha da cauda sem estar ao alcance da mordida.
            for (int x = 30; x <= 32; x++) for (int y = 0; y < 2; y++) a.Bloco(new int3(x, Floor + y, 26), BlockIds.Stone);
            a.Terreno();
            Pessoas(a, o,
                ("guarda da lâmina estelar", Em(31, 27), Guarda(estelar: true)), ("guarda de escamas", Em(33, 25), Guarda(espada: true, escamas: true)),
                ("guarda de elmo", Em(29, 24), Guarda(elmo: true)), ("veterano", Em(32, 22), Guarda(espada: true, elmo: true, colete: true, arma: 1.2f, peca: 1.1f)),
                ("guarda que se defende", Em(30, 22), Guarda(defende: true)), ("guarda no degrau", new int3(31, Floor + 2, 26), Guarda()),
                ("arqueira", Em(37, 24), P(L.Trade.Archer)), ("besteiro", Em(24, 24), Besteiro()), ("miliciano", Em(28, 25), Miliciano(L.Militia.Spear, oleo: true)),
                ("druida urso", Em(33, 23), Druida(L.Form.Bear)), ("civil", Em(39, 26), P(L.Trade.Worker)));
            OlharRubro(a, o);
            Correr(a, o, 30f);
            DragonData d = Dragon.State(a.Em);
            d.Health = 310f;
            Dragon.Save(a.Em, d);
            Correr(a, o, 25f);
            d = Dragon.State(a.Em);
            d.Health = 155f;
            Dragon.Save(a.Em, d);
            Correr(a, o, 10f);
            return o.Fechar();
        }

        static Folha RubroNaVila()
        {
            using ArenaDeCombate a = ComDragao("C2", Curto, Em(44, 28));
            var o = new OuroDeCombate("C2-rubro-na-vila", "passagens de sopro, abrigo, 120 de dano de balista e a queda (D24)", Curto);
            // Um abrigo de pedra sobre uma pessoa.
            for (int x = 20; x <= 23; x++) for (int z = 27; z <= 30; z++)
            {
                a.Bloco(new int3(x, Floor + 4, z), BlockIds.StoneBrick);
                if (x == 20 || x == 23 || z == 30) for (int y = 0; y < 4; y++) a.Bloco(new int3(x, Floor + y, z), BlockIds.StoneBrick);
            }
            a.Terreno();
            Entity artilheira = a.Gente("artilheira", Em(27, 22), P(L.Trade.Worker));
            o.Gente(a.Em, "artilheira", artilheira);
            a.Balista(Em(28, 21), artilheira);
            Pessoas(a, o, ("no meio", Em(24, 24), P(L.Trade.Worker)), ("de escamas", Em(25, 25), Guarda(escamas: true)), ("na faixa", Em(24, 28), P(L.Trade.Worker, 45)),
                ("abrigada", Em(21, 28), P(L.Trade.Worker)), ("longe", Em(40, 18), P(L.Trade.Worker)), ("guarda", Em(26, 24), Guarda()));
            Rubro(a, DragonState.Raiding, VillagerBody.Centre(Em(24, 24)), 600f, false, 60f);
            OlharRubro(a, o);
            Correr(a, o, 60f);
            return o.Fechar();
        }

        static Folha RubroEmFuria()
        {
            using ArenaDeCombate a = ComDragao("C3", Curto, Em(44, 28));
            var o = new OuroDeCombate("C3-rubro-em-furia", "a sequência dos especiais no ar, a queda (cone, baque, desorientado), a luta no chão e a decolagem: medo, magma, sopro, fogo no chão, asas", Curto);
            Rubro(a, DragonState.Raiding, VillagerBody.Centre(Em(28, 24)), 290f, true);
            Pessoas(a, o, ("guarda", Em(27, 24), Guarda(elmo: true)), ("corajoso", Em(29, 26), Guarda(estelar: true)), ("arqueira", Em(24, 22), P(L.Trade.Archer)),
                ("de escamas", Em(31, 24), Guarda(escamas: true)), ("civil", Em(33, 27), P(L.Trade.Worker)), ("miliciano", Em(26, 27), Miliciano(L.Militia.Sling)),
                ("quem passa", Em(38, 20), P(L.Trade.Worker, 50)));
            // 26/12: a queda acaba o ataque no ar. Ela começa em recarga, para o magma, o sopro e o rugido saírem antes.
            DragonFuryState f = DragonFury.Get(a.Em);
            f.NextDive = a.Now + 30;
            DragonFury.Set(a.Em, f);
            OlharRubro(a, o);
            Correr(a, o, 60f);
            // Uma balista o derruba: 15 s no chão, e as asas na decolagem.
            DragonData d = Dragon.State(a.Em);
            if (d.InAir) Dragon.BallistaHit(a.Em, DragonRules.FallDamage);
            d = Dragon.State(a.Em);
            d.State = DragonState.Grounded; d.GroundedUntil = a.Now + 15; d.Position = VillagerBody.Centre(Em(28, 24)); d.Health = 280f;
            Dragon.Save(a.Em, d);
            Correr(a, o, 25f);
            return o.Fechar();
        }

        static Folha RubroPreso()
        {
            using ArenaDeCombate a = ComDragao("C4", Curto, Em(36, 24));
            var o = new OuroDeCombate("C4-rubro-preso", "preso no ninho, com 25% não foge: morre e deixa 8 escamas e o crânio", Curto);
            Rubro(a, DragonState.Awake, VillagerBody.Centre(Em(36, 24)), 163f, true);
            DragonData d = Dragon.State(a.Em);
            d.Trapped = true;
            Dragon.Save(a.Em, d);
            Pessoas(a, o, ("guarda 1", Em(34, 24), Guarda(espada: true, elmo: true, escamas: true)), ("guarda 2", Em(36, 26), Guarda(espada: true, elmo: true, escamas: true, peca: 1.35f)),
                ("guarda 3", Em(38, 24), Guarda(espada: true, escamas: true, arma: 1.5f)), ("cavaleiro", Em(36, 22), P(L.Trade.Knight, 60)),
                ("besteira", Em(29, 24), Besteiro()), ("miliciano", Em(35, 26), Miliciano(L.Militia.Spear)));
            OlharRubro(a, o);
            Correr(a, o, 45f);
            return o.Fechar();
        }

        // ------------------------------------------------------------------ o errante

        /// <summary>A viagem dele corre uma vez por segundo, então a cena também.</summary>
        static Folha Errante()
        {
            using var a = new ArenaDeCombate("C5", 1f);
            EntityManager em = a.Em;
            var o = new OuroDeCombate("C5-errante", "no pouso, a mordida (D15) e a lâmina estelar que vale; ferido, três passagens; a fuga em 25%", 1f);
            a.Hora(2, 23f);
            float3 pouso = VillagerBody.Centre(Em(34, 24));
            for (int i = 0; i < 5; i++) WanderingDragon.Stops(em).Add(new WandererStop { At = pouso });
            // A perna de voo acaba 9 h depois do começo do evento: com o começo 12 h atrás, ele está pousado.
            WorldEvents.Set(em, new WorldEventState { Kind = WorldEventKind.WanderingDragon, Phase = WorldEventPhase.Event, EventAt = a.Now - 0.5 * WorldTime.DayLength, EventEnds = a.Now + 5 * WorldTime.DayLength });
            WanderingDragon.Save(em, new WandererData { Set = true, Name = "Asa-Cinza", Position = pouso, Health = DragonRules.Health, NextHunt = double.MaxValue });
            Pessoas(a, o, ("guarda da lâmina estelar", Em(33, 25), Guarda(estelar: true)), ("de pele de pedra", Em(35, 23), Petrea()), ("miliciano", Em(33, 22), Miliciano(L.Militia.Spear)),
                ("druida lobo", Em(36, 25), Druida(L.Form.Wolf)), ("besteiro", Em(26, 24), Besteiro()), ("no estandarte", Em(24, 25), P(L.Trade.Worker)));
            o.Acompanhar("errante", () => WanderingDragon.Of(em).Health / DragonRules.Health);
            o.Observar("errante está", () =>
            {
                WandererData d = WanderingDragon.Of(em);
                return d.Gone ? "fora do mundo" : d.Raiding ? $"atacando, passagem {d.Passes}" : d.Grounded ? "caído" : d.InAir ? "no ar" : "no pouso";
            });
            o.Chao(em);
            void Segundos(int n) { for (int i = 0; i < n; i++) { WanderingDragon.During(em, a.Now); a.Passo(); o.Olhar(); } }
            Segundos(90);
            // Caído no meio de todos, até fugir.
            WandererData w = WanderingDragon.Of(em);
            w.Raiding = false; w.InAir = false; w.Grounded = true; w.GroundedUntil = a.Now + 60; w.Position = pouso; w.Health = 190f; w.WoundedThisFight = true;
            WanderingDragon.Save(em, w);
            Segundos(30);
            return o.Fechar();
        }

        // ------------------------------------------------------------------ orcs, máquinas e Mago

        static Folha Orcs()
        {
            using var a = new ArenaDeCombate("C12", Curto);
            EntityManager em = a.Em;
            Defense.SetRules(em, new DefenseRules { Difficulty = Difficulty.Peaceful }); // sem acampamento: só os orcs da cena
            RaidSystem raids = a.Luta<RaidSystem>();
            var o = new OuroDeCombate("C12-orcs", "bando misto e soldado inimigo contra guardas, milícia, civil, arqueira no alto, Druida e balista (D2, D7, D9, D10, D11, D12, D22)", Curto);
            for (int x = 20; x <= 22; x++) for (int z = 18; z <= 20; z++) for (int y = 0; y < 4; y++) a.Bloco(new int3(x, Floor + y, z), BlockIds.StoneBrick);
            a.Terreno();
            L.Person terror = Guarda(estelar: true, elmo: true, colete: true, arma: 1.35f, peca: 1.2f); terror.OrcTitle = true; terror.FreedMark = true; terror.Scar = true;
            L.Person arco = P(L.Trade.Archer); arco.Longbow = true;
            Pessoas(a, o, ("terror dos orcs", Em(30, 24), terror), ("guarda que se defende", Em(30, 27), Guarda(defende: true)), ("cavaleiro", Em(30, 21), P(L.Trade.Knight)),
                ("arqueira no alto", new int3(21, Floor + 4, 19), arco), ("lanceiro", Em(28, 29), Miliciano(L.Militia.Spear)), ("fundeiro", Em(25, 26), Miliciano(L.Militia.Sling)),
                ("druida lobo", Em(28, 18), Druida(L.Form.Wolf)), ("civil", Em(38, 30), P(L.Trade.Worker)), ("mercador da vila", Em(38, 19), P(L.Trade.Worker, 50)));
            Entity artilheira = a.Gente("artilheira", Em(23, 23), P(L.Trade.Worker));
            o.Gente(em, "artilheira", artilheira);
            a.Balista(Em(24, 24), artilheira);
            Entity longe = raids.Spawn(Em(39, 19), RaiderKind.Raider); // ao lado de quem não luta, longe de todos
            o.Acompanhar("orc do mercador", () => em.Exists(longe) ? em.GetComponentData<Raider>(longe).Health / 24f : float.NaN);
            int n = 0;
            foreach ((RaiderKind k, int3 pes, string nome) in new[]
            {
                // Já encostados em quem lutam; os dois primeiros vêm de longe, sob a balista e a arqueira.
                (RaiderKind.Raider, Em(43, 24), "orc 1"), (RaiderKind.Climber, Em(44, 27), "escalador"), (RaiderKind.Chief, Em(31, 24), "chefe"), (RaiderKind.Raider, Em(31, 28), "orc 2"),
                (RaiderKind.Captor, Em(39, 30), "sequestrador"), (RaiderKind.Digger, Em(29, 18), "escavador"), (RaiderKind.Raider, Em(31, 21), "soldado"), (RaiderKind.Raider, Em(29, 30), "soldado de elmo"),
            })
            {
                Entity e = raids.Spawn(pes, k);
                if (n >= 6)
                {
                    Entity town = em.CreateEntity(typeof(Town));
                    em.SetComponentData(town, new Town { Name = "Vila da Cena", Location = new int2(500, 500), Prosperity = n == 7 ? 0.8f : 0.2f });
                    em.AddComponentData(e, new NeighbourSoldier { Town = town });
                }
                n++;
                float cheia = Combat.RaiderHealth(k);
                o.Acompanhar(nome, () => em.Exists(e) ? em.GetComponentData<Raider>(e).Health / cheia : float.NaN);
            }
            o.Observar("a balista", () =>
            {
                using var q = em.CreateEntityQuery(typeof(EngineCrew));
                return !q.IsEmpty && q.GetSingleton<EngineCrew>().Flying ? "virote no ar" : "";
            });
            o.Chao(em);
            Correr(a, o, 90f);
            return o.Fechar();
        }

        static Folha Mago()
        {
            using ArenaDeCombate a = ComDragao("C13", Curto, Em(44, 28));
            EntityManager em = a.Em;
            var o = new OuroDeCombate("C13-mago", "a lança automática (D21), a lança na criatura e no dragão (D26), o muro que fere os dois lados (D19)", Curto);
            Rubro(a, DragonState.Grounded, VillagerBody.Centre(Em(44, 28)), 500f, false);
            a.Luta<FireMageSystem>();
            Entity mago = a.Gente("mago", Em(24, 24), P(L.Trade.Worker, 60));
            Villager who = em.GetComponentData<Villager>(mago);
            who.Profession = Profession.FireMage;
            who.Experience = TradeLevels.MasterAt; // o muro pede Experiente (EXTRA-13)
            em.SetComponentData(mago, who);
            em.AddComponentData(mago, new FireMage { Brasa = MageRules.MaxBrasa });
            // A cena mede a cadência e o dano da bola: a reserva do automático (EXTRA-13) fica de fora.
            Spells.SetMode(em, mago, Spell.Fireball, SpellMode.Auto);
            Spells.SetReserve(em, mago, 0f);
            o.Gente(em, "mago", mago);
            o.Gente(em, "quem atravessa o muro", a.Gente("quem atravessa o muro", Em(28, 24), P(L.Trade.Worker)));
            void Orc(string nome, RaiderKind k, int3 pes)
            {
                Entity e = em.CreateEntity(typeof(Raider));
                float hp = Combat.RaiderHealth(k);
                em.SetComponentData(e, new Raider { Kind = k, Position = VillagerBody.Centre(pes), Health = hp, MaxHealth = hp });
                o.Acompanhar(nome, () => em.Exists(e) ? em.GetComponentData<Raider>(e).Health / hp : float.NaN);
            }
            Orc("orc de trás", RaiderKind.Raider, Em(32, 24));
            Orc("orc da frente", RaiderKind.Raider, Em(28, 26));
            Orc("chefe no muro", RaiderKind.Chief, Em(28, 22));
            Entity bicho = VolcanoLifeSystem.SpawnNow(em, VolcanoCreatureKind.Beetle, VillagerBody.Centre(Em(26, 28)));
            o.Acompanhar("escaravelho", () => em.GetComponentData<VolcanoCreature>(bicho).Health / 30f);
            o.Acompanhar("rubro", () => Dragon.State(em).Health / DragonRules.Health);
            o.Observar("brasa", () => N(math.round(em.GetComponentData<FireMage>(mago).Brasa)));
            Correr(a, o, 8f);
            void Lancar(MagePower poder, int3 alvo, Entity quem)
            {
                FireMage m = em.GetComponentData<FireMage>(mago);
                m.Brasa = 100f;
                em.SetComponentData(mago, m);
                Spells.SetMode(em, mago, Spell.Fireball, SpellMode.Command);
                if (em.HasBuffer<SpellRecharge>(mago)) em.GetBuffer<SpellRecharge>(mago).Clear();
                Assert.IsTrue(FireMages.Cast(em, mago, poder, alvo, quem, a.Now, out string why), why);
            }
            Lancar(MagePower.Ball, Em(26, 28), bicho);
            Correr(a, o, 1f);
            Lancar(MagePower.Wall, Em(28, 24), Entity.Null);
            Correr(a, o, 10f);
            // Ao alcance do dragão caído.
            VillagerBody b = em.GetComponentData<VillagerBody>(mago);
            b.Position = VillagerBody.Centre(Em(36, 24));
            em.SetComponentData(mago, b);
            Lancar(MagePower.Ball, Em(44, 28), Entity.Null);
            Correr(a, o, 25f);
            return o.Fechar();
        }
    }
}
