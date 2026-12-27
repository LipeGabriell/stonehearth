# BASE-2 · Viagem sem terreno

Peça 3 de `BASE-areas-distantes.md`. Depende de BASE-1. Vem antes de H1-3 e do posto avançado.

## Para que serve

Quem atravessa o mapa entre dois lugares vivos (vila, posto, acampamento orc) viaja por uma rota calculada sem carregar o terreno do caminho, e continua existindo: tem posição, fome, sono, pode ser visto e pode ser parado. Substitui três coisas de hoje: o aldeão `Away` com relógio, o teleporte da equipe do posto, e o "corredor carregado" que H1-1 pedia.

## Estado hoje

- `CartSurface` (`CartRoutes.cs` L24–135) responde "sólido ou livre" e "tem água" por: célula carregada, senão `Deltas`/`WaterKept`, senão o gerador de terreno. `CartRouteJob` (Burst) planeja rotas com isso por terreno descarregado.
- A carroça anda pela rota a velocidade fixa (`AdvanceCaravans`, `OutpostSystem.Advance`) e é desenhada na rota.
- `Away` (`Journeys.cs`) tira o aldeão do mundo até `ReturnAt`; `VillagerSystem` L233–245 não o simula.
- `OutpostSystem.Crew` põe a equipe em assentos fixos; `Recall` a devolve ao portão no mesmo instante.

## Regras

### O viajante

Componente `Travelling` em qualquer entidade que ande (aldeão, orc, lobo domado):

| Campo | Significado |
| --- | --- |
| `Group` | Entidade do grupo de viagem |
| `Slot` | Lugar na fila do grupo |

Componente `TravelGroup` na entidade do grupo, com um buffer de rota (células, como `OutpostRoad`):

| Campo | Significado |
| --- | --- |
| `From`, `To` | Células de partida e de chegada |
| `Progress` | Distância já andada na rota, em blocos |
| `Speed` | Blocos por segundo: a do membro mais lento |
| `State` | Indo, Parado, Em encontro, Chegou |
| `Faction` | Vila, Orcs, Vizinho |

A rota usa o planejador da carroça com perfil a pé: sobe e desce 2 (`CharacterScale.MaxClimb`), não entra em água mais funda que 1, sem guincho nem balsa. Se não houver rota, o grupo não parte e o motivo aparece para quem mandou ("sem caminho").

### Partir e chegar

- **Partir:** os membros andam normalmente até a borda da área viva de onde saem (a última célula da rota dentro de uma âncora que não seja de Encontro). Ao pisar nela, ganham `Travelling`, perdem a âncora de aldeão e somem do terreno.
- **No caminho:** `Progress` avança por `Speed`. A posição de cada membro é a célula da rota em `Progress − Slot × 1 bloco`.
- **Chegar:** quando `Progress` alcança a primeira célula da rota dentro da área viva do destino, cada membro perde `Travelling`, aparece nessa célula e segue andando normalmente até `To`.

Se origem e destino estão na mesma área viva, não há viagem: é uma caminhada comum.

### Paredões: o grupo constrói com o que leva

Decidido pelo Felipe em 18/12, depois de a implementação mostrar que, no relevo Natural, a rota a pé com subida de 2 muitas vezes não existe: **o grupo usa recurso da caravana para construir a passagem.**

- **A rota a pé pode cruzar paredão.** O planejador aceita subir ou descer mais de 2 blocos, marcando ali um **trecho de escada** com a altura em blocos. Prefere sempre a rota sem escada; entre rotas com escada, a de menos blocos de escada, desde que o desvio não passe de 3 vezes a distância.
- **Escada de verdade.** O trecho é feito com o bloco de escada que já existe (`Ladder`), posto de cima para baixo ou de baixo para cima conforme o lado de chegada, e **fica no mundo** depois: a segunda viagem pelo mesmo caminho não gasta nada, e qualquer um a usa.
- **Custo:** 1 tora a cada 4 blocos de escada, arredondando para cima (`TravelRules.LadderBlocksPerLog`). 4 s de trabalho por bloco, divididos entre os membros de pé.
- **De onde vem a madeira:** do que o grupo leva. Antes de partir, o grupo calcula as toras que a rota pede e as pega no estoque do assentamento de saída: na carroça, se viaja com uma (H2-2), senão na mão dos membros (uma pilha por membro que não leva outra coisa). Achando toras caídas ou pilha de estoque do jogador no ponto, usa essas primeiro.
- **Sem madeira que chegue:** o grupo não parte, e o motivo diz quanto falta ("faltam 3 toras para a escada"). Se a madeira acaba no caminho (rota refeita, carga roubada), o grupo para ali, avisa, e volta depois de meio dia, como em caminho cortado.
- **Área não carregada:** a escada é gravada como edição do mundo (o mesmo caminho das edições em área descarregada) e aparece quando alguém olha.
- **Carroça não sobe escada.** Para ela continuam valendo os degraus de terra, a rampa e a ponte de H2-2. Um grupo com carroça planeja pela rota da carroça; a regra da escada é para quem vai a pé.
- **Orcs** não constroem nem escalam: sobem 2 blocos, como os aldeões (F-001, decisão de 22/12). Diante de uma barreira sem abertura, o bando vai até onde chega mais perto, a qualquer distância, e abre caminho dali no mundo (`RaidSystem.Besiege`, decisão de 22/12).
- **Vizinhos** (mercador, guardas, enviado, bando de guerra): usam as escadas que existem e, na falta, constroem pela mesma regra, sem custo visível para o jogador.
- **Água funda** continua sem passagem a pé: pede ponte, passadiço ou vau.

