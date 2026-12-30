# Controle da interface (guia do Astra)

Fonte de verdade visual: `specs/GUIA-INTERFACE-ASTRA.md` (cópia do LEIA-ME), `specs/interface/padroes.json`,
`specs/interface/indice.json` e `specs/interface/equivalencias.json`. As pranchas (PNG/HTML/medidas) ficam
fora do repositório, em `D:/Projetos/stonehearth/Captures/Arte/Guia-Astra/`.

Estados: **portada** (segue a prancha com os componentes comuns), **só tema** (herda tokens, fonte, bordas
quadradas, botões, abas e o cabeçalho comum; o conteúdo interno ainda é o antigo), **pendente** (não herda
ou herda só em parte; precisa de trabalho no lote indicado).

Capturas Unity: geradas por `Tools/build/testar.ps1 -Grupo hud` (HudB, TradesMenu) e `-Grupo interface`
(as outras), na pasta `Capturas` do relatório da rodada (`%TEMP%\Aconchego-*\Capturas`).

## Como os próximos lotes usam a base (lote 1)

| Peça | Onde | Uso |
|---|---|---|
| Tokens do guia | `CozyTheme.cs` (valores) e `CozyGuia.cs` (os novos: `Contorno`, `Secao`, `Brilho`, `HudFundo`, `CabecalhoFundo`, `Selecao`, `Rotulo`, `Linha`, `Ganho`, `Falta`…; tamanhos `BordaJanela`, `AlturaCabecalho`, `LarguraFichaLateral`…) | `Cozy.X` em todo lugar; não criar cores soltas |
| Quadrado em tudo | `Resources/HearthTheme.tss` (`* { border-radius: 0 }`) e `Cozy.Border` | nada a fazer |
| Ícones do guia | `Resources/Sprites/icones/*.png` (28, Point, sem mipmap, sem compressão) | `Cozy.Icone("hammer", 36 ou 72)`; `Cozy.IconeOu("icones/x" ou "icons/x", tinta, tam)`; `Cozy.IconeFamilia(Cozy.Familia.Oficios)` |
| Cores de família | `Cozy.Tecido(f)`, `Cozy.Orla(f)` | cabeçalhos e detalhes da família |
| Moldura de seção | `Cozy.Moldura4(e)`, `Cozy.Panel(e)`, `Cozy.PainelHud(e)`, `Cozy.BrilhoInterno(e)` | janelas, diálogos, painéis do HUD |
| Cabeçalho de janela | `Cozy.Cabecalho(titulo, out rotulo, out icone, out extra, fechar, chaveIcone)` | a janela comum (`BuildWindow`) já usa |
| Aba | `Cozy.Aba(nome, icone, aberta, abrir, contagem)` | `Tabs()` da janela comum já usa |
| Seletor | `Cozy.Seletor(opcoes, escolhido, escolher, dicas, icones)`; `Cozy.Seg` (antigo, retematizado) | escolhas exclusivas |
| Cartão | `Cozy.Cartao(padding, escolhido)` | cartões de lista e de escolha |
| Linha de custo | `Cozy.LinhaCusto(item, precisa, tem)`, `Cozy.TextoCusto` | falta em terracota, parcial "1/2" |
| Tabela | `new Cozy.Tabela(colunas, larguras)` + `.Linha(celulas…)` | listas com colunas (moradores, pedidos, estoque) |
| Ficha lateral | `Cozy.FichaLateral(titulo, icone, fechar, out corpo, out rotulo)` | fichas de alvo no mundo (defesa-grupo, animais, oficinas) |
| Estandarte | `new Cozy.Estandarte(nome, icone, tecido, orla, clique)` (`Ativo`, `Disponivel(bool, motivo)`) | a barra B (`GameUI.HudB.cs`) |
| Menu de tecido | `Cozy.PainelTecido` (`ApontarPara(estandarte)`), `Cozy.EntradaTecido(...)` | o `_submenu` é um; cada submenu só põe o conteúdo |
| Pilha de alertas | `GameUI.Alertar(chave, icone, titulo, perigo, ate, abrir)`, `TirarAlerta(chave)` | avisos com decisão (Eventos, Defesa) entram aqui; chave igual não duplica |
| Sinal | `Cozy.Simbolo(Cozy.Sinal.X, cor, largura)` (`CozyPecas.cs`) | setas, pausa, seguir, fechar, certo e pegador em quadradinhos (as fontes do jogo não têm esses símbolos) |
| Botão do guia | `Cozy.BotaoGuia(texto, clique, tipo, antes, depois, altura, ligado)` | botões de 16 px; `Confirmar` é o verde de fechar um pedido |
| Poço, vitrine | `Cozy.Poco(padding)`, `Cozy.Vitrine(item, lado)` | o fundo escuro dentro de um cartão; a peça em destaque |
| Linha, ingrediente | `Cozy.LinhaGuia(icone, nome, nota, cor, direita)`, `Cozy.LinhaIngrediente(item, porPeca, precisa, tem)`, `Cozy.Parcial(precisa, tem)` | listas com miniatura; "2 / 3" em terracota, completo em verde |
| Qualidade | `Cozy.CorQualidade(q)`, `Cozy.NomeQualidade(q)`, `Cozy.Chances(chances)` | a cor de cada qualidade em todo lugar; a barra de chances |
| Lista de escolha | `Cozy.ListaEscolha(acima, altura)` + `Cozy.Opcao(retrato, nome, nota, direita, escolhida, clique)` | o que abre de um botão "Escolher" |
| Faixa livre | `GameUI.TopoLivre` (92) e `GameUI.BaseLivre` (170) | janelas e menus entre o HUD de cima e a barra |

