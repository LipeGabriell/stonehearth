# H2-5 · Seca e doença com consequência

Independente das outras do Horizonte 2. Com posto (H2-1), vale por assentamento (BASE-3).

## Decisão

Seca: quanto investir em água guardada (represa, canal, poço) antes de precisar. Doença: quando parar alguém de trabalhar, ter enfermaria e curandeiro, e não deixar um cercado apertado.

## Laço

Seca: dias sem chuva → os rios baixam e a previsão avisa → a lavoura sem água guardada rende menos, a roda d'água perde força → quem represou atravessa a seca; quem não, perde colheita.

Doença: alguém pega um resfriado e segue trabalhando → passa para quem dorme e come perto → sem descanso nem chá, vira febre → febre para a pessoa e exige o curandeiro ao lado dela → enfermaria separada corta o contágio.

## Estado hoje

- **Seca** (`Weather.cs:63–76`): nos 2 primeiros dias de todo verão o clima é forçado para `Drought` por 3 a 4 dias. Efeito só na lavoura: crescimento ×0,4 (`DroughtGrowth`), salvo canteiro com água viva ao lado (`CropGrowthJob.cs:30–52`) ou regado à mão (`VillagerJobs.cs:3310–3338`). Rios e nascentes (`WaterSpring`, `Water.cs:40`) não mudam.
- **Resfriado** (`Health.cs`): 3% por hora na chuva sem abrigo; trabalho ×0,85, passo ×0,9; passa em 2 dias, em 1 na cama de enfermaria; chá cura na hora. Não passa de um para outro.
- **Doença de rebanho** (`Animals.cs:72, 242–247`): cercado mal alimentado ou acima do teto adoece por 3 dias (sem ovo, lã nem cria). Cura por botão (`Pens.Treat`): basta existir um curandeiro e 1 chá. Sem teste.

## Regras · seca (`WeatherRules`, tabela nova)

### De onde vem

Um número do mundo, **Secura** (0 a 100), substitui o evento de calendário:

| Acontece | Secura |
| --- | --- |
| Dia sem chuva | +8 (verão: +12) |
| Dia com chuva | −35 (tempestade: −45) |
| Dia com neve | −10 |

Começa em 20. **Seca** é o estado com Secura ≥ 60; termina quando cai abaixo de 40. O clima deixa de sortear `Drought`: ele passa a ser consequência dos dias secos seguidos, que o sorteio normal já produz (mais no verão).

A previsão que já existe mostra a Secura esperada nos próximos dias e marca o dia em que a seca deve começar.

### O que a seca faz

| Efeito | Regra |
| --- | --- |
| Rios e nascentes | A vazão de toda nascente (`WaterSpring.RatePerStep`) é multiplicada por `1 − 0,7 × (Secura − 40) ÷ 60`, entre 1 e 0,3. Com Secura 100 o rio corre a 30%. Vale para as cabeceiras de rio e para as nascentes de represa. |
| Água parada | Não evapora. O que está represado continua lá: é isso que dá valor à represa. |
| Lavoura | Em seca, crescimento ×0,4, salvo água viva ao lado ou rega do dia (regras de hoje). Fora de seca, as regras de hoje. |
| Roda d'água | Nenhuma regra nova: ela já rende pela água que passa. Conferir no teste que a força cai junto com a vazão. |
| Presas | Em seca, cervos e coelhos não nascem (liga com H1-5: mais chance de matilha faminta). |

### Poço

Peça nova, feita pelo Pedreiro: 6 pedras e 1 tora, 1 bloco. Serve de fonte para a rega à mão em qualquer lugar. Tirar um balde leva 6 s; em seca, 12 s. Não alimenta canal nem roda. É a saída de quem não tem rio perto; represa e canal continuam melhores porque dispensam o lavrador de carregar balde.

## Regras · doença de aldeão (`HealthRules`, tabela nova)

### Resfriado

Como hoje, mais:

- **Contágio:** quem está resfriado passa para cada pessoa a até 3 blocos, sob o mesmo teto, com 5% de chance por hora. Ao ar livre não passa.
- **Enfermaria isola:** doente deitado em cama de enfermaria não passa para ninguém.
- **Imunidade:** quem sarou não pega de novo por 6 dias.

### Febre

Doença nova, mais séria.

| | Regra |
| --- | --- |
| Como surge | Um resfriado que chega ao fim sem a pessoa ter tomado chá nem dormido em cama (qualquer cama) em nenhuma das noites: 25% de virar febre. Contágio de febre: como o do resfriado, com 2% por hora. |
| Efeito | Não trabalha. Vai para a cama (de enfermaria, se houver; senão a dela; senão o chão) e fica. Come se a comida estiver a até 10 blocos; senão, com fome abaixo do limiar normal de comer, o curandeiro (na falta dele, qualquer morador livre) pega 1 comida no estoque, anda até a cama e entrega (3 s), e o doente come ali. Não regenera vida. |
| Tratamento | O Curandeiro anda até o doente e o trata: 10 s, 1 chá de ervas. Uma vez por dia. |
| Cura | 3 tratamentos. Em cama de enfermaria, 2. |
| Sem tratamento | A cada dia sem tratar, perde 10% da vida. Pode morrer. |
| Sem curandeiro | Qualquer morador trata, em 30 s, e esse tratamento vale meio. |
| Imunidade | 10 dias depois de sarar. |

