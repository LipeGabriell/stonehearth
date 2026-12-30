# EXTRA-11 · Clãs orcs, senhores da guerra e o Salão dos Sete

O Felipe aprovou a direção entre 20 e 26/12 (`CLAS-ORCS-direcao.md`, na pasta principal, e `DECISOES-ARTE.md`, seção "Clãs orcs"). Esta especificação transforma aquilo em regras que dá para programar. Nada daqui está implementado.

Lido sobre `feat/horizontes-h3` em `e348441e` e sobre o ramo da geração nova (`worktree-agent-a37f060724977c334`). Nada foi rodado no Unity. **Todo número é de teste**, a não ser quando o texto diz que é o de hoje.

---

## 1. Decidido pelo Felipe em 26/12

Ele aprovou as seis recomendações ("Pode seguir").

| # | Pergunta | Decisão | Vale |
| --- | --- | --- | --- |
| 1 | Quantos clãs moram no mundo ao mesmo tempo? | 3 no Pequeno, 4 no Médio e 5 no Grande. Os que ficaram de fora chegam depois, um por vez, quando um clã cai. Assim os sete senhores aparecem numa partida longa e o Salão dos Sete é possível em qualquer mundo. | Sim. |
| 2 | Derrubar o orc da flâmula (o capitão) abala o bando? | Sim: os orcs a até 12 blocos batem 25% mais fraco por 20 segundos, uma vez por luta. | Sim. |
| 3 | A Maré Negra vem de barco? | Ainda não: ela mora na costa e ataca a pé, pelas margens e estradas. Barco pede uma especificação própria, porque nada no jogo navega. | Sim. |
| 4 | Quem pode tomar o estandarte da vila? | O líder do ataque, de capitão para cima, e só um por ataque. No começo o líder é o capitão do acampamento perto da vila, com a força do chefe de hoje. | Sim. |
| 5 | O que o Salão dos Sete dá, com as sete peças expostas juntas? | Humor +6 para todos, 300 pontos no nível da vila, viajantes duas vezes mais frequentes e lutadores que aprendem 25% mais rápido. Nada que feche a vila aos ataques. | Sim. |
| 6 | Os nomes dos senhores podem ser estes? Ira: Gorrak. Inveja: Ishka. Soberba: Hadrak. Gula: Brumgar. Luxúria: Selith. Avareza: Tarkun. Preguiça: Dromo. | Sim. São nomes inventados, iguais em todo mundo. | Sim. |

**Também em 26/12, dele:** o acampamento de frente fica mais longe da vila. Passa de uns 74 blocos do estandarte para uns 170, nunca menos de 150 (número dele), com os prazos e as patrulhas acertados para a caminhada maior. Entra com o lote 1.

---

## 2. Resumo

Hoje existe um acampamento orc sem dono. Ele passa a ser de um **clã**, e o clã tem casa, líderes, suprimento, vizinhos e inimigos.

- O acampamento perto da vila continua como é nos primeiros dias, com os mesmos números. O que muda é que ele tem cor, emblema e um povo atrás dele.
- Conforme a vila cresce, a **notoriedade** sobe e quem vem atacar melhora: de saqueadores até exércitos com um senhor da guerra.
- Os acampamentos crescem com o que roubam, em quatro tamanhos. Queimar depósito e tomar carga atrasa.
- Os clãs brigam entre si. A luta deixa saque no chão, esvazia acampamentos e muda quem é o vizinho da vila.
- Cada clã tem um **senhor da guerra** único, com um jeito de ser vencido. Morto, ele não volta e deixa uma **peça lendária**.
- A peça tem poder e preço. Uma pessoa a usa, um pedestal a expõe, ou um orc a rouba.

### Palavras usadas aqui

| Palavra | O que é |
| --- | --- |
| **Clã** | Um dos sete povos. Tem lar, acampamentos, líderes e relação com os outros clãs. |
| **Lar** | O acampamento principal do clã, no bioma dele. Só o lar vira cidadela. |
| **Acampamento de frente** | O único acampamento a menos de 230 blocos do estandarte, a uns 170 dele (26/12). É o de H1-1. |
| **Ponto de ronda** | O lugar do caminho até a vila, a 74 blocos do estandarte, de onde a patrulha do acampamento de frente anda. Posto a até 120, estrada a até 80 e vizinho a até 250 contam dele ou do acampamento, o que for mais perto. |
| **Patente** | Batedor, guerreiro, veterano, elite, capitão, chefe de guerra, senhor da guerra. Dá porte, vida e experiência. |
| **Classe** | Dá arma e comportamento. Um arqueiro pode ser guerreiro ou veterano. |
| **Líder** | O orc de maior patente do acampamento, de capitão para cima. |
| **Notoriedade** | Quanto a vila chama atenção, de 0 a 100. |

---

## 3. O que existe hoje

| O que | Onde | O que supõe |
| --- | --- | --- |
| O acampamento é um componente só, na entidade da colônia | `OrcCamp`, `Defense.cs:38`; `OrcCamps.Has`, `OrcCamps.cs:169` | Um por mundo |
| Números: guerreiros 4 a 8, suprimento e alerta de 0 a 100 | `CampRules`, `OrcCamps.cs:11` | |
| Vida do acampamento, reunião e partida do bando | `CampLife`, `Gather`, `Depart`, `FollowBand`, `Defense.cs:831`, `929`, `1018`, `1064` | Um bando por vez |
| Tamanho do bando: `1 + bandos / 2`, até 6 (9 no Desafiador) | `Combat.Strength`, `Defense.cs:412` | O comentário diz que o crescimento da vila não aumenta o perigo |
| Papéis: comum, escalador, sequestrador, escavador, nessa ordem | `BandKind`, `Defense.cs:991`; `RaiderKind`, `Defense.cs:90` | Sem patente |
| O chefe vai a cada terceiro bando e só ele toma o estandarte | `ChiefEvery`, `OrcCamps.cs:42`; `TakeBanner`, `Defense.cs:2042`; `Banners.Chief`, `BannerLoss.cs:142` | "Nunca há mais de um" |
| Estruturas (totem, fogueira, tenda, depósito, jaula) sem dono | `CampStructure`, `OrcCamps.cs:115`; `OrcCamps.Structure`, `:208` | A primeira que achar é a certa |
| Saque item por item e cativo na jaula | `CampLoot`, `OrcCamps.cs:141`; `OrcCamps.Enter`, `:290`; `Captive`, `Defense.cs:158` | Um depósito, uma jaula |
| Escolha do lugar, sempre com caminho a pé até a vila | `RaidSystem.FindSite`, `CampSites.cs:58`; anel de 170 blocos (74 no mundo de teste) | |
| Acampamento destruído volta em 12 a 18 dias | `Refound`, `Defense.cs:800`; `CampAssaults.Destroy`, `CampAssault.cs:403` | |
| Patrulha e batedor | `PatrolRules`, `OrcPatrols.cs:13` | Uma patrulha |
| Bando de estrada e trecho conhecido | `CampRules`, `Ambushes.cs:13`; `RoadBandLife`, `RoadBands.cs:26` | |
| Bando ao posto e guarnição | `GatherForPost`, `OutpostRaidOrcs.cs:51`; `CampRules`, `OutpostRaids.cs:13` | |
| Ataque a vila vizinha | `TownRaids.Daily` e `Start`, `TownRaids.cs:82` e `121` | Sai do acampamento único |
| Clã que migra e o segundo acampamento, só com números, guardas e totem | `MigrationState` e `ClanCamp`, `Migration.cs:16` e `68`; `HoldsMainBand`, `:146` | No máximo dois |
| Todo grupo orc é aliado de todo grupo orc | `TravelRules.Enemies`, `Travel.cs:210` | |
| Pedágio, resgate e tributo | `Defense.PayToll`, `Defense.cs:540`; `PayRansom`, `:688`; `StanceActions.cs:46` | Um acampamento só |
| O cerco: nenhuma construção segura um bando para sempre | `Siege.cs`, `RaidSystem.Besiege`, `:426` | |
| Autoria e qualidade de cada peça, com quem quer que esteja com ela | `Piece` e `Pieces`, `Pieces.cs:169` e `198` | |
| Roupa e arma em campos sim ou não | `Equipment`, `Defense.cs:221` | Seis espaços vêm com BASE-6, fase Q1 |
| Relíquia no pedestal: 30 pontos de nível, humor +3 | `RelicShown`, `DeepCaveSystem.cs:117`; `CaveRules`, `DeepCaves.cs:56` | Cinco aparências, outro sistema |
| Fichas de combate: base pronta, com camadas de vida, ataque, defesa, porte e golpes | `CombatSheets.cs:202` | Nenhum orc migrou ainda |

A lista do que supõe um clã só já está em `MECANICAS.md` ("O que ainda supõe acampamento ou facção orc únicos") e em `LACUNAS.md` (M-059, M-060, M-062, D-008, D-009, D-012, D-013, D-029). Os lotes 1 e 2 fecham todas, menos a D-009, que depende da F-022.

---

## 4. Os clãs no mundo

### 4.1 Quantos e quais

| | Pequeno | Médio | Grande | Mundo de teste, sem planta |
| --- | ---: | ---: | ---: | ---: |
| Clãs de pé ao mesmo tempo | 3 | 4 | 5 | 1 (Presa Rubra) |
| Acampamentos no mundo, no máximo | 5 | 7 | 9 | 1 |
| Acampamentos por clã, no máximo | 3 | 3 | 3 | 1 |

1. Os clãs saem da semente do mundo, por sorteio próprio (`Rolls`), sem mexer no gerador de outro sistema.
2. Entra no sorteio o clã que tem no mundo um lugar válido para o lar (4.2). Pelo menos um dos sorteados é de terra temperada ou de serra, para o acampamento de frente fazer sentido perto do berço.
3. No mundo de teste existe um clã só, com o acampamento de hoje e os números de hoje. Os testes de H1 continuam valendo ali.
4. No **Pacífico** não existe clã nem acampamento, como hoje (`RaidSystem.OnUpdate`, `Defense.cs:762`). Por isso também não há senhor nem peça lendária.

### 4.2 Onde cada um mora

| Clã | Pecado e senhor | Terra do lar | Segunda opção | Aparência |
| --- | --- | --- | --- | --- |
| **Presa Rubra** | Ira, Gorrak | Campo e colina temperados, abertos | Borda da serra | Vermelho, presas |
| **Olho da Mata** | Inveja, Ishka | Mata fechada temperada, fora da floresta ancestral | Vale com árvores perto de rio | Verde-azulado, olho |
| **Sol Partido** | Soberba, Hadrak | Deserto | Planalto seco | Ocre e bronze, sol partido |
| **Lobo Branco** | Gula, Brumgar | Encosta baixa de bioma Frio | Serra acima da altura 56 | Peles brancas e azul, lobo |
| **Lua Oca** | Luxúria, Selith | Beira do pântano, a 60 blocos ou mais de onde a mancha chega | Baixada úmida | Roxo, lua crescente |
| **Maré Negra** | Avareza, Tarkun | Costa ou foz de rio | Margem de lago ou rio largo | Azul-escuro e turquesa, onda |
| **Pedra Fendida** | Preguiça, Dromo | Serra rochosa | Encosta com rocha à mostra | Laranja e cobre, pedra rachada |

**Lugar válido para o lar:**

- a 350 blocos ou mais do estandarte, fora do berço, e a 150 ou mais do acampamento de frente do mesmo clã;
- a 120 blocos ou mais de vila vizinha e 250 de outro lar;
- fora da floresta ancestral, do pântano e da mancha, e a 30 blocos ou mais da borda do território do dragão (a folga que `Migration.Choose` já usa);
- chão seco, com 24 × 24 blocos de desnível até 4;
- com caminho a pé até o estandarte, em degraus de 2. A conta é a mancha única que já existe (`TravelSystem.FloodLater` e `Reaches`, `WalkFlood.cs:91` e `118`), feita uma vez e usada para os sete.

**Quando falta a terra do clã:** primeiro vale a segunda opção. Sem ela, o clã fica fora do sorteio e só pode chegar por migração, indo para o lugar válido mais parecido. Se sobrarem menos clãs do que a tabela pede, o mundo fica com menos, no mínimo 1.

**Geração nova:** a tabela de garantias dela já dá a todo mundo deserto, frio, pântano, costa e mata, e 90% da terra ao alcance a pé, então a falta deve ser rara. `WorldGuarantees` ganha uma linha: "lugar para o lar de clã: 5 terras diferentes". Os contornos vêm de `PlaceShape`, e não do raio. Em ilha e arquipélago, lugar sem caminho a pé não serve.

### 4.3 O começo de cada mundo

- Cada clã nasce com o lar no tamanho **estabelecido**, 10 guerreiros e suprimento 75.
- O clã cujo lar tem a caminhada mais curta até o estandarte recebe também o **acampamento de frente**, no lugar que `FindSite` escolhe hoje, pequeno, com 4 guerreiros, suprimento 60 e alerta 40.
- Existe **um acampamento de frente por vez**. Nenhum outro acampamento nasce a menos de 230 blocos do estandarte.
- Ir cedo ao lar de um clã é possível. Lá há veteranos desde o primeiro dia.

