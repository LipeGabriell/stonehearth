using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// EXTRA-8, na ficha da carroça (a mesma do grupo): o estado, o que a viagem gasta e com quanto ela
    /// chega, o limite da manutenção, consertar agora, o eixo de bronze, mandar assim mesmo; e, quebrada na
    /// estrada, as três ordens com o que cada uma custa.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>A carroça sob o mouse no mundo, ou Null.</summary>
        public static Entity CartUnder(EntityManager em, Ray ray)
        {
            const float Raio = 1.1f;
            foreach (Entity e in Carts.All(em))
            {
                Vector3 centro = (Vector3)VillagerBody.Centre(em.GetComponentData<Cart>(e).Cell) + Vector3.up * 0.9f;
                float longe = Vector3.Dot(centro - ray.origin, ray.direction);
                if (longe > 0f && (ray.GetPoint(longe) - centro).sqrMagnitude <= Raio * Raio) return e;
            }
            return Entity.Null;
        }

        /// <summary>A ficha de uma carroça: a do grupo, se está em viagem.</summary>
        public void AbrirCarroca(Entity carroca)
        {
            if (carroca == Entity.Null || !Em.Exists(carroca) || !Em.HasComponent<Cart>(carroca)) return;
            Entity grupo = Em.GetComponentData<Cart>(carroca).Group;
            AbrirGrupo(grupo != Entity.Null && Em.Exists(grupo) && Em.HasComponent<TravelGroup>(grupo) ? grupo : carroca);
        }

        static Color CorDoEstado(in Cart c)
        {
            float s = CartCare.State(c);
            return c.Broken || s < CartWear.FragileAt ? Cozy.Telha : s < CartWear.WornAt ? Cozy.Ambar : Cozy.Broto;
        }

        /// <summary>A barra do estado e, na estrada, a conta da viagem; as marcas dela (frágil, remendada) vão nas etiquetas de cima.</summary>
        void EstadoDaCarroca(VisualElement corpo, VisualElement etiquetas, Entity carroca, Entity grupo)
        {
            EntityManager em = Em;
            Cart c = em.GetComponentData<Cart>(carroca);
            var linha = Cozy.Row(0);
            linha.name = "carroca-estado";
            linha.style.marginTop = 4;
            linha.style.marginBottom = 4;
            Label nome = Cozy.Txt("Estado", 14f, Cozy.Creme);
            nome.style.width = 62;
            linha.Add(nome);
            linha.Add(Cozy.Meter(CartCare.State(c) / 100f, CorDoEstado(c), 14f));
            Label valor = Cozy.Txt(CartCare.Shown(c).ToString(), 15f, CorDoEstado(c));
            valor.style.width = 34;
            valor.style.unityTextAlign = TextAnchor.MiddleRight;
            linha.Add(valor);
            linha.tooltip = $"Abaixo de {CartWear.WornAt:0} anda 10% mais devagar; abaixo de {CartWear.FragileAt:0}, 25%. Quebra em 0.";
            linha.pickingMode = PickingMode.Position;
            corpo.Add(linha);
            void Marca(string texto, Cozy.ChipKind tipo)
            {
                VisualElement m = Cozy.Chip(texto, tipo);
                m.style.marginRight = 6;
                m.style.marginBottom = 6;
                etiquetas.Add(m);
            }
            if (CartCare.Fragile(c)) Marca("frágil", Cozy.ChipKind.Bad);
            else if (!c.Broken && CartCare.State(c) < CartWear.WornAt) Marca("gasta", Cozy.ChipKind.Honey);
            if (c.Patched) Marca("remendada", Cozy.ChipKind.Bad);
            if (c.Bronze) Marca("eixo de bronze", Cozy.ChipKind.Info);
            if (grupo == Entity.Null || c.Broken) return;
            TravelSystem viagem = TravelSys();
            if (viagem == null || em.GetComponentData<TravelGroup>(grupo).State == TravelState.Planning) return;
            TravelSystem.WearTrip conta = viagem.WearLeft(grupo);
            float gasta = conta.Spend + conta.Back, resta = CartCare.State(c) - gasta;
            string texto = conta.BreakAt >= 0 ? $"gasta {Mathf.CeilToInt(gasta)} · quebra daqui a {Mathf.RoundToInt(conta.BreakBlocks)} blocos"
                : resta <= 0f ? $"gasta {Mathf.CeilToInt(gasta)} · quebra na volta" : $"gasta {Mathf.CeilToInt(gasta)} · chega com {Mathf.RoundToInt(resta)}";
            Label l = Cozy.Txt(texto, 14f, resta <= 0f ? Cozy.Telha : Cozy.CremeSuave);
            l.name = "carroca-conta";
            l.style.marginBottom = 6;
            corpo.Add(l);
            if (!PiorTrecho(grupo, out int de, out int _)) return;
            int3 pior = em.GetBuffer<TravelStep>(grupo, true)[de].Cell;
            Button estrada = Cozy.Btn("Estrada no pior trecho", () =>
            {
                if (WindowOpen) CloseWindow();
                Rig?.ToSurface();
                LevarCamera(pior.xz);
                PickTool(Tool.Road);
            }, Cozy.BtnKind.Secondary, small: true);
            estrada.name = "carroca-estrada";
            estrada.style.alignSelf = Align.FlexStart;
            estrada.style.marginBottom = 6;
            corpo.Add(estrada);
        }

        /// <summary>O trecho de TrechoPior passos à frente que mais gasta; falso quando nada gasta mais que chão plano.</summary>
        static bool PiorTrecho(Entity grupo, out int de, out int ate)
        {
            de = ate = 0;
            EntityManager em = Em;
            if (!em.HasBuffer<CartPace>(grupo)) return false;
            DynamicBuffer<CartPace> passo = em.GetBuffer<CartPace>(grupo, true);
            int inicio = math.max(0, (int)em.GetComponentData<TravelGroup>(grupo).Progress);
            float pior = CartWear.WearGround * TrechoPior * 1.2f;
            for (int i = inicio; i + TrechoPior < passo.Length; i += TrechoPior / 4)
            {
                float gasta = passo[i + TrechoPior].Before - passo[i].Before;
                if (gasta <= pior) continue;
                pior = gasta;
                de = i;
                ate = i + TrechoPior;
            }
            return ate > 0;
        }
        const int TrechoPior = 24;

        /// <summary>A manutenção: o limite, consertar agora, o eixo e, sem estado para a viagem, mandar assim mesmo.</summary>
        void ManutencaoDaCarroca(VisualElement corpo, Entity carroca, System.Action refazer)
        {
            EntityManager em = Em;
            Cart c = em.GetComponentData<Cart>(carroca);
            Entity lugar = CartCare.PlaceOf(em, carroca);
            bool engenheiro = lugar != Entity.Null && CartCare.EngineerAt(em, lugar);
            if (CartCare.MustMend(c))
            {
                Label falta = Cozy.Txt($"A viagem gasta {Mathf.CeilToInt(c.Need)} e ela tem {CartCare.Shown(c)}", 14f, Cozy.Telha, wrap: true);
                falta.name = "carroca-falta";
                falta.style.marginBottom = 6;
                corpo.Add(falta);
            }
            if (c.Hold == CartHold.NeedsMending && CartCare.State(c) < c.Need || c.Anyway)
                Ordem(corpo, "carroca-assim-mesmo", c.Anyway ? "Vai assim mesmo" : "Mandar assim mesmo", "ela quebra na estrada", null, () => { CartCare.GoAnyway(Em, carroca, !Em.GetComponentData<Cart>(carroca).Anyway); refazer(); }, c.Anyway, ruim: true);
            if (lugar != Entity.Null && !engenheiro)
            {
                VisualElement sem = Cozy.Chip("sem Engenheiro em " + Settlements.Name(em, lugar), Cozy.ChipKind.Alarm);
                sem.style.alignSelf = Align.FlexStart;
                sem.style.marginBottom = 6;
                corpo.Add(sem);
            }
            var limite = Cozy.Row(0);
            limite.name = "carroca-limite";
            limite.style.marginBottom = 6;
            Label nome = Cozy.Txt("Consertar abaixo de", 14f, Cozy.Creme);
            nome.style.flexGrow = 1;
            limite.Add(nome);
            void Mudar(int passo)
            {
                Cart agora = Em.GetComponentData<Cart>(carroca);
                agora.Keep = (byte)math.clamp(agora.Keep + passo, CartWear.KeepLeast, CartWear.KeepMost);
                Em.SetComponentData(carroca, agora);
                refazer();
            }
            Button menos = Cozy.Btn("", () => Mudar(-CartWear.KeepStep), Cozy.BtnKind.Secondary, small: true), mais = Cozy.Btn("", () => Mudar(CartWear.KeepStep), Cozy.BtnKind.Secondary, small: true);
            menos.name = "carroca-limite-menos";
            mais.name = "carroca-limite-mais";
            menos.Add(Sinal(false));
            mais.Add(Sinal(true));
            limite.Add(menos);
            Label valor = Cozy.Txt(c.Keep == 0 ? "nunca" : c.Keep.ToString(), 15f, Cozy.Mel);
            valor.style.width = 52;
            valor.style.unityTextAlign = TextAnchor.MiddleCenter;
            limite.Add(valor);
            limite.Add(mais);
            corpo.Add(limite);

            CartMend conta = CartCare.Bill(c);
            string custo = Quantos(math.max(1, conta.Logs), "tora", "toras") + (conta.Iron > 0 ? " · 1 barra de ferro" : "");
            bool ja = c.MendNow || em.HasComponent<CartMend>(carroca);
            Ordem(corpo, "carroca-consertar", ja ? "Na fila do Engenheiro" : "Consertar agora", custo, lugar == Entity.Null ? "fora de um assentamento" : !engenheiro ? "sem Engenheiro" : c.Worn < 0.5f && !c.Patched ? "está em 100" : null, () =>
            {
                Cart agora = Em.GetComponentData<Cart>(carroca);
                agora.MendNow = !agora.MendNow;
                Em.SetComponentData(carroca, agora);
                refazer();
            }, ja);
            if (!c.Bronze)
                Ordem(corpo, "carroca-bronze", c.WantsBronze ? "Eixo de bronze pedido" : "Eixo de bronze", $"{Quantos(CartWear.BronzeBars, "barra de bronze", "barras de bronze")} · gasta {Mathf.RoundToInt((1f - CartWear.BronzeWear) * 100f)}% menos",
                    lugar == Entity.Null ? "fora de um assentamento" : !engenheiro ? "sem Engenheiro" : !c.WantsBronze && Settlements.Stock(em, lugar).Get(Item.BronzeBar) < CartWear.BronzeBars ? "falta barra de bronze" : null, () =>
                {
                    Cart agora = Em.GetComponentData<Cart>(carroca);
                    agora.WantsBronze = !agora.WantsBronze;
                    Em.SetComponentData(carroca, agora);
                    refazer();
                }, c.WantsBronze);
        }

        /// <summary>As três ordens da que quebrou na estrada.</summary>
        void OrdensDaQuebrada(VisualElement corpo, Entity carroca, System.Action refazer)
        {
            EntityManager em = Em;
            Cart c = em.GetComponentData<Cart>(carroca);
            int3 estandarte = Carts.ParkingSpot(em);
            float horas = math.distance((float3)estandarte, (float3)c.Cell) * 1.25f / VillagerRules.WalkSpeed / (WorldTime.DayLength / 24f);
            Entity ajuda = CartCare.HelpOnTheWay(em, carroca);
            string aCaminho = CartCare.BlockText(CartOrderBlock.OnTheWay);
            CartOrderBlock conserto = CartCare.MenderBlocked(em, carroca), carga = CartCare.FetchBlocked(em, carroca, out _);
            Ordem(corpo, "quebrada-conserto", "Mandar conserto", $"Engenheiro · {CartCare.FieldLogsFor(c)} toras · 1 barra de ferro · cerca de {MapPins.HoursText(horas)}", ajuda != Entity.Null ? aCaminho : CartCare.BlockText(conserto), () =>
            {
                if (!CartCare.SendMender(Em, carroca, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + ".";
                refazer();
            });
            Ordem(corpo, "quebrada-carga", "Buscar a carga", $"outra carroça · {Quantos(c.SeenPiles, "pilha", "pilhas")}", ajuda != Entity.Null ? aCaminho : CartCare.BlockText(carga), () =>
            {
                if (!CartCare.SendForLoad(Em, carroca, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + why + ".";
                refazer();
            });
            bool gente = c.Group != Entity.Null && em.Exists(c.Group);
            Ordem(corpo, "quebrada-largar", "Largar", $"voltam a pé · {(c.SeenPiles == 1 ? "1 pilha fica" : $"{c.SeenPiles} pilhas ficam")}", gente ? null : CartCare.BlockText(CartOrderBlock.NobodyThere), () => { CartCare.Abandon(Em, carroca); refazer(); }, ruim: true);
        }

        /// <summary>Uma ordem: o botão, e ao lado o que custa, ou por que não dá.</summary>
        void Ordem(VisualElement corpo, string id, string nome, string custo, string bloqueio, System.Action dar, bool ligada = false, bool ruim = false)
        {
            var linha = Cozy.Row(0);
            linha.style.marginBottom = 6;
            Button b = Cozy.Btn(nome, dar, ligada ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary);
            b.name = id;
            b.style.width = 196;
            b.SetEnabled(bloqueio == null);
            if (bloqueio != null) b.style.opacity = 0.6f;
            linha.Add(b);
            Label l = Cozy.Txt(bloqueio ?? custo, 13f, bloqueio != null || ruim ? Cozy.Telha : Cozy.CremeSuave, wrap: true);
            l.style.flexGrow = 1;
            l.style.flexShrink = 1;
            l.style.marginLeft = 10;
            linha.Add(l);
            corpo.Add(linha);
        }

        /// <summary>"quebrada há 3 dias", "quebrada há 5 h".</summary>
        string QuebradaHa(double desde)
        {
            double dias = (Agora - desde) / WorldTime.DayLength;
            if (dias >= 1.0) return "quebrada há " + Quantos((int)dias, "dia", "dias");
            string horas = MapPins.HoursText((float)(dias * 24.0));
            return horas == null || dias * 24.0 < 0.5 ? "quebrada agora" : "quebrada há " + horas;
        }
    }
}
