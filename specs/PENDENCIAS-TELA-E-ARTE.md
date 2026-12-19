# Pendências de tela e de arte

O que cada lote implementado deixou esperando o Felipe: telas que pedem mockup com 2 ou 3 versões, e arte que está provisória. Atualizado a cada lote integrado. Começado em 18/12.

## Telas já escolhidas pelo Felipe

Artefato de telas: https://claude.ai/artifact/GAPfxJ5KCts1w4gU1vXnLD. Cópia das pranchas escolhidas (HTML e imagem) em `specs/mockups/`.

| De onde | Tela | Escolha | Estado no jogo |
| --- | --- | --- | --- |
| H2-1 posto | Lista e ficha de postos | **B · Cartões em cima, ficha embaixo** (19/12) | Em implementação |
| H2-1 posto | Fundar posto | **A · Uma janela: grupo e carga lado a lado, lugar à vista** (19/12) | Em implementação |
| H2-5 seca | Previsão do tempo com a Secura | **C · o canto discreto sob o relógio** (previsão em ícones e o número da Secura), comentado "curti mto" no artefato em 19/12. A faixa de aviso no topo, da mesma prancha, espera confirmação. | A implementar |
| H1-1 acampamento | Ficha do acampamento orc | **A · Ficha ao lado do acampamento, ao clicar nele** (19/12) | A implementar |
| BASE-4 mundo | Escolha do estandarte | **A · Terras da vila com contorno; fora, escurecido** (19/12). No jogo o texto passa de "berço" para "terras da vila". | A implementar |
| H3-5 gestão | O que está travando | **B · Aba da Cidade, agrupado por lugar**, com o botão e a contagem no HUD (19/12). As abas Estoque e Transporte da mesma janela ainda pedem mockup. | A implementar com a H3-5 |
| EXTRA-1 rebanho | Ficha do cercado | **A · Janela com cada animal à vista** (19/12) | Em implementação |
| H3-4 e H2-5 | Ficha do aldeão com vida, família e doença | **C · Duas abas: Agora (a B2 já escolhida, com a faixa de doença) e Vida (traços, marcas, árvore da família, amigos, o que viveu)** (19/12) | Em implementação |

## No artefato, esperando a escolha do Felipe

| Página do artefato | Versões | Recomendação |
| --- | --- | --- |

## Telas esperando mockup

| De onde | Tela | O que existe hoje |
| --- | --- | --- |
| H1-5 predadores | Ícone de toca no mapa e legenda | Letra "L" ou "U" na região de uma toca achada |
| H2-5 seca | Linha de Secura na previsão do tempo, com o dia em que a seca começa | Só na dica da previsão e no rótulo "Seca" |
| H2-5 doença | Ficha do doente (tipo, tratamentos que faltam, quem trata) | Chip "Febre" ou "Resfriado", com o resto na dica |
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
| H3-4 vivência | Ficha redesenhada: personalidade, linhagem, títulos e méritos, marcas lado a lado; parceiro, pais, filhos e amigos com rosto, clicáveis | Sobrenome junto do nome; linhas de texto "Títulos" e "Marcas" com o efeito e "Amigos" com os nomes na ficha atual; "(forte)" na linhagem |
| H3-4 família | Árvore da família (vivos e mortos, rosto, ofício, marcas) | Nada (os dados estão em `VillagerLife` e no livro `RecordEntry`) |
| H3-4 família | Agrupar por família na lista de moradores | Só o sobrenome no nome |
| H3-4 vivência | Escolher qual marca sai, ao ganhar a quarta (com pausa) | A quarta não entra e o diário avisa; `Marks.Replace` pronto |
| H3-4 família | Livro da vila (os mortos em ordem, com a causa) | Nada (dados no livro) |

## Arte aprovada pelo Felipe em 19/12, a ligar no jogo

Aprovados: poço, toca de lobos, toca de urso, totem, fogueira (sem chama), depósito, jaula, tenda, marco do posto de pé e caído. **As estacas saíram: o acampamento orc não tem borda** (tirar do jogo o meio anel de estacas que a H1-1 pôs).

Prévia em `Captures/Fronteira/arte-fronteira.png` (gerada por `python Tools/voxart/frontier.py`; nada ligado no jogo ainda).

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
| H1-1 acampamento | Totem, fogueira, depósito, jaula, tendas, estacas | Blocos de tora e pedra (totem: 3 toras; jaula: 4 postes; tenda: 3 toras) |
| BASE-2 viagem | Ícone de "em viagem" | Usa o ícone de mapa que já existia |
| H3-4 vivência | Ícones de cada marca e cada título (pixel art, quadrado) | Só texto na ficha |

## Para olhar com calma

| De onde | O quê |
| --- | --- |
| BASE-1 névoa | 18 capturas em `Captures/Nevoa`. Defeitos: uma placa escura no canto inferior esquerdo com a câmera baixa; no zoom máximo o olho fica dentro da névoa; nuvens na altura da câmera no zoom máximo. |
| BASE-1 névoa | Decidir: limitar o zoom máximo ao raio da área desenhada? |
| BASE-4 mundo | O vale que liga o pântano ao mar (aprovado em 18/12, ainda não visto). |
