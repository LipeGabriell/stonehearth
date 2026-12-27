# BASE-4 · Geração de mundo: tamanhos e planta

Vem antes de qualquer especificação do Horizonte 4. A parte de tamanhos (Parte A) pode entrar já junto de BASE-1, porque postos, vizinhos e acampamento também precisam do espaço.

Decidido pelo Felipe em 18/12: **todo mundo gerado tem todas as regiões**, em qualquer tamanho, e os tamanhos são os desta especificação.

## Para que serve

O mundo de hoje tem 384, 512 ou 704 blocos de lado. O que os horizontes especificam não cabe nisso: só o território do dragão (H4-6) tem 560 de largura. E os biomas de hoje saem de ruído: podem ou não aparecer. Esta especificação dá ao mundo tamanho para tudo, e uma **planta**, feita da semente antes do relevo, que garante onde fica cada coisa.

## Estado hoje

- `WorldSizes` (`WorldSize.cs`): 24, 32 e 44 colunas de 16 blocos; 1, 2 e 3 vilas vizinhas.
- `WorldMap.Create` (`WorldMap.cs`): um mapa geral em células de 8 blocos, feito uma vez por mundo: relevo erodido em 20 passadas, rios, lagos, cavernas (`Karst`), e um dos quatro lados como costa.
- Bioma (`TerrainGenerator`, perto da linha 1316): ruído de temperatura e de umidade, de escala 0,0011; Frio abaixo de 0,24 de temperatura, Deserto com pouca umidade e calor, Temperado no resto. Nada garante que um bioma exista.
- O jogador escolhe onde fincar o estandarte, com as notas de região (`Regions.Rate`, `GameUI.Banner.cs`).
- Vilas vizinhas: em volta do estandarte, a 36% a 45% do lado do mundo (`Towns.TownSite`).
- O terreno já é gerado e carregado por coluna, só onde há âncora (BASE-1). O tamanho do mundo não pesa enquanto se joga; pesa no mapa geral, feito ao criar.
- Um dia de jogo dura 1 440 s. Aldeão anda 3 blocos por segundo: 1 000 blocos levam 5 horas e meia de jogo.

## Parte A · Tamanhos

| Tamanho | Colunas | Lado em blocos | Células do mapa geral | Vilas vizinhas |
| --- | --- | --- | --- | --- |
| Pequeno | 96 | 1 536 | 192 × 192 | 3 |
| Médio | 144 | 2 304 | 288 × 288 | 5 |
| Grande | 192 | 3 072 | 384 × 384 | 7 |

- Decidido pelo Felipe em 18/12: 3, 5 e 7 vilas. Hoje são 1, 2 e 3.
- A altura do mundo não muda.
- Bordas: como hoje. Um lado é costa; nos outros três o terreno acaba e não se passa. A névoa de BASE-1 cobre o que há além.
- `WorldSizes.Of` deixa de tratar largura desconhecida como Médio: só existem os três tamanhos e o tamanho de teste (abaixo).
- **Tamanho de teste:** os testes continuam podendo criar mundos pequenos (24 colunas ou menos) **sem planta**: nesse caso o gerador se comporta como hoje. É o que mantém a bateria atual rápida e passando.

**Custo ao criar o mundo.** O mapa geral do Grande tem 4,6 vezes mais células que o de hoje. Limite: criar o mundo em até 6 s no Pequeno e 20 s no Grande, na máquina do Felipe, com barra de progresso por etapa. Se a erosão passar disso, rodá-la em Burst e em paralelo por faixas; não reduzir as passadas sem perguntar.

## Parte B · A planta do mundo

Passo novo, `WorldPlan`, calculado da semente antes do relevo. Guarda um punhado de **lugares**: centro, raio e tipo. Tudo o que vem depois lê a planta.

### Os lugares

| Lugar | Quantos | Raio (P / M / G) | Distância do centro do berço (P / M / G) |
| --- | --- | --- | --- |
| **Berço** | 1 | 260 / 320 / 380 | — |
| Vila vizinha, anel de perto | 2 / 3 / 4 | 60 | 420–600 / 520–780 / 620–950 |
| Vila vizinha, anel de longe | 1 / 2 / 3 | 60 | 650–900 / 900–1 300 / 1 100–1 700 |
| **Pântano** (H4-4) | 1 | 110 / 140 / 170 | 480–640 / 650–900 / 800–1 100 |
| **Maciço gelado** (H4-3) | 1 | 120 / 160 / 190 | 480–640 / 650–900 / 800–1 100 |
| **Floresta ancestral** (H4-5) | 1 | 130 / 170 / 210 | 600–800 / 900–1 250 / 1 200–1 650 |
| **Vulcão** (H4-6) | 1 | base 110 / 130 / 150; território do dragão 220 / 280 / 340 | 650–850 / 1 000–1 350 / 1 300–1 750 |

