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
| Avisos | Pilha de avisos | **A · Uma pilha só, sob o relógio** (20/12) | No jogo (20/12, `GameUI.Avisos.cs`): sob o relógio, antes da previsão; linhas para emboscada (carroça, estrada ou caravana vizinha perto), posto atacado ("tomado em N s"), posto tomado ("levam tudo em N dias"), estandarte sendo tomado (medidor), com o chefe, com os orcs (cartão de dias) e seca prevista (mel). O aviso novo abre a janela uma vez e pausa; ao fechar, o jogo volta à velocidade de antes e o aviso fica como linha; some quando acaba. Diferente do mockup: o posto tomado também é linha; a seca e o estandarte com o chefe não pausam (a seca abre uma janelinha com secura, rios e lavoura; o chefe e o medidor levam a câmera). A emboscada, o posto e o estandarte saíram da faixa de Defesa. captura em `Captures/Telas/` (teste `GameDemoCapture.DefenseScreens`, grupo interface) `avisos-A.png` |
| H2-3 emboscada | Janela da emboscada | **B · Escolher quem vai, com o tempo de cada um** (20/12) | No jogo: topo vermelho, chips de orcs, escolta e pilhas (carroça) ou "N de pé"; "Ajuda N de M" com todo lutador livre de qualquer lugar, de onde sai e o tempo andando (mais perto primeiro, todos marcados; clique desmarca); Ver e Mandar · N (só os marcados: `Ambushes.HelpOptions`, teste `AmbushTests.ChoosingWhoHelps_OnlyTheTickedGo_NearestFirst`). Diferente: sem chip do boi; o tempo é estimado em linha reta ×1,25 na velocidade de andar. `emboscada-B.png` |
| H2-4 posto atacado | Posto atacado | **B · Janela que pausa: escolher quem vai** (20/12) | No jogo: chips orcs, guardas lá, abrigados, "tomado em N s"; "Reforço N de M · tempo do mais lento", lutadores com vida e ofício ou o motivo (apagados); Ir até lá e Mandar · N. `posto-atacado-B.png` |
| H2-4 posto atacado | Posto tomado | **A · Ficha ao lado do posto** (20/12) | No jogo: ao lado do posto (preso na tela), topo vermelho: guarnição, "levam tudo em N dias", pilhas lá, ânimo −10 · N moradores, Retomar · N (todos os prontos; os nomes na dica). Diferente: sem "Abandonar" (abandonar posto tomado não existe) nem "N construções" (não há contagem); sem a chave "Ficam como moradores" (continua na janela Postos). `posto-tomado-A.png` |
| H1-3 ataque | Atacar o acampamento | **A · Uma janela: quem vai e o objetivo** (20/12) | No jogo: abre pelo Atacar da ficha do acampamento, pela faixa de Defesa e pelo aviso do estandarte (com Retomar já escolhido). Quem vai (vida, ofício ou motivo); objetivos em quadros com tempo e o que dá (ou por que não, apagado); "Retomar o estandarte" só quando ele está lá; Lá: visto há N h, guerreiros, patrulha fora, blocos e tempo; "recua com N caídos" e Partir · N. Diferente: o totem fica apagado com o chefe em casa (antes podia ser escolhido); "patrulha fora" sem número. `atacar-A.png` |
| H1-3 ataque | Grupo fora | **A · Ficha ao lado do acampamento** (20/12) | No jogo: título pela fase (a caminho, no acampamento, voltando); objetivo com barra e segundos (saque: cargas); o grupo com vida, "caído"/"solto"; orcs de pé e "recua com +N caídos"; Trocar objetivo abre os outros objetivos na própria ficha; Recuar. `atacar-fora-A.png` |
| H1-4 estandarte | Medidor do estandarte | **B · Sobre o estandarte, com atalho sob o relógio** (20/12) | No jogo: "Tomando · N / 30 s" com barra sobre o estandarte no mundo; a linha da pilha com o ícone e a barra leva a câmera até ele. `estandarte-medidor-B.png` |
| H1-4 estandarte | Estandarte com os orcs | **A · Contador sob o relógio** (20/12) | No jogo como linha maior da pilha de avisos (não um painel à parte): título, "N dias", 10 quadrados (vermelho = dia passado), ânimo −15, sem novos moradores, título parado (dentro do cartão, não no canto esquerdo) e Retomar o estandarte (abre Atacar A). `estandarte-dias-A.png` (= `avisos-A.png`) |
| H1-4 estandarte | Derrota | **A · O que a vila foi e os saves** (20/12) | No jogo: dias, moradores, casas, ataques vencidos (o maior número de vitórias de um morador); "Voltar a" com os saves desta vila (o mais novo marcado), Menu e "Carregar o do dia N" (volta ao menu e abre o save). Diferente: sem "estandarte de pé / com os orcs" em cada save (o meta do save não guarda). `derrota-A.png` (na captura não há save) |
| H2-6 milícia | Milícia por assentamento | **B · Cada pessoa, a marca como chave** (20/12) | No jogo: a faixa de Defesa tem um botão por assentamento que abre a janela; chips marcados, armados e sem arma (convocada), suporte; cada morador que pode servir (mais corajoso primeiro), ofício e Coragem, a arma (ou a preferida antes de convocar, "sem arma" convocada, "—" sem marca) e a chave; Vigília longa · ânimo −8 (com as horas convocada) e Convocar · N ou Dispensar. `milicia-B.png` (captura antes da correção que tira da lista quem já luta pelo ofício) |
| H2-6 engenheiro | Máquina de cerco | **A (em montagem) e B (pronta)** (20/12) | No jogo: ficha ao lado da máquina. A: Montando/Desmontando com barra e segundos, motivo (precisa de um Engenheiro, esperando material, engenheiro dormindo). B: o engenheiro da vila e o nível da mão que montou, "alcance +N%", operador (e quem carrega na catapulta), alcance, lente (no estoque / montar · 10 s / montada), Desmontar; embaixo a lista para escolher a equipe e, na catapulta, Escolher alvo. Diferente: sem munição (não existe); o nome é o do engenheiro de hoje, o nível é o de quem montou. `maquina-A.png`, `maquina-B.png` |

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

