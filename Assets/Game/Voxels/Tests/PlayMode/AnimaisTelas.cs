using System.Collections;
using System.Collections.Generic;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-7, as telas da compra de animais no jogo de verdade: a vila que vende, a oferta com os motivos, a
    /// ficha do cercado vazio e com o que vem, o Travando, e os cliques que encomendam e mandam buscar.</summary>
    public class AnimaisTelas : TelasBase
    {
        static readonly (int W, int H)[] Sizes = { (1600, 900), (1280, 720), (1920, 1080) };

        Entity TownOf(TownKind kind)
        {
            Entity first = Entity.Null;
            TownKinds.Goods g = TownKinds.GoodsOf(kind);
            using var q = _em.CreateEntityQuery(typeof(Town));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Town t = _em.GetComponentData<Town>(e);
                if (t.Produces1 == g.P1 && t.Produces2 == g.P2) return e;
                if (first == Entity.Null) first = e;
            }
            Assert.AreNotEqual(Entity.Null, first, "uma vila vizinha");
            Town made = _em.GetComponentData<Town>(first);
            made.Produces1 = g.P1; made.Produces2 = g.P2;
            _em.SetComponentData(first, made);
            return first;
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator Telas()
        {
            yield return StartVillage();
            var wrong = new List<string>();
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Entity herders = TownOf(TownKind.Herders);

            // Ninguém conhecido: o cercado vazio diz o motivo, e não entra no Travando.
            Entity pasture = Pens.Found(_em, banner + new int3(8, 0, 8), new int2(8, 6), AnimalKind.Cattle);
            Assert.AreEqual(0, Pens.Count(_em, pasture));
            GameUI.Instance.OpenPen(pasture, banner + new int3(9, 0, 9));
            yield return Frames(6);
            StringAssert.Contains("ainda não são conhecidos", TextOf("cercado-a-caminho"));
            Assert.IsNull(_root.Q("cercado-comprar"));
            yield return Shot("animais-cercado-sem-vizinho-1600", wrong, scrolls: true);
            GameUI.Instance.CloseWindow();

            Bench("vila aldeoes=8 comida=60 tora=30 pedra=20");
            Bench("revelar");
            Town t = _em.GetComponentData<Town>(herders);
            t.Known = true;
            t.RequestItem = Item.Log; t.RequestCount = 4; t.RequestReward = 24; t.RequestUntil = double.MaxValue;
            t.NextTrader = double.MaxValue;
            Entity trader = _em.CreateEntity(typeof(TraderVisit), typeof(VillagerTask));
            _em.SetComponentData(trader, new TraderVisit { Town = herders, Arrived = true, LeaveAt = double.MaxValue });
            t.Trader = trader;
            _em.SetComponentData(herders, t);
            Entity colony = Colony.Ensure(_em);
            _em.SetComponentData(colony, new Treasury { Coins = 400 });
            Carts.Make(_em, Carts.ParkingSpot(_em));
            Entity sheep = Pens.Found(_em, banner + new int3(-16, 0, 8), new int2(6, 6), AnimalKind.Sheep);
            Pens.Add(_em, sheep, AnimalKind.Sheep, 1u);
            Pens.Add(_em, sheep, AnimalKind.Sheep, 2u);
            yield return Frames(10);

            foreach ((int w, int h) in Sizes)
            {
                Screen(w, h);
                yield return Frames(6);
                GameUI.Instance.OpenPen(pasture, banner + new int3(9, 0, 9));
                yield return Frames(6);
                yield return Shot($"animais-cercado-{w}", wrong, scrolls: true);
                yield return Press("cercado-comprar");
                Assert.IsNotNull(_root.Q("vizinhos-animais-lista"), "Comprar leva à vila que vende");
                yield return Shot($"animais-oferta-{w}", wrong, scrolls: true);
            }
            Screen(1600, 900);
            yield return Frames(6);

            // A linha na ficha da vila leva ao mesmo lugar.
            GameUI.Instance.CloseWindow();
            GameUI.Instance.SelectTab("Vizinhos");
            Set("_townChosen", herders);
            Call("RenderWindow");
            yield return Frames(6);
            yield return Shot("animais-vizinho-1600", wrong, scrolls: true);
            yield return Press("vizinhos-animais");

            // Duas ovelhas: a chance com o que há, a encomenda paga, e o que vem na ficha do cercado.
            StringAssert.Contains("50% de ter casal", TextOf("animal-chance-Sheep"));
            yield return Press("mais-Sheep");
            StringAssert.Contains("75% de ter casal", TextOf("animal-chance-Sheep"));
            int before = _em.GetComponentData<Treasury>(colony).Coins, price = AnimalTrade.Price(_em, herders, AnimalKind.Sheep);
            yield return Press("encomendar-Sheep");
            Assert.AreEqual(before - 2 * price, _em.GetComponentData<Treasury>(colony).Coins);
            Assert.AreEqual(2, _em.GetBuffer<AnimalOrder>(herders).Length);
            yield return Shot("animais-encomendado-1600", wrong, scrolls: true);

            // Dois pastos cheios de motivos: sem vaga, e sem moeda.
            yield return Press("mais-Sheep");
            Assert.IsFalse(_root.Q("encomendar-Sheep").enabledSelf);
            StringAssert.Contains("vaga", TextOf("encomendar-motivo-Sheep"));

            // A carroça busca o gado e leva o pedido.
            Assert.IsNotNull(_root.Q("levar-pedido-Cattle"), "o pedido pode ir na mesma viagem");
            yield return Press("buscar-Cattle");
            Assert.IsTrue(_em.GetComponentData<Town>(herders).OnRoad, "a carroça saiu");
            StringAssert.Contains("estrada", TextOf("buscar-motivo-Cattle"));
            yield return Shot("animais-buscando-1600", wrong, scrolls: true);
            GameUI.Instance.OpenPen(sheep, banner + new int3(-15, 0, 9));
            yield return Frames(6);
            StringAssert.Contains("A caminho", TextOf("cercado-a-caminho"));
            yield return Shot("animais-cercado-a-caminho-1600", wrong, scrolls: true);

            // Um animal amarrado sem cercado que o receba.
            Entity hen = AnimalRoad.Make(_em, AnimalKind.Hen, true, 0, (float3)banner + new float3(3.5f, 0f, 3.5f), new AnimalDelivery { Stage = DeliveryStage.Tied });
            GameUI.Instance.CloseWindow();
            GameUI.Instance.SelectTab("Travando");
            Call("RefreshStuck");
            Call("RenderWindow");
            yield return Frames(6);
            Assert.IsNotNull(_root.Q("travando-comprar"), "o cercado sem casal leva a quem vende");
            yield return Shot("animais-travando-1600", wrong, scrolls: true);
            GameUI.Instance.OpenAnimal(hen);
            yield return Frames(6);
            yield return Shot("animais-amarrada-1600", wrong, scrolls: true);
            _em.DestroyEntity(trader);
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }
    }
}
