using System.Collections;
using System.Collections.Generic;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Interface lote 5, a ficha de uma pessoa (pranchas ficha-agora, ficha-vida, profissao-bloqueada e
    /// profissao-liberada) no jogo de verdade: as capturas de cada estado, sem texto cortado nem
    /// sobreposto, e o que cada escolha faz.
    /// </summary>
    public class FichaTelas : TelasBase
    {
        Entity _laura, _par, _nina;

        IEnumerator Village(int people)
        {
            yield return StartVillage();
            Bench($"vila aldeoes={people} comida=200");
            yield return Frames(20);
            using var q = _em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            var list = new List<Entity>();
            foreach (Entity e in all) if (!_em.GetComponentData<Hearth.Village.Villager>(e).IsTrader) list.Add(e);
            _people = list;
            _laura = list[0];
            _par = list[1];
            _nina = list[2];
        }

        List<Entity> _people;

        void Put<T>(Entity e, T value) where T : unmanaged, IComponentData
        {
            if (_em.HasComponent<T>(e)) _em.SetComponentData(e, value); else _em.AddComponentData(e, value);
        }

        void Life(Entity e, int surname, int parentA = 0, int parentB = 0)
        {
            VillagerLife life = Lives.Life(_em, e);
            life.Surname = (ushort)surname;
            life.ParentA = parentA;
            life.ParentB = parentB;
            Lives.SetLife(_em, e, life);
        }

        IEnumerator Open(Entity v, string tab)
        {
            GameUI.Instance.CloseWindow();
            GameUI.Instance.OpenSheet(v);
            Call("ShowSheetTab", tab);
            yield return Frames(6);
        }

        IEnumerator Both(Entity v, string name, List<string> wrong, bool scrolls = true)
        {
            yield return Open(v, "Agora");
            yield return Shot($"ficha-{name}-agora-1600", wrong, scrolls);
            yield return Open(v, "Vida");
            yield return Shot($"ficha-{name}-vida-1600", wrong);
        }

        /// <summary>Uma vida inteira: sobrenome, título, marcas, par, filha, pais, amigos e o que viveu.</summary>
        void FullLife()
        {
            int me = IdOf(_laura), par = IdOf(_par);
            Entity father = _people[3], bia = _people[4], ivo = _people[5], his = _people[6];
            const int olga = 90001;
            Life(_laura, 5, olga, IdOf(father));
            Life(father, 5);
            Life(_par, 9, IdOf(his));
            Life(his, 9);
            Life(bia, 5, me, par);
            Put(_laura, new Family { PartnerId = par });
            Put(_par, new Family { PartnerId = me });
            Put(bia, new Child { AgeDays = 4.2f });
            var mother = new RecordEntry { Id = olga, Name = "Olga", Surname = 5, Face = 0x51A7u, Profession = Profession.Farmer, Day = 1 };
            mother.Cause.CopyFromTruncated("de febre, sem tratamento");
            VillageRecord.Of(_em).Add(mother);
            Hearth.Village.Villager who = _em.GetComponentData<Hearth.Village.Villager>(_laura);
            who.Titles |= (ushort)(1 << (int)DeedKind.Felled);
            who.Lineage = FamilyTrait.Garden;
            who.StrongLineage = true;
            who.Merit |= VillagerMerit.Builder;
            _em.SetComponentData(_laura, who);
            Marks.Give(_em, _laura, VillagerMark.Travelled);
            Marks.Give(_em, _laura, VillagerMark.Veteran);
            double now = _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;
            Bonds.Add(_em, _laura, _nina, 72, now);
            Bonds.Add(_em, _laura, ivo, 48, now);
            string name = who.Name.ToString();
            ColonyLog.Post(_em, $"{name} e {_em.GetComponentData<Hearth.Village.Villager>(_par).Name} agora são uma família.", MessageKind.Villager, null, _laura);
            ColonyLog.Post(_em, $"{name} ganhou o apelido de \"Lenhador de mão cheia\" (50 feitos).", MessageKind.Goal, null, _laura);
        }

        /// <summary>I-005: a aba Equipamentos. Selecionar só mostra; Equipar faz a pessoa ir buscar; o espaço fica fixo até
        /// voltar ao automático.</summary>
        [UnityTest, Timeout(1800000)]
        public IEnumerator Equipamentos()
        {
            yield return Village(14);
            var wrong = new List<string>();
            Trade(_laura, Profession.Guard, 640);
            Put(_laura, new ToolGrade { IronPickaxe = true, Axe = true });
            Put(_laura, new Equipment { Helmet = true });
            Bench("dar item=Sword n=3");
            Bench("dar item=BlackSword n=1");
            Bench("dar item=FurCoat n=2");
            Bench("dar item=Vest n=2");
            Bench("dar item=ScaleArmor n=1");
            Bench("dar item=SalamanderSuit n=1");
            Bench("dar item=HerbMask n=1");
            Entity village = Settlements.Village(_em);
            var smith = new Hearth.Village.Villager { Id = 901, Profession = Profession.Smith, Experience = TradeLevels.MasterAt };
            smith.Name = "Osvaldo";
            Pieces.Add(_em, village, Pieces.Made(smith, Item.Sword, CraftQuality.Epic));
            Pieces.Add(_em, village, Pieces.Made(smith, Item.Vest, CraftQuality.Rare));
            yield return Frames(10);

            foreach ((int w, int h) in new[] { (1600, 900), (1280, 720), (1920, 1080) })
            {
                Screen(w, h);
                yield return Frames(6);
                yield return Open(_laura, "Equipamentos");
                yield return Press("equip-espaco-Arma");
                yield return Shot($"ficha-equip-arma-{w}", wrong);
                yield return Press("equip-peca-Sword-3");
                Assert.IsNotNull(_root.Q("equip-selecionada"), "a peça selecionada ao lado da em uso");
                yield return Shot($"ficha-equip-espada-epica-{w}", wrong);
            }
            Screen(1600, 900);
            yield return Frames(6);
            Assert.IsFalse(Loadout.Picked(_em, _laura, GearSlot.Weapon), "selecionar só mostra a prévia");
            StringAssert.StartsWith("+", TextOf("equip-ganho-Ataque"));
            yield return Press("equip-equipar");
            Assert.IsTrue(Loadout.PickOf(_em, _laura, GearSlot.Weapon, out GearPick pick) && pick.Record.Quality == CraftQuality.Epic && !pick.Done);
            StringAssert.Contains("Vai buscar", TextOf("equip-escolha"));
            Call("SetSpeed", 4f);
            Entity colony = Colony.Ensure(_em);
            int pauses = 0;
            string did = "", last = null;
            for (int i = 0; i < 6000 && !Loadout.Wears(Worn.Of(_em, _laura), Item.Sword, pick.Record); i++)
            {
                // Um aviso de perigo (um bando, um incêndio) para o jogo até alguém mandar seguir.
                if (_em.GetComponentData<ColonyClock>(colony).TimeScale <= 0f) { pauses++; Call("SetSpeed", 4f); }
                VillagerTask doing = _em.GetComponentData<VillagerTask>(_laura);
                string now = $"{doing.Kind} {doing.Step}";
                if (now != last && did.Length < 600) did += $" | {i}: {now}";
                last = now;
                yield return null;
            }
            Call("SetSpeed", 0f);
            Assert.IsTrue(Loadout.Wears(Worn.Of(_em, _laura), Item.Sword, pick.Record),
                $"foi buscar a épica (parou {pauses} vezes; ainda escolhida: {Loadout.Picked(_em, _laura, GearSlot.Weapon)}; fez{did})");
            Debug.Log($"[telas] buscou a épica; parou {pauses} vezes; fez{did}");
            yield return Open(_laura, "Equipamentos");
            yield return Shot("ficha-equip-escolhida-1600", wrong);
            StringAssert.Contains("Escolhida por você", TextOf("equip-escolha"));
            yield return Press("equip-automatico");
            Assert.IsFalse(Loadout.Picked(_em, _laura, GearSlot.Weapon));

            // As roupas, uma a uma, na prévia.
            yield return Press("equip-espaco-Corpo");
            foreach (Item item in new[] { Item.Vest, Item.FurCoat, Item.SalamanderSuit, Item.ScaleArmor })
            {
                VisualElement card = null;
                _root.Query<VisualElement>().ForEach(e => { if (e.name != null && e.name.StartsWith($"equip-peca-{item}-")) card = e; });
                Assert.IsNotNull(card, item + " na lista");
                Click(card, item.ToString());
                yield return Frames(5);
                yield return Shot($"ficha-equip-corpo-{item}-1600", wrong);
            }
            yield return Press("equip-espaco-Ferramenta");
            yield return Shot("ficha-equip-ferramenta-1600", wrong);
            yield return Press("equip-espaco-Mão livre");
            yield return Shot("ficha-equip-mao-livre-1600", wrong);
            yield return Press("equip-espaco-Cabeça");
            yield return Press("equip-tirar");
            Assert.IsTrue(Loadout.PickOf(_em, _laura, GearSlot.Head, out pick) && pick.Bare);
            // Quem não luta: a arma explica por que não há o que trocar.
            Trade(_par, Profession.Farmer, 100);
            yield return Open(_par, "Equipamentos");
            yield return Press("equip-espaco-Arma");
            yield return Shot("ficha-equip-fazendeiro-1600", wrong);
            StringAssert.Contains("Guarda", TextOf("equip-sem-peca"));
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Telas()
        {
            yield return Village(14);
            var wrong = new List<string>();

            // Quem acabou de chegar: sem ofício, sem família, sem nada vivido.
            yield return Both(_people[7], "comeco", wrong, scrolls: false);

            FullLife();
            Trade(_laura, Profession.Guard, 640);
            Put(_laura, new ToolGrade { IronPickaxe = true, Axe = true });
            Illness fever = Colds.Fever(_em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Day);
            fever.HalfTreatments = 3;
            Put(_laura, fever);
            Bench("dar item=HerbalTea n=4");
            foreach ((int w, int h) in new[] { (1600, 900), (1280, 720), (1920, 1080) })
            {
                Screen(w, h);
                yield return Frames(6);
                yield return Open(_laura, "Agora");
                yield return Shot($"ficha-febre-agora-{w}", wrong, scrolls: true);
                Assert.IsNotNull(_root.Q("sheet-illness"), "a faixa da doença");
                yield return Open(_laura, "Vida");
                yield return Shot($"ficha-febre-vida-{w}", wrong);
                Assert.IsNotNull(_root.Q("sheet-family"));
                Assert.IsNotNull(_root.Q("sheet-story"));
                Assert.IsNull(_root.Q("sheet-illness"), "a doença é do Agora");
            }
            Screen(1600, 900);
            yield return Frames(6);
            _em.RemoveComponent<Illness>(_laura);
            yield return Both(_laura, "guarda", wrong);
            Assert.AreEqual(DisplayStyle.None, Get<Label>("_windowTitle").parent.resolvedStyle.display, "um cabeçalho só");
            yield return Open(_laura, "Agora");
            StringAssert.Contains("mineração +", TextOf("tool-Mine"), "a picareta com o que ela dá");
            StringAssert.Contains("corte +", TextOf("tool-Chop"));

            // Cada estado: resfriado, criança, aposentado, ferido, prefeitura, com companhia marcada, no posto.
            Put(_par, Colds.Cold(_em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds));
            Trade(_par, Profession.Carpenter, 1600);
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Station(PartKind.Workbench, banner + new int3(8, 0, 4));
            Mayors.Appoint(_em, IdOf(_par));
            yield return Both(_par, "resfriado", wrong);
            yield return Both(_people[4], "crianca", wrong);
            Assert.IsNull(_root.Q("nomear-prefeito"), "criança não governa");
            Trade(_people[8], Profession.Farmer, TradeLevels.MasterAt + 10);
            Hearth.Village.Villager old = _em.GetComponentData<Hearth.Village.Villager>(_people[8]);
            old.Retired = true;
            _em.SetComponentData(_people[8], old);
            yield return Both(_people[8], "aposentado", wrong);
            Bench("ferir quem=10");
            yield return Frames(4);
            Entity hurt = Entity.Null;
            foreach (Entity v in _people) if (_em.HasComponent<KnockedOut>(v)) hurt = v;
            Assert.AreNotEqual(Entity.Null, hurt, "alguém ferido");
            yield return Both(hurt, "ferido", wrong);

            // O mascote, e quem viaja.
            Entity owner = _people[11];
            float3 beside = _em.GetComponentData<VillagerBody>(owner).Position + new float3(1f, 0f, 0f);
            Entity rabbit = _em.CreateEntity(typeof(WildAnimal));
            _em.SetComponentData(rabbit, new WildAnimal { Kind = WildAnimalKind.Rabbit, Position = beside, WanderTarget = beside, Den = beside, Health = 8f, MaxHealth = 8f, NextDecision = double.MaxValue });
            Pets.Bond(_em, rabbit, owner, _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Day);
            yield return Both(owner, "mascote", wrong);
            Trade(_people[12], Profession.Cartographer, 250);
            Journeys.SetCompanion(_em, _people[13], true);
            yield return Both(_people[12], "cartografo", wrong);
            yield return Both(_people[13], "companhia", wrong);
            Bench("enviar expedicao");
            yield return Frames(6);
            Assert.IsTrue(_em.HasComponent<OnJourney>(_people[12]) || Journeys.PartyOf(_em, IdOf(_people[12])) != Entity.Null, "saiu em expedição");
            yield return Both(_people[12], "viagem", wrong);

            // A aba Ordens só existe para quem tem o que mandar, e a Magias só para os dois ofícios (MagiasTelas).
            yield return Open(_nina, "Agora");
            Assert.IsNull(_root.Q("sheet-tab-Ordens"), "sem ordens, sem a aba");
            Assert.IsNull(_root.Q("sheet-tab-Magias"), "nem a das magias");

            // A árvore de ofícios: um caminho fechado e um aberto.
            yield return Open(_nina, "Agora");
            Trade(_nina, Profession.Farmer, 140);
            Bench("dar item=Ladle n=1");
            foreach ((int w, int h) in new[] { (1600, 900), (1280, 720), (1920, 1080) })
            {
                Screen(w, h);
                yield return Frames(6);
                yield return Open(_nina, "Agora");
                yield return Press("ficha-trocar-oficio");
                Call("PickJob", Profession.Cook);
                yield return Frames(6);
                yield return ShotTree($"profissao-bloqueada-{w}", wrong);
                Assert.IsFalse(_root.Q<Button>("trocar-oficio").enabledSelf, "sem a experiência não troca");
            }
            Screen(1600, 900);
            Trade(_nina, Profession.Farmer, 200);
            Call("RenderWindow");
            yield return ShotTree("profissao-liberada-1600", wrong);
            foreach (Profession p in new[] { Profession.Smith, Profession.Knight, Profession.Worker, Profession.Farmer })
            {
                Call("PickJob", p);
                yield return ShotTree($"profissao-{p}-1600".ToLowerInvariant(), wrong);
            }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        /// <summary>A árvore se arrasta e se amplia: o que sai do quadro dela não conta como corte.</summary>
        IEnumerator ShotTree(string name, List<string> wrong)
        {
            yield return Frames(8);
            var found = new List<string>();
            // A janela se refaz sozinha de tempos em tempos: se a árvore for outra depois do quadro de
            // espera, esconde a nova e espera de novo (senão a conferência pegava a árvore à mostra).
            VisualElement tree = null;
            for (int i = 0; i < 10; i++)
            {
                VisualElement now = _root.Q("trade-tree");
                Assert.IsNotNull(now, "a árvore");
                if (now == tree) break;
                tree = now;
                tree.style.display = DisplayStyle.None;
                yield return null;
            }
            NothingCut(name, found);
            tree.style.display = DisplayStyle.Flex;
            yield return Frames(3);
            foreach (string f in found) Debug.Log("[telas] " + f);
            wrong.AddRange(found);
            yield return Capture(name);
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator Escolhas()
        {
            yield return Village(6);
            Trade(_laura, Profession.Farmer, 700);
            yield return Open(_laura, "Agora");

            // Os trabalhos e a milícia, marcados na ficha.
            bool haul = WorkRules.Own(_em.GetComponentData<Hearth.Village.Villager>(_laura), WorkKind.Haul);
            yield return Press("ficha-trabalho-" + WorkKind.Haul);
            Assert.AreNotEqual(haul, WorkRules.Own(_em.GetComponentData<Hearth.Village.Villager>(_laura), WorkKind.Haul), "a caixa muda o trabalho");
            bool served = Militia.Of(_em, _laura).Marked;
            yield return Press("ficha-trabalho-Milicia");
            Assert.AreNotEqual(served, Militia.Of(_em, _laura).Marked, "a caixa muda a milícia");

            // A rotina: a lista aberta não se perde quando a janela se refaz.
            yield return Press("ficha-rotina-comer");
            Assert.IsNotNull(_root.Q("ficha-rotina-lista"));
            Call("RenderWindow");
            yield return Frames(4);
            Assert.IsNotNull(_root.Q("ficha-rotina-lista"), "a lista continua aberta");
            yield return Capture("ficha-rotina-aberta");
            yield return Press("ficha-rotina-opcao-2");
            Assert.AreEqual(NeedsPolicy.Choices[1], _em.GetComponentData<VillagerPolicy>(_laura).EatBelow, 0.001f, "o limite só dela");
            Assert.IsNull(_root.Q("ficha-rotina-lista"), "escolhido, a lista fecha");
            yield return Press("ficha-rotina-comer");
            yield return Press("ficha-rotina-opcao-0");
            Assert.AreEqual(0f, _em.GetComponentData<VillagerPolicy>(_laura).EatBelow, 0.001f, "de novo como a vila");

            // A aba fica para a próxima pessoa; as setas passam de uma para outra.
            yield return Press("sheet-tab-Vida");
            Assert.IsNotNull(_root.Q("sheet-life"));
            yield return Press("resident-next");
            Assert.AreNotEqual(_laura, ColonyRenderSystem.Selected);
            Assert.IsNotNull(_root.Q("sheet-life"), "a aba Vida continua");
            yield return Press("resident-prev");
            Assert.AreEqual(_laura, ColonyRenderSystem.Selected);
            yield return Press("sheet-tab-Agora");

            // A prefeitura e a aposentadoria.
            yield return Press("nomear-prefeito");
            Assert.AreEqual(IdOf(_laura), Mayors.MayorId(_em));
            yield return Press("deixar-cargo");
            Assert.AreEqual(0, Mayors.MayorId(_em));

            // Trocar de ofício pela árvore, e voltar.
            Bench("dar item=Ladle n=1");
            yield return Press("ficha-trocar-oficio");
            Assert.IsNotNull(_root.Q("trade-tree"));
            yield return Press("arvore-voltar");
            Assert.IsNull(_root.Q("trade-tree"));
            yield return Press("ficha-trocar-oficio");
            Call("PickJob", Profession.Cook);
            yield return Frames(5);
            yield return Press("trocar-oficio");
            ProfessionRequest request = _em.GetComponentData<ProfessionRequest>(_laura);
            Assert.IsTrue(request.Pending);
            Assert.AreEqual(Profession.Cook, request.Wanted, "o pedido de troca");
            yield return Press("ficha-fechar");
            Assert.IsFalse(GameUI.Instance.WindowOpen, "o X da ficha fecha a janela");
            GameUI.Instance.SelectTab("Geral");
            yield return Frames(5);
            Assert.AreEqual(DisplayStyle.Flex, Get<Label>("_windowTitle").parent.resolvedStyle.display, "outra janela tem o cabeçalho comum");
        }
    }
}