### 4.4 O que o jogador sabe

Cada clã tem um estado de conhecimento, que só sobe.

| Estado | Como se chega | O que aparece |
| --- | --- | --- |
| **Desconhecido** | começo | "Orcs", sem cor de clã no mapa |
| **Visto** | um morador vê um orc do clã, um pano dele num rastro ou um campo de batalha; vizinho amigo (relação 0,35 ou mais) conta | nome, cor e emblema |
| **Localizado** | um morador vê o acampamento a até 22 blocos (regra de hoje), o cartógrafo passa pela região, um cativo volta de lá, ou um vizinho amigo a até 300 blocos dele aponta | o acampamento no mapa, o tamanho e o último número visto |
| **Estudado** | localizado, mais 3 lutas vencidas contra o clã ou 1 cativo solto do lar dele | líder, o que o clã costuma querer, guerras em curso e o senhor com a abertura dele |

- A cor do pano deixado nos rastros (H1-2) é a do clã.
- O Olho da Mata esconde a fumaça: a coluna só se vê a até 40 blocos.
- Vizinho conta um fato por visita do mascate, no máximo um a cada 5 dias.

---

## 5. O acampamento

### 5.1 Os quatro tamanhos

| | Pequeno | Estabelecido | Fortaleza | Cidadela |
| --- | --- | --- | --- | --- |
| Guerreiros, no máximo | 8 | 14 | 22 | 30 |
| Suprimento, no máximo | 100 | 150 | 220 | 300 |
| Um guerreiro novo a cada | 2 dias | 1,5 dia | 1,25 dia | 1 dia |
| Suprimento que pede para ganhar um guerreiro (cada um custa 10) | 50 | 60 | 88 | 120 |
| Entrada por dia sem saque | a caça da patrulha: 6 | 7 | 9 | 11 |
| Gasto por dia | 0 | 1 a cada 5 guerreiros | igual | igual |
| Líder | 1 capitão | 1 capitão | 1 chefe de guerra e 2 capitães | 1 senhor, 1 chefe e 3 capitães |
| Patentes dos outros | guerreiros | 1 em 4 veterano | 1 em 3 veterano, 1 em 6 elite | 1 em 3 veterano, 1 em 4 elite |
| Jaula cabe | 2 | 4 | 6 | 8 |
| Resgate por pessoa | 90 moedas (hoje) | 110 | 140 | 180 |
| Raio em volta do totem | 8 | 12 | 18 | 24 |
| Cerca | nenhuma | paliçada com 2 aberturas de 3 blocos | paliçada com 2 portões e 2 torres | muro com 2 portões e 4 torres |
| Tendas | 1 para cada 2 guerreiros, até 4 | até 7 | até 9 | até 12 |

O líder não conta nos guerreiros, como hoje. Os capitães a mais contam.

**Cresce** quando, por 3 dias seguidos, tem o número de guerreiros no máximo ou um a menos e o suprimento em 80% do máximo. A obra gasta 60% do suprimento máximo e dura 2, 3 e 4 dias. Durante a obra não sai bando com líder. A cidadela só existe no lar, com o senhor vivo.

**Encolhe** um tamanho quando fica 5 dias seguidos com menos de um quarto dos guerreiros, ou quando o depósito queima duas vezes em 10 dias. A cerca vira ruína e o suprimento que não cabe se perde.

**Limite do acampamento de frente**, para o começo ficar jogável: pequeno até a fase 2, estabelecido nas fases 3 e 4, fortaleza a partir da 5 (seção 6).

**No papel** (conta dia a dia feita fora do jogo): um lar que ninguém incomoda vira fortaleza entre os dias 20 e 25 e cidadela entre os dias 62 e 74. Saquear vizinho adianta, perder gente atrasa.

### 5.2 O que o jogador faz lá

Vale H1-3, com estas somas:

- **Cerca:** pelas aberturas se entra andando. Um lutador força o portão em 20 s, o tempo que os orcs levam no portão da vila. Com dois ou mais, 12 s. Trecho de paliçada cai com 20 s de trabalho.
- **Torre:** um arqueiro em cima, com o alcance extra de altura que já existe. Lutador a derruba em 20 s.
- **Objetivo novo:** Recuperar a peça lendária (5 s no depósito), quando houver uma lá.
- **Totem:** 30 s no pequeno, 45, 60 e 90 s nos outros, sempre com o líder morto ou fora.
- **Queimar o depósito** tira metade do suprimento máximo do tamanho (50 no pequeno, como hoje).
- Continua um grupo de ataque por vez. O grupo leva até 15.
- Orcs do mesmo clã a até 200 blocos mandam metade dos guerreiros quando a luta começa. Eles vêm andando.

### 5.3 De acampamento único para vários, sem quebrar H1

1. `OrcCamp` sai da colônia e vira componente de uma **entidade de acampamento**, com `Clan`, `Tier` e `CampId` (número crescente, salvo). `CampLoot`, `CampNotice`, `OrcRoadKnown` e `RaidWarning` vão junto.
2. `CampStructure`, `Raider`, `Captive`, `OrcPatrol`, `OrcScout`, `RoadBand`, `PostRaider`, `OrcGarrison` e `TownRaider` ganham `CampId`. `OrcCamps.Fallen` tira o guerreiro do acampamento do orc que morreu.
3. `OrcCamps.Has` passa a responder pelo acampamento de frente. Quem quer outro pergunta por `CampId`. Assim as telas e os testes de hoje continuam funcionando no lote 1.
4. `ClanCamp` de `Migration.cs` deixa de existir. O clã que migra cria um acampamento comum.

---

## 6. Notoriedade e fases

### 6.1 A fórmula

`Notoriedade = gente + riqueza + território + força + vitórias`, de 0 a 100, refeita uma vez por dia.

| Parcela | Conta | Máximo |
| --- | --- | ---: |
| **Gente** | 0,5 por morador de todos os lugares do jogador | 30 |
| **Riqueza** | 1 a cada 300 de valor no estoque e no tesouro | 20 |
| **Território** | 3 por posto, 6 por cidade | 15 |
| **Força** | 1 por lutador de ofício, 0,5 por miliciano com arma, 1,5 por máquina de cerco pronta | 15 |
| **Vitórias** | 1 por bando vencido, 3 por acampamento destruído, 4 por chefe de guerra, 10 por senhor | 20 |

Bando vencido é o que perdeu metade ou foi embora sem levar nada. Cada peça lendária exposta soma 2 à riqueza, dentro do máximo.

### 6.2 As seis fases

| Fase | Notoriedade | Quem pode vir | Classes que entram |
| --- | ---: | --- | --- |
| 1. Acampamento inicial | 0 | batedores e guerreiros; o capitão a cada terceiro bando | saqueador |
| 2. Povoado | 10 | os mesmos | capturador |
| 3. Vila estabelecida | 25 | veteranos | escalador, escavador, lanceiro, arqueiro, porta-escudo |
| 4. Vila fortificada | 42 | capitães e elite | demolidor, berserker, tamborileiro, mestre de feras |
| 5. Cidade próspera | 60 | chefes de guerra | feiticeiro rúnico |
| 6. Capital regional | 78 | senhores da guerra e exércitos | todas |

- A **classe de casa** do clã (8.4) entra uma fase antes.
- A fase sobe **uma por vez**, com 5 dias ou mais entre uma e outra. Uma vila que cresce depressa ainda tem cinco dias para se acostumar com cada novidade.
- A fase desce quando a notoriedade fica 5 pontos abaixo do limite dela por 3 dias.
- **O que vem é o menor entre a fase e o que o acampamento tem.** Uma vila famosa ao lado de um acampamento pequeno recebe guerreiros. Quem vai cedo a uma cidadela encontra o que mora nela.
- A dificuldade muda números e prazos, e não a força do golpe, como já decidido na BASE-5.

| Exemplo de vila | Conta | Fase |
| --- | --- | --- |
| 6 moradores, estoque de 300 | 3 + 1 | 1 |
| 12 moradores, 900, 2 guardas, 2 vitórias | 6 + 3 + 2 + 2 = 13 | 2 |
| 25 moradores, 2 400, 1 posto, 4 lutadores, 4 milicianos, 1 máquina, 6 vitórias | 12,5 + 8 + 3 + 7,5 + 6 = 37 | 3 |
| 35 moradores, 3 300, 2 postos, 6 e 6, 1 máquina, 8 vitórias | 17,5 + 11 + 6 + 10,5 + 8 = 53 | 4 |
| 45 moradores, 4 500, 2 postos, 8 e 8, 2 máquinas, 11 vitórias | 22,5 + 15 + 6 + 15 + 11 = 69,5 | 5 |
| 60 moradores, 6 000, 2 postos e 1 cidade, 10 e 10, 3 máquinas, 17 vitórias | 30 + 20 + 12 + 15 + 17 = 94 | 6 |

### 6.3 O tamanho do bando

- **Fases 1 e 2:** a conta de hoje (`Combat.Strength`), sem mudança, sempre com dois guerreiros de guarda no acampamento.
- **Da fase 3 em diante:** o bando tem um **orçamento** e gasta com quem existe no acampamento.

| | Fase 3 | Fase 4 | Fase 5 | Fase 6 |
| --- | ---: | ---: | ---: | ---: |
| Orçamento | 9 | 14 | 22 | 34 |
| Cabeças, no máximo | 8 | 12 | 16 | 24 |

| Custo | Batedor ou lobo | Guerreiro | Veterano | Elite | Capitão | Chefe | Senhor | Classe das fases 4 e 5 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| Pontos | 0,5 | 1 | 1,5 | 2,5 | 4 | 7 | 14 | +0,5 |

No Desafiador o orçamento e as cabeças são ×1,4, até 30 cabeças. Bando com 9 orcs ou mais leva pelo menos um que abre muro (escavador ou demolidor), para nenhuma muralha parar o ataque por acaso.

### 6.4 O que o clã quer

Cada bando sai com um motivo, dito no aviso quando o clã já foi estudado. O motivo sai de um sorteio por contador, com os pesos do clã.

| Motivo | O que o bando faz | Termina quando |
| --- | --- | --- |
| **Saque** | vai às pilhas de mais valor | cada um leva uma carga |
| **Cativos** | os capturadores vão atrás de quem está sozinho ou caído | a jaula enche ou metade cai |
| **Comida** | vai à comida e ao rebanho | igual ao saque |
| **Estandarte** | o líder vai ao estandarte, os outros seguram os defensores (H1-4) | tomado, ou o líder cai |
| **Derrubar** | demolidores e máquinas vão a portões, torres e máquinas de cerco | três peças quebradas ou metade cai |
| **Peça lendária** | vai a quem a usa, ao pedestal ou ao depósito | pega ou metade cai |

O motivo Estandarte segue uma regra própria no lugar da frequência fixa do chefe:

- nas fases 1 e 2, vale no terceiro bando, no sexto e assim por diante, como hoje;
- da fase 3 em diante, vale no máximo num bando a cada dois e no mínimo num a cada quatro do mesmo clã;
- exige líder vivo no acampamento de onde o bando sai.

---

## 7. Quem ataca e quantos ao mesmo tempo

### 7.1 A agenda de ameaças

Um lugar só (`ThreatAgenda`, na colônia) dá licença para sair. Quem não tem licença espera pronto.

**Ataque grande** é o que vai à vila ou a uma cidade. **Ataque pequeno** é o que vai a posto, carroça, cratera ou vila vizinha.

1. **Um ataque grande por vez no mundo**, de qualquer origem.
2. **Dois ataques pequenos** contra coisas do jogador ao mesmo tempo, no máximo um por clã. Nas fases 1 e 2 vale a regra de hoje: um bando fora por vez, grande ou pequeno.
3. Ataque de orc a vila vizinha não ocupa vaga, e cada vila só sofre um por vez.
4. Entre o fim de um ataque grande e a partida do seguinte passam pelo menos os dias da tabela. A vaga só abre quando o último invasor voltou, morreu ou foi embora.

| | Fases 1 a 3 | Fase 4 | Fase 5 | Fase 6 |
| --- | ---: | ---: | ---: | ---: |
| Descanso depois de um ataque grande, Normal | 2 dias | 2,5 | 3 | 4 |
| No Desafiador | 1,5 dia | 1,75 | 2 | 3 |
| Aviso antes de chegar, sem contar vigia e Bastião | 6 h | 8 h | 10 h | 14 h |

5. O mesmo clã leva chefe de guerra no máximo uma vez a cada 5 dias. **Senhor da guerra vem no máximo uma vez a cada 20 dias**, contando todos os clãs, com aviso de 24 h.
6. Com dois clãs prontos, sai o de mais alerta. Empate: o que não ataca há mais tempo e, depois, o de número menor (27/12: com o alerta no máximo, todos empatam, e o mais perto atacaria sempre). Quem espera não perde suprimento nem alerta.

