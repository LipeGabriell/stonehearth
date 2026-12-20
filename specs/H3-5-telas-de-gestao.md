# H3-5 · Telas de gestão: gargalos, estoque, transporte e mapa

Vem por último no Horizonte 3 porque mostra o que as outras criam. As partes A, B e C só dependem de BASE-3 (assentamentos). O mapa (parte D) mostra dados de H1-1, H1-2, H2-1, H2-2, H2-3 e H3-2; camada cuja mecânica ainda não existe fica desligada, sem botão.

Este arquivo fixa **o que cada tela mostra, de onde vem o número e quando ela avisa**. A disposição na tela é decidida em mockup, com 2 ou 3 versões, antes do código (regra 6 do README). Vale a regra de sempre: nenhum texto que explique o óbvio; todo número com unidade; todo aviso com o motivo e com um clique que leva ao lugar.

## Decisão

Onde pôr a atenção agora. Com uma capital, postos e cidades, o jogador não consegue mais descobrir o que está travado olhando o mundo. As telas respondem a três perguntas: o que está parado, o que vai faltar, e onde está o perigo.

## Estado hoje

- **Produção:** aba de pedidos (`GameUI.Hud.cs`, `OrdersTab`) com filtro "Parados" e o motivo de cada pedido (`ProductionOrder.Blocked`). Obra parada mostra o motivo (`GameUI.Site.cs`).
- **Ociosidade:** `IdleReason` por aldeão, na lista, na ficha e em balão.
- **Estoque:** a barra mostra quantidades. "Estoque cheio" só aparece aldeão por aldeão. Não há entrada e saída por dia nem previsão. `GameUI.Storage.cs` não foi lido a fundo; conferir antes de redesenhar.
- **Transporte:** só o estado da carroça de cada posto e da caravana.
- **Mapa** (`MapTab`): grade de regiões com a vila, regiões mapeadas, povos conhecidos e postos. Não mostra acampamento, rotas, território nem relação.

## Parte A · O que está travando

Um painel único, aberto por um botão fixo no HUD que mostra a contagem de itens. Lista no máximo 8 linhas, da mais grave para a menos grave, de todos os assentamentos (o nome do lugar aparece quando não é a capital).

| Ordem | Linha | Aparece quando | Clique |
| --- | --- | --- | --- |
| 1 | Falta comida em [lugar] | Comida para menos de 2 dias | Tela de estoque, na comida |
| 2 | [N] sem cama | Adulto sem cama sob teto | Leva a câmera a um deles |
| 3 | Obra parada: [nome] | Obra sem avançar há 1 dia, com o motivo de `GameUI.Site` | Leva à obra |
| 4 | [N] pedidos parados: [motivo mais comum] | Pedido parado há 6 horas | Aba de pedidos, filtro Parados |
| 5 | [N] à toa: [motivo mais comum] | 3 ou mais adultos com o mesmo `IdleReason` que não seja "sem trabalho", ou 5 ou mais sem trabalho | Lista de moradores filtrada |
| 6 | Carga esperando há [tempo] | A pilha que mais espera transporte passa de 12 horas | Tela de transporte |
| 7 | [Item] sem lugar | Item no chão sem pilha de estoque que o aceite, há 6 horas | Leva ao item |
| 8 | [Item] acabando | Item de consumo com menos de 2 dias, fora comida | Tela de estoque, no item |
| 9 | Carroça parada: [motivo] | Carroça bloqueada ou sem condutor há 6 horas | Ficha da carroça |
| 10 | [Cidade] desligada | Cidade sem carroça há 3 dias (H3-1) | Ficha da cidade |

- A lista é recalculada uma vez por hora de jogo, não a cada quadro.
- Uma linha pode ser **silenciada** pelo jogador por 3 dias (botão na própria linha).
- Sem nada a mostrar, o botão do HUD fica sem contagem e o painel abre vazio, sem frase.

## Parte B · Estoque

Por assentamento, com o seletor de lugar de BASE-3.

**O que mede.** Componente novo por assentamento, `StockFlow`: para cada item, quanto **entrou** e quanto **saiu** em cada um dos últimos 3 dias de jogo, separado por causa.

| Entrada | Saída |
| --- | --- |
| Colhido, cortado, cavado ou caçado | Comido |
| Feito em oficina | Usado em receita |
| Chegou de carroça | Usado em obra ou em peça |
| Comprado | Saiu de carroça |
| Achado (expedição) | Vendido ou dado |
| | Roubado ou destruído |

