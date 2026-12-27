# H4-6 · Vulcão, dragão e o Mago de Fogo

Depende de BASE-4 (planta do mundo), BASE-1 e BASE-2, das máquinas de cerco (balista e catapulta, com o Engenheiro de H2-6), de H4-2 (o catalisador é feito na bancada) e de H4-1 (picareta de ferro para minerar o que é raro). A regra de calor conversa com o frio de H4-3. A madeira ancestral de H4-5 é a única que não queima.

É o topo do jogo. Três partes que podem ser feitas em ordem: **lava**, **vulcão e dragão**, **Mago de Fogo**.

## Decisão

Viver à sombra do dragão, pagar a ele, ou enfrentá-lo. O vulcão tem o melhor metal, a obsidiana e a única fonte de fogo que nunca acaba. O dragão é dono de tudo em volta: tira gado, queima o que é de madeira quando irritado, e em troca nenhum orc nem lobo se instala no território dele.

## Laço

O cartógrafo acha o vulcão, e todos veem o dragão no céu → um grupo sobe com traje contra o calor, colhe obsidiana e enxofre pelas encostas → o jogador decide o que fazer com o dragão: oferendas e distância, ou balistas, pedra e um ataque ao ninho → vencido ou posto para fugir, o ninho dá o tesouro e os núcleos → com núcleo e cristal ígneo faz-se o altar, e um aldeão vira Mago de Fogo.

## Estado hoje

Não existe vulcão, lava, fogo que queime, nem criatura que voe. A água é uma simulação por células (`Water.cs`, `WaterSimulationSystem.cs`): cada bloco guarda de 0 a 64 unidades; a água cai, depois se espalha para o lado onde a diferença é de 2 unidades ou mais; só as células ativas são processadas (até 16 384 por passo, 8 passos por segundo); nascentes repõem aos poucos. Nada no jogo pega fogo.

## Parte A · Lava

Decidido pelo Felipe em 18/12: a lava escorre, pela lógica da água com outros parâmetros, e queima madeira.

### Como escorre

Um segundo fluido, com buffer próprio por subchunk (`LavaCell`, um byte, de 0 a 64), estado próprio (`LavaState`: células ativas e bocas) e o **mesmo passo** da água, parametrizado. Não duplicar o código do passo: uma rotina, dois conjuntos de parâmetros.

| Parâmetro | Água | Lava |
| --- | --- | --- |
| Passos por segundo | 8 | 1 |
| Diferença mínima para andar de lado | 2 unidades | 12 unidades |
| Células ativas por passo | 16 384 | 2 048 |
| Fonte | Nascente | **Boca** (abaixo) |
| Some no mar | Sim | Vira basalto ao tocar o mar |

Com isso a lava anda devagar e deixa uma camada grossa por onde passa, em vez de se espalhar fina.

**Esfriar.** Célula de lava com 12 unidades ou menos que não recebe lava nova por 1 dia de jogo vira bloco de **basalto**. Célula cheia que não se mexe por 3 dias cria uma **crosta** de basalto por cima (dá para andar sobre ela; por baixo continua lava). É o que impede um rio de lava de crescer para sempre.

**Bocas.** Fontes de lava: uma no fundo da cratera, sempre ativa e fraca; outras nas encostas, que só se abrem em erupção (H4-7). Uma boca só repõe enquanto a célula dela não está cheia.

### O que a lava faz

| Encontra | Acontece |
| --- | --- |
| **Madeira** | Queima. Vale para blocos de tábua, madeira escura, tora, palha, andaime, escada, folha e tronco de árvore, e para toda peça feita de madeira (móvel, porta, portão, cerca, máquina de cerco, carroça, passadiço). O bloco ou a peça a até 1 bloco de uma célula de lava pega fogo, arde por 10 s e some. Peça queimada não vira destroço: some. |
| Madeira ancestral (H4-5) | Nada. |
| Pedra, tijolo, terra, areia, basalto, minério | Nada. A lava se apoia e contorna. |
| **Água** | A célula de lava vira **obsidiana** e a de água some (com vapor em cubinhos). |
| Lavoura, grama, flor, arbusto | Somem; o chão vira terra. |
| Gelo e neve | Viram água. |
| Aldeão, animal, orc | Não entram: célula com lava é chão proibido para o caminho. Quem estiver numa célula quando a lava chega perde 30% de vida por segundo e tenta sair. |
| Item no chão | Some, salvo pedra, minério, metal e obsidiana. |

