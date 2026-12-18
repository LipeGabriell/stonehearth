# Horizonte 2 · prometido × entregue

Conferido no código em 18/12. "Prometido" vem de `DIRECAO_DE_ALINHAMENTO.md` (seção 5, Horizonte 2). Nada aqui foi visto em jogo; o estado é o que o código e os testes de regra mostram.

Objetivo do horizonte: dar corpo físico aos vizinhos e tornar a expansão territorial estratégica.

## Entregue

| Prometido | Onde está | Observação |
| --- | --- | --- |
| Vizinhos no mapa contínuo | `Towns.cs`, `TownLots.cs` | Até 3 vilas, a 36–45% do tamanho do mundo. Ganham casas de voxel no terreno quando a área carrega (2 a 6), mesmo sem ninguém da vila tê-las encontrado (decidido em 18/12: basta levar a câmera até lá). Comércio e crescimento só depois de uma expedição encontrá-las. |
| Carroça percorre rota real | `CartRoutes.cs` (`CartRouteJob`), `AdvanceCaravans` | Rota calculada sobre o terreno, refeita quando o jogador mexe no caminho. Entrega paga só na chegada. |
| Carroça não trava para sempre | `Trade.RecallCart`, `BlockedPatience` | Volta sozinha depois de 1 dia bloqueada; há botão para chamar de volta. |
| Regra de subir no máximo 1 | `CanCartStep` (`Outposts.cs`) | Vale para a carroça do posto. A de comércio relaxa com guincho e balsa (ver "Parcial"). |
| Comércio com preço que reage | `MarketExchange.cs` | Preço muda com o que a vila produz, a relação e a oferta e procura do dia. |
| Caravanas vizinhas visitam | `VisitingCart`, `SendTrader` | A carroça vem pela estrada; perto do estandarte vira um mascate que negocia e pode pedir para morar na vila. |
| Tratado e postura da vila | `Towns.cs`, `TownRank.cs` | Tratado com relação ≥ 0,6; três posturas mudam preço e ganho de relação. |
| Seca que a irrigação resolve | `Weather.cs`, `CropGrowthJob.cs` | Crescimento ×0,4 na seca; canteiro com água viva ao lado cresce normal; lavrador rega à mão. |
| Resfriado e enfermaria | `Health.cs` | Chuva sem abrigo dá resfriado; cama de enfermaria cura em dobro; chá cura na hora. |
| Enxugamento dos ofícios | `ColonyComponents.cs` | 18 ofícios e o trabalhador (feito em 18/12). |
| Lobo domado pelo pastor | `WolfTraining` (`WildFauna.cs`) | Pastor ou caçador experiente doma; o lobo patrulha até um ponto. |

## Parcial

| Prometido | O que existe | O que falta |
| --- | --- | --- |
| Postos avançados como sub-base | `Outposts.Found`: um botão cria o posto num lugar escolhido pelo jogo; custa 12 toras e 1 carrinho de mão, tirados do estoque | Ninguém constrói: não há obra, voxel nem aldeão andando até lá. Só existe o tipo mineiro. |
| Equipe fixa | Até 4 moradores (6 na cidade satélite) | São teleportados para lá e de volta. No posto, fome e sono são ajustados por fórmula; ninguém anda, e não há caminho pelo qual alguém morra lá. |
| Linha automática de suprimento | Carroça leva comida e picareta a cada 1/12 de dia e traz o minério | A carga é contador. Sem comida o posto só para de minerar; não há deserção nem perda. |
| Posto ameaçado | A menos de 30 blocos do acampamento orc fica "contestado": para de minerar e a carroça para | Não pode ser danificado, ocupado, perdido nem retomado. Lobos não o afetam. |
| Carroça exige estrada e ponte | Só a regra de subida | Estrada não muda custo nem velocidade da carroça (só do aldeão). Ponte não existe como peça: qualquer chão sólido sobre a água serve. Guincho (desce até 13 blocos) e balsa relaxam a regra para a carroça de comércio. |
| Caravanas vizinhas com guardas | A caravana tem um número "guarda = 1" | Não há guarda como personagem. Ninguém conduz a carroça. |
| Intervir em emboscadas | Botão "mandar ajuda" faz o lutador mais próximo andar até a carroça | A emboscada é um relógio de 1 hora com uma reserva de 10 de vida; o orc é só desenhado. Só acontece a 12 blocos do único acampamento orc. O lutador nunca cai abaixo de 20% de vida. |
| Caravanas próprias com escolta | Escolta existe para a carroça do posto | A carroça de comércio com as vilas vizinhas não aceita escolta. |
| Vizinhos simulados | População +1 ou +2 por dia, prosperidade que decai, relação que sobe sozinha | Nenhum morador nas casas. Dois "quereres" fixos por vila. As vilas não interagem entre si nem disputam nada com o jogador. |
| Seca prolongada que valoriza represa e aqueduto | Evento fixo nos 2 primeiros dias do verão, 3 a 4 dias | Não sai de simulação de clima. Só afeta lavoura: poço, rio e a simulação de água não diminuem, então represa e aqueduto valem só como "canal ao lado do canteiro". |
| Doenças | Resfriado (aldeão) e doença de rebanho | Sem contágio, sem gravidade, sem morte. A do rebanho é curada por botão: basta ter um curandeiro e 1 chá, ninguém anda até o cercado. Sem teste. |
| Engenheiro para carroças e cerco | Ensina a equipe das máquinas e aprende manejo | Não é ele quem constrói máquinas de cerco nem carroças; qualquer um monta. |
| Curtidor logístico | Uma receita: curtir couro | Nenhuma função em logística (arreio, alforje, lona de carroça). |

## Não entregue

| Prometido | Estado |
| --- | --- |
| Tipos de posto (florestal, fronteiriço, comercial, militar) | Só o mineiro. |
| Grupos de expedição com vários papéis | Só o cartógrafo parte, sozinho (`Journeys.Send`). |
| Milícia convocada | Civil com Coragem ≥ 50 luta sozinho quando há ataque; não há convocação, arma de milícia nem custo. |
| Diplomacia além do comércio | Sem aliança, rivalidade, disputa por recurso ou patrulha rival. |
| Lobo de guarda que luta e pode morrer | Não conferido de novo nesta rodada. Na auditoria de dezembro era uma aura sem vida própria; conferir antes de especificar. |

## Especificações que fecham o horizonte

Em ordem de dependência:

1. **Posto avançado construído e habitado.** Decidido em 18/12: o jogador escolhe o lugar, e o posto é uma vila pequena de verdade, que ele constrói e edita como a principal; os aldeões andam até lá, moram, comem e dormem. Depende de `BASE-areas-distantes.md`.
2. **Carroça com condutor, estrada e ponte.** Alguém conduz; estrada muda velocidade; ponte é peça; rampa e ponte substituem guincho e balsa (decidido em 18/12).
3. **Emboscada como combate de verdade.** Orcs reais na estrada, com as regras de combate da vila; escolta para qualquer carroça; guardas da caravana vizinha como personagens. Depende de H1-1 e H1-2 (de onde vêm os orcs).
4. **Posto atacado, perdido e retomado.** Depende de 1 e de H1-2.
5. **Seca e doença com consequência.** Seca saindo do clima e baixando água de verdade; doença com contágio e tratamento feito por alguém no lugar.
6. **Milícia, engenheiro que constrói e expedição em grupo.** Os três restos de ofício.

Vizinhos com moradores e diplomacia ficam para o Horizonte 3, junto de capital e governo: sozinhos não mudam nenhuma decisão do jogador agora.
