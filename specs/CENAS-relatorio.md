# Cenas da bancada: o que foi visto (26/12)

As 18 cenas de `Tools/cenas` rodaram de novo depois dos consertos, na rodada **fim**: 0 linhas recusadas, 0 erros no log do jogo e nenhum "Burst error". As cenas mexidas depois dela rodaram outra vez na rodada **ultima**, e a do ninho do dragão na rodada **ninho**. As capturas ficam em `Captures/<rodada>/<cena>/`, na worktree dos consertos (o Git ignora essa pasta).

O relatório de 25/12, com os defeitos como foram achados, está mais abaixo.

## O que ficou de cada defeito

Os números são os da lista de 25/12.

| Defeito | Causa | Agora | Prova |
|---|---|---|---|
| 1. Ataque ao acampamento não chega | Os lutadores andavam sozinhos até depois de uma escada que ninguém tinha feito | O grupo entra na estrada antes da primeira escada, desce e luta. Sem saída, o ataque é cancelado uma vez, com o motivo | `ataque-ao-acampamento/assalto-fim.png` (totem no chão); testes `Cenas_TheAttackCrossesAWall...`, `Cenas_SomeoneWithNoWayOut...`, `TheScenesWorld_SixGoDownToTheCamp...` |
| 2. Carroça parada por falta de rampa (rodada ultima) | Cada tentativa refazia o aviso, e a busca longa varria a mesma terra dezenas de vezes | Um aviso só, com o botão que leva ao lugar com a ferramenta Rampa. Ele sai quando o caminho abre. A emboscada acontece | `carroca-sem-rampa/`, `emboscada-na-estrada/trecho.png`; testes `TheSameMissingRamp...`, `TheScenesWorld_ACartsFarSearch...` |
| 3. Exceção em `TrailSystem.Count` | Uma sincronização invalida os leitores guardados sem mudar a versão que eles conferiam | O leitor confere uma época própria e se refaz | Testes `Cenas_AReaderOutlives...` e `Cenas_TrailsCountSteps...` |
| 4 e 9. Orcs e milícia amontoados | Todos iam à mesma célula | Cada um na sua célula: fila no caminho, fileiras na reunião | `posto-atacado/orcs.txt`, `milicia-convocada/milicia-reunida.png`; testes `Cenas_FourOrcs...` e `Cenas_AtTheRallyPoint...` |
| 5. Nevasca sem neve | Só a neve comum era tratada | Neve forte, céu fechado, vista curta e ícone próprio. Fora do frio, cai neve comum | `montanhas-nevasca/nevasca.png`, `vila-neve-comum.png` |
| 6. Câmera ignora o cone do vulcão | A altura do gerador não inclui o cone | A câmera assenta no chão carregado, ou na coluna com o cone | `vulcao-lava-e-dragao/vulcao.png`, `cratera.png` |
| 7. Nuvens na frente dos cumes | Eram opacas na altura da câmera | Somem entre a câmera e o cume | `vulcao-lava-e-dragao/cratera.png` |
| 8. Previsão e secura atrasadas | O contador descontava um quadro por atualização do HUD | Conta pelo relógio | `seca-e-doenca/seca-vila.png` (100 na hora) |
| 10. Grama verde na seca | A cor não lia a secura | Amarela com a secura e volta com a chuva | `seca-e-doenca/antes-da-seca.png`, `seca-vila.png`, `chuva-volta-o-verde.png` |
| 11. Dragão caído em pose de voo | O estado caído usava o modelo de voo | De pernas no chão, inclinado com a encosta | `vulcao-lava-e-dragao/dragao-caido.png`, `dragao-caido-de-lado.png`, `dragao-dormindo.png` e `dragao-acordado.png` (rodada ninho) |
| 12. Erupção sem fumaça nem bocas | Cubos pequenos demais, e as bocas ficavam enterradas | Coluna, jato e bocas em cubos, visíveis da vila | `evento-erupcao/`, as cinco capturas |
| 14 e 15. Janela da cidade errada, título e nome repetido | A janela lia sempre a vila principal | Mostra o assentamento em vista. O título é Vizinhos e os nomes não se repetem na vila | `cidade-e-prefeito/janela-cidade.png`, `vizinhos-enviado/menu-vizinhos.png` |
| 16. Ficha oferece roubar o dragão | Não conferia se o ninho era conhecido | Só depois de conhecer o ninho. O selo de nível sai inteiro | `seca-e-doenca/ficha-doente.png` |
| 17. Cartão da esquerda espremido | Os cartões dividiam uma altura fixa | Nenhum encolhe: os velhos saem, os pedidos ficam. A coluna acaba acima do cartão do aldeão | Capturas `avisos-*.png` do grupo interface |
| Rastejantes e bruxa (tabela) | O rastejante só era desenhado se alguém de pé o visse, e a bruxa ficava dentro da cabana | Rastejante com placas claras; bruxa ao pé da escada, com luz e fumaça | `caverna-profunda/`, `pantano-mancha-e-bruxa/cabana-da-bruxa.png` |

