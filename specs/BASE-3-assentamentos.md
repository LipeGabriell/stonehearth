# BASE-3 · Assentamentos: a que lugar cada coisa pertence

Depende de BASE-1. Vem antes de H2-1 (posto avançado).

## Para que serve

Hoje o jogo supõe uma vila só: um estoque (`ColonyStock`, uma contagem para o mundo todo), uma fila de produção, um conjunto de camas. Para um posto ser uma vila de verdade, cada aldeão, estoque, cama, oficina e obra precisa saber a que lugar pertence, e um aldeão só usa o que é do lugar dele. Sem isso, o morador do posto atravessaria o mapa para buscar uma tora na vila.

Não muda nada para quem joga com uma vila só.

## Estado hoje

- `ColonyStock` (`Construction/Colony.cs:256`): uma contagem por item, na entidade da colônia. `Colony.Stock(em)` é lido em toda parte.
- `VillagerJobs` procura tarefa, material (`Available`), cama, comida e oficina no mundo inteiro, pela mais perto.
- `OutpostResident { Settlement }` já existe (`Outposts.cs:155`), mas só marca quem foi teleportado.

## Regras

### O assentamento

Entidade com `Settlement { Centre, Radius, Kind }`. A vila principal é um assentamento (centro no estandarte); cada posto é outro (centro no marco do posto, H2-1). `Kind`: Vila ou Posto.

A área de um assentamento é o raio da âncora de carga dele (BASE-1): 4 colunas para a vila, 3 para o posto. Áreas não se sobrepõem (H2-1 garante a distância mínima).

### A que lugar cada coisa pertence

| Coisa | Pertence a | Como se decide |
| --- | --- | --- |
| Aldeão | Um assentamento | Componente `Home { Settlement }`. Todos nascem na vila. Muda só por ordem do jogador (H2-1) e só vale ao chegar lá. |
| Pilha de estoque, baú, oficina, cama, obra, zona, lavoura, cercado | O assentamento em cuja área está | Pela posição, ao ser criado. Fora de qualquer área, pertence à vila. |
| Item no chão | O assentamento em cuja área está | Pela posição. |
| Animal de rebanho | O do cercado | |

### O que o aldeão enxerga

Um aldeão só considera o que é do assentamento dele: tarefas, materiais, comida, cama, oficina, enfermaria, ponto de reunião na defesa. Vale para tudo em `VillagerJobs` que hoje procura "o mais perto no mundo".

Exceções:

- Em viagem (BASE-2) e em encontro, não pertence a lugar nenhum até chegar.
- Ordem direta do jogador a um aldeão, sobre algo de outro assentamento, é recusada com o motivo ("é de outro lugar").

### Estoque por assentamento

`ColonyStock` passa a existir em cada assentamento, não na colônia. `Colony.Stock(em)` vira `Settlements.Stock(em, settlement)`.

- Tudo que consome ou confere material (receita, obra, móvel planejado, compra, custo de ofício) usa o estoque do assentamento onde a coisa está.
- O que hoje tira do estoque sem ninguém carregar (pagar pedágio, custo em moedas) usa o da vila. Moedas são da colônia inteira e não se dividem.
- A fila de produção é por oficina; cada pedido usa o estoque do assentamento da oficina.

### Passar coisas de um lugar a outro

Só fisicamente: carroça (H2-1, H2-2) ou no inventário de quem viaja. Não existe transferência por botão.

## Save

`Home` de cada aldeão; o estoque de cada assentamento; o resto se refaz pela posição.

## Tela

- A barra de estoque mostra o assentamento que a câmera está olhando (o que contém o centro da tela; fora de todos, a vila). O nome do lugar aparece ao lado.
- A lista de moradores ganha o filtro por lugar.
- Avisos e log dizem o lugar quando não é a vila.

É mudança em tela existente: mockup antes, só da barra de estoque e do filtro.

## Bordas

- Aldeão fora da área do assentamento dele (perseguindo, fugindo, buscando recurso natural): continua pertencendo a ele e volta.
- Coisa construída fora de qualquer área: é da vila; se a vila não alcança por caminho, fica sem ser feita, com o motivo de sempre.
- Assentamento removido (posto abandonado, H2-1): o que está na área dele passa a não pertencer a ninguém; pilhas e itens ficam no chão e podem ser buscados por uma carroça.
- Mundo com um assentamento só: nenhum comportamento muda. Este é o teste de regressão principal.

## Aceite

1. Toda a bateria atual (`testar.ps1 -Grupo tudo`) passa sem mudar nenhum teste: com um assentamento, o jogo é o mesmo.
2. Com dois assentamentos a 300 blocos, um aldeão do posto com fome come do estoque do posto e nunca do da vila; sem comida no posto, não parte para a vila (o que ele faz está em H2-1).
3. Uma obra no posto só recebe material do estoque do posto.
4. Uma receita enfileirada numa oficina do posto consome do estoque do posto.
5. A barra de estoque muda ao levar a câmera de um lugar ao outro.
6. Ida e volta no save com dois assentamentos e estoques diferentes.

## Fora

Estoque compartilhado entre lugares próximos, pedidos automáticos de um lugar ao outro, moeda por assentamento.
