# H2-1 · Posto avançado como vila de verdade

Depende de BASE-1, BASE-2 e BASE-3. Decidido em 18/12: o jogador escolhe o lugar, e o posto é uma vila pequena que ele constrói e edita como a principal.

## Decisão

Onde ocupar, com quem e com o quê. Um posto custa gente e comida todo dia; vale pelo que tem em volta (ferro, mata, um ponto de vigia) e pelo que consegue mandar para casa.

## Laço

O jogador acha um lugar que vale a pena → manda um grupo com uma carroça de material → eles andam até lá, erguem o posto e passam a morar → a carroça vai e volta levando comida e trazendo o que o posto produz → o posto pode crescer, passar fome, ser atacado (H2-4) ou ser abandonado.

## Estado hoje

`Outposts.Found` (`Outposts.cs:285`): um botão cria o posto num lugar que o jogo escolhe (`TrySite`), por 12 toras e 1 carrinho de mão. Desenhado em cubos (`OutpostRenderSystem.DrawSettlement`). A equipe é teleportada para assentos fixos e tem fome e sono ajustados por fórmula (`OutpostSystem.Crew`, `Work`). A mineração tira voxels por conta própria e guarda em contador (`Mine`, `OutpostGoods`). Só existe o posto mineiro.

Tudo isso sai. Ficam: a carroça do posto e sua rota (`OutpostRoad`, `CartRouteJob`), a escolta, e o painel de postos como ponto de partida da tela.

## Regras (`OutpostRules`, tabela nova)

### Fundar

1. Na tela de postos: **Fundar posto**. O jogador leva a câmera ao lugar e crava o **marco** (um estandarte pequeno) no chão, como coloca um móvel.
2. O lugar precisa: estar em região já mapeada pelo cartógrafo; a 150 blocos ou mais do estandarte e de outro marco; em chão firme e seco; e ter rota de carroça até a vila. O que falta aparece no cursor ("região não mapeada", "perto demais da vila", "sem caminho para a carroça").
3. Escolher o grupo fundador: de 2 a 6 moradores. E a carga inicial da carroça, tirada do estoque da vila: no mínimo 12 toras e 5 de comida por pessoa. O jogador pode pôr mais (ferramentas, pedra, sementes, camas prontas) até encher a carroça (24 pilhas, como hoje).
4. Limite: 3 postos por mundo.

O marco fica planejado. O grupo carrega a carroça no portão da vila (cada pilha levada por alguém, como qualquer transporte), e parte com ela em viagem (BASE-2), na velocidade da carroça.

Ao chegarem, o marco é erguido (10 s de trabalho), o posto passa a existir como assentamento (BASE-3) com âncora de raio 3 (BASE-1), a carroça é descarregada numa pilha de estoque criada ao lado do marco (3 × 3), e os fundadores passam a ter o posto como casa (`Home`).

### Morar e trabalhar

A partir daí o posto é uma vila. Não há regra própria: os moradores comem, dormem, constroem, mineram, plantam e lutam com os mesmos sistemas, usando só o que é do posto (BASE-3). O jogador dá lá as mesmas ordens que dá na vila: construir, cavar, cortar, zonas, lavoura, móveis.

O que o posto não tem:

- Imigrantes e viajantes (só chegam à vila).
- Mascate e comércio com vizinhos (só na vila).
- Estandarte: o marco não pode ser tomado como o estandarte (o que os orcs fazem com um posto está em H2-4).

### Tipos de posto

Não há tipo escolhido num menu. O posto é o que o jogador constrói nele: uma mina, um campo de corte, uma torre de vigia. Os tipos prometidos nos documentos (mineiro, florestal, fronteiriço) viram **usos**, não categorias.

Um uso tem regra própria, porque sem ela não funcionaria à distância:

- **Vigia de fronteira.** Um vigia em torre no posto avista grupos orcs em viagem (BASE-2) que passem a até 60 blocos do marco, e o aviso de ataque à vila chega com esse adiantamento. Usa o posto de vigia que a vila já tem (`Lookouts`).

### Mandar e chamar gente

Na ficha do posto, **Mandar morador** e **Chamar de volta**. Em qualquer dos dois o morador viaja (BASE-2); a casa dele muda ao chegar. Mínimo de 1 morador para o posto continuar existindo; máximo 6 (`OutpostRules.MostResidents`).

### Linha de suprimento

A carroça do posto faz a viagem de ida e volta sozinha, como hoje, mas com carga física e regras que o jogador define na ficha do posto:

| Regra | Padrão | O jogador muda |
| --- | --- | --- |
| Levar comida | Até o posto ter 5 por morador | A quantidade por morador |
| Levar ferramentas | 1 picareta e 1 machado, se o posto tiver menos de 2 de cada | Liga e desliga, por item |
| Levar outros itens | Nada | Lista de "manter N no posto", por item |
| Trazer para a vila | Tudo, menos comida, ferramentas e o que está em "manter" | Lista de "não trazer", por item |
| Intervalo | Parte quando há algo a levar ou 12 pilhas a trazer; no máximo 2 viagens por dia | |

Carregar e descarregar é trabalho de quem mora em cada ponta: na vila, alguém leva as pilhas ao portão; no posto, um morador descarrega na pilha do posto e carrega a volta. A carroça espera até 1 hora de jogo por isso e parte com o que tiver.

