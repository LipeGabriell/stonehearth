# EXTRA-4 · Minimapa, grupos no mapa e chamar de volta

Três peças de interface que o Felipe pediu em 22/12, ao ver a lista do que o jogo não tem: um minimapa fixo na tela; o marcador de cada grupo em viagem e de cada carroça, no mapa e no minimapa; e o botão de chamar de volta um grupo que já saiu. Nenhuma regra de simulação muda: o jogo já sabe onde cada grupo está e já sabe dar meia-volta. **Spec para ler e aprovar: nada disto está implementado.**

Muda duas linhas da tabela de decisões do README: H3-5 "Há minimapa fixo no HUD? Não" passa a sim, e a lacuna de BASE-2 "falta o marcador do grupo no mapa e o botão de chamar de volta" fecha aqui.

## Para o Felipe decidir

A spec segue a primeira opção de cada pergunta.

1. **Onde fica o minimapa?** (a) Canto inferior direito, quadrado, recolhível com uma tecla (X). (b) Canto superior direito, abaixo da pilha de alertas.
2. **O que o minimapa pinta?** (a) A pintura do mapa aproximado de H3-5 (cor do chão por célula de 4 × 4 blocos, só o que já foi visto); essa parte de H3-5, que ainda não existe, entra junto com esta spec. (b) Só a grade de regiões de hoje, em miniatura: sai mais barato e diz pouco.
3. **Para quais grupos existe "Chamar de volta"?** (a) Todo grupo da vila que o jogador mandou: carroça, expedição, frente de obra, reforço e retomada de posto, ajuda na emboscada, socorro a vizinho, emissário, tributo, mudança para posto. O ataque ao acampamento continua com o Recuar que já tem. (b) Só carroça e expedição.
4. **Grupo chamado de volta no meio de um encontro (luta na estrada):** (a) o botão fica apagado com "em luta" e a ordem só vale quando o encontro acaba. (b) Vira na hora: quem luta larga a luta.
5. **Com caminho por pontos (EXTRA-2), por onde volta o grupo chamado?** (a) Pela meia-volta de hoje: refaz ao contrário o que já andou (é o que EXTRA-2 regra 12 já diz). (b) Por uma rota nova, a mais rápida de onde está até casa.
6. **Grupos dos outros (orcs, caravana vizinha) no minimapa:** (a) pela regra de H3-5: só se alguém do jogador viu, e somem 2 horas depois da última vista. (b) Nunca no minimapa, só no mapa grande.

## O que existe hoje (lido no código em 22/12)

- **Mapa** (`GameUI.Hud.cs`, `MapTab`, em Cidade › Mapa): grade de regiões de 64 blocos. Marca a vila (bandeira), vilas vizinhas conhecidas (placa), postos e cidades ("P", "C"), posto tomado ("O" e os dias), a floresta ancestral ("F" na cor da faixa) e tocas achadas ("L", "U"). Clicar leva a câmera. **Não mostra nenhum grupo, nenhuma carroça, nenhuma rota.** Não há minimapa (H3-5: "Minimapa. Não entra.").
- **H3-5 Parte D** (mapa aproximado, camadas Território, Vizinhos, Ameaças, Rotas, Gente, Recursos, marcadores do jogador): especificada, **sem código** (LACUNAS T-026 e I-014).
- **Onde o grupo está** (`Travel.cs`, `TravelGroup`): a rota célula a célula (`TravelStep`) e o quanto já andou (`Progress`); estado (`Asleep`, `Blocked`, `Replanning`, `Homeward`, encontro em `Meeting`), tarefa (`TravelErrand`: `Deliver`, `Works`, `Expedition`, `Assault`, `Help`, `Rescue`, `Embassy`, `Tribute`, `Home` e os dos outros), facção e nome do destino. A ficha do aldeão já escreve "em viagem para X (40%)".
- **Chamar de volta** (`Travel.Recall`): marca `Recalled`; no próximo passo do `TravelSystem` o grupo faz `TurnBack` ("volta para a vila"). Hoje só três lugares a usam: o botão "Chamar de volta" da **carroça de entrega** a uma vila vizinha (`GameUI.Town.cs`, `Trade.RecallCart`), o Recuar do ataque ao acampamento (`CampAssault.cs`) e o grupo da expedição que perdeu o cartógrafo (`Journeys.cs`). O "Chamar de volta" da janela Postos (`Outposts.Recall`) é outra coisa: traz um morador do posto para a vila.
- **Telas já escolhidas**: `Mapa-Grupos-A` (20/12: pinos com nome e horas, "Caetano · 5 h", "expedição · 3", trecho conhecido, camadas caminhos, grupos fora, perigos, recursos), `Carroca-A` (com "Seguir" e "Chamar de volta"; a escolha entre Carroça A e B segue em aberto, LACUNAS F-018), `Atacar-Fora-A` (grupo fora). HUD B pelo guia: resumo no canto superior esquerdo, relógio e alertas à direita, barra de estandartes no centro de baixo.
- **EXTRA-2** (rota por pontos, aprovada, em implementação noutro ramo): o marcador do grupo anda sobre a linha dos pontos, os pontos passados ficam apagados, e a meia-volta continua sendo a de hoje.

