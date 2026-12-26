# EXTRA-4 · Minimapa, grupos no mapa e chamar de volta

Três peças de interface que o Felipe pediu em 22/12, ao ver a lista do que o jogo não tem: um minimapa fixo na tela; o marcador de cada grupo em viagem e de cada carroça, no mapa e no minimapa; e o botão de chamar de volta um grupo que já saiu. O jogo já sabe onde cada grupo está e já sabe dar meia-volta; de regra nova só entram as duas escolhas de volta: sair da luta e voltar pela rota mais rápida. **Aprovada em 22/12 e implementada em 26/12** (o que ficou de fora está na linha dela no README).

Muda duas linhas da tabela de decisões do README: H3-5 "Há minimapa fixo no HUD? Não" passa a sim, e a lacuna de BASE-2 "falta o marcador do grupo no mapa e o botão de chamar de volta" fecha aqui.

## Decidido em 22/12

1. O minimapa fica no canto inferior direito, quadrado e recolhível.
2. Ele pinta a pintura do mapa da H3-5 Parte D, que **entra neste lote** (seção "A pintura do mapa").
3. Todo grupo mandado pelo jogador pode ser chamado de volta.
4. Com o grupo em luta, **o jogador escolhe na hora**: voltar quando a luta acabar, ou voltar agora. Cada opção mostra o que custa.
5. **O jogador escolhe o caminho da volta**: a mesma rota, ou a mais rápida disponível, com as horas de cada uma.
6. Grupos dos outros só aparecem se vistos, e somem 2 horas depois da última vista.

## O que existe hoje (lido no código em 22/12)

- **Mapa** (`GameUI.Hud.cs`, `MapTab`, em Cidade › Mapa): grade de regiões de 64 blocos. Marca a vila (bandeira), vilas vizinhas conhecidas (placa), postos e cidades ("P", "C"), posto tomado ("O" e os dias), a floresta ancestral ("F" na cor da faixa) e tocas achadas ("L", "U"). Clicar leva a câmera. **Não mostra nenhum grupo, nenhuma carroça, nenhuma rota.** Não há minimapa (H3-5: "Minimapa. Não entra.").
- **H3-5 Parte D** (mapa aproximado, camadas Território, Vizinhos, Ameaças, Rotas, Gente, Recursos, marcadores do jogador): especificada, **sem código** (LACUNAS T-026 e I-014).
- **Onde o grupo está** (`Travel.cs`, `TravelGroup`): a rota célula a célula (`TravelStep`) e o quanto já andou (`Progress`); estado (`Asleep`, `Blocked`, `Replanning`, `Homeward`, encontro em `Meeting`), tarefa (`TravelErrand`: `Deliver`, `Works`, `Expedition`, `Assault`, `Help`, `Rescue`, `Embassy`, `Tribute`, `Home` e os dos outros), facção e nome do destino. A ficha do aldeão já escreve "em viagem para X (40%)".
- **Chamar de volta** (`Travel.Recall`): marca `Recalled`; no próximo passo do `TravelSystem` o grupo faz `TurnBack` ("volta para a vila"). Hoje só três lugares a usam: o botão "Chamar de volta" da **carroça de entrega** a uma vila vizinha (`GameUI.Town.cs`, `Trade.RecallCart`), o Recuar do ataque ao acampamento (`CampAssault.cs`) e o grupo da expedição que perdeu o cartógrafo (`Journeys.cs`). O "Chamar de volta" da janela Postos (`Outposts.Recall`) é outra coisa: traz um morador do posto para a vila.
- **Telas já escolhidas**: `Mapa-Grupos-A` (20/12: pinos com nome e horas, "Caetano · 5 h", "expedição · 3", trecho conhecido, camadas caminhos, grupos fora, perigos, recursos), `Carroca-A` (com "Seguir" e "Chamar de volta"; a escolha entre Carroça A e B segue em aberto, LACUNAS F-018), `Atacar-Fora-A` (grupo fora). HUD B pelo guia: resumo no canto superior esquerdo, relógio e alertas à direita, barra de estandartes no centro de baixo.
- **EXTRA-2** (rota por pontos, aprovada, em implementação noutro ramo): o marcador do grupo anda sobre a linha dos pontos, os pontos passados ficam apagados, e a meia-volta continua sendo a de hoje.

