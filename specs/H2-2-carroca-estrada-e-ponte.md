# H2-2 · Carroça com condutor, estrada e ponte

Depende de BASE-1 e BASE-2. Vale para a carroça do posto (H2-1) e para a de comércio com as vilas vizinhas. Decidido em 18/12: rampa e ponte substituem guincho e balsa.

## Decisão

Por onde a carroça passa, e quanto vale abrir e melhorar o caminho. Uma rota ruim funciona devagar; estrada, rampa e ponte são investimento que o jogador vê render em viagens mais rápidas.

## Laço

A primeira viagem a um lugar abre o caminho, devagar → o jogador vê onde ela perdeu tempo ou travou → manda uma frente de obra fazer rampa, ponte ou estrada ali → as viagens seguintes são mais rápidas, e os vizinhos passam a mandar caravanas pela mesma rota.

## Estado hoje

- Rota por `CartRouteJob` (`CartRoutes.cs:192–244`): custo 10 por passo, +3 por bloco de subida. O tipo de bloco não entra na conta.
- Velocidade fixa de 2,4 (`CartRoutes.cs:139`, `OutpostSystem.cs:304`). Estrada só acelera aldeão (`NavCore.cs:155`).
- `CanCartStep` (`Outposts.cs:215`) limita a subida a 1, só para a carroça do posto. A de comércio usa `Legs = true`: guincho (desce até 13 blocos, `CartRoutes.cs:54–58`) e balsa em rio (L59–63).
- Água bloqueia; qualquer chão sólido sobre ela serve de passagem.
- A carroça não é entidade: é desenhada na rota. Ninguém a conduz. Custa um "carrinho de mão" (`Item.Wheelbarrow`, do carpinteiro) só ao fundar posto.

## Regras (`CartRules`, tabela nova)

### A carroça é um objeto e tem condutor

- **Carroça** vira item e peça: feita pelo Engenheiro na bancada (4 toras e 1 barra de ferro, 30 s). Colocada na vila como peça (2 × 1 blocos), fica estacionada ali quando não está em uso. A vila tem tantas carroças quantas foram feitas; cada linha de posto e cada entrega de comércio ocupa uma enquanto dura.
- **Arreio**, do Curtidor (2 couros): aplicado a uma carroça, ela leva 32 pilhas em vez de 24. É a função logística do Curtidor.
- **Condutor:** um morador conduz cada carroça em uso. O jogador pode fixar um condutor por carroça; sem isso, o jogo pega o trabalhador livre mais perto na hora de partir. Sem ninguém disponível, a carroça não parte e mostra o motivo.
- A carroça, o condutor e a escolta (H2-3) viajam como um grupo (BASE-2), na velocidade da carroça.
- O "carrinho de mão" continua sendo o que é para o transporte dentro da vila e deixa de ser custo de posto.

### Por onde ela passa

| Terreno | Passa? | Velocidade |
| --- | --- | --- |
| Estrada (`BlockIds.Road` e os mesmos blocos que aceleram aldeão) e tabuleiro de ponte | Sim | 2,6 blocos por segundo |
| Chão natural plano | Sim | 1,6 |
| Subida ou descida de 1 bloco | Sim | 1,0 nesse passo |
| Água rasa (1 de fundo): vau | Sim | 0,8 |
| Degrau de 2 blocos em terra | Só depois de aberto (abaixo) | — |
| Degrau de 2 em pedra, ou mais alto que 2 | Não. Precisa de rampa. | — |
| Água mais funda que 1 | Não. Precisa de ponte. | — |

O custo da rota passa a ser o tempo: o planejador escolhe o caminho mais rápido, então prefere estrada mesmo dando volta. Saem o guincho, a balsa e `Legs`.

### Abrir caminho

O relevo natural sobe em degraus de 2. A carroça leva uma pá: ao chegar a um degrau de 2 em terra, areia ou cascalho, o condutor para e o rebaixa em rampa de dois passos de 1 (20 s). A mudança fica no terreno. A primeira viagem por um caminho novo é lenta por isso; as seguintes não param.

