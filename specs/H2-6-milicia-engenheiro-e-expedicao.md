# H2-6 · Milícia, engenheiro que constrói e expedição em grupo

Três partes independentes entre si; podem ser três commits. A milícia usa BASE-3 (convocação por assentamento). O engenheiro usa H2-2 (carroça). A expedição usa BASE-2 (viagem).

---

## Parte A · Milícia convocada

### Decisão

Chamar os civis para a luta dá braços na hora, mas para toda a produção e põe em risco quem não é lutador. O jogador escolhe antes quem está na milícia e quantas armas deixa prontas.

### Laço

Aviso de ataque → o jogador convoca → os milicianos largam o que fazem, pegam arma no suporte e vão ao ponto de reunião → lutam → o jogador dispensa → devolvem a arma e voltam ao trabalho.

### Estado hoje

`Defense.FacesThreat` (`Defense.cs`): quem tem ofício de combate ou Coragem ≥ 50 "encara a ameaça" sozinho, sem ordem. `Combat.Attack` devolve 0 para ofício civil; conferir ao implementar o que o civil corajoso faz de fato hoje. Não há convocação, arma nem custo. O Fundeiro é um ofício de combate à parte, com funda feita pelo Tecelão.

### Regras (`MilitiaRules`)

**Quem é da milícia**

1. Na ficha do morador, marca **Milícia**. Pode ser marcado qualquer adulto que não seja de ofício de combate, não esteja em equipe de máquina de cerco e não seja curandeiro.
2. Morador novo com Coragem ≥ 50 já chega marcado. O jogador desmarca se quiser.
3. Sai a regra "Coragem ≥ 50 luta sozinho". Civil não convocado se comporta como não-lutador.

**Armas**

| Item | Quem faz | Custo | Luta |
| --- | --- | --- | --- |
| Lança de milícia (novo) | Carpinteiro, bancada, 6 s | 1 tora | Corpo a corpo, alcance 2,2, ataque 1,5 |
| Funda (existe) | Tecelão, tear, 8 s | 2 linhos | À distância, alcance 5, ataque 1,0 |

- **Suporte de armas** (peça nova, 1 × 1, Carpinteiro, 2 toras): guarda até 4 armas de milícia, de qualquer dos dois tipos. Carregadores levam lanças e fundas do estoque ao suporte com vaga.
- Defesa do miliciano: 1 (a de qualquer civil), mais elmo e colete se tiver.
- **O Fundeiro deixa de ser ofício.** A funda vira arma de milícia. Quem era Fundeiro vira Trabalhador com a marca de milícia. `Professions.Count` cai para 18; `SlingReach` passa para a tabela de milícia.

**Convocar**

1. Botão **Convocar milícia** no painel de defesa, por assentamento. Só chama os milicianos que moram naquele assentamento (`Home`, BASE-3).
2. Cada convocado larga a tarefa, anda até o suporte mais perto com arma livre, pega (2 s) e vai ao ponto de reunião (`Defense.RallyPoint`). A partir daí segue as regras de lutador: alvo, linha de visão, recuo por Coragem (fórmula de `VillagerJobs.cs`, linha do `retreatBelow`).
3. Entre lança e funda, pega a funda quem tem Curiosidade maior que Músculo; senão, a lança. Se só há um tipo, pega o que houver.
4. Sem arma livre: não é convocado; continua como civil. O painel mostra "3 sem arma".
5. Convocado não come nem dorme por vontade própria, só quando a necessidade chega ao nível de emergência que já existe.
6. Passadas 4 horas de jogo convocado, ganha o pensamento "Vigília longa" (−humor), renovado a cada hora.

**Dispensar**

1. Botão **Dispensar**. Cada um anda até um suporte com vaga, devolve a arma (2 s) e volta ao trabalho. Sem vaga em suporte: larga a arma no chão ali, e um carregador a recolhe.
2. A milícia não se dispensa sozinha, nem quando o ataque acaba. O painel mostra há quantas horas está convocada.
3. Se houve luta e nenhum morador do assentamento morreu ou foi levado: pensamento "Defendi a vila" (+humor, 2 dias).

