# H3-3 · Postura, caminhos e governo que mudam o jogo

Depende de H2-6 (milícia), H3-1 (cidade e prefeito) e H3-2 (emissário, relação). A parte de postura e caminhos pode ser feita antes, sem as outras.

## Decisão

Que tipo de vila esta é. Hoje as três escolhas (postura, caminho, governo) dão multiplicadores. Passam a dar, cada uma, **uma coisa que só quem a escolheu pode fazer**, e o governo dá uma decisão que volta de tempos em tempos.

## Estado hoje

`TownRank.cs`, `TownGovernment.cs`:

- **Postura** (`TownStance`): Pacífica, Mercante, Fortaleza. Uma vez, a partir da Aldeia. Só multiplicadores (amizade, preço, intervalo de ataque e de visita).
- **Caminho** (`TownPath`): Aconchego, Ofício, Comércio. Um por título novo, até 3. Como só existem 3, toda vila acaba com os três: não é escolha.
- **Governo** (`TownGovernment`): Reinado, República, Federação Comercial, Conselho de Fronteira. Uma vez, só no Centro Regional, que exige duas cidades: quase ninguém chega lá. Um multiplicador cada. `Ambition` e `Aligns` são texto sem efeito.

Os multiplicadores de hoje ficam como estão, salvo onde a tabela diz outra coisa. Saem `Ambition` e `Aligns`.

## Regras (`GovernmentRules`)

### Postura: uma por vila, na Aldeia

Além dos multiplicadores de hoje, cada postura abre uma ação:

| Postura | Ação que só ela tem |
| --- | --- |
| Pacífica | **Tributo aos orcs.** Um emissário leva de carroça 30 de comida ao acampamento (H1-1, ele precisa ter sido descoberto). Entregue, o Alerta cai 20 e o Suprimento deles sobe 30. Uma vez a cada 6 dias. O emissário não é atacado no caminho por orcs; por lobos, sim. |
| Mercante | **Feira.** O jogador marca uma feira no estandarte: em 2 dias, toda vila vizinha cordial ou melhor manda o mascate no mesmo dia, e as vilas compram umas das outras pelo jogador: ele pode revender na hora o que comprou de uma para outra. Uma a cada 10 dias. Relação +0,03 com cada vila que veio. |
| Fortaleza | **Treino.** A milícia treina em paz: com um suporte de armas e a ordem ligada, cada miliciano gasta 1 hora por dia treinando junto ao suporte e ganha experiência de Guarda guardada (H2-6) como se tivesse lutado 30 s. Os lutadores de ofício treinam junto e ganham a mesma experiência. |

A postura continua sem troca.

### Caminhos: três de cinco

Passam a ser cinco, e a vila escolhe três (um por título, como hoje). Os três de hoje ficam com os efeitos de hoje. Entram dois:

| Caminho | Efeito |
| --- | --- |
| Aconchego | Como hoje. |
| Ofício | Como hoje. |
| Comércio | Como hoje. |
| **Bastião** (novo) | Aviso de ataque 3 horas mais cedo. A "Vigília longa" da milícia só vem depois de 8 horas. Portas e portões levam 25% mais tempo para serem forçados. |
| **Expansão** (novo) | Um assentamento a mais (4 em vez de 3). A carta de cidade pede 10 dias de posto em vez de 15. O condutor abre degraus e trilha 50% mais rápido (H2-2). |

Quem escolhe três deixa dois de fora para sempre naquela partida.

### Governo: na Cidade, com reforma possível

- A escolha passa do Centro Regional para o nível **Cidade**.
- **Reforma:** o jogador pode trocar de governo. Custa 3 dias de "Tempos incertos" (humor −8 para todos, sem ação de governo nesse prazo) e só pode ser feita 30 dias depois da última escolha.
- O **governante** é o prefeito da vila principal (`Mayors`, como hoje). Sem governante de pé e livre, a ação de governo não pode ser usada.
- Toda ação de governo é **proclamada**: o governante anda até o estandarte e fica 10 s; vale a partir daí.

| Governo | Multiplicador (o de hoje) | Ação de governo |
| --- | --- | --- |
| Reinado | Vitória rende mais relação | **Decreto** |
| República | Amizade ×1,25 | **Assembleia** |
| Federação Comercial | Compra ×0,95, venda ×1,05 | **Contratos** |
| Conselho de Fronteira | Carroça de posto leva mais | **Prefeitos fortes** |

**Reinado · Decreto.** Um decreto por vez, com intervalo de 5 dias entre o fim de um e o começo do outro. Dura 2 dias.

| Decreto | Dá | Custa |
| --- | --- | --- |
| Mutirão | Todo adulto que não luta ajuda nas obras, com a velocidade de construtor de nível 0 | Humor −5; oficinas param |
| Racionamento | Cada refeição gasta 25% menos comida | Humor −8 |
| Recrutamento | A milícia convocada não tem "Vigília longa" e luta com ataque +0,5 | Depois do decreto, 1 dia de trabalho 20% mais lento para quem foi convocado |
| Festa do reino | Humor +10 | 40 moedas e 20 de comida |

No Reinado o governante é para a vida toda: morto, assume o filho adulto dele, se houver; sem filho, o jogador nomeia, com "Tempos incertos" por 1 dia.