**Fogo não se espalha.** Só queima o que a lava toca (ou o que um poder do Mago ou um pote incendiário acerta). Uma casa de madeira ao lado de outra que queimou não pega fogo por isso.

### Calor

A até 3 blocos de lava, e em todo o interior do vulcão (cratera e túneis), o lugar é **quente**:

- o frio dali é 0 (H4-3), e o Calor de quem está ali sobe 40 por hora;
- sem **traje de salamandra**, o aldeão trabalha 20% mais devagar e perde 1% de vida a cada 10 s;
- com o traje, nada.

**Traje de salamandra** (novo): Curtidor, 3 couros de salamandra. Ocupa o lugar do colete ou do casaco.

### Usar a lava

A lava é desviada como a água: cavando canal. Não pode ser carregada.

- **Fornalha, forja e forno a até 2 blocos de lava** trabalham sem combustível. É calor, não magia.
- **Fosso de lava:** orcs e criaturas não atravessam. O jogador precisa de ponte de pedra para si.
- **Obsidiana à vontade:** levar água até a lava.
- Lava a até 6 blocos de uma casa conta como fogo aceso para o frio.

## Parte B · O vulcão

### Geração

- **Um vulcão** por mundo, em todos os tamanhos; posição, base e separação dos outros lugares vêm da planta do mundo (BASE-4).
- **Cone:** raio na base conforme o tamanho do mundo (110, 130 ou 150), de 70 a 100 de altura sobre o terreno em volta, de **basalto** (bloco novo) com faixas de **cinza** (bloco novo, solto como areia). Em volta, um anel de 60 blocos de terra de cinza, quase sem árvores.
- **Cratera:** no topo, de 20 a 30 de raio, com um lago de lava e a boca permanente. Um lado da borda é mais baixo: dali desce um **rio de lava** que esfria e para a uns 80 blocos.
- **Túneis de lava:** de 3 a 5 túneis largos (raio 4) que ligam a encosta ao interior. Um deles leva ao **ninho**.
- **Ninho:** um salão de 30 de raio e 20 de altura sob a cratera, com chão de basalto, poças de lava e o **tesouro** num monte no centro.
- **Fumarolas:** de 10 a 20 pela encosta. Cada uma solta um jato de 3 s a cada 20 a 40 s; quem está em cima perde 10% de vida. O jato é visível um instante antes.

### Recursos

| Recurso | Onde | Como | Para quê |
| --- | --- | --- | --- |
| **Obsidiana** | Veios na encosta; e onde lava encontra água | Picareta de ferro | Bloco de construção; ponta de flecha; o altar |
| **Enxofre** | Crostas amarelas junto às fumarolas; renasce em 6 dias | Colhido | Pote incendiário |
| **Cinza** | O anel em volta do cone | Pá | Adubo: 1 cinza por canteiro de 9 blocos, a próxima colheita cresce 25% mais rápido |
| **Ferro negro** | Veios dentro dos túneis | Picareta de ferro | Aço negro |
| **Cristal ígneo** | No ninho e nos túneis mais fundos, 8 a 14 por vulcão; não renasce | Picareta de ferro | O altar; o catalisador |
| **Núcleo ígneo** | Elemental de fogo (1 em 3); tesouro do dragão | — | O catalisador |
| **Couro de salamandra** | Salamandra | Caça | Traje de salamandra |
| **Escama de dragão** | O dragão, vencido | — | Armadura de escamas |

**O que cada um abre:**