**Aprender**

Lutar como miliciano soma experiência de Guarda guardada (`TradeExperience`), do mesmo jeito que o manejo de máquina. Cada nível: ataque +0,25, até +0,75. Quem depois vira Guarda começa com essa experiência.

**Cair**

Miliciano cai, sangra, é levado ou morre pelas regras de qualquer morador. A arma de quem cai fica no chão.

### Save

Marca de milícia por morador; arma na mão; armas em cada suporte; assentamento convocado e desde quando.

### Tela (mockup antes do código)

- Ficha do morador: marca Milícia.
- Painel de defesa: milicianos (marcados / armados / sem arma), armas nos suportes por tipo, Convocar ou Dispensar, horas convocada.
- Suporte: o que guarda.

### Bordas

- Convocar sem ninguém marcado ou sem arma nenhuma: botão apagado, com o motivo.
- Miliciano dormindo é acordado pela convocação.
- Suporte quebrado por orc: as armas caem no chão e ainda podem ser pegas dali.
- Miliciano em viagem (BASE-2) ou em expedição não é chamado.
- Marca tirada com a milícia convocada: ele devolve a arma como numa dispensa.
- Criança que vira adulta com Coragem ≥ 50: marcada, com aviso no diário.

### Arte

Lança de milícia (item e na mão), suporte de armas vazio e com 1 a 4 armas, golpe de lança (estocada). Provisório: pose de espada do guarda com a lança.

### Aceite

1. Civil com Coragem 80, não convocado, foge como qualquer civil.
2. Com 3 marcados e 2 lanças no suporte, convocar arma 2 e deixa 1 sem arma; os 2 chegam ao ponto de reunião com lança na mão.
3. Dois milicianos de lança derrubam um orc comum em menos tempo que um só, e um guarda sozinho ainda é mais rápido que um miliciano.
4. Miliciano de funda acerta a 5 blocos e não acerta sem linha de visão.
5. Dispensados, todos devolvem a arma e retomam o trabalho; o suporte volta a ter as armas.
6. Convocada por mais de 4 horas, aparece "Vigília longa".
7. Não existe mais o ofício Fundeiro; save com funda no suporte e milícia convocada vai e volta.

---

## Parte B · Engenheiro que constrói

### Decisão

Máquina de cerco e carroça pedem um especialista. Sem Engenheiro a vila não monta nem conserta nenhuma das duas; com um só, ele é o gargalo e não pode estar em dois lugares.

### Estado hoje

`Profession.SiegeEngineer` ("Engenheiro de cerco"): ensina a equipe a até 8 blocos (`SiegeEngines.Taught`) e tem manejo próprio. Balista (3 toras, 1 barra de ferro) e catapulta (4 toras, 3 pedras) são `ObjectBuild` que qualquer morador monta. O esquadro é feito pelo Carpinteiro.

### Regras (`EngineerRules`)

1. O ofício passa a se chamar **Engenheiro**.
2. **Montar.** Balista e catapulta só são montadas por um Engenheiro. Carregadores levam o material; a montagem é dele, no lugar: balista 40 s, catapulta 60 s. Cada nível dele tira 10% do tempo, até 30%.
3. **Consertar.** Máquina de cerco quebrada e carroça quebrada (H2-2) só são consertadas por Engenheiro. Custo e a regra "nada se conserta sob ataque" não mudam.
4. **Mover.** Na ficha da máquina, **Desmontar**: o Engenheiro leva metade do tempo de montagem e o material volta inteiro para o chão. Remontar em outro lugar é uma montagem nova.
5. **Carroça.** É dele na bancada, como já está em H2-2.
6. **Mão do mestre.** A máquina guarda o nível de quem a montou: +5% de alcance por nível, até +15%. Aparece na ficha da máquina.
7. **Experiência.** Montar, consertar e desmontar dão experiência de Engenheiro, além do ensino de hoje.
8. **Sem Engenheiro.** A peça fica com o material entregue e o motivo "precisa de um Engenheiro" no contorno e na ficha. Não há substituto.
9. Operar continua de qualquer morador, e o ensino não muda.