### 7.2 Quem pode mandar

| Quem ataca | Contra | Conta como | De onde e quando |
| --- | --- | --- | --- |
| Bando do acampamento de frente | vila, cidade, posto e estrada ao alcance | grande ou pequeno | sempre; alerta 75 para a vila, 50 a 74 para posto e estrada, como hoje |
| Bando de outro acampamento | vila ou cidade | grande | da fase 3, a até 600 blocos; da fase 5, de qualquer distância |
| O mesmo | posto a até 120 blocos dele, estrada a até 80 | pequeno | regras de H2-3 e H2-4, por acampamento |
| Exército (fase 6) | vila | um ataque grande só | até 3 colunas do mesmo clã, chegando por lados diferentes com até 30 minutos do jogo entre elas |
| Clã que migra | quem está no caminho, a até 40 blocos | não ocupa vaga | nenhum outro ataque grande parte enquanto ele passa a até 150 blocos de um lugar do jogador |
| Vila vizinha em guerra | o lugar do jogador mais perto dela | grande | o relógio dela é o de H3-2 (6 a 10 dias); sem vaga, espera pronta |
| Dragão | conforme a Ira (H4-6) | não espera ninguém | com o dragão atacando, bando que ainda não partiu fica no acampamento por mais 1 dia; o que já está na vila continua, e ele fere os dois lados |
| Dragão errante e erupção | regras de H4-7 | não ocupa vaga | nenhum ataque grande parte no dia em que o dragão errante dá o sopro ou a lava chega a até 100 blocos da vila |

O pior dia possível é, então, um ataque grande, dois pequenos e o dragão. Isso só acontece se o jogador tiver irritado o dragão.

### 7.3 Pedágio, resgate e tributo

- **Pedágio:** 60 moedas nas fases 1 a 3 (hoje), 120 na 4, 200 na 5. Na fase 6 e em ataque de senhor não se aceita.
- **Resgate:** pago ao acampamento onde a pessoa está, pelo preço do tamanho dele.
- **Tributo** da postura Pacífica: a ficha pede para qual acampamento localizado ele vai. Fecha a D-008.

---

## 8. Patentes e classes

### 8.1 Como o orc é montado

A classe é uma ficha de lutador que herda de `orc`. A patente e o clã são camadas. Uma peça lendária na mão de um capitão é a terceira camada, que é o máximo da BASE-5 (3.5). A BASE-5 (9.4) escreveu a classe como camada. Aqui ela vira ficha, porque cada classe tem alcance, passo e golpes próprios e porque sobra lugar para a peça.

### 8.2 As sete patentes

| Patente | Vida | Ataque | Defesa | Porte | Foge com | Reflexo (BASE-5, 3.15) | Extra |
| --- | ---: | ---: | ---: | ---: | --- | --- | --- |
| Batedor | ×0,75 | ×0,8 | +0 | 0,90 | 50% | Aprendiz | corre 10% mais |
| Guerreiro | ×1 | ×1 | +0 | 1,05 | 30% (hoje) | não esquiva | |
| Veterano | ×1,4 | ×1,15 | +0,5 | 1,15 | 20% | Praticante | |
| Elite | ×1,9 | ×1,35 | +1 | 1,25 | 10% | Experiente | |
| Capitão | ×2,5 | ×1,5 | +1 | 1,35 | nunca | Experiente | leva a flâmula |
| Chefe de guerra | ×4,2 | ×2 | +1,5 | 1,46 | nunca | Especialista | |
| Senhor da guerra | ficha própria | | | 1,65 | em casa, nunca | Especialista | |

Os portes são os aprovados. O capitão do acampamento pequeno é um saqueador e fica com 60 de vida, ataque 3 e defesa 2, que são **exatamente os números do chefe de hoje**. Com isso o líder do acampamento pequeno não muda de força.

**Conta de papel**, para um Guarda com espada de ferro (ataque 4,5) sozinho: guerreiro cai em 5 s, veterano em 9, elite em 15, capitão em 20, chefe em 39. A sentinela de pedra de hoje cai em 36 s, então chefe e sentinela ficam no mesmo patamar.

**O chefe de guerra** tem três golpes próprios, com a comparação que o Felipe aprovou: móvel e perigoso, fraco quando isolado.

| Golpe | Forma | Efeito | Aviso | Recarga | Quando |
| --- | --- | --- | ---: | ---: | --- |
| Investida | linha 10 × 2, avança | dano peso 2,5, empurra 3; ao bater em parede, atordoado 3 s | 2 s | 14 s | alvo de 4 a 10 blocos |
| Giro | círculo de raio 2,5 em volta dele | dano peso 2, empurra 1 | 1,5 s | 9 s | 2 inimigos ou mais a até 2,5 |
| Fúria | eu | ataque ×1,3 e recarga ×0,7 até o fim | | | uma vez, com 40% da vida |

```json
[
  { "id": "chefe.investida", "nome": "Investida", "quando": { "alvo_de": 4, "alvo_ate": 10 }, "aviso": { "segundos": 2 }, "recarga": 14, "prioridade": 2,
    "forma": { "tipo": "linha", "centro": "eu", "comprimento": 10, "largura": 2 },
    "movimento": { "tipo": "avanca-na-forma", "passo": 9, "ao_bater": { "estado": "atordoado", "segundos": 3 } },
    "efeitos": [ { "tipo": "dano", "peso": 2.5 }, { "tipo": "empurrar", "blocos": 3 } ] },
  { "id": "chefe.giro", "nome": "Giro", "quando": { "alvos_no_raio": { "n": 2, "raio": 2.5 } }, "aviso": { "segundos": 1.5 }, "recarga": 9, "prioridade": 1,
    "forma": { "tipo": "circulo", "centro": "eu", "raio": 2.5 },
    "efeitos": [ { "tipo": "dano", "peso": 2 }, { "tipo": "empurrar", "blocos": 1 } ] },
  { "id": "chefe.furia", "nome": "Fúria do chefe", "quando": { "vida_ate": 0.4 }, "recarga": 999,
    "forma": { "tipo": "eu" }, "efeitos": [ { "tipo": "estado", "estado": "furia-do-chefe", "segundos": 600 } ] }
]
```

**Isolado:** sem nenhum orc de pé a até 8 blocos, o chefe perde 1 de defesa.

**Flâmula:** quando o capitão cai, os orcs do bando a até 12 blocos ficam `abalado` por 20 s (ataque ×0,75). Uma vez por luta. A flâmula fica no chão e vira troféu de parede. Chefe e senhor que caem abalam a até 20 blocos por 30 s.

### 8.3 As doze classes

Números de guerreiro. A patente multiplica por cima.

| Classe | Vida | Ataque | Defesa | Alcance | Passo | O que faz |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Saqueador | 24 | 2 | 1 | 1,7 | 3,2 | vai à pilha, pega e foge com o cesto |
| Escalador | 24 | 2 | 1 | 1,7 | 3,4 | põe a escada quatro vezes mais rápido (hoje) |
| Escavador | 24 | 2 | 1 | 1,7 | 3,2 | abre muro quatro vezes mais rápido (hoje) |
| Capturador | 30 | 1,5 | 1,5 | 1,7 | 3,2 | carrega quem caiu (o sequestrador de hoje) |
| Lanceiro | 22 | 2 | 1 | 2,8 | 3,2 | bate de trás da linha |
| Demolidor | 30 | 2,5 | 1 | 1,7 | 2,8 | quebra porta, portão, cerca e máquina na metade do tempo; golpe em área |
| Arqueiro | 18 | 1,8 | 0,5 | 8 | 3,2 | atira de longe, ganha alcance com altura |
| Porta-escudo | 32 | 1,5 | 2,5 | 1,7 | 2,8 | cobre quem está logo atrás das flechas |
| Berserker | 28 | 2,5 | 0,5 | 1,7 | 3,4 | com metade da vida entra em fúria; não foge |
| Feiticeiro rúnico | 18 | 1,5 | 0,5 | 7 | 3,0 | cura e fortalece os orcs em volta |
| Tamborileiro | 22 | 1 | 1 | 1,7 | 3,0 | o tambor deixa o bando mais rápido e unido |
| Mestre de feras | 24 | 1,5 | 1 | 1,7 | 3,2 | comanda dois lobos de guerra pelo apito |

Todos batem em golpe contínuo, como hoje, menos o lanceiro, o demolidor, o arqueiro e o feiticeiro. Quando a BASE-5 trocar o golpe contínuo por golpes marcados, os orcs comuns acompanham.

**Fichas**, no formato da BASE-5. Os campos em negrito na tabela 8.5 ainda não existem no código. `orc.machadada`, `lobo.mordida` e a ficha `orc` nascem na migração da BASE-5 (fases 5 e 6), com os números de hoje.

```json
[
  { "id": "orc.saqueador", "base": "orc", "nome": "Saqueador", "vida": 24, "ataque": 2, "defesa": 1,
    "golpes": ["orc.machadada"], "saque": { "segundos": 2.5 } },
  { "id": "orc.escalador", "base": "orc", "nome": "Escalador", "vida": 24, "ataque": 2, "defesa": 1,
    "corpo": { "passo": 3.4 }, "golpes": ["orc.machadada"], "cerco": { "escada_x": 4 } },
  { "id": "orc.escavador", "base": "orc", "nome": "Escavador", "vida": 24, "ataque": 2, "defesa": 1,
    "golpes": ["orc.machadada"], "cerco": { "abrir_x": 4 } },
  { "id": "orc.capturador", "base": "orc", "nome": "Capturador", "vida": 30, "ataque": 1.5, "defesa": 1.5,
    "golpes": ["orc.machadada"], "saque": { "leva_gente": true } },
  { "id": "orc.lanceiro", "base": "orc", "nome": "Lanceiro", "vida": 22, "ataque": 2, "defesa": 1,
    "golpes": ["orc.estocada"],
    "definicoes": [
      { "id": "orc.estocada", "nome": "Estocada", "recarga": 1.5,
        "forma": { "tipo": "corpo-a-corpo", "alcance": 2.8 },
        "efeitos": [ { "tipo": "dano", "peso": 1.5 } ] } ] },
  { "id": "orc.demolidor", "base": "orc", "nome": "Demolidor", "vida": 30, "ataque": 2.5, "defesa": 1,
    "corpo": { "passo": 2.8 }, "golpes": ["orc.machadada", "orc.marretada"], "cerco": { "porta_x": 2, "peca_x": 2, "abrir_x": 2 },
    "definicoes": [
      { "id": "orc.marretada", "nome": "Marretada", "quando": { "alvo_ate": 2 }, "aviso": { "segundos": 1.5 }, "recarga": 10, "prioridade": 1,
        "forma": { "tipo": "circulo", "centro": "alvo", "raio": 1.5 },
        "efeitos": [ { "tipo": "dano", "peso": 2.5 }, { "tipo": "empurrar", "blocos": 1 } ] } ] },
  { "id": "orc.arqueiro", "base": "orc", "nome": "Arqueiro", "vida": 18, "ataque": 1.8, "defesa": 0.5,
    "golpes": ["orc.flecha"],
    "definicoes": [
      { "id": "orc.flecha", "nome": "Flecha", "quando": { "alvo_ate": 8 }, "recarga": 2,
        "forma": { "tipo": "projetil", "velocidade": 20, "raio": 0.6 },
        "efeitos": [ { "tipo": "dano", "peso": 2 } ] } ] },
  { "id": "orc.porta-escudo", "base": "orc", "nome": "Porta-escudo", "vida": 32, "ataque": 1.5, "defesa": 2.5,
    "corpo": { "passo": 2.8 }, "golpes": ["orc.machadada", "orc.escudada"], "cobre": { "blocos": 2 },
    "definicoes": [
      { "id": "orc.escudada", "nome": "Escudada", "quando": { "alvo_ate": 1.7 }, "recarga": 8, "prioridade": 1,
        "forma": { "tipo": "corpo-a-corpo" },
        "efeitos": [ { "tipo": "dano", "peso": 0.5 }, { "tipo": "empurrar", "blocos": 2 } ] } ] },
  { "id": "orc.berserker", "base": "orc", "nome": "Berserker", "vida": 28, "ataque": 2.5, "defesa": 0.5,
    "corpo": { "passo": 3.4 }, "golpes": ["orc.machadada"], "foge_em": 0,
    "fases": [ { "id": "furia", "gatilho": { "vida_ate": 0.5 }, "usa": "orc.furia" } ],
    "definicoes": [
      { "id": "orc.furia", "nome": "Fúria", "recarga": 999, "forma": { "tipo": "eu" },
        "efeitos": [ { "tipo": "estado", "estado": "furia", "segundos": 600 } ] } ] },
  { "id": "orc.feiticeiro-runico", "base": "orc", "nome": "Feiticeiro rúnico", "vida": 18, "ataque": 1.5, "defesa": 0.5,
    "corpo": { "passo": 3.0 }, "golpes": ["orc.faisca", "orc.runa-de-cura", "orc.runa-de-guarda"],
    "definicoes": [
      { "id": "orc.faisca", "nome": "Faísca", "quando": { "alvo_ate": 7 }, "recarga": 2.5,
        "forma": { "tipo": "projetil", "velocidade": 14, "raio": 0.6 },
        "efeitos": [ { "tipo": "dano", "peso": 2 } ] },
      { "id": "orc.runa-de-cura", "nome": "Runa de cura", "aviso": { "segundos": 2 }, "recarga": 16, "prioridade": 2,
        "forma": { "tipo": "circulo", "centro": "eu", "raio": 4 }, "acerta": { "quem": "aliados" },
        "efeitos": [ { "tipo": "curar", "fracao": 0.2 } ] },
      { "id": "orc.runa-de-guarda", "nome": "Runa de guarda", "aviso": { "segundos": 1.5 }, "recarga": 20, "prioridade": 1,
        "forma": { "tipo": "circulo", "centro": "eu", "raio": 4 }, "acerta": { "quem": "aliados" },
        "efeitos": [ { "tipo": "estado", "estado": "runa-de-guarda", "segundos": 8 } ] } ] },
  { "id": "orc.tamborileiro", "base": "orc", "nome": "Tamborileiro", "vida": 22, "ataque": 1, "defesa": 1,
    "corpo": { "passo": 3.0 }, "golpes": ["orc.machadada"],
    "aura": { "raio": 8, "quem": "aliados", "estado": "ritmo" } },
  { "id": "orc.mestre-de-feras", "base": "orc", "nome": "Mestre de feras", "vida": 24, "ataque": 1.5, "defesa": 1,
    "golpes": ["orc.machadada", "orc.apito"],
    "definicoes": [
      { "id": "orc.apito", "nome": "Apito", "quando": { "alvo_ate": 14 }, "aviso": { "segundos": 1 }, "recarga": 12, "prioridade": 1,
        "forma": { "tipo": "circulo", "centro": "eu", "raio": 14 }, "acerta": { "quem": "aliados", "so_ficha": "lobo-de-guerra" },
        "efeitos": [ { "tipo": "estado", "estado": "acirrado", "segundos": 8 } ] } ] },
  { "id": "lobo-de-guerra", "base": "lobo", "nome": "Lobo de guerra", "lado": "orcs", "vida": 14, "ataque": 1.8, "defesa": 0.5,
    "golpes": ["lobo.mordida"] }
]
```