## Inventário (ponto 9fc1cdc + lote 1)

Família = família do guia; Prancha = referência (ou "sem prancha: padrão X").

| Arquivo | Item | Família | Prancha | Estado | Captura |
|---|---|---|---|---|---|
| GameUI.HudB.cs | Barra B: dez estandartes na haste (BuildBarraB) | Base | hud | portada | hud-B-1600/1280/1920.png |
| GameUI.HudB.cs | Destaque único do comando aberto (AtualizarEstandartes) | Base | hud | portada | hud-B-oficios-*.png |
| GameUI.HudB.cs | Estandarte sem ação (Disponivel=false, motivo no tooltip) | Base | hud | portada | hud-B-nome-longo.png |
| GameUI.HudB.cs | Resumo da vila em cima à esquerda (nome, moradores, ânimo %, comida, moedas) | Base | hud | portada | hud-B-*.png, hud-B-vila-vazia.png |
| GameUI.HudB.cs | Relógio + clima + velocidade (❚❚ ½ 1× 2× 3×) | Base | hud | portada | hud-B-*.png |
| GameUI.HudB.cs | Previsão e Secura sob o relógio (Tempo C) | Base | sem prancha: painel do HUD | só tema | hud-B-*.png, tempo-C.png |
| GameUI.HudB.cs | Corte da vista (camadas), agora sob o relógio | Base | sem prancha: painel do HUD | só tema | hud-B-*.png |
| GameUI.HudB.cs | Pilha de alertas reabríveis sob o relógio | Base / Eventos | hud (guia: "pilha de alertas") | portada (só o cartão de perigo entra hoje) | hud-B-nome-longo.png |
| GameUI.HudB.cs | Itens fixados (rastreador) | Base | sem prancha: painel do HUD | só tema | — |
| GameUI.HudB.cs | Submenu Ofícios no tecido (profissões, contagem, apagadas) | Ofícios | oficios-menu | portada | oficios-menu-1600/1280/1920.png, trades-menu.png |
| GameUI.HudB.cs | Menu de tecido com ponta (todos os submenus) | Base | oficios-menu | portada (moldura) | hud-B-defesa.png, hud-B-construir.png |
| GameUI.Bottlenecks.cs / Janela.cs | Botão "travando" ao lado do relógio, e com janela aberta o sino com quantos avisos esperam atrás dela (o clique fecha a janela) | Cidade | cidade-travando | só tema | gargalos-B.png, hud-atras-da-janela.png |
| GameUI.Hud.cs | _hint (mensagem da ferramenta) | Base | sem prancha: faixa | só tema | — |
| GameUI.Hud.cs | _dock e Dock() (o Colocar antigo à esquerda), sem uso desde o lote 7 | — | — | pendente (código morto: apagar junto com o ToggleSubmenuConteudo antigo) | — |
| GameUI.Hud.cs | Quadro do aldeão selecionado (unit frame) e comerciante | Moradores | sem prancha: ficha-agora (resumo) | só tema (subiu acima da barra) | game-*.png |
| GameUI.Hud.cs | Tutorial, imigrante, encontro (cartões sob o resumo) | Eventos | sem prancha: diario-dias (cartão) | só tema | — |
| GameUI.Hud.cs | Boletins que somem | Diário | sem prancha: faixa | só tema | — |
| GameUI.Hud.cs | Moldura de janela + cabeçalho comum + abas + rodapé | Base | hud/oficios-mestre (cabeçalho) | portada (moldura) | hud-B-janela-cidade.png |
| GameUI.Hud.cs | kind "vila" (nome, estandarte, fogueira; mover bloqueado com motivo) | Cidade | sem prancha: cidade-geral | só tema | — |
| GameUI.Hud.cs | kind "expedicao" | Comércio e logística | vizinhos-lista | só tema | — |
| GameUI.Workshop.cs | kind "oficina", receitas e pedido: cabeçalho com quem trabalha nela, busca, grade por tipo de peça, filtro, ingredientes para a quantidade, Fazer/Manter/Repetir, pé com o que falta | Ofícios | oficios-auto | portada | oficios-auto-1600/1280/1920.png, oficios-(ofício)-(item)-1600.png |
| GameUI.Workshop.cs | Escolha de artesão (ArtisanBox): Automático com a faixa de chances, lista com a chance de épica, apagado quem não tem nível | Ofícios | oficios-escolha | portada | oficios-escolha-*.png |
| GameUI.Workshop.cs | Artesão reservado: nível e chance de cada qualidade | Ofícios | oficios-mestre | portada | oficios-mestre-*.png |
| GameUI.WorkshopQueue.cs | Fila inteira: arrastar, pausar, cancelar, todos/parados, pedido escolhido com fase, artesão, melhor peça do estoque (autoria), urgência e quantidade | Ofícios | oficios-fila (sem o seletor de ofícios) | portada | oficios-fila-*.png, oficios-fila-escolha-*.png |
| GameUI.Workshop.cs | Estados vazios: sem profissional, sem oficina, sem material, busca sem resultado, fila vazia | Ofícios | sem prancha: padrão da oficios-auto | portada | oficios-vazio-1600.png, oficios-fila-vazia-1600.png, oficios-busca-vazia-1600.png |
| GameUI.Workshop.cs | Aberta de uma oficina do mundo: mover, guardar, excluir e quem usa, no cabeçalho | Ofícios | sem prancha: padrão da oficios-auto | portada | oficios-estacao-1600.png, oficios-estacao-uso-1600.png, oficios-estacao-cantaria-1600.png |
| GameUI.WorkshopQueue.cs | Fila de todas as oficinas (do painel Travando), com uma aba por oficina | Ofícios | oficios-fila (abas) | portada | oficios-parados-1600.png |
| GameUI.Workshop.cs | PotionUse: efeito, uso e reserva no pedido de poção | Mundo/oficinas | oficios-mestre (Alquimia B: os cartões por poção ficam para o lote de Mundo) | só tema | oficios-alchemist-healingpotion-1600.png |
| GameUI.Diario.cs | Diário: Dia a dia (um quadro por dia, filtros) e Livro da vila (o que ficou marcado, os que se foram, os números) | Diário | diario-dias, diario-livro | portada | cidade-diario-*.png, cidade-livro-*.png |
| GameUI.Mapa.cs | kind "cidade" aba Mapa (EXTRA-4): grade de regiões e pintura aproximada, camadas, pinos com nome, cartão do pino ao lado, expedição (+ sem cartógrafo) | Vizinhos | vizinhos-mapa, Mapa-Grupos-A | portada | mapa-grande-*.png |
| GameUI.Minimapa.cs | Minimapa (EXTRA-4): cabeçalho com o lugar, recolher, duas escalas, trapézio da câmera, pinos | HUD | sem prancha: moldura do HUD e pinos de Mapa-Grupos-A | portada | mapa-mini-*.png |
| GameUI.Grupo.cs | Ficha do grupo em viagem e da carroça parada (EXTRA-4): estado, caminho, gente, carga, lados da luta, Seguir, Chamar de volta com as escolhas | Comércio e logística | Atacar-Fora-A, Carroca-A, defesa-grupo | portada | mapa-ficha-*.png, mapa-volta-*.png |
| GameUI.Carroca.cs | Ficha da carroça (EXTRA-8): estado, conta da viagem, limite do conserto, consertar agora, eixo de bronze, mandar assim mesmo; quebrada, as três ordens com o custo | Comércio e logística | Carroca-A, Atacar-Fora-A | portada | carroca-*.png |
| GameUI.Hud.cs | PolicyRow (regras de comer/dormir) na parte Tesouro e regras | Cidade | sem prancha: filtros | portada | cidade-tesouro-1600.png |
| GameUI.Hud.cs | ToggleSubmenu: botões antigos (AddSubButton/AddGroup), inalcançável | — | — | pendente (código morto: apagar num lote) | — |
| GameUI.Town.cs | aba Geral: o lugar escolhido, a faixa da vila e as partes Resumo, Rumo, Tesouro e regras, Governo e Postos | Cidade | cidade-geral | portada | cidade-geral-*.png, cidade-geral-escolha-1600.png, cidade-tesouro-1600.png, cidade-postos-*.png |
| GameUI.Town.cs | aba Estoque: um quadro por lugar, busca e tipos com contagem | Cidade | cidade-estoque | portada | cidade-estoque-*.png, cidade-lugares-estoque-1600.png |
| GameUI.Town.cs | aba Metas: o crescimento da vila, as metas e os guias | Cidade | cidade-geral (quadros) | portada | cidade-metas-*.png |
| GameUI.Vizinhos.cs | Vizinhos: Vilas conhecidas (ficha, pedido, encomendas, caravana), o mercador na vila (+ vazio) | Vizinhos / Comércio | vizinhos-lista | portada | cidade-vizinhos-*.png, cidade-vizinhos-pedido-1600.png, cidade-mercado-1600.png |
| GameUI.Bottlenecks.cs | aba Travando: um quadro por lugar, o botão que leva até o problema e a lua que silencia | Cidade | cidade-travando | portada | cidade-travando-comeco-1600.png, cidade-lugares-travando-1600.png, gargalos-B.png |
| GameUI.Governo.cs | Rumo (postura e ação dela, caminhos) e Governo (escolha e em uso) | Cidade | sem prancha: quadros e placas da cidade-geral | portada (a versão A do Felipe continua sem escolha, I-018) | cidade-rumo-*.png, cidade-governo-*.png |
| GameUI.Outposts.cs | kind "postos" (cartões, colunas, vazio, fundar bloqueado) | Comércio e logística | Postos B (três cartões e ficha) | só tema | outposts-B.png |
| GameUI.Outposts.cs | F-016 (22/12): na ruína, "O que sobrou" (itens, ida e volta) e `Cozy.Seletor` Buscar/Ignorar; a decisão pendente na pilha de alertas (`Alertar("ruina-…")`, abre os Postos nela) | Comércio e logística | sem prancha: seção na ficha da ruína | só tema | — |
| GameUI.Outposts.cs | kind "fundar" | Comércio e logística | Fundar posto A | só tema | outposts-found-A.png |
| GameUI.Outposts.cs | Etiqueta do marco do posto | Comércio e logística | sem prancha: etiqueta | só tema | — |
| GameUI.City.cs | Carta de cidade, prefeitura, diretriz, produto, lotes e decisões (na aba Geral e na janela Postos) | Cidade | prefeito | portada (a planta fantasma e o título de capital ficam em I-019) | cidade-carta-1600.png, cidade-prefeito-1600.png, cidade-prefeito-trocar-1600.png |
| GameUI.Diplomacy.cs | Diplomacia: a relação, as propostas, os presentes e quem leva | Vizinhos | vizinhos-tratado | portada | cidade-diplomacia-*.png |
| GameUI.Ambush.cs | Escolta, Mandar ajuda, linhas de emboscada | Defesa / Eventos | defesa-ordens | só tema | — |
| GameUI.Discovery.cs | Diário de exploração (aba Mapa) | Vizinhos | vizinhos-mapa | só tema | — |
| GameUI.Colher.cs | Submenu Colher, no tecido verde da família | Colher e Zonas | colher | portada | colher-1600/1280/1920.png |
| GameUI.Colher.cs | Submenu Zonas e o cartão acima: Estoque (tudo ou um tipo), Campo (culturas), Pasto (ovelhas ou gado, área e capacidade ao arrastar), Galinheiro e Caça (poupar fêmeas, remover) | Colher e Zonas | zonas-estoque, zonas-campo, zonas-ovelhas, zonas-gado, zonas-galinheiro, zonas-caca | portada | zonas-*.png |
| GameUI.Strips.cs | Submenu Defesa (alerta, postura, reunir, vigia, patrulhas, milícia, perigo, ataque) | Defesa | defesa-ordens, defesa-milicia, defesa-atacar | só tema (no tecido) | defense-menu.png, hud-B-defesa.png |
| GameUI.Colocar.cs | Colocar: categorias, busca, grade com a miniatura do modelo e o custo, e a faixa com a peça na mão (o que falta, Como fazer, modelo, madeira) | Colocar | colocar-oficinas, colocar-cercas | portada (só a cerca e o portão que existem) | colocar-*.png |
| GameUI.Obras.cs | Construir: categorias, ferramentas, o pergaminho das opções, o projeto com a conta, e a faixa recolhida enquanto se desenha | Construir | construir-comodo, construir-janela | portada (sem janela 1 × 1 nem acabamento, que não existem) | construir-*.png |
| GameUI.Patrol.cs | Traçar ronda (sobreposição, faixa, guardas livres, cartão da rota; EXTRA-2: milícia convocada na lista, com "Milícia") | Defesa | defesa-grupo | só tema | patrol-menu.png |
| GameUI.Route.cs | Ficha do caminho (EXTRA-2): mapa do conhecido com os trechos e a rota livre, `Cozy.FichaLateral` com `Cozy.Tabela` dos trechos, rótulos de chão, falta e escada, total e diferença para a rota livre, `Cozy.LinhaCusto` das toras, Construir, Concluir/Guardar/Mudar, Usar o caminho livre; botão "Traçar caminho" no ataque, na ajuda, no reforço e na linha do posto, na expedição, no emissário, no ataque a uma vila, no tributo, na linha da vila vizinha e na ficha de quem viaja | Comércio e logística / Defesa | Caminho-B (adaptada ao guia) | portada | caminho-B.png |
| GameUI.Citizens.cs | kind "moradores": Lista (busca, filtros com contagem, por nome, ofício ou família, páginas), Doentes, Famílias (+ vazio) e Trabalhos com a milícia | Moradores | moradores-lista, moradores-doentes, moradores-familias, moradores-trabalhos | portada | moradores-lista-*.png, moradores-doentes-*.png, moradores-familias-*.png, moradores-trabalhos-*.png |
| GameUI.Ficha.cs | kind "ficha" de uma pessoa: cabeçalho, Agora e pé (a ficha de objeto, em ObjectIdentity, continua só tema) | Ficha | ficha-agora | portada | ficha-*-agora-*.png |
| GameUI.FichaVida.cs | aba Vida (traços, marcas, família, amigos, o que viveu) e a faixa da doença | Ficha | ficha-vida, ficha-agora | portada (as faixas de poção e de calor continuam só tema) | ficha-*-vida-*.png |
| GameUI.TradeTree.cs | Árvore de ofícios no lugar da ficha, com o que o ofício pede ao lado | Ficha | profissao-bloqueada, profissao-liberada | portada | profissao-*.png, sheet-trades*.png |
| GameUI.Forest.cs / Swamp.cs / Volcano.cs | Druida, floresta, bruxa, Mago, altar, tesouro e oferenda: na aba Ordens da ficha, que só aparece quando há alguma | Ficha | sem prancha: caixas da ficha-agora | só tema | |
| GameUI.Gearbox.cs | kind "cama", "maquina", "caixa" (+ removida) | Mundo/oficinas | sem prancha: defesa-grupo (ficha contextual) | só tema | — |
| GameUI.Stall.cs | kind "barraca" abas Balcão e Preços (+ sem produtos) | Comércio | cidade-estoque | só tema | — |
| GameUI.Storage.cs | kind "armazem" (+ item a item) | Comércio e logística | cidade-estoque | só tema | storage-*.png |
| GameUI.Pen.cs | kind "cercado", rebanho, "animal", "arvore", "moita", "rocha" | Mundo, animais | moradores-familias (cercado), defesa-grupo | só tema | pen-*.png |
| GameUI.Zones.cs | kind "campo", "selvagem" | Colher e Zonas / Mundo | zonas-campo, defesa-grupo | só tema | wild-*.png |
| GameUI.Site.cs | kind "escada", "instalar", "obra", "chao" | Construir / Mundo | construir-comodo | só tema | — |
| GameUI.House.cs | kind "casa" | Construir | construir-comodo | só tema | — |
| GameUI.Fire.cs | kind "fogueira" (clique na fogueira; EXTRA-10) | Cidade | cidade-geral (blocos) | só tema | fogueira-ficha-1.png, fogueira-ficha-2-obra.png, fogueira-ficha-nivel-N.png |
| GameUI.Camp.cs | kind "acampamento" (ao lado do campo) | Defesa | defesa-grupo | só tema | acampamento-A.png |
| GameUI.Volcano.cs | kind "dragao" | Eventos | defesa-grupo | só tema | — |
| GameUI.RecipeTree.cs | "Como fazer" (material em degraus, quem faz, onde) | Ofícios | oficios-mestre (wiki de receitas) | portada | oficios-como-fazer-1600/1280/1920.png, workshop-tree.png |
| GameUI.Balloons.cs | Balões de fala, pensamento, ânimo, mercado | Mundo | sem prancha: etiqueta | pendente (cores próprias, revisar no lote Mundo) | balloons-*.png |
| GameUI.TaskMarks.cs | Marcas de tarefa no mundo | Mundo | sem prancha: etiqueta | pendente (revisar no lote Mundo) | — |
| GameUI.Draft.cs | Setas do projeto | Construir | construir-comodo | pendente | — |
| GameUI.cs | Etiquetas de nome, medida de arrasto, balão do capturado, etiqueta do campo | Mundo | sem prancha: etiqueta | só tema | — |
| GameUI.cs | Cartão de perigo (pausa) + entrada na pilha de alertas | Eventos | defesa-ordens (faixa/alerta) | só tema + pilha | — |
| GameUI.cs | Tooltip do jogo | Base | sem prancha: cartão escuro | portada | sheet-*.png (PinTooltip) |
| GameUI.cs | FPS (F3) | — | — | só tema | — |
| GameUI.cs | Pausa, Como jogar, Atalhos, Salvar como, Derrota | Início e configurações | cidade-geral (diálogo) | só tema (título no cabeçalho comum) | game-pause.png |
| GameUI.cs | Menu principal, Mundos, Criar mundo, Configurações, Escolher aldeões, Carregar, Carregando, Geração, Escolher região | Início e configurações | moradores-familias, cidade-geral, vizinhos-mapa | só tema (sem barra fora da partida) | menu-*.png |
| GameUI.Banner.cs | Onde fica a vila (escolha do estandarte e etiqueta do local) | Início | vizinhos-mapa | só tema | berco-A.png |
| GameUI.Dev.cs | Controles de teste (F9) | — | — | só tema | — |