- **O berço** é a zona habitável onde o jogador escolhe o lugar do estandarte. Fica no terço central do mundo (o centro dele a até 10% do lado a partir do meio do mapa).
- **Separação:** os quatro lugares especiais ficam, centro a centro, a pelo menos 450 / 620 / 800 blocos uns dos outros, e o território do dragão não encosta no berço.
- **Como se espalham:** o círculo em volta do berço é dividido em quatro setores, girados por um ângulo tirado da semente; cada lugar especial ganha um setor, em ordem sorteada. As vilas vizinhas ficam nos intervalos entre eles e em volta, em dois anéis: a maior parte perto do berço, o resto longe. Assim nunca ficam todos do mesmo lado.
- **Entre vilas:** pelo menos 350 blocos de uma à outra, e nenhuma dentro de um lugar especial nem do território do dragão. Uma vila pode ficar na beira de um lugar especial (a até 150 blocos da borda dele), e então é a vila daquele clima (abaixo).
- **Em terra:** lugar que cairia no mar ou fora do mapa é puxado para dentro ao longo do raio; se não couber, o setor é trocado com outro.
- **Acampamento orc:** não é da planta. Continua sendo posto em relação ao estandarte, pela regra de H1-1, e nunca dentro de um lugar especial nem do território do dragão.

### As vilas

Hoje há três vilas escritas à mão (`Towns.cs`: Pedravale, Ribeirão do Sol, Bosque Alto). Com até 7 por mundo, a vila passa a ser montada pelo lugar onde caiu:

| Onde a vila está | Tipo | Produz | Quer |
| --- | --- | --- | --- |
| Serra ou encosta rochosa | Mineiros | Pedra, picareta | Pão, tora |
| Beira de rio em planície | Lavradores | Grão, farinha | Tora, mesa |
| Mata fechada | Lenhadores | Tora, cadeira | Pedra, pão |
| Costa | Pescadores | Peixe, sal ou corda (o que existir no jogo) | Grão, ferramenta |
| Colina com pasto | Pastores | Lã, pano | Grão, ferramenta |
| Beira do maciço gelado | Do frio | Pele grossa, gelo | Comida, tora |
| Beira do pântano | Do brejo | Turfa, resina | Pão, pano |
| Beira da floresta ancestral | Da mata antiga | Flor-da-lua, mel | Ferramenta, pano |

- O tipo sai do terreno em volta do lugar da vila; dois tipos iguais no mesmo mundo só quando não houver outro possível.
- Os três primeiros são os de hoje, com os mesmos itens. Os tipos de clima (frio, brejo, mata antiga) são a forma de o jogador obter por comércio um pouco do que as regiões especiais dão, antes de ir lá.
- **Nomes:** uma lista de pelo menos 24 nomes de vila, com os três de hoje; o nome é sorteado da semente, sem repetir no mundo. A descrição curta vem do tipo.
- **Ordem de contato:** as vilas do anel de perto são as que o cartógrafo acha primeiro; as de longe pedem expedição mais longa.
- **Tamanho:** as de perto começam com população de 30 a 70 (como hoje); as de longe, de 50 a 110, com mais casas (até 8).

### Puxar o relevo e o clima

A planta não carimba nada. Ela soma um **empurrão** aos campos que o gerador já usa, forte no centro de cada lugar e caindo a zero em 1,5 vez o raio, com borda suave (interpolação cúbica):

| Lugar | Temperatura | Umidade | Relevo |
| --- | --- | --- | --- |
| Berço | Puxada para 0,5 | Puxada para 0,55 | Inclinação limitada: sem paredão; morros baixos |
| Pântano | — | +0,5 | Achatado entre 1 e 4 blocos acima do mar |
| Maciço gelado | −0,5 | — | Cordilheira forçada, com picos acima da altura 95 |
| Floresta ancestral | Puxada para 0,5 | +0,3 | Ondulado, sem paredão |
| Vulcão | +0,2 | −0,3 | O cone é somado **depois** da erosão, para os rios não o cortarem |

