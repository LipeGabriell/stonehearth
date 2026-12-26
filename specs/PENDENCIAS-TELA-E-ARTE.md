# Pendências de tela e de arte

O que cada lote implementado deixou esperando o Felipe: telas que pedem mockup com 2 ou 3 versões, e arte que está provisória. Atualizado a cada lote integrado. Começado em 18/12.

## Telas já escolhidas pelo Felipe

Artefato de telas: https://claude.ai/artifact/GAPfxJ5KCts1w4gU1vXnLD. Cópia das pranchas escolhidas (HTML e imagem) em `specs/mockups/`.

| De onde | Tela | Escolha | Estado no jogo |
| --- | --- | --- | --- |
| H2-1 posto | Lista e ficha de postos | **B · Cartões em cima, ficha embaixo** (19/12) | No jogo (19/12), janela "postos" aberta pelo botão "Postos" da aba Geral da Cidade. Diferente do mockup: o contador 3/3 conta postos planejados, a caminho e fundados; "Mandar morador" e os dois "Mudar" abrem listas na própria ficha (o mockup não mostrava o que abrem); "Não trazer" mostra o ícone de cadeado (não há ícone próprio); cartões de ruína e de posto desfeito aparecem na fila. Captura `outposts-B.png` (teste `GameDemoCapture.OutpostWindows`, grupo interface) comparada em 19/12: mesma disposição; o cartão único ocupava a largura toda (corrigido para um terço, sem nova captura) |
| H2-1 posto | Fundar posto | **A · Uma janela: grupo e carga lado a lado, lugar à vista** (19/12) | No jogo (19/12): o marco vai na mão (ferramenta) com etiqueta verde/vermelha ao lado do cursor; o clique abre a janela à esquerda com a etiqueta do lugar ao lado. Diferente do mockup: "N de 24 pilhas" conta pilhas de até 20 de um item (no mockup cada item contava 1); os itens oferecidos são toras, as comidas que a vila tem, cama, picareta, machado, enxada, pedra, grão, baú e carrinho; "Semente" não existe como item. Captura `outposts-found-A.png` comparada em 19/12: mesma disposição; a etiqueta do lugar no mundo não aparece na captura (o lugar fica fora do quadro da câmera da captura) |
| H2-5 seca | Previsão do tempo com a Secura | **C · o canto discreto sob o relógio** (previsão em ícones e o número da Secura), comentado "curti mto" no artefato em 19/12. A faixa de aviso no topo, da mesma prancha, espera confirmação. | No jogo (19/12): o relógio numa linha (céu em ícone, hora, "estação · dia N") e embaixo um painel com 4 dias de previsão em ícones, um traço e a gota com o número da Secura. Diferente do mockup: o dia em que a seca começa e a Secura dos próximos dias ficam só na dica do painel; neblina e vento usam o ícone de nuvem (não há ícone próprio). Captura `tempo-C.png` (`GameDemoCapture.WeatherCorner`) comparada: mesma disposição |
| H1-1 acampamento | Ficha do acampamento orc | **A · Ficha ao lado do acampamento, ao clicar nele** (19/12) | No jogo (19/12): abre ao clicar no chão do acampamento (até 8 blocos do totem) ou em "Ver acampamento" da faixa de Defesa, e acompanha o acampamento na tela. Chips "visto há N h por [nome]" e "N blocos a [direção]"; Guerreiros, Suprimento e Alerta em barras com a palavra (traço em 75 no alerta); totem, depósito com pilhas, jaula vazia ou com o preso, tendas; Pedágio (só com o bando se reunindo) e Atacar. Os números saíram da faixa de Defesa. Diferente do mockup: "Atacar" abre a faixa de Defesa, onde ficam os botões por objetivo e "Retomar o estandarte" (a escolha de quem vai espera mockup); chip "patrulha fora" quando a patrulha está fora (o mockup não tinha lugar para isso); guerreiros "cerca de N" ou "?" quando ninguém viu no último dia. Captura `acampamento-A.png` (`GameDemoCapture.CampSheet`) comparada: mesma disposição |
| BASE-4 mundo | Escolha do estandarte | **A · Terras da vila com contorno; fora, escurecido** (19/12). No jogo o texto passa de "berço" para "terras da vila". | No jogo (19/12): a borda das terras da vila (o círculo do berço sobre o chão) em mel, o resto escurecido, "Terras da vila" no alto da borda que está na tela; o clique escolhe o lugar (base mel) com a etiqueta "Estandarte aqui" (fauna, minério e "rio a N blocos", verde até 100); sob o cursor, num lugar recusado, o motivo em vermelho ("fora das terras da vila"); embaixo "Onde fica a vila" e "Fincar o estandarte". Diferente do mockup: as terras são um círculo, não um retângulo; ficam "Voltar ao menu", "Outro mapa" e a semente nos cantos de baixo; saíram o título "Fundar vila" e o cartão da região. Captura `berco-A.png` (`GameDemoCapture.BannerLands`) comparada: mesma disposição; a neblina do fim da área desenhada cobre o alto |
| H3-5 gestão | O que está travando | **B · Aba da Cidade, agrupado por lugar**, com o botão e a contagem no HUD (19/12). As abas Estoque e Transporte da mesma janela ainda pedem mockup. | No jogo (19/12): aba "Travando" (ícone de aviso) depois de Geral; a vila à esquerda e cada posto fundado à direita, com a contagem; linha com ícone, o que e onde, "grave" (falta comida, sem cama) e a lua que silencia por 3 dias; o clique leva ao lugar ou à tela que resolve; "Nada travando em [lugar]" quando vazio. Botão com o aviso e a contagem à esquerda do relógio. Linhas: falta comida (menos de 2 dias), N sem cama, obra parada (1 dia sem avançar), pedidos parados (6 h), N à toa, item sem lugar (6 h), carroça do posto parada (6 h), cercado sem casal, pasto acaba. Diferente do mockup: não há aba Transporte (espera mockup), e ficam as abas Diário e Mapa; faltam "carga esperando" (pede `WaitingSince`), "acabando" (pede `StockFlow`) e cidade desligada (H3-1); sem atalho G (é de Seguir); as linhas silenciadas e os tempos não vão para o save. Captura `gargalos-B.png` (`GameDemoCapture.StuckPanel`) comparada: mesma disposição; a janela Cidade tem 900 de largura (o mockup, 1120) |
| EXTRA-1 rebanho | Ficha do cercado | **A · Janela com cada animal à vista** (19/12) | No jogo (`GameUI.Pen.cs`, `HerdWindow`): topo com "N de teto" e casal; rebanho em quadrados (moldura baga para fêmea, azul para macho; filhote menor com a idade; nome e amiga/amigo); Comida com barras de pasto e cocho e "Mudar o rebanho"; Dá; Excedente em segmento, manter machos com − e +, choco como chave no galinheiro; tratador e "Desfazer cercado". Diferenças: filhote com moldura fina em vez de tracejada (UI Toolkit não traceja), ícone da ovelha também para o gado, ícones genéricos em Comida (trigo, folha), Dá (bolsa, maçã) e Excedente (moedas) |
| H3-4 e H2-5 | Ficha do aldeão com vida, família e doença | **C · Duas abas: Agora (a B2 já escolhida, com a faixa de doença) e Vida (traços, marcas, árvore da família, amigos, o que viveu)** (19/12) | Feita: duas abas, a aba lembrada; faixa de febre/resfriado; árvore com mortos em cinza e clique na ficha; "O que viveu" só com o que o diário (40 linhas da vila) e o livro dos mortos guardam. Sem "Levar à enfermaria" nem "Dar poção" (não existem) |

## No artefato, esperando a escolha do Felipe

### Mockups publicados em 20/12, esperando a escolha

| Página no artefato | Pranchas |
| --- | --- |
| Atacar o acampamento | Atacar A/B; Grupo fora A/B |
| Estandarte e derrota | Tomado A/B; Com os orcs A/B; Derrota A/B |
| Posto atacado | Atacado A/B; Posto tomado |
| Carroça e caminhos | Carroça A/B; Falta ponte; Frente de obra |
| Emboscada e mapa | Emboscada A/B; Mapa com grupos e trecho conhecido |
| Expedição | A/B |
| Milícia e máquinas | Milícia A/B; Máquina em montagem e pronta |
| Alquimia | A/B; faixas na ficha (efeito, dose levada, ressaca, vela, escuro) |
| Cavernas | Luz; tábuas; porta da ruína |
| Caça e lobo de guarda | Zona de caça com poupar fêmeas; lobo de guarda |
| Moradores, marcas e livro | Doentes; famílias; quarta marca; livro da vila |
| Estoque | Aba Estoque por lugar |

Escolhidas em 20/12 (a implementar): Emboscada B com a pilha de avisos, Mapa com grupos, Milícia B, Máquina de cerco, Luz, porta da ruína, zona de caça, lobo de guarda, moradores (doentes e por família), quarta marca, livro da vila, aba Estoque. Expedição: A ou B em aberto. Pranchas novas esperando reação: "Caminho por pontos" (mecânica nova pedida por ele) e "Avisos". Pedido à parte: rever a mecânica de animal de estimação (feito em 22/12: EXTRA-3).