O planejador conta esse degrau como passável, com o custo dos 20 s na primeira vez.

### Rampa, ponte e estrada

Três ferramentas de obra, em Construir:

| Obra | Como se marca | Resultado | Custo |
| --- | --- | --- | --- |
| Estrada | Como hoje: arrasta no chão | Blocos de estrada | 1 pedra a cada `BuildCredit.BlocksPerResource` blocos (o de hoje) |
| Rampa | Clica embaixo e em cima do desnível | Corta e aterra uma faixa de 3 de largura em passos de 1, com 2 blocos de comprimento por passo | Cortar não custa; aterrar usa a terra ou pedra tirada no corte e, se faltar, 1 pedra a cada `BlocksPerResource` blocos |
| Ponte | Clica numa margem e na outra | Tabuleiro de tábuas de 3 de largura no nível das margens, com estacas até o fundo a cada 4 blocos. Vão máximo de 24 blocos. | 1 tora a cada 2 blocos de tabuleiro, 1 por estaca |

Dentro de um assentamento, os moradores dele fazem a obra, como qualquer outra.

### Frente de obra

Fora de qualquer assentamento, a obra é feita por uma **frente de obra**: ao marcar rampa, ponte ou estrada num lugar sem dono, o jogo mostra o custo e pede uma carroça e de 2 a 4 moradores. Eles carregam o material, viajam até lá (BASE-2), trabalham com uma âncora de carga de raio 1 no local (BASE-1), e voltam. Comem do que levaram; a comida para a ida, a obra e a volta entra na carga mínima.

Várias obras marcadas no mesmo caminho podem ir numa frente só: ela as faz em ordem, da mais perto para a mais longe.

### Trilha pisada

Decidido em 18/12. O chão por onde os aldeões passam muito vira caminho sozinho.

| | Valor (`CartRules`) |
| --- | --- |
| O que conta | Cada passo de aldeão ou de carroça sobre grama ou terra natural soma 1 ao bloco. Carroça soma 3. |
| Vira trilha | Com 40 pontos, o bloco vira `Trilha` (bloco novo, terra batida, um tom mais claro que a terra). |
| Velocidade | Aldeão: metade do ganho que a estrada dá. Carroça: 2,1 blocos por segundo (entre 1,6 do chão e 2,6 da estrada). |
| Desgaste | Cada bloco perde 4 pontos por dia. Uma trilha que cai abaixo de 20 volta a ser grama. |
| Limite de trabalho | No máximo 4 blocos convertidos por segundo no mundo, para não refazer malha demais de uma vez. |

Regras:

- Só grama e terra natural. Não mexe em bloco colocado pelo jogador, lavoura, areia nem pedra.
- O planejador de caminho de aldeão e o de carroça tratam a trilha como mais rápida, então o uso reforça a trilha. É o efeito desejado: a vila desenha os próprios caminhos e mostra onde vale pôr estrada.
- Pôr estrada sobre uma trilha é a obra de estrada normal.
- A tabela de pontos guarda só os blocos pisados e é salva. Em área não carregada, os passos de quem viaja (BASE-2) somam à tabela do mesmo jeito, e a conversão acontece como edição de voxel comum.

Aceite: 40 passagens pelo mesmo bloco de grama o convertem; 6 dias sem passagem o devolvem; um aldeão com dois caminhos de mesmo comprimento escolhe o que tem trilha; bloco colocado pelo jogador nunca vira trilha.

### Quando não há rota

O planejador devolve o ponto alcançável mais perto do destino e o que barrou ali. Na tela (mapa e mundo) aparece um marcador nesse ponto: "falta rampa" (desnível) ou "falta ponte" (água). Clicar leva a câmera até lá. A entrega ou a linha do posto fica parada com esse motivo.

### Vizinhos

