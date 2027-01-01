using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// EXTRA-4, a ficha do grupo que está fora (padrão Atacar-Fora-A e Carroca-A, com as peças do guia): quem
    /// vai e a vida de cada um, o caminho andado, as horas, a carga da carroça e, em luta, os dois lados. No
    /// pé, Seguir e Chamar de volta, com o que se perde escrito antes do clique; chamar abre, no mesmo lugar,
    /// as escolhas que couberem: largar a luta ou não, e o caminho da volta. A carroça parada fora usa a mesma
    /// ficha, com o motivo e as pilhas que ficaram nela.
    /// </summary>
    public partial class GameUI
    {
        Entity _grupo;
        VisualElement _grupoFicha, _grupoPe;
        ScrollView _grupoCorpo;
        Label _grupoTitulo;
        bool _grupoPreso;

        /// <summary>O grupo cujas escolhas de volta estão abertas, e o que está marcado nelas.</summary>
        Entity _chamando;
        bool _voltaRapida, _voltaJa;
        readonly TravelSystem.WayHome _volta = new TravelSystem.WayHome();
        RouteAnswer _voltaResposta;

        Entity _seguindoGrupo;
        System.Func<Vector3?> _seguirGrupo;

        /// <summary>O grupo aberto na ficha ou no cartão do mapa: a rota dele fica à mostra.</summary>
        Entity GrupoDestacado => _grupo != Entity.Null ? _grupo : MapaGrandeAberto && _mapaEscolha.HasValue && _mapaEscolha.Value.Kind == PinKind.Group ? _mapaEscolha.Value.Target : Entity.Null;

        // ------------------------------------------------------------------ abrir e fechar

        /// <summary>Abre a ficha de um grupo em viagem ou de uma carroça parada; com chamar, já nas escolhas da volta.</summary>
        public void AbrirGrupo(Entity alvo, bool chamar = false)
        {
            if (alvo == Entity.Null || !Em.Exists(alvo) || (!Em.HasComponent<TravelGroup>(alvo) && !Em.HasComponent<Cart>(alvo))) return;
            if (WindowOpen) CloseWindow();
            CloseSubmenu();
            FecharGrupo();
            _grupo = alvo;
            _grupoFicha = Cozy.FichaLateral("", null, () => FecharGrupo(), out _grupoCorpo, out _grupoTitulo);
            _grupoFicha.name = "grupo-ficha";
            // Da altura do que tem dentro, entre o alto da tela (ou o minimapa) e a barra.
            _grupoFicha.style.bottom = StyleKeyword.Auto;
            _grupoCorpo.style.flexGrow = 0;
            _grupoPe = Cozy.Column();
            _grupoPe.style.flexShrink = 0;
            _grupoPe.style.paddingLeft = _grupoPe.style.paddingRight = Cozy.PaddingJanela;
            _grupoPe.style.paddingTop = 8;
            _grupoPe.style.paddingBottom = 10;
            _grupoPe.style.backgroundColor = Cozy.CabecalhoFundo;
            _grupoPe.style.borderTopWidth = 2;
            _grupoPe.style.borderTopColor = Cozy.Linha;
            _grupoFicha.Add(_grupoPe);
            // Enquanto o mouse está apertado nela, a ficha não é refeita (o clique cai no que se vê).
            _grupoFicha.RegisterCallback<PointerDownEvent>(_ => _grupoPreso = true, TrickleDown.TrickleDown);
            _grupoFicha.RegisterCallback<PointerUpEvent>(_ => _grupoPreso = false, TrickleDown.TrickleDown);
            _grupoFicha.RegisterCallback<PointerLeaveEvent>(_ => _grupoPreso = false);
            _hud.Insert(_hud.IndexOf(_window), _grupoFicha);
            Sounds.Ui("open", 0.35f);
            if (chamar && Em.HasComponent<TravelGroup>(alvo)) ChamarDeVolta(alvo);
            RefreshGrupo();
            LugarDoMinimapa();
        }

        bool FecharGrupo()
        {
            if (_grupoFicha == null) return false;
            _grupoFicha.RemoveFromHierarchy();
            _grupoFicha = _grupoPe = null;
            _grupoCorpo = null;
            _grupo = Entity.Null;
            _grupoPreso = false;
            LargarEscolhas();
            _miniTraco?.MarkDirtyRepaint();
            LugarDoMinimapa();
            return true;
        }

        void LargarEscolhas()
        {
            _chamando = Entity.Null;
            _voltaRapida = _voltaJa = false;
            TravelSys()?.DropWayHome();
        }

        /// <summary>A cada releitura dos pinos: a ficha em dia; o grupo que acabou fecha a dele (a carroça que
        /// ganhou condutor passa a ser a do grupo).</summary>
        void RefreshGrupo()
        {
            EntityManager em = Em;
            if (_seguirGrupo != null && Rig != null && Rig.Follow != _seguirGrupo) { _seguirGrupo = null; _seguindoGrupo = Entity.Null; } // a câmera foi mexida
            if (_chamando != Entity.Null && (!em.Exists(_chamando) || !em.HasComponent<TravelGroup>(_chamando))) LargarEscolhas();
            if (_grupoFicha == null) return;
            if (em.Exists(_grupo) && em.HasComponent<Cart>(_grupo) && em.GetComponentData<Cart>(_grupo).Group is Entity levada && levada != Entity.Null && em.Exists(levada)) _grupo = levada;
            if (!em.Exists(_grupo) || (!em.HasComponent<TravelGroup>(_grupo) && !em.HasComponent<Cart>(_grupo))) { FecharGrupo(); return; }
            _grupoFicha.style.display = WindowOpen || _wayLayer != null ? DisplayStyle.None : DisplayStyle.Flex;
            if (_grupoPreso) return;
            float altura = _hud.layout.height;
            if (!float.IsNaN(altura) && altura > 0f) _grupoFicha.style.maxHeight = Mathf.Max(200f, altura - _grupoFicha.style.top.value.value - BaseLivre);
            _grupoTitulo.text = TituloDoGrupo(_grupo);
            VisualElement icone = _grupoTitulo.parent[0];
            icone.Clear();
            MapPin marca = em.HasComponent<Cart>(_grupo) ? MapPins.CartPin(em, _grupo) : MapPins.GroupPin(em, _grupo, Agora);
            icone.Add(DesenhoDaMarca(marca, 36f));
            Vector2 rolagem = _grupoCorpo.scrollOffset;
            _grupoCorpo.Clear();
            System.Action refazer = () => { _grupoPreso = false; RefreshGrupo(); };
            ConteudoDoGrupo(_grupoCorpo, _grupo, refazer);
            _grupoCorpo.scrollOffset = rolagem;
            _grupoPe.Clear();
            RodapeDoGrupo(_grupoPe, _grupo, refazer);
        }

        static double Agora => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

        string TituloDoGrupo(Entity alvo)
        {
            EntityManager em = Em;
            if (em.HasComponent<Cart>(alvo)) return em.GetComponentData<Cart>(alvo).Broken ? "Carroça quebrada" : CartCare.PlaceOf(em, alvo) != Entity.Null ? "Carroça " + em.GetComponentData<Cart>(alvo).Id : "Carroça parada";
            TravelGroup t = em.GetComponentData<TravelGroup>(alvo);
            return MapPins.TaskOf(em, alvo, t) switch
            {
                PinTask.Cart => "Carroça", PinTask.Expedition => "Expedição", PinTask.Works => "Frente de obra", PinTask.Assault => "Grupo de ataque",
                PinTask.Help => "Ajuda", PinTask.Rescue => "Socorro", PinTask.Embassy => "Emissário", PinTask.Tribute => "Tributo", PinTask.Move => "Mudança",
                PinTask.Home => "Grupo de volta", PinTask.Mend => "Conserto na estrada", _ => "Grupo",
            };
        }

        // ------------------------------------------------------------------ o que ela mostra

        void ConteudoDoGrupo(VisualElement corpo, Entity alvo, System.Action refazer)
        {
            if (Em.HasComponent<Cart>(alvo)) { ConteudoDaCarroca(corpo, alvo, refazer); return; }
            EntityManager em = Em;
            TravelGroup t = em.GetComponentData<TravelGroup>(alvo);
            MapPin marca = MapPins.GroupPin(em, alvo, Agora);

            var estado = Cozy.Row(0);
            estado.style.flexWrap = Wrap.Wrap;
            void Etiqueta(VisualElement e) { e.style.marginRight = 6; e.style.marginBottom = 6; estado.Add(e); }
            bool mal = marca.State is PinState.Fighting or PinState.Stopped;
            VisualElement palavra = Cozy.Chip(MapPins.StateName(marca.State, marca.Stop), mal ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Honey);
            palavra.name = "grupo-estado";
            Etiqueta(palavra);
            string horas = marca.Stop == PinStop.Broken || marca.State is PinState.Planning or PinState.Exploring or PinState.Working ? null : MapPins.HoursText(marca.Hours);
            if (horas != null) Etiqueta(Cozy.Chip(horas, Cozy.ChipKind.Plain, "icons/hourglass"));
            if (em.HasBuffer<TravelVia>(alvo) && em.GetBuffer<TravelVia>(alvo).Length > 0)
            {
                int pontos = em.GetBuffer<TravelVia>(alvo).Length, passados = Routes.Passed(em, alvo);
                Etiqueta(Cozy.Chip(passados < pontos ? $"ponto {passados + 1} de {pontos}" : $"{Quantos(pontos, "ponto", "pontos")} para trás", Cozy.ChipKind.Plain));
            }
            if (Ambushes.RouteKnown(em, em.GetBuffer<TravelStep>(alvo))) Etiqueta(Cozy.Chip("trecho conhecido", Cozy.ChipKind.Bad));
            corpo.Add(estado);
            Entity levada = em.HasComponent<TravelCart>(alvo) ? em.GetComponentData<TravelCart>(alvo).Cart : Entity.Null;
            if (levada != Entity.Null && em.Exists(levada) && em.HasComponent<Cart>(levada))
            {
                // EXTRA-8: o estado dela; quebrada, as ordens.
                EstadoDaCarroca(corpo, estado, levada, alvo);
                if (em.GetComponentData<Cart>(levada).Broken) OrdensDaQuebrada(corpo, levada, refazer);
            }
            // Chamando de volta, as escolhas vêm antes de tudo (o pé só confirma): com o minimapa em cima, a ficha é baixa.
            bool chamando = _chamando == alvo && Recalls.Blocked(em, alvo) == RecallBlock.None;
            if (chamando) EscolhasDaVolta(corpo, alvo, refazer);

            // De onde, quanto andou, para onde.
            var caminho = Cozy.Row(0);
            caminho.style.marginBottom = 10;
            Label de = Cozy.Txt(NomeDoLugar(t.From), 14f, Cozy.Creme), ate = Cozy.Txt(NomeDoDestino(t), 14f, Cozy.Creme);
            foreach (Label l in new[] { de, ate }) { l.style.flexShrink = 1; l.style.overflow = Overflow.Hidden; l.style.textOverflow = TextOverflow.Ellipsis; }
            VisualElement barra = Cozy.Meter(Travel.Fraction(em, alvo), mal ? Cozy.Telha : Cozy.Mel, 14f);
            barra.style.marginLeft = barra.style.marginRight = 8;
            caminho.Add(de);
            caminho.Add(barra);
            caminho.Add(ate);
            corpo.Add(caminho);

            if (t.State == TravelState.Meeting && !chamando) LadosDaLuta(corpo, alvo);

            // Quem vai.
            Entity condutor = em.HasComponent<TravelCart>(alvo) ? em.GetComponentData<TravelCart>(alvo).Driver : Entity.Null;
            var gente = new List<Entity>();
            foreach (TravelMember m in em.GetBuffer<TravelMember>(alvo, true)) if (em.Exists(m.Member) && em.HasComponent<Villager>(m.Member)) gente.Add(m.Member);
            gente.Sort((a, b) => (b == condutor).CompareTo(a == condutor));
            for (int i = 0; i < gente.Count; i++)
            {
                Entity v = gente[i];
                Villager quem = em.GetComponentData<Villager>(v);
                bool caido = em.HasComponent<KnockedOut>(v);
                float vida = em.GetComponentData<VillagerNeeds>(v).Health;
                VisualElement linha = Cozy.ListRow(i == 0, 46f);
                linha.style.paddingLeft = linha.style.paddingRight = 0;
                linha.Add(Portraits.Element(quem.VisualLook, quem.Profession, 34f));
                var nome = Cozy.Column();
                nome.style.marginLeft = 10;
                nome.style.flexGrow = 1;
                nome.style.flexShrink = 1;
                nome.Add(Cozy.Txt(quem.Name.ToString(), 15f, Cozy.Creme));
                nome.Add(Cozy.Txt(v == condutor ? "Conduz a carroça" : Professions.Name(quem.Profession), 13f, Cozy.CremeSuave));
                linha.Add(nome);
                if (caido) linha.Add(Cozy.Chip("caído", Cozy.ChipKind.Alarm));
                else
                {
                    VisualElement medidor = Cozy.Meter(vida, vida < 0.5f ? Cozy.Telha : Cozy.Broto, 10f, 100f);
                    medidor.tooltip = $"Vida {Mathf.RoundToInt(vida * 100f)}%";
                    linha.Add(medidor);
                }
                linha.RegisterCallback<ClickEvent>(_ => OpenSheet(v));
                corpo.Add(linha);
            }
            // H4-2: as poções que o grupo leva, uma por linha.
            foreach ((Potion pocao, int doses) in GroupPotions.Of(em, alvo))
            {
                VisualElement linha = Cozy.ListRow(false, 34f);
                linha.name = "grupo-pocao";
                linha.style.paddingLeft = linha.style.paddingRight = 0;
                linha.Add(Cozy.Txt(Alchemy.Name(pocao), 15f, Cozy.Creme));
                linha.Add(Cozy.Grow());
                linha.Add(Cozy.Txt(doses.ToString(), 15f, Cozy.CremeSuave));
                corpo.Add(linha);
            }
            if (em.HasComponent<TravelCart>(alvo)) CargaDaCarroca(corpo, em.GetComponentData<TravelCart>(alvo).Cart);
        }

        void LadosDaLuta(VisualElement corpo, Entity grupo)
        {
            Recalls.Fight f = Recalls.FightOf(Em, grupo);
            var caixa = Cozy.Row(0);
            caixa.style.flexWrap = Wrap.Wrap;
            caixa.style.marginBottom = 8;
            VisualElement nossos = Cozy.Chip(LadoDaLuta("nós", f.Standing, f.Hurt, f.Down), Cozy.ChipKind.Good, "icons/people");
            nossos.style.marginRight = 6;
            caixa.Add(nossos);
            caixa.Add(Cozy.Chip(LadoDaLuta("orcs", f.Foes, f.FoesHurt, 0), Cozy.ChipKind.Bad, "icons/espadas"));
            corpo.Add(caixa);
        }

        static string LadoDaLuta(string quem, int dePe, int feridos, int caidos) =>
            $"{quem}: {dePe} de pé" + (feridos > 0 ? $", {Quantos(feridos, "ferido", "feridos")}" : "") + (caidos > 0 ? $", {Quantos(caidos, "caído", "caídos")}" : "");

        void ConteudoDaCarroca(VisualElement corpo, Entity carroca, System.Action refazer)
        {
            MapPin marca = MapPins.CartPin(Em, carroca);
            Cart c = Em.GetComponentData<Cart>(carroca);
            Entity lugar = CartCare.PlaceOf(Em, carroca);
            bool bem = !c.Broken && lugar != Entity.Null && !CartCare.MustMend(c);
            VisualElement motivo = Cozy.Chip(c.Broken ? QuebradaHa(c.BrokenSince) : bem ? "em " + Settlements.Name(Em, lugar) : MapPins.StateName(marca.State, marca.Stop), bem ? Cozy.ChipKind.Honey : Cozy.ChipKind.Alarm);
            motivo.name = "grupo-estado";
            motivo.style.marginRight = 6;
            motivo.style.marginBottom = 6;
            var etiquetas = Cozy.Row(0);
            etiquetas.style.flexWrap = Wrap.Wrap;
            etiquetas.Add(motivo);
            corpo.Add(etiquetas);
            EstadoDaCarroca(corpo, etiquetas, carroca, Entity.Null);
            if (c.Broken && lugar == Entity.Null) OrdensDaQuebrada(corpo, carroca, refazer);
            else ManutencaoDaCarroca(corpo, carroca, refazer);
            CargaDaCarroca(corpo, carroca);
        }

        /// <summary>A carga: quantas pilhas de quantas cabem, e o que são.</summary>
        void CargaDaCarroca(VisualElement corpo, Entity carroca)
        {
            EntityManager em = Em;
            if (!em.Exists(carroca) || !em.HasComponent<Cart>(carroca)) return;
            VisualElement titulo = Cozy.SectionHead("Carga", "icons/pouch", extra: $"{Ambushes.Piles(em, carroca)} de {Carts.Capacity(em, carroca)}");
            titulo.style.marginTop = 10;
            corpo.Add(titulo);
            var itens = Cozy.Row(0);
            itens.style.flexWrap = Wrap.Wrap;
            itens.style.marginTop = 6;
            void Item1(Item item, int quantos)
            {
                if (quantos <= 0) return;
                var um = Cozy.Row(0);
                um.style.marginRight = 12;
                um.style.marginBottom = 4;
                um.Add(Cozy.ItemIcon(item, 24f));
                Label n = Cozy.Txt(quantos.ToString(), 14f, Cozy.Creme);
                n.style.marginLeft = 4;
                um.Add(n);
                um.tooltip = ItemCatalog.CountName(item, quantos);
                itens.Add(um);
            }
            foreach (CartLoad l in em.GetBuffer<CartLoad>(carroca, true)) Item1(l.Item, l.Count);
            Entity dono = em.GetComponentData<Cart>(carroca).Owner;
            if (dono != Entity.Null && em.Exists(dono) && em.HasBuffer<OutpostCargo>(dono)) foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(dono, true)) Item1(c.Item, c.Count);
            if (itens.childCount == 0) itens.Add(Cozy.Txt("Vazia", 13f, Cozy.CremeSuave));
            corpo.Add(itens);
        }

        /// <summary>O assentamento ou a vila vizinha num ponto; senão a região.</summary>
        string NomeDoLugar(int3 celula)
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            var mapa = new SettlementMap();
            mapa.Refresh(em);
            Entity lugar = mapa.Of((float3)celula);
            if (lugar != mapa.Village || !MapPins.Outside(em, colony, mapa, celula)) return Settlements.Name(em, lugar);
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Town>());
            using var vilas = q.ToComponentDataArray<Town>(Allocator.Temp);
            foreach (Town t in vilas) if (t.Known && math.distance((float2)t.Location, (float2)celula.xz) <= 48f) return t.Name.ToString();
            if (OrcCamps.Has(em, out _, out OrcCamp camp) && camp.SeenAt > 0 && math.distance((float2)camp.Location, (float2)celula.xz) <= 48f) return "Acampamento orc";
            return NomeDaRegiao(celula.xz);
        }

        string NomeDoDestino(in TravelGroup t) => NomeDoLugar(t.To);

        // ------------------------------------------------------------------ Seguir

        Entity GrupoSeguido() => _seguirGrupo != null && Rig != null && Rig.Follow == _seguirGrupo ? _seguindoGrupo : Entity.Null;

        /// <summary>A câmera acompanha o grupo até o jogador mover a câmera (ou clicar outra vez).</summary>
        public void SeguirGrupo(Entity grupo)
        {
            CameraRig rig = Rig;
            if (rig == null) return;
            if (GrupoSeguido() == grupo) { rig.Follow = null; _seguirGrupo = null; _seguindoGrupo = Entity.Null; return; }
            EntityManager em = Em;
            float3 aqui = MapPins.PlaceOf(em, grupo, em.GetComponentData<TravelGroup>(grupo));
            rig.JumpTo(aqui);
            _followed = Entity.Null;
            _seguindoGrupo = grupo;
            _seguirGrupo = () =>
            {
                var mundo = World.DefaultGameObjectInjectionWorld;
                if (mundo == null || !mundo.EntityManager.Exists(grupo) || !mundo.EntityManager.HasComponent<TravelGroup>(grupo)) return null;
                return (Vector3)MapPins.PlaceOf(mundo.EntityManager, grupo, mundo.EntityManager.GetComponentData<TravelGroup>(grupo));
            };
            rig.Follow = _seguirGrupo;
            rig.SetView(rig.Yaw, rig.Pitch, Mathf.Min(rig.Distance, 40f));
        }

        // ------------------------------------------------------------------ Chamar de volta

        /// <summary>
        /// O clique em "Chamar de volta": quem ainda não partiu desfaz o envio na hora (não há o que escolher);
        /// os outros abrem as escolhas, e a rota mais rápida começa a ser procurada.
        /// </summary>
        public void ChamarDeVolta(Entity grupo)
        {
            if (Recalls.Blocked(Em, grupo) != RecallBlock.None || Quebrada(grupo)) return; // EXTRA-8: a quebrada tem as ordens dela
            if (!Recalls.SetOff(Em, grupo)) { Recalls.Order(Em, grupo); return; }
            LargarEscolhas();
            _chamando = grupo;
            TravelSys()?.AskWayHome(grupo);
        }

        static bool Quebrada(Entity grupo) => Em.HasComponent<TravelCart>(grupo) && Em.Exists(Em.GetComponentData<TravelCart>(grupo).Cart)
            && Em.GetComponentData<Cart>(Em.GetComponentData<TravelCart>(grupo).Cart).Broken;

        void RodapeDoGrupo(VisualElement pe, Entity alvo, System.Action refazer)
        {
            EntityManager em = Em;
            if (em.HasComponent<Cart>(alvo))
            {
                int3 onde = em.GetComponentData<Cart>(alvo).Cell;
                Button ir = Cozy.Btn("Ir até lá", () => { if (WindowOpen) CloseWindow(); LevarCamera(onde.xz); }, Cozy.BtnKind.Secondary, "icons/olho");
                ir.style.alignSelf = Align.FlexEnd;
                ir.style.marginTop = 6;
                pe.Add(ir);
                return;
            }
            RecallBlock bloqueio = Quebrada(alvo) ? RecallBlock.ByGame : Recalls.Blocked(em, alvo);
            if (_chamando == alvo && bloqueio == RecallBlock.None) { ConfirmarVolta(pe, alvo, refazer); return; }

            bool depois = Recalls.AfterFight(em, alvo);
            if (bloqueio == RecallBlock.None && !depois)
            {
                string perde = Recalls.LossText(Recalls.Loss(em, alvo, out float relacao), relacao);
                if (perde != null)
                {
                    Label custo = Cozy.Txt(perde, 13f, Cozy.CremeSuave, wrap: true);
                    custo.name = "volta-custo";
                    custo.style.marginBottom = 8;
                    custo.style.unityTextAlign = TextAnchor.MiddleRight;
                    pe.Add(custo);
                }
            }
            var botoes = Cozy.Row(0);
            botoes.style.marginBottom = 0;
            botoes.style.justifyContent = Justify.FlexEnd;
            bool segue = GrupoSeguido() == alvo;
            Button seguir = Cozy.Btn(segue ? "Seguindo" : "Seguir", () => { if (WindowOpen) CloseWindow(); SeguirGrupo(alvo); refazer(); }, segue ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, "icons/olho");
            seguir.name = "grupo-seguir";
            seguir.tooltip = "Mova a câmera para soltar.";
            botoes.Add(seguir);
            if (bloqueio is RecallBlock.None or RecallBlock.Returning or RecallBlock.NobodyStanding)
            {
                Button chamar = Cozy.Btn(depois ? "Volta depois da luta" : bloqueio == RecallBlock.None ? "Chamar de volta" : Capital(Recalls.Why(bloqueio)), () => { ChamarDeVolta(alvo); refazer(); },
                    depois ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary);
                chamar.name = "grupo-chamar";
                chamar.style.marginLeft = 8;
                if (bloqueio != RecallBlock.None) { chamar.SetEnabled(false); chamar.style.opacity = 0.6f; }
                else if (depois) chamar.tooltip = "Trocar a escolha";
                botoes.Add(chamar);
            }
            pe.Add(botoes);
        }

        /// <summary>Uma opção com o que ela custa ao lado; a marcada com a moldura mel.</summary>
        VisualElement Opcao(string nome, string custo, bool marcada, System.Action marcar, bool ligada = true, bool ruim = false)
        {
            VisualElement e = Cozy.Cartao(8f, marcada);
            e.style.flexDirection = FlexDirection.Row;
            e.style.alignItems = Align.Center;
            e.style.marginBottom = 4;
            e.style.minHeight = 36;
            var ponto = new VisualElement { pickingMode = PickingMode.Ignore };
            ponto.style.width = ponto.style.height = 12;
            ponto.style.flexShrink = 0;
            ponto.style.marginRight = 9;
            ponto.style.backgroundColor = marcada ? Cozy.Selecao : Cozy.Contorno;
            Cozy.Border(ponto, marcada ? Cozy.SelecaoBrilho : Cozy.MadeiraClara, 2f);
            e.Add(ponto);
            Label n = Cozy.Txt(nome, 15f, ligada ? Cozy.Creme : Cozy.CremeSuave);
            n.pickingMode = PickingMode.Ignore;
            n.style.flexShrink = 0;
            e.Add(n);
            Label c = Cozy.Txt(custo ?? "", 13f, ruim ? Cozy.Telha : Cozy.CremeSuave, wrap: true);
            c.pickingMode = PickingMode.Ignore;
            c.style.flexGrow = 1;
            c.style.flexShrink = 1;
            c.style.marginLeft = 10;
            c.style.unityTextAlign = TextAnchor.MiddleRight;
            e.Add(c);
            e.pickingMode = PickingMode.Position;
            if (ligada) e.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); marcar(); });
            return e;
        }

        void EscolhasDaVolta(VisualElement pe, Entity grupo, System.Action refazer)
        {
            EntityManager em = Em;
            TravelGroup t = em.GetComponentData<TravelGroup>(grupo);
            bool luta = t.State == TravelState.Meeting;
            if (!luta) _voltaJa = false;
            TravelSystem viagem = TravelSys();
            _voltaResposta = viagem != null ? viagem.WayHomeResult(grupo, _volta) : RouteAnswer.None;
            if (_voltaResposta != RouteAnswer.Waiting && !_volta.HasFast) _voltaRapida = false;

            string perde = Recalls.LossText(Recalls.Loss(em, grupo, out float relacao), relacao);
            if (perde != null)
            {
                Label custo = Cozy.Txt(Capital(perde), 13f, Cozy.CremeSuave, wrap: true);
                custo.name = "volta-custo";
                custo.style.marginBottom = 8;
                pe.Add(custo);
            }
            if (luta)
            {
                Recalls.Fight f = Recalls.FightOf(em, grupo);
                VisualElement fica = Opcao("Depois da luta", $"{LadoDaLuta("nós", f.Standing, f.Hurt, f.Down)} · {LadoDaLuta("orcs", f.Foes, f.FoesHurt, 0)}", !_voltaJa, () => { _voltaJa = false; refazer(); });
                fica.name = "volta-depois";
                pe.Add(fica);
                var perdas = new List<string>();
                if (f.Left > 0) perdas.Add(f.Left == 1 ? "1 fica caído" : $"{f.Left} ficam caídos");
                if (f.CartStays) perdas.Add("carroça fica");
                if (f.Piles > 0) perdas.Add(f.Piles == 1 ? "1 pilha fica" : $"{f.Piles} pilhas ficam");
                VisualElement ja = Opcao("Agora", perdas.Count > 0 ? string.Join(" · ", perdas) : "ninguém fica", _voltaJa, () => { _voltaJa = true; refazer(); }, ruim: perdas.Count > 0);
                ja.name = "volta-ja";
                ja.style.marginBottom = 8;
                pe.Add(ja);
            }
            VisualElement mesma = Opcao("Mesma rota", Routes.Hours(_volta.Same), !_voltaRapida, () => { _voltaRapida = false; refazer(); });
            mesma.name = "volta-mesma";
            pe.Add(mesma);
            if (_voltaResposta == RouteAnswer.Waiting)
            {
                VisualElement espera = Opcao("Mais rápida", "calculando…", false, null, ligada: false);
                espera.name = "volta-calculando";
                pe.Add(espera);
            }
            else if (_volta.HasFast)
            {
                string custo = Routes.Hours(_volta.Fast);
                if (_volta.Logs > 0) custo += $" · escada: {Quantos(_volta.Logs, "tora", "toras")}";
                if (_volta.Known) custo += " · trecho conhecido";
                VisualElement rapida = Opcao("Mais rápida", custo, _voltaRapida, () => { _voltaRapida = true; refazer(); }, ruim: _volta.Known);
                rapida.name = "volta-rapida";
                pe.Add(rapida);
            }
            pe[pe.childCount - 1].style.marginBottom = 12;
        }

        void ConfirmarVolta(VisualElement pe, Entity grupo, System.Action refazer)
        {
            var botoes = Cozy.Row(0);
            botoes.style.marginTop = 6;
            botoes.style.marginBottom = 0;
            botoes.style.justifyContent = Justify.FlexEnd;
            botoes.Add(Cozy.Btn("Cancelar", () => { LargarEscolhas(); refazer(); }, Cozy.BtnKind.Ghost));
            Button chamar = Cozy.Btn("Chamar de volta", () =>
            {
                bool rapida = _voltaRapida, agora = _voltaJa;
                LargarEscolhas();
                Recalls.Order(Em, grupo, rapida, agora);
                refazer();
            }, Cozy.BtnKind.Primary);
            chamar.name = "volta-confirmar";
            chamar.style.marginLeft = 8;
            botoes.Add(chamar);
            pe.Add(botoes);
        }
    }
}