```json
[
  { "id": "furia", "nome": "Em fúria", "segundos": 600, "ataque_x": 1.4, "passo_x": 1.2, "defesa": -0.5 },
  { "id": "furia-do-chefe", "nome": "Em fúria", "segundos": 600, "ataque_x": 1.3, "recarga_x": 0.7 },
  { "id": "ritmo", "nome": "No ritmo", "segundos": 2, "passo_x": 1.1, "medo_x": 0.5 },
  { "id": "runa-de-guarda", "nome": "Runa de guarda", "segundos": 8, "defesa": 1.5 },
  { "id": "acirrado", "nome": "Acirrado", "segundos": 8, "ataque_x": 1.25, "passo_x": 1.2 },
  { "id": "abalado", "nome": "Abalado", "segundos": 20, "ataque_x": 0.75 },
  { "id": "inspirado", "nome": "Inspirado", "segundos": 2, "ataque_x": 1.1, "medo_x": 0.5 },
  { "id": "furia-do-machado", "nome": "Fúria do machado", "segundos": 2, "ataque_x": 1.5, "defesa": -1 },
  { "id": "atordoado-e-exposto", "nome": "Atordoado", "segundos": 5, "parado": true, "defesa_x": 0 },
  { "id": "absorto", "nome": "Absorto", "segundos": 5, "parado": true, "defesa_x": 0 },
  { "id": "fascinado", "nome": "Fascinado", "segundos": 8, "vai_ao_foco": true, "acorda_ao_apanhar": true }
]
```

```json
[
  { "id": "patente.batedor", "nome": "Batedor", "vida_x": 0.75, "ataque_x": 0.8, "porte": 0.9, "passo_x": 1.1, "foge_em": 0.5, "reflexo": "aprendiz" },
  { "id": "patente.guerreiro", "nome": "Guerreiro", "porte": 1.05, "foge_em": 0.3 },
  { "id": "patente.veterano", "nome": "Veterano", "vida_x": 1.4, "ataque_x": 1.15, "defesa": 0.5, "porte": 1.15, "foge_em": 0.2, "reflexo": "praticante" },
  { "id": "patente.elite", "nome": "Elite", "vida_x": 1.9, "ataque_x": 1.35, "defesa": 1, "porte": 1.25, "foge_em": 0.1, "reflexo": "experiente" },
  { "id": "patente.capitao", "nome": "Capitão", "vida_x": 2.5, "ataque_x": 1.5, "defesa": 1, "porte": 1.35, "foge_em": 0, "reflexo": "experiente", "ao_cair": "abalar" },
  { "id": "patente.chefe", "nome": "Chefe de guerra", "vida_x": 4.2, "ataque_x": 2, "defesa": 1.5, "porte": 1.46, "foge_em": 0, "reflexo": "especialista", "ao_cair": "abalar",
    "golpes": ["chefe.investida", "chefe.giro", "chefe.furia"] },
  { "id": "patente.senhor", "nome": "Senhor da guerra", "porte": 1.65, "foge_em": 0, "reflexo": "especialista", "ao_cair": "abalar" }
]
```

Os lobos de guerra **andam com o bando** desde o acampamento e gastam orçamento. Por isso o mestre de feras não usa `invocar`: nenhum bicho aparece do nada. Mestre morto, os lobos dele fogem para a mata mais perto e entram na matilha de lá.

### 8.4 O jeito de cada clã

| Clã | Classe de casa | Camada | Motivos preferidos | Costume |
| --- | --- | --- | --- | --- |
| Presa Rubra | berserker, demolidor | ataque ×1,1 | Derrubar, Estandarte | vem de frente, pelo portão |
| Olho da Mata | arqueiro, mestre de feras, feiticeiro | passo ×1,05 | Cativos, Saque | embosca; rastros somem em meio dia |
| Sol Partido | lanceiro, porta-escudo, tamborileiro | defesa +0,25 | Estandarte | anda em formação; cresce de tamanho gastando 20% menos |
| Lobo Branco | mestre de feras, lanceiro | passo ×1,1; o frio não pesa | Comida | persegue quem está sozinho até 45 blocos |
| Lua Oca | feiticeiro rúnico | vida ×0,95; Miasma não pesa | Cativos | chega entre 22 h e 4 h; vai em curandeiros e feridos |
| Maré Negra | capturador, saqueador | cada um leva 2 cargas | Saque, Cativos | prefere carroças e postos |
| Pedra Fendida | escavador, demolidor | cerco ×1,25 | Derrubar | faz caminho por baixo do muro |

```json
[
  { "id": "cla.presa-rubra", "nome": "Presa Rubra", "ataque_x": 1.1 },
  { "id": "cla.olho-da-mata", "nome": "Olho da Mata", "passo_x": 1.05 },
  { "id": "cla.sol-partido", "nome": "Sol Partido", "defesa": 0.25 },
  { "id": "cla.lobo-branco", "nome": "Lobo Branco", "passo_x": 1.1, "imune": ["frio"] },
  { "id": "cla.lua-oca", "nome": "Lua Oca", "vida_x": 0.95, "imune": ["miasma"] },
  { "id": "cla.mare-negra", "nome": "Maré Negra", "saque": { "cargas": 2 } },
  { "id": "cla.pedra-fendida", "nome": "Pedra Fendida", "cerco": { "abrir_x": 1.25, "porta_x": 1.25, "peca_x": 1.25 } }
]
```

Pesos do motivo: preferido 3, outros 1, Peça lendária 4 quando o clã sabe onde há uma. O túnel da Pedra Fendida usa a regra do cerco que já cava degraus (`Siege.cs`), e o buraco fica no mundo.

A Lua Oca vai **em curandeiros e feridos** só da fase 5 em diante, e o aviso do ataque diz isso quando o clã foi estudado.

### 8.5 As peças da ficha que faltam

"Na BASE-5" quer dizer que a especificação já prevê e o código ainda não tem.

| Peça | Situação | Quem usa | Por quê |
| --- | --- | --- | --- |
| **`curar`**, **`acerta.quem: aliados`** | na BASE-5 | feiticeiro, Gula | sem isso ninguém ajuda aliado |
| **estado que muda atributo** (`ataque_x`, `passo_x`, `defesa`) | conta na BASE-5 (3.6, passo 6), sem campo | quase todos | fúria, ritmo, abalado |
| **`condicao`, troca de golpe por fase** | na BASE-5 | senhores | |
| **`aura`** | citada na BASE-5 (9.3) | tamborileiro, Soberba, Coroa | efeito que acompanha o corpo |
| **`gatilhos`** (`ao_matar`, `vida_ate`, `ao_cair`) | citados na BASE-5 (9.3) | peças lendárias, flâmula | |
| **`puxar`** | na BASE-5 | Avareza | |
| **`passo_x`, `foge_em`, `reflexo`, `imune` na camada** | nova | patentes e clãs | hoje a camada só mexe em vida, ataque, defesa, porte e golpes |
| **`cerco`** (`escada_x`, `abrir_x`, `porta_x`, `peca_x`) | a BASE-5 diz que a ficha guarda essa força, sem dar nome | escalador, escavador, demolidor, clã | hoje são constantes em `SiegeRules` |
| **`saque`** (`segundos`, `cargas`, `leva_gente`) | nova | saqueador, capturador, Maré Negra | hoje está preso em `RaiderKind` |
| **`cobre`** | nova | porta-escudo | projétil que passaria pelo escudo para nele |
| **`so_ficha`** em `acerta` | nova | apito | acertar só os lobos |
| **`ao_bater.so_em`** (`pedra`) | nova | Ira | madeira quebra, pedra o para |
| **`flanco_x`** | nova | Soberba | dano maior pelos lados e por trás |
| **natureza `madeira`** | nova | foco da Lua Oca, máquinas da Preguiça | arde mais, não tem medo nem veneno |
| **`provocar`** | nova | Soberba | prende dois lutadores num duelo |
| **`ganha` e `ataque_x` na fase, `gancho`, `lento`, `fome`** | na BASE-5 | senhores, Cutelo | |
| **`fome_x`, `maos`** no equipamento | nova | Cutelo, Machado | fome mais rápida; a mão livre fica vazia |
| **`defesa_x`, `recarga_x`, `medo_x`, `vai_ao_foco`, `acorda_ao_apanhar`** no estado | nova | senhores, chefe, tamborileiro, Coroa | as aberturas põem a defesa em 0; o fascinado anda até o foco |
| Copiar benefício, ilusão com foco, peso do saque, comer | código próprio, como a BASE-5 já disse | Inveja, Luxúria, Avareza, Gula | são únicos |

Cada uma entra com a primeira ficha que a usa, e nunca antes.

---

## 9. Guerra entre clãs e território

### 9.1 Como uma guerra começa

Dois clãs são **vizinhos** quando têm acampamentos a até 700 blocos um do outro (1 000 no Grande). Cada par de vizinhos guarda uma **rixa** de 0 a 100, que começa entre 20 e 50 pela semente.

| Acontecimento | Rixa |
| --- | ---: |
| Por dia | +1 |
| Os dois atacaram a mesma vila vizinha em 10 dias | +10 |
| Um deles perdeu um acampamento | +25 com cada vizinho |
| O senhor de um deles morreu | +30 com cada vizinho |
| Fim de uma guerra entre eles | volta a 0 |

Com 100, a guerra começa. Nenhuma guerra começa antes do dia 30, e há no máximo uma por vez no mundo (duas no Grande). Ela dura de 8 a 14 dias.

### 9.2 O que acontece nela

- A cada 2 dias há uma **batalha** num ponto entre os dois acampamentos mais próximos. Cada lado manda 40% dos guerreiros, que saem 6 horas antes e voltam andando.
- **Longe do jogador** a batalha é uma conta. A força de um lado é a soma dos pontos de orçamento de quem foi (6.3). A chance de vencer é a força dele dividida pela soma das duas, com sorteio por contador. O perdedor perde 40% de quem mandou e o vencedor, 20%. Cada lado gasta 10 de suprimento.
- **Perto do jogador** (a até 60 blocos da câmera, de um lugar ou de um grupo dele) a batalha acontece de verdade, com até 12 orcs por lado, pelas regras de encontro (BASE-2). Os dois lados também atacam quem é da vila, se chegar a menos de 10 blocos.
- Clã em guerra ganha metade do alerta por dia contra o jogador e não manda ataque grande com menos de 60% dos guerreiros em casa.

### 9.3 Como acaba