## A proposta

### A pintura do mapa (H3-5 Parte D, neste lote)

- **O que é**: uma imagem do mundo visto de cima, com uma cor e uma altura por célula de 4 × 4 blocos. A cor é a do material de cima (grama, pedra, areia, neve, água e os blocos dos lugares especiais), mais clara nas alturas.
- **O que se pinta**: só a coluna que a câmera já desenhou ou onde um aldeão do jogador já esteve, inclusive quem viaja (as colunas da rota por onde o grupo passou). O resto fica coberto.
- **Quando**: ao carregar ou mudar uma coluna que está à vista, em fila de até `PaintPerFrame` colunas por quadro. Nunca se refaz a imagem inteira por quadro. Coluna que muda longe da vista fica com a pintura antiga até ser vista de novo.
- **Tamanho**: no mundo Grande (3 072 blocos) são 768 × 768 células de 2 bytes, cerca de 1,2 MB. Vai no save, só as colunas vistas.
- **Mapa grande**: a grade de regiões de hoje continua como a visão mais afastada; a roda do rato aproxima até 1 ponto = 4 blocos, já com a pintura. Entram as camadas **Território, Vizinhos, Ameaças** e **Gente** (com a rota de quem está fora), com as regras de conhecimento de H3-5. Ficam com a H3-5: a camada Recursos, estradas e trilhas como camada, e os marcadores com nome postos pelo jogador.

### Minimapa

1. Um painel quadrado fixo no canto inferior direito, com a moldura de painel do guia, cabeçalho só com o nome do lugar que a câmera olha e o botão de recolher. A tecla X (livre hoje; M é Minerar; configurável em `KeyMap`) recolhe e abre. Não cobre a barra B nem a ficha lateral: com a ficha aberta, ele sobe para cima dela.
2. Pinta a pintura acima. Norte para cima, sempre; a câmera aparece como o trapézio do chão que ela olha, em mel.
3. Duas escalas, trocadas pela roda do rato sobre o minimapa: perto (1 ponto = 2 blocos, cerca de 400 blocos de lado) e longe (1 ponto = 8 blocos, cerca de 1 600). Ele acompanha a câmera; não se arrasta.
4. Mostra os mesmos marcadores do mapa grande, com as mesmas camadas ligadas (a escolha é uma só e fica nas opções): estandarte, postos e cidades, vilas vizinhas conhecidas, grupos e carroças (abaixo), ameaças vistas. Só ícone; o nome aparece ao passar o rato.
5. Clique no chão leva a câmera até lá; clique num marcador abre a ficha dele (como no mapa grande, H3-5). Duplo clique abre o mapa grande centrado ali.

### Marcador do grupo e da carroça

