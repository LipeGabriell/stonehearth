# H2-4 · Posto atacado, tomado e retomado

Depende de H2-1 (posto), H1-1 e H1-2 (acampamento e patrulhas), H1-3 (grupo de ataque) e BASE-2.

## Decisão

Quanto defender um posto: muralha e guardas lá custam gente e material longe de casa; sem eles, o posto pode ser saqueado ou tomado. E, tomado, se vale ir buscá-lo.

## Laço

O posto fica ao alcance do acampamento → uma patrulha o descobre → os orcs mandam um bando → o jogador defende com o que tem lá, manda reforço, ou perde o posto → posto tomado alimenta o acampamento por alguns dias → o jogador o retoma, ou os orcs o esvaziam e vão embora.

## Estado hoje

`OutpostSystem.Threat` (L190–215): posto a até 30 blocos do acampamento fica `Contested`: para de minerar, a carroça para, e isso provoca um ataque à vila. Some quando o acampamento é expulso. Não há orc no posto, dano, perda nem retomada. Sai junto com o resto do posto antigo (H2-1).

## Regras (`CampRules`, `OutpostRules`)

### Quando um posto vira alvo

1. **Ao alcance:** o marco está a até 120 blocos do acampamento. Postos mais longe não são atacados por orcs (nesta fatia há um acampamento só).
2. **Descoberto:** uma patrulha passa a até 14 blocos de algo construído do posto (H1-2), ou o batedor vai até ele. Com um posto ao alcance e a vila já conhecida, o batedor diário alterna entre os dois. Aviso no log: "Os orcs descobriram [posto]".
3. Posto descoberto soma Alerta +2 por dia ao acampamento.
4. **Ataque:** com Alerta entre 50 e 74 e Guerreiros ≥ 5, o acampamento escolhe entre o bando de estrada (H2-3) e um **bando ao posto**; vai ao posto se ele estiver descoberto e tiver no estoque 10 pilhas ou mais. Tamanho: 3 orcs, ou 4 com Guerreiros ≥ 7. Nunca o chefe. Um bando por vez no mundo: enquanto um está fora (vila, estrada ou posto), o acampamento não manda outro.
5. Pacífica: não há ataque.

### Aviso

- Vigia em torre no posto vê o bando em viagem a até 60 blocos (H2-1): aviso com pausa e o tempo estimado de chegada.
- Sem vigia: o aviso vem quando o primeiro orc entra na área do posto.

O aviso tem **Ir ao local** e **Mandar reforço** (escolher lutadores de outro assentamento, que viajam até lá, como a ajuda de H2-3).

### No posto

O bando age como numa incursão à vila, com as regras que já existem: portão e porta barram e são arrombados, móveis são quebrados, pilhas do estoque são levadas (1 por orc), caído pode ser levado como cativo. Os moradores reagem como na vila: quem luta, luta; os outros fogem para dentro de casa.

Muralha, portão, torre, balista e catapulta funcionam no posto como na vila.

O bando vai embora quando cada orc de pé carrega algo, ou quando perde metade. O que levam vai para o depósito do acampamento (H1-1).

### Posto tomado

Se por 60 s seguidos não houver nenhum morador de pé e fora de casa na área do posto, com pelo menos 2 orcs de pé, o posto é **tomado**:

- O marco é derrubado e os orcs fincam um poste deles no lugar.
- Os moradores que sobraram saem e viajam para a vila; voltam a ter a vila como casa, com o pensamento "Perdemos [posto]" (−10, 3 dias). Quem está caído vira cativo.
- O posto deixa de ser assentamento do jogador (BASE-3): a carroça da linha para e volta; nada lá pode ser usado nem ordenado. A âncora de carga continua, agora dos orcs.
- Ficam de guarnição 2 orcs (contam nos Guerreiros, fora do acampamento). O resto do bando volta com o saque.
- Enquanto houver comida no estoque do posto, a guarnição consome 2 por dia e o acampamento ganha Suprimento +5 por dia.

### Retomar

Na ficha do posto tomado: **Retomar**. É um grupo de ataque como o de H1-3: o jogador escolhe os lutadores, eles viajam, lutam com a guarnição. Sem orc de pé na área, um deles ergue o marco de novo (10 s).