O texto do F3 (defeito 13) foi resolvido no lote das lacunas.

## O que ainda se nota

- O dragão tem um modelo só em terra: pousado, dormindo e caído usam a mesma pose. Poses próprias são trabalho de arte.
- Uma viagem de carroça muito longa ainda leva de 15 a 40 s para ser planejada com o computador ocupado. Isso acontece em segundo plano e não trava o jogo.
- As árvores podem tapar o lugar da rampa quando o botão leva a câmera até lá (`carroca-sem-rampa/lugar-da-rampa.png`).
- Em `posto-atacado`, os orcs estão em células vizinhas, e vistos de cima os chapéus quase se tocam.

# Relatório de 25/12, antes dos consertos

As 17 cenas de `Tools/cenas` (as 16 pedidas e `bancada-console`) rodaram numa sessão só, na rodada **r8**, e as 47 capturas foram abertas.

- Mundo médio, semente 12345, relevo Natural, 1600 × 900, já com a velocidade única (`GameSpeed`).
- Nenhuma linha recusada, nenhum erro no log do jogo, nenhum "Burst error".
- Os arquivos ficam em `Captures/r8/<cena>/`, na worktree da bancada. O Git ignora essa pasta. Onde a prova é de outra rodada, o nome dela aparece (`r2`, `r3`, `r7`).

Os defeitos do jogo foram registrados sem conserto, porque são de outros lotes.

## Defeitos visíveis, do mais grave ao menos

1. **O ataque ao acampamento nunca chega.** O grupo é aceito e fica em "Going", mas os 4 lutadores continuam na vila das 9h à meia-noite e o acampamento segue intacto.
   - O diário repete "Fausto não encontrou caminho até lá" várias vezes por hora, para os quatro. O ataque não é cancelado e o jogador não recebe um motivo claro.
   - O acampamento está em y 13 e a vila em y 26, com um paredão entre os dois. A falta de rampa é a causa provável; não foi testada à parte.
   - Ver `ataque-ao-acampamento/assalto-a-caminho.png`, `assalto-no-acampamento.png` e `estado.txt`. A mensagem sai de `VillagerSystem.cs:157`.
2. **A emboscada não acontece neste mundo, porque a carroça não parte.** O diário diz "A carroça para Bosque Alto não partiu: falta rampa" às 13,6h, 2 h depois da ordem. A carroça fica parada na vila (`emboscada-na-estrada/carroca.png`) e o bando espera no trecho até o fim (`trecho.png`). A mesma falta de rampa barra a carroça para o posto e para a cidade (`posto-atacado/estado.txt`).
3. **Exceção do jogo, intermitente, em `TrailSystem.Count`** (`Trails.cs`, `BlockOf`): `ObjectDisposedException: BufferTypeHandle<VoxelCell> invalidated by a structural change`, repetida. O `VoxelReader` é usado depois de uma mudança estrutural. Apareceu na r3 (`r3/vizinhos-enviado/erros.txt`) e não voltou nas rodadas seguintes.
4. **Os quatro orcs que atacam o posto ficam na mesma célula**, um dentro do outro. No despejo, os 4 estão em (1430,32,1284); na r7, os 4 em (1426,32,1284). Na tela parece um orc só (`posto-atacado/posto-orcs-chegando.png`), e em `r7/posto-atacado/posto-atacado.png` a árvore esconde o grupo todo.
5. **A nevasca não aparece.** Não cai neve, o céu fica limpo e o ícone do relógio continua sendo o sol (`montanhas-nevasca/nevasca.png`, `troll.png`). `DayNight.cs` só faz nevar com `WeatherKind.Snow`, e `WeatherIcon` em `GameUI.Hud.cs` não trata `Blizzard`.
6. **A câmera do jogo ignora o cone do vulcão.** Pela leitura do código, ela assenta na altura do gerador, que não inclui o cone: y 1 no lugar de y 85 na cratera. As cenas contornam isso com uma altura fixa.
7. **As nuvens tapam a vista perto dos cumes.** Elas são opacas e começam em y 122. Com a câmera nessa altura, uma nuvem ocupa boa parte da tela: `montanhas-nevasca/nevasca.png`, `r7/vulcao-lava-e-dragao/cratera.png` e, na tela inteira, `r7/vulcao-lava-e-dragao/dragao-voando.png`.
8. **A previsão e a secura do HUD atrasam cerca de 10 s.** Em `seca-e-doenca/seca-vila.png`, 8 s depois da seca, o canto ainda diz 28; em `ficha-doente.png`, uns 3 s depois, diz 100. O contador de 1 s da previsão (`_forecastTimer`) desce o tempo de um quadro, mas o HUD só é refeito a cada 0,4 s.
9. **A milícia se amontoa ao se reunir** junto ao suporte de armas (`milicia-convocada/milicia-reunida.png`). Na r2, 6 dos 7 estavam em 6 células vizinhas, vários na mesma. Na luta, eles se espalham.
10. **Na seca, com secura 100, a grama continua verde** (`seca-e-doenca/seca-vila.png`).
11. **O dragão "caído" usa a pose de voo**, de asas abertas e sem pernas, encostado na encosta (`vulcao-lava-e-dragao/dragao-pousado.png`). O modelo ainda é o provisório, de blocos.
12. **Na erupção, a cratera parece a mesma de antes.** Seis horas depois, o céu está cinza, mas não se vê coluna de fumaça nem jato, e o rio de lava da encosta sumiu (compare `evento-erupcao/erupcao-sinais.png` com `erupcao.png`). As "2 bocas abertas nas encostas" do aviso não estão neste lado do cone.
13. **O texto do F3 cobre as moedas do HUD** (FPS, colunas, âncoras). Vem ligado de fábrica e aparece em todas as capturas. É o X-004.
14. **A janela Cidade mostra a vila principal com a câmera na cidade satélite**: o HUD diz "Pedra Alta" e a janela diz "Pedra Mansa" (`cidade-e-prefeito/janela-cidade.png`). Os cartões de rumo ficam em alturas diferentes.
15. **O botão Vizinhos abre uma janela com o título "Cidade"** (`vizinhos-enviado/menu-vizinhos.png`). Na lista de comerciantes, "Priscila (ainda não veio)" aparece duas vezes.
16. **A ficha de um doente oferece "Tirar uma peça do tesouro (Ira +30; 15% de acordá-lo)"**, sobre o dragão, antes de qualquer contato com ele (`seca-e-doenca/ficha-doente.png`). O selo "Iniciante" do ofício sai cortado.
17. **Com muitos avisos à esquerda, o primeiro cartão é espremido** e os botões dele saem cortados (`defesa-ataque-a-vila/antes.png`, `evento-meteoros/sinais.png`).

