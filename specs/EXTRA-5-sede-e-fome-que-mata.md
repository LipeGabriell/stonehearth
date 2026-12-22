# EXTRA-5 · Sede, e fome que mata

O Felipe pediu em 22/12 sede e morrer de fome. Hoje ninguém bebe nada e a fome só deixa fraco. A sede entra como necessidade física (alguém bebe num lugar de verdade, ou leva água), e fome e sede passam a poder matar. Isso muda o ritmo do jogo inteiro, então a spec traz **duas intensidades** com números e recomenda uma, sem escolher por ele. **Spec para ler e aprovar: nada disto está implementado.**

Muda duas decisões do README: H2-5 "Aldeão passa a ter sede? Não" e a regra "Ninguém morre de fome" (MECANICAS, Necessidades).

## Para o Felipe decidir

A spec segue a primeira opção de cada pergunta.

1. **Que intensidade?** (a) **Leve**: dá pressão e histórias; um dia de descuido não mata ninguém, só uma vila sem comida nem água por vários dias perde gente. (b) **Dura**: sobrevivência de verdade; uma estação ruim, uma expedição sem água ou um posto esquecido matam.
2. **Seletor:** (a) uma opção nova na tela de novo jogo, coluna Vila, **"Rigor da vida: Leve / Dura"**, começando em Leve; vale também para a velhice (EXTRA-6). (b) Amarrado à dificuldade: Pacífico e Normal leve, Desafiador dura. (c) Sem seletor: vale a intensidade escolhida na pergunta 1.
3. **Onde se bebe na vila:** (a) em qualquer água limpa (margem de rio ou lago, poço) e no **barril de água**, peça nova que os carregadores enchem e que se põe junto das mesas. (b) Só na água do mundo e no poço, sem barril.
4. **Água contaminada** (mancha do pântano, rio abaixo no surto da H4-7): (a) bebe-se só sem outra água a até 60 blocos, e cada gole dá Miasma +10. (b) Nunca se bebe.
5. **Quem desfalece de fome ou de sede:** (a) deita onde está e os outros levam comida e água até ele, como já fazem com quem tem febre; morre só se ninguém levar. (b) Morre direto quando a vida chega a zero.
6. **Crianças:** (a) a mesma regra, com tudo caindo na metade da velocidade. (b) Criança não morre de fome nem de sede.

## O que existe hoje (lido no código em 22/12)

- **Necessidades** (`VillagerNeeds`: `Food`, `Energy`, `Health`, `Mood`; `VillagerSystem.UpdateNeeds`, uma conta por aldeão por quadro, com a fração do dia): comida cai 1,1 por dia (`VillagerRules.FoodPerDay`; Bom de garfo ×0,75), energia 0,9. Com comida ou energia a zero, a vida cai 0,6 por dia **até 0,05 e para** ("in this village nobody dies of a bad week"); senão sobe 0,5 por dia (×2 dormindo, ×enfermaria). Abaixo de 0,35 de vida, fraco (trabalho ×0,6). Pensamentos "Com fome" e "Faminto" (−25).
- **Refeições** às 7–8 h, 12–13 h e 19–20 h (`VillagerRules.MealTime`, come abaixo de 0,7); fora delas, abaixo da regra da vila (`NeedsPolicy`, padrão 0,35). **Lanche** levado à obra a 40+ células do estoque. **Regras dele** na ficha (`VillagerPolicy.EatBelow`, `SleepBelow`).
- **O que já mata**: febre sem tratamento (10% por dia, `Health.cs`), hipotermia a 0 de Calor (5% por hora, H4-3), lava, podridão do Miasma (8% por dia, H4-4), luta. Quem tem febre e fome recebe comida na cama: o curandeiro (ou qualquer morador livre) leva 1 comida do estoque (3 s).
- **Na estrada** (BASE-2, `TravelRules`): o grupo come junto quando a média cai abaixo da linha, juntando lanche e farnel. **Expedição** leva 1 comida por pessoa por dia previsto (`Journeys.cs`). **Posto**: com fome abaixo de 15% e nada consigo, o morador volta andando para a vila (decisão de H2-1).
- **Água no mundo**: simulação por célula (`WaterSimulationSystem`, 64 unidades por bloco), rios com fonte na cabeça, lagos, mar no nível `WorldMap.SeaLevel`, represas (`RiverDams.cs`). **Poço** (`PartKind.Well`, artesão de pedra, 6 pedras e 1 tora): balde em 6 s, 12 s na seca (`WeatherRules.WellSeconds`). A **rega** já acha água: `VillagerJobs.FetchWater` inunda 1 200 células a partir do aldeão atrás de margem com meio bloco de água, ou o poço mais perto.
- **Seca** (H2-5): Secura 0–100; seca de 60 até cair abaixo de 40; as fontes correm a até 30% da vazão; água parada não evapora (o valor da represa).
- **Gelo e frio** (H4-3): gelo cobre lagos e rios do bioma Frio; o item `Ice` (picareta) derrete em 3 dias fora do frio; caixa de gelo; tenda com lenha. **Vulcão** (H4-6): no quente sem traje, perde vida e não se cura. **Pântano** (H4-4, H4-7): mancha com lama e poças contaminadas (`Surge.Contaminated` para o rio abaixo), Miasma por hora. **Bebidas**: chá de ervas (`HerbalTea`, cozinheiro), leite (EXTRA-1, estraga em 2 dias).