Totais (linhas acima, cada linha pode juntar vários estados do mesmo painel): 83 linhas; **portada 41** (Ofícios no lote 2; Cidade, Vizinhos e Diário no lote 3; Moradores no lote 4; Ficha no lote 5; Construir, Colocar, Colher e Zonas nos lotes 6 a 8; a ficha do caminho, EXTRA-2; o mapa, o minimapa e a ficha do grupo, EXTRA-4; a ficha da carroça, EXTRA-8),
**só tema 37**, **pendente 5** (incluindo o código morto do ToggleSubmenu e do _dock, e as etiquetas no mundo).

## Lacunas registradas

- A pilha de alertas recebe o cartão de perigo (o único aviso com pausa) e, desde 22/12, a decisão do que sobrou na ruína de um posto (F-016, sem pausa). Os avisos de
  `origin/feat/telas-defesa` (`GameUI.Avisos.cs`, "Avisos A") devem entrar via `Alertar`/`TirarAlerta`.

## Comparação do lote 1 com as pranchas (capturas reais, 22/12)

Bate com `hud` e `oficios-menu`: dez estandartes na ordem e nas cores das famílias, ícones de 72 px
nítidos (Point), haste, contorno com ponta, orla e faixa do nome; o ativo sobe 10 px, contorno claro e
faixa mel, um só por vez; resumo da vila à esquerda (bandeira, nome em mel, moradores, ânimo em %,
moedas); relógio à direita com sol, dia, hora, estação e velocidade; o menu de tecido pendurado na vara,
orla lateral, bainha clara e a ponta no centro do estandarte (testado: erro &lt; 2 px em 1280, 1600 e 1920);
grade de ofícios em quatro colunas com "N aldeões" e "Sem profissional" apagado; "x de y disponíveis".