- **Flecha de obsidiana** (Carpinteiro, 1 obsidiana e 1 tora → 20): o Arqueiro que as tem no estoque ataca com +1. Gasta 1 por ataque de vila em que lutou.
- **Aço negro** (Ferreiro, fornalha, 2 minérios de ferro negro e 1 carvão → 1 barra): ferramenta de aço negro trabalha a 1,5 (a de ferro, 1,3); espada de aço negro dá ao Guarda ataque 5,5.
- **Pote incendiário** (Engenheiro, bancada, 1 enxofre, 1 resina ou cera, 1 vaso → 2): munição de catapulta. Onde cai, queima a madeira num raio de 2 (pela regra da lava: só o que é de madeira) e fere quem está ali com 20% por segundo, por 3 s. Não é alquimia nem magia: é engenharia de cerco. Serve contra paliçada, portão e torre de madeira dos orcs.
- **Armadura de escamas de dragão** (Ferreiro, 4 escamas e 2 barras de aço negro): defesa +3; quem a usa não sofre o calor nem o sopro do dragão pela metade.

## Parte C · Criaturas

Regras comuns: só existem em área carregada, com números guardados por vulcão; lutam pelas regras de combate da vila. O dragão é a exceção à regra de vista (abaixo).

| Criatura | Vida, ataque, defesa | Comportamento | Deixa |
| --- | --- | --- | --- |
| **Abutre-de-cinza** | — | Figurante: voa em círculos sobre a encosta. Pousa onde há bicho morto. | — |
| **Escaravelho de obsidiana** | 30, 1,5, 3 | Presa lenta e couraçada na encosta. Não foge; encolhe-se (defesa 5 por 5 s) ao ser ferido. População como a do cervo. | 2 carnes, 1 obsidiana |
| **Salamandra** | 18, 2,5, 1 | Vive na beira da lava, de 6 a 10 por vulcão. Anda sobre lava. Ataca quem chega a 5 blocos; o golpe queima (5% por segundo, por 4 s). | 1 couro de salamandra |
| **Elemental de fogo** | 50, 4, 1 | Sai da lava da cratera: 1 a cada 3 dias, até 3 vivos. Vaga pelo cone. Queima a madeira que toca. Não entra em água nem a até 2 blocos dela; na chuva perde 2% de vida por segundo e volta para a lava. | 1 núcleo ígneo, 1 em cada 3 |
| **Dragão** | 600, 8, 4 | Ver abaixo. | Ver abaixo |

### O dragão

Um por vulcão. Tem nome, sorteado por mundo.

**Visto por todos.** Quando voa, o dragão é desenhado para o jogador de qualquer lugar em que a câmera esteja a até 400 blocos dele, sem precisar de um aldeão vendo. É a única exceção à regra de vista: ele é grande demais para passar despercebido.

**Território:** 220, 280 ou 340 blocos em volta do vulcão, conforme o tamanho do mundo (BASE-4), mostrado no mapa depois de visto.

**Dentro do território:**

- nenhum acampamento, patrulha ou bando orc entra; os que estiverem lá quando ele chega, saem;
- matilha de lobos não se instala;
- cervo e outras presas existem, e são a comida dele.

**Rotina:**

| Estado | Quando | O que faz |
| --- | --- | --- |
| Dormindo | 3 dias em cada 4 | No ninho, sobre o tesouro. |
| Voando | No quarto dia | Dá de 2 a 3 voltas pelo território, alto. |
| Caçando | No fim do voo | Pega uma presa do território. Sem presa selvagem a até 150 blocos do vulcão, pega um animal de cercado; sem isso, fica sem comer e a Ira sobe 5. Não pega gente para comer. |
| Irado | Ira 60 ou mais | Ataca (abaixo). |

**Ira,** de 0 a 100, começa em 0 e cai 5 por dia.