Também escolhidas em 20/12: Atacar A, Grupo fora A, Estandarte tomado B, Estandarte com os orcs A, Derrota A, Posto atacado (janela B + linha na pilha de avisos; posto tomado), Falta ponte, Frente de obra, Alquimia B. Regra para toda receita: ingrediente que falta em vermelho e parcial como "1/2". Em aberto: Carroça A ou B; Expedição A ou B.

Mockups do que ainda vai entrar, publicados em 20/12 (esperando reação): Cidade e capital (carta, cidade A/B, lote, capital); Vizinhos e diplomacia (vila vizinha A/B, enviado, guerra); Governo e caminhos; Frio, pântano e floresta (Calor e Miasma na ficha, sobreposição de frio, bruxa, raiz, espírito); Druida, mago e dragão; Eventos e ameaças (evento, camada de ameaças do mapa). Nomes de poderes, preços da bruxa e números do dragão nessas pranchas são exemplos: valem as tabelas das specs.

| Página do artefato | Versões | Recomendação |
| --- | --- | --- |

## Telas esperando mockup

| De onde | Tela | O que existe hoje |
| --- | --- | --- |
| EXTRA-10 fogueira | Ficha da fogueira | No jogo, pelo guia (`GameUI.Fire.cs`): os quatro níveis em fila, o que o de hoje dá, o próximo com a conta contra o estoque e o título que libera, a obra em curso, Mover e Melhorar. Sem mockup próprio |
| H1-5 predadores | Ícone de toca no mapa e legenda | Letra "L" ou "U" na região de uma toca achada |
| H2-5 seca | Dia em que a seca começa, à vista na previsão (a faixa de aviso da prancha Tempo C espera confirmação) | O número da Secura sob o relógio; o dia só na dica |
| H4-3 frio | Barra de Calor na ficha (ao lado de fome e sono, com a roupa e o que protege) | Faixa provisória na ficha (`SheetWarmth`): "Calor N · Com frio · trabalho −10%", "frio N · sente N" e a roupa com o que tira; só aparece com frio |
| H4-3 frio | Sobreposição de frio (como a de luz) | Não existe |
| H4-3 frio | Nevasca na previsão, com o dia | O ícone ❄❄ e o nome "nevasca" na previsão; aviso no diário até 24 h antes |
| H4-3 frio | Janela do grupo em viagem: roupa de cada um, tenda, aviso de rota mais fria que a roupa | Só o status "parado pela nevasca" / "na tenda, esperando a nevasca passar" |
| H4-3 frio | Gargalo "[N] gelando em [lugar]" (H3-5) | Linha "N gelando · [lugar]" na aba Travando (21/12), com o ícone do casaco como provisório; e o aviso no diário quando alguém começa a gelar e na hipotermia |
| H4-3 frio | Cursor da ordem com "frio 2, sem roupa" | Não existe |
| H4-3 troll | "Deixar oferenda" | Botão provisório na ficha do aldeão, depois de o troll ser visto (`SheetOffering`) |
| H4-3 horto | Escolher ervas ou flor-da-neve no horto de altitude | Um segundo botão "Iniciar horto · 2 flores-da-neve" na janela de descobertas (`GameUI.Discovery.cs`) |
| H4-6 dragão | Ficha do dragão (mockup Dragao-A, sem escolha) | Janela provisória "dragao" (`GameUI.Volcano.cs`) ao clicar a até 6 blocos dele: estado, o que está fazendo, vida, a Ira numa barra com 60 e 90, o que a sobe e a baixa, o próximo voo, o território, o tesouro e "Amarrar um animal no poste" |
| H4-6 dragão | Avisos com pausa: primeira vista, irado a caminho (com o alvo), caiu, fugiu | `Alerts.Warn` (diário com pausa) em cada um; sem tela própria |
| H4-6 Fúria | A fase e o especial que vem na ficha e no alerta | Provisório: chip "Fúria Vulcânica" e chip "[especial] em N s" na janela "dragao"; o aviso com pausa "entrou em Fúria Vulcânica" uma vez; o "fazendo" mostra "prepara [especial]" |
| H4-6 mapa | Território, ninho e rota do voo de agora (mockup Mapa-Ameacas-A, sem escolha) | Não existe |
| H4-6 calor | Sobreposição de calor, junto à de frio | Não existe (a de frio também não) |
| H4-6 Mago | Ficha do Mago (mockup Mago-A, sem escolha): Brasa, onde se refaz, poderes com custo | Faixa provisória na ficha (`SheetVolcano`): "Brasa N de 100", "+N/h aqui" ou "não se refaz aqui", um botão por poder com o custo (escolhe e o próximo clique é o alvo), a regra automática ligar/desligar |
| Acesso (22/12) | Ícones próprios em Colocar para tenda, caixa de gelo, câmara fria, tapete de pele, poste de oferenda, altar ígneo e crânio | Os da casa que mais lembram (bandeira, caixote, baú, folha, cerca, fogueira, prêmio) em `PlaceIcon` |
| Acesso (22/12) | Porta e portão de madeira ancestral com madeira própria; a flecha e a espada de aço negro na mão | A mesma porta e o mesmo portão, a mesma espada e o mesmo arco (a escolha "Madeira: Comum / Ancestral" é um seletor `Cozy.Seg`) |
| H4-6 rito e roubo | Escolher o adulto do rito; mandar tirar uma peça do tesouro | Botões provisórios na ficha de cada aldeão: "Rito no altar ígneo (3 dias, 6 de comida; sem traje no corpo nem no estoque, falha)" e "Tirar uma peça do tesouro (Ira +30; 15% de acordá-lo)" |
| H4-6 obra | Cursor de obra "vai queimar" | A mensagem "[peça]: vai queimar" e chamas pequenas de cubos sobre a peça no cursor; na casa, " · vai queimar" no texto da prévia (`LavaCursor`) |
| H4-6 gargalos | "Lava a N blocos de [construção]" | Linha na aba Travando (obras e peças de madeira a até 6; grave a 1), sem ícone próprio |
| H2-5 doença | Filtro "doentes" na lista de moradores | Nada |
| H2-5 rebanho | Priorizar o tratamento de um cercado | Nada |
| BASE-2 viagem | Marcador do grupo em viagem no mapa | Nada; na ficha, chip "Em viagem" |
| BASE-2 viagem | Botão de chamar o grupo de volta | Nada (a função existe) |
| BASE-4 mundo | Barra de progresso ao criar o mundo | Texto da etapa ("relevo (2 de 4)") |
| BASE-4 mundo | Planta do mundo no painel de desenvolvedor | Nada |
| BASE-3 assentamentos | Nome do lugar junto da barra de estoque | A barra já lê o estoque do lugar que a câmera olha; o rótulo da vila mostra "Posto" |
| BASE-3 assentamentos | Filtro por lugar na lista de moradores | Nada |
| BASE-3 assentamentos | Avisos e diário dizendo o lugar | Nada |
| H1-3 ataque | Na ficha do acampamento: Atacar com a escolha de quem vai (lista dos que lutam, com vida, arma e o motivo de quem não pode) e do objetivo; com o grupo fora, a lista do grupo com vida, o objetivo com barra de progresso, trocar objetivo e Recuar (o mockup A da ficha não traz essas partes) | Na faixa de Defesa: um botão "Atacar: objetivo" por objetivo (vão todos os lutadores em condição), a lista dos lutadores com o motivo de quem não pode; com o grupo fora, uma linha com a fase, o objetivo e o trabalho em %, os nomes com vida, "Trocar: objetivo" e Recuar |
| H1-3 ataque | Marcador do grupo atacando no mapa | Nada (como a viagem de BASE-2) |
| H1-4 estandarte | Barra do medidor de tomada no alto da tela, com o estandarte como ícone, enquanto passa de 0 | Uma linha na faixa de Defesa ("Estandarte sendo tomado: N%"); avisos no diário (com pausa no começo, sem pausa em 50% e 80%) |
| H1-4 estandarte | Sem estandarte: contador de dias no mesmo lugar | A mesma linha da faixa de Defesa ("Estandarte no acampamento orc: faltam N dias"); uma linha por dia no diário, com pausa com 3 e 1 |
| H1-4 estandarte | Marcador no mapa e no mundo de onde está o estandarte | No mundo, o próprio estandarte onde está; botão "Ver estandarte" na faixa de Defesa leva a câmera; nada no mapa |
| H1-4 estandarte | Tela de fim com o botão de carregar save | A tela de fim de hoje ("A vila caiu", "Voltar ao menu"); carrega-se pelo menu |
| H3-4 família | Agrupar por família na lista de moradores | Só o sobrenome no nome |
| H3-4 vivência | Escolher qual marca sai, ao ganhar a quarta (com pausa) | A quarta não entra e o diário avisa; `Marks.Replace` pronto |
| H3-4 família | Livro da vila (os mortos em ordem, com a causa) | Nada (dados no livro) |
| EXTRA-1 gado | Ficha do boi (uso e a quem está ligado) | Na ficha do animal: botões Cercado, Arado e Carroça e "No arado com [nome]" ou "Atrelado à carroça N"; nome do bicho por sexo e idade (Boi, Vaca, Bezerro...) |
| EXTRA-1 lobo de guarda | Ficha do lobo de guarda (vida, fome, tratador, posto, amizade) | Na ficha do lobo: nome, tratador, filhote, dias sem carne e o alcance; sem amizade à vista |
| EXTRA-1 caça | "Poupar fêmeas" na zona de caça e na ficha do caçador, com machos e fêmeas estimados | Botão "Poupar fêmeas: sim/não" e a linha "Na região: N machos, N fêmeas · só fêmeas por aqui" na faixa de zonas (região do centro da zona); nada na ficha do caçador |
| EXTRA-1 compra | Comprar animal vivo do mascate, escolhendo o sexo | Não existe: o primeiro casal vem do vizinho (gado só com vila de pastores conhecida) |
| EXTRA-1 e H3-5 | Linha do painel de gargalos "[Lobo] com fome" | Nada ("sem casal" e "pasto acaba" já estão na aba Travando) |
| EXTRA-1 e H2-2 | Linha "boi" na ficha da carroça | Nada (não há ficha da carroça); na ficha do boi: "Atrelado à carroça N, com [condutor]" |
| H2-2 carroça | Ficha da carroça (clicando nela): condutor (e fixar um), carga, destino, a rota no mapa por trechos de velocidade | Nada; o condutor fixo existe na API (`Cart.Driver`); o motivo de não partir fica em `Cart.Why` e no diário |
| H2-2 carroça | Marcador de "falta rampa" e "falta ponte" no mapa e no mundo, que leva a câmera | Linha no diário com o ponto (clicar leva a câmera) e uma estaca provisória no mundo (`CartBarrier`) |
| H2-2 obras | Prévia da rampa e da ponte com o custo antes de confirmar | Cubos claros (aterro, tabuleiro) e avermelhados (corte) no cursor, custo e recusa na linha de mensagem da ferramenta |
| H2-2 frente de obra | Painel: quem vai, o que leva, a lista de obras | Nada: a frente sai sozinha (a cada 30 s) quando há carroça livre, 2 a 4 moradores livres, material e comida; o diário diz o que falta |
| H2-2 entrega | Estado da caravana na janela do vizinho | Linha "Caravana a caminho / Caminho bloqueado / Emboscada" e botões "Chamar de volta" e "Ver carroça" |
| H2-3 emboscada | Linha de escolta na ficha da carroça (0 a 3 moradores que lutam) | Linha "Escolta N/3" com os nomes (clicar tira) e "+ escolta" (entra o lutador livre mais perto) na coluna Carroça da janela Postos e, para a carroça livre que vai levar a entrega, junto de "Enviar caravana" na janela do vizinho |
| H2-3 emboscada | "Mandar ajuda" no aviso e na ficha da carroça, escolhendo os lutadores de um assentamento | Um botão por assentamento com lutadores livres ("Mandar ajuda da vila · N", vão todos de lá) na faixa de Defesa (linha "Emboscada na estrada: N orcs de pé, M dos nossos" e "Ver"), na coluna Carroça da janela Postos e na janela do vizinho (entrega e caravana visitante); o aviso com pausa é só o do diário (clicar leva ao ponto) |
| H2-3 emboscada | Trecho de rota que os orcs conhecem, marcado no mapa depois do aviso da patrulha | Nada no mapa nem no mundo; a linha "Uma patrulha orc viu nossa carroça" no diário leva ao ponto |
| H2-3 emboscada | Avisos: carga levada com quantas pilhas; caravana vizinha em apuros | Linhas no diário: "Os orcs levaram uma pilha de X da carroça" / "mais uma pilha (N pilhas)"; "A caravana de X está em apuros na estrada!" com pausa |
| H4-1 cavernas | Sobreposição de luz junto às camadas de corte (claro e escuro do nível visível) | Nada; a regra existe (`DeepLight.IsLit`) |
| H4-1 cavernas | Janela de conhecimento achado (o que cada tábua libera) | Uma linha no diário ao chegar cada tábua: "Tábua do lampião no estoque: libera …" |
| H4-1 cavernas | Ficha do aldeão: vela (quanto resta) e o estado "No escuro" | Só o pensamento "No escuro" (−5) na lista de pensamentos; a vela não aparece |
| H4-1 cavernas | Confirmação ao marcar a porta de uma ruína ("Algo guarda este lugar") | Uma linha de perigo no diário ao marcar; não pede confirmação |
| H4-1 e H3-5 | Camada de recursos do mapa: bocas, salões achados, fendas, ninhos de pé, ruínas abertas e fechadas | Nada (os dados estão em `DeepHallState`: achado, fenda achada, ruína achada, ninho, aberta) |
| H4-1 relíquia | Vender (120) e dar de presente a um vizinho (200) | Vende pelo valor 120 no comércio de hoje; de presente (H3-2) vale 200, pela carroça, um botão na ficha da vila quando há relíquia (ou joia) no estoque |
| H4-1 lente | Montar a lente numa balista (+25% de alcance) | A lente é feita (engenheiro), mas não se monta: falta a ordem de montar; número em `DeepKnowledge.LensReach` |
| H4-1 sino | O vigia tocar o sino no aviso de ataque (milícia armada 30% mais rápido) | O sino se faz e se põe; o efeito espera a milícia (H2-6): `DeepKnowledge.BellRings` e `BellMusterFactor` |
| H4-2 alquimia | Painel de alquimia: as sete poções com o efeito numa linha, doses em estoque, regra de uso e reserva | No cartão de cada receita de poção (janela de ofícios): o efeito numa linha, a regra (botão que gira entre as possíveis) e "Guardar" com − e + |
| H4-2 alquimia | Ficha do aldeão: efeito ativo com o tempo que resta, "Dar poção" | Uma faixa na aba Agora: o efeito com as horas que restam, a ressaca, a dose que leva, e um botão "Dar …" por poção no estoque (dica: o que ela dá) |
| H4-2 alquimia | Janela de grupo: poções levadas (uma linha por poção, com a quantidade) | Nada: o grupo não tem janela de carga; só os lutadores levam a cura pela regra (vale também no encontro e no ataque ao acampamento) |
| H4-2 adubo | Marcar canteiro para o adubo | Botão "Adubar: sim/não" e "N de M adubados" na janela do campo |
| H2-6 milícia | Ficha do morador: marca Milícia | Botão "Milícia" / "Na milícia" nas ações da ficha (dica com o motivo quando não pode) |
| H2-6 milícia | Painel de defesa: milicianos (marcados / armados / sem arma), armas nos suportes por tipo, Convocar ou Dispensar, horas convocada | Uma linha por assentamento na faixa de Defesa, com chips e o botão (apagado com o motivo) |
| H2-6 milícia | Suporte: o que guarda | Nada: a ficha da peça é a genérica (o número aparece só na linha da Defesa) |
| H2-6 engenheiro | Motivo de bloqueio no contorno da peça ("precisa de um Engenheiro") | Só na ficha da máquina (estado no topo) |
| H2-6 expedição | Janela de expedição: as 8 direções com o que se conhece, lista de moradores com o que cada ofício traz, provisões × estoque, dia de retorno, Partir apagado com o motivo | O compasso do Mapa (Cidade › Mapa) manda o cartógrafo; "Ir na expedição" na ficha marca os acompanhantes (dica com o que o ofício traz); "Partir em expedição (+N)" na ficha do cartógrafo; o motivo de não partir (comida que falta) sai na mensagem |
| H4-5 floresta | Janela do espírito (mockup `Espirito-A` publicado, sem escolha): a forma dele, o Favor numa barra com as faixas e o que cada uma abre, o que pode ser feito agora, o que o aldeão leva | Uma faixa na aba Agora da ficha de qualquer adulto (depois de achada a floresta): chip com a faixa e o Favor (dica: o que a faixa vale), os pactos, e um botão por pedido ("Saber o Favor", "Deixar oferenda", "Aprender receita", "Pedir a muda", "Pacto da guarda", "Pacto dos galhos", "Pedir o Druida"; a dica diz o que dá ou custa); a oferenda escolhida sozinha (mel, a comida mais farta, uma poção). A resposta do espírito vai ao diário |
| H4-5 floresta | Ficha do Druida (mockup `Druida-A` publicado, sem escolha): Vigor, forma atual, os poderes com custo, onde o Vigor se refaz, as duas regras | Outra faixa na ficha: Vigor, a forma e o gasto por hora, calado e por quê, "+10 por hora aqui" ou "não se refaz aqui", um botão por poder com o custo (cinza com o motivo na dica quando não dá), e as duas regras como botões sim/não. Alvo provisório: fazer crescer no canteiro mais perto, acalmar o bicho mais perto (o que ataca primeiro); a coruja vai para onde a ordem de mover mandar |
| H4-5 floresta | Cursor de corte numa árvore ancestral com "−15 de Favor" e a confirmação na primeira vez; com o pacto da guarda, a confirmação que diz que quebra o pacto | A ferramenta de corte marca a árvore inteira pelo pé do tronco; a mensagem da ferramenta e uma linha de perigo no diário dizem o custo (e o pacto); não pede confirmação |
| H4-5 floresta | Mapa: a floresta, o círculo, e a cor do estado | Na região do círculo, "F" na cor da faixa (telha em Arisca e Hostil, mel em Indiferente, broto em Amiga e Guardiã), com a dica |
| H4-5 floresta | Aviso quando o Favor muda de faixa | Uma linha no diário com a faixa nova, o Favor e o que ela vale (de perigo nas ruins) |
| H4-5 floresta | Seiva e muda ancestral | "Sangrar seiva" (a árvore que dá mais perto, com o custo na dica) e "Plantar a muda ancestral aqui" (no lugar do aldeão) na faixa da floresta |
| H4-5 floresta | Pacto da guarda num posto: o guardião a caminho do posto | Só a linha do diário ("vai defender o posto") |
| H4-4 bruxa | Janela da bruxa (mockup `Bruxa-A` aprovado; a tela é de outra pessoa): retrato e nome, o que oferece e o preço, o que o aldeão leva | Faixa provisória na ficha de qualquer adulto, depois de achado o pântano (`GameUI.Swamp.cs`): chip com o nome ("preços dobrados" quando for o caso) e um botão por serviço com o preço no rótulo e o que leva na dica (cada receita em essências e em moedas, cada raiz no mapa, antídoto ×2, vender a essência do estoque; com o coração morto, fungo e erva ×5). Cinza com o motivo quando não dá. A resposta dela vai ao diário. Sem retrato |
| H4-4 raiz | Confirmação do primeiro corte (mockup `Raiz-A` aprovado): o que se perde para sempre | Na mesma faixa, "Cortar a raiz N" (só as conhecidas) e "Abrir o coração" (com as três cortadas): o primeiro clique mostra o aviso inteiro em texto e o botão vira "Confirmar: …"; o segundo manda. Sem janela própria |
| H4-4 ficha | Barra de Miasma (mockup `Ficha-Calor-A` aprovado, a mesma faixa do Calor) e a máscara | Chip "Miasma N" (mel; telha de 50 em diante), "máscara · N dias", "colete de escamas", "envenenado"; a podridão com o chip da doença (tratamentos que faltam, ou o antídoto) |
| H4-4 mapa | Camada de ameaças (mockup `Mapa-Ameacas-A` aprovado): a mancha com o raio de agora e o de daqui a 10 dias, raízes conhecidas, marcos, a palafita | Não existe (a raiz mostrada pela bruxa só aparece como botão de corte e no diário) |
| H4-4 gargalos | "A mancha chega a [lugar] em N dias" | Linha na aba Travando (assentamento e lavoura a 10 dias ou menos; grave a 5), sem ícone próprio |
| H4-4 passadiço | Prévia com custo no cursor | A ferramenta "Passadiço" em Construir (dois cliques, como a ponte): a prévia em blocos e o custo (toras e resina) no texto |
| H4-4 ninho e resina | Ordem sobre o ninho e sobre o salgueiro | Botões "Destruir ninho N" (só os já tecidos) e "Sangrar salgueiro" (o mais perto do aldeão) na faixa |
| H2-4 posto atacado | Escolha de quem vai no reforço e na retomada (lista dos lutadores com vida, arma e o motivo de quem não pode) | Na ficha do posto (janela Postos): um botão "Mandar reforço" (posto de pé) ou "Retomar" (posto tomado) que manda todos os lutadores de fora do posto em condição; quem não pode aparece com o motivo na dica do botão; a chave "Ficam como moradores" ao lado de Retomar |
| H2-4 posto atacado | Botões "Ir ao local" e "Mandar reforço" dentro do aviso de ataque | O aviso vai ao diário com pausa e com o lugar (clicar leva a câmera); "Mandar reforço" fica na janela Postos |
| H2-4 posto atacado | Estado do posto em uma palavra no cartão (em paz, descoberto, sob ataque, tomado há N dias) e "esvaziam em N dias" | Chip no cartão da janela Postos e na ficha, com as palavras da especificação (sem mockup próprio) |
| H2-4 posto atacado | Posto tomado no mapa, com a marca dos orcs e os dias que faltam | Na região do posto, "O" e o número de dias em cor de telha, com a dica "Posto tomado pelos orcs: esvaziam em N dias" |
| H3-1 cidade | Ficha do posto: requisitos da carta com o que falta e Conceder carta (mockup Carta-A publicado em 20/12, sem escolha) | PROVISÓRIO (`GameUI.City.cs`): embaixo das três colunas da janela Postos, seção "Carta de cidade" com uma linha por requisito (certo/xis, o nome, o que tem "N/M") e "Conceder carta" apagado com o que falta na dica; aceso, abre a lista dos adultos com Mente e decisões, e "Prefeito" concede |
| H3-1 cidade | Ficha da cidade: prefeito com Mente e Trocar, diretriz com o que faz, produto, lotes livres, cofre, ligada ou o motivo, últimas 5 decisões (mockups Cidade-A e Cidade-B, sem escolha) | PROVISÓRIO: seção "Cidade" no mesmo lugar: chips ligada/desligada com o motivo, cofre (e o que vai na carroça), o motivo de não despachar e "sem lote para casa"; linha do prefeito com retrato, Mente, decisões e Trocar; quatro botões de diretriz (a dica e uma linha embaixo dizem o que cada uma dá); Produto com Mudar (as receitas das oficinas prontas da cidade); Lotes "N livres de M" com Marcar lote (lista de plantas salvas), cada lote com o estado, Ver e Tirar; Decisões com dia e hora. Os pontos que a cidade dá à capital no título da seção |
| H3-1 lote | Zona Lote: cursor com a planta fantasma e o motivo de recusa (mockup Lote-A, sem escolha) | PROVISÓRIO (`ToolController.HoldLot`): a planta escolhida na ficha da cidade vai para o cursor; o contorno de cada cômodo verde ou vermelho no chão, os lotes que existem em mel, e "Aqui não: motivo" na linha de mensagem; R gira; clique marca. Não há planta fantasma em blocos (só o contorno) |
| H3-1 capital | Painel da vila com o nome "Capital" e a parcela de pontos de cada cidade (mockup Capital-A, sem escolha) | PROVISÓRIO: no painel "Postos avançados" da janela Cidade, um chip "Capital" e um chip por cidade ligada com os pontos que dá; o título da vila no topo não muda. No mapa, a cidade aparece como "C" (o posto, "P") |
| H3-1 gargalos | Linha "cidade desligada" (H3-5) | Na aba Travando, "Cidade desligada: motivo", grave, no lugar da cidade; o clique leva a câmera ao marco |
| H3-2 vizinho | Ficha da vila vizinha redesenhada: chefe com retrato, barra de relação com as faixas e o que cada uma abre, tratado e aliança, queixa, rixa, propostas com "quem leva" (mockups Vizinho-A e Vizinho-B, sem escolha) | PROVISÓRIO (`GameUI.Diplomacy.cs`, chamado no fim da ficha de hoje): seções "Chefe e relação" (chefe · temperamento e o efeito, relação com a faixa e "Abre"), "Em aberto" (tratado, aliança, queixa com o estado, rixa, guerra, orcs a caminho, nosso estandarte guardado lá, enviado), "Propostas" (quem leva com botão que passa ao próximo adulto livre; uma linha por proposta com o que dá ou o motivo da recusa; presente de 30 e de 100 moedas de valor por carroça, com o ganho; mandar socorro), "Moradores conhecidos" (uma linha por morador: ofício, nível, item, amizade, compras). O botão "Assinar tratado" saiu (tratado por emissário). Sem retrato do chefe |
| H3-2 proposta | Janela da proposta do enviado: o pedido, as respostas e o que cada uma custa e dá (mockup Proposta-A, sem escolha) | PROVISÓRIO: aviso com pausa no diário quando ele chega ao estandarte (clicar leva a ele); as respostas com custo e efeito no quadro do enviado (clicando nele) e na ficha da vila ("Enviado · queixa de terra", o prazo em horas) |
| H3-2 guerra | Confirmação de guerra e tela de guerra (mockup Guerra-A, sem escolha) | PROVISÓRIO: no quadro de quem é de uma vila rival, "Atacar"; o primeiro clique troca o botão por "Isto é guerra com [vila], e não tem volta. Confirmar"; na ficha da vila inimiga, "Atacar [vila] · lutadores livres". A ordem de ataque marca o alvo (`WarTarget`), mas a gente da vila só luta com os soldados (invasores), não com o guarda à vista |
| H3-2 comércio | Rosto e nome de quem fez cada item à venda | Nome e ofício embaixo do item na grade do comerciante (sem rosto) |
| H3-2 mapa | Área de interesse de cada vila e a relação pela cor (mapa da H3-5) | Nada |
| H3-2 avisos | Enviado chegando; socorro (pausa); queixa; rixa; aliança rompida | Linhas do diário (com pausa: enviado no estandarte, bando de guerra, orcs chegando à vila vizinha); aliança rompida só pela linha do tratado desfeito |
| H3-3 governo | Painel do governo redesenhado: cada opção com o multiplicador e a ação que abre; em uso, a ação disponível ou em quanto tempo volta, decreto ativo, promessa e prazo, contratos com a próxima entrega, Reforma com o custo (mockup Governo-A, sem escolha) | PROVISÓRIO (`GameUI.Governo.cs`, chamado de `GameUI.Government.cs`, na aba Geral da janela Cidade a partir da Cidade): sem governo, quatro cartões (nome, multiplicador, ação e o que ela abre) com "Escolher"; em uso, linhas Multiplicador, a ação com o detalhe, Governante (com o motivo quando não pode agir), Tempos incertos; Reinado: decreto em vigor e o que falta, "próximo decreto em", esperando a proclamação com "Desistir", um botão por decreto com o que dá e custa (apagado com o motivo); República: próxima assembleia, promessa com o prazo, a última e o resultado, as duas ofertas como botões, reeleição; Federação: cada contrato (item, preço, entregas, próxima) com "Entregar", e "Contrato com [vila]" para cada vila conhecida (quem leva: o mesmo escolhido da diplomacia); Conselho: cada lote das cidades com o botão Casa/Oficina; embaixo, "Reforma → [governo]" para cada um, apagado com "reforma em N dias" |
| H3-3 caminhos | Os cinco caminhos, os escolhidos e quantas escolhas faltam (mockup Caminhos-A, sem escolha) | PROVISÓRIO (`GameUI.Governo.cs`, `RumoPanel`): seção "Caminhos" com "N de 3 · faltam M" e uma linha por caminho com o efeito e o estado (escolhido, fora, a escolher, livre); o arauto de hoje (cartões no topo da aba Geral) mostra os ainda não escolhidos |
| H3-3 postura | A ação da postura (tributo, feira, treino) | PROVISÓRIO (`RumoPanel`): seção com o nome da postura e um botão: "Tributo aos orcs" (o que custa e dá; apagado com o motivo: não descoberto, novo tributo em N dias, falta comida), "Marcar feira" com "feira em N dias" e, no dia da feira, uma linha de revenda por par de mascates e item ("5 por X · revende por Y (+Z)"), "Treino ligado/desligado" |
| H3-3 avisos | Assembleia com as duas promessas; decreto proclamado; promessa cumprida ou quebrada; rei sem herdeiro | Linhas do diário (com pausa: as promessas da assembleia) |
| Ofícios lote 1 | Tela nova de Ofícios (barra → Ofícios → oficina; receitas à esquerda, pedido no centro, fila à direita), feita por outra pessoa | PROVISÓRIO (`GameUI.Oficios.cs`, uma chamada em `GameUI.Hud.cs` na aba de pedidos): em cada pedido, os insumos do lote ("Tora 1/2", o que falta em vermelho) e um botão com quem faz — "Automático" ou o nome do escolhido; cada clique passa ao próximo artesão apto (do maior nível ao menor) e volta a Automático; a dica do botão lista cada apto com o nível e a chance de comum, incomum, rara e épica. O pedido parado mostra o motivo no estado ("Ana não é mais carpinteiro"), como os outros motivos |
| Ofícios lote 1 | Qualidade e autor da peça | PROVISÓRIO: só em dicas — a da pilha (as peças daquele item no lugar, "espada de ferro épica · feita por Brita, ferreiro mestre (assinada)") e a da arma na ficha do lutador. Sem cor nem moldura por qualidade, sem ficha de equipamento (fora deste lote) |
| Ofícios lote 1 | Nomes dos cinco níveis nas telas (ficha, árvore de ofícios, receitas) | Só o texto trocado: "aprendiz", "praticante", "experiente", "especialista", "mestre"; a barra de experiência vai até o próximo nível (3 500 no Mestre) |
| H4-7 evento | Aviso de sinais, linha de evento e ficha do evento (mockup `Evento-A` com outra pessoa; os rótulos de fase e de colunas dele foram reprovados) | PROVISÓRIO (`GameUI.WorldEvents.cs`): o aviso com pausa no diário diz o nome, em quantos dias e onde (direção e distância do estandarte; região nunca descoberta: só o que os moradores viram). Um alerta na pilha do HUD B por evento ("Erupção em 3 dias", "Clã orc: 14 guerreiros, chega em 2 d", "Cinza: 7 d", "Vizinhos na cratera", "Acampamento do clã: N guerreiros"); o clique abre uma ficha curta com nome, a linha, onde, e os botões com custo e efeito: cortar a semente (60 s de machado), interceptar o clã (N lutadores; a carga das carroças), atacar o acampamento do clã, e na cratera disputada ceder (+0,05) / dividir / tomar (−0,20). Sem os nomes das fases |
| H4-7 mapa | Caminho previsto do clã e do dragão errante, raio de cinza, bocas, mancha em surto, regiões de queda (mockup `Mapa-Ameacas-A` com outra pessoa) | Nada no mapa: as quedas vão ao diário com a região (o clique leva ao meio da região, não ao ponto); a rota do clã está em `ClanRoute` e os pousos do errante em `WandererStop`, prontos para a camada |
| H4-7 previsão | A previsão com 1 dia (3 com o astrolábio) | A fileira de ícones sob o relógio mostra hoje e amanhã; com o astrolábio pronto, hoje e mais 3 (a dica também) |
| H4-7 gargalos | "Lava a N blocos de [lugar]", "Cinza sobre a lavoura por N dias" (o da mancha já existia) | Linhas na aba Travando, sem ícone próprio (a lava: a frente da erupção a até 120 de um assentamento, grave a 60) |
| H4-7 painel F9 | Forçar evento (roteiro manual) | Linha "Evento" no painel de desenvolvedor: um botão por evento e "pular fase" (os sinais acabam já) |