6. Todo grupo em viagem da facção da vila tem um **marcador** no mapa e no minimapa, na célula da rota em que está (`Progress`), ou na posição do primeiro membro quando eles andam numa área viva. O ícone diz a tarefa (carroça, expedição, frente de obra, ataque, ajuda, socorro, emissário, tributo, mudança); ao lado, o número de pessoas e as horas que faltam ("5 h"), como em `Mapa-Grupos-A`.
7. O estado vai numa palavra no pino e na dica: a caminho, voltando, planejando, comendo, dormindo, em luta, parado (com o motivo do planejador: sem caminho, caminho cortado, falta madeira, nevasca). Parado e em luta têm a borda em terracota; voltando, em creme.
8. Ao passar o rato ou selecionar o pino, a rota que falta aparece tracejada em mel (só o trecho à frente) e, com EXTRA-2, os pontos que faltam numerados.
9. **Carroça**: a que está num grupo usa o pino do grupo com o ícone de carroça e o nome do condutor. A carroça parada fora de assentamento tem **pino próprio e fixo**, no mapa e no minimapa, com o motivo ("sem condutor", "quebrada") e a carga que ficou ("14 pilhas"). O pino da quebrada (EXTRA-8) traz as ordens dela: Mandar conserto, Buscar a carga, Largar. Ele fica até a carroça ser consertada ou trazida. A carroça estacionada dentro de um assentamento não aparece: é do lugar.
10. Grupos dos outros: orcs, bando de estrada, caravana vizinha, enviado vizinho, clã em migração, só pela regra de H3-5 (visto por alguém do jogador; some 2 horas depois da última vista). Nunca se mostra o que ninguém viu.
11. **Seguir**: no pino e na ficha do grupo, como em `Carroca-A`. A câmera acompanha o grupo; onde a câmera desenha o chão, o grupo já é desenhado andando na rota (BASE-2). Qualquer movimento de câmera do jogador encerra o Seguir.

### Chamar de volta

12. "Chamar de volta" fica na ficha do grupo (padrão `Atacar-Fora-A`, a ficha lateral que acompanha o alvo), no menu do pino e na linha "em viagem" da ficha do aldeão. Clicar abre, no mesmo lugar, as escolhas das regras 16 e 17 que couberem; sem escolha a fazer, chama na hora. A base é o `Travel.Recall` de hoje.
13. O botão diz o que se perde antes de clicar, numa linha de custo, sem frase explicativa. Por tarefa:

| Tarefa | Chamado a caminho | Chamado no destino |
| --- | --- | --- |
| Entrega a vizinho | A carga volta inteira (é o `Trade.RecallCart` de hoje) | — (a entrega se paga na chegada) |
| Linha do posto ou cidade | A carga volta; a viagem não conta para a carta (H3-1) | — |
| Frente de obra | Volta com o material | "Encerrar obra": a obra fica incompleta, com o que falta (regra de H2-2) |
| Expedição | Volta sem pilhas; as regiões da rota até ali ficam conhecidas | Explorando: volta sem as pilhas (o sorteio é no fim do meio dia) |
| Reforço, retomada, ajuda | Volta; o posto ou a carroça ficam como estão | Igual |
| Socorro a vizinho | Conta como socorro ignorado (−0,03; aliado −0,15) | — |
| Emissário | A proposta não é entregue; presente e moedas voltam | — |
| Tributo | A comida volta; os 6 dias não começam a contar | — |
| Mudança para posto | Continua morando onde morava | — |

14. Apagado, com o motivo: "já voltando". Planejando não bloqueia: o envio é desfeito. Grupos que o jogo manda sozinho (o condutor buscando uma carroça, o despacho do prefeito, os guardas aliados de H3-2) não têm o botão.
15. Chamar de volta não é desfeito: para seguir viagem, manda-se de novo. É uma ordem só por grupo; o diário registra "X chamado de volta".
16. **Em luta, duas opções**, cada uma com o seu custo ao lado:
    - **Voltar quando a luta acabar**: ninguém larga a luta; o grupo vira sozinho quando o encontro termina. Mostra quantos estão de pé e feridos dos dois lados. O botão passa a "volta depois da luta", e a outra opção continua à mão.
    - **Voltar agora**: quem está de pé larga a luta e anda até a estrada. Cada um leva um caído, o mais perto; quem sobrar caído fica e vale a regra de cativo. A carroça só sai com o condutor de pé; as pilhas no chão ficam. Os orcs batem em quem sai e perseguem até `FleeChase` blocos. Mostra "2 ficam caídos", "carroça fica", "5 pilhas ficam". Na estrada, o mesmo bando não abre outro encontro com o grupo por `FleeGrace`.