Os empurrões de relevo entram **antes** da erosão (menos o cone), para que rios e vales se formem em volta deles.

Dentro do berço não nasce bioma Frio nem Deserto. O Deserto é um lugar próprio da planta desde 22/12 (adendo no fim).

### Conferir e refazer

Depois da erosão, a planta é conferida:

1. Todo lugar está em terra, com pelo menos 70% do raio acima do mar.
2. O berço tem um rio a até 200 blocos do centro.
3. Do centro do berço há caminho por terra até a borda de cada lugar especial e de cada vila vizinha, sem atravessar mar. Rio no caminho é aceito: há vau, ponte ou passadiço para isso.
4. O maciço tem altura acima de 81; o pântano, 60% da área abaixo de 4 acima do mar.

Se algo falha, a planta é refeita com uma subsemente (semente, tentativa), até 8 vezes. O resultado é sempre o mesmo para a mesma semente. Falhando as 8, a melhor é consertada até valer a tabela de garantias (adendo de 22/12, no fim).

### Quem lê a planta

| Quem | O que muda |
| --- | --- |
| `TerrainGenerator` (bioma, flora, cobertura) | Lê os campos já empurrados; os biomas novos (H4-3 a H4-6) são escolhidos pelo tipo do lugar da planta, não só por limiar de ruído. |
| `WorldMap` (relevo, rios) | Recebe os empurrões antes da erosão; soma o cone depois. |
| `Karst` | Salões profundos (H4-1) no mundo todo onde há rocha. **Ruínas: número fixo por mundo, 6 / 8 / 10,** cada uma num salão profundo diferente, espalhadas (a mais de 250 blocos uma da outra), para que as 6 tábuas de conhecimento sempre existam. Sai a regra "1 em cada 4 salões". Pelo menos 14 / 20 / 28 salões profundos. |
| `Towns.TownSite` e a tabela de vilas de `Towns.cs` | Usam os lugares e os tipos da planta, não mais o ângulo em volta do estandarte nem as três vilas fixas. |
| Escolha do estandarte (`GameUI.Banner`) | Só dentro do berço. A tela mostra o berço e a costa; não mostra os lugares especiais. |
| `Regions` | Cada região de 64 blocos sabe a que lugar da planta pertence, se pertence. A nota de fauna e minério continua. |
| H4-3 a H4-6 | "Posição e tamanho" vêm desta tabela. |

### Perigo por distância

Sai da própria planta: perto do berço, floresta comum, rio e colina; no anel do meio, pântano e maciço; longe, floresta ancestral e vulcão. Nada é trancado: o jogador pode ir cedo, por conta e risco.

## Parte C · O que o tamanho muda nas outras especificações

| Onde | Muda |
| --- | --- |
| **H2-6, expedição** | Não existe mais "além da borda". O grupo viaja de verdade (BASE-2) na direção escolhida, até 5 regiões (320 blocos) além da última região conhecida naquele rumo, e volta. A duração é a da viagem mais meio dia explorando no destino. Toda região por onde o cartógrafo passa fica conhecida. Provisões: 1 por pessoa por dia de viagem prevista. As rolagens de perigo, os papéis e as pilhas trazidas não mudam. Sai `Away` também daqui. |
| **H2-1, posto** | "Região mapeada" passa a ser condição forte: os lugares especiais ficam a muitas regiões do berço. O limite de 150 blocos do estandarte não muda. |
| **H3-2, vizinhos (mais vilas)** | Com 3 a 7 vilas, o que era por vila passa a ter teto no mundo, para não afogar o jogador: no máximo 1 mascate por dia na capital (os outros esperam a vez); no máximo 1 enviado esperando resposta por vez; no máximo 2 queixas de terra abertas; a rixa continua sendo uma dupla por vez. Ataque de orcs a vizinho: só às vilas a até 400 blocos do acampamento. Guerra: no máximo 2 vilas inimigas mandando bando de guerra ao mesmo tempo; as outras inimigas só fecham comércio e passagem. Aliança: sem limite, salvo na Desafiador (uma). |
| **H3-2, vizinhos** | Socorro a vizinho e ajuda de aliado passam a levar de 2 a 5 horas de jogo de viagem. O aviso de ataque a um vizinho sobe para "N horas" calculado pela distância: o enviado sai quando o bando sai do acampamento. |
| **H1-3, resgate** | O prazo do cativo (1,5 dia) fica; o acampamento continua perto do estandarte (H1-1), então a distância não muda. |
| **H3-5, mapa** | A grade de regiões do Grande tem 48 × 48: a visão afastada passa a mostrar só o que é conhecido, com rolagem, e abre centrada no berço. |
| **H4-3, H4-4, H4-5, H4-6** | Saem as frases "o Pequeno pode não ter" e os casos de borda de mundo sem a região. |
| **Fauna por região** (`Fauna.cs`) | Só guarda contagem de região que já foi carregada alguma vez. |
| `Journeys.Known` | A busca em lista vira conjunto: o Grande tem 2 304 regiões. |