## Arte aprovada pelo Felipe em 19/12, a ligar no jogo

Aprovados: poço, toca de lobos, toca de urso, totem, fogueira (sem chama), depósito, jaula, tenda, marco do posto de pé e caído. **As estacas saíram: o acampamento orc não tem borda** (tirar do jogo o meio anel de estacas que a H1-1 pôs).

Prévia em `Captures/Fronteira/arte-fronteira.png` (gerada por `python Tools/voxart/frontier.py`). Desde 19/12 todos são gerados por `python Tools/voxart/build.py` em `Resources/Vox/frontier`. **Ligados**: totem, fogueira, depósito (vazio, pela metade, cheio), jaula (fechada com cativo, aberta sem), tenda, o marco do posto (de pé, caído na ruína, transparente a caminho e na mão ao fundar) e as tocas de lobos e de urso (desenhadas onde a toca está marcada, a boca virada para a vila; a mancha de terra ou pedra no chão fica, as pedras de bloco saíram). **Gerado e não ligado**: o poço de pedra de `frontier.py` (substituído em 22/12 pelo poço 07A de madeira, ligado em `furniture/well`; ver `specs/ARTE-controle.md`). Os bichos da toca nascem diante da boca, fora do modelo (lacuna X-006, 22/12).

| Modelo | Substitui |
| --- | --- |
| Poço | O baú de pedra usado como poço (feito em 22/12 com o 07A de madeira) |
| Toca de lobos, toca de urso | A mancha de terra ou pedra no chão |
| Totem, fogueira, depósito (vazio e cheio), jaula (fechada e aberta), tenda | Os blocos de tora e pedra do acampamento orc |
| Marco do posto (de pé e caído) | O estandarte em escala menor |