## A proposta

### Sede

1. Nova necessidade **Sede** (`VillagerNeeds.Drink`, 0 a 1, começa cheia), na mesma conta de `UpdateNeeds`: cai pela tabela, pela metade dormindo. Pensamentos "Com sede" (abaixo de 0,3) e "Sedento" (a 0), como os da fome.
2. **Beber é ir até a água**: margem de água limpa (célula com meio bloco de água ou mais, que não seja mar, lava, gelo nem contaminada), poço, barril de água. Beber enche a Sede: 4 s na margem, 6 s no poço (12 s na seca), 2 s no barril. Chá e leite, quando alguém os toma, também enchem.
3. **Quando**: depois de comer, na mesma parada, no ponto de água mais perto de onde comeu; e a qualquer hora abaixo de 0,35 (a linha da regra de comer da vila, a mesma de "Regras dele"). Na ordem de decisão, "beber" entra logo depois de "comer".
4. **Barril de água** (pergunta 3): peça 1 × 1 do carpinteiro (3 toras), guarda 20 goles. Os carregadores o enchem como a rega busca água: 1 balde = 5 goles, do poço ou da margem mais perto; regra "manter cheio" ligada. Posto junto das mesas, ninguém anda até o rio para beber.
5. **Cantil** (item novo, carpinteiro: 1 tora → 2, ao alcance desde o começo): leva 4 goles; 1 gole enche metade da Sede, no cantil e no barril. Quem leva lanche para a obra longe leva também um cantil cheio, se houver no estoque; sem cantil, volta para beber como volta para comer.
6. **Pontos de água por assentamento**: uma lista (margens a cada 2 blocos dentro da área e 16 além, poços, barris) refeita **uma vez por hora de jogo**, em fatias de até 256 células por quadro. Beber escolhe da lista; nenhuma inundação por gole. Margem que secou ou congelou sai da lista na hora seguinte.

### Sede fora de casa

7. **Grupo em viagem** (BASE-2): cada um leva um cantil do estoque ao partir, como o farnel. O grupo bebe junto como come (quando a média cai abaixo da linha), do cantil de cada um. O planejamento da rota marca as células que passam a 1 bloco de água limpa; ali o grupo para 4 s, bebe e enche os cantis. Na seca só conta rio de 3 blocos ou mais de largura, ou lago.
8. **Antes de partir**, a ficha do grupo mostra a água levada em horas e o **trecho seco mais longo** da rota; em terracota quando o trecho é maior que a água. Não bloqueia: é escolha do jogador.
9. **Carroça**: leva um barril de 40 goles na carga (não ocupa pilha), enchido na partida pelos que carregam. O grupo da carroça bebe dele antes dos cantis.
10. **Expedição** (H2-6): as provisões passam a mostrar comida e água; o cartógrafo não parte sem um cantil por pessoa ("faltam 2 cantis").
11. **Posto**: o cursor do marco diz a distância da água mais perto ("água a 30 blocos", em terracota sem nenhuma a 64). A regra de H2-1 vale para a sede: abaixo de 15% e sem água consigo, o morador volta andando.

### Água no resto do mundo

12. **Seca** (H2-5): na seca, Sede ×1,25; o poço já leva 12 s; arroio fraco pode secar e sair da lista. A represa e o barril passam a valer como reserva.
13. **Frio** (H4-3): margem com gelo não serve. Barril a até 5 blocos de fogo aceso aceita gelo: 1 gelo = 5 goles. No frio de base, grupo com a tenda armada e lenha derrete neve: 1 gole por pessoa por hora.
14. **Calor** (H4-6): no quente do vulcão, Sede ×2 (×1,5 com o traje de salamandra).
15. **Pântano** (pergunta 4): poça e rio contaminados só entram na lista sem outra água a até 60 blocos; cada gole ali dá Miasma +10 (H4-4).