## Save

A planta não é salva: sai da semente e do tamanho, como o resto do mundo. A versão do gerador sobe. Saves antigos não importam.

## Tela

- **Novo jogo:** os três tamanhos com o lado em blocos e o número de vilas. Sem descrição além disso.
- **Escolha do estandarte:** o berço destacado; fora dele o cursor recusa, com o motivo.
- **Criação do mundo:** barra de progresso por etapa (planta, relevo, rios, cavernas).
- **Painel de desenvolvedor:** desenhar a planta sobre o mapa (lugares, raios, setores), para conferir sementes.

## Bordas

- Costa do lado do setor de um lugar: o lugar é puxado para dentro ou troca de setor; nunca some.
- Jogador finca o estandarte na beira do berço: as distâncias aos lugares mudam em até um raio de berço; as tabelas já contam com isso.
- Dois lugares cujos empurrões se sobrepõem (não deveria, pela separação): vale o do centro mais próximo.
- Mundo de teste sem planta: nenhum bioma novo é garantido; os testes de H4 criam mundo com planta.
- Mesma semente em tamanhos diferentes: mundos diferentes. Mesma semente e mesmo tamanho: sempre o mesmo mundo.

## Aceite

1. Em 30 sementes de cada tamanho: existem berço, pântano, maciço, floresta ancestral, vulcão e 3, 5 ou 7 vilas a 350 blocos ou mais uma da outra, com 2, 3 ou 4 no anel de perto; todos em terra; as separações da tabela valem; o território do dragão não encosta no berço.
2. Nas mesmas sementes: há rio a até 200 blocos do centro do berço, e caminho por terra do berço a cada lugar.
3. Nenhuma coluna do berço é de bioma Frio nem Deserto.
4. O maciço tem pico acima de 95; o pântano tem 60% da área abaixo de 4 acima do mar; o vulcão tem cone que nenhum rio corta.
5. Há 6 / 8 / 10 ruínas, cada uma num salão profundo com caminho a pé.
6. A mesma semente e o mesmo tamanho dão a mesma planta e o mesmo terreno em duas execuções.
7. Criar o mundo leva até 6 s no Pequeno e 20 s no Grande; anotar os tempos por etapa no relato.
8. Com o mundo Grande, o teste de carga de BASE-1 fica no mesmo orçamento do mundo de hoje: o tamanho não pesa no quadro.
9. Toda a bateria atual passa sem mudança com mundos de teste sem planta.
10. O estandarte não pode ser fincado fora do berço.
11. Expedição: o grupo viaja até a região de destino e volta, sem `Away`; as regiões por onde o cartógrafo passou ficam conhecidas.

Roteiro manual (15 min): criar um mundo de cada tamanho com a mesma semente; no painel de desenvolvedor, ver a planta; levar a câmera a cada lugar especial e conferir que o terreno em volta parece natural, sem degrau na borda do empurrão.

## Fora

Mundo sem fim, continentes separados por mar e navegação, mundo redondo, o jogador escolher onde ficam as regiões, mais de um lugar de cada tipo por mundo, Deserto com conteúdo próprio (o bioma é garantido, o conteúdo não existe), borda do mundo como muralha de montanhas ou mar em toda a volta, mudar o tamanho de um mundo já criado.

## Adendo: garantias, 22/12

