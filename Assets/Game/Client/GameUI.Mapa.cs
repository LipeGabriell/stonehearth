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
    /// EXTRA-4, o mapa grande (Cidade › Mapa; prancha Mapa-Grupos-A com as peças do guia): na vista mais
    /// afastada, a grade de regiões; a roda do mouse aproxima, com a pintura do que já foi visto. As camadas
    /// ficam nos botões de cima (a mesma escolha vale para o minimapa); os pinos trazem o nome, as horas e o
    /// estado; clicar num deles abre a ficha dele ao lado. Clicar num lugar visto leva a câmera; o botão
    /// direito centraliza.
    /// </summary>
    public partial class GameUI
    {
        const int MapaLargura = 700, MapaAltura = 400;
        /// <summary>A largura da janela da Cidade na aba Mapa: o mapa, a ficha ao lado e as margens.</summary>
        const int MapaJanela = 1120;
        const float MapaPino = 24f, MapaLado = 330f;
        /// <summary>As escalas pintadas, em blocos por ponto da tela, da mais afastada à mais perto (na última, cada
        /// célula de 4 blocos tem 2 pontos). Só valem as mais perto que a grade de regiões deste mundo.</summary>
        static readonly float[] MapaEscalas = { 8f, 4f, 2f };

        VisualElement _mapa, _mapaAreas, _mapaTraco;
        MapaImagem _mapaImagem;
        readonly List<Pino> _mapaPinos = new List<Pino>();
        readonly List<Rect> _mapaOcupado = new List<Rect>();
        /// <summary>Do ponto exato ao pino que não coube junto dele.</summary>
        readonly List<(Vector2 De, Vector2 Ate, Color Cor)> _mapaFios = new List<(Vector2, Vector2, Color)>();
        static readonly float[] s_distancias = { 7f, 34f, 62f, 90f };
        /// <summary>0: a grade de regiões; depois, as escalas que valem.</summary>
        int _mapaZoom, _mapaVersao = -1;
        float2 _mapaCentro = new float2(float.NaN);
        float2 _mapaOrigem;
        float _mapaBlocos = 1f;
        MapPin? _mapaEscolha;

        /// <summary>A aba Mapa está na tela.</summary>
        bool MapaGrandeAberto => WindowOpen && _windowKind == "cidade" && _windowTab == "Mapa" && _mapa != null && _mapa.panel != null;

        int2 TamanhoDoMundo()
        {
            using var q = Em.CreateEntityQuery(ComponentType.ReadOnly<VoxelWorldConfig>());
            if (q.IsEmpty) return 0;
            VoxelWorldConfig config = q.GetSingleton<VoxelWorldConfig>();
            return config.WorldSizeInColumns * config.SubchunkSize.xz;
        }

        float EscalaDasRegioes(int2 mundo) => math.max(mundo.x / (float)MapaLargura, mundo.y / (float)MapaAltura);

        /// <summary>Blocos por ponto num grau de zoom (0: a grade de regiões inteira).</summary>
        float BlocosNoZoom(int zoom, int2 mundo, out int graus)
        {
            float regioes = EscalaDasRegioes(mundo), escolhida = regioes;
            graus = 0;
            foreach (float e in MapaEscalas)
            {
                if (e >= regioes * 0.95f) continue;
                graus++;
                if (graus == zoom) escolhida = e;
            }
            return escolhida;
        }

        // ------------------------------------------------------------------ a aba

        void MapTab()
        {
            int2 mundo = TamanhoDoMundo();
            if (mundo.x == 0) return;
            if (_mapa == null) MontarMapa();
            if (math.any(math.isnan(_mapaCentro))) _mapaCentro = CentroDaVila();
            var linha = Cozy.Row(0);
            linha.style.alignItems = Align.FlexStart;
            var esquerda = Cozy.Column();
            esquerda.style.flexShrink = 0;
            esquerda.Add(CamadasDoMapa());
            var moldura = Cozy.Moldura4(new VisualElement { name = "mapa-moldura" });
            moldura.style.paddingLeft = moldura.style.paddingRight = moldura.style.paddingTop = moldura.style.paddingBottom = 3;
            moldura.Add(_mapa);
            esquerda.Add(moldura);
            linha.Add(esquerda);
            var lado = new ScrollView(ScrollViewMode.Vertical) { name = "mapa-lado" };
            lado.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Cozy.StyleScroll(lado);
            lado.style.width = MapaLado;
            lado.style.marginLeft = 14;
            lado.style.maxHeight = MapaAltura + 46;
            if (_mapaEscolha.HasValue && MarcaAtual(_mapaEscolha.Value, out MapPin atual)) CartaoDaMarca(lado, atual);
            else
            {
                _mapaEscolha = null;
                ExpedicaoDoMapa(lado);
                AddRegionalDiscoveryPanel(lado);
            }
            linha.Add(lado);
            Add(linha);
            RefazerMapa();
        }

        float2 CentroDaVila()
        {
            Entity colony = Colony.Ensure(Em);
            return Em.HasComponent<ColonyBanner>(colony) ? (float2)Em.GetComponentData<ColonyBanner>(colony).Cell.xz : (float2)TamanhoDoMundo() * 0.5f;
        }

        /// <summary>O desenho do mapa, montado uma vez: a janela refeita só o põe de volta (e o mouse sobre ele não perde nada).</summary>
        void MontarMapa()
        {
            _mapaImagem = new MapaImagem(MapaLargura, MapaAltura);
            _mapa = new VisualElement { name = "mapa-grande" };
            _mapa.style.width = MapaLargura;
            _mapa.style.height = MapaAltura;
            _mapa.style.overflow = Overflow.Hidden;
            _mapa.style.backgroundImage = new StyleBackground(_mapaImagem.Textura);
            _mapaAreas = Camada(_mapa);
            _mapaAreas.generateVisualContent += ctx => DesenharAreas(ctx.painter2D);
            _mapaTraco = Camada(_mapa);
            _mapaTraco.generateVisualContent += ctx =>
            {
                DesenharRotas(ctx, MapaPonto, 3f, todas: true);
                Painter2D p = ctx.painter2D;
                foreach ((Vector2 de, Vector2 ate, Color cor) in _mapaFios)
                {
                    p.strokeColor = cor;
                    p.lineWidth = 2f;
                    p.BeginPath();
                    p.MoveTo(de);
                    p.LineTo(ate);
                    p.Stroke();
                }
            };
            _mapa.RegisterCallback<WheelEvent>(e =>
            {
                MapaZoom(e.delta.y < 0f ? 1 : -1, MapaMundo(e.localMousePosition));
                e.StopPropagation();
            });
            _mapa.RegisterCallback<ClickEvent>(e => ClicarMapa(e.localPosition));
            _mapa.RegisterCallback<PointerUpEvent>(e => { if (e.button == 1) MapaCentrar(MapaMundo(e.localPosition)); });
        }

        VisualElement CamadasDoMapa()
        {
            var linha = Cozy.Row(0);
            linha.name = "mapa-camadas";
            linha.style.marginBottom = 8;
            foreach ((MapLayers camada, string nome, string icone) in new[]
            {
                (MapLayers.Territory, "Território", "icons/flag"), (MapLayers.Neighbours, "Vizinhos", "icons/church"),
                (MapLayers.Threats, "Ameaças", "icons/aviso"), (MapLayers.People, "Gente", "icons/people"),
            })
            {
                MapLayers esta = camada;
                bool ligada = (GameSettings.MapLayers & esta) != 0;
                Button b = Cozy.Btn(nome, () =>
                {
                    GameSettings.MapLayers ^= esta;
                    _marcasEm = 0f;
                    RenderWindow();
                }, ligada ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, icone, small: true);
                b.name = "camada-" + nome;
                b.style.marginRight = 6;
                linha.Add(b);
            }
            linha.Add(Cozy.Grow());
            Label n = Cozy.Txt("N", 14f, Cozy.Mel);
            n.tooltip = "Norte para cima";
            n.style.marginRight = 10;
            linha.Add(n);
            Button menos = Cozy.Btn("", () => MapaZoom(-1, _mapaCentro), Cozy.BtnKind.Secondary, small: true);
            Button mais = Cozy.Btn("", () => MapaZoom(1, _mapaCentro), Cozy.BtnKind.Secondary, small: true);
            menos.Add(Sinal(false));
            mais.Add(Sinal(true));
            BlocosNoZoom(_mapaZoom, TamanhoDoMundo(), out int graus);
            menos.SetEnabled(_mapaZoom > 0);
            mais.SetEnabled(_mapaZoom < graus);
            if (_mapaZoom <= 0) menos.style.opacity = 0.5f;
            if (_mapaZoom >= graus) mais.style.opacity = 0.5f;
            menos.tooltip = "Afastar";
            mais.tooltip = "Aproximar";
            mais.name = "mapa-aproximar";
            mais.style.marginLeft = 4;
            linha.Add(menos);
            linha.Add(mais);
            return linha;
        }

        // ------------------------------------------------------------------ ações

        /// <summary>O duplo clique no minimapa: o mapa grande, na escala mais perto, centrado ali.</summary>
        public void AbrirMapaEm(int2 xz)
        {
            BlocosNoZoom(1, TamanhoDoMundo(), out int graus);
            _mapaZoom = graus;
            _mapaCentro = xz;
            _mapaEscolha = null;
            OpenWindow("cidade", "Mapa");
        }

        /// <summary>Aproxima ou afasta um grau, com este ponto do mundo parado sob o mouse.</summary>
        public void MapaZoom(int passo, float2 em)
        {
            int2 mundo = TamanhoDoMundo();
            float antes = BlocosNoZoom(_mapaZoom, mundo, out int graus);
            int zoom = math.clamp(_mapaZoom + passo, 0, graus);
            if (zoom == _mapaZoom) return;
            float depois = BlocosNoZoom(zoom, mundo, out _);
            float2 centro = _mapaZoom == 0 ? (float2)mundo * 0.5f : _mapaCentro;
            _mapaCentro = em - (em - centro) * (depois / antes);
            _mapaZoom = zoom;
            RenderWindow();
        }

        public void MapaCentrar(float2 xz)
        {
            if (_mapaZoom == 0) return;
            _mapaCentro = xz;
            RefazerMapa();
        }

        void ClicarMapa(Vector2 local)
        {
            float2 em = MapaMundo(local);
            int2 xz = (int2)math.floor(em);
            int2 mundo = TamanhoDoMundo();
            if (math.any(xz < 0) || math.any(xz >= mundo)) return;
            // Só um lugar visto: pintado, ou de uma região conhecida.
            Entity colony = Colony.Ensure(Em);
            int2 regiao = Regions.Of(xz);
            MapPaintSystem pintura = Pintura;
            bool visto = (pintura != null && pintura.At(xz) != 0) || Journeys.Known(Em, colony, regiao) || regiao.Equals(Regions.Of((int2)math.floor(CentroDaVila())));
            if (!visto) return;
            CloseWindow();
            LevarCamera(xz);
        }

        /// <summary>Clicar num pino abre a ficha dele ao lado do mapa.</summary>
        void EscolherNoMapa(in MapPin marca)
        {
            _mapaEscolha = marca;
            RenderWindow();
        }

        /// <summary>Testes e capturas: escolhe no mapa o pino deste alvo.</summary>
        void EscolherNoMapaPorTeste(Entity alvo)
        {
            foreach (MapPin m in _marcas) if (m.Target == alvo) { EscolherNoMapa(m); return; }
        }

        /// <summary>O mesmo marcador como está agora (o grupo andou, a carroça foi buscada). Falso: não existe mais.</summary>
        bool MarcaAtual(in MapPin marca, out MapPin atual)
        {
            atual = marca;
            EntityManager em = Em;
            if (marca.Kind == PinKind.Group)
            {
                if (!em.Exists(marca.Target) || !em.HasComponent<TravelGroup>(marca.Target)) return false;
                atual = MapPins.GroupPin(em, marca.Target, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
                return true;
            }
            if (marca.Target != Entity.Null && !em.Exists(marca.Target)) return false;
            if (marca.Kind == PinKind.Cart)
            {
                if (em.GetComponentData<Cart>(marca.Target).Group != Entity.Null) return false;
                atual = MapPins.CartPin(em, marca.Target);
            }
            return true;
        }

        // ------------------------------------------------------------------ o desenho

        Vector2 MapaPonto(float2 xz)
        {
            float2 p = (xz - _mapaOrigem) / _mapaBlocos;
            return new Vector2(p.x, MapaAltura - p.y);
        }

        float2 MapaMundo(Vector2 p) => _mapaOrigem + new float2(p.x, MapaAltura - p.y) * _mapaBlocos;

        void RefazerMapa()
        {
            if (_mapa == null) return;
            int2 mundo = TamanhoDoMundo();
            _mapaBlocos = BlocosNoZoom(_mapaZoom, mundo, out int graus);
            _mapaZoom = math.min(_mapaZoom, graus);
            float2 vista = new float2(MapaLargura, MapaAltura) * _mapaBlocos;
            if (_mapaZoom == 0) _mapaOrigem = ((float2)mundo - vista) * 0.5f;
            else
            {
                // A vista não sai do mundo (onde ele é maior que ela).
                float2 canto = _mapaCentro - vista * 0.5f, folga = (float2)mundo - vista;
                canto = math.select((float2)folga * 0.5f, math.clamp(canto, 0f, math.max(0f, folga)), folga > 0f);
                _mapaOrigem = math.floor(canto / MapRules.PaintCell) * MapRules.PaintCell;
                _mapaCentro = _mapaOrigem + vista * 0.5f;
            }
            PintarMapa(mundo);
            if (_marcasEm <= 0f) MapPins.Collect(Em, GameSettings.MapLayers, _marcas);
            PorPinosDoMapa();
            _mapaAreas.MarkDirtyRepaint();
        }

        void PintarMapa(int2 mundo)
        {
            MapPaintSystem pintura = Pintura;
            if (_mapaZoom > 0)
            {
                if (_mapaImagem.Pintar(pintura, _mapaOrigem, _mapaBlocos)) _mapaVersao = pintura.Version;
                return;
            }
            Entity colony = Colony.Ensure(Em);
            int2 quantas = (mundo + Regions.Size - 1) / Regions.Size, casa = Regions.Of((int2)math.floor(CentroDaVila()));
            using var regioes = new NativeArray<byte>(quantas.x * quantas.y, Allocator.TempJob);
            NativeArray<byte> escrever = regioes;
            if (Em.HasBuffer<KnownRegion>(colony))
                foreach (KnownRegion k in Em.GetBuffer<KnownRegion>(colony, true))
                    if (math.all(k.Region >= 0) && math.all(k.Region < quantas)) escrever[k.Region.x + k.Region.y * quantas.x] = 1;
            if (math.all(casa >= 0) && math.all(casa < quantas)) escrever[casa.x + casa.y * quantas.x] = 2;
            _mapaImagem.Regioes(regioes, quantas, _mapaOrigem, _mapaBlocos);
        }

        /// <summary>
        /// Os pinos do mapa grande, a cada releitura: cada um com o texto ao lado do seu ponto (à direita, à
        /// esquerda, acima ou abaixo, onde não cubra outro; sem lugar perto, mais longe, com um fio até o ponto);
        /// sem lugar nenhum, só o ícone, com o texto na dica.
        /// </summary>
        void PorPinosDoMapa()
        {
            if (_mapa == null) return;
            if (_mapaZoom > 0 && Pintura != null && Pintura.Version != _mapaVersao) PintarMapa(TamanhoDoMundo());
            Escolher(_mapaCentro, _pinosEscolhidos);
            for (int i = 0; i < _marcas.Count; i++) if (_marcas[i].Kind == PinKind.Known) _pinosEscolhidos.Add(i);
            _mapaOcupado.Clear();
            _mapaFios.Clear();
            int n = 0;
            // Primeiro o que não pode perder o nome: a vila e os grupos dela.
            foreach (bool antes in new[] { true, false })
                foreach (int i in _pinosEscolhidos)
                {
                    MapPin marca = _marcas[i];
                    if ((marca.Kind is PinKind.Banner or PinKind.Group or PinKind.Cart) != antes) continue;
                    Vector2 p = MapaPonto(marca.At.xz);
                    if (p.x < 0f || p.y < 0f || p.x > MapaLargura || p.y > MapaAltura) continue;
                    Pino pino = PegarPino(_mapaPinos, n++, _mapa, grande: true);
                    Vestir(pino, marca, grande: true);
                    PorNoMapa(pino, p);
                    if (_mapaEscolha.HasValue && _mapaEscolha.Value.Target == marca.Target && _mapaEscolha.Value.Kind == marca.Kind && marca.Target != Entity.Null)
                        Cozy.Border(pino.Raiz, Cozy.Selecao, 3f);
                    else Cozy.Border(pino.Raiz, CorDaMarca(marca), 2f);
                }
            for (int i = n; i < _mapaPinos.Count; i++) _mapaPinos[i].Raiz.style.display = DisplayStyle.None;
            _mapaTraco.MarkDirtyRepaint();
        }

        void PorNoMapa(Pino pino, Vector2 p)
        {
            const float Icone = 18f, Margem = 4f;
            string texto = pino.Rotulo ?? "";
            float so = Icone + 2f * Margem + 4f, largura = so;
            if (texto.Length > 0)
            {
                // Sem a fonte resolvida (o primeiro quadro), uma conta por letra; a releitura seguinte acerta.
                float medida = pino.Texto.panel != null ? pino.Texto.MeasureTextSize(texto, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x : 0f;
                largura += Margem + (medida > 1f ? medida : texto.Length * 6.8f) + 3f;
            }
            float alto = MapaPino;
            bool Livre(Rect r)
            {
                if (r.xMin < 0f || r.yMin < 0f || r.xMax > MapaLargura || r.yMax > MapaAltura) return false;
                foreach (Rect o in _mapaOcupado) if (o.Overlaps(r)) return false;
                return true;
            }
            // Em volta do ponto, cada vez mais longe: à direita, à esquerda, acima, abaixo e nos cantos.
            bool Achar(float w, out Rect r, out bool longe)
            {
                longe = false;
                foreach (float d in s_distancias)
                {
                    longe = d > s_distancias[0];
                    for (int i = 0; i < 8; i++)
                    {
                        float x = i is 2 or 3 ? p.x - w * 0.5f : i is 0 or 4 or 5 ? p.x + d : p.x - d - w;
                        float y = i is 0 or 1 ? p.y - alto * 0.5f : i is 2 or 4 or 6 ? p.y - d - alto : p.y + d;
                        r = new Rect(x, y, w, alto);
                        if (Livre(r)) return true;
                    }
                }
                r = default;
                return false;
            }
            bool nome = Achar(largura, out Rect lugar, out bool fio) && texto.Length > 0;
            if (!nome && !Achar(so, out lugar, out fio))
            {
                lugar = new Rect(Mathf.Clamp(p.x - so * 0.5f, 0f, MapaLargura - so), Mathf.Clamp(p.y - alto * 0.5f, 0f, MapaAltura - alto), so, alto);
                fio = false;
            }
            if (fio) _mapaFios.Add((p, new Vector2(Mathf.Clamp(p.x, lugar.xMin, lugar.xMax), Mathf.Clamp(p.y, lugar.yMin, lugar.yMax)), CorDaMarca(pino.Marca)));
            if (nome && pino.Texto.parent == null) pino.Raiz.Add(pino.Texto);
            else if (!nome && pino.Texto.parent != null) pino.Texto.RemoveFromHierarchy();
            pino.Raiz.style.width = lugar.width;
            pino.Raiz.style.left = Mathf.Round(lugar.x);
            pino.Raiz.style.top = Mathf.Round(lugar.y);
            _mapaOcupado.Add(lugar);
        }

        /// <summary>
        /// Embaixo dos pinos: a área de cada assentamento e a de interesse de cada vila vizinha (na cor da
        /// relação), os trechos que os orcs conhecem, os rastros vistos, e o ponto exato de cada pino.
        /// </summary>
        void DesenharAreas(Painter2D p)
        {
            EntityManager em = Em;
            MapLayers camadas = GameSettings.MapLayers;
            int coluna = Settlements.ColumnSize(em).x;
            void Moldura(float2 de, float2 ate, Color cor, float largura)
            {
                Vector2 a = MapaPonto(de), b = MapaPonto(ate);
                p.strokeColor = cor;
                p.lineWidth = largura;
                p.BeginPath();
                p.MoveTo(a);
                p.LineTo(new Vector2(b.x, a.y));
                p.LineTo(b);
                p.LineTo(new Vector2(a.x, b.y));
                p.ClosePath();
                p.Stroke();
            }
            if ((camadas & MapLayers.Neighbours) != 0)
                foreach (MapPin m in _marcas)
                {
                    if (m.Kind != PinKind.Town) continue;
                    int2 regiao = Regions.Of((int2)math.floor(m.At.xz)); // a área de interesse: a região dela e as oito em volta
                    Moldura((regiao - 1) * Regions.Size, (regiao + 2) * Regions.Size, CorDaRelacao(m.Band), 2f);
                }
            if ((camadas & MapLayers.Territory) != 0)
            {
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Settlement>());
                using var todos = q.ToComponentDataArray<Settlement>(Allocator.Temp);
                Entity colony = Colony.Ensure(em);
                foreach (Settlement s in todos)
                {
                    int3 centro = s.Kind == SettlementKind.Village && em.HasComponent<ColonyBanner>(colony) ? em.GetComponentData<ColonyBanner>(colony).Cell : s.Centre;
                    int raio = s.Kind == SettlementKind.Village ? SettlementRules.VillageRadius : s.Radius;
                    int2 c = Settlements.ColumnOf(centro, coluna);
                    Moldura((c - raio) * coluna, (c + raio + 1) * coluna, SettlementRules.Lived(s.Kind) || s.Kind == SettlementKind.Village ? Cozy.Mel : Cozy.CremeSuave, 2f);
                }
            }
            if ((camadas & MapLayers.Threats) != 0)
            {
                float lado = 2f * CartRules.KnownReach / _mapaBlocos;
                foreach (MapPin m in _marcas) if (m.Kind == PinKind.Known) Quadrado(p, MapaPonto(m.At.xz), lado, new Color(Cozy.Alarme.r, Cozy.Alarme.g, Cozy.Alarme.b, 0.45f));
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Track>());
                if (!q.IsEmpty)
                    foreach (Track t in em.GetBuffer<Track>(q.GetSingletonEntity(), true))
                        if (t.Seen) Quadrado(p, MapaPonto(((float3)t.Cell).xz + 0.5f), 3f, Cozy.Telha);
            }
            foreach (MapPin m in _marcas) if (m.Kind != PinKind.Known) { Vector2 c = MapaPonto(m.At.xz); Quadrado(p, c, 7f, Cozy.Contorno); Quadrado(p, c, 4f, CorDaMarca(m)); }
        }

        // ------------------------------------------------------------------ ao lado do mapa

        /// <summary>A ficha do pino escolhido: o grupo e a carroça como na ficha lateral; os lugares, com o que se sabe e a tela deles.</summary>
        void CartaoDaMarca(VisualElement lado, in MapPin m)
        {
            EntityManager em = Em;
            var cartao = Cozy.Cartao(12f);
            cartao.name = "mapa-ficha";
            var cabeca = Cozy.Row(0);
            cabeca.style.marginBottom = 8;
            cabeca.Add(DesenhoDaMarca(m, 32f));
            Label titulo = Cozy.Heading(m.Kind == PinKind.Group || m.Kind == PinKind.Cart ? TituloDoGrupo(m.Target) : m.Kind == PinKind.Other ? Capital(MapPins.TaskName(m.Task)) : m.Name, 19f, Cozy.Mel);
            titulo.style.marginLeft = 10;
            titulo.style.flexGrow = 1;
            titulo.style.flexShrink = 1;
            titulo.style.whiteSpace = WhiteSpace.Normal;
            cabeca.Add(titulo);
            Button fechar = Cozy.Btn("", () => { _mapaEscolha = null; RenderWindow(); }, Cozy.BtnKind.Secondary, "icons/x", small: true, iconTint: Cozy.Creme);
            fechar.tooltip = "Fechar";
            cabeca.Add(fechar);
            cartao.Add(cabeca);
            lado.Add(cartao);
            if (m.Kind is PinKind.Group or PinKind.Cart)
            {
                ConteudoDoGrupo(cartao, m.Target, RenderWindow);
                RodapeDoGrupo(cartao, m.Target, RenderWindow);
                return;
            }
            void Linha(string texto, Color? cor = null) { Label l = Cozy.Txt(texto, 14f, cor ?? Cozy.Creme, wrap: true); l.style.marginBottom = 6; cartao.Add(l); }
            var botoes = Cozy.Row(0);
            botoes.style.flexWrap = Wrap.Wrap;
            botoes.style.marginTop = 6;
            void Botao(string texto, System.Action abrir, bool principal = false)
            {
                Button b = Cozy.Btn(texto, abrir, principal ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true);
                b.style.marginRight = 6;
                b.style.marginBottom = 4;
                botoes.Add(b);
            }
            Entity alvo = m.Target;
            int2 xz = (int2)math.floor(m.At.xz);
            switch (m.Kind)
            {
                case PinKind.Outpost: case PinKind.City:
                    Linha(Quantos(Outposts.Headcount(em, alvo), "morador", "moradores"));
                    Botao("Abrir em Postos", () => { _outpostSelected = alvo; OpenWindow("postos"); }, true);
                    break;
                case PinKind.Taken:
                    Linha($"Tomado pelos orcs · {Quantos(m.Count, "dia", "dias")} para esvaziarem", Cozy.Telha);
                    Botao("Abrir em Postos", () => { _outpostSelected = alvo; OpenWindow("postos"); }, true);
                    break;
                case PinKind.Ruin: Linha("Ruína", Cozy.CremeSuave); break;
                case PinKind.Town:
                {
                    Town t = em.GetComponentData<Town>(alvo);
                    TownDiplomacy d = Diplomacy.Of(em, alvo);
                    Linha(Diplomacy.BandName(m.Band), CorDaRelacao(m.Band));
                    Linha($"{t.Population} habitantes");
                    if (d.FeudWith != Entity.Null && em.Exists(d.FeudWith) && em.HasComponent<Town>(d.FeudWith)) Linha($"Em rixa com {em.GetComponentData<Town>(d.FeudWith).Name}", Cozy.Telha);
                    if (d.Complaint is ComplaintState.Open or ComplaintState.Ignored or ComplaintState.Ultimatum) Linha("Queixa aberta", Cozy.Telha);
                    Botao("Ver vizinho", () => { _townChosen = alvo; OpenWindow("cidade", "Vizinhos"); }, true);
                    break;
                }
                case PinKind.Camp:
                    Linha($"Cerca de {Quantos(m.People, "guerreiro", "guerreiros")}", Cozy.Telha);
                    Botao("Ver acampamento", OpenCamp, true);
                    break;
                case PinKind.ClanCamp: Linha(Quantos(m.People, "guerreiro", "guerreiros"), Cozy.Telha); break;
                case PinKind.Other: Linha(DicaDaMarca(m).Replace("\n", " · "), m.Faction == TravelFaction.Orcs ? Cozy.Telha : Cozy.Creme); break;
                case PinKind.Banner: Botao("Ver a vila", OpenVillage, true); break;
            }
            Botao("Ir até lá", () => { CloseWindow(); LevarCamera(xz); });
            cartao.Add(botoes);
        }

        /// <summary>A expedição, que parte do mapa: o rumo (pela rosa), quem vai e o caminho traçado.</summary>
        void ExpedicaoDoMapa(VisualElement lado)
        {
            EntityManager em = Em;
            var cartao = Cozy.Cartao(12f);
            cartao.Add(Cozy.SectionHead("Expedição", "icons/bussola"));
            Entity cartografo = FindAvailableCartographer(em);
            if (cartografo == Entity.Null)
            {
                cartao.Add(Cozy.Txt(HasCartographer(em) ? "O cartógrafo está fora." : "Sem cartógrafo na vila.", 13f, Cozy.CremeSuave, wrap: true));
                Button moradores = Cozy.Btn("Ver moradores", () => OpenWindow("moradores"), Cozy.BtnKind.Secondary, "icons/people", small: true);
                moradores.style.marginTop = 8;
                moradores.style.alignSelf = Align.FlexStart;
                cartao.Add(moradores);
            }
            else
            {
                var rosa = Cozy.Column();
                rosa.style.alignItems = Align.Center;
                rosa.style.marginTop = 8;
                AddCompassRow(rosa, em, cartografo, ("NO", new int2(-1, 1)), ("N", new int2(0, 1)), ("NE", new int2(1, 1)));
                AddCompassRow(rosa, em, cartografo, ("O", new int2(-1, 0)), ("Vila", int2.zero), ("L", new int2(1, 0)));
                AddCompassRow(rosa, em, cartografo, ("SO", new int2(-1, -1)), ("S", new int2(0, -1)), ("SE", new int2(1, -1)));
                cartao.Add(rosa);
                // EXTRA-2: traçar o caminho da expedição (o rumo do último ponto vale para o destino de prévia).
                int3 de = em.GetComponentData<VillagerBody>(cartografo).Feet;
                IReadOnlyList<int3> tracado = WayDraft("expedicao");
                int2 rumo = tracado == null ? int2.zero : (int2)math.sign(tracado[tracado.Count - 1].xz - de.xz);
                cartao.Add(WayButton("expedicao", "a expedição", de, Journeys.DestinationFor(em, cartografo, rumo), false, () => OpenWindow("cidade", "Mapa")));
            }
            lado.Add(cartao);
        }
    }
}