## A proposta

### Minimapa

1. Um painel quadrado fixo no canto inferior direito (pergunta 1), com a moldura de painel do guia, cabeçalho só com o nome do lugar que a câmera olha e o botão de recolher. A tecla X (livre hoje; M é Minerar; configurável em `KeyMap`) recolhe e abre. Não cobre a barra B nem a ficha lateral: com a ficha aberta, ele sobe para cima dela.
2. Pinta a mesma pintura do mapa aproximado de H3-5 (pergunta 2): uma cor e uma altura por célula de 4 × 4 blocos, só onde a câmera já desenhou ou um aldeão já pisou; o resto, coberto. Norte para cima, sempre; a câmera aparece como o trapézio do chão que ela olha, em mel.
3. Duas escalas, trocadas pela roda do rato sobre o minimapa: perto (1 ponto = 2 blocos, cerca de 400 blocos de lado) e longe (1 ponto = 8 blocos, cerca de 1 600). Ele acompanha a câmera; não se arrasta.
4. Mostra os mesmos marcadores do mapa grande, com as mesmas camadas ligadas (a escolha é uma só e fica nas opções): estandarte, postos e cidades, vilas vizinhas conhecidas, grupos e carroças (abaixo), ameaças vistas, os marcadores do jogador. Só ícone; o nome aparece ao passar o rato.
5. Clique no chão leva a câmera até lá; clique num marcador abre a ficha dele (como no mapa grande, H3-5). Duplo clique abre o mapa grande centrado ali.

### Marcador do grupo e da carroça

6. Todo grupo em viagem da facção da vila tem um **marcador** no mapa e no minimapa, na célula da rota em que está (`Progress`), ou na posição do primeiro membro quando eles andam numa área viva. O ícone diz a tarefa (carroça, expedição, frente de obra, ataque, ajuda, socorro, emissário, tributo, mudança); ao lado, o número de pessoas e as horas que faltam ("5 h"), como em `Mapa-Grupos-A`.
7. O estado vai numa palavra no pino e na dica: a caminho, voltando, planejando, comendo, dormindo, em luta, parado (com o motivo do planejador: sem caminho, caminho cortado, falta madeira, nevasca). Parado e em luta têm a borda em terracota; voltando, em creme.
8. Ao passar o rato ou selecionar o pino, a rota que falta aparece tracejada em mel (só o trecho à frente) e, com EXTRA-2, os pontos que faltam numerados.
9. **Carroça**: a que está num grupo usa o pino do grupo com o ícone de carroça e o nome do condutor. A carroça parada fora de assentamento (sem condutor, à espera de ser buscada, quebrada pela EXTRA-8) tem pino fixo com o motivo ("sem condutor", "quebrada"). A carroça estacionada dentro de um assentamento não aparece: é do lugar.
10. Grupos dos outros (pergunta 6): orcs, bando de estrada, caravana vizinha, enviado vizinho, clã em migração, só pela regra de H3-5 (visto por alguém do jogador; some 2 horas depois da última vista). Nunca se mostra o que ninguém viu.
11. **Seguir**: no pino e na ficha do grupo, como em `Carroca-A`. A câmera acompanha o grupo; onde a câmera desenha o chão, o grupo já é desenhado andando na rota (BASE-2). Qualquer movimento de câmera do jogador encerra o Seguir.

### Chamar de volta

12. "Chamar de volta" fica na ficha do grupo (padrão `Atacar-Fora-A`, a ficha lateral que acompanha o alvo), no menu do pino e na linha "em viagem" da ficha do aldeão. Chama `Travel.Recall`: o grupo vira onde está, pela meia-volta de hoje (pergunta 5).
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