Decidido pelo Felipe em 22/12: "a ideia é que jogar em qualquer mundo dê a possibilidade de fazer o druida, enfrentar o pântano, fazer o mago de fogo, etc.". A garantia é de **progressão**: em qualquer semente, nos três tamanhos e nos dois relevos de jogo (Platôs amplos e Natural), todo objetivo tem no mundo, alcançável por terra desde o berço, tudo o que ele pede.

| Objetivo | O que todo mundo tem, no mínimo (Pequeno / Médio / Grande quando muda) |
| --- | --- |
| **Base** | berço temperado e seco (% do disco): 40; rio perto do berço (peixe, barro): 1; costa alcançável (células de praia): 20; deserto (área): 12 000 / 20 000 / 30 000; deserto: lugar para um posto: 1; bioma Frio (área): 20 000 / 30 000 / 40 000; bioma Frio: lugar para um posto: 1; carvão no berço (blocos): 200; cobre no berço (blocos): 200; estanho no berço (blocos): 100; ferro no berço (blocos): 200; ouro no berço (blocos): 40; prata no berço (blocos): 40; argila no berço (colunas): 60; árvores no berço: 200; árvores de fruta no berço: 5; arbustos (frutinhas e ervas) no berço: 20; cavernas comuns com entrada aberta: 3 / 5 / 8; vilas vizinhas em terra alcançável: 3 / 5 / 7; nenhum lugar em cima de outro: 1 |
| **Pântano** | lama e turfa (área): 6 000 / 10 000 / 15 000; coração: 1; raízes alcançáveis: 3; beiras da palafita da bruxa: 2; salgueiros (resina): 15; poças (área): 1 000; flores-do-brejo: 20; fungos tóxicos: 10; ervas-de-bruxa: 10 |
| **Druida** | árvores ancestrais: 25; árvore-mãe em chão firme: 1; pedras de pé no seco: 7; o lugar do espírito: 1; flores-da-lua: 20 |
| **Mago de Fogo e dragão** | vulcão alcançável: 1; túnel do ninho aberto na encosta: 1; lugares para o altar junto à lava: 1; cristais ígneos: 8; obsidiana (blocos): 12; ferro negro (blocos): 8; enxofre à mostra (blocos): 12 |
| **Montanhas** | neve eterna (área): 1 500; gelo (blocos da toca): 12; cristal glacial (blocos): 4; flores-da-neve: 10; toca (urso-gigante e lobos: pele grossa): 1; mesa do troll: 1; prata rasa (blocos): 20; chão de cabra-montês e lebre (área): 6 000 |
| **Cavernas e alquimia** | ruínas (uma tábua cada; são 6 tábuas): 6 / 8 / 10; ruínas com descida a pé desde a superfície: 6; cristal (blocos): 60; cogumelos luminosos: 20; ninhos de rastejante (glândula): 2; lagos profundos (peixe cego): 2 |
| **Eventos mundiais** | chão para as crateras (% do mundo): 25; chão para o acampamento do clã (% do anel): 8; borda de terra para o clã entrar (%): 20; chão para a semente da corrupção (% do anel): 15 |

Todo insumo de receita que nenhuma receita faz tem uma linha nesta tabela; o teste `EveryIngredientThatOnlyTheWorldGives_HasAGuarantee` varre `Recipes.All` e cai se uma receita nova pedir algo sem garantia.

### O que mudou na geração (versão 27)

- **Deserto**: o quinto lugar da planta, posto por último, no lugar que cabe e já é mais perto de deserto. Escolhido no lugar da faixa em volta do vulcão porque aquela faixa é estreita, tem cinza e fica no território do dragão, onde um posto o enfurece.
- **Frio**: o empurrão do maciço passa do disco dele e pega a encosta baixa.
- **A planta** é sorteada de novo até 40 vezes por tentativa enquanto algum lugar não couber (é barato: só contas, sem relevo).
- **A conferência** passa a ser do mundo pronto, pela tabela inteira. Acabou o "fica a que falhou menos": esgotadas as 8 tentativas, a melhor é consertada sem sorteio (relevo, ligação por terra, riacho, pico) e conferida de novo.
- Os detalhes e números estão em `MECANICAS.md`, seção Geração.

### Antes (versão 26): em quantos mundos cada coisa faltava

40 sementes (1 a 40) por combinação, 240 mundos, contados no Unity com a mesma tabela. Em **167 de 240** havia objetivo impossível. Deserto, frio e lugar inválido da planta: **0 de 240**; o deserto e o frio saíam sempre, mas por sorte do ruído, sem nada que os garantisse. "Ruínas" quer dizer menos de seis (uma por tábua) com descida a pé: as outras, só cavando até elas.