| O que faz a Ira subir | Quanto |
| --- | --- |
| Aldeão dentro da cratera ou do ninho | +2 por hora, por aldeão |
| Minerar cristal ígneo | +10 cada |
| Tirar algo do tesouro | +30 cada peça |
| Ferir o dragão | +50 |
| Assentamento com mais de 6 moradores dentro do território | +1 por dia |
| Matar um elemental de fogo | +5 |

| O que faz a Ira cair | Quanto |
| --- | --- |
| **Oferenda:** um animal de rebanho amarrado a um **poste de oferenda** (peça nova, Carpinteiro, 2 toras) em qualquer lugar do território. No próximo voo ele o leva. | −20 |
| O Mago de Fogo o acalma (Parte D) | −20 |

**Irado (60 ou mais):** no próximo voo, em vez de caçar, vai ao assentamento do jogador mais perto dentro do território, ou até 150 blocos além dele. Dá 3 passagens: em cada uma, o **sopro** queima a madeira numa faixa de 12 × 3 blocos e tira 40% da vida de quem está nela. Depois volta ao ninho e a Ira cai 30. Com Ira 90 ou mais, faz isso todo dia em vez de a cada 4.

**Caravanas:** carroça em viagem dentro do território enquanto ele voa tem 20% de chance de ser atacada: a carga de madeira e de comida se perde, o condutor foge. Com ele dormindo, nada.

**Lutar com ele.**

- **No ar:** só é atingido por balista e por Arqueiro com alcance. Com 120 de dano de balista num mesmo voo, **cai**: fica 60 s no chão, onde todos o alcançam, e depois levanta voo.
- **No chão e no ninho:** morde (8), varre com a cauda quem está a até 3 blocos atrás dele (4, e derruba por 3 s), e sopra em cone de 10 blocos a cada 12 s.
- Catapulta acerta-o no chão; o pote incendiário não lhe faz nada.
- Não recupera vida durante a luta; dormindo, 5% por dia.
- **Com 25% de vida, foge:** levanta voo e deixa o mundo para sempre. Se não puder voar (preso no ninho por teto fechado pelo jogador), luta até morrer.

**Vencido** (morto ou posto para fugir):

- o território acaba: orcs e lobos podem voltar;
- o tesouro fica: 40 barras de ouro, 6 joias, 2 relíquias, 6 cristais ígneos, 2 núcleos ígneos;
- se morreu: 8 escamas de dragão, e o crânio (peça de monumento: +100 pontos de rank, "Vencemos o dragão" +10 para todos por 10 dias, e a marca **Matador de dragão** para quem lutou: recua com 15 de Coragem a mais, para sempre);
- se fugiu: 2 escamas caídas, e nada de crânio.

**Roubar dormindo.** Com o dragão dormindo, um aldeão pode tirar peças do tesouro. Cada peça tirada tem 15% de chance de acordá-lo; acordado com gente no ninho, ataca na hora e a Ira vai a 100.

## Parte D · O Mago de Fogo

### Como surge

1. **Catalisador:** na bancada de alquimia, 1 núcleo ígneo e 2 cristais ígneos → 1 catalisador.
2. **Altar ígneo:** peça 3 × 3; Pedreiro, 12 obsidianas e 1 catalisador. Só pode ser posto a até 2 blocos de lava. Pode ser no vulcão, ou na vila, se o jogador levar lava até lá por canal.
3. **O rito:** o jogador escolhe um adulto, que deixa o ofício. Ele fica 3 dias junto ao altar, de traje de salamandra, com 6 de comida. Sem o traje, o rito começa e falha no primeiro dia, e ele sai com 20% de vida.
4. Terminado, é **Mago de Fogo**: ofício que não se escolhe na ficha e não se tira.

**Um altar por mundo, um Mago por altar.** Morto, outro rito pede outro catalisador.

### Onde ele mora

Precisa de **casa só dele** (não divide teto com ninguém). Sem isso, a Brasa se refaz pela metade.

### Brasa

De 0 a 100. Refaz 10 por hora a até 6 blocos de lava ou do altar; fora disso, não refaz. Um Mago longe da lava gasta o que tem e fica sem.