- Com três batalhas de vantagem, ou no fim do prazo com qualquer vantagem, o vencedor **toma um acampamento** do perdedor: o mais perto dele que não seja o lar. O que há no depósito, os cativos e as peças lendárias ficam com o vencedor. Os guerreiros que sobraram vão para o lar.
- Se o perdedor só tem o lar, o lar encolhe um tamanho e metade do suprimento vai com o vencedor, em carga que anda pela estrada.
- Empate: cada um fica com o que tinha.
- **O senhor da guerra nunca morre nessa conta**, nem o lar é destruído por outro clã. Assim nenhuma peça lendária se perde longe dos olhos do jogador.

### 9.4 O que o jogador vê e como aproveita

| Sinal | Quando |
| --- | --- |
| Coluna de fumaça no lugar da batalha | sempre que o chão estiver desenhado |
| Diário: "Presa Rubra e Olho da Mata estão em guerra." | clãs vistos pelo menos |
| No mapa, a linha entre os dois acampamentos e o próximo campo de batalha | clãs estudados |
| Rastros das duas cores na mesma estrada | regra de rastros de hoje |

- **Atacar um acampamento vazio.** Nas horas de batalha faltam 40% dos guerreiros. A ficha diz "6 fora".
- **Recolher o campo de batalha.** Ficam ali de 3 a 6 pilhas tiradas dos depósitos dos dois clãs, por 1 dia. Quem chega leva, com carroça ou na mão. Depois de 1 dia o vencedor manda 3 orcs buscar.
- **Tomar a carga** que o vencedor leva para casa.
- **Soltar cativos** no acampamento que acabou de mudar de mão: o prazo de cada cativo ganha 1 dia na troca.

### 9.5 Quem fica com um lugar vazio

Quando o jogador destrói um acampamento, o lugar fica vazio. Em 12 a 18 dias (o prazo de hoje) alguém ocupa a região, a 40 blocos ou mais do ponto antigo:

1. o clã vizinho com mais guerreiros, se tiver menos de 3 acampamentos e pelo menos 10 guerreiros;
2. senão, o próprio clã, a partir do lar;
3. senão, ninguém, e o lugar espera uma migração.

O acampamento novo começa pequeno, com 3 guerreiros, suprimento 40 e alerta 20, como hoje. Os 3 guerreiros saem de quem o fundou e viajam até lá. O acampamento de frente é sempre o primeiro a ser reocupado. Assim um clã enfraquecido dá lugar a outro, que passa a ser a ameaça.

### 9.6 Clã que cai e clã que chega

- **Cai** o clã que perde o último acampamento. Quem sobrou vai para a borda do mundo e some. Se o senhor ainda vive, vai junto.
- **Vaga** existe quando há menos clãs de pé do que a tabela de 4.1. Com vaga aberta há 20 dias, o próximo evento mundial é a **migração** (H4-7). Sem vaga, a migração não entra no sorteio.
- **Quem chega** é, nesta ordem: um clã que nunca esteve neste mundo; um que caiu com o senhor vivo; um que caiu sem senhor, agora com um chefe de guerra.
- Ele vem com as regras de H4-7 (12 a 16 guerreiros, 2 carroças, 2 a 4 dias de estrada, pode ser interceptado) e funda um **lar** estabelecido no bioma dele. Disperso no caminho, volta para o fim da lista.
- Só o jogador derruba um clã, porque o lar não cai nas guerras entre eles.
- **Mundo sem clã nenhum:** a migração começa entre 15 e 25 dias depois, sem esperar o intervalo dos eventos nem o tamanho da capital. A paz dura no máximo uns 35 dias.
- No mundo de teste, com um clã só, vale a volta de hoje: outro bando do mesmo clã em 12 a 18 dias.

### 9.7 O que muda na viagem e nos lados

`TravelGroup` ganha `Side { Faction, Id }`, onde o Id é o clã ou a vila. `TravelRules.Enemies` pergunta: orc e orc são inimigos se os clãs estão em guerra. Na luta, cada clã é um sublado de `orcs` em `lados.json` e a função registrada `clas-em-guerra` muda a resposta durante a partida, como a BASE-5 prevê para guerra declarada. O mesmo campo serve para as vilas inimigas da F-022, que é lote de outra frente.

---

## 10. Líderes, morte e sucessão

| Quem cai | O que acontece no acampamento | Quem assume | Prazo |
| --- | --- | --- | --- |
| Capitão líder (pequeno, estabelecido) | não há motivo Estandarte | um guerreiro, que sai da conta (regra de hoje) | 6 dias |
| Capitão extra | nada além da moral na luta | um veterano ou elite | 6 dias |
| Chefe de guerra | não há motivo Estandarte nem ataque de fase 5 | o capitão mais antigo | 8 dias; sem capitão, um guerreiro vira capitão antes |
| Senhor da guerra | a cidadela vira fortaleza em 10 dias; alerta −50 em todos os acampamentos do clã; nenhum ataque grande por 5 dias; rixa +30 com cada vizinho | o chefe de guerra do lar, na hora; sem chefe, o capitão mais antigo em 8 dias | para sempre: o clã não tem outro senhor |

**O estandarte da vila** só é tomado pelo líder do ataque, de capitão para cima. O medidor, os 30 segundos, a derrota no Desafiador e os 10 dias no Normal ficam como em H1-4.

- `Banners.Chief` deixa de procurar o primeiro chefe do mundo e passa a perguntar pelo líder do ataque grande em curso.
- O estandarte vai para o acampamento de onde o ataque saiu. O prazo de 10 dias conta da chegada, mais 1 dia a cada 300 blocos de caminhada até lá.
- Se outro clã toma esse acampamento, o estandarte continua fincado lá e o prazo não muda.
- A regra de soldados vizinhos (4 ou mais) não muda.

---

## 11. Saque, cativo e carga

1. **Tudo tem um lugar.** Cada pilha roubada, cativo, estandarte e peça lendária guarda o `CampId` de onde está, ou quem o carrega. Nada muda de acampamento sem alguém andar com ele, a não ser quando o próprio acampamento muda de dono (9.3).
2. O orc volta ao acampamento **de onde saiu**. Se ele foi destruído, vai ao mais perto do clã. Sem nenhum, larga o que leva e foge.
3. **Cativo:** o prazo é de 1,5 dia (hoje), contado da chegada, mais 2 horas a cada 100 blocos de caminhada entre a vila e o acampamento. Quem está longe continua podendo ser salvo.
4. **Jaula cheia:** o capturador não leva mais ninguém e luta.
5. **Transferência:** cativo só muda de acampamento na guerra entre clãs.
6. Destruir o acampamento solta todos. Os de um lar distante voltam com o grupo de ataque ou viajam para casa juntos.
7. **Saque recuperado** volta com a autoria e a qualidade, pelo caminho que já existe (`Pieces`, `OrcLootPieces`).
8. **Carga do clã:** da fase 4 em diante, cada acampamento que não é o lar manda ao lar metade do que saqueou, a cada 6 dias, com 3 orcs e uma carroça de mão. A viagem aparece no mapa se alguém a viu, e o jogador pode tomá-la. Vale 20 de suprimento e as pilhas que estiverem nela.

---

## 12. Os sete senhores da guerra

### 12.1 Regras de todos

- Um por clã, com nome fixo. Surge quando o lar vira cidadela. Clã visto: aviso com pausa, "Gorrak reuniu a Presa Rubra."
- **Na cidadela** ele fica até ser vencido e nunca foge. Recupera 5% da vida por dia.
- **Atacando a vila** (fase 6, uma vez a cada 20 dias) ele volta para casa com 25% da vida, andando, e pode ser perseguido e morto no caminho. Volta também se metade do bando cair.
- Todo golpe forte tem aviso de 2 segundos ou mais, contados na tela em 1× (a BASE-5 mudou em 26/12: os segundos das fichas são os que o jogador vê, com pausa e velocidade), marcado no chão, e nenhum tira mais de 40% da vida de um lutador médio.
- Imunes a `medo` e a `fascinado`. Veneno e fogo valem.
- O encontro inteiro fica **acima do chefe de guerra e abaixo do Rubro**. Alvo de teste: 10 lutadores Experientes levam de 90 a 180 segundos do jogo, contando a escolta, e perdem no máximo 2 pessoas em média.
- Morto, deixa no chão a peça lendária, 1 troféu e o suprimento que o bando carregava.

| Senhor | Vida | Ataque | Defesa | Alcance | Passo | Cérebro |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Gorrak, Ira | 480 | 6 | 2,5 | 2,2 | 3,4 | `senhor` |
| Ishka, Inveja | 420 | 5 | 2,5 | 12 | 3,2 | `senhor`, com código para copiar |
| Hadrak, Soberba | 500 | 6 | 3,5 | 2,8 | 3,0 | `senhor`, com duelo |
| Brumgar, Gula | 540 | 5,5 | 2,5 | 2,2 | 3,0 | `senhor`, com código para comer |
| Selith, Luxúria | 380 | 5 | 2 | 8 | 3,0 | `senhor`, com código para a ilusão |
| Tarkun, Avareza | 460 | 5 | 2,5 | 2,5 | 3,3 | `senhor`, com código para o saque |
| Dromo, Preguiça | 520 | 7 | 2 | 2,5 | 2,2 | `senhor`, com código para as máquinas |

Todos têm um golpe comum de perto ou de longe com peso 1,5 e recarga de 1,5 s, fora das tabelas abaixo. O cérebro `senhor` é um só: escolhe o motivo, anda com a escolta e libera os golpes.

### 12.2 Gorrak, Ira, da Presa Rubra

| Golpe | Forma | Efeito | Aviso | Recarga | Fase |
| --- | --- | --- | ---: | ---: | --- |
| Investida | linha 14 × 3, avança a passo 10 | peso 3, empurra 3; quebra madeira e continua | 2,5 s | 14 s | sempre |
| Racha-chão | círculo de raio 3 em volta dele | peso 2,5 | 2 s | 11 s | com 70% da vida |
| Ira | eu | ataque ×1,15 com 70%; ×1,3 e recarga ×0,7 com 40% | | | 70% e 40% |

**Abertura:** ao bater em pedra durante a investida, fica atordoado por 5 s com defesa 0. Muro de pedra, pilar, rocha e casa de pedra servem. **Fortaleza:** colina entre blocos de rocha solta, que são a própria abertura.

```json
{
  "id": "senhor.gorrak", "nome": "Gorrak", "lado": "orcs", "natureza": "vivo", "cerebro": "senhor",
  "vida": 480, "ataque": 6, "defesa": 2.5, "porte": 1.65,
  "corpo": { "raio": 0.8, "passo": 3.4 }, "imune": ["medo", "fascinado"],
  "golpes": ["gorrak.machado", "gorrak.investida"],
  "fases": [
    { "id": "ira", "gatilho": { "vida_ate": 0.7 }, "aviso": "Gorrak está ferido e furioso!", "ganha": ["gorrak.racha-chao"], "ataque_x": 1.15 },
    { "id": "ira-cega", "gatilho": { "vida_ate": 0.4 }, "ataque_x": 1.3, "recarga_x": 0.7 }
  ],
  "ao_morrer": { "queda": [ { "item": "FuryAxe", "n": 1 }, { "item": "Trophy", "n": 1 } ], "gancho": "senhor.vencido" },
  "definicoes": [
    { "id": "gorrak.machado", "nome": "Machado", "recarga": 1.5,
      "forma": { "tipo": "corpo-a-corpo", "alcance": 2.2 },
      "efeitos": [ { "tipo": "dano", "peso": 1.5 } ] },
    { "id": "gorrak.investida", "nome": "Investida", "quando": { "alvo_de": 4, "alvo_ate": 14 },
      "aviso": { "segundos": 2.5 }, "recarga": 14, "prioridade": 2,
      "forma": { "tipo": "linha", "centro": "eu", "comprimento": 14, "largura": 3, "altura": 3 },
      "movimento": { "tipo": "avanca-na-forma", "passo": 10, "ao_bater": { "so_em": "pedra", "estado": "atordoado-e-exposto", "segundos": 5 } },
      "efeitos": [ { "tipo": "dano", "peso": 3 }, { "tipo": "empurrar", "blocos": 3 } ] },
    { "id": "gorrak.racha-chao", "nome": "Racha-chão", "aviso": { "segundos": 2 }, "recarga": 11, "prioridade": 1,
      "forma": { "tipo": "circulo", "centro": "eu", "raio": 3 },
      "efeitos": [ { "tipo": "dano", "peso": 2.5 } ] }
  ]
}
```

### 12.3 Ishka, Inveja, do Olho da Mata

| Golpe | Forma | Efeito | Aviso | Recarga | Fase |
| --- | --- | --- | ---: | ---: | --- |
| Flecha funda | projétil, alcance 12, no lutador mais forte | peso 2 | | 3 s | sempre |
| Chuva de flechas | 3 círculos de raio 2 nos alvos | peso 2 cada | 2,5 s | 15 s | sempre |
| Olhar invejoso | alvo a até 14 blocos | copia por 20 s **um** benefício ativo dele: poção, flecha de obsidiana, efeito de peça lendária | 3 s | 25 s | sempre |
| Inveja sem fim | eu | a recarga do olhar cai para 15 s | | | 50% |