Diverge (de propósito ou por limite): velocidades do jogo (❚❚ ½ 1× 2× 3×, não 4×); o resumo mostra
também a comida; sob o relógio ficam a previsão, o corte da vista, a pilha de alertas e os itens fixados
(e o botão "travando" à esquerda dele), que a prancha não tem; fontes Baloo 2 / Nunito no lugar de
Georgia / Segoe UI; o degradê do tecido em seis faixas (luz em blocos); as bordas diagonais da ponta
saem suavizadas pelo Painter2D; o FPS (F3) fica no canto de baixo à esquerda, com largura limitada, fora do resumo da vila, do relógio, dos alertas e da barra (lacuna X-004, 22/12; antes ficava em cima ao centro, por cima do resumo); a ficha do aldeão agora rola dentro da
janela (ela cabe entre o HUD e a barra, que fica acessível).

## Lotes 3, 4 e 5 (26/12)

Peças novas em `CozyPecas.cs`: `Faixa`, `Quadro` (cartão com a faixa da família), `Placa`, `Filtro` (com contagem), `Medida`,
`Numero`, `Entrada` (o nome e a nota quebram em vez de sair cortados) e `Caixa` (marcada, vazia ou em parte).

- **Cabeçalho na cor da família** e **o que a janela cobre**: `GameUI.Janela.cs`. Um cartão do HUD que ficaria cortado atrás
  de uma janela se recolhe inteiro, o tempo dele para, e o sino ao lado do relógio diz quantos esperam.