### O que ele faz

Magia sobre fogo, lava, gente e criatura. Nunca sobre máquina, oficina ou receita.

| Poder | Brasa | Efeito |
| --- | --- | --- |
| **Calor que acompanha** | Nada | Sempre: num raio de 8 em volta dele, o frio é 0 (H4-3). Ele mesmo não sente frio nem o calor do vulcão, e anda a 1 bloco de lava sem se ferir. |
| **Lança de fogo** | 8 | Ataque à distância, alcance 10: 6 de dano num alvo, e queima a madeira onde acerta (1 bloco). É como ele luta. |
| **Muro de chamas** | 30 | Uma linha de 7 blocos arde por 30 s: quem atravessa perde 30% de vida; orcs e animais não atravessam. Queima a madeira que estiver na linha. |
| **Esfriar a lava** | 25 | Num raio de 4: toda lava vira basalto. Serve para parar um rio de lava que desce sobre a vila. |
| **Chamar a lava** | 25 | Numa boca adormecida a até 10 blocos: ela repõe lava por 1 dia. Só em boca que já existe. |
| **Acalmar o dragão** | 50 | No ninho, com o dragão dormindo ou não irado: Ira −20. Uma vez a cada 5 dias. Com Ira 60 ou mais, não funciona e ele é atacado. |

Cada poder é uma ordem do jogador, com alvo. Uma regra automática, desligada de início: "lutar com lança de fogo quando há ataque".

Fora dos poderes, é um aldeão comum, que não trabalha em oficina de madeira (tecelão, carpinteiro): o ofício dele é só o de mago.

## Perto e longe

A lava só é simulada em subchunk carregado, como a água; fora, fica parada como estava. O dragão é um número e um relógio enquanto dorme; em voo, é uma entidade só, sem caminho no chão. Ira, rotina e território são avançados uma vez por hora de jogo.

## Save

Lava: o buffer de cada subchunk que a tem, as bocas e as ativas, células esfriando e desde quando. O que queimou são edições de voxel e peças removidas. Dragão: nome, estado e hora da rotina, vida, Ira, se caiu, vencido ou fugido; tesouro, peça por peça. Por vulcão: populações, elementais vivos, cristais minerados. Postes de oferenda e o animal amarrado. Altar, rito em curso, o Mago: Brasa, regra automática. Marca Matador de dragão.

## Tela (mockup antes do código)

- **Ficha do dragão**, aberta ao clicar nele ou no ninho no mapa: nome, o que está fazendo, a Ira numa barra com o que a move, o território.
- **Aviso com pausa:** primeira vista do dragão; dragão irado a caminho, com o assentamento alvo; dragão caiu; dragão fugiu.
- **Mapa:** território, ninho, rota do voo de agora.
- **Sobreposição de calor,** junto à de frio.
- **Ficha do Mago:** Brasa, onde se refaz, poderes com custo.
- **Cursor de obra:** peça de madeira a até 1 bloco de onde a lava passa aparece marcada "vai queimar".
- **Painel de gargalos:** "Lava a N blocos de [construção]".

## Bordas

- Jogador abre um canal e a lava entra na vila: queima só a madeira; a casa de pedra com porta de madeira fica sem porta.
- Canal de lava cortado: o que ficou esfria e vira basalto no prazo.
- Água e lava chegando à mesma célula no mesmo passo: vale a lava virar obsidiana.
- Aldeão cercado por lava: fica onde está e pede socorro (aviso); precisa de ponte de pedra ou do Mago.
- Dragão caça e todos os cercados do território têm teto de pedra: ele não pega o animal; a Ira sobe 5 por caçada frustrada.
- Dragão irado e nenhum assentamento ao alcance: queima a carroça ou o posto de oferenda mais perto, e a Ira cai 30.
- Balista de madeira no caminho do sopro: queima. Balista montada sobre pedra, atrás de mureta de pedra, com equipe de armadura de escamas ou atrás de muro, resiste.
- Dragão vencido enquanto voava para atacar: o ataque acaba.
- Mago sem lava por perto, com a vila longe do vulcão: o jogador precisa trazer lava por canal, ou manter o Mago num posto junto ao vulcão.
- Druida em forma de coruja perto do dragão em voo: é atacada; é a única coisa que ataca a coruja.