**Abertura:** durante os 3 s do olhar Ishka fica parado com defesa 0. Se o alvo não tem benefício nenhum, ele fica `absorto` por mais 5 s, também com defesa 0. O jogador pode mandar à frente alguém sem poção. A cópia não tira o benefício do dono e só existe uma por vez. **Fortaleza:** clareira escondida na mata, com plataformas de arqueiro.

### 12.4 Hadrak, Soberba, do Sol Partido

| Golpe | Forma | Efeito | Aviso | Recarga | Fase |
| --- | --- | --- | ---: | ---: | --- |
| Estocada longa | linha 6 × 1,5 | peso 2,5 | 2 s | 9 s | sempre |
| Desafio | o lutador mais forte a até 14 blocos | duelo de 20 s: os dois só atacam um ao outro | 2 s | 35 s | sempre |
| Presença | aura de raio 10 nos soldados dele | ataque ×1,15 | | | sempre |
| Orgulho ferido | eu | a recarga do desafio cai para 20 s | | | 40% |

O mais forte é o de maior ataque × (1 + defesa) × vida atual. **Abertura:** no duelo, os golpes pelos lados e por trás valem ×2 e os de frente de quem não foi desafiado valem ×0,5. Se o desafiado cai, a presença passa a ×1,3 por 20 s. O jogador pode mandar o desafiado recuar: Hadrak o persegue até 12 blocos e deixa as costas livres. **Fortaleza:** praça aberta no deserto, com portões dos dois lados.

### 12.5 Brumgar, Gula, do Lobo Branco

| Golpe | Forma | Efeito | Aviso | Recarga | Fase |
| --- | --- | --- | ---: | ---: | --- |
| Cutelada | cone de 3 blocos, 90 graus | peso 2,5 | 2 s | 9 s | sempre |
| Refeição | anda até a comida mais perto, a até 20 blocos: pilha, carroça, animal abatido | come 4 de comida por segundo por até 8 s e recupera 4% da vida por segundo | come sentado | 30 s | com 70% da vida |
| Mordida funda | corpo a corpo | peso 2, recupera 5% da vida | 1,5 s | 12 s | 40% |

**Abertura:** comendo, ele tem defesa 0 e não bate. A refeição para se ele sofre 40 pontos de dano ou se a comida acaba. Tirar ou esconder comida antes do ataque funciona, porque ele só come o que existe no mundo. No motivo Comida ele abate um animal do rebanho por refeição, e cercado sob teto não o atrai. **Fortaleza:** salão de carne congelada, com as provisões dele à vista.

### 12.6 Selith, Luxúria, da Lua Oca

| Golpe | Forma | Efeito | Aviso | Recarga | Fase |
| --- | --- | --- | ---: | ---: | --- |
| Raio de lua | linha 10 × 1 | peso 2 | 2 s | 8 s | sempre |
| Miragem | põe um **foco** a até 10 blocos: um cristal de 40 de vida | existe por 25 s | 1 s | 30 s | sempre |
| Fascínio | círculo de raio 4 no alvo, só com foco de pé | `fascinado` por 8 s em até 3 pessoas: param de lutar e andam até o foco | 2,5 s | 12 s | sempre |
| Duas luas | eu | pode manter 2 focos | | | 50% |

Quem está fascinado não ataca amigo, não cai de lugar alto e acorda se levar um golpe. Coragem 60 ou mais corta o tempo pela metade. **Abertura:** destruído o foco, o encanto acaba para todos e Selith fica atordoado por 4 s. **Fortaleza:** ruína alagada, com três focos fixos que os lutadores derrubam um a um. **Aparência:** o encanto é só luz, em cubinhos cor-de-rosa.

### 12.7 Tarkun, Avareza, da Maré Negra

| Golpe | Forma | Efeito | Aviso | Recarga | Fase |
| --- | --- | --- | ---: | ---: | --- |
| Arpão | linha 10 × 1 | peso 1,5, puxa até 4 blocos | 2 s | 12 s | com menos de 4 cargas |
| Rasteira | círculo de raio 2,5 em volta dele | peso 2, empurra 2 | 2 s | 10 s | sempre |
| Encher os bolsos | vai à pilha de mais valor | pega uma carga em 3 s | | 3 s | sempre |
| Meu! | eu | larga a luta e foge com o que tem | | | 40%, se leva algo |

Ele escolhe o lugar de maior riqueza entre os do jogador e as vilas vizinhas ao alcance. Vai embora com 6 cargas. **Abertura:** cada carga tira 8% do passo, até 48%. Com 4 ou mais, não usa o arpão. A cada 10% de vida perdida, uma carga cai no chão. **Fortaleza:** enseada cercada de armazéns, com tudo que o clã já roubou.

### 12.8 Dromo, Preguiça, da Pedra Fendida

| Golpe | Forma | Efeito | Aviso | Recarga | Fase |
| --- | --- | --- | ---: | ---: | --- |
| Mandar | com máquina de pé, ele fica recostado: defesa +6, não bate | as máquinas lutam por ele | | | enquanto houver máquina |
| Martelo | círculo de raio 3,5 em volta dele | peso 4, empurra 3 | 3 s | 9 s | sem máquinas |
| Tremor | linha 12 × 3 | peso 2, `lento` por 4 s | 2,5 s | 16 s | sem máquinas, com 50% da vida |

As máquinas chegam puxadas por orcs, em viagem, e podem ser tomadas na estrada:

| Máquina | Vida | Defesa | O que faz |
| --- | ---: | ---: | --- |
| Aríete (2 orcs) | 120 | 3 | quebra portão e muro quatro vezes mais rápido; não fere gente |
| Catapulta orc (2 orcs) | 90 | 2 | círculo de raio 2,5, alcance de 4 a 18, aviso 2,5 s, recarga 10 s, peso 2,5 |

Ele traz 2 máquinas atacando a vila e tem 3 na fortaleza. Sem os operadores, a máquina para, e isso também conta como máquina fora. **Abertura:** sem máquinas, ele levanta. Depois de cada martelada fica 2,5 s recuperando o fôlego com defesa 0. **Fortaleza:** pedreira em degraus.

---

## 13. As sete peças lendárias

### 13.1 Regras de todas

1. **Uma no mundo.** Existe um registro só (`LegendaryPiece`, sete linhas na colônia) com o lugar de cada uma: ainda com o senhor, no chão, na mão de quem carrega, guardada, em uso, instalada, exposta, ou com um clã. Um item igual não pode nascer de receita, compra, bancada ou saque. Itens: `FuryAxe`, `ReflectionEye`, `ConquerorCrown`, `InsatiableCleaver`, `CharmScepter`, `GreedChest` e `MechanicalHeart`.
2. **Um destino por vez.** Guardada não dá efeito nenhum. Mudar de destino exige alguém ir buscá-la e levá-la.
3. **Uma por aldeão.** Vale para as sete entre si e para as próximas lendárias de equipamento.
4. **Aparece no corpo** enquanto está em uso. Vestir ou empunhar leva 10 s junto à pilha.
5. **Equipar** fica na ficha do aldeão, com a troca mostrada antes de confirmar. O que sai volta ao estoque com a autoria.
6. **Quem usa morre ou cai:** a peça cai no chão. Quem só caiu e foi socorrido no lugar a pega de volta.
7. **Recuperar:** quem luta e está mais perto, a até 30 blocos, vai buscá-la antes de qualquer outra tarefa quando a luta acaba.
8. **Orc pega:** sem ninguém da vila de pé a 6 blocos, o orc de mãos livres mais perto a até 12 a pega em 3 s e vai para casa. Matá-lo a derruba.
9. **No acampamento** ela fica no depósito, à vista, e a ficha mostra. Depois de 1 dia, o capitão ou chefe de lá passa a usá-la e a leva quando lidera um ataque. Um capitão usa uma. Senhor não usa peça de outro.
10. **Voltar com ela:** matar quem a usa, o objetivo Recuperar em H1-3, ou destruir o acampamento.
11. **Nunca se perde.** Não queima na lava, não afunda e não estraga. Se fica 2 dias num lugar aonde ninguém chega a pé, reaparece no chão alcançável mais perto, com aviso. Quem vai embora da vila a deixa antes no estoque.
12. **Fora do comércio.** Não se vende, não se dá de presente e não vai no re-embarque.
13. Na estrada, um companheiro de pé a carrega. Sem ninguém, ela fica no ponto da rota e o mapa marca.

### 13.2 O que cada uma faz

| Peça | De quem | Destino | Quem | Efeito | Preço |
| --- | --- | --- | --- | --- | --- |
| **Machado da Fúria** | Gorrak | arma, duas mãos | Guarda ou Cavaleiro | ataque 5,5; com 50% da vida ou menos, ×1,5 | defesa −1, e −2 em fúria; em fúria não recua sozinho |
| **Cutelo Insaciável** | Brumgar | arma | Guarda ou Cavaleiro | ataque 5; cada inimigo derrubado devolve 15% da vida | cada derrubada custa 10% de comida, e a fome corre ×1,5; com menos de 25% de comida não cura |
| **Olho do Reflexo** | Ishka | acessório | qualquer lutador | usa uma vez a última habilidade vista a até 8 blocos, de amigo ou inimigo, em 40 s | cada uso gasta 10% da energia (sono) |
| **Coroa do Conquistador** | Hadrak | cabeça | o lutador de maior nível do grupo | aliados a até 10 blocos: ataque +10%, medo pela metade | sem elmo; se o portador cai, eles ficam abalados por 15 s; líderes orcs o procuram primeiro |
| **Cetro do Fascínio** | Selith | arma | Mago de Fogo ou Druida em forma de gente | um orc até elite, a até 10 blocos, luta pela vila por 10 s; aviso 1,5 s, recarga 30 s | 30 de Brasa ou de Vigor; quem usa fica parado e perde o encanto se apanhar |
| **Cofre da Cobiça** | Tarkun | instalado, 2 × 1, sob teto | a vila | mascates 25% mais frequentes; compra 5% mais barato e vende 10% mais caro | alerta +3 por dia em todos os clãs de pé; motivo Peça lendária sempre com peso 4 |
| **Coração Mecânico** | Dromo | instalado, 1 × 1, na rede de eixos | a vila | 30 de potência, mais que um moinho 9 × 9 | 1 cristal a cada 2 dias, levado por alguém; sem cristal, 0 |

- **Copiável** é o golpe que a ficha marca assim. Entram: investida, giro, escudada, runas, lança de fogo, estocada longa e racha-chão. O número usado é o do portador, e não o do dono.
- O Machado normal fica entre a espada de ferro (4,5) e a estelar (6,5). Em fúria chega a 8,25, com a defesa mais baixa do grupo.
- O bônus do Cofre soma com o da postura Mercante até o máximo de 20% em cada preço.
- O cristal não renasce, mas cidade amiga vende por 60 moedas (EXTRA-10). O Coração custa, então, umas 30 moedas por dia quando a caverna acaba.
- Sem Mago nem Druida, o Cetro pode ser exposto.

```json
[
  { "id": "machado-da-furia", "item": "FuryAxe", "espaco": "arma", "maos": 2, "lendaria": true, "classes": ["guarda", "cavaleiro"],
    "ataque": 5.5, "alcance": 1.9, "defesa": -1,
    "gatilhos": [ { "quando": { "vida_ate": 0.5 }, "estado": "furia-do-machado" } ] },
  { "id": "cutelo-insaciavel", "item": "InsatiableCleaver", "espaco": "arma", "lendaria": true, "classes": ["guarda", "cavaleiro"],
    "ataque": 5, "alcance": 1.7, "fome_x": 1.5,
    "gatilhos": [ { "quando": "ao_matar", "efeitos": [ { "tipo": "curar", "fracao": 0.15 }, { "tipo": "fome", "valor": 0.1 } ] } ] },
  { "id": "coroa-do-conquistador", "item": "ConquerorCrown", "espaco": "cabeca", "lendaria": true,
    "aura": { "raio": 10, "quem": "aliados", "estado": "inspirado" }, "ao_cair": "abalar" }
]
```

### 13.3 Com um capitão orc

| Peça | O que o capitão ganha |
| --- | --- |
| Machado, Cutelo | os mesmos números e o mesmo preço |
| Olho | copia uma habilidade da vila por luta |
| Coroa | a aura dele nos orcs, e cair com ela abala a até 20 blocos |
| Cetro | só o feiticeiro rúnico usa: um defensor fascinado por 6 s, aviso 2,5 s |
| Cofre | não luta: o acampamento ganha 5 de suprimento por dia |
| Coração | não luta: as obras do acampamento andam 25% mais rápido |

### 13.4 Exposta e o Salão dos Sete