- **Um fato, um lugar**: o ataque aparece no cartão que para o jogo; fechado o cartão, vai para o alerta sob o relógio. Nunca
  vira cartão à esquerda. O encontro (a pergunta de alguém) também não repete a notícia embaixo do próprio cartão.
- **Diverge das pranchas**: a janela tem 638 px de altura livre entre o HUD e a barra (as pranchas usam até 770), por isso
  Moradores tem páginas e a ficha com doença rola um pouco; Baloo 2 e Nunito no lugar de Georgia e Segoe UI; a ficha não
  tem a aba Equipamentos (a mecânica não existe, I-005) nem "Levar à enfermaria" (não há essa ordem no jogo).

## Lotes 6, 7 e 8 (26/12)

Peças novas em `CozyObras.cs`: `PainelObra` (a madeira com a faixa da família), `Trilho` e `ItemTrilho`, `FolhaOpcoes` (o pergaminho),
`Peca`, `BotaoTecido`, `CartaoAcima` e `Imagem`. `PainelTecido` ganhou `Cor` (a família tinge o pano) e `SemPano`.

- **O cursor diz antes**: o custo com o que há no estoque, quanto cabe, ou por que não dá, numa placa junto do mouse (`ToolController.Nota.cs`).
- **O mundo fica livre para desenhar**: escolhida uma peça, o Colocar se recolhe numa faixa; com uma ferramenta de Construir na mão, sair
  do painel para o mundo o recolhe, e "Opções" o abre. As pranchas não mostram esse estado.