| Objetivo impossível por falta de | Pequeno, Platôs | Pequeno, Natural | Médio, Platôs | Médio, Natural | Grande, Platôs | Grande, Natural |
| --- | --- | --- | --- | --- | --- | --- |
| Base: vila de pastores (a única fonte de gado) | 33 | 28 | 23 | 19 | 17 | 14 |
| Cavernas: 6 ruínas com descida a pé | 20 | 20 | 2 | 4 | 1 | 1 |
| Pântano: nenhum fungo tóxico nem erva-de-bruxa | 6 | 6 | 4 | 4 | 0 | 0 |
| Mago de Fogo e dragão: túnel do ninho enterrado | 2 | 5 | 5 | 6 | 7 | 9 |
| Druida: o espírito sem lugar | 1 | 1 | 1 | 1 | 1 | 2 |
| Montanhas: nenhuma flor-da-neve | 0 | 0 | 0 | 0 | 1 | 1 |
| **Mundos com algum objetivo impossível, de 40** | **36** | **36** | **28** | **25** | **21** | **21** |
| Os mesmos, sem contar a vila de pastores | 22 | 26 | 11 | 14 | 9 | 12 |
| Defeito menor: pedra de pé dentro da água | 10 | 11 | 7 | 11 | 11 | 12 |

Defeito menor também: cabra-montês quase nenhuma no maciço (0 ou 1) nas 5 sementes olhadas de cada combinação; a pele grossa ainda vinha do urso e dos lobos.

### Depois (versão 27)

Nas mesmas 240 sementes, **0** incompletos, com o mesmo número de plantas refeitas de antes (10 a 12 no Pequeno e no Médio, 5 no Grande). Com as 8 tentativas falhando de propósito, o conserto entregou o mundo inteiro nas 24 combinações do teste (sementes 7 e 42, com e sem os empurrões da planta).

Tempo do mapa (média de 40 sementes, em ms, com a máquina dividida com outras rodadas, por isso a variação para os dois lados):

| | Pequeno, Platôs | Pequeno, Natural | Médio, Platôs | Médio, Natural | Grande, Platôs | Grande, Natural |
| --- | --- | --- | --- | --- | --- | --- |
| Versão 26 | 1001 | 938 | 2804 | 2108 | 3899 | 3668 |
| Versão 27 | 887 | 1186 | 2506 | 2457 | 4185 | 4790 |
| Dos quais uma conta das garantias | 106 | 147 | 205 | 204 | 342 | 428 |

O conserto, quando é preciso, custa as 8 tentativas e mais uma: 6 a 9 s no Pequeno, 12 a 26 s no Médio e 23 a 39 s no Grande.

## Adendo: geração nova, 26/12

Pedido do Felipe: os biomas têm de fazer sentido entre si ("não tem como ter vulcão do lado do gelo, nem gelo do lado do deserto") e o mundo todo tem de fazer sentido geograficamente. Sem limite curto de tempo: alvo de cerca de 1 minuto no Grande, 2 no máximo. Pesquisa em `GERACAO-pesquisa.md`. Código em `Assets/Game/Voxels/Geo/`; o jogo o abre com o relevo `TerrainStyles.Geo`, que ainda não aparece na tela de novo mundo.

Cada lugar é uma causa posta antes da erosão, nunca um carimbo depois. A ordem:

1. **Tipo de mundo** (`GeoType`): costa, península, ilha, golfo, vale entre serras, planalto com lagos, arquipélago e divisor. Cada oito sementes seguidas trazem os oito, embaralhados. O berço é igual em função e nunca em desenho: miolo livre para construir, morros, bosques com clareiras, lagoas, afluentes, um marco de rocha e uma cinta de colinas com 2 a 4 passagens planejadas.
2. **Plano** (`GeoPlan`): o lado do mar (às vezes dois), o eixo frio-quente atravessado na costa com o berço no meio, o vento que vem do mar, e as cadeias: a fria (o maciço é o ponto mais alto dela), a serra de dentro, a serra quente atravessada no vento (o deserto fica atrás) e, em metade dos mundos, uma serra solta.
3. **Erosão** (`GeoErosion`): em células de 16, 8 e 4 blocos, cada passo enche as bacias, acha o caminho da água, soma a vazão pesada pela chuva, corta enquanto a terra sobe, deposita na baixada e deixa a encosta escorrer. O cone do vulcão, de rocha dura, entra perto do fim.
4. **Chuva**: uma varredura no sentido do vento, refeita três vezes enquanto o relevo muda.
5. **Água** (`GeoWater`): bacias de lago no caminho dos rios, vales alargados pela vazão, rios que sempre nascem em serra ou lago e sempre acabam no mar, com o nível só descendo.
6. **Clima e biomas** (`GeoClimate`): temperatura do plano menos a altitude; umidade da chuva, da beira d'água e da costa.
7. **Lugares**: pântano, floresta ancestral e maciço crescem a partir do melhor ponto perto do que o plano marcou, pelo chão que combina com cada um, até a área de antes, respeitando as distâncias de `WorldSense.Rules`. Nenhum entra no berço.
8. **Blocos** (`GeoBlocks`): altura do chão, alto da água e cobertura de cada coluna, gravados uma vez (6 bytes por coluna). Primeiro os rios, com nível inteiro que só desce: um bloco é corredeira, mais é cachoeira, e há vaus rasos com cascalho. Depois a terra em patamares (`GeoTerraces`), baixos na planície e altos na serra. Por fim dunas atravessadas no vento, praia onde a costa é mansa, mistura dos biomas na borda e a vedação da água. O meio dos rios largos tem 2 blocos de fundo, não mais: a navegação não conhece água funda.

9. **Platôs e grandes quedas** (`GeoTables`): entram antes do traçado final da água, como rocha dura que ela não gastou. O das quedas pega um trecho de rio que descia depressa e o faz descer de uma vez, na frente do platô, com poço embaixo e a frente sem árvores. Os outros ficam no berço (fora do miolo), na planície e no deserto, com topo largo, contorno em lobos e duas rampas a pé. Os patamares da planície têm paredes de 5 a 9 blocos com trechos de escada, em vez de degraus soltos.
10. **Sorteio** (`GeoDraft`): se falta alguma garantia, sorteia outro mundo do mesmo tipo, até 6 vezes. A semente dá sempre o mesmo mundo.
11. **Planta** (`GeoLayout`): tirada do mundo pronto. Cada lugar ganha o contorno que o terreno deu a ele (`PlaceShape` com a borda em 32 direções), o deserto é o miolo mais largo do bioma e as vilas ficam em chão plano, perto de água doce e, quando dá, na beira de um lugar especial.
12. **Estradas e trilhas** (`GeoRoads`): do berço a cada vila, o caminho mais barato, com rampa de um em um bloco e vau raso. Onde a pé não se chega a um destino (a toca, a mesa do troll, o ninho do dragão, o coração e a palafita do pântano, o espírito da floresta), uma trilha é cortada na encosta. O miolo do berço fica sem estrada.
13. **O que há em cada lugar**: os mesmos construtores de antes (cavernas, camada profunda, maciço, vulcão, floresta ancestral, pântano), agora sobre o terreno gravado. O vulcão usa a encosta que a erosão deixou; só a cratera, a borda e a vala da lava são dele.
14. **Conferência**: a tabela inteira de `WorldGuarantees` e todo destino ao alcance a pé (`GeoBridge.Unreached`). Se só faltam cavernas, elas são sorteadas de novo no mesmo relevo; se falta outra coisa, outro mundo.

O que todo mundo tem: uma queda de 10 blocos ou mais, com 5 de largura, a até 1,8 raio do berço e com caminho; um platô no berço e um de dois andares perto dele; subida a pé em todos os platôs; 90% da terra ao alcance a pé.

Medidas: `GeoSense` (vizinhanças, rios, berço, semelhança entre mundos, vazamentos) e `GeoWorldTests`. Capturas no jogo: `GeoCapture`.

Garantia de 27/12: nas Terras da vila, de todo ponto seco se sai a pé, e o acampamento orc do começo (153 a 246 blocos do estandarte) sempre tem lugar com caminho até a vila. Cada destino da planta é conferido na altura certa: um paredão ao lado dele não conta como chegar.

Fases: F1 e F2 aprovadas; F3 lugares, estradas, cavernas e garantias; F4 rascunhos com nota, barra de etapas e troca do padrão. A geração antiga continua sendo a padrão até a F4.