17. **O caminho da volta, duas opções**, com as horas de cada uma:
    - **Mesma rota**: a meia-volta de hoje, ao contrário do que andou ("mesma rota · 5 h"). Está pronta na hora.
    - **Mais rápida**: rota nova de onde o grupo está até em casa, planejada em segundo plano ("calculando…" até chegar; "mais rápida · 3 h 20"). Mostra também toras de escada e trecho conhecido dos orcs, se houver. Parte do último da fila, como o caminho cortado; ninguém salta. Ignora os pontos da EXTRA-2.
    - Diferença menor que `SameRoute`, ou nenhuma rota melhor: só a mesma rota aparece. Escolhida a mais rápida e cortada no meio, vale a regra do caminho cortado.
    - Em luta, escolhe-se o caminho junto. Esta regra completa a regra 12 da EXTRA-2, que só previa a meia-volta.

## Números (`MapRules`, tabela nova; todos de teste)

| Nome | Valor | O que é |
| --- | --- | --- |
| `MiniPixels` | 200 px (a 1×) | Lado do minimapa |
| `MiniNear`, `MiniFar` | 2 e 8 blocos por ponto | As duas escalas |
| `MiniRepaint` | 8 blocos | A câmera anda isso e o recorte do minimapa é refeito |
| `PinRefresh` | 0,5 s (tempo real) | Releitura da posição dos pinos |
| `OtherFade` | 2 h de jogo | Pino de grupo dos outros some depois da última vista (o de H3-5) |
| `PaintCell` | 4 × 4 blocos | A célula da pintura (a de H3-5) |
| `PaintPerFrame` | 4 colunas de 16 × 16 | Teto da pintura por quadro |
| `FleeChase` | 20 blocos | Até onde os orcs perseguem quem saiu da luta |
| `FleeGrace` | 1 h de jogo | O mesmo bando não reabre o encontro |
| `SameRoute` | 10 min de jogo | Diferença abaixo disso: só a mesma rota aparece |

## O que o jogador vê e faz

- O minimapa no canto, desde o primeiro dia: o estandarte, o que já foi visto, a câmera.
- Com a primeira carroça ou a primeira expedição (por volta do dia 3 a 10), um pino anda no minimapa. Passar o rato mostra a rota; clicar abre a ficha do grupo, com Seguir e Chamar de volta.
- Componentes do guia, sem tela nova para votar: pinos do `Mapa-Grupos-A`; ficha lateral do grupo do `Atacar-Fora-A`; linha de custo para o que se perde ao chamar; ícones 36 × 36 do atlas.

## Casos de borda

- **Save no meio**: `Recalled` já vai no save (`Travel.cs`); entram a pintura, "volta depois da luta", o caminho escolhido e a volta em planejamento (recomeça do mesmo ponto). Minimapa aberto, escala e camadas vão nas opções, não no save. Seguir não é salvo.
- **Grupo sem rota ainda** (planejando no segundo plano): o pino fica onde ele espera, com "planejando"; chamado, desfaz o envio e todos voltam ao trabalho.
- **Grupo atravessando uma área viva**: o pino segue o primeiro membro no chão; ao voltar à estrada, a rota.
- **Chamado para casa e a rota mais rápida não vem** (sem caminho): fica a mesma rota.
- **Todos caídos na luta**: não há quem chamar; o botão diz "ninguém de pé".
- **Viagem dentro de um assentamento** (mesma área na ida e na volta, caminhada comum): não é grupo, não tem pino.
- **Carroça da cidade com prefeito**: a linha do imposto é como a do posto; chamada de volta, o cofre do imposto (H3-1) volta à cidade na carga, e a viagem não conta como ligação.
- **Grupo cujo destino deixa de existir**: o jogo já o faz voltar; o pino passa a "voltando".
- **Dificuldade**: nada muda. Pacífico tem os mesmos pinos.
- **Muitos grupos**: até 20 pinos da vila e 20 dos outros; passando disso, os mais longe da câmera viram um número no canto do minimapa.

## O que NÃO entra