- **Miniaturas do próprio modelo** (`VoxPortrait.Model`) nas peças sem ícone aprovado, nas janelas e nas culturas.
- **Diverge das pranchas**: Cômodo tem também piso, cobertura e lados abertos (em partes, como o jogo já tinha); a janela é só de 2 × 2, sem
  acabamento; em Criação há uma cerca e um portão (os outros modelos esperam a arte); o grupo Marcos não existe mais (saiu com o santuário);
  o gado usa o desenho da interface, porque o modelo dele entra com a arte.
- **Cômodo e Sobrado voltaram ao menu**: tinham saído em 17/12, e a prancha aprovada em 22/12 os traz. Parede, piso e blocos continuam livres.
- **A cerca só marcada já conta** (27/12): o pasto não passa por cima dela, como já não passava pela pronta, e ela fecha o cercado para o clique.
- **Conferido em 27/12**: grupo `interface` 44 de 44, nas três resoluções, sem texto cortado.

## Comprar animais (EXTRA-7, 27/12)

`GameUI.Animais.cs`, sem prancha própria, com as peças do guia: a oferta abre dentro de Vizinhos, como Negociar (preço, quanto tem, a chance de ter casal, Encomendar, Buscar com a carroça, e o motivo escrito embaixo do botão apagado). A ficha do cercado diz o que vem e tem Comprar; o Travando também. A lista de vilas passou de 300 para 332 px, para o nome mais comprido caber. A ficha do cercado ainda é a de 19/12, fora do guia.