Todo ponto do código que soma ou tira do estoque de um assentamento passa pela mesma função, que registra a causa. Sem isso os números não fecham; é o grosso do trabalho desta parte.

**O que mostra, por item.**

| Coluna | Conta |
| --- | --- |
| Quantidade | A de agora |
| Por dia | Média de entrada menos saída dos últimos 3 dias, com sinal |
| Dura | Quantidade ÷ saída média por dia, em dias. Só para o que tem saída. Sem saída: vazio. |
| De onde vem, para onde vai | As duas maiores causas de entrada e de saída, com ícone |
| Espaço | Pilhas livres que aceitam aquele item |

**Marcas na linha.**

| Marca | Quando |
| --- | --- |
| Acabando | Dura menos de 2 dias |
| Sem lugar | Há daquele item no chão e nenhuma pilha livre o aceita |
| Encalhado | Mais de 40 unidades, nenhuma saída em 5 dias |
| Parou de entrar | Entrava nos 2 dias anteriores e não entrou hoje |

Filtros: tudo, comida, materiais, ferramentas e armas, só os marcados. Ordenar por qualquer coluna. Clicar num item mostra o gráfico de 3 dias (barras de entrada e de saída) e os pedidos de produção que o usam ou o fazem.

**Comida em dias**, no topo: a soma de toda a comida ÷ o consumo diário dos moradores do lugar. É o mesmo número do painel de gargalos e da lista de postos.

## Parte C · Transporte

**O que mede.** Toda coisa que espera alguém carregar ganha a hora em que começou a esperar (`WaitingSince`): item no chão fora de pilha, saída de oficina cheia, material pedido por obra ou peça e ainda não entregue, carga marcada para a carroça.

**O que mostra, por assentamento.**

| Bloco | Conteúdo |
| --- | --- |
| Fila | Quantas cargas esperam, a espera média e a mais longa |
| Por origem | Chão, oficinas, obras, carroça: quantas esperam em cada uma |
| Quem carrega | Quantos moradores podem carregar, quantos estão carregando agora, quantos estão em outra coisa |
| O que mais espera | As 5 cargas há mais tempo na fila, com o lugar; clique leva a câmera |
| Carroças | Cada uma: onde está, o que leva, condutor, escolta, próxima parada, e o motivo se está parada |
| Rotas | Cada linha de posto e de comércio: viagens nos últimos 3 dias, tempo médio de ida e volta, e o trecho mais lento (H2-2) |

**Aviso.** "Carga esperando" entra no painel de gargalos quando a espera mais longa passa de 12 horas. A tela diz qual é a causa mais provável, por regra fixa:

| Situação | Causa mostrada |
| --- | --- |
| Ninguém pode carregar | "Ninguém carrega" |
| Todos os que carregam estão ocupados e a fila cresce há 1 dia | "Faltam braços" |
| Há quem carregue, livre, e a carga não tem caminho | "Sem caminho" |
| Há quem carregue e não há pilha que aceite | "Sem lugar" |

## Parte D · Mapa

O mapa de regiões de hoje fica como a visão mais afastada. Entra uma visão aproximada e camadas.

**Duas escalas.** A roda do rato aproxima do mapa de regiões até 1 ponto do mapa = 4 blocos. Na escala aproximada o mapa é pintado a partir do terreno: cor pelo material de cima (grama, pedra, areia, neve, água), mais clara nas alturas.

**O que já foi visto.** O mapa só pinta as colunas que a câmera já desenhou ou onde um aldeão do jogador já esteve. O resto fica coberto. A pintura é guardada por coluna (uma cor e uma altura por célula de 4 × 4 blocos) e atualizada quando a coluna muda e está à vista; não é refeita a cada quadro.

**Camadas**, cada uma com um botão de ligar e desligar; a escolha fica salva nas opções:

| Camada | Mostra | Regra de conhecimento |
| --- | --- | --- |
| Território | Capital, postos e cidades com a área de cada um; ruínas | Sempre |
| Vizinhos | Cada vila conhecida, a área de interesse dela e a cor da relação (inimiga, rival, desconfiada, cordial, amiga, aliada); queixa e rixa em curso | Depois do primeiro contato |
| Ameaças | Acampamento orc; rastros; trecho de rota que os orcs conhecem; bando ou patrulha à vista; toca de lobos; bando de guerra vizinho | Só o que alguém do jogador viu, e só enquanto vale: um bando some do mapa 2 horas depois de ser visto pela última vez; rastro some com a regra de H1-2 |
| Rotas | Estradas, trilhas pisadas, pontes, rampas; a rota de cada carroça e a carroça em movimento | Sempre |
| Gente | Grupos em viagem (BASE-2), expedição, emissário, enviado a caminho | Os do jogador, sempre; os dos outros, só se vistos |
| Recursos | Por região mapeada: minério, fauna e o que o cartógrafo anotou | Como hoje |