### Save

Nível de quem montou, em cada máquina (1 byte).

### Tela

Sem tela nova: motivo de bloqueio na peça, linha "Montada por … (+10% alcance)" na ficha, botão Desmontar.

### Bordas

- O Engenheiro cai no meio da montagem: o progresso fica, e outro Engenheiro continua.
- Engenheiro tripulando uma máquina não sai para montar outra enquanto houver inimigo à vista.
- Desmontar com equipe no posto: a equipe é liberada.
- Máquina em posto avançado: precisa de um Engenheiro que ande até lá (BASE-2); não precisa morar lá.

### Aceite

1. Sem Engenheiro, uma balista com todo o material no lugar não é montada e mostra o motivo.
2. Com Engenheiro, é montada em 40 s; com Engenheiro de nível 3, em 28 s e com alcance 13,8 (12 × 1,15).
3. Trabalhador não conserta máquina quebrada; Engenheiro conserta.
4. Desmontar devolve todo o material.
5. Ida e volta no save de uma máquina meio montada e de uma com nível de mestre.

---

## Parte C · Expedição em grupo

> **Mudado por BASE-4 (18/12):** com o mundo maior não existe mais "além da borda". O grupo viaja de verdade até 5 regiões além da última conhecida no rumo escolhido e volta; a duração é a da viagem mais meio dia no destino; não há `Away`. Onde este texto fala em borda, sumir e 2 dias fixos, vale BASE-4, Parte C. Papéis, provisões por dia, pilhas e perigo ficam como estão aqui.

### Decisão

Quem mandar com o cartógrafo. Cada acompanhante traz mais e torna a viagem mais segura, mas fica dois dias sem trabalhar e sem defender a vila, e consome provisão.

### Laço

O jogador escolhe direção e grupo → o grupo pega provisões e anda até a borda do mapa → some além dela por 2 dias → volta pela borda e anda para casa carregando o que achou → o diário conta o que houve com cada um.

### Estado hoje

`Journeys.Send` (`Journeys.cs`): só o cartógrafo, sozinho. Ganha `Away` onde está, sem andar; 2 dias depois reaparece no mesmo ponto com duas pilhas sorteadas largadas no chão, e as regiões ficam conhecidas. Não leva comida, não corre perigo.

### Regras (`JourneyRules`)

**O grupo**

- 1 cartógrafo, obrigatório, e até 3 acompanhantes adultos de qualquer ofício.
- Enquanto fora, ninguém do grupo conta na defesa, na milícia ou no trabalho.

**Provisões**

- 1 comida por pessoa por dia: 2 por pessoa. Cada um pega a sua no estoque antes de partir. Sem comida que chegue, o grupo não parte, e a janela diz quanto falta.
- Com Caçador no grupo, metade (arredondando para cima).

**Ida e volta, à vista**

1. O grupo se junta no estandarte e viaja até a borda do mapa na direção escolhida (`TravelGroup`, BASE-2). Pode ser visto e emboscado nesse trecho, como qualquer grupo.
2. Na borda, todos ganham `Away` por 2 dias. Este é o único trecho sem corpo no mundo, porque além da borda não existe terreno.
3. Voltam pela mesma borda e viajam até o estandarte. Cada um traz na mão uma pilha do que foi achado e a deixa no estoque.

**O que trazem**

O cartógrafo sempre revela as regiões, como hoje (faixa de 3 de fundo por 3 de largura na direção escolhida). Os achados são pilhas, uma por membro que tenha o que trazer:

| No grupo | Traz |
| --- | --- |
| Cartógrafo | 1 pilha sorteada da lista de hoje (2 a 4 unidades) |
| Minerador | 1 pilha de minério: ferro, cobre ou prata (3 a 5) |
| Caçador | 1 pilha de couro ou carne (3 a 5), e corta as provisões pela metade |
| Lavrador | 1 pilha de mudas (2 a 3) |
| Curandeiro | 1 pilha de ervas (3 a 5), e trata feridos na estrada |
| Lutador (Guarda, Arqueiro, Cavaleiro) | Nada; enfrenta os perigos |
| Outro ofício | 1 pilha sorteada da lista de hoje (1 a 2) |

Dois do mesmo ofício trazem duas pilhas.

**Perigo**

Uma rolagem por dia fora (duas por expedição): 20% de chance de perigo. Na dificuldade Pacífica, 0%; na Desafiador, 30%.

| Situação | Resultado |
| --- | --- |
| Há lutador no grupo | O grupo vence. 30% de um lutador voltar ferido, com metade da vida. |
| Sem lutador | Um membro sorteado volta ferido, com 30% da vida, e o grupo perde uma pilha. |
| Sem lutador e sem curandeiro | O mesmo, e o ferido tem 25% de chance de morrer na estrada. |

Com curandeiro, todo ferido volta com 20% de vida a mais.

Se o cartógrafo morre, o grupo volta na hora com o que tem, e as regiões não são reveladas.

**Na volta**

- Diário: uma entrada com quem foi, o que cada um trouxe e o que aconteceu.
- Todos ganham o feito "Explorou" e o pensamento de volta de viagem (hoje só o cartógrafo).
- Primeiro contato com vila vizinha: como hoje (`Journeys.Meet`).

### Save

Grupo de ida ou de volta (`TravelGroup`); os `Away` com membros, direção e retorno; perigos já rolados, feridas e pilhas de cada um.

### Tela (mockup antes do código)

Janela de expedição: as 8 direções com o que já se conhece; lista de moradores com o que cada ofício acrescenta ao lado do nome; provisões necessárias × em estoque; dia de retorno. Botão Partir apagado com o motivo.

### Bordas

- O grupo é emboscado na ida e o cartógrafo cai: os de pé o socorrem e todos voltam; a expedição acaba.
- Na volta, alguém chega ferido e não consegue carregar: a pilha dele fica na borda, no chão, para um carregador buscar.
- Estandarte tomado ou vila derrotada enquanto estão fora: voltam para o assentamento de pé mais perto.
- Salvar com o grupo além da borda: retoma com o mesmo tempo restante e os mesmos resultados já rolados.
- Só um grupo de expedição por cartógrafo; dois cartógrafos podem sair em duas direções.

### Arte

Trouxa de viagem nas costas (opcional). Provisório: nada.

### Aceite

1. O cartógrafo sozinho anda até a borda antes de sumir, e volta andando da borda com a pilha na mão.
2. Sem comida para o grupo, não parte, e a janela mostra quanto falta.
3. Grupo com minerador e caçador volta com 3 pilhas, uma delas de minério e uma de couro ou carne, e levou metade das provisões.
4. Com perigo forçado e sem lutador, um membro volta ferido e falta uma pilha; com guarda, ninguém perde pilha.
5. Com perigo forçado, sem lutador e sem curandeiro, e a rolagem de morte forçada, o membro não volta e a vila é avisada.
6. Ninguém do grupo é contado na defesa enquanto fora.
7. Ida e volta no save: grupo andando até a borda; grupo além da borda; grupo voltando com pilhas.

---

## Fora

Lobo de guarda que luta e pode morrer (vai com a especificação de fauna e rebanho); treino de milícia em tempo de paz; armadura própria de milícia; patente ou capitão; máquina de cerco levada a campo contra o acampamento; aríete e torre de cerco; expedição com escolha de duração ou destino dentro da região; acampamento de expedição visível; trazer morador novo ou animal de uma expedição.