Dito pelo Felipe em 19/12: o marco caído está bom; a fogueira não leva chama no modelo, o fogo é feito pelas partículas em voxel, de noite. Fogueira, depósito e estacas foram refeitos na segunda rodada (fogueira sem chama e sem espeto; depósito de peles costuradas; estacas grossas).

## Arte aprovada pelo Felipe em 20/12

- H2-1 e H2-2 — Carroça A (Roça) para a vila e o posto, vazia e carregada, com arreio quando estacionada e equipada.
- H2-3 — Carroça C (Viagem) para os mercadores, com lona creme e faixas vermelhas.
- Condutor a pé nas duas carroças, com as mãos envolvendo as pontas dos cabos. A canga do boi continua pendente.

Tamanho, modelos e pose aprovados nas folhas `Captures/Arte/carrocas.png` e `Captures/Arte/condutor.png`. A segunda é gerada por `python Tools/voxart/preview_cart.py`. Modelos ligados em `OutpostRenderSystem` e `VillagerModel`, sem mudar a simulação nem a ocupação.

## Arte aprovada ligada em 22/12 (Lote A de `specs/ARTE-controle.md`)

Deixaram de ser provisórios: a lavoura (terra A do lote 7, seca quando pede água e escura depois de regada, e as sete culturas nas quatro fases: trigo C, milho B, cenoura A, nabo A, abóbora C, linho C, flor de tinta A), a lança da milícia B (na mão, com a estocada de duas mãos, e deitada na pilha), o suporte de armas B (vazio e com 1 a 4 lanças em pé) e o poço 07A de madeira. Gerados por `python Tools/voxart/build.py` (`lavoura.py`, `villager.tool("spear")`, `things.weaponrack`, `things.well`); `python Tools/voxart/confere_astra.py` confere que a geometria é a dos VOX aprovados.

