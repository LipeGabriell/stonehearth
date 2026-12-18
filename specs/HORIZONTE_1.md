# Horizonte 1 · prometido × entregue

Conferido no código em 18/12, depois do lote de defesa. "Prometido" vem de `DIRECAO_DE_ALINHAMENTO.md` (seção 5, Horizonte 1) e do detalhe em `DIRECAO_DE_GAMEPLAY_E_MECANICAS.md` (orcs, fauna). Nada aqui foi visto em jogo; o estado é o que o código e os testes de regra mostram.

Objetivo do horizonte: resolver a sensação de "vila sem motivo para crescer", com perigo visível desde os primeiros minutos e base performática.

## Entregue

| Prometido | Onde está | Observação |
| --- | --- | --- |
| Caminhos em lote paralelo | `NavBatch.cs` (`IJobParallelFor`), usado por aldeões e patrulhas | Burst conferido pelo script de testes. |
| Aviso antes do ataque | `RaidWarning`, 6 h, mais cedo com vigia em torre | |
| Cervos e coelhos com população por região | `WildFauna.cs`, `Fauna.cs` | Fogem de aldeões e lobos; contagem por região limita a caça. |
| Caça ativa com carne e couro | `WildFauna.cs` | Cervo 2 carnes e 1 couro; urso 4 e 2; lobo 2 e nenhum couro. |
| Lobos atacam rebanho desprotegido | `WildFauna.cs` (`AtPen`, 10 s no cercado) | Cerca e portão barram animais selvagens. |
| Ferramentas de ferro | `Professions.IronTool`, velocidade 1,3 | |
| Coragem com função | `VillagerJobs.cs:777` (recua mais tarde), `Defense.cs:312` (civil com 50+ luta) | |
| Compaixão com função | Pastor e cozinheiro (aptidão), escolha de quem consola | Função fraca; ver "Parcial". |
| Save de acampamento, patrulhas e fauna | `GameSave.cs` | Posição do acampamento, ataques, patrulhas, fauna por região e animais soltos. |
| Muros, portas e portões que defendem | `Defense.cs`, `VoxelReader.Barred` | Feito no lote de defesa; não estava no texto do horizonte, mas é o que dá sentido a ele. |
| Combate com alvo e linha de visão | `Defense.cs` | Idem. |

## Parcial

| Prometido | O que existe | O que falta |
| --- | --- | --- |
| Acampamento orc real no terreno | Um ponto com uma pedra e 8 postes de tora (`MaintainCampAndPatrols`) | Não tem tendas, depósito, paliçada nem gente dentro. Não pode ser atacado, só "expulso" por soma de força. |
| Patrulhas visíveis | 2 orcs andando em círculo em volta do acampamento; avistam aldeão a 14 blocos e provocam o ataque | Não percorrem rotas, não caçam, não investigam obra nem posto, não recuam. Repostas assim que morrem, sem custo para o acampamento. |
| Gatilho reativo no lugar da espera cega | Patrulha que avista aldeão antecipa o ataque para meio dia depois | O primeiro ataque ainda vem por calendário se ninguém for avistado. Construir perto do acampamento não provoca nada. |
| Derrota definitiva com avisos | Chefe segura o estandarte por um tempo e a vila cai; mensagem ao começar a captura | A derrota não é salva (`ColonyDefeat` fora do `GameSave`): recarregar desfaz. Não há sinais de agravamento antes dela. |
| Lobos em matilha | Lobos andam juntos (`PackCenter`) e ganham um companheiro perto do primeiro | Sem território nem toca própria. Com zero lobos, um novo nasce a 65–100 blocos do estandarte: a matilha nunca acaba. |
| Ursos raros e territoriais | Sempre 1 urso no mundo | Reposto quando morre, a 80–110 blocos do estandarte. Não tem território nem relação com floresta ou montanha. |
| Função inicial de Compaixão | Aptidão de ofício e escolha de quem consola | Nenhum efeito que o jogador perceba ou decida em cima. |

## Não entregue

| Prometido | Estado |
| --- | --- |
| Atacantes saem do acampamento | Nascem a até 36 blocos do estandarte, na direção do acampamento (`SpawnRaid`). O acampamento não perde ninguém ao atacar nem recebe o saque de volta. |
| Sinais de presença (rastros, fogueiras, ruídos, relatos) | Só a mensagem "Batedores localizaram um acampamento". |
| Níveis de base (acampamento, fortificação, fortaleza) | Um tipo só, um por mundo. |
| Enfraquecer a base sem batalha frontal (depósitos, patrulhas, prisioneiros) | Matar patrulha não muda nada. Resgate de cativo existe como expedição cronometrada, não como ataque à base. |
| "Expulsar orcs" como combate | Soma de força contra força; marca `Cleared` e desliga ataques, patrulhas e emboscadas para sempre. |
| Consequências graduais (defesa parcial, ataques consecutivos) | Roubo, sequestro e peças quebradas existem. Não há queda de humor ou produção por ataques seguidos, nem dificuldade ligada à ameaça regional em vez do calendário. |
| Uivos e rastros de lobo | Não existem. |
| Cervos que migram entre regiões | População fixa por região. |

## Especificações que fecham o horizonte

Em ordem de dependência:

1. **Acampamento orc como lugar.** Estruturas, gente e depósito no terreno; atacantes e patrulhas saem dele e voltam com saque e cativos; pode ser atacado. Cobre "atacantes saem do acampamento", "acampamento real" e a base para os itens 2, 3 e 4.
2. **Patrulhas com propósito.** Rotas, reação a obra e posto, recuo, custo de reposição, sinais de presença.
3. **Expulsar orcs lutando.** Expedição física ao acampamento; enfraquecer antes (depósito, patrulhas, cativos); o que acontece depois de vencer.
4. **Derrota no estandarte.** Captura disputável, sinais de agravamento, derrota salva, e o que "recuperação difícil" quer dizer.
5. **Predadores com ecologia.** Tocas e território de matilha, urso por bioma, reposição lenta e finita, uivos e rastros, migração de cervos.

Decidido em 18/12: os níveis de base (fortificação, fortaleza) ficam para quando houver mais de um acampamento por mundo. As cinco especificações estão nesta pasta; ver `README.md`.