As caravanas vizinhas usam a mesma rota e as mesmas regras, mas não abrem caminho. Uma vila vizinha só manda caravana depois de existir rota de carroça entre as duas vilas; quem abre é o jogador, na primeira entrega. Até lá, o mascate vem a pé, como já vem hoje sem carga.

## Perto e longe

A carroça viaja por BASE-2, sem carregar o terreno do caminho. Abrir um degrau em área não carregada é uma edição de voxel comum (vai para `Deltas`). A frente de obra carrega a âncora dela.

## Save

Cada carroça: onde está estacionada ou em que rota, carga item por item, condutor fixo, arreio. Frente de obra: membros, lista de obras, progresso de cada uma, carga. Obras marcadas e ainda não feitas. As mudanças no terreno são salvas como qualquer edição.

## Tela

Mockup antes:

- Ficha da carroça (clicando nela): condutor, carga, destino, e a rota desenhada no mapa com os trechos por velocidade (estrada, chão, lento).
- Marcador de "falta rampa" e "falta ponte".
- Na ferramenta de rampa e de ponte: prévia da obra e o custo, antes de confirmar.
- Painel da frente de obra: quem vai, o que leva, a lista de obras.

## Bordas

- Condutor morre ou é derrubado no caminho: a carroça para ali com a carga. Outro morador pode ser mandado buscá-la; até lá fica no mapa.
- Degrau a abrir fica em terreno que o jogador construiu: a carroça não mexe em bloco colocado pelo jogador; trata como "falta rampa".
- Ponte marcada com vão maior que 24 ou margens em níveis diferentes por mais de 1: recusada no cursor, com o motivo.
- O jogador desmonta uma ponte com carroça em cima: a carroça espera na margem anterior; se já passou do meio, termina de atravessar antes de a ponte sair.
- Rio sobe com a chuva e o vau fica fundo: a carroça espera na margem até baixar, no máximo 1 dia; depois volta.
- Frente de obra fica sem material no meio: faz o que der, volta, e a obra fica marcada como incompleta com o que falta.
- Todas as carroças em uso: a entrega ou a linha espera, com "sem carroça livre".

## Arte

Carroça (vazia, carregada, com arreio), condutor puxando, tabuleiro e estaca de ponte, marcador de rota. Provisório: a carroça de hoje e blocos de tábua.

## Aceite

1. A mesma rota de 200 blocos leva menos tempo depois de coberta de estrada, na proporção de 1,6 para 2,6 (tolerância de 10%).
2. Havendo estrada dando volta e campo em linha reta, o planejador escolhe o que chega antes.
3. Um degrau de 2 em terra é aberto na primeira viagem (20 s parada) e não na segunda; o terreno ficou mudado.
4. Um paredão de 4 blocos barra a rota e gera o marcador "falta rampa" no pé dele; feita a rampa, a rota passa.
5. Um rio de 2 de fundo barra e gera "falta ponte"; feita a ponte, a carroça atravessa pelo tabuleiro.
6. Frente de obra a 200 blocos: viaja, constrói a ponte com o material que levou, volta; a comida gasta é a de quem ficou esse tempo fora.
7. Sem condutor livre, a carroça não parte e mostra o motivo.
8. A vila vizinha só manda caravana depois de existir rota entre as duas.
9. Nenhum guincho nem balsa em rota nenhuma.
10. Ida e volta no save: carroça parada abrindo degrau; frente de obra no meio de uma ponte; carroça sem condutor no caminho.

Roteiro manual (15 min): fazer uma carroça e um arreio, aceitar um pedido de uma vila vizinha, acompanhar a primeira viagem abrindo degraus, achar o marcador de "falta ponte" no rio, mandar uma frente de obra, ver a segunda viagem passar direto.

## Fora

Animal de tração (a ideia do boi puxando a carroça está anotada no índice, junto de rebanho com macho e fêmea), lama e clima no caminho, pedágio e manutenção de estrada, túnel, ponte levadiça, mais de um condutor por carroça, carroça de guerra.