A vila sempre guarda 4 de comida (regra de hoje, `Outposts.cs:439`).

Quem conduz a carroça, estrada e ponte: H2-2. Até lá ela anda sozinha, como hoje.

### Fome no posto

Sem comida no estoque do posto:

1. Aviso no log na primeira refeição que falha ("Falta comida em [posto]"), com pausa.
2. Os moradores procuram comida na natureza da área do posto, como qualquer aldeão faminto já faz.
3. Com fome abaixo de 15% e nada para comer, o morador abandona o posto: viaja para a vila (BASE-2) e volta a ter a vila como casa. Pensamento ruim "Passei fome no posto" por 3 dias.
4. O posto que fica sem morador é abandonado (abaixo).

### Abandonar

Por ordem do jogador (**Abandonar posto**, com confirmação) ou por ficar sem moradores. O marco cai, o assentamento e a âncora somem, os moradores que restam viajam para a vila. Construções e pilhas ficam no terreno; a carroça pode ser mandada uma última vez para buscar o que sobrou (botão na ruína, enquanto houver pilha lá). Refundar no mesmo lugar reaproveita o que estiver de pé.

## Perto e longe

O posto é uma área viva (BASE-1): simulado por inteiro, desenhado só com a câmera perto. Os moradores contam no teto de aldeões do jogo como quaisquer outros.

## Save

Marco, moradores (`Home`), regras de suprimento, carroça (posição, carga item por item, estado), grupo fundador em viagem com a carga, e a ruína com o que sobrou. O resto (construções, estoque, obras, zonas) é salvo pelos sistemas normais.

## Tela

Mockup antes, em 2 ou 3 versões:

- **Lista de postos:** nome, moradores, comida em dias (estoque ÷ moradores ÷ consumo), estado da carroça, e um botão que leva a câmera até lá.
- **Ficha do posto:** moradores com Mandar e Chamar; regras de suprimento; carroça (onde está, o que leva); Abandonar.
- **Fundar:** o cursor do marco com o motivo de bloqueio, e a escolha de grupo e carga.
- Nome do posto: dado pelo jogo (lista de nomes), editável.

Atalho de teclado para alternar a câmera entre a vila e cada posto.

## Bordas

- Grupo fundador atacado no caminho: encontro (BASE-2). Se todos morrem, a carroça fica no ponto, com a carga; o marco planejado some depois de 1 dia sem fundador a caminho.
- Lugar do marco é ocupado ou alagado antes de o grupo chegar: o grupo para ao lado, avisa, e o jogador escolhe outro ponto a até 30 blocos ou manda voltar.
- Rota da carroça bloqueada: a regra de hoje para carroça de comércio (replaneja; depois de 1 dia volta à origem com a carga).
- Morador do posto morre: é um morador morto como qualquer outro; se era o último, o posto é abandonado.
- Jogador constrói fora do raio do posto: a obra é da vila (BASE-3) e ninguém do posto a faz. O cursor mostra o limite do posto ao construir perto dele.
- Posto sem pilha de estoque (o jogador desmontou): a carroça descarrega no chão ao lado do marco.
- Save feito com a carroça carregando ou descarregando: retoma com as pilhas onde estavam.

## Arte

Marco do posto (estandarte pequeno, de pé e caído), carroça carregada e vazia. Provisório: o estandarte da vila em escala menor e a carroça de hoje.

## Aceite

1. Fundar a 300 blocos: o grupo carrega a carroça na vila, viaja, ergue o marco, e o estoque do posto tem exatamente o que foi carregado.
2. Os fundadores, sem nenhuma ordem, comem e dormem no posto; a fome e o sono deles variam como os de um aldeão na vila (nada de valor fixo).
3. Uma casa planejada no posto é construída pelos moradores com material do posto.
4. Cavar no posto põe a pedra no estoque do posto; a carroça a traz e ela aparece no estoque da vila, uma vez só.
5. Com a regra de comida padrão, o posto com 4 moradores recebe comida antes de ficar sem.
6. Cortando o suprimento (carroça chamada de volta), o posto passa fome, os moradores voltam andando e o posto é abandonado; as construções ficam.
7. Vigia em torre no posto adianta o aviso de um bando orc que passa a menos de 60 blocos.
8. Mandar um morador e chamar outro: os dois viajam e trocam de casa ao chegar.
9. Ida e volta no save: grupo fundador no caminho; carroça em cada fase; posto sem comida; ruína.
10. O teste de carga de BASE-1 continua no orçamento com o posto habitado e produzindo.

Roteiro manual (15 min): mapear uma região com ferro, cravar o marco, mandar 3 moradores com toras e comida, acompanhar a viagem com a câmera, construir uma cabana e cavar uma galeria lá, voltar a câmera para a vila, esperar a carroça trazer minério, e conferir pelo atalho que o posto segue vivo.

## Fora

Posto atacado, tomado e retomado (H2-4); condutor, estrada e ponte (H2-2); cidade satélite, prefeito e carta (Horizonte 3; o que existe hoje em `Outposts.cs` sobre satélite e prefeito fica desligado até lá); comércio do posto com vizinhos; mais de uma carroça por posto.