### Fome e sede que matam

16. Com **Comida ou Sede a zero**, a vida cai pela tabela, **até o fim**. A exaustão sozinha continua como hoje (até 0,05, nunca mata).
17. **Desfalecido** (pergunta 5): com a vida abaixo da linha da tabela, deita onde está (ou na cama a até 10 blocos), larga a carga e não faz nada. O curandeiro, ou qualquer morador livre, leva 1 comida e 1 gole (do barril, do cantil ou um balde) até ele, como na febre (3 s). Comida e Sede acima de zero, a vida volta a subir e ele levanta acima de 0,35. Aviso com pausa: "X desfaleceu de sede".
18. A zero, morre; o diário e o livro da vila dizem "morreu de fome" ou "morreu de sede".
19. **Na estrada**: o desfalecido é carregado pelo grupo (passo ×0,8); morre no grupo se a água ou a comida não vierem. O corpo é o de EXTRA-6.
20. **Crianças** (pergunta 6): a mesma regra, com Comida, Sede e a perda de vida caindo na metade da velocidade.

## Números (`ThirstRules`, `VillagerRules`; todos de teste)

| Nome | Leve (recomendada) | Dura | O que é |
| --- | --- | --- | --- |
| `DrinkPerDay` | 1,5 | 2,0 | Quanto a Sede cai por dia acordado (dormindo, metade) |
| `ThirstyBelow` | 0,35 | 0,35 | Vai beber fora das refeições |
| `ParchedHurtPerDay` | 0,35 | 0,6 | Vida perdida por dia com a Sede a zero |
| `StarvedHurtPerDay` | 0,25 | 0,4 | Vida perdida por dia com a Comida a zero (soma com a sede) |
| `FaintBelow` | 0,15 | 0,10 | Desfalece com a vida abaixo disso |
| `WeakBelow` | 0,35 | 0,5 | Fraco: trabalho ×0,6 (hoje 0,35) |
| Do último gole à morte, só sede | ~3,5 dias | ~2,2 dias | Com a vida cheia |
| Da última refeição à morte, só fome | ~5 dias | ~3,4 dias | Com a vida cheia |
| `DroughtThirst`, `HeatThirst` | ×1,25, ×2 | ×1,25, ×2 | Na seca; no quente do vulcão |
| `BarrelSips`, `BucketSips` | 20, 5 | 20, 5 | Barril de água; um balde |
| `SkinSips`, `SipFill` | 4, 0,5 | 4, 0,5 | Cantil; quanto um gole enche |
| `CartSips` | 40 | 40 | Barril da carroça |
| `DrinkSeconds` | 4 / 6 (12) / 2 | igual | Margem / poço (seca) / barril |
| `DirtyReach`, `DirtyMiasma` | 60, +10 | 60, +10 | Água contaminada |
| `PointsRefresh` | 1 h de jogo, 256 células por quadro | igual | Lista de pontos de água |

**O que cada uma faz ao começo do jogo.** Leve: nos primeiros 10 dias a sede é só caminho até o rio (o berço tem rio a até 200 blocos do centro, BASE-4); o barril é conforto, e a fome só mata se a comida acabar por inteiro por quase uma semana. O primeiro teste é o primeiro inverno (dias 19 a 24). Dura: o estandarte longe da água pede barril ou poço na primeira semana; a primeira expedição precisa de cantis; um inverno sem estoque mata no terceiro dia. **Recomendação: Leve, com o seletor (pergunta 2)**: ele joga early e mid game primeiro, e a Dura castiga erro de logística antes de a vila ter carroça e poço.

## O que o jogador vê e faz

- Ficha do aldeão (`ficha-agora`): a barra de Sede ao lado da de Comida; "desfalecido" como estado em uma palavra.
- Pensamentos "Com sede" e "Sedento" com o valor, como os outros.
- Colocar › Criação: o barril de água ao lado do poço, com o custo.
- Aba Travando (H3-5): "N com sede em [lugar]", "Sem água a menos de 40 blocos de [lugar]", "X desfalecido" (grave), "Barril vazio em [lugar]".
- Ficha do grupo (a de EXTRA-4): água levada e trecho seco mais longo; provisões da expedição com comida e água.
- Componentes do guia: barra da ficha, linha de custo, faixa de estado, aviso com pausa. Sem tela nova.