**República · Assembleia.** A cada 10 dias, ao meio-dia, os adultos se juntam no estandarte por 30 s. O jogo apresenta **duas promessas**, tiradas do que mais pesa no humor dos moradores naquele momento (lista abaixo), e o jogador escolhe uma.

| Promessa | Cumprida quando, em 10 dias |
| --- | --- |
| Camas para todos | Nenhum adulto sem cama sob teto |
| Mesa farta | Comida para 5 dias no estoque, com 3 tipos diferentes |
| Vila segura | Nenhum morador morto ou levado no período |
| Uma festa | Uma festa feita |
| Obra de orgulho | Um monumento ou santuário concluído |
| Roupa e ferramenta | Nenhum ofício sem ferramenta e nenhum morador sem roupa |

Cumprida: humor +8 por 5 dias. Não cumprida: humor −8 por 5 dias. Uma promessa que já esteja cumprida na hora não é oferecida. Na República o governante é reeleito a cada 30 dias: vira governante o adulto com a maior soma de Compaixão mais 10 por título, mérito ou marca (H3-4), sem custo. Empate: quem mora há mais tempo na vila.

**Federação Comercial · Contratos.** Até 2 contratos ativos, firmados por emissário (H3-2) com vilas cordiais ou melhores.

- Um contrato: entregar N unidades de um item que a vila quer, a cada 5 dias, por 5 entregas. N é sorteado entre 8 e 16.
- Pagamento: o preço do dia em que foi firmado, +30%, travado.
- Entrega feita por carroça, como qualquer entrega. Entrega que não chega no prazo: contrato rompido, relação −0,10, e nada de contrato novo com aquela vila por 10 dias.
- Contrato cumprido até o fim: relação +0,10 e 50 moedas de bônus.

**Conselho de Fronteira · Prefeitos fortes.**

- Cada prefeito de cidade (H3-1) toma uma decisão a mais por despacho.
- Os prefeitos passam a planejar **oficinas** em lote, além de casas: o lote pode guardar a planta de uma oficina, e o prefeito a planeja quando há um ofício com gente e sem oficina.
- Posto com mesa do prefeito também despacha (as decisões 1 a 5 de H3-1, sem diretriz).
- O imposto das cidades rende 3 moedas por adulto por dia, em vez de 2.
- Não tem proclamação: vale o tempo todo.

## Save

Postura; os caminhos escolhidos e os pendentes; governo, quando foi escolhido, reforma em curso; última ação de cada tipo e quando; decreto ativo e até quando; promessa em curso, prazo e resultado; contratos (vila, item, quantidade, preço, entregas feitas, prazo da próxima); feira marcada; ordem de treino.

## Tela (mockup antes do código)

Redesenho do painel de governo (`GameUI.Government.cs`) e do de caminhos:

- Cada opção mostra o multiplicador e a ação que abre, com custo e intervalo.
- Painel do governo em uso: a ação disponível ou em quanto tempo volta; decreto ativo; promessa e prazo; contratos com a próxima entrega; botão Reforma com o custo.
- Caminhos: os cinco, os escolhidos, e quantas escolhas faltam.

## Bordas

- Governante cai, é levado ou está em viagem: a ação de governo fica apagada com o motivo; decreto e promessa em curso seguem.
- Assembleia marcada durante um ataque: adiada para o meio-dia seguinte sem ataque.
- Reforma com decreto ativo: o decreto acaba na hora. Com promessa em curso: conta como não cumprida. Com contratos: seguem até o fim, mas não se firmam novos fora da Federação.
- Postura Pacífica e acampamento destruído: sem tributo até o novo bando ser descoberto.
- Feira e uma das vilas em rixa com outra (H3-2): as duas vêm; a penalidade de rixa não vale no dia da feira.
- Caminho Expansão escolhido com 3 assentamentos já fundados: o quarto fica disponível na hora.
- Vila que cai de população e deixaria de ser Cidade: o nível não cai (regra de hoje), o governo fica.

## Aceite

1. Postura Pacífica: emissário entrega 30 de comida no acampamento e o Alerta cai 20; segunda tentativa antes de 6 dias é recusada com o motivo.
2. Mercante: marcada a feira, os mascates das vilas cordiais chegam no mesmo dia.
3. Fortaleza: com treino ligado por 5 dias, um miliciano tem mais experiência de Guarda guardada do que no começo, sem ter lutado.
4. Há cinco caminhos e a vila termina com três; os dois não escolhidos não têm efeito.
5. Governo é oferecido ao chegar a Cidade, não ao Centro Regional.
6. Reinado: Mutirão proclamado no estandarte põe adultos civis na obra por 2 dias; novo decreto só 5 dias depois.
7. República: a assembleia oferece duas promessas não cumpridas; cumprida no prazo dá +8, não cumprida −8.
8. Federação: contrato de 5 entregas paga o preço travado com +30%; uma entrega perdida rompe o contrato com −0,10.
9. Conselho: prefeito de cidade planeja uma oficina em lote; com outro governo, não planeja.
10. Reforma: 3 dias de "Tempos incertos" e bloqueio de 30 dias.
11. Ida e volta no save: decreto ativo; promessa em curso; contrato na terceira entrega; feira marcada; reforma no meio.

## Fora

Leis e impostos ajustáveis, partidos, revolta e golpe, coroação como cerimônia, nobreza e títulos, eleição com campanha, governo diferente por cidade, religião de estado, postura trocável.