Escolhidas em 20/12 (a implementar): Emboscada B com a pilha de avisos, Mapa com grupos, Milícia B, Máquina de cerco, Luz, porta da ruína, zona de caça, lobo de guarda, moradores (doentes e por família), quarta marca, livro da vila, aba Estoque. Expedição: A ou B em aberto. Pranchas novas esperando reação: "Caminho por pontos" (mecânica nova pedida por ele) e "Avisos". Pedido à parte: rever a mecânica de animal de estimação.

Também escolhidas em 20/12: Atacar A, Grupo fora A, Estandarte tomado B, Estandarte com os orcs A, Derrota A, Posto atacado (janela B + linha na pilha de avisos; posto tomado), Falta ponte, Frente de obra, Alquimia B. Regra para toda receita: ingrediente que falta em vermelho e parcial como "1/2". Em aberto: Carroça A ou B; Expedição A ou B.

Mockups do que ainda vai entrar, publicados em 20/12 (esperando reação): Cidade e capital (carta, cidade A/B, lote, capital); Vizinhos e diplomacia (vila vizinha A/B, enviado, guerra); Governo e caminhos; Frio, pântano e floresta (Calor e Miasma na ficha, sobreposição de frio, bruxa, raiz, espírito); Druida, mago e dragão; Eventos e ameaças (evento, camada de ameaças do mapa). Nomes de poderes, preços da bruxa e números do dragão nessas pranchas são exemplos: valem as tabelas das specs.

| Página do artefato | Versões | Recomendação |
| --- | --- | --- |

## Telas esperando mockup