- **Pedestal:** a peça exposta soma **60 pontos** ao nível da vila (a relíquia antiga soma 30) e quem passa a até 6 blocos pensa "Vi uma peça dos senhores da guerra" (+4, uma vez por dia). Quem a tira do pedestal precisa andar até lá.
- As cinco relíquias das ruínas continuam no sistema delas (`RelicShown`), usam o mesmo pedestal e **não contam** para o Salão.
- **Salão dos Sete:** um cômodo fechado e coberto com sete pedestais e as sete peças. O nome aparece na porta do cômodo quando as sete estão no lugar.

| Com as sete expostas | |
| --- | --- |
| Humor de todos os lugares do jogador | +6 |
| Nível da vila | +300 pontos, além dos 60 de cada uma |
| Viajantes | duas vezes mais frequentes |
| Experiência de quem luta | ×1,25 |

- O preço é não usar nenhuma. Tirar uma acaba com o bônus na hora.
- O Salão atrai: a cada 20 dias, um ataque com o motivo Peça lendária entra na agenda, com as regras de sempre. O orc leva 10 s para arrancar uma peça do pedestal.
- O Salão não dá defesa. Muralha, sete peças e alianças juntas continuam sem segurar um bando para sempre, porque o cerco não muda.

---

## 14. O que o jogador vê

As telas seguem o guia do Astra (`GUIA-INTERFACE-ASTRA.md`). As pranchas de Defesa (`Captures/Arte/defesa-ui-*.png`) já mostram o nome do clã na linha do ataque e o botão Ver acampamento, e ainda estavam em revisão em 22/12.

| Onde | O que entra | Texto de exemplo |
| --- | --- | --- |
| **Defesa**, faixa do perigo | emblema, clã, quantos, direção e prazo | "Ataque em 8 horas · Presa Rubra · 9 orcs ao norte" |
| | motivo, com o clã estudado | "Querem o estandarte" |
| | líder | "Com um capitão" |
| **Defesa**, Clãs | uma linha por clã visto: emblema, nome, acampamentos localizados, guerra em curso | "Olho da Mata · 2 acampamentos · em guerra com Sol Partido" |
| **Defesa**, Notoriedade | barra com as seis faixas, a parcela de cada fonte e quem pode vir | "47 · Vila fortificada"; "Gente 17 · Riqueza 11 · Território 6 · Força 5 · Vitórias 8" |
| **Ficha do acampamento** | a de hoje (`GameUI.Camp.cs`), mais o tamanho, o líder, quem está fora, a jaula, as peças lendárias e o que falta para crescer | "Estabelecido · 11 de 14 guerreiros · 6 fora" |
| **Ficha do clã** | senhor com retrato, fortaleza, abertura quando estudado, rixas | "Bater em pedra o atordoa" |
| **Mapa** | acampamentos com a cor do clã e o tamanho; batalha; carga e exército vistos | |
| **Luta com senhor** | barra de vida com nome, a ação em preparo e os segundos, como o Rubro | "Investida em 2 s" |
| **Ficha do aldeão** | a peça em uso, com efeito e preço | "+50% de ataque ferido · −1 de defesa" |
| **Cidade**, Tesouros | as sete peças com o lugar de cada uma | "Com o Olho da Mata, a 420 blocos" |

Peça que ninguém viu aparece como sombra, sem nome. A ficha do clã mostra "?" no que ainda não se sabe.

**Avisos com pausa:** senhor surgiu, senhor a caminho, senhor na vila, peça lendária levada, clã migrando (H4-7). **Sem pausa, no diário:**

- "Presa Rubra levantou uma fortaleza a leste."
- "Olho da Mata tomou o acampamento do Sol Partido."
- "Gorrak caiu. Presa Rubra tem outro líder."
- "Rita recuperou o Machado da Fúria."
- "A vila ficou conhecida como Vila fortificada."
- "O capitão caiu e o bando se abalou."

Os textos passam pelo guia de textos do jogo.

---

## 15. Conquistas

A EXTRA-9 deixou estas para cá. Nenhuma vale no Pacífico.

| Id | Nome | Condição | Dificuldade |
| --- | --- | --- | --- |
| `briga-dos-outros` | Briga dos outros | Destrua o acampamento de um clã em guerra com outro. | média |
| `sobras-da-guerra` | Sobras da guerra | Traga para casa uma pilha de um campo de batalha dos orcs. | média |
| `senhor-caido` | Quem manda aqui | Derrube um senhor da guerra. | difícil |
| `arma-do-inimigo` | Do lado de cá | Vença um ataque com alguém usando uma peça dos senhores. | difícil |
| `isso-e-nosso` | Isso é nosso | Recupere uma peça lendária que um clã levou. | difícil |
| `sete-quedas` | Sete quedas | Derrube os sete senhores, em quantos mundos precisar. | lendária |
| `salao-dos-sete` | Salão dos Sete | Exponha as sete peças no mesmo salão. | lendária |

`terra-arrasada` (3 acampamentos e uma vila) fica mais fácil com vários clãs. A sugestão é pedir 6 acampamentos. `cade-o-chefe` passa a contar o líder de qualquer acampamento.

---

## 16. Desempenho

**Regra:** clã longe da câmera é uma linha de números. Só existe orc com corpo onde alguém pode vê-lo ou lutar com ele.

| O que | Ritmo | Meta de custo na thread principal |
| --- | --- | --- |
| Conta de cada acampamento (alerta, suprimento, guerreiros) | 1 vez por hora do jogo, um acampamento por quadro | até 0,02 ms cada, com 9 no mundo |
| Clãs, rixas, guerra, agenda e notoriedade | 1 vez por dia, um clã por quadro | até 0,1 ms por dia do jogo |
| Batalha longe do jogador | uma conta a cada 2 dias | desprezível |
| Bando na estrada | como hoje: grupo de BASE-2, sem carregar terreno | |
| Acampamento com a área carregada | orcs com corpo até o número da tabela de 5.1, no máximo 24 de uma vez; o resto sai das tendas quando alguém cai | dentro da meta da BASE-5 (seção 6) |
| Ataque da fase 6 | até 24 orcs com corpo, 30 no Desafiador, mais 2 máquinas | cabe nos 40 inimigos da meta da BASE-5 |
| Escolha dos lares | uma vez, na criação do mundo, com uma mancha só para os sete clãs | até 2 s, fora do quadro |

- **Âncora de carga:** só o acampamento de frente fica vivo sempre, como hoje. Os outros só carregam com a câmera, um grupo do jogador ou um encontro perto. Os raios de coluna são 2, 2, 3 e 3 pelos tamanhos.
- Ao carregar, os orcs nascem da conta (patentes e classes sorteadas por contador, sempre iguais para o mesmo dia) e somem quando a área descarrega. Orc ferido guarda a vida por 1 dia no acampamento.
- Caçada e patrulha dos acampamentos longe viram a entrada diária de suprimento. O acampamento de frente usa a patrulha de verdade e não recebe as duas coisas.
- Rota de bando só é pedida quando a agenda dá licença, em segundo plano.
- Nenhum trabalho novo por quadro fora do `RaidSystem`. Nada gerenciado em Burst.
- Os números da tabela são metas. Medir no jogo gerado, com 5 clãs e 9 acampamentos, antes e depois do lote 6.

---

## 17. Save

- **Clã:** id, de pé ou não, conhecimento, lar, senhor (não surgiu, vivo com quanta vida, morto), rixas, lutas vencidas contra ele, já esteve neste mundo.
- **Acampamento:** `CampId`, clã, tamanho, obra e quanto falta, lugar, os três números, líderes, prazos, estruturas, depósito, o que já viu, trechos conhecidos, a próxima carga.
- **Guerra:** o par, batalhas, próxima batalha, campos de batalha com as pilhas e o prazo.
- **Agenda:** vaga grande, descanso até quando, última vinda de chefe por clã, última de senhor, quem espera.
- **Notoriedade:** a de hoje, a fase, desde quando, a soma das vitórias.
- **Peças lendárias:** as sete linhas com lugar, dono e desde quando.
- **`CampId`** em cada orc, cativo, saque e grupo em viagem. Tudo por texto de id ou número crescente, nunca por índice.
- A versão do save sobe. Não há migração.

---

## 18. Casos difíceis

1. **O jogador destrói o acampamento de frente no meio de um ataque dele.** O bando que está na vila continua e depois vai ao acampamento mais perto do clã.
2. **O lar cai antes de virar cidadela.** O senhor ainda não surgiu. Ele parte com o clã e pode voltar por migração. O jogador ganhou paz e adiou a peça.
3. **O senhor morre durante um ataque à vila.** A peça cai na vila. Os orcs de pé tentam pegá-la pela regra 8 de 13.1.
4. **O senhor cai em água funda, lava ou buraco.** A peça vai para a célula de pé mais perto, até 8 blocos. Sem nenhuma, vale a regra dos 2 dias.
5. **Dois aldeões vão à mesma peça.** Ela é reservada por quem saiu primeiro.
6. **Quem usa a peça muda de ofício, envelhece, adoece ou vai morar em outro lugar.** Ofício que não combina: devolve ao estoque antes da troca. Aposentado ou de cama não perde a peça, mas ela não dá efeito enquanto ele não luta. Mudança de lugar: leva junto.
7. **Quem usa é levado pelos orcs.** A peça vai para o acampamento. Solto, ele não a recebe sozinho: é preciso recuperá-la.
8. **O portador do Machado em fúria não recua.** A ordem direta de recuar do jogador vale sempre.
9. **Incêndio, lava ou cerco no cômodo do Salão.** Pedestal quebrado larga a peça no chão, o bônus acaba.
10. **Nenhum clã alcança a vila a pé.** O lugar do acampamento de frente segue a regra de hoje: vale o que chega mais perto, e o cerco faz o resto.
11. **Território do dragão entre o clã e a vila.** A rota contorna. Sem contorno, o bando não sai e o clã escolhe outro alvo. Nenhum acampamento nasce lá dentro. O filtro da patrulha (`OrcPatrols.ChoosePoints`) passa a valer para todos, e a D-013 fecha.
12. **Floresta ancestral.** Bando que passa por ela sofre o que a BASE-5 (3.14) diz. A rota prefere contornar.
13. **Vila com postura Pacífica pagando tributo a todos.** O tributo vale para um acampamento por vez, a cada 6 dias. Os outros continuam contando.
14. **Jogador com três cidades.** Ataque grande escolhe o lugar mais perto do acampamento de onde sai, menos nos motivos Estandarte (a vila principal) e Peça lendária (onde ela está).
15. **Salvar durante batalha, exército em três colunas, duelo, foco ou refeição.** Volta do mesmo ponto, com os prazos que faltavam.
16. **O líder fica preso do lado de fora no cerco por mais de 2 dias.** A vaga grande continua ocupada e os ataques pequenos continuam. Não há prazo que encerre o cerco, como hoje.
17. **Todos os sete senhores mortos.** Os clãs voltam por migração com chefes de guerra. A fase 6 continua com exércitos sem senhor.
18. **Bruxa, druida e vizinhos aliados.** Nada muda no acordo de cada um. Clã não faz aliança com a vila.

---

## 19. Ordem de implementação

Cada lote é um commit testado e jogável. Os lotes 1 a 6 usam o combate de hoje. Do 7 em diante, dependem da **fase 6 da BASE-5** (orcs em ficha).

**Estado em 27/12:** lotes 1, 2, 4 e 5 feitos. Do 5 ficam para depois a cidadela, a carga do clã e a ajuda de outro acampamento do mesmo clã (precisam do lar, lote 3), e os portões e torres da fortaleza (precisam do arqueiro, lote 7): por ora ela tem a paliçada maior, com as aberturas. O 6 espera o 3 (o 4 veio antes do 3, que espera a geração nova: vale para os acampamentos que já existem) (`Clans.cs`, `OrcCampRegistry.cs`, `OrcCampFar.cs`, `OrcCampSave.cs`). Diferenças para a 5.3: o aviso de ataque, o bando ao posto e os trechos de estrada conhecidos ficaram na colônia, com o `CampId` de quem é, porque nas fases 1 e 2 sai um bando por vez no mundo. Até o lote 3, o de frente é da Presa Rubra em todo mundo.