O chá entra sozinho na fila de produção quando há doente e menos de 2 no estoque do assentamento (regra que já existe para o resfriado, estendida).

## Regras · doença de rebanho

- **Como surge:** como hoje (cercado mal alimentado ou acima do teto).
- **Contágio:** cercado doente passa para outro a até 6 blocos com 20% de chance por dia.
- **Tratamento:** sai o botão. O Curandeiro ou o Pastor anda até o cercado e trata: 20 s, 1 chá. Cura o cercado no dia seguinte.
- **Sem tratamento:** depois de 3 dias doente, morre 1 animal por dia, até tratar ou até o cercado ficar alimentado e dentro do teto por 2 dias seguidos.
- A tarefa de tratar aparece sozinha quando há cercado doente e chá no estoque; o jogador pode priorizá-la.

## Perto e longe

A Secura é do mundo. A vazão reduzida vale em toda nascente, carregada ou não (é um multiplicador lido quando a nascente roda). Doença segue o aldeão e o cercado, que só existem em área viva.

## Save

Secura; para cada aldeão: doença, gravidade, tratamentos recebidos, última vez tratado, imune até quando, e se dormiu em cama ou tomou chá no resfriado atual; para cada cercado: doente desde quando, tratado ou não.

## Tela

- Previsão do tempo (a que existe): linha de Secura e o dia previsto da seca.
- Aviso com pausa: início da seca; primeiro caso de febre; cercado doente há 2 dias.
- Ícone sobre o doente (o de resfriado que existe, e um para febre). Na ficha: doença, dias, tratamentos que faltam.
- Lista de moradores: filtro "doentes".
- Ficha do cercado: doente há N dias, e o motivo (fome ou aperto). Sai o botão Tratar.

Mudança em telas existentes: mockup da previsão e da ficha do doente.

## Bordas

- Seca no inverno: não acontece na prática (neve baixa a Secura), mas a regra não a proíbe.
- Mundo sem rio perto da vila: o poço é a saída; a especificação não garante rio.
- Represa cheia com a nascente a 30%: enche mais devagar, não esvazia sozinha.
- Curandeiro com febre: vale a regra de "sem curandeiro".
- Todos com febre: quem estiver menos mal (mais vida) levanta no máximo uma vez por dia de jogo, faz uma coisa (tratar quem tem menos vida; sem chá, comer) e volta para a cama.
- Doente sem cama livre: deita no chão; vale como "sem cama" para a chance de febre e não isola.
- Viajante (BASE-2) adoece no caminho: o grupo segue; conta como sem cama.
- Mascate e visitantes não pegam nem passam doença.
- Cercado com 1 animal: não adoece (regra de hoje, a partir de 2).

## Arte

Poço, ícone de febre. Provisório: anel de blocos de pedra; o ícone de resfriado em outra cor.

## Aceite

Seca:

1. Sete dias sem chuva no verão levam a Secura acima de 60 sem nenhum evento de calendário; dois dias de chuva a tiram.
2. Com Secura 100, uma nascente entrega 30% da vazão (tolerância de 5%); a água já represada não diminui.
3. Canteiro ao lado de canal alimentado por represa cresce normal em seca; o mesmo canteiro sem água cresce a 0,4.
4. Roda d'água num rio rende menos com Secura 100 do que com Secura 20.
5. Rega a partir do poço protege o canteiro por 1 dia e leva o dobro do tempo em seca.

Doença:

6. Resfriado passa a quem dorme a 3 blocos sob o mesmo teto, e não passa de quem está em cama de enfermaria.
7. Resfriado inteiro sem chá e sem cama vira febre na proporção esperada (teste com a chance em 1); com chá ou cama, nunca.
8. Febre: a pessoa não trabalha; três tratamentos do curandeiro, feitos ao lado dela, curam; sem tratamento a vida cai 10% por dia e ela morre.
9. Quem sarou não adoece de novo no prazo de imunidade.
10. Cercado doente só sara depois de alguém andar até ele com chá; não existe mais cura por botão. Sem tratamento, perde 1 animal por dia a partir do quarto.
11. Ida e volta no save: seca no meio; febre no segundo tratamento; cercado doente no terceiro dia.

Roteiro manual (15 min): acelerar um verão seco e ver o rio baixar e a previsão avisar; comparar um canteiro com canal de represa e um sem; deixar alguém resfriado trabalhando na chuva sem cama até virar febre; tratar com o curandeiro na enfermaria.

## Fora

Sede (aldeão beber água), evaporação, incêndio, enchente, poluição de água, peste trazida por viajantes, quarentena por ordem do jogador além da cama de enfermaria, remédios diferentes do chá.