| De onde | Tela | O que existe hoje |
| --- | --- | --- |
| H1-5 predadores | Ícone de toca no mapa e legenda | Letra "L" ou "U" na região de uma toca achada |
| H2-5 seca | Dia em que a seca começa, à vista na previsão (a faixa de aviso da prancha Tempo C espera confirmação) | O número da Secura sob o relógio; o dia só na dica |
| H2-5 doença | Filtro "doentes" na lista de moradores | Nada |
| H2-5 rebanho | Priorizar o tratamento de um cercado | Nada |
| BASE-2 viagem | Marcador do grupo em viagem no mapa | Nada; na ficha, chip "Em viagem" |
| BASE-2 viagem | Botão de chamar o grupo de volta | Nada (a função existe) |
| BASE-4 mundo | Barra de progresso ao criar o mundo | Texto da etapa ("relevo (2 de 4)") |
| BASE-4 mundo | Planta do mundo no painel de desenvolvedor | Nada |
| BASE-3 assentamentos | Nome do lugar junto da barra de estoque | A barra já lê o estoque do lugar que a câmera olha; o rótulo da vila mostra "Posto" |
| BASE-3 assentamentos | Filtro por lugar na lista de moradores | Nada |
| BASE-3 assentamentos | Avisos e diário dizendo o lugar | Nada |
| H1-3 ataque | Marcador do grupo atacando no mapa | Nada (como a viagem de BASE-2) |
| H1-4 estandarte | Marcador no mapa e no mundo de onde está o estandarte | No mundo, o próprio estandarte onde está; botão "Ver estandarte" na faixa de Defesa leva a câmera; nada no mapa |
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
| H2-3 emboscada | Trecho de rota que os orcs conhecem, marcado no mapa depois do aviso da patrulha | Nada no mapa nem no mundo; a linha "Uma patrulha orc viu nossa carroça" no diário leva ao ponto |
| H2-3 emboscada | Avisos: carga levada com quantas pilhas; caravana vizinha em apuros | Linhas no diário: "Os orcs levaram uma pilha de X da carroça" / "mais uma pilha (N pilhas)"; "A caravana de X está em apuros na estrada!" com pausa |
| H4-1 cavernas | Sobreposição de luz junto às camadas de corte (claro e escuro do nível visível) | Nada; a regra existe (`DeepLight.IsLit`) |
| H4-1 cavernas | Janela de conhecimento achado (o que cada tábua libera) | Uma linha no diário ao chegar cada tábua: "Tábua do lampião no estoque: libera …" |
| H4-1 cavernas | Ficha do aldeão: vela (quanto resta) e o estado "No escuro" | Só o pensamento "No escuro" (−5) na lista de pensamentos; a vela não aparece |
| H4-1 cavernas | Confirmação ao marcar a porta de uma ruína ("Algo guarda este lugar") | Uma linha de perigo no diário ao marcar; não pede confirmação |
| H4-1 e H3-5 | Camada de recursos do mapa: bocas, salões achados, fendas, ninhos de pé, ruínas abertas e fechadas | Nada (os dados estão em `DeepHallState`: achado, fenda achada, ruína achada, ninho, aberta) |
| H4-1 relíquia | Vender (120) e dar de presente a um vizinho (200) | Vende pelo valor 120 no comércio de hoje; o presente espera H3-2 |
| H4-1 lente | Montar a lente numa balista (+25% de alcance) | A lente é feita (engenheiro), mas não se monta: falta a ordem de montar; número em `DeepKnowledge.LensReach` |
| H4-1 sino | O vigia tocar o sino no aviso de ataque (milícia armada 30% mais rápido) | O sino se faz e se põe; o efeito espera a milícia (H2-6): `DeepKnowledge.BellRings` e `BellMusterFactor` |
| H4-2 alquimia | Painel de alquimia: as sete poções com o efeito numa linha, doses em estoque, regra de uso e reserva | No cartão de cada receita de poção (janela de ofícios): o efeito numa linha, a regra (botão que gira entre as possíveis) e "Guardar" com − e + |
| H4-2 alquimia | Ficha do aldeão: efeito ativo com o tempo que resta, "Dar poção" | Uma faixa na aba Agora: o efeito com as horas que restam, a ressaca, a dose que leva, e um botão "Dar …" por poção no estoque (dica: o que ela dá) |
| H4-2 alquimia | Janela de grupo: poções levadas (uma linha por poção, com a quantidade) | Nada: o grupo não tem janela de carga; só os lutadores levam a cura pela regra (vale também no encontro e no ataque ao acampamento) |
| H4-2 adubo | Marcar canteiro para o adubo | Botão "Adubar: sim/não" e "N de M adubados" na janela do campo |
| H2-6 milícia | Ficha do morador: marca Milícia | Botão "Milícia" / "Na milícia" nas ações da ficha (dica com o motivo quando não pode) |
| H2-6 milícia | Suporte: o que guarda | Nada: a ficha da peça é a genérica (o número aparece só na linha da Defesa) |
| H2-6 engenheiro | Motivo de bloqueio no contorno da peça ("precisa de um Engenheiro") | Só na ficha da máquina (estado no topo) |
| H2-6 expedição | Janela de expedição: as 8 direções com o que se conhece, lista de moradores com o que cada ofício traz, provisões × estoque, dia de retorno, Partir apagado com o motivo | O compasso do Mapa (Cidade › Mapa) manda o cartógrafo; "Ir na expedição" na ficha marca os acompanhantes (dica com o que o ofício traz); "Partir em expedição (+N)" na ficha do cartógrafo; o motivo de não partir (comida que falta) sai na mensagem |
| H2-4 posto atacado | Estado do posto em uma palavra no cartão (em paz, descoberto, sob ataque, tomado há N dias) e "esvaziam em N dias" | Chip no cartão da janela Postos e na ficha, com as palavras da especificação (sem mockup próprio) |
| H2-4 posto atacado | Posto tomado no mapa, com a marca dos orcs e os dias que faltam | Na região do posto, "O" e o número de dias em cor de telha, com a dica "Posto tomado pelos orcs: esvaziam em N dias" |

## Arte aprovada pelo Felipe em 19/12, a ligar no jogo