## Arte

Blocos: basalto, cinza, obsidiana, crosta, ferro negro, cristal ígneo. Fluido: lava (malha própria, brilho, cubinhos de brasa subindo, sem transparência). Fogo: chama em blocos sobre o que queima, 10 s, e a peça some. Fumarola e jato. Peças: poste de oferenda, altar ígneo, crânio do dragão em pedestal. Itens: traje de salamandra, armadura de escamas, flecha de obsidiana, pote incendiário. Criaturas: abutre, escaravelho (andar, encolher), salamandra (andar, morder), elemental de fogo (sair da lava, vagar, golpe, apagar-se). **Dragão:** modelo grande em blocos, no padrão de arte do jogo, com: dormir enrolado sobre o tesouro, acordar, andar, morder, cauda, sopro no chão, levantar voo, voar em círculo, mergulho com sopro, pegar presa, cair, fugir. É a peça de arte mais cara do jogo; fazer primeiro a prévia em imagem e o voo. Mago de Fogo: roupa própria, lança de fogo, muro de chamas. Sem sobreposição nas animações.

## Aceite

1. A lava usa a mesma rotina de passo da água, com os parâmetros da tabela; há um teste que roda a rotina com os dois conjuntos.
2. Num plano inclinado, a lava desce, deixa camada de 12 unidades ou mais e avança mais devagar que a água na mesma rampa.
3. Lava parada com 12 unidades ou menos vira basalto em 1 dia; o rio que desce da cratera para em cerca de 80 blocos e não cresce em 20 dias de jogo.
4. Bloco de tábua a 1 bloco da lava queima em 10 s; tijolo de pedra não; madeira ancestral não. Uma segunda casa de madeira ao lado da primeira não queima.
5. Lava encontra água: obsidiana.
6. Nenhum aldeão escolhe caminho por célula de lava.
7. Fornalha a 2 blocos de lava funde sem carvão.
8. Em 30 sementes de cada tamanho há um vulcão com cratera, lago de lava, de 3 a 5 túneis, ninho e de 8 a 14 cristais ígneos, com a separação de BASE-4.
9. Sem traje de salamandra, o aldeão perde vida no interior do vulcão; com ele, não.
10. Dentro do território do dragão nenhuma patrulha orc entra em 20 dias de jogo; vencido o dragão, entram.
11. O dragão dorme 3 dias e voa no quarto; sem presa selvagem, leva um animal de cercado.
12. Minerar 6 cristais ígneos leva a Ira a 60, e no voo seguinte ele ataca o assentamento mais perto com 3 passagens de sopro que queimam madeira; uma oferenda antes disso baixa a Ira em 20.
13. 120 de dano de balista num voo derruba o dragão por 60 s.
14. Com 25% de vida ele foge; preso sob teto, morre. Morto deixa 8 escamas e o crânio; fugido, 2 escamas.
15. Tirar uma peça do tesouro com ele dormindo acorda-o em 15% das vezes (teste com rolagem forçada).
16. O altar só pode ser posto a 2 blocos de lava; sem traje, o rito falha; com traje, 3 dias fazem um Mago, e só um.
17. A Brasa só se refaz a 6 blocos de lava ou do altar.
18. Lança de fogo acerta a 10 blocos; muro de chamas barra orcs por 30 s; esfriar a lava transforma um raio de 4 em basalto; perto do Mago o frio é 0.
19. Nenhum poder do Mago muda uma máquina, uma oficina ou uma receita.
20. Custo: com o lago da cratera e o rio de lava ativos à vista, a lava não passa de 1 ms por quadro em média.
21. Ida e volta no save: lava escorrendo e esfriando; casa meio queimada; dragão em voo com Ira 70; dragão caído; tesouro parcialmente roubado; rito no segundo dia; Mago com Brasa 40.

