using System.Collections;
using System.Collections.Generic;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Interface lotes 6 a 8, os menus sobre a barra (pranchas construir-*, colocar-*, colher e zonas-*) no jogo
    /// de verdade: as capturas nas três resoluções, sem texto cortado nem sobreposto, e o que cada escolha
    /// põe na mão. O mouse no mundo está em ZoneMouseTests.
    /// </summary>
    public class ObrasTelas : TelasBase
    {
        static readonly (int W, int H)[] Sizes = { (1600, 900), (1280, 720), (1920, 1080) };
        static ToolController Tools => ToolController.Instance;

        IEnumerator Menu(string kind)
        {
            Call("CloseSubmenu");
            Call("OpenSubmenu", kind);
            yield return Frames(4);
        }

        void Stocked()
        {
            Bench("vila aldeoes=8 comida=60 tora=30 pedra=24");
            foreach (string item in new[] { "Bed n=2", "Workbench n=1", "Chair n=1", "StoneBrick n=9", "Clay n=5", "Sapling n=9", "Herbs n=1" }) Bench("dar item=" + item);
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Construir()
        {
            yield return StartVillage();
            Stocked();
            yield return Frames(10);
            var wrong = new List<string>();
            foreach ((int w, int h) in Sizes)
            {
                Screen(w, h);
                yield return Frames(6);
                Call("ShowBuildTool", "comodo");
                yield return MenuShot($"construir-comodo-{w}", wrong);
                Call("ShowBuildTool", "janela");
                yield return MenuShot($"construir-janela-{w}", wrong);
            }
            Screen(1600, 900);
            yield return Frames(6);
            foreach (string key in new[] { "sobrado", "telhado", "porta", "fechar", "parede", "piso", "degraus", "blocos", "desmontar", "estrada", "rampa", "ponte", "passadico", "escada", "plantas" })
            {
                Call("ShowBuildTool", key);
                yield return MenuShot($"construir-{key}-1600", wrong);
            }

            // O que se escolhe vai para a ferramenta.
            yield return Press("construir-grupo-0");
            Assert.AreEqual(Tool.House, Tools.Current);
            Assert.AreEqual(1, Tools.HouseStoreys);
            yield return Press("construir-sobrado");
            Assert.AreEqual(2, Tools.HouseStoreys, "dois andares");
            yield return Press("construir-comodo");
            yield return Press("telhado-1");
            Assert.AreEqual(RoofStyle.Hip, Tools.HouseRoof);
            int tall = Tools.HouseWallHeight;
            yield return Press("altura-mais");
            Assert.AreEqual(tall + 1, Tools.HouseWallHeight);
            yield return Press("material-" + BlockIds.StoneBrick);
            Assert.AreEqual(BlockIds.StoneBrick, Tools.HouseWall);
            StringAssert.Contains("no estoque", TextOf("material-custo"));
            yield return Press("comodo-parte-1");
            yield return Press("material-" + BlockIds.Planks);
            Assert.AreEqual(BlockIds.Planks, Tools.FloorMaterial);
            yield return Press("comodo-parte-3");
            yield return MenuShot("construir-lados-1600", wrong);
            yield return Press("comodo-parte-0");

            // Um projeto em espera: a conta, e construir.
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            RoomSpec room = RoomSpec.Cottage(banner + new int3(8, 0, 8));
            ConstructionApi.Drafting = true;
            try { Assert.IsTrue(ConstructionApi.SubmitRoom(_em, room, out _).Ok); }
            finally { ConstructionApi.Drafting = false; }
            Call("RefreshBuildMenu");
            yield return MenuShot("construir-projeto-1600", wrong);
            Assert.IsNotNull(_root.Q("projeto-construir"));
            Call("Fold", "construir");
            yield return MenuShot("construir-recolhido-1600", wrong);
            Assert.IsNotNull(_root.Q("projeto-construir"), "recolhido, o projeto continua à mão");
            yield return Press("menu-abrir");
            Assert.IsNotNull(_root.Q("construction-menu"), "Opções abre o menu de novo");
            yield return Press("projeto-construir");
            Assert.AreEqual(0, ConstructionApi.Drafts(_em, new Dictionary<Item, int>()));

            // Fechar larga o painel, e a próxima abertura vem inteira.
            Call("Fold", "construir");
            yield return Frames(4);
            yield return Press("menu-largar");
            Assert.AreEqual(Tool.Select, Tools.Current);
            yield return Menu("construir");
            Assert.IsNotNull(_root.Q("construction-menu"));
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Colocar()
        {
            yield return StartVillage();
            Stocked();
            yield return Frames(10);
            var wrong = new List<string>();
            foreach ((int w, int h) in Sizes)
            {
                Screen(w, h);
                yield return Frames(6);
                Set("_placeCat", 0);
                yield return Menu("colocar");
                yield return MenuShot($"colocar-oficinas-{w}", wrong);
                Set("_placeCat", 2);
                yield return Menu("colocar");
                yield return MenuShot($"colocar-criacao-{w}", wrong);
            }
            Screen(1600, 900);
            yield return Frames(6);
            for (int c = 0; c < PlaceCatalog.Categories.Length; c++)
            {
                yield return Menu("colocar");
                yield return Press("colocar-grupo-" + c);
                foreach (PartKind kind in PlaceCatalog.Shown(_em, c)) Assert.IsNotNull(_root.Q("place-" + kind), $"{kind} no grupo {PlaceCatalog.Categories[c]}");
                yield return MenuShot($"colocar-{c}-1600", wrong);
            }

            // Uma peça escolhida recolhe o menu, com o custo, o que falta e as teclas.
            yield return Press("colocar-grupo-0");
            yield return Press("place-" + PartKind.Forge);
            Assert.AreEqual(Tool.Place, Tools.Current);
            Assert.AreEqual(PartKind.Forge, Tools.PlaceKind);
            Assert.IsNull(_root.Q("colocar-menu"), "o mundo fica livre");
            yield return MenuShot("colocar-forja-na-mao-1600", wrong);
            StringAssert.Contains("Falta", TextOf("place-card"));
            Assert.IsNotNull(_root.Q("colocar-como-fazer"));
            yield return Press("menu-abrir");
            yield return MenuShot("colocar-aberto-com-peca-1600", wrong);
            yield return Press("colocar-grupo-2");
            yield return Press("place-" + PartKind.Fence);
            yield return MenuShot("colocar-cerca-na-mao-1600", wrong);
            StringAssert.Contains("cercado retangular", TextOf("place-card"));
            yield return Press("menu-abrir");
            yield return Press("place-" + PartKind.Gate);
            yield return Press("madeira-ancestral");
            Assert.IsTrue(PartStyles.IsAncient(PartKind.Gate, Tools.StyleInHand));
            yield return MenuShot("colocar-portao-ancestral-1600", wrong);
            yield return Press("madeira-comum");
            yield return Press("menu-abrir");
            yield return Press("colocar-grupo-" + PlaceCatalog.Furniture);
            yield return Press("place-" + PartKind.Bed);
            yield return Press("modelo-2");
            Assert.AreEqual(PartStyles.Fine, Tools.PlaceStyle, "a cama fina");
            yield return MenuShot("colocar-cama-fina-1600", wrong);

            // A busca acha sem acento, em todas as categorias.
            yield return Press("menu-abrir");
            Set("_placeSearch", "fundicao");
            Call("OpenSubmenu", "colocar");
            yield return MenuShot("colocar-busca-1600", wrong);
            Assert.IsNotNull(_root.Q("place-" + PartKind.Smelter));
            Set("_placeSearch", "zzz");
            Call("OpenSubmenu", "colocar");
            yield return MenuShot("colocar-busca-vazia-1600", wrong);
            Set("_placeSearch", "");

            // Largada a ferramenta, a faixa recolhida some sozinha.
            yield return Menu("colocar");
            yield return Press("place-" + PartKind.Chair);
            Tools.SetTool(Tool.Select);
            for (int i = 0; i < 120 && _root.Q("menu-recolhido") != null && GameUI.Instance.PainelDoMenu.resolvedStyle.display == DisplayStyle.Flex; i++) yield return null;
            Assert.AreEqual(DisplayStyle.None, GameUI.Instance.PainelDoMenu.resolvedStyle.display);
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Zonas()
        {
            yield return StartVillage();
            Stocked();
            yield return Frames(10);
            var wrong = new List<string>();
            foreach ((int w, int h) in Sizes)
            {
                Screen(w, h);
                yield return Frames(6);
                Tools.SetTool(Tool.Chop);
                yield return Menu("colher");
                yield return MenuShot($"colher-{w}", wrong);
                foreach ((string zone, Tool tool) in new[] { ("estoque", Tool.Stockpile), ("campo", Tool.Field), ("galinheiro", Tool.Coop), ("caca", Tool.HuntingArea) })
                {
                    Tools.SetTool(tool);
                    yield return Menu("zonas");
                    yield return MenuShot($"zonas-{zone}-{w}", wrong);
                }
                foreach (AnimalKind kind in new[] { AnimalKind.Sheep, AnimalKind.Cattle })
                {
                    Tools.PastureKind = kind;
                    Tools.SetTool(Tool.Pasture);
                    yield return Menu("zonas");
                    yield return MenuShot($"zonas-{(kind == AnimalKind.Cattle ? "gado" : "ovelhas")}-{w}", wrong);
                }
            }
            Screen(1600, 900);
            yield return Frames(6);

            // As escolhas: a ferramenta, a cultura, o tipo do estoque, ovelhas ou gado.
            yield return Menu("zonas");
            yield return Press("zona-campo");
            Assert.AreEqual(Tool.Field, Tools.Current);
            yield return Press("cultura-" + Crop.Corn);
            Assert.AreEqual(Crop.Corn, Tools.FieldCrop);
            yield return Press("zona-estoque");
            yield return Press("estoque-de-" + ItemKind.Food);
            Assert.AreEqual(ItemKind.Food, Tools.StockKind);
            yield return Press("estoque-de-tudo");
            Assert.IsNull(Tools.StockKind);
            yield return Press("zona-pasto");
            yield return Press("pasto-" + AnimalKind.Sheep);
            Assert.AreEqual(AnimalKind.Sheep, Tools.PastureKind);
            StringAssert.Contains("Começa vazio", TextOf("pasto-comeco"));
            StringAssert.Contains("32", TextOf("pasto-capacidade"), "16 × 16 a 8 por ovelha");
            yield return Press("pasto-" + AnimalKind.Cattle);
            Assert.AreEqual(AnimalKind.Cattle, Tools.PastureKind);
            StringAssert.Contains("21", TextOf("pasto-capacidade"), "16 × 16 a 12 por cabeça");

            // A caça: marcada, poupar as fêmeas fica ao redesenhar, e remover.
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Entity colony = Colony.Ensure(_em);
            _em.AddComponentData(colony, new HuntingArea { Min = banner + new int3(10, 0, 10), Max = banner + new int3(30, 0, 30) });
            yield return Press("zona-caca");
            yield return Press("caca-poupar");
            Assert.IsTrue(_em.GetComponentData<HuntingArea>(colony).SpareFemales);
            yield return MenuShot("zonas-caca-marcada-1600", wrong);
            yield return Press("caca-remover");
            Assert.IsFalse(_em.HasComponent<HuntingArea>(colony));

            // Fechado o menu, o cartão de cima vai junto; os cartões da esquerda voltam.
            Call("CloseSubmenu");
            yield return Frames(20);
            Assert.AreEqual(0, _root.Q("menu-acima").childCount);
            Assert.IsFalse(GameUI.Instance.Tucked(_root.Q("avisos")));
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }
    }
}