**Agir pelo mapa.**

- Clicar num ponto visto leva a câmera até lá e fecha o mapa. Clicar com o botão direito só centraliza o mapa.
- Clicar num assentamento, vila vizinha, carroça ou acampamento abre a ficha dele ao lado do mapa.
- Fundar posto (H2-1) e escolher a direção da expedição (H2-6) podem começar pelo mapa: o mapa passa o ponto ou a direção para a ferramenta que já existe.
- O jogador pode pôr até 10 **marcadores** com nome curto; ficam salvos.

**Minimapa.** Não entra. O mapa é uma tela que se abre, não um canto fixo do HUD.

## Perto e longe

Nada aqui simula. `StockFlow` e `WaitingSince` são contadores escritos onde a coisa acontece. O painel de gargalos e as marcas do estoque são recalculados uma vez por hora de jogo. A pintura do mapa custa só quando uma coluna à vista muda.

## Save

`StockFlow` de cada assentamento (3 dias por item e causa); `WaitingSince` de cada carga; linhas silenciadas e até quando; a pintura do mapa (colunas vistas); marcadores; o último avistamento de cada ameaça. As camadas ligadas ficam nas opções, não no save.

## Mockups a fazer (2 ou 3 versões de cada)

1. Painel "O que está travando" e o botão do HUD.
2. Tela de estoque, com a linha de item e o gráfico de 3 dias.
3. Tela de transporte.
4. Mapa aproximado, com as camadas e a ficha ao lado.

Usar o que já foi escolhido no artefato de telas (versões de 13/12) como estilo.

## Bordas

- Dois assentamentos com o mesmo problema: duas linhas, cada uma com o nome do lugar.
- Mais de 8 problemas: aparecem os 8 mais graves e "+N" no fim, que abre a lista inteira.
- Item que entrou e saiu no mesmo dia em quantidades iguais: "por dia" zero, sem marca.
- Estoque de um posto abandonado: some das telas; o que ficou no chão aparece no mapa, na ruína.
- Mundo novo, primeiro dia: "dura" e "por dia" usam o que houver; com menos de 6 horas de dados ficam vazios.
- Ameaça vista e depois destruída: sai do mapa na hora.
- Jogo em pausa: as telas continuam abrindo e clicáveis.
- Mapa aberto com a vista "Perto": o mapa mostra o que foi visto, não o que está carregado agora.

## Aceite

1. Tirando toda a comida de um posto, "Falta comida em [posto]" aparece no painel em até 1 hora de jogo, e o clique abre o estoque daquele posto.
2. Com 5 pedidos parados por falta do mesmo insumo, uma linha só, com o motivo e a contagem.
3. Uma linha silenciada some por 3 dias e volta se o problema continua.
4. `StockFlow` fecha: em 3 dias de jogo simulado, para cada item, quantidade final = inicial + entradas − saídas. Teste percorre todos os itens.
5. Item com saída de 10 por dia e 15 em estoque mostra "dura 1,5 dia" e a marca "Acabando".
6. Item no chão sem pilha que o aceite mostra "Sem lugar" e, depois de 6 horas, entra no painel.
7. Sem ninguém autorizado a carregar, a tela de transporte diz "Ninguém carrega"; com todos ocupados e fila crescendo, "Faltam braços".
8. O mapa não pinta uma coluna que nunca foi desenhada nem pisada; depois de a câmera passar, pinta.
9. Um bando orc que ninguém viu não aparece no mapa; visto por um vigia, aparece e some 2 horas depois de sair da vista.
10. A área de interesse de uma vila aparece com a cor da relação, e muda ao virar rival.
11. Clicar num ponto visto leva a câmera para lá.
12. O recálculo horário do painel e do estoque, com uma capital e três cidades cheias, fica abaixo de 2 ms no quadro em que roda.
13. Ida e volta no save: fluxo de 3 dias, cargas esperando, mapa pintado, marcadores, linhas silenciadas.

## Fora

Minimapa fixo, gráficos de longo prazo (mais de 3 dias), comparação entre assentamentos lado a lado, metas e alertas configuráveis pelo jogador, ordens em massa pelo mapa (marcar corte ou mina no mapa), mapa em 3D, registro de preços e de lucro do comércio, replay de ataques.