Roteiro manual (30 min): achar o vulcão; caçar salamandras e fazer o traje; colher obsidiana e enxofre; ver o dragão levar uma ovelha do pasto; amarrar uma oferenda; montar três balistas sobre pedra e irritá-lo de propósito; derrubá-lo e fazê-lo fugir; entrar no ninho, pegar o tesouro, fazer o altar junto à lava e o Mago.

## Fora

Fogo que se espalha de casa em casa, incêndio florestal, balde de lava, moinho ou máquina movidos a lava, domar o dragão, ovo e filhote de dragão, dragão que fala ou negocia, mais de um dragão por mundo (salvo o evento de H4-7), dragão de gelo, magos de outros elementos, Mago que encanta arma ou máquina, armas de fogo e pólvora.

## Adendo: Fúria Vulcânica, aprovada em 22/12

Texto aprovado (de `MECANICAS-APROVADAS-ASTRA.md`, "H4-6 — Dragão Rubro, Fúria Vulcânica"):

> Felipe aprovou a segunda fase de combate a partir de 50% da vida máxima (300 de 600). O gatilho é a vida. A Ira territorial continua regendo a frequência das incursões aos 60 e 90 pontos. Preservar a queda por balista e a fuga aos 25% de vida, com a exceção do ninho bloqueado.
>
> - Mostrar fogo escapando pelas frestas das escamas durante a fase.
> - O rugido intimida soldados. Os mergulhos deixam rastros de fogo.
> - Marcar no chão as áreas das explosões de magma antes do impacto.
> - Aumentar a frequência do sopro e empurrar unidades próximas com as asas na decolagem.
> - Animar a preparação de cada especial antes de aplicar o efeito. Dar tempo para reposicionar as tropas.
>
> Verificar em teste a passagem pelo limiar de 50%, a independência da Ira, a queda durante a fase, o ninho bloqueado e a fuga. Evitar disparar ataques aéreos enquanto estiver impedido de voar. Ajustar em teste os tempos de aviso, recargas, danos, alcance e duração da intimidação. Esses valores seguem em aberto.

Como entrou (`Colony/DragonFury.cs`, números em `DragonFuryRules`, todos de teste):

- **Gatilho**: a vida chegando a 300 ou menos liga a fase uma vez (aviso com pausa "entrou em Fúria Vulcânica"); fica ligada até ele fugir ou morrer, mesmo curado acima de 50% dormindo. A Ira não liga nem desliga; continua decidindo o ataque (60) e o voo diário (90). Fuga aos 25% e o ninho bloqueado (preso, luta até morrer) como antes.
- **Especiais**: rugido, mergulho, magma, sopro e asas. Cada um tem uma **preparação** (o especial, o lugar, a área e quando acaba ficam no estado do jogo; o cliente desenha) e só faz efeito no fim; preparando, ele não morde nem varre. No ataque (no ar): mergulho, magma, a passagem de sopro e o rugido; no chão (caído ou no ninho): rugido e o cone de sopro. Caído pela balista, o que se preparava do ar é cancelado e nada do ar começa até ele poder voar de novo; as asas só abrem depois do minuto no chão. Preso no ninho, nada do ar.
- **A queda** (decisão de 26/12, `DECISOES-ARTE.md`) tomou o lugar do mergulho em linha: sobe onde está, sopra um cone, despenca, arremessa quem está embaixo e fica 2 s de tela desorientado no chão, sem voltar a voar em seguida. Regra e números em `MECANICAS.md`.
- **Sorteio** do próximo especial entre os prontos pelo hash (contador da fase e a posição do ninho): não desloca o gerador de ninguém.
- Save: a fase e desde quando, o especial em preparação (qual, onde, início e fim), as recargas, o contador do sorteio, as áreas de magma, o rastro aceso e os intimidados (pelo id).
