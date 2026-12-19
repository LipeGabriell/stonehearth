# Pendências de tela e de arte

O que cada lote implementado deixou esperando o Felipe: telas que pedem mockup com 2 ou 3 versões, e arte que está provisória. Atualizado a cada lote integrado. Começado em 18/12.

## Telas já escolhidas pelo Felipe

Artefato de telas: https://claude.ai/artifact/GAPfxJ5KCts1w4gU1vXnLD. Cópia das pranchas escolhidas (HTML e imagem) em `specs/mockups/`.

| De onde | Tela | Escolha | Estado no jogo |
| --- | --- | --- | --- |
| H2-1 posto | Lista e ficha de postos | **B · Cartões em cima, ficha embaixo** (19/12) | No jogo (19/12), janela "postos" aberta pelo botão "Postos" da aba Geral da Cidade. Diferente do mockup: o contador 3/3 conta postos planejados, a caminho e fundados; "Mandar morador" e os dois "Mudar" abrem listas na própria ficha (o mockup não mostrava o que abrem); "Não trazer" mostra o ícone de cadeado (não há ícone próprio); cartões de ruína e de posto desfeito aparecem na fila. Captura `outposts-B.png` (teste `GameDemoCapture.OutpostWindows`, grupo interface) comparada em 19/12: mesma disposição; o cartão único ocupava a largura toda (corrigido para um terço, sem nova captura) |
| H2-1 posto | Fundar posto | **A · Uma janela: grupo e carga lado a lado, lugar à vista** (19/12) | No jogo (19/12): o marco vai na mão (ferramenta) com etiqueta verde/vermelha ao lado do cursor; o clique abre a janela à esquerda com a etiqueta do lugar ao lado. Diferente do mockup: "N de 24 pilhas" conta pilhas de até 20 de um item (no mockup cada item contava 1); os itens oferecidos são toras, as comidas que a vila tem, cama, picareta, machado, enxada, pedra, grão, baú e carrinho; "Semente" não existe como item. Captura `outposts-found-A.png` comparada em 19/12: mesma disposição; a etiqueta do lugar no mundo não aparece na captura (o lugar fica fora do quadro da câmera da captura) |
| H2-5 seca | Previsão do tempo com a Secura | **C · o canto discreto sob o relógio** (previsão em ícones e o número da Secura), comentado "curti mto" no artefato em 19/12. A faixa de aviso no topo, da mesma prancha, espera confirmação. | A implementar |
| H1-1 acampamento | Ficha do acampamento orc | **A · Ficha ao lado do acampamento, ao clicar nele** (19/12) | A implementar |
| BASE-4 mundo | Escolha do estandarte | **A · Terras da vila com contorno; fora, escurecido** (19/12). No jogo o texto passa de "berço" para "terras da vila". | A implementar |
| H3-5 gestão | O que está travando | **B · Aba da Cidade, agrupado por lugar**, com o botão e a contagem no HUD (19/12). As abas Estoque e Transporte da mesma janela ainda pedem mockup. | A implementar com a H3-5 |
| EXTRA-1 rebanho | Ficha do cercado | **A · Janela com cada animal à vista** (19/12) | No jogo (`GameUI.Pen.cs`, `HerdWindow`): topo com "N de teto" e casal; rebanho em quadrados (moldura baga para fêmea, azul para macho; filhote menor com a idade; nome e amiga/amigo); Comida com barras de pasto e cocho e "Mudar o rebanho"; Dá; Excedente em segmento, manter machos com − e +, choco como chave no galinheiro; tratador e "Desfazer cercado". Diferenças: filhote com moldura fina em vez de tracejada (UI Toolkit não traceja), ícone da ovelha também para o gado, ícones genéricos em Comida (trigo, folha), Dá (bolsa, maçã) e Excedente (moedas) |
| H3-4 e H2-5 | Ficha do aldeão com vida, família e doença | **C · Duas abas: Agora (a B2 já escolhida, com a faixa de doença) e Vida (traços, marcas, árvore da família, amigos, o que viveu)** (19/12) | Feita: duas abas, a aba lembrada; faixa de febre/resfriado; árvore com mortos em cinza e clique na ficha; "O que viveu" só com o que o diário (40 linhas da vila) e o livro dos mortos guardam. Sem "Levar à enfermaria" nem "Dar poção" (não existem) |