14. Apagado, com o motivo: "já voltando"; "em luta" (pergunta 4: vale quando o encontro acaba, e o botão vira "Volta depois da luta"); "planejando" não bloqueia (o grupo vira assim que tiver rota). Grupos que o jogo manda sozinho (o condutor buscando uma carroça, o despacho do prefeito, os guardas aliados de H3-2) não têm o botão.
15. Chamar de volta não é desfeito: para seguir viagem, manda-se de novo. É uma ordem só por grupo; o diário registra "X chamado de volta".

## Números (`MapRules`, tabela nova; todos de teste)

| Nome | Valor | O que é |
| --- | --- | --- |
| `MiniPixels` | 200 px (a 1×) | Lado do minimapa |
| `MiniNear`, `MiniFar` | 2 e 8 blocos por ponto | As duas escalas |
| `MiniRepaint` | 8 blocos | A câmera anda isso e o recorte do minimapa é refeito |
| `PinRefresh` | 0,5 s (tempo real) | Releitura da posição dos pinos |
| `OtherFade` | 2 h de jogo | Pino de grupo dos outros some depois da última vista (o de H3-5) |
| `PaintCell` | 4 × 4 blocos | A célula da pintura (a de H3-5) |

## O que o jogador vê e faz

- O minimapa no canto, desde o primeiro dia: o estandarte, o que já foi visto, a câmera.
- Com a primeira carroça ou a primeira expedição (por volta do dia 3 a 10), um pino anda no minimapa. Passar o rato mostra a rota; clicar abre a ficha do grupo, com Seguir e Chamar de volta.
- Componentes do guia, sem tela nova para votar: pinos do `Mapa-Grupos-A`; ficha lateral do grupo do `Atacar-Fora-A`; linha de custo para o que se perde ao chamar; ícones 36 × 36 do atlas.

## Casos de borda

- **Save no meio**: `Recalled` já vai no save (`Travel.cs`). Minimapa aberto, escala e camadas vão nas opções, não no save. Seguir não é salvo.
- **Grupo sem rota ainda** (planejando no segundo plano): o pino fica onde ele espera, com "planejando"; chamado, desfaz o envio e todos voltam ao trabalho.
- **Grupo atravessando uma área viva**: o pino segue o primeiro membro no chão; ao voltar à estrada, a rota.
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
9. Chamar de volta com o grupo em encontro: o botão diz "em luta"; acabado o encontro, o grupo vira sem novo clique.
10. Grupo com caminho por pontos (EXTRA-2) chamado no trecho 3: a rota de volta é o que foi andado, ao contrário.
11. Carroça quebrada (EXTRA-8) ou sem condutor fora da vila tem pino fixo com o motivo.
12. Ida e volta no save: grupo chamado de volta antes de virar; grupo voltando; carroça parada fora com pino.
13. Com 100 aldeões e 10 grupos na estrada, minimapa e pinos custam menos de 0,2 ms por quadro em média (pintura só por evento, pinos a 2 Hz).

Roteiro manual (10 min): abrir uma partida, ver o minimapa pintar enquanto a câmera anda; mandar a carroça e acompanhar o pino; passar o rato e ver a rota; Seguir até ela sair da vista; chamar de volta e ver a linha de custo e a meia-volta.

## Dependências e ordem

- BASE-2 e H2-2: no jogo. H3-5 Parte D (pintura e camadas): entra com esta spec se ainda não existir. EXTRA-2: o pino e a meia-volta seguem o que ela diz. EXTRA-8 usa o pino da carroça quebrada; EXTRA-5 usa a ficha do grupo para mostrar a água levada.
- Ordem sugerida entre as cinco: **EXTRA-4 primeiro** (só interface, e as outras usam o pino e a ficha do grupo), depois EXTRA-7, EXTRA-8, EXTRA-5 e EXTRA-6.
- Arte (aprovar antes): oito ícones de tarefa para o pino (36 × 36, pixel art, quadrados), o pino de carroça parada e o de quebrada, o trapézio da câmera. Provisório: os ícones do atlas que existem (a bolsa, o mapa, a espada, o S30 de "em viagem").

## Custo

**M** com a pintura de H3-5 D já feita; **G** se a pintura entra junto.