**Ocupação (decidida em 22/12, F-003)**: o poço ocupa 2 × 2 (3 de altura), com o modelo no meio dos quatro blocos; o suporte ocupa 3 × 1 × 2 e pede 5 blocos livres acima do chão (as lanças chegam a 4,5: sob teto de 3 atravessariam), com o motivo na mensagem ("Teto baixo").

## Arte provisória

| De onde | O quê | Provisório de hoje |
| --- | --- | --- |
| Ofícios lote 1 | Assinatura de quem fez na peça épica (toda épica, 22/12) | Só um campo na peça (`Piece.Signed`), sem marca no modelo |
| H1-5 predadores | Som do uivo | Não há; só a linha no diário |
| H2-5 doença | Ícone e pensamento de febre | O balão de resfriado serve para as duas |
| H1-3 ataque | Depósito em chamas e queimado | O depósito vazio com fumaça de cubos |
| H1-3 ataque | Totem caído (ruína) | O modelo do totem deitado |
| H1-3 ataque | Aldeão carregando outro | O caído some do mundo ao entrar na estrada com o grupo (BASE-2) |
| H1-3 ataque | Ruínas das tendas, da jaula e da fogueira | Os mesmos modelos, a jaula aberta e o depósito vazio |
| H1-4 estandarte | Chefe carregando o estandarte; aldeão carregando o estandarte | O modelo do estandarte de hoje em 70%, inclinado sobre o ombro de quem carrega (o chefe sem pose própria) |
| H1-4 estandarte | Estandarte caído | O modelo de hoje deitado, só o mastro (a bandeira fica sob ele, como o marco caído) |
| H1-4 estandarte | Estandarte fincado no acampamento | O modelo de hoje, de pé, a 2 blocos do totem |
| H1-4 estandarte | Mastro vazio na vila | O mastro de hoje sem a bandeira |
| BASE-2 viagem | Ícone de "em viagem" | Usa o ícone de mapa que já existia |
| H3-4 vivência | Ícones de cada marca e cada título (pixel art, quadrado) | Ícones da interface reaproveitados (espadas, mapa, vela, coração, toras…); repetidos entre traços parecidos |
| EXTRA-1 gado | Vaca, boi (maior, com chifres), bezerro; pastando, deitado, ordenhada, no arado, na carroça com canga | Modelo da ovelha em escala 1,6 (bezerro: 1,6 × 0,6); o boi no arado anda ao lado do lavrador, sem arado nem canga à vista |
| EXTRA-1 rebanho | Galo (crista grande), pinto, carneiro (chifre enrolado), cordeiro | Galinha e ovelha; filhote no modelo do adulto em escala 0,6 |
| EXTRA-1 rebanho | Arado (item) | Caixote de item com a cor de madeira |
| EXTRA-1 pasto | Relva rapada | Bloco de terra |
| EXTRA-1 itens | Leite, queijo | Ícones de bolsa e de maçã recoloridos |
| EXTRA-1 fauna | Cervo macho com galhada e fêmea sem (macho maior no outono), filhotes de coelho na primavera, javali macho, filhote de urso | Sem diferença à vista; o sexo só na ficha do bicho e a ursa com filhote numa linha da ficha |
| EXTRA-1 lobo de guarda | Coleira de couro, filhote | Lobo como o selvagem, filhote em tamanho de adulto |
| H2-2 carroça | Peça colocada na vila (2 × 1) | A carroça fica estacionada perto do estandarte. Ainda não é uma peça de construção. |
| H2-2 ponte | Tabuleiro e estaca de ponte | Blocos lisos novos `BridgeDeck` (tábua) e `BridgePile` (tora escura) |
| H2-2 trilha | Trilha pisada | Bloco liso `Trail`, terra um tom mais clara |
| H2-2 itens | Ícones da carroça e do arreio | Ícone da mão (o do carrinho) recolorido |
| H2-2 marca | "Falta rampa" e "falta ponte" no mundo | Estaca de pedra (ou de madeira com tábua) com placa vermelha |
| H2-3 emboscada | Orc carregando pilha (o mesmo de H1-2) | O orc de hoje com a carga sobre a cabeça |
| H2-3 caravana vizinha | Guarda e mercador vizinhos com roupa própria | Aldeões comuns com rosto e cores sorteados (o guarda com a roupa do ofício de guarda) |
| H2-1 posto | Ícones de "Não trazer" e da carroça na tela | Cadeado e bolsa, que já existiam |
| H4-1 blocos | Cristal (3 tons, facetado, brilha), cogumelo luminoso, ninho, tijolo antigo com musgo, porta de pedra (selada e aberta), arca antiga | Blocos lisos com cor própria: cristal azul-claro, cogumelo luminoso verde-água (bloco inteiro, atravessável), ninho terra escura, tijolo escuro esverdeado, porta cinza, arca marrom; o brilho do cristal e do cogumelo são cubinhos acesos que sobem (`Client/DeepCaveRenderSystem.cs`) |
| H4-1 peças | Lampião de cristal, pedestal com relíquia (5 aparências), sino de prata, lente na balista | Lampião: modelo do poste de luz; pedestal e sino: baú de pedra; a relíquia exposta não aparece em cima |
| H4-1 criaturas | Morcego (voo e pendurado) | Não existe ainda |
| H4-1 criaturas | Rastejante (andar, rondar, atacar, fugir, morrer) | Caixas escuras: corpo baixo, cabeça, seis patas que se mexem andando, dois olhos acesos |
| H4-1 criaturas | Sentinela de pedra (dormente, levantar, andar, golpe, desabar) | Blocos de pedra empilhados (pernas, tronco, braços, cabeça); olhos acesos só acordada |
| H4-1 na mão | Vela | Não aparece na mão (só a luz da regra) |
| H4-1 itens | Cristal, cogumelo luminoso, glândula, peixe cego, coração de pedra, relíquia, tábua, lampião, pedestal, lente, barras de prata e ouro, sino, joia | Silhuetas existentes recoloridas (minério, maçã, bolsa, coração, prêmio, livro, vela, bloco, coroa) |
| H4-2 alquimia | Bancada de alquimia (alambique de cobre e vidro em blocos, frascos) | Modelo da bancada de carpinteiro |
| H4-2 alquimia | Almofariz, frasco vazio e cheio em sete cores | Silhuetas existentes recoloridas (mão, bolsa, coração) |
| H4-2 alquimia | Pose de trabalho na bancada, gesto de beber (3 s) | A pose de oficina de sempre; o gesto de comer |
| H4-2 alquimia | Marca de quem está sob efeito | Dois cubinhos acesos da cor da poção subindo (`Client/AlchemyRenderSystem.cs`) |
| H2-6 milícia | Ícone da lança de milícia | Ícone das espadas recolorido (a lança B na mão, a estocada e o item no chão entraram em 22/12) |
| H2-6 milícia | Fundas guardadas no suporte (F-004, 22/12: penduradas, até 4, no lugar de arma como as lanças) | **Provisório, a rever**: o modelo do item (`items/sling`) virado com o comprimento para baixo, a 60% do tamanho, pendurado na travessa de cima entre dois ganchos, no encaixe de uma arma (os de fora primeiro; as lanças em pé nos que sobram). Sem arte nova; a 60% para caber entre os ganchos sem tocar a lança ao lado (`ObjectArtRenderSystem.SlingAt`) |
| H2-6 expedição | Trouxa de viagem nas costas | Nada (a própria spec aceita) |
| H4-5 floresta | Blocos: madeira e folha ancestrais, musgo, pedra de pé, flor-da-lua | Blocos lisos de três tons desenhados pelo terreno (cores em `BlockRegistry`); a flor-da-lua é um bloco claro inteiro, com um cubinho aceso em cima à noite |
| H4-5 floresta | Árvore ancestral em três portes e a árvore-mãe, com raízes em arco | Gerada em blocos pela regra (`AncientGrove.BlockAt`): tronco, raízes em viga e pé, copa em camadas octogonais; sem modelo de voxel por cima; os três portes são a variação de tronco e altura |
| H4-5 floresta | Flor-da-lua fechada de dia e aberta à noite; muda ancestral em quatro estágios | A flor é o mesmo bloco de dia e de noite; a muda são blocos de madeira e folha ancestrais em quatro tamanhos |
| H4-5 floresta | Estruturas: círculo de pedras, pedra de pé (peça) | O círculo são os blocos de pedra de pé; a peça usa o modelo do pedestal (ou o baú de pedra) |
| H4-5 floresta | Itens: tora ancestral, seiva, galhada, cajado, arco longo, chá da lua, bálsamo | Silhuetas existentes recoloridas (tora, bolsa, folha, prêmio, mão, coração, bloco) |
| H4-5 criaturas | Fada (cubinhos de luz) | **Arte aprovada no jogo** (adendo H4, `fauna/fairy_a/b/c`): duas fadas separadas em volta de cada flor-da-lua à noite, na volta de antes. Animação a rever pelo Felipe |
| H4-5 criaturas | Coruja (figurante) | **Arte aprovada no jogo** (corujas A, B e C pousadas no alto de uma em cada quatro árvores ancestrais, à noite). Animação a rever pelo Felipe |
| H4-5 criaturas | Cervo-branco; javali-de-musgo (andar, fuçar, investir) | Cervo-branco: **arte aprovada no jogo** (C, com o passo do cervo; o pescoço parado, a rever pelo Felipe); javali: o urso de hoje a 70% (sem arte; rejeitado no pacote); retratos do cervo e do urso |
| H4-5 criaturas | Guardião (parado como árvore, erguer-se, andar, golpe, derrubar ferramenta, cair) | Cubos: duas raízes de pernas, tronco, dois galhos de braços, copa em três tons; parado, afundado no chão; acordado, olhos acesos e braços balançando (a arte do guardião menor está em revisão). O grande guardião B8 aprovado está pronto no catálogo (`fauna/guardian*`, `ForestRenderSystem.DrawGreatGuardian`), à espera da mecânica do grande guardião |
| H4-5 criaturas | O espírito (surgir, ouvir, sumir) | **Arte aprovada no jogo**: o cervo, o urso ou o lobo de folhas (o bicho próprio de cada floresta, sempre o mesmo), escala 1,32, girando devagar com cubinhos de luz subindo, enquanto alguém fala com ele; sem surgir nem sumir. Animação a rever pelo Felipe |
| H4-5 Druida | Roupa própria; as quatro formas com passagem em cubinhos; a coruja nova, com voo | **Arte aprovada no jogo**: o traje A2 (manto, galhada e coroa de folhas, cajado em estocada ao trabalhar) e as quatro formas do Bosque A (lobo, urso e cervo com o passo de antes; a coruja pousada parada e de asas abertas batendo ao andar), com o cubinho verde aceso em cima. Sem passagem de forma. Animações a rever pelo Felipe |
| H2-4 posto atacado | Poste dos orcs no lugar do marco (posto tomado) | Estaca de tora com um bloco escuro em cima, ao lado do marco caído (`OutpostRenderSystem.DrawOrcPole`) |
| H3-1 cidade | Mesa do prefeito (peça 2 × 1) | Modelo da mesa comum (`furniture/table`, que tem 2 × 2: passa um bloco da ocupação); ícone da mesa |
| H3-1 cidade | Estandarte de cidade (maior que o marco, menor que o da capital) | O marco do posto, igual ao de um posto |
| H3-1 cidade | Cofre de imposto na carroça | Nada à vista (o número na ficha da cidade) |
| H3-1 cidade | Pose de despacho (sentado à mesa escrevendo) | O prefeito fica de pé, virado para a mesa, sem pose própria |
| H3-2 vizinhos | Moradores à vista com a roupa do ofício nas cores da vila | Aldeão comum com o rosto do morador e a roupa do ofício de hoje, sem as cores da vila |
| H3-2 vizinhos | Enviado (roupa própria, bastão ou faixa) | Aldeão comum (rosto do morador), sem roupa própria |
| H3-2 vizinhos | Chefe (retrato na ficha) | Só o nome |
| H3-2 guerra | Soldado vizinho (guarda nas cores da vila) | Desenhado como orc (é um invasor do `RaidSystem` com a marca da vila): é o mais provisório da especificação |
| H3-2 guerra | Ruína de vila arrasada | As casas ficam de pé, vazias |
| H4-3 blocos | Gelo translúcido, cristal glacial, neve funda | Blocos lisos: gelo azul-claro opaco, cristal glacial azul forte (distinto do de caverna); neve funda não existe |
| H4-3 planta | Flor-da-neve | Bloco branco atravessável (como o cogumelo luminoso) |
| H4-3 peças | Tenda (armada e enrolada), caixa de gelo, câmara fria, tapete de pele, mesa do troll | Tenda: o estandarte de tecido; caixa de gelo: o caixote; câmara fria: o baú de pedra; tapete de pele: o tapete; a mesa é uma laje de tijolo escuro 3 × 3 |
| H4-3 roupa | Casaco de pele no aldeão | O torso do colete |
| H4-3 criaturas | Lebre, cabra-montês, lobo-das-neves | Os modelos de coelho, cervo e lobo, sem recolorir |
| H4-3 criaturas | Urso-gigante (pelo claro, dormir e levantar) | O urso em escala 1,6, sem pelo claro |
| H4-3 criaturas | Troll (sentado, avisar, andar, atirar pedra, golpe, comer, cair) | Blocos de pedra cinza (tronco, cabeça, braços), mais baixo sentado e alto de pé (`Client/MassifRenderSystem.cs`) |
| H4-3 criaturas | Elemental de gelo (vagar, golpe, desfazer-se) | Cinco cubos azuis acesos girando e flutuando |
| H4-3 efeitos | Nevasca em cubinhos, respiração visível, vista reduzida (a névoa de tempo fechado) só nas áreas frias | Nada no céu: na subida de 21/12 a nevasca deixou de cair como a neve, porque `DayNight.cs` é da frente do céu (a linha pronta é `snowing = kind == WeatherKind.Snow \|\| kind == WeatherKind.Blizzard`); a respiração: um cubinho branco saindo da cabeça de quem está com Calor abaixo de 50 |
| H4-3 itens | Pele grossa, casaco, tenda, gelo, cristal glacial, flor-da-neve, pele de urso-gigante, caixa de gelo, câmara fria, elixir de calor, tapete de pele | Silhuetas existentes recoloridas (bolsa, bandeira, minério, folha, bloco, coração) |
| H4-6 blocos | Basalto, cinza, obsidiana, crosta, ferro negro, cristal ígneo, enxofre | Blocos lisos de cor própria (`BlockRegistry`); o cristal ígneo conta como bloco que brilha na caverna |
| H4-6 lava | Malha própria, brilho, cubinhos de brasa subindo, sem transparência | Cada célula de cima de lava é um bloco aceso (4 tons, a altura pela quantidade) por `CubeFx`, e uma brasa a cada 23 células subindo (`Client/LavaRenderSystem.cs`); sem malha própria nem textura |
| H4-6 fogo | Chama em blocos sobre o que queima, 10 s, e a peça some | O fogo de cubos (`CubeFx.Fire`) sobre o bloco e sobre a âncora da peça enquanto arde |
| H4-6 fumarola | Fumarola e jato | Faíscas um segundo antes e fumaça de cubos no jato; a boca é só o bloco da encosta com enxofre em volta |
| H4-6 vapor | Vapor em cubinhos quando lava encontra água | Não existe |
| H4-6 peças | Poste de oferenda, altar ígneo, crânio do dragão em pedestal | Poste: o boneco de treino; altar: o baú de pedra; crânio: o pedestal (ou o baú de pedra) |
| H4-6 itens | Traje de salamandra, armadura de escamas, flecha de obsidiana, pote incendiário e os materiais | Silhuetas existentes recoloridas (bolsa, minério, mão, coração, prêmio); o traje e a armadura não mudam o aldeão |
| H4-6 criaturas | Abutre (circular), escaravelho (andar, encolher), salamandra (andar, morder), elemental de fogo (sair da lava, vagar, golpe, apagar-se) | **Arte aprovada no jogo** (`Client/VolcanoRenderSystem.cs`): abutre B circulando com as asas batendo, escaravelho C (menor enrolado), salamandras A, B e C, elemental B3 em partes (fogo em partícula de cubinhos, as chamas girando de antes); sem morder, golpe, sair da lava nem apagar-se. Animações a rever pelo Felipe |
| H4-6 dragão | Modelo grande em blocos com todas as animações (dormir enrolado, acordar, andar, morder, cauda, sopro, levantar voo, voar em círculo, mergulho com sopro, pegar presa, cair, fugir) | **Arte aprovada no jogo**: o Rubro (+55 %) em terra (pousado, dormindo, caído, acordado) e de asas abertas batendo (voando, atacando), trocados pelo estado; o fogo de cubos da boca no ataque e no chão; o tesouro como blocos dourados acesos. Sem dormir enrolado, morder, cauda, levantar voo, mergulho, pegar presa nem cair: animações a rever pelo Felipe |
| H4-6 Fúria (provisório, o Felipe revê) | Fogo pelas frestas das escamas; preparação animada de cada especial (erguer para o mergulho, abrir as asas, inspirar para o sopro, rugir); marcação no chão; rastro de fogo; poeira das asas | Só partículas em cubinhos e marcações (`Client/DragonFuryRenderSystem.cs`), sem mexer no modelo do corpo: brasas no dorso e nos flancos na fase; a área do especial em cubos acesos no chão que piscam mais rápido perto do fim (anel do rugido e das asas, linha do mergulho, anéis do magma, faixa ou cone do sopro); fumaça na boca no rugido, faíscas na boca no sopro e no magma; no mergulho ele sobe 6 blocos durante o aviso (posição de jogo); as asas: fumaça abrindo em volta; o rastro: chamas pequenas numa célula em duas (até 48) e brasa no resto. Poses próprias do modelo (erguer, asas abertas no chão, inspirar, rugir, mergulhar) ficam para a arte do Rubro |
| H4-6 Mago | Roupa própria, lança de fogo, muro de chamas | Traje C2 aprovado no jogo (manto marfim e cobre, cajado em estocada ao trabalhar; animação a rever pelo Felipe); lança e muro sem efeito visível (o muro aparece só pela madeira que queima) |
| H3-3 governo | Proclamação no estandarte, assembleia, treino junto ao suporte (a especificação não lista arte) | O governante e os adultos de pé virados para o estandarte, sem pose própria; o treino com a pose de oficina virada para o suporte |
| H4-4 blocos | Lama, lama corrompida, relva morta, turfa, teia | Blocos lisos de cor própria (`BlockRegistry`); a teia é um bloco claro inteiro, não sólido |
| H4-4 água | Água parada do pântano, a contaminada (cor própria) e a neblina baixa do bioma | A água de sempre (a frente da água e do céu não é minha); sem neblina própria |
| H4-4 flora | Salgueiro-do-brejo (são e nu, três tons), junco, flor-do-brejo, fungo tóxico, erva-de-bruxa | O salgueiro gerado em blocos pela regra (`Swamp.WillowBlock`: tronco de 3 ou 4, copa larga de um tom só, beira que pende); na mancha fica o tronco. As plantas são blocos inteiros que não atrapalham o passo. As árvores comuns na mancha: um tronco nu em cubos no lugar do modelo |
| H4-4 estruturas | Coração (árvore morta com núcleo que pulsa), raiz aflorada (viva e cortada), palafita da bruxa, marco de contenção, passadiço | Coração e raízes em blocos de madeira morta (`Swamp.StructureBlock`), o núcleo em dois blocos escuros com um cubo aceso que pulsa; raiz cortada: fica o toco de 1. Palafita em tábua, madeira escura, sapê e escada. O marco usa o modelo do pedestal; o passadiço é um bloco de tábua |
| H4-4 itens | Máscara de ervas (no rosto), colete de escamas e os 15 itens novos | Silhuetas existentes recoloridas; a máscara e o colete não aparecem no aldeão |
| H4-4 criaturas | Fogo-fátuo, lagarto-do-brejo, sapo-boi (língua), aranha gigante (tecer, picar), afogado (levantar-se, afundar) | Cubos (`Client/SwampRenderSystem.cs`): lagarto baixo de quatro patas, sapo largo de olhos acesos, aranha de oito pernas, afogado cinza que sobe da água; um cubinho roxo sobre a criatura corrompida. Fogo-fátuo: um cubinho aceso girando sobre uma em cada quatro flores-do-brejo, à noite. Sem a língua nem a teia sendo tecida |
| Aldeão | Cabelo comprido do Arqueiro com a aljava nas costas | O cabelo comprido roça 1 voxel na aljava em parte da animação (visto em 26/12 no `AnimationClipTests`); os outros cabelos não encostam. |
| H4-4 bruxa | Retrato e modelo | Cubos na porta da palafita (corpo, cabeça, chapéu); sem retrato |
| H4-4 efeitos | Miasma, brilho, esporos em cubinhos; fumaça do incenso | Esporos roxos subindo na mancha perto da câmera; fumaça de cubos sobre a luz com incenso; sem nuvem de Miasma |
| H4-7 erupção | Coluna de fumaça em blocos vista de longe, bocas, cobertura de cinza sobre chão e telhados, céu escurecido, tremor de tela | Nada visual: o tremor é só a regra (`Eruption.Quaking`, os sinais), o céu é um número (`Eruption.SkyLight`, 0,65 sob a cinza: o céu é da outra frente), a cinza é regra sobre a lavoura e o pensamento (sem bloco de cobertura). As bocas são células de lava pela simulação de H4-6; a lava da frente aparece só onde está carregado; o campo de basalto é bloco |
| H4-7 surto | Mancha que pulsa, neblina que escurece, fogo-fátuo que some, madeira morta, a semente (coração pequeno) | A mancha pulsa pelo raio (blocos do gerador); a madeira morta é o tronco nu de sempre (o gerador não põe folha dentro do raio que o surto alcançou: `SwampSite.Withered`); a semente é um tronco de madeira morta de 4 com o núcleo embaixo (`Swamp.StructureBlock`); neblina e fogo-fátuo sem mudança (`Surge.DarkFog` pronto para a outra frente) |
| H4-7 dragão errante | O modelo do dragão com outra cor; bandos de aves; a luta no ar (os dois em círculo, com sopros) | O modelo aprovado do Rubro em azul-cinza (arte H4), nas mesmas poses e escala (`WorldEventRenderSystem`); sem bandos de aves; a luta é uma linha no diário. Animações a rever pelo Felipe |
| H4-7 migração | Carroça orc de suprimento; orcs em coluna | Os orcs de sempre (em viagem não aparecem; no ataque de passagem, os modelos de orc); as carroças são número; o segundo acampamento não tem estruturas (o totem é um ponto: guardas em volta dele, os orcs de sempre) |
| H4-7 meteoros | Risco no céu em cubinhos, clarão, cratera, bloco de ferro-do-céu (escuro, com pontos claros), estilhaço | Cratera cavada em blocos; ferro-do-céu é um bloco liso azul-escuro (`BlockRegistry`, sem os pontos claros); estilhaço e lâmina com ícones recoloridos; sem risco nem clarão (estrelas cadentes dos sinais: pendência do céu) |
| H4-7 peças e itens | Astrolábio; lâmina estelar | Astrolábio: o baú de pedra (`ObjectArtRenderSystem`); a lâmina não aparece no Guarda (só o ataque muda) |
| EXTRA-3 espécies esperando arte | Raposa e gato-do-mato como mascote (modelo, andar, deitado, retrato e o bicho selvagem de que vêm: um `WildAnimalKind` novo cada) | As linhas já estão em `PetRules.Species`, desligadas (`On = false`); ligar = o modelo + o tipo selvagem + `On = true` |
| EXTRA-3 lebre-das-neves | Modelo próprio da lebre-das-neves como mascote | O modelo do coelho (como a lebre selvagem do maciço, H4-3) |
| EXTRA-3 pose de brincar | Aldeão agachado e o bicho pulando diante dele, sem atravessar | A pose de sentar no chão da fogueira (`Use.SitGround`), a 2 blocos do mascote parado; conferida em `AnimationClipTests` ("Brinca") |
| EXTRA-3 mascote deitado | Coelho e lobo deitados ao lado da cama | O bicho parado (o pastar de sempre) ao lado do dono na cama |
| EXTRA-3 ícones | Ícone do mascote na ficha (pixel art, quadrado), um por espécie | O ícone do coelho (`icons/coelho`) para todas, também para o lobo |