- O posto volta a ser assentamento, com o que tiver sobrado de construção e estoque.
- Na escolha do grupo há a opção **Ficam como moradores**; sem ela, o grupo volta e o posto fica vazio por até 1 dia esperando moradores (depois disso é abandonado, H2-1).
- Peças quebradas ficam quebradas até alguém consertar.

### Se ninguém retoma

Seis dias depois de tomado: a guarnição leva o que restar de estoque em uma viagem (o que os 2 conseguirem carregar, 1 pilha cada; o resto fica), quebra portas e móveis, e volta ao acampamento. O posto vira ruína (H2-1), sem dono, e pode ser refundado.

Se o acampamento for destruído (H1-3) com um posto tomado: a guarnição foge, e o posto vira ruína na hora.

### Lobos

Nada novo: o posto é área viva, então a matilha faminta (H1-5) ataca cercado aberto e morador isolado de um posto que esteja no alcance dela, pela mesma regra da vila.

## Perto e longe

O posto é área viva (BASE-1) antes, durante e depois de tomado. O bando e os reforços viajam por BASE-2.

## Save

Postos descobertos pelos orcs; bando ao posto em cada fase; a contagem dos 60 s; estado do posto (do jogador, tomado desde quando, ruína); guarnição; grupo de retomada e a opção de ficar.

## Tela

- Lista de postos (mockup de H2-1): estado em uma palavra (em paz, descoberto, sob ataque, tomado há N dias) e os botões Mandar reforço ou Retomar.
- No mapa: posto tomado com a marca dos orcs e os dias que faltam.
- Avisos: descoberto; bando a caminho (com vigia); sob ataque (pausa); tomado (pausa); faltam 2 dias para os orcs o esvaziarem; retomado.

## Bordas

- Reforço chega com o posto já tomado: vira grupo de retomada sem precisar de nova ordem.
- Todos os moradores dentro de casa, portas fechadas: contam como "nenhum de pé e fora"; os orcs arrombam as portas uma a uma. Se o bando for embora carregado antes dos 60 s, o posto não é tomado.
- Posto tomado e depois o Alerta cai: a guarnição fica os 6 dias do mesmo jeito.
- Jogador abandona o posto durante o ataque: os moradores viajam para a vila; os orcs saqueiam e vão embora, sem guarnição.
- Grupo de retomada perde: quem cai vira cativo; o prazo de 6 dias não muda.
- Dois postos ao alcance: o bando vai ao que tem mais pilhas no estoque.
- Save durante os 60 s: retoma a contagem de onde estava.

## Arte

Poste dos orcs, marco derrubado. Provisório: estaca de tora com um bloco escuro em cima.

## Aceite

1. Posto a 200 blocos do acampamento nunca é descoberto nem atacado.
2. Posto a 100 blocos só entra na escolha de alvo depois de uma patrulha ou batedor passar por ele.
3. Com Alerta 60 e 12 pilhas no posto descoberto, sai um bando de 3 ou 4 orcs reais para lá, e nenhum outro bando sai enquanto esse está fora.
4. Posto com muralha, portão e 2 guardas segura 3 orcs: o portão é arrombado conforme a regra da vila e o combate é o mesmo.
5. Posto sem defesa: os orcs levam 1 pilha cada; com ninguém de pé e fora por 60 s, o marco cai, os moradores viajam para a vila e 2 orcs ficam.
6. Posto tomado com comida dá Suprimento +5 por dia ao acampamento.
7. Retomar com 3 guardas contra a guarnição ergue o marco e devolve o posto com o estoque que sobrou; com "ficam como moradores", eles passam a morar lá.
8. Sem retomada, no sexto dia a guarnição sai e o posto vira ruína.
9. Vigia em torre no posto adianta o aviso em relação a um posto sem vigia.
10. Ida e volta no save: bando a caminho; durante os 60 s; tomado no terceiro dia; grupo de retomada em viagem.

Roteiro manual (15 min): fundar um posto a uns 100 blocos do acampamento, esperar ser descoberto, deixar sem defesa e perder; retomar com um grupo; refazer com muralha e torre e segurar o ataque seguinte.

## Fora

Posto tomado virando segundo acampamento, reinos rivais tomando postos, cerco orc com máquinas, negociar a devolução, postos atacando o acampamento sozinhos.