## No artefato, esperando a escolha do Felipe

| Página do artefato | Versões | Recomendação |
| --- | --- | --- |

## Telas esperando mockup

| De onde | Tela | O que existe hoje |
| --- | --- | --- |
| H1-5 predadores | Ícone de toca no mapa e legenda | Letra "L" ou "U" na região de uma toca achada |
| H2-5 seca | Linha de Secura na previsão do tempo, com o dia em que a seca começa | Só na dica da previsão e no rótulo "Seca" |
| H2-5 doença | Filtro "doentes" na lista de moradores | Nada |
| H2-5 rebanho | Priorizar o tratamento de um cercado | Nada |
| BASE-2 viagem | Marcador do grupo em viagem no mapa | Nada; na ficha, chip "Em viagem" |
| BASE-2 viagem | Botão de chamar o grupo de volta | Nada (a função existe) |
| BASE-4 mundo | Berço destacado na escolha do estandarte | Cursor recusa com "Fora do berço da vila." |
| BASE-4 mundo | Barra de progresso ao criar o mundo | Texto da etapa ("relevo (2 de 4)") |
| BASE-4 mundo | Planta do mundo no painel de desenvolvedor | Nada |
| BASE-3 assentamentos | Nome do lugar junto da barra de estoque | A barra já lê o estoque do lugar que a câmera olha; o rótulo da vila mostra "Posto" |
| BASE-3 assentamentos | Filtro por lugar na lista de moradores | Nada |
| BASE-3 assentamentos | Avisos e diário dizendo o lugar | Nada |
| H1-1 acampamento | Ficha do acampamento (clicar nele ou numa estrutura) | Uma linha na faixa de Defesa |
| H1-3 ataque | Na ficha do acampamento: Atacar com a escolha de quem vai (lista dos que lutam, com vida, arma e o motivo de quem não pode) e do objetivo; com o grupo fora, a lista do grupo com vida, o objetivo com barra de progresso, trocar objetivo e Recuar (o mockup A da ficha não traz essas partes) | Na faixa de Defesa: um botão "Atacar: objetivo" por objetivo (vão todos os lutadores em condição), a lista dos lutadores com o motivo de quem não pode; com o grupo fora, uma linha com a fase, o objetivo e o trabalho em %, os nomes com vida, "Trocar: objetivo" e Recuar |
| H1-3 ataque | Marcador do grupo atacando no mapa | Nada (como a viagem de BASE-2) |
| H3-4 família | Agrupar por família na lista de moradores | Só o sobrenome no nome |
| H3-4 vivência | Escolher qual marca sai, ao ganhar a quarta (com pausa) | A quarta não entra e o diário avisa; `Marks.Replace` pronto |
| H3-4 família | Livro da vila (os mortos em ordem, com a causa) | Nada (dados no livro) |
| EXTRA-1 gado | Ficha do boi (uso e a quem está ligado) | Na ficha do animal: botões Cercado, Arado e Carroça (desligado: falta H2-2) e "No arado com [nome]"; nome do bicho por sexo e idade (Boi, Vaca, Bezerro...) |
| EXTRA-1 lobo de guarda | Ficha do lobo de guarda (vida, fome, tratador, posto, amizade) | Na ficha do lobo: nome, tratador, filhote, dias sem carne e o alcance; sem amizade à vista |
| EXTRA-1 caça | "Poupar fêmeas" na zona de caça e na ficha do caçador, com machos e fêmeas estimados | Botão "Poupar fêmeas: sim/não" e a linha "Na região: N machos, N fêmeas · só fêmeas por aqui" na faixa de zonas (região do centro da zona); nada na ficha do caçador |
| EXTRA-1 compra | Comprar animal vivo do mascate, escolhendo o sexo | Não existe: o primeiro casal vem do vizinho (gado só com vila de pastores conhecida) |
| EXTRA-1 e H3-5 | Linhas do painel de gargalos: "[Cercado] sem casal", "Pasto de [cercado] acaba em N dias", "[Lobo] com fome" | Nada |
| EXTRA-1 e H2-2 | Linha "boi" na ficha da carroça | Nada (a carroça com condutor não existe) |

## Arte aprovada pelo Felipe em 19/12, a ligar no jogo