- Ordens pelo minimapa (marcar corte, mina, ponto de reunião) e arrastar o minimapa.
- Minimapa girando com a câmera, em 3D ou com relevo sombreado.
- Desfazer o chamar de volta, mudar o destino de um grupo na estrada (EXTRA-2 cuida só dos pontos).
- Corpo no chão de quem morre em viagem (LACUNAS M-001; ver EXTRA-6).

## Critérios de aceite

1. O minimapa abre e recolhe com X; a escolha sobrevive a fechar e abrir o jogo.
2. Coluna nunca desenhada nem pisada não aparece no minimapa; depois de a câmera passar, aparece (o critério 8 de H3-5).
3. Uma carroça mandada a um posto a 300 blocos tem um pino que avança pela rota; a 50% do caminho o pino está a menos de 8 blocos da célula `rota[Progress]`.
4. O pino mostra a tarefa, o número de pessoas e as horas; dormindo, comendo, parado e em luta aparecem na palavra do estado.
5. Um bando orc na estrada que ninguém viu não tem pino; visto por um vigia, aparece e some 2 horas depois.
6. Clicar no pino abre a ficha do grupo; Seguir mantém a câmera sobre ele até o jogador mexer na câmera.
7. Chamar de volta uma expedição a caminho: o grupo vira, volta sem pilhas e as regiões andadas ficam conhecidas.
8. Chamar de volta um emissário: a relação com a vila não muda e o presente volta ao estoque.
9. Em luta, "voltar quando a luta acabar": ninguém larga a luta e, acabado o encontro, o grupo vira sem novo clique.
10. Em luta, "voltar agora" com 3 de pé e 4 caídos: 3 caídos vão carregados, 1 fica, como a opção mostrou; o grupo entra na estrada e o mesmo bando não o prende de novo em 1 hora.
11. Carroça quebrada (EXTRA-8) ou sem condutor fora da vila tem pino fixo com o motivo.
12. Grupo que deu a volta num lago por pontos (EXTRA-2) e é chamado: a mesma rota é o que andou, ao contrário; a mais rápida chega antes, com erro de até 10% nas horas mostradas.
13. Rota mais rápida não achada ou só 5 minutos melhor: aparece só a mesma rota.
14. Ida e volta no save: pintura; "volta depois da luta"; volta em planejamento; grupo chamado de volta antes de virar; grupo voltando; carroça parada fora com pino.
15. Com 100 aldeões e 10 grupos na estrada, minimapa e pinos custam menos de 0,2 ms por quadro em média (pintura só por evento, pinos a 2 Hz).

Roteiro manual (10 min): abrir uma partida, ver o minimapa pintar enquanto a câmera anda; mandar a carroça e acompanhar o pino; passar o rato e ver a rota; Seguir até ela sair da vista; chamar de volta e comparar as duas rotas e as horas; numa emboscada, abrir as duas opções e voltar agora.

## Dependências e ordem

- BASE-2 e H2-2: no jogo. H3-5 Parte D: a pintura e quatro camadas entram aqui; o resto fica com ela. EXTRA-2: o pino segue os pontos; a regra 17 completa a volta dela. EXTRA-8 usa o pino da carroça quebrada; EXTRA-5 usa a ficha do grupo para mostrar a água levada.
- Ordem sugerida entre as cinco: **EXTRA-4 primeiro** (só interface, e as outras usam o pino e a ficha do grupo), depois EXTRA-7, EXTRA-8, EXTRA-5 e EXTRA-6.
- Arte (aprovar antes): oito ícones de tarefa para o pino (36 × 36, pixel art, quadrados), o pino de carroça parada e o de quebrada, o trapézio da câmera. As cores da pintura saem dos blocos. Provisório: os ícones do atlas que existem (a bolsa, o mapa, a espada, o S30 de "em viagem").

## Custo

**G**: a pintura do mapa entra junto, e a saída da luta e a rota mais rápida são regra nova.