| Lote | O que entra | Depende de | O que se joga | Aceite |
| ---: | --- | --- | --- | --- |
| 1 | O acampamento vira entidade com `CampId` e clã. Regras iguais às de hoje | | Igual, com o nome e a cor do clã na faixa de Defesa | 1 |
| 2 | O acampamento do clã de H4-7 vira acampamento comum; tributo, cratera, ataque a vizinho e bando que foge usam o `CampId`; o clã de passagem ataca posto a até 40 blocos do caminho; o território do dragão afasta a patrulha de todos | 1 | O segundo acampamento com jaula, depósito e patrulha | 2 |
| 3 | Clãs no mundo: sorteio, lares, conhecimento, fichas de clã e mapa | 2, e a geração nova integrada | Achar lares e saber de quem são | 3, 4 |
| 4 | Notoriedade, fases e agenda de ameaças. As fases mudam o tamanho do bando e quais dos quatro papéis de hoje vêm | 3 | Ver a barra subir, um ataque grande por vez | 5, 6, 7 |
| 5 | Quatro tamanhos, crescer e encolher, carga do clã, objetivos em acampamento grande | 4 | Acampamentos que crescem com o que roubam | 8, 9 |
| 6 | Guerra entre clãs, territórios, quem cai e quem chega | 5 | Aproveitar a guerra dos outros | 10, 11, 12 |
| 7 | Patentes e as oito classes do lote 5 de arte | 6, BASE-5 fase 6 | Bandos com linha, escudo e arco | 13, 14 |
| 8 | Berserker, tamborileiro, mestre de feras e feiticeiro; chefe de guerra; flâmula; motivos | 7 | Bandos com papéis e líder | 15, 16 |
| 9 | Gorrak do começo ao fim, com o Machado e o registro das peças lendárias | 8, BASE-6 fase Q1 | O primeiro senhor e a primeira peça | 17, 18, 19 |
| 10 | Hadrak e a Coroa; Brumgar e o Cutelo | 9 | Mais dois | 17 |
| 11 | Tarkun e o Cofre; Dromo, as máquinas e o Coração | 9 | Mais dois, e as peças instaladas | 17, 20 |
| 12 | Ishka e o Olho; Selith e o Cetro | 9 | Os sete completos | 17 |
| 13 | Pedestal, Salão dos Sete, capitães com peças, exército em colunas, conquistas (com a EXTRA-9) | 10 a 12 | O fim da linha | 21, 22 |

A arte de cada lote entra com ele. Os provisórios são os modelos aprovados do Presa Rubra com a cor do clã.

**Números num lugar só:** `ClanRules`, `ThreatRules`, `NotorietyRules` e `LegendaryRules` no código, e o que é de luta nas fichas em `StreamingAssets/Fichas/combate/`.

---

## 20. Aceite

1. Com o lote 1, os testes de H1-1 a H1-4, H2-3 e H2-4 passam sem mudar o que afirmam. Só muda como leem o acampamento.
2. Com dois acampamentos no mundo, o bando que foge volta ao dele, o cativo vai à jaula de quem o levou e o morto baixa os guerreiros do acampamento certo.
3. Em 30 sementes de cada tamanho e nos oito tipos de mundo: 3, 4 ou 5 clãs com lar no bioma ou na segunda opção, todos com caminho a pé, distâncias de 4.2 respeitadas, um acampamento de frente só. A mesma semente dá os mesmos clãs.
4. Num mundo de teste em que falta o deserto e o planalto seco, o Sol Partido não é sorteado e nada quebra.
5. As seis vilas de exemplo de 6.2 dão a notoriedade e a fase da tabela. A fase nunca sobe duas vezes em menos de 5 dias.
6. Em 200 dias simulados, com 5 clãs, uma vila em guerra e a fase 6 forçada: nunca há dois ataques grandes ao mesmo tempo, nunca mais de dois pequenos contra o jogador, o descanso mínimo é respeitado e o senhor não vem duas vezes em 20 dias.
7. **Começo jogável:** 12 moradores, 2 guardas e 4 milicianos sobrevivem às fases 1 e 2 em pelo menos 18 de 20 sementes sem perder o estandarte.
8. Um lar deixado em paz vira cidadela entre os dias 55 e 90. Com o depósito queimado duas vezes e duas cargas tomadas, demora pelo menos 20 dias a mais.
9. O acampamento de frente nunca passa do tamanho permitido pela fase.
10. Com a rixa forçada a 100, a guerra começa, tem batalha a cada 2 dias e acaba em até 14. O acampamento tomado muda de cor, de dono do depósito e de dono dos cativos.
11. Batalha com a câmera longe não cria nenhuma entidade de orc nem carrega coluna. Com a câmera perto, os dois clãs lutam de verdade.
12. Em 300 dias simulados sem o jogador lutar, todos os clãs continuam de pé e nenhum senhor morre. Destruídos todos os acampamentos do mundo, outro clã chega em até 35 dias.
13. As fichas dos exemplos carregam sem erro. O capitão saqueador, sem camada de clã, tem 60 de vida, ataque 3 e defesa 2.
14. Uma flecha contra quem está atrás do porta-escudo para nele. O lanceiro bate por cima de um aliado.
15. O capitão cai: os orcs a até 12 blocos batem com ×0,75 por 20 s, uma vez só. O tamborileiro cai: o ritmo acaba em 2 s.
16. Chefe com 2 veteranos e 2 guerreiros, e sentinela de pedra em ficha, contra o mesmo grupo de 6: tempo até vencer e caídos com até 25% de diferença.
17. Para cada senhor, 20 sementes com 10 lutadores Experientes: quem usa a abertura vence em até 70% do tempo de quem não usa. Todo golpe forte tem aviso, e quem sai da área não é ferido. A luta fica dentro do alvo de 12.1.
18. Em qualquer momento de uma partida longa automática, cada peça lendária está em exatamente um lugar. Salvar e carregar nos oito lugares possíveis mantém isso.
19. Quem usa o Machado morre: a peça cai, um orc a leva, o capitão a usa no ataque seguinte, e matá-lo a devolve.
20. O Coração dá 30 de potência com cristal e 0 sem. Guardado, dá 0.
21. O bônus do Salão aparece com a sétima peça e some quando uma sai.
22. **Nenhuma vila invencível:** vila com três muralhas de pedra, 20 lutadores, duas alianças e as peças em uso, na fase 6. Em 20 sementes, todo ataque grande chega ao depósito ou ao estandarte se ninguém lutar. Com a vila lutando, ela vence pelo menos 12, e em pelo menos 5 alguém cai ou algo é levado.
23. No Pacífico não há clã, acampamento, senhor nem peça.
24. Custos da seção 16 medidos no jogo gerado, e nenhum "Burst error" no log.

**Roteiro manual (30 min, com a bancada):** ver o clã do acampamento de frente e a cor dos rastros; `clas revelar`; ir a um lar e contar as tendas; `notoriedade 45` e defender um ataque da fase 4; `guerra a=presa-rubra b=olho-da-mata`, recolher o campo de batalha e atacar o acampamento vazio; `senhor id=gorrak` e vencê-lo com um muro de pedra; dar o Machado a um guarda; deixá-lo cair e perseguir o orc que levou a peça.

Comandos novos da bancada: `clas`, `cla id=`, `clas revelar`, `notoriedade N`, `ameaca`, `guerra a= b=`, `acampamento clas= tamanho=`, `senhor id=`, `peca id= [em=]`.

---

## 21. Arte

Caminhos em `D:\Projetos\stonehearth\Captures\Arte` e geradores em `Tools\voxart`, só leitura.

**Aprovada:**

| O que | Onde |
| --- | --- |
| Sete clãs, cores e emblemas | `clas-orcs-v1.png`, `clas-orcs-v2.png` |
| Sete patentes do Presa Rubra | `orcs-patentes.png`, `orcs-patentes-detalhes.png` |
| Saqueador, escalador, escavador, capturador, lanceiro, demolidor, arqueiro, porta-escudo | `lote5-orcs.png` (E29 e E30) |
| Berserker A, tamborileiro C | `orcs-classes-1.png`, `orcs-classes-2.png` |
| Feiticeiro rúnico A | `orcs-feiticeiro.png` |
| Mestre de feras B da v5 | `orcs-mestre-feras-v5.png` |
| Sete senhores | `orcs-sete-1.png`, `orcs-sete-2.png` |
| Cesto do saque, batedor, acampamento queimado, fogueira | `orcs-saque-batedor.png`, `acampamento-queimado.png`, `fogueira-orc.png` |

**Atenção ao integrar:** as pranchas de clãs, de patentes e de classes foram desenhadas antes da revisão de aparência. Nelas ainda há manchas de cor no rosto, e o Berserker A tem crista vermelha e riscos na testa. O modelo do jogo sai sem pintura no rosto e sem crista, com o rosto das pranchas mais novas (`orcs-heraldica.png`, `orcs-sete-*.png`). O berserker fica com os dois machados e a faixa do clã.

**Em avaliação:** as sete peças lendárias (`orcs-recompensas.png`) e os porta-escudos com heráldica (`orcs-heraldica.png`).

**Falta desenhar:**

- patentes e classes dos outros seis clãs, que saem da combinação de cor, pano e emblema, com prévia de cada clã;
- lobo de guerra com coleira do clã;
- paliçada, portão, torre e muro orcs; as sete fortalezas (uma peça marcante por clã, o resto comum);
- aríete e catapulta orc, carroça de mão do clã;
- cristal do foco e a luz da miragem, em cubinhos;
- peça lendária no corpo do aldeão, instalada, no pedestal e na mão de um orc;
- flâmula no chão e na parede;
- animações dos senhores: investida e tombo, olhar, duelo, refeição, miragem, arpão, recostado e martelo. Sem uma peça atravessar a outra (`AnimationClipTests`);
- ícones: sete emblemas, quatro tamanhos de acampamento, seis motivos, sete peças.

---

## 22. O que muda nas especificações de hoje

| Onde | O que dizia | O que vale |
| --- | --- | --- |
| H1-1, "Fora" | sem níveis de base e um acampamento só | quatro tamanhos e vários acampamentos |
| H1-1, "Arte" (19/12) | o acampamento não tem borda, e a paliçada saiu | continua para o pequeno. Do estabelecido em diante há paliçada, como aprovado em 21/12 |
| H1-1, H1-4 e `BannerLoss.cs:142` | nunca há dois chefes | um líder por acampamento e um por ataque |
| H1-1, "O bando sai" | o chefe vai a cada terceiro ataque | só nas fases 1 e 2; depois, pelo motivo (6.4) |
| H1-1 e `BandKind` (`Defense.cs:991`) | do segundo orc em diante já vêm escalador, sequestrador e escavador | saqueador na fase 1, capturador na 2, os outros da 3 em diante, como aprovado. Muro continua sendo aberto por orc comum, mais devagar |
| H1-3 | destruído, outro bando volta em 12 a 18 dias | o prazo fica; quem volta é um clã (9.5) |
| H2-3 e H2-4 | um bando por vez no mundo | a agenda de 7.1; nas fases 1 e 2 continua igual |
| H2-4, "Fora" | sem cerco orc com máquinas | só com Dromo |
| H3-2 | os ataques a vizinho saem do acampamento único | saem de qualquer acampamento ao alcance |
| H4-7 | no máximo dois acampamentos; a migração traz um segundo | até 9; a migração só entra no sorteio quando há vaga, e traz um clã novo |
| `Combat.Strength` | o crescimento da vila não aumenta o perigo | vale nas fases 1 e 2. Depois manda a notoriedade, que o Felipe aprovou com a população dentro |
| BASE-5, 9.4 | xamã; classe como camada | feiticeiro rúnico (o xamã foi recusado); classe como ficha que herda de `orc` |
| BASE-5, 9.4 | domador usa `invocar` | os lobos andam com o bando |
| EXTRA-9 | `terra-arrasada` pede 3 acampamentos | sugestão: 6 |
| LACUNAS | M-059, M-060, M-062, D-008, D-012, D-013, D-029 abertas | fecham nos lotes 1 e 2 |

O soldado vizinho ainda viaja como facção orc (D-009). O campo `Side` de 9.7 permite resolver, mas a mudança é da F-022.

---

## 23. Decidido por mim

O Felipe pode mudar qualquer uma sem refazer o resto.

1. O acampamento de frente continua único, para o começo do jogo não mudar.
2. O capitão herda os números do chefe de hoje, e o chefe de guerra é um lutador novo, mais forte.
3. O senhor só surge quando o lar vira cidadela. Destruir o lar antes adia a peça.
4. O senhor não morre nas guerras entre clãs nem por conta longe da vista.
5. O senhor recua de um ataque à vila com 25% da vida e nunca foge da cidadela.
6. A notoriedade é diária e desce devagar. As vitórias não vencem com o tempo.
7. Cada senhor tem o ponto fraco escrito na ficha do clã depois de estudado, em uma frase.
8. O fascínio nunca faz um aldeão atacar outro, e é feito só de luz.
9. As cinco relíquias das ruínas não contam no Salão.
10. Clã não negocia aliança. Só há pedágio, resgate e tributo.
11. No Pacífico não há clã, então não há Salão.
12. O dragão não espera vaga na agenda, porque é o jogador que o irrita.
13. As patentes acima de guerreiro não aparecem em patrulha nem como batedor.
14. A terra de cada clã na tabela de 4.2. O registro aprovado diz a região do Lobo Branco (fria), da Maré Negra (rios e costas) e da Pedra Fendida (montanhas). As outras quatro saíram do costume de cada um.

---

## 24. Fora

Barcos, aliança com clã, clã que se rende, orc como morador, prisioneiro orc, vila vizinha dominada por orcs para sempre, máquinas do jogador levadas ao acampamento, dois grupos de ataque do jogador ao mesmo tempo, mais de um senhor por ataque, escolher na criação do mundo quais clãs existem, lendárias de outras fontes, Salão com efeito de defesa.