### O que continua correndo em viagem

- Fome e sono de cada um correm no ritmo normal, mas o grupo decide junto (decidido em 18/12):
  - **Comer:** quando a média de fome do grupo cai abaixo do limite de comer, o grupo para e todos comem, até quem ainda não estava com fome. A comida que os membros carregam é do grupo: reparte-se até cada um encher ou a comida acabar, os mais famintos primeiro.
  - **Dormir:** quando a média de sono do grupo cai abaixo do limite de dormir, ou mais da metade dos membros está abaixo dele (3 de 5, por exemplo), o grupo para (Parado) e todos dormem no chão. Levantam quando a média passa do limite de acordar.
  - Ninguém para sozinho e ninguém fica para trás. Os limites são os mesmos que o aldeão usa na vila.
- Vida não se recupera em viagem.
- Nada de trabalho, humor por cômodo, nem conversa.

`VillagerSystem` trata `Travelling` como trata `Away` hoje, menos nisto: as necessidades correm.

### Ver e ser visto

Membros em viagem são desenhados na posição da rota quando a coluna está desenhada (BASE-1) e, para facção inimiga, quando um aldeão tem visão dela (`Sight`). O aldeão em viagem conta como fonte de visão.

### Encontros

A cada segundo, para cada grupo em viagem:

1. **Entrou numa área viva pelo caminho** (o raio de qualquer âncora que não a sua de destino): os membros perdem `Travelling` ali e viram entidades normais andando para `To`. Voltam a viajar ao sair dessa área pela rota.
2. **Cruzou outro grupo em viagem de facção inimiga** (posições a 10 blocos ou menos): cria-se uma âncora de Encontro (raio 1) no ponto médio; os dois grupos perdem `Travelling` ali, em estado Em encontro, e lutam pelas regras de combate normais. Quando não houver inimigo de pé a 20 blocos por 10 s, a âncora some e cada grupo que restou retoma a viagem de onde parou.
3. **Carroça com carga cruzada por grupo orc:** o mesmo, com a carroça no encontro. Isso substitui `RoadFight` (a especificação da emboscada, no Horizonte 2, fecha os números).

### O que sai

- `Away` para expedição de resgate e de ataque ao acampamento (H1-3 usa `TravelGroup`).
- O teleporte de `OutpostSystem.Crew` e `Recall`, quando o posto for refeito.
- O pedido de corredor carregado de H1-1.

`Away` continua existindo para a expedição do cartógrafo a regiões não mapeadas, que não tem destino físico.

## Perto e longe

É o ponto desta peça: a viagem não exige terreno carregado. A rota é planejada sobre gerador mais edições; se o jogador edita o terreno do caminho, vale a mesma regra da carroça (`TradeRoadEdit`): replaneja a partir da posição atual.

## Save

Por grupo: rota, `Progress`, estado, facção, membros e lugares, e, em encontro, a posição da âncora. Os membros são salvos como hoje, mais a marca `Travelling`. Carregar um save com grupo em viagem retoma do mesmo ponto.

## Tela

- Na ficha de quem viaja: "Em viagem para X", com a fração do caminho.
- No mapa: um marcador por grupo da vila; grupos inimigos só enquanto vistos.
- Sem tela nova.

## Bordas

- Destino deixa de existir no caminho (posto abandonado, acampamento destruído): o grupo dá meia-volta pela mesma rota.
- Rota bloqueada por edição e sem alternativa: o grupo para, avisa, e volta à origem depois de meio dia parado.
- Membro morre de fome em viagem: cai ali; o corpo e o que carregava ficam na célula da rota, como item no chão (em `Deltas` se a área não estiver viva).
- Jogador cancela a viagem: meia-volta do ponto onde está.
- Todos os membros de um grupo mortos num encontro: o grupo some; os corpos ficam.
- Encontro em cima de água ou penhasco: a âncora vai para a célula de pé válida mais perto, até 8 blocos; se não houver, o encontro não acontece e os grupos seguem.

## Aceite

1. Um aldeão mandado a um ponto vivo a 300 blocos chega lá sem que nenhuma coluna do caminho seja carregada, no tempo de 300 blocos à velocidade de caminhada (tolerância de 10%).
2. A fome dele ao chegar é a de quem andou esse tempo.
2b. Num grupo de 5 com 3 abaixo do limite de sono, todos param e dormem; com 2, o grupo segue. Com a média de fome abaixo do limite, todos comem da comida somada do grupo.
3. Um grupo da vila e um grupo orc que se cruzam no caminho criam um encontro, lutam, e o que sobra retoma a viagem; a âncora some.
4. Grupo que passa por dentro de outra área viva aparece nela andando e some ao sair.
5. Cavar um fosso na rota faz o grupo replanejar; sem alternativa, ele volta.
6. Ida e volta no save com grupo em cada estado.
7. Nenhuma coluna fora das âncoras é carregada durante todo o teste 1 (conferir pelo conjunto de carregadas).

## Fora

Viagem por água (barco), montaria, acampar à noite com fogueira, carroça com condutor (especificação própria no Horizonte 2), emboscada preparada pelo jogador.