## Casos de borda

- **Save no meio**: Sede de cada um, desfalecido, goles de cada cantil, de cada barril e da carroça, as células de água da rota de cada grupo. A lista de pontos não vai: refaz-se na primeira hora.
- **Cativo na jaula orc**: não passa sede nem fome; quem mata é o prazo de resgate de H1-1.
- **Febre**: quem leva comida à cama leva também o gole.
- **Mar**: nunca serve. Vila só no litoral sem rio: poço.
- **Cidade com prefeito**: a decisão 3 de H3-1 (comida) fica; o prefeito não põe barril (só constrói casas), e a aba Travando avisa.
- **Lava ou obsidiana onde havia água**: a margem sai da lista na hora seguinte.
- **Racionamento** (decreto H3-3): continua 25% menos comida por refeição; com fome que mata, o Travando conta os dias de comida.
- **Dificuldade**: o rigor é independente dela (pergunta 2, a). Pacífico com Dura vale: sem orcs, a fome e a sede ainda matam.

## O que NÃO entra

- Sede dos animais (EXTRA-1 deixou de fora), água salobra tratada, ferver água, cisterna de chuva, encanamento, aqueduto, vinho e cerveja, qualidade da água além de limpa e contaminada.
- Prefeito que planeja poço ou barril; regra "Regras dele" própria para a sede (usa a de comer).

## Critérios de aceite

1. Um aldeão sem nada para fazer bebe depois de cada refeição, no ponto de água mais perto de onde comeu; com barril a 3 blocos da mesa, bebe nele.
2. A Sede cai 1,5 por dia acordado e 0,75 dormindo (Leve); 2,0 e 1,0 (Dura).
3. Carregadores mantêm o barril cheio com baldes do poço ou do rio; 1 balde = 5 goles.
4. Margem de mar, de lava, com gelo ou contaminada não entra na lista de pontos (contaminada só sem outra a 60 blocos).
5. Com Sede a zero e vida cheia, um aldeão desfalece em cerca de 2,4 dias e morre em cerca de 2,9 (Leve); com alguém levando água ao desfalecido, ele levanta.
6. Exausto sem fome nem sede nunca passa de 0,05 de vida para baixo.
7. Grupo a pé numa rota de 600 blocos que cruza um rio: enche os cantis no rio; a ficha mostra o trecho seco mais longo antes de partir.
8. Carroça parte com 40 goles; o grupo dela bebe do barril antes dos cantis.
9. Na seca, a Sede cai 25% mais rápido; arroio que secou sai da lista na hora seguinte.
10. No frio de base, barril perto do fogo enche com gelo (1 gelo = 5 goles).
11. Cada gole de água contaminada soma 10 de Miasma.
12. Criança desfalece no dobro do tempo do adulto.
13. Ida e volta no save: desfalecido com alguém levando água; grupo na estrada com cantis pela metade; barril meio cheio.
14. Com 100 aldeões, a sede custa menos de 0,1 ms por quadro em média; a lista de pontos nunca passa de 256 células num quadro.

Roteiro manual (20 min): começar longe do rio e ver o caminho até a água; pôr barril junto das mesas e ver os carregadores enchê-lo; mandar uma expedição com cantis; deixar acabar a comida de um posto e ver o desfalecido receber comida; na Dura, ver o aviso de morte iminente no Travando.

## Dependências e ordem

- BASE-2, BASE-3, H2-1, H2-5, H2-6, H4-3, H4-4, H4-6: no jogo. EXTRA-4 (ficha do grupo) e EXTRA-6 (corpo, livro, o mesmo seletor) conversam com esta.
- Ordem sugerida entre as cinco: EXTRA-4, EXTRA-7, EXTRA-8, **EXTRA-5**, EXTRA-6. A sede vem depois das três pequenas e de um teste do Felipe com a Leve.
- Arte (aprovar antes): barril de água (peça), cantil (item e no cinto), pose de beber agachado na margem e de caneca no barril, deitado desfalecido (o caído de hoje serve). Ícones da Sede, "Com sede" e "Sedento" (36 × 36). Provisório: um baú de madeira no lugar do barril, a pose de comer, o ícone de gota de Colocar.

## Custo

**G**: necessidade nova, uma peça e um item, a lista de pontos, a água na rota da viagem e a morte por fome e sede com o desfalecido.