A mensagem do Reinado, que terminava em "Ação de governo:" sem mais nada na r7, já sai inteira na r8.

## Tabela das cenas

| Cena | Rodou | Capturas | O que se vê |
|---|---|---|---|
| defesa-ataque-a-vila | sim | 4 | Os 6 orcs chegam em grupo e lutam junto ao estandarte. O chefe é derrotado. No fim resta 1 sequestrador e ninguém foi levado. Na r7, ele levava uma moradora |
| milicia-convocada | sim | 2 | Milícia no suporte de armas (9); depois, luta contra 3 orcs |
| ataque-ao-acampamento | sim | 3 | Acampamento com orcs, gaiola, totem e fumaça; o ataque não chega (1) |
| emboscada-na-estrada | sim | 3 | O bando espera no trecho; a carroça não parte (2) |
| posto-atacado | sim | 3 | Moradores no posto; orcs empilhados atacam (4) e uma moradora cai ferida |
| seca-e-doenca | sim | 2 | Vila na seca com grama verde (10); ficha com febre (16) |
| cidade-e-prefeito | sim | 3 | Moradores em volta do marco; a mesa do prefeito se vê melhor na r7; janela da vila errada (14) |
| vizinhos-enviado | sim | 3 | Aba Vizinhos com 5 vilas; vila vizinha com casas e moradores de chapéu roxo; o enviado a caminho no despejo |
| governo-reinado | sim | 2 | Mensagem do Reinado e aba Geral como Cidade |
| montanhas-nevasca | sim | 3 | Maciço, troll e cubos de gelo dos elementais; sem neve caindo (5) |
| pantano-mancha-e-bruxa | sim | 3 | Mancha roxa, raiz da corrupção, criaturas atacando; cabana com porta e escada. A bruxa não aparece |
| floresta-druida-formas | sim | 3 | Árvores enormes, Druida em forma de urso, guardião, cervos e javalis |
| vulcao-lava-e-dragao | sim | 4 | Cone com lago e rio de lava, dragão voando, dragão caído (11), salamandra atacando |
| caverna-profunda | sim | 2 | Salão cortado com moradores feridos por rastejantes. Os rastejantes quase não se distinguem do chão |
| evento-meteoros | sim | 2 | Aviso à noite; cratera funda com minério escuro no meio |
| evento-erupcao | sim | 3 | Aviso, cone antes e depois, cratera de perto (12) |
| bancada-console | sim | 2 | Console F10 com a paleta; tela de mundos com a etiqueta "mundo de testes" |

## O que as cenas não mostram

- A emboscada em si e a chegada do ataque ao acampamento, pelos defeitos 1 e 2.
- A bruxa e as bocas da erupção nas encostas.
- A cena `bancada-console` usa dois mundos de mentira na tela de mundos. A gravação da marca no save é conferida pelo teste `DebugBenchTests`. O painel F9 marca o mundo: no `roteiro.log`, "mundo de testes" passa de False para True depois do botão `12h`.