| EXTRA-10 fogueira | Lareira da praça (nível 3) e Chama da capital (nível 4) | Modelos nossos, para o Felipe ver: `furniture/fire_square` (mureta de tijolo e quatro pilares com bronze) e `furniture/fire_capital` (bacia de bronze e ouro num pedestal, um cristal em cada canto). O nível 2 é a fogueira A aprovada; o nível 1, a de sempre |
| EXTRA-10 fogueira | A obra crescendo | O nível seguinte transparente por cima do atual, como toda peça a montar |
| EXTRA-10 galhada | Troféu da galhada branca na parede; ícone próprio | Modelo nosso, para o Felipe ver: `furniture/antlertrophy` (escudo de tábuas e a galhada); ícone de prêmio |
| EXTRA-10 aliança | A aliança na mão do aldeão, ícone próprio e o gesto da entrega | Nada no modelo; ícone de moedas na ficha; o gesto da conversa |

## Para olhar com calma

| De onde | O quê |
| --- | --- |
| BASE-1 névoa | 18 capturas em `Captures/Nevoa`. Defeitos: uma placa escura no canto inferior esquerdo com a câmera baixa; no zoom máximo o olho fica dentro da névoa; nuvens na altura da câmera no zoom máximo. |
| BASE-1 névoa | Decidir: limitar o zoom máximo ao raio da área desenhada? |
| BASE-4 mundo | O vale que liga o pântano ao mar (aprovado em 18/12, ainda não visto). |