Aprovados: poço, toca de lobos, toca de urso, totem, fogueira (sem chama), depósito, jaula, tenda, marco do posto de pé e caído. **As estacas saíram: o acampamento orc não tem borda** (tirar do jogo o meio anel de estacas que a H1-1 pôs).

Prévia em `Captures/Fronteira/arte-fronteira.png` (gerada por `python Tools/voxart/frontier.py`). Desde 19/12 todos são gerados por `python Tools/voxart/build.py` em `Resources/Vox/frontier`. **Ligados**: totem, fogueira, depósito (vazio, pela metade, cheio), jaula (fechada com cativo, aberta sem) e tenda. **Gerados e não ligados**: poço (o poço do jogo ocupa 1 bloco e o modelo tem 2 × 2: ligar pede mudar a ocupação da peça), tocas de lobo e de urso (a toca marca o chão com blocos em `Lairs.Mark`; trocar pelo modelo pede desenhar a toca no cliente e tirar os blocos) e o marco do posto (o posto avançado, H2-1, ainda não está neste ramo).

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
| H1-5 predadores | Toca de lobos e de urso (cova com ossos) | Mancha 3 × 3 de terra ou de pedra, com um ou dois blocos na borda |
| H1-5 predadores | Som do uivo | Não há; só a linha no diário |
| H2-5 seca | Poço | Modelo do baú de pedra |
| H2-5 doença | Ícone e pensamento de febre | O balão de resfriado serve para as duas |
| H1-3 ataque | Depósito em chamas e queimado | O depósito vazio com fumaça de cubos |
| H1-3 ataque | Totem caído (ruína) | O modelo do totem deitado |
| H1-3 ataque | Aldeão carregando outro | O caído some do mundo ao entrar na estrada com o grupo (BASE-2) |
| H1-3 ataque | Ruínas das tendas, da jaula e da fogueira | Os mesmos modelos, a jaula aberta e o depósito vazio |
| BASE-2 viagem | Ícone de "em viagem" | Usa o ícone de mapa que já existia |
| H3-4 vivência | Ícones de cada marca e cada título (pixel art, quadrado) | Ícones da interface reaproveitados (espadas, mapa, vela, coração, toras…); repetidos entre traços parecidos |
| EXTRA-1 gado | Vaca, boi (maior, com chifres), bezerro; pastando, deitado, ordenhada, no arado, na carroça com canga | Modelo da ovelha em escala 1,6 (bezerro: 1,6 × 0,6); o boi no arado anda ao lado do lavrador, sem arado nem canga à vista |
| EXTRA-1 rebanho | Galo (crista grande), pinto, carneiro (chifre enrolado), cordeiro | Galinha e ovelha; filhote no modelo do adulto em escala 0,6 |
| EXTRA-1 rebanho | Arado (item) | Caixote de item com a cor de madeira |
| EXTRA-1 pasto | Relva rapada | Bloco de terra |
| EXTRA-1 itens | Leite, queijo | Ícones de bolsa e de maçã recoloridos |
| EXTRA-1 fauna | Cervo macho com galhada e fêmea sem (macho maior no outono), filhotes de coelho na primavera, javali macho, filhote de urso | Sem diferença à vista; o sexo só na ficha do bicho e a ursa com filhote numa linha da ficha |
| EXTRA-1 lobo de guarda | Coleira de couro, filhote | Lobo como o selvagem, filhote em tamanho de adulto |
| H2-1 posto | Marco do posto, de pé e caído | O estandarte da vila a 60% (`OutpostRenderSystem.MarkerScale`); caído: só o mastro deitado; planejado: o mesmo, transparente |
| H2-1 posto | Carroça carregada e vazia | A carroça de hoje; a caixa fica verde-musgo quando leva carga |
| H2-1 posto | Ícones de "Não trazer" e da carroça na tela | Cadeado e bolsa, que já existiam |

## Para olhar com calma

| De onde | O quê |
| --- | --- |
| BASE-1 névoa | 18 capturas em `Captures/Nevoa`. Defeitos: uma placa escura no canto inferior esquerdo com a câmera baixa; no zoom máximo o olho fica dentro da névoa; nuvens na altura da câmera no zoom máximo. |
| BASE-1 névoa | Decidir: limitar o zoom máximo ao raio da área desenhada? |
| BASE-4 mundo | O vale que liga o pântano ao mar (aprovado em 18/12, ainda não visto). |