Aprovados: poço, toca de lobos, toca de urso, totem, fogueira (sem chama), depósito, jaula, tenda, marco do posto de pé e caído. **As estacas saíram: o acampamento orc não tem borda** (tirar do jogo o meio anel de estacas que a H1-1 pôs).

Prévia em `Captures/Fronteira/arte-fronteira.png` (gerada por `python Tools/voxart/frontier.py`). Desde 19/12 todos são gerados por `python Tools/voxart/build.py` em `Resources/Vox/frontier`. **Ligados**: totem, fogueira, depósito (vazio, pela metade, cheio), jaula (fechada com cativo, aberta sem), tenda, o marco do posto (de pé, caído na ruína, transparente a caminho e na mão ao fundar) e as tocas de lobos e de urso (desenhadas onde a toca está marcada, a boca virada para a vila; a mancha de terra ou pedra no chão fica, as pedras de bloco saíram). **Gerados e não ligados**: poço (o poço do jogo ocupa 1 bloco e o modelo tem 2 × 2: ligar pede mudar a ocupação da peça, decisão do Felipe). Os bichos da toca ainda podem nascer dentro do modelo (nascem perto do ponto da toca).

| Modelo | Substitui |
| --- | --- |
| Poço | O baú de pedra usado como poço |
| Toca de lobos, toca de urso | A mancha de terra ou pedra no chão |
| Totem, fogueira, depósito (vazio e cheio), jaula (fechada e aberta), tenda | Os blocos de tora e pedra do acampamento orc |
| Marco do posto (de pé e caído) | O estandarte em escala menor |

Dito pelo Felipe em 19/12: o marco caído está bom; a fogueira não leva chama no modelo, o fogo é feito pelas partículas em voxel, de noite. Fogueira, depósito e estacas foram refeitos na segunda rodada (fogueira sem chama e sem espeto; depósito de peles costuradas; estacas grossas).

## Arte provisória

| De onde | O quê | Provisório de hoje |
| --- | --- | --- |
| H1-5 predadores | Som do uivo | Não há; só a linha no diário |
| H2-5 seca | Poço | Modelo do baú de pedra |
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
| H2-1 posto | Carroça carregada e vazia | A carroça de hoje; a caixa fica verde-musgo quando leva carga |
| H2-2 carroça | Carroça (vazia, carregada, com arreio), condutor puxando, peça colocada na vila (2 × 1) | A carroça em cubos de sempre, estacionada perto do estandarte (não é peça); arreio: faixa vermelha na frente; o condutor anda ao lado como aldeão comum |
| H2-2 ponte | Tabuleiro e estaca de ponte | Blocos lisos novos `BridgeDeck` (tábua) e `BridgePile` (tora escura) |
| H2-2 trilha | Trilha pisada | Bloco liso `Trail`, terra um tom mais clara |
| H2-2 itens | Ícones da carroça e do arreio | Ícone da mão (o do carrinho) recolorido |
| H2-2 marca | "Falta rampa" e "falta ponte" no mundo | Estaca de pedra (ou de madeira com tábua) com placa vermelha |
| H2-3 emboscada | Orc carregando pilha (o mesmo de H1-2) | O orc de hoje com a carga sobre a cabeça |
| H2-3 caravana vizinha | Guarda e mercador vizinhos com roupa própria; a carroça da caravana | Aldeões comuns com rosto e cores sorteados (o guarda com a roupa do ofício de guarda); a carroça desenhada à frente do grupo é a de sempre em cubos, carregada enquanto leva mercadoria |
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
| H2-6 milícia | Lança de milícia (item e na mão), golpe de lança (estocada) | Ícone das espadas recolorido; na mão, a espada do guarda com a pose dele (a funda usa o modelo de antes) |
| H2-6 milícia | Suporte de armas vazio e com 1 a 4 armas | Modelo do boneco de treino |
| H2-6 expedição | Trouxa de viagem nas costas | Nada (a própria spec aceita) |
| H2-4 posto atacado | Poste dos orcs no lugar do marco (posto tomado) | Estaca de tora com um bloco escuro em cima, ao lado do marco caído (`OutpostRenderSystem.DrawOrcPole`) |

## Para olhar com calma

| De onde | O quê |
| --- | --- |
| BASE-1 névoa | 18 capturas em `Captures/Nevoa`. Defeitos: uma placa escura no canto inferior esquerdo com a câmera baixa; no zoom máximo o olho fica dentro da névoa; nuvens na altura da câmera no zoom máximo. |
| BASE-1 névoa | Decidir: limitar o zoom máximo ao raio da área desenhada? |
| BASE-4 mundo | O vale que liga o pântano ao mar (aprovado em 18/12, ainda não visto). |
