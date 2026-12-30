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
    /// EXTRA-4, o minimapa: um painel quadrado fixo embaixo à direita, com o nome do lugar que a câmera olha
    /// e o botão de recolher (X). Mostra a pintura do que já foi visto, com o norte para cima, a câmera como o
    /// trapézio do chão que ela olha e os pinos das camadas ligadas. A roda do mouse troca a escala; um clique
    /// leva a câmera, dois abrem o mapa grande ali. A imagem é maior que a janela dela e desliza com a câmera:
    /// só se refaz a cada MiniRepaint blocos, ou quando a pintura muda; os pinos são relidos duas vezes por
    /// segundo.
    /// </summary>
    public partial class GameUI
    {
        const float MiniLado = MapRules.MiniPixels, MiniBorda = 7f, MiniCabecalho = 30f, MiniPino = 22f;
        /// <summary>O tamanho do painel aberto (px do painel).</summary>
        public const float MiniLargura = MiniLado + 2f * MiniBorda, MiniAltura = MiniLado + 2f * MiniBorda + MiniCabecalho;

        VisualElement _mini, _miniVista, _miniMundo, _miniTraco, _miniCamera;
        Label _miniNome, _miniMais;
        Button _miniBotao;
        MapaImagem _miniImagem;
        int _miniFolga, _miniVersao = -1;
        int2 _miniEm = new int2(int.MinValue);
        float _miniBlocos;
        float2 _miniOrigem;
        float _miniPinturaEm, _miniLugarEm;
        readonly Vector2[] _miniCantos = new Vector2[4];
        int2 _miniClique;

        /// <summary>Os marcadores das camadas ligadas, relidos a cada MapRules.PinRefresh.</summary>
        readonly List<MapPin> _marcas = new List<MapPin>();
        float _marcasEm;
        /// <summary>O alvo do pino sob o mouse (a rota dele aparece).</summary>
        Entity _marcaSobre;
        readonly List<Pino> _miniPinos = new List<Pino>();

        /// <summary>Medidas: milissegundos somados do mapa (minimapa, pinos, ficha do grupo), e quantos quadros.</summary>
        public static double MapaMs;
        public static int MapaQuadros;

        /// <summary>Testes e capturas: o painel, e o que ele mostra agora.</summary>
        public VisualElement Minimapa => _mini;
        public IReadOnlyList<MapPin> Marcas => _marcas;

        /// <summary>Um pino desenhado: o quadrado com o ícone (e, no mapa grande, o texto).</summary>
        sealed class Pino
        {
            public VisualElement Raiz, Icone;
            public Label Texto;
            public string Chave, Rotulo;
            public MapPin Marca;
        }

        static MapPaintSystem Pintura => Em.World.GetExistingSystemManaged<MapPaintSystem>();

        void BuildMinimapa()
        {
            _mini = Cozy.Moldura4(Cozy.Column(), Cozy.HudFundo, Cozy.HudContorno, Cozy.HudBrilho);
            _mini.name = "minimapa";
            _mini.style.position = Position.Absolute;
            _mini.style.width = MiniLargura;
            _mini.style.paddingLeft = _mini.style.paddingRight = _mini.style.paddingTop = _mini.style.paddingBottom = MiniBorda - Cozy.BordaJanela;
            _mini.pickingMode = PickingMode.Position;

            var cabecalho = Cozy.Row(0);
            cabecalho.style.marginBottom = 0;
            cabecalho.style.height = MiniCabecalho;
            cabecalho.style.paddingLeft = 7;
            cabecalho.style.paddingRight = 3;
            _miniNome = Cozy.Heading("", 15f, Cozy.Mel);
            _miniNome.name = "minimapa-lugar";
            _miniNome.style.flexGrow = 1;
            _miniNome.style.flexShrink = 1;
            _miniNome.style.overflow = Overflow.Hidden;
            _miniNome.style.textOverflow = TextOverflow.Ellipsis;
            _miniNome.style.whiteSpace = WhiteSpace.NoWrap;
            cabecalho.Add(_miniNome);
            _miniBotao = Cozy.Btn("", RecolherMinimapa, Cozy.BtnKind.Ghost, small: true);
            _miniBotao.name = "minimapa-recolher";
            _miniBotao.style.width = _miniBotao.style.height = 24;
            cabecalho.Add(_miniBotao);
            _mini.Add(cabecalho);

            _miniVista = new VisualElement { name = "minimapa-vista" };
            _miniVista.style.width = _miniVista.style.height = MiniLado;
            _miniVista.style.overflow = Overflow.Hidden;
            _miniVista.style.backgroundColor = Cozy.Contorno;
            _miniMundo = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            _miniMundo.style.position = Position.Absolute;
            _miniMundo.style.left = _miniMundo.style.top = 0;
            _miniVista.Add(_miniMundo);
            _miniTraco = Camada(_miniMundo);
            _miniTraco.generateVisualContent += ctx => DesenharRotas(ctx, MiniPonto, 2f, todas: false);
            _miniCamera = Camada(_miniVista);
            _miniCamera.generateVisualContent += DesenharCamera;
            _miniMais = Cozy.Txt("", 12f, Cozy.Creme);
            _miniMais.style.position = Position.Absolute;
            _miniMais.style.right = _miniMais.style.bottom = 3;
            _miniMais.style.backgroundColor = Cozy.CabecalhoFundo;
            _miniMais.style.paddingLeft = _miniMais.style.paddingRight = 4;
            _miniMais.style.display = DisplayStyle.None;
            _miniMais.pickingMode = PickingMode.Position;
            _miniVista.Add(_miniMais);
            _miniVista.RegisterCallback<WheelEvent>(e => { MinimapaEscala(e.delta.y > 0f); e.StopPropagation(); });
            _miniVista.RegisterCallback<ClickEvent>(e => ClicarMinimapa(e.localPosition, e.clickCount));
            _mini.Add(_miniVista);
            _hud.Add(_mini);
            MostrarMinimapa();
        }

        /// <summary>O sinal de menos ou de mais, desenhado (os ícones do atlas são o vermelho de tirar e o verde de pôr).</summary>
        static VisualElement Sinal(bool mais)
        {
            var sinal = new VisualElement { pickingMode = PickingMode.Ignore };
            sinal.style.width = sinal.style.height = 12;
            void Barra(float x, float y, float w, float h)
            {
                var b = new VisualElement { pickingMode = PickingMode.Ignore };
                b.style.position = Position.Absolute;
                b.style.left = x;
                b.style.top = y;
                b.style.width = w;
                b.style.height = h;
                b.style.backgroundColor = Cozy.Creme;
                sinal.Add(b);
            }
            Barra(0f, 4f, 12f, 4f);
            if (mais) Barra(4f, 0f, 4f, 12f);
            return sinal;
        }

        static VisualElement Camada(VisualElement em)
        {
            var c = new VisualElement { pickingMode = PickingMode.Ignore };
            c.style.position = Position.Absolute;
            c.style.left = c.style.top = c.style.right = c.style.bottom = 0;
            em.Add(c);
            return c;
        }

        /// <summary>Uma partida nova (ou carregada): nada do mapa da anterior fica (as entidades dela não valem aqui).</summary>
        void LimparMapa()
        {
            FecharGrupo();
            _seguirGrupo = null;
            _seguindoGrupo = _marcaSobre = Entity.Null;
            _mapaEscolha = null;
            _mapaCentro = new float2(float.NaN);
            _mapaZoom = 0;
            _marcas.Clear();
            _marcasEm = _miniLugarEm = 0f;
            _miniEm = new int2(int.MinValue);
            _miniVersao = _mapaVersao = -1;
        }

        void OnDestroy()
        {
            _miniImagem?.Soltar();
            _mapaImagem?.Soltar();
        }

        // ------------------------------------------------------------------ ações

        /// <summary>Recolhe (só o cabeçalho) ou abre; a escolha fica nas opções.</summary>
        public void RecolherMinimapa()
        {
            GameSettings.MiniOpen = !GameSettings.MiniOpen;
            Sounds.Ui(GameSettings.MiniOpen ? "open" : "close", 0.3f);
            MostrarMinimapa();
        }

        /// <summary>Com uma janela aberta, ou traçando um caminho (o mapa grande dele já está na tela), o minimapa fica
        /// recolhido, como os cartões que a janela cobriria; fechada, volta como estava.</summary>
        bool MiniRecolhidoSozinho => WindowOpen || _wayLayer != null;
        bool MiniAberto => GameSettings.MiniOpen && !MiniRecolhidoSozinho;
        bool _miniMostrado, _miniSozinho;

        void MostrarMinimapa()
        {
            bool aberto = MiniAberto;
            _miniMostrado = aberto;
            _miniSozinho = MiniRecolhidoSozinho;
            _miniBotao.style.display = MiniRecolhidoSozinho ? DisplayStyle.None : DisplayStyle.Flex;
            _miniVista.style.display = aberto ? DisplayStyle.Flex : DisplayStyle.None;
            _miniBotao.Clear();
            _miniBotao.Add(Sinal(!aberto));
            _miniEm = new int2(int.MinValue);
            _marcasEm = 0f;
        }

        /// <summary>Perto (1 ponto = 2 blocos) ou longe (8).</summary>
        public void MinimapaEscala(bool longe)
        {
            if (GameSettings.MiniFar == longe) return;
            GameSettings.MiniFar = longe;
            _miniEm = new int2(int.MinValue);
            _marcasEm = 0f;
        }

        /// <summary>Um clique no chão leva a câmera; o segundo (duplo) abre o mapa grande centrado ali.</summary>
        public void ClicarMinimapa(Vector2 local, int vezes)
        {
            CameraRig rig = Rig;
            if (rig == null) return;
            if (vezes >= 2)
            {
                AbrirMapaEm(_miniClique);
                return;
            }
            float2 centro = MiniLado * 0.5f;
            _miniClique = (int2)math.floor(new float2(rig.Focus.x, rig.Focus.z) + new float2(local.x - centro.x, centro.y - local.y) * _miniBlocos);
            LevarCamera(_miniClique);
        }

        /// <summary>A câmera até um ponto do mundo, no chão de lá (para de seguir quem seguia).</summary>
        void LevarCamera(int2 xz)
        {
            Rig?.JumpTo(new Vector3(xz.x + 0.5f, CameraRig.GroundHeight(Em, xz) + 1f, xz.y + 0.5f));
        }

        // ------------------------------------------------------------------ por quadro

        /// <summary>O mapa inteiro da tela, uma vez por quadro: o lugar do painel, o recorte, os pinos (a 2 Hz) e a
        /// ficha do grupo.</summary>
        void UpdateMapa()
        {
            long comeco = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_miniMostrado != MiniAberto || _miniSozinho != MiniRecolhidoSozinho) MostrarMinimapa();
            if (Time.unscaledTime >= _marcasEm || _marcasEm > Time.unscaledTime + MapRules.PinRefresh)
            {
                _marcasEm = Time.unscaledTime + MapRules.PinRefresh;
                if (MiniAberto || MapaGrandeAberto) MapPins.Collect(Em, GameSettings.MapLayers, _marcas);
                if (MiniAberto) PorPinosDoMinimapa();
                if (MapaGrandeAberto) PorPinosDoMapa();
                RefreshGrupo();
                LugarDoMinimapa();
            }
            UpdateMinimapa();
            MapaMs += (System.Diagnostics.Stopwatch.GetTimestamp() - comeco) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            MapaQuadros++;
        }

        void UpdateMinimapa()
        {
            CameraRig rig = Rig;
            if (rig == null) return;
            if (Time.unscaledTime >= _miniLugarEm || _miniLugarEm > Time.unscaledTime + 1f)
            {
                _miniLugarEm = Time.unscaledTime + 0.5f;
                string lugar = LugarDaCamera(rig);
                if (_miniNome.text != lugar) _miniNome.text = lugar;
            }
            if (!MiniAberto) return;
            float2 foco = new float2(rig.Focus.x, rig.Focus.z);
            int2 em = (int2)math.floor(foco / MapRules.MiniRepaint) * MapRules.MiniRepaint;
            float blocos = GameSettings.MiniFar ? MapRules.MiniFar : MapRules.MiniNear;
            MapPaintSystem pintura = Pintura;
            bool mudou = !em.Equals(_miniEm) || blocos != _miniBlocos;
            if (mudou || (pintura != null && pintura.Version != _miniVersao && Time.unscaledTime >= _miniPinturaEm))
            {
                int folga = Mathf.CeilToInt(MapRules.MiniRepaint / blocos), lado = MapRules.MiniPixels + 2 * folga;
                if (_miniImagem == null || _miniFolga != folga)
                {
                    _miniImagem?.Soltar();
                    _miniImagem = new MapaImagem(lado, lado);
                    _miniFolga = folga;
                    _miniMundo.style.width = _miniMundo.style.height = lado;
                    _miniMundo.style.backgroundImage = new StyleBackground(_miniImagem.Textura);
                }
                _miniEm = em;
                _miniBlocos = blocos;
                _miniOrigem = (float2)em - (MiniLado * 0.5f + folga) * blocos;
                if (_miniImagem.Pintar(pintura, _miniOrigem, blocos)) _miniVersao = pintura.Version;
                _miniPinturaEm = Time.unscaledTime + MapRules.PictureRefresh;
                if (mudou) PorPinosDoMinimapa();
            }
            float2 resto = (foco - _miniEm) / _miniBlocos;
            _miniMundo.style.translate = new Translate(-_miniFolga - resto.x, -_miniFolga + resto.y);
            OlharCamera(rig);
        }

        /// <summary>Do mundo para a imagem do minimapa (o norte, +z, para cima).</summary>
        Vector2 MiniPonto(float2 xz)
        {
            float2 p = (xz - _miniOrigem) / _miniBlocos;
            return new Vector2(p.x, MiniLado + 2f * _miniFolga - p.y);
        }

        /// <summary>O trapézio do chão que a câmera olha: os quatro cantos da tela na altura do foco.</summary>
        void OlharCamera(CameraRig rig)
        {
            if (!_camera) return;
            bool mudou = false;
            float longe = GameSettings.ViewRadius * 16f;
            for (int i = 0; i < 4; i++)
            {
                Ray raio = _camera.ViewportPointToRay(new Vector3(i == 1 || i == 2 ? 1f : 0f, i >= 2 ? 1f : 0f, 0f));
                Vector3 d = raio.direction;
                float t = d.y < -0.01f ? (rig.Focus.y - raio.origin.y) / d.y : float.MaxValue;
                Vector2 chao = new Vector2(d.x, d.z);
                float andar = chao.magnitude;
                // Quase na horizontal, o canto vai até onde o mundo é desenhado, não ao infinito.
                Vector2 desde = new Vector2(raio.origin.x - rig.Focus.x, raio.origin.z - rig.Focus.z);
                Vector2 p = desde + (andar > 1e-4f ? chao / andar * Mathf.Min(t * andar, longe + desde.magnitude) : Vector2.zero);
                var canto = new Vector2(MiniLado * 0.5f + p.x / _miniBlocos, MiniLado * 0.5f - p.y / _miniBlocos);
                if ((canto - _miniCantos[i]).sqrMagnitude > 0.25f) { _miniCantos[i] = canto; mudou = true; }
            }
            if (mudou) _miniCamera.MarkDirtyRepaint();
        }

        void DesenharCamera(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            foreach ((Color cor, float largura) in new[] { (Cozy.Contorno, 4f), (Cozy.Mel, 2f) })
            {
                p.strokeColor = cor;
                p.lineWidth = largura;
                p.BeginPath();
                p.MoveTo(_miniCantos[0]);
                for (int i = 1; i < 4; i++) p.LineTo(_miniCantos[i]);
                p.ClosePath();
                p.Stroke();
            }
        }

        /// <summary>
        /// Embaixo à direita, ao lado da barra quando cabe (senão, logo acima dela). Com uma ficha lateral
        /// aberta, sobe para o alto e a ficha começa embaixo dele. Recolhido, fica no canto.
        /// </summary>
        void LugarDoMinimapa()
        {
            float altura = _hud.layout.height, largura = _hud.layout.width;
            if (float.IsNaN(altura) || altura <= 0f) return;
            VisualElement ficha = FichaAberta();
            bool aberto = MiniAberto;
            float topo = TopoLivre + 4f;
            if (ficha != null)
            {
                float comeco = aberto ? topo + MiniAltura + 6f : topo;
                if (ficha.style.top.value.value != comeco) ficha.style.top = comeco;
            }
            AbrirEspacoNoAlto(ficha != null && aberto);
            if (ficha != null && aberto)
            {
                _mini.style.top = topo;
                _mini.style.bottom = StyleKeyword.Auto;
                _mini.style.right = 12;
                return;
            }
            float barra = _estandartes.TryGetValue("diario", out Cozy.Estandarte ultimo) ? ultimo.worldBound.xMax : largura;
            bool cabe = largura - barra >= MiniLargura + 6f;
            _mini.style.top = StyleKeyword.Auto;
            _mini.style.bottom = cabe ? 4 : BaseLivre;
            _mini.style.right = cabe ? 3 : 12;
        }

        VisualElement _colunaDoRelogio;
        bool _espacoNoAlto;

        /// <summary>Com o minimapa no alto, a previsão, o corte da vista, os alertas e os itens fixados (sob o relógio)
        /// passam para a esquerda dele, em vez de ficarem por baixo.</summary>
        void AbrirEspacoNoAlto(bool abrir)
        {
            if (_espacoNoAlto == abrir || _colunaDoRelogio == null) return;
            _espacoNoAlto = abrir;
            for (int i = 1; i < _colunaDoRelogio.childCount; i++) _colunaDoRelogio[i].style.marginRight = abrir ? MiniLargura - 4f : 0f;
            _layerLabel.style.width = abrir ? 84 : 112; // cabe à direita do aviso de perigo, que fica no meio
        }

        /// <summary>A ficha lateral à vista (o grupo, o caminho, o evento), ou null.</summary>
        VisualElement FichaAberta()
        {
            if (_grupoFicha != null && _grupoFicha.style.display != DisplayStyle.None) return _grupoFicha;
            VisualElement caminho = _wayLayer?.Q("caminho-ficha");
            return caminho ?? _eventSheet;
        }

        /// <summary>O nome do lugar que a câmera olha: o assentamento, a vila vizinha ou o acampamento por perto; senão a região.</summary>
        string LugarDaCamera(CameraRig rig)
        {
            EntityManager em = Em;
            int3 foco = (int3)math.floor((float3)rig.Focus);
            Entity colony = Colony.Ensure(em);
            var mapa = new SettlementMap();
            mapa.Refresh(em);
            Entity lugar = mapa.Of((float3)foco);
            if (lugar != mapa.Village || !MapPins.Outside(em, colony, mapa, foco)) return Settlements.Name(em, lugar);
            const float Perto = 48f;
            foreach (MapPin m in _marcas)
                if (m.Kind is PinKind.Town or PinKind.Camp or PinKind.Forest && math.distance(m.At.xz, ((float3)rig.Focus).xz) <= Perto) return m.Name;
            return NomeDaRegiao(foco.xz);
        }

        static string NomeDaRegiao(int2 xz)
        {
            int2 regiao = Regions.Of(xz) + 1;
            return $"Região {regiao.x}, {regiao.y}";
        }

        // ------------------------------------------------------------------ os pinos

        void PorPinosDoMinimapa()
        {
            if (_miniImagem == null || Rig == null) return;
            float2 foco = new float2(Rig.Focus.x, Rig.Focus.z);
            float lado = MiniLado + 2f * _miniFolga;
            // Dos grupos, os MostPins mais perto da câmera de cada parte; o resto vira um número no canto.
            int escondidos = Escolher(foco, _pinosEscolhidos);
            int n = 0;
            foreach (int i in _pinosEscolhidos)
            {
                MapPin marca = _marcas[i];
                Vector2 p = MiniPonto(marca.At.xz);
                if (p.x < 0f || p.y < 0f || p.x > lado || p.y > lado) continue;
                Pino pino = PegarPino(_miniPinos, n++, _miniMundo, grande: false);
                Vestir(pino, marca, grande: false);
                pino.Raiz.style.left = Mathf.Round(p.x - MiniPino * 0.5f);
                pino.Raiz.style.top = Mathf.Round(p.y - MiniPino * 0.5f);
            }
            for (int i = n; i < _miniPinos.Count; i++) _miniPinos[i].Raiz.style.display = DisplayStyle.None;
            _miniMais.style.display = escondidos > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (escondidos > 0)
            {
                _miniMais.text = "+" + escondidos;
                _miniMais.tooltip = $"Mais {escondidos} {(escondidos == 1 ? "grupo" : "grupos")} longe daqui";
            }
            _miniTraco.MarkDirtyRepaint();
        }

        readonly List<int> _pinosEscolhidos = new List<int>(), _pinosDaVila = new List<int>(), _pinosDosOutros = new List<int>();

        /// <summary>Os marcadores a desenhar, na ordem: todos os lugares e, de cada parte, os MostPins grupos mais
        /// perto deste ponto. Devolve quantos grupos ficaram de fora.</summary>
        int Escolher(float2 perto, List<int> escolhidos)
        {
            escolhidos.Clear();
            _pinosDaVila.Clear();
            _pinosDosOutros.Clear();
            for (int i = 0; i < _marcas.Count; i++)
            {
                if (_marcas[i].Kind is PinKind.Group or PinKind.Cart) _pinosDaVila.Add(i);
                else if (_marcas[i].Kind == PinKind.Other) _pinosDosOutros.Add(i);
                else if (_marcas[i].Kind != PinKind.Known) escolhidos.Add(i);
            }
            int fora = 0;
            foreach (List<int> lista in new[] { _pinosDosOutros, _pinosDaVila })
            {
                if (lista.Count > MapRules.MostPins)
                {
                    lista.Sort((a, b) => math.distancesq(_marcas[a].At.xz, perto).CompareTo(math.distancesq(_marcas[b].At.xz, perto)));
                    fora += lista.Count - MapRules.MostPins;
                    lista.RemoveRange(MapRules.MostPins, lista.Count - MapRules.MostPins);
                }
                escolhidos.AddRange(lista);
            }
            return fora;
        }

        Pino PegarPino(List<Pino> lista, int i, VisualElement onde, bool grande)
        {
            if (i < lista.Count)
            {
                lista[i].Raiz.style.display = DisplayStyle.Flex;
                return lista[i];
            }
            var pino = new Pino { Raiz = Cozy.Row(0) };
            pino.Raiz.style.position = Position.Absolute;
            pino.Raiz.style.marginBottom = 0;
            pino.Raiz.style.height = grande ? MapaPino : MiniPino;
            pino.Raiz.style.alignItems = Align.Center;
            pino.Raiz.style.justifyContent = Justify.Center;
            pino.Raiz.pickingMode = PickingMode.Position;
            if (!grande) pino.Raiz.style.width = MiniPino;
            else
            {
                pino.Raiz.style.paddingLeft = pino.Raiz.style.paddingRight = 4;
                pino.Texto = Cozy.Txt("", 12f, Cozy.Creme);
                pino.Texto.pickingMode = PickingMode.Ignore;
                pino.Texto.style.marginLeft = 4;
                pino.Texto.style.whiteSpace = WhiteSpace.NoWrap;
            }
            pino.Raiz.RegisterCallback<PointerEnterEvent>(_ => Sobre(pino.Marca.Target));
            pino.Raiz.RegisterCallback<PointerLeaveEvent>(_ => Sobre(Entity.Null));
            pino.Raiz.RegisterCallback<ClickEvent>(e =>
            {
                e.StopPropagation();
                Sounds.Ui("click", 0.3f);
                if (grande) EscolherNoMapa(pino.Marca);
                else AbrirMarca(pino.Marca);
            });
            onde.Add(pino.Raiz);
            lista.Add(pino);
            return pino;
        }

        void Sobre(Entity alvo)
        {
            if (_marcaSobre == alvo) return;
            _marcaSobre = alvo;
            _miniTraco.MarkDirtyRepaint();
            _mapaTraco?.MarkDirtyRepaint();
        }

        /// <summary>A cara de um pino: refeita só quando muda.</summary>
        void Vestir(Pino pino, in MapPin marca, bool grande)
        {
            pino.Marca = marca;
            string dica = DicaDaMarca(marca);
            if (pino.Raiz.tooltip != dica) pino.Raiz.tooltip = dica;
            Color borda = CorDaMarca(marca);
            string chave = $"{IconeDaMarca(marca)}|{borda}|{DosOrcs(marca)}";
            if (pino.Chave != chave)
            {
                pino.Chave = chave;
                pino.Icone?.RemoveFromHierarchy();
                pino.Icone = DesenhoDaMarca(marca, grande ? 18f : 16f);
                pino.Raiz.Insert(0, pino.Icone);
                pino.Raiz.style.backgroundColor = DosOrcs(marca) ? Cozy.TelhaEscura : Cozy.CabecalhoFundo;
                Cozy.Border(pino.Raiz, borda, 2f);
            }
            if (!grande) return;
            string rotulo = RotuloDaMarca(marca);
            if (pino.Rotulo == rotulo) return;
            pino.Rotulo = rotulo;
            pino.Texto.text = rotulo;
        }

        static bool DosOrcs(in MapPin m) => m.Kind is PinKind.Camp or PinKind.Taken or PinKind.WolfDen or PinKind.BearDen or PinKind.Known or PinKind.BannerOut
            || (m.Kind == PinKind.Other && m.Faction == TravelFaction.Orcs);

        /// <summary>A borda: mel para o que é da vila, terracota para o que parou, luta ou ameaça, creme para quem
        /// volta, e a cor da relação numa vila vizinha.</summary>
        static Color CorDaMarca(in MapPin m) => m.Kind switch
        {
            PinKind.Group => m.Fragile || m.State is PinState.Fighting or PinState.Stopped ? Cozy.Telha : m.State == PinState.Returning ? Cozy.Creme : Cozy.Mel,
            PinKind.Cart => Cozy.Telha,
            PinKind.Ruin => Cozy.CremeSuave,
            PinKind.Town => CorDaRelacao(m.Band),
            PinKind.Forest => Cozy.Broto,
            PinKind.Other => m.Faction == TravelFaction.Orcs ? Cozy.Telha : Cozy.Ceu,
            _ => DosOrcs(m) ? Cozy.Telha : Cozy.Mel,
        };

        static Color CorDaRelacao(TownBand faixa) => faixa switch
        {
            TownBand.War => Cozy.AlarmeVivo, TownBand.Rivals => Cozy.Telha, TownBand.Wary => Cozy.Ambar, TownBand.Cordial => Cozy.Creme,
            TownBand.Alliance => Cozy.Ceu, _ => Cozy.Broto,
        };

        /// <summary>O ícone da tarefa ou do lugar. PROVISÓRIO: os do atlas que já existem, até os oito da spec.</summary>
        static string IconeDaMarca(in MapPin m) => m.Kind switch
        {
            PinKind.Banner or PinKind.BannerOut => "icones/flag", PinKind.Outpost => "icones/tower", PinKind.City => "icones/house", PinKind.Taken => "icones/tower",
            PinKind.Ruin => "icones/stone", PinKind.Town => "icones/church", PinKind.Camp => "icones/campfire",
            PinKind.WolfDen or PinKind.BearDen => "icones/aviso", PinKind.Forest => "icones/arvore", PinKind.Known => "icones/aviso",
            _ => IconeDaTarefa(m.Task),
        };

        static string IconeDaTarefa(PinTask t) => t switch
        {
            PinTask.Cart => "icons/pouch", PinTask.Expedition => "icons/bussola", PinTask.Works or PinTask.Mend => "icones/hammer", PinTask.Assault => "icones/espadas",
            PinTask.Help => "icones/sword", PinTask.Rescue => "icones/heart", PinTask.Embassy => "icons/notepad", PinTask.Tribute => "icones/presente",
            PinTask.Move => "icones/house", PinTask.Home => "icones/flag", PinTask.Raid or PinTask.Patrol => "icones/espadas", PinTask.Clan => "icones/people",
            _ => "icones/people",
        };

        static VisualElement DesenhoDaMarca(in MapPin m, float tamanho) =>
            m.Stop == PinStop.Broken ? DesenhoDaRodaPartida(tamanho) :
            m.Heads > 0 ? Cozy.Icon(AnimalSheets.Of(m.Herd).Icon, Cozy.Mel, tamanho) : // EXTRA-7: a carroça que volta com animais
            m.Kind == PinKind.Cart || (m.Kind == PinKind.Group && m.Task == PinTask.Cart) ? Cozy.Icon("icons/pouch", Cozy.Mel, tamanho) : Cozy.IconeOu(IconeDaMarca(m), Cozy.Mel, tamanho);

        /// <summary>EXTRA-8, PROVISÓRIO: a roda partida, em quadradinhos, até o ícone próprio.</summary>
        static VisualElement DesenhoDaRodaPartida(float tamanho)
        {
            string[] grade = { "..####..", ".#..#.#.", "#...#..#", "####...#", "#...##..", "#..#.#.#", ".#.#..#.", "..#..#.." };
            var roda = new VisualElement { pickingMode = PickingMode.Ignore };
            roda.style.width = roda.style.height = tamanho;
            roda.style.flexShrink = 0;
            float passo = tamanho / grade.Length;
            for (int y = 0; y < grade.Length; y++)
            for (int x = 0; x < grade[y].Length; x++)
            {
                if (grade[y][x] != '#') continue;
                var b = new VisualElement { pickingMode = PickingMode.Ignore };
                b.style.position = Position.Absolute;
                b.style.left = x * passo;
                b.style.top = y * passo;
                b.style.width = b.style.height = passo + 0.5f;
                b.style.backgroundColor = Cozy.Telha;
                roda.Add(b);
            }
            return roda;
        }

        static string Quantos(int n, string um, string muitos) => n == 1 ? $"1 {um}" : $"{n} {muitos}";

        /// <summary>O texto do pino no mapa grande: "Caetano · 5 h", "expedição · 3 · 5 h", "ataque · 4 · em luta".</summary>
        static string RotuloDaMarca(in MapPin m)
        {
            switch (m.Kind)
            {
                case PinKind.Group:
                {
                    bool carroca = m.Task == PinTask.Cart && !string.IsNullOrEmpty(m.Name);
                    string texto = carroca ? m.Name + (m.People > 1 ? $" +{m.People - 1}" : "") : $"{MapPins.TaskName(m.Task)} · {m.People}";
                    string horas = m.State is PinState.Going or PinState.Returning or PinState.Sleeping or PinState.Eating ? MapPins.HoursText(m.Hours) : null;
                    if (horas != null) texto += " · " + horas;
                    if (m.State != PinState.Going) texto += " · " + MapPins.StateName(m.State, m.Stop);
                    return texto;
                }
                case PinKind.Cart: return $"{MapPins.StateName(m.State, m.Stop)} · {Quantos(m.Count, "pilha", "pilhas")}";
                case PinKind.Other: return $"{MapPins.TaskName(m.Task)} · {m.People}";
                case PinKind.Taken: return $"{m.Name} · {Quantos(m.Count, "dia", "dias")}";
                case PinKind.WolfDen or PinKind.BearDen or PinKind.Known: return "";
                default: return m.Name ?? "";
            }
        }

        string DicaDaMarca(in MapPin m)
        {
            switch (m.Kind)
            {
                case PinKind.Group:
                {
                    string quem = string.IsNullOrEmpty(m.Name) ? "" : " · " + m.Name;
                    string horas = MapPins.HoursText(m.Hours);
                    return $"{Capital(MapPins.TaskName(m.Task))}{quem} · {Quantos(m.People, "pessoa", "pessoas")}{(horas != null ? " · " + horas : "")}\n{Capital(MapPins.StateName(m.State, m.Stop))}{(m.Heads > 0 ? $" · com {AnimalSheets.Of(m.Herd).Noun.Count(m.Heads)}" : "")}";
                }
                case PinKind.Cart: return $"Carroça {(m.Stop == PinStop.Broken ? QuebradaHa(m.SeenAt) + (m.Patched ? " · já remendada" : "") : "parada · " + MapPins.StateName(m.State, m.Stop))}\n{Quantos(m.Count, "pilha", "pilhas")} na carroça";
                case PinKind.Other:
                {
                    double agora = Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;
                    float horas = (float)((agora - m.SeenAt) / (WorldTime.DayLength / 24.0));
                    return $"{Capital(MapPins.TaskName(m.Task))} · {m.People}\n{(horas < 0.1f ? "À vista" : "Visto há " + MapPins.HoursText(horas))}";
                }
                case PinKind.Taken: return $"{m.Name}\nTomado pelos orcs · {Quantos(m.Count, "dia", "dias")}";
                case PinKind.Ruin: return $"{m.Name}\nRuína";
                case PinKind.Town: return $"{m.Name}\n{Diplomacy.BandName(m.Band)}";
                default: return m.Name;
            }
        }

        /// <summary>Clicar num pino do minimapa abre a ficha do que ele marca; sem ficha, leva a câmera.</summary>
        void AbrirMarca(in MapPin m)
        {
            switch (m.Kind)
            {
                case PinKind.Group: case PinKind.Cart: AbrirGrupo(m.Target); return;
                case PinKind.Banner: OpenVillage(); return;
                case PinKind.Outpost: case PinKind.City: case PinKind.Taken: case PinKind.Ruin: _outpostSelected = m.Target; OpenWindow("postos"); return;
                case PinKind.Town: _townChosen = m.Target; OpenWindow("cidade", "Vizinhos"); return;
                case PinKind.Camp: OpenCamp(m.Count); return;
                default: LevarCamera((int2)math.floor(m.At.xz)); return;
            }
        }

        // ------------------------------------------------------------------ a rota

        /// <summary>
        /// A rota que falta aos grupos: a do pino sob o mouse e a do grupo aberto, tracejadas em mel, com os
        /// pontos que faltam (EXTRA-2) em quadrados; no mapa grande, também a dos outros da vila, mais fina.
        /// </summary>
        void DesenharRotas(MeshGenerationContext ctx, System.Func<float2, Vector2> ponto, float largura, bool todas)
        {
            if (todas)
                foreach (MapPin m in _marcas)
                    if (m.Kind == PinKind.Group && m.Target != _marcaSobre && m.Target != GrupoDestacado) DesenharRota(ctx, m.Target, ponto, largura * 0.6f, Cozy.CremeSuave);
            if (GrupoDestacado != Entity.Null && GrupoDestacado != _marcaSobre) DesenharRota(ctx, GrupoDestacado, ponto, largura, Cozy.Mel);
            if (_marcaSobre != Entity.Null) DesenharRota(ctx, _marcaSobre, ponto, largura, Cozy.Mel);
        }

        static void DesenharRota(MeshGenerationContext ctx, Entity grupo, System.Func<float2, Vector2> ponto, float largura, Color cor)
        {
            EntityManager em = Em;
            if (!em.Exists(grupo) || !em.HasComponent<TravelGroup>(grupo) || em.GetComponentData<TravelGroup>(grupo).Faction != TravelFaction.Village) return;
            DynamicBuffer<TravelStep> rota = em.GetBuffer<TravelStep>(grupo, true);
            TravelGroup t = em.GetComponentData<TravelGroup>(grupo);
            int inicio = math.max(0, (int)t.Progress);
            if (rota.Length - inicio < 2) return;
            const float Traco = 5f, Vao = 4f;
            PiorTrecho(grupo, out int piorDe, out int piorAte); // EXTRA-8: o que mais gasta, em terracota
            Painter2D p = ctx.painter2D;
            p.strokeColor = cor;
            p.lineWidth = largura;
            p.BeginPath();
            Vector2 de = ponto(((float3)rota[inicio].Cell).xz + 0.5f);
            float andado = 0f;
            for (int i = inicio + 1; i < rota.Length; i++)
            {
                Vector2 ate = ponto(((float3)rota[i].Cell).xz + 0.5f);
                float d = (ate - de).magnitude;
                if (d < 2f && i < rota.Length - 1) continue; // células demais para um ponto da tela
                for (float s = 0f; s < d;)
                {
                    float fase = Mathf.Repeat(andado + s, Traco + Vao), passo = Mathf.Min(d - s, fase < Traco ? Traco - fase : Traco + Vao - fase);
                    if (fase < Traco)
                    {
                        p.MoveTo(Vector2.Lerp(de, ate, s / d));
                        p.LineTo(Vector2.Lerp(de, ate, (s + passo) / d));
                    }
                    s += Mathf.Max(passo, 0.05f);
                }
                andado += d;
                de = ate;
            }
            p.Stroke();
            if (piorAte > 0)
            {
                p.strokeColor = Cozy.Telha;
                p.lineWidth = largura + 1f;
                p.BeginPath();
                p.MoveTo(ponto(((float3)rota[piorDe].Cell).xz + 0.5f));
                for (int i = piorDe + 1; i <= piorAte && i < rota.Length; i++) p.LineTo(ponto(((float3)rota[i].Cell).xz + 0.5f));
                p.Stroke();
            }
            if (!em.HasBuffer<TravelVia>(grupo)) return;
            int numero = 0;
            foreach (TravelVia v in em.GetBuffer<TravelVia>(grupo, true))
            {
                numero++;
                if (v.Index >= 0 && v.Index <= t.Progress) continue; // já passou por ele
                Vector2 c = ponto(((float3)v.Cell).xz + 0.5f);
                Quadrado(p, c, 15f, Cozy.Contorno);
                Quadrado(p, c, 11f, cor);
                ctx.DrawText(numero.ToString(), c + new Vector2(-3.2f, -7f), 11f, Cozy.Tinta);
            }
        }

        static void Quadrado(Painter2D p, Vector2 centro, float lado, Color cor)
        {
            float m = lado * 0.5f;
            p.fillColor = cor;
            p.BeginPath();
            p.MoveTo(centro + new Vector2(-m, -m));
            p.LineTo(centro + new Vector2(m, -m));
            p.LineTo(centro + new Vector2(m, m));
            p.LineTo(centro + new Vector2(-m, m));
            p.ClosePath();
            p.Fill();
        }
    }
}
