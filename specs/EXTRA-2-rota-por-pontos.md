# EXTRA-2 · Rota por pontos

O jogador marca pontos no mapa ou no mundo, e o grupo que ele manda passa por eles em ordem, em vez de seguir só a rota que o jogo escolhe. Serve para contornar um trecho de emboscada, escolher o vau, levar a expedição por onde ele quer conhecer, ou fazer a carroça usar a estrada que ele construiu.

Origem: comentário do Felipe no mockup de 20/12 ("talvez inclusive poder selecionar o caminho? tu coloca como se fosse a patrulha…"); prancha `Caminho-B` (LACUNAS I-035 e F-007). **Aprovada pelo Felipe em 22/12 e implementada** (o que diverge está no fim, em "Como ficou").

## Decidido em 22/12

1. **Quem usa:** todo grupo da vila mandado pelo jogador: carroça, expedição, grupo de ataque, reforço, retomada, ajuda, emissário e enviado, ronda. Orcs e vizinhos nunca.
2. **Linha fixa da carroça:** o caminho fica guardado na linha.
3. **Volta:** o jogador **escolhe**, vendo as horas de cada uma: pelos mesmos pontos ao contrário (o padrão) ou pela rota mais rápida que houver (decisão nova de 22/12).
4. **Mudar na estrada:** pode; a rota é planejada de novo a partir de onde o grupo está.
5. **Ponto inalcançável:** o grupo não parte e a tela oferece "Usar o caminho livre", com o motivo visível (qual trecho e por quê).
6. **Milícia:** a milícia convocada entra na ronda de hoje. A ronda longe da vila não entra.
7. **Tela:** a prancha `Caminho-B`, adaptada ao guia novo (`GUIA-INTERFACE-ASTRA.md`, `INTERFACE-controle.md`), sem nova votação; ficha lateral dos trechos com o total e a diferença para a rota livre, sem texto descritivo.

## O que existe hoje

- **Viagem** (BASE-2, `Travel.cs`, `TravelPlan.cs`): `Travel.Send` cria o `TravelGroup`. A rota (`TravelStep`) é planejada em segundo plano pelo `WalkPlanJob`. Até 384 blocos (`TravelRules.DirectBlocks`) é uma busca só. Acima disso, a rota sai em dois níveis: primeiro uma rota grossa pelas células do mapa do mundo, depois trechos de cerca de 256 blocos (`SegmentBlocks`), cada um com a sua busca. O grupo prefere a rota sem escada nova e aceita escada com desvio de até 3 vezes (`LadderDetour`). Sem rota, não parte ("sem caminho"). O jogador **não escolhe nada**: só o destino.
- **Caminho cortado** (`TravelSystem`, perto de `Schedule(g, route[tail]…)`): uma edição sobre a rota à frente faz o grupo replanejar a partir do último da fila (`Pending.Tail`). Sem alternativa, ele para e, depois de meio dia, volta. **Meia-volta** (`TurnBack`, `Travel.Recall`): inverte o trecho já andado.
- **Carroça** (H2-2, `TravelCarts.cs`, `Carts.Go`, `CartSystem.cs`): mesmo planejador, com perfil de carroça e custo em tempo (estrada 2,6; trilha 2,1; chão 1,6). Onde não passa, deixa uma `CartBarrier` ("falta rampa" ou "falta ponte") no ponto mais perto. As linhas de posto e de vizinho guardam a estrada em `OutpostRoad`.
- **Ronda da vila** (`Lookouts.cs` `PatrolPoint`/`Patrols`, `GameUI.Patrol.cs`, ferramenta `Tool.PatrolRoute`): o jogador clica no chão para pôr pontos numerados e clica num ponto para marcá-lo como parada de vigia. Há botões para mover, desfazer e apagar, Enter conclui e Esc cancela. A ronda tem turno (dia, noite, sempre) e política (atacar, avisar e segurar, recuar). Os guardas andam os pontos em ordem **dentro da área carregada**, a pé, pela busca comum. Só entra lutador de ofício (`Patrols.Assign` usa `Professions.Fights`): **a milícia não entra**. É o "como a patrulha" do comentário.
- **Patrulha orc** (H1-2, `OrcPatrols.cs`, `PatrolRules`): sorteia de 4 a 6 pontos e os percorre em ordem, parando 20 s em cada um. Um ponto não alcançado em 60 s (`LegSeconds`) fica para trás.
- **Emboscada** (H2-3, `Ambushes.cs`): o trecho visto por uma patrulha fica conhecido (`OrcRoadKnown`). Uma rota que passa a até 16 blocos dele (`CartRules.KnownReach`, `Ambushes.RouteKnown`) corre perigo. Hoje o jogador não tem como desviar dele.
- **Trilha e obra** (`Trails.cs`, `RoadWorks.cs`): a trilha pisada acelera quem passa. A frente de obra faz as obras do mesmo caminho em ordem, da mais perto para a mais longe.
- **Expedição** (`Journeys.cs`): vai à região 5 além da última conhecida no rumo, e as regiões da rota ficam conhecidas na volta.
- **Mapa:** Cidade › Mapa, com o rumo da expedição. A prancha `Mapa-Grupos-A`, escolhida em 20/12, põe os grupos e o trecho conhecido no mapa.

## A proposta

### Os pontos

1. Um **caminho** é uma lista ordenada de até 8 **pontos de passagem** (`RouteRules.MaxPoints`) entre a saída e o destino. Saída e destino não contam como pontos.
2. O ponto é uma célula de chão. Clicado em água funda, penhasco ou bloco sólido, vai para a célula de pé mais perto, a até 8 blocos (`SnapReach`). Se não houver nenhuma, o cursor recusa o clique e mostra o motivo.
3. Dois pontos seguidos ficam a pelo menos 6 blocos um do outro (`MinGap`). Mais perto do que isso, o cursor recusa.
4. Só se põe ponto onde o mapa desenha: lugar já visto ou já pisado (H3-5). Para a expedição, o último trecho, do último ponto ao destino desconhecido, é escolhido pelo jogo.

### A rota

5. A rota é feita **trecho por trecho**: da saída ao ponto 1, do 1 ao 2, e assim até o destino. Cada trecho é planejado como hoje (busca direta até 384 blocos, dois níveis acima disso), com o perfil do grupo (a pé ou de carroça) e as regras de escada de sempre. Os trechos se emendam numa rota só (`TravelStep`). A implementação é uma lista `Via` no `WalkPlanJob`: é um laço sobre o que o job já faz, sem buscador novo.
6. Grupo sem pontos: tudo continua como hoje, com o mesmo resultado.
7. O grupo **passa** pelo ponto sem parar, a menos que o próprio trecho peça uma parada (escada, degrau a abrir, comida, sono). As regras de viagem de BASE-2 valem sem mudança em todos os trechos.
8. As toras de escada são somadas em todos os trechos antes de partir. Faltando, o grupo não parte e mostra quanto falta, como hoje.
9. Junto com o caminho por pontos, o jogo planeja também a **rota livre** (a de hoje), em segundo plano, só para comparar. O cartão mostra a diferença em horas ("+2 h"). Quando o caminho leva mais que o dobro do tempo da rota livre (`DetourWarn`), a diferença aparece em terracota. Mesmo assim, ele não é recusado.

### Partir, mudar, voltar

10. Os pontos são escolhidos **antes de partir**, na mesma tela que manda o grupo, pelo botão "Traçar caminho". Sem traçar, vale a rota livre.
11. **Linha fixa da carroça** (pergunta 2): "Guardar caminho" grava os pontos na linha, e cada viagem dela usa esses pontos. Uma edição no terreno que corte um trecho não apaga o caminho guardado: a próxima viagem replaneja aquele trecho.
12. **Volta** (pergunta 3): com errand que volta (ataque, expedição, carroça, ajuda, socorro), a volta usa os mesmos pontos em ordem inversa. A meia-volta por "Chamar de volta" continua sendo a de hoje (inverte o que foi andado).
13. **Mudar na estrada** (pergunta 4): mudar os pontos de um grupo em viagem replaneja a partir do último da fila (o mesmo `Tail` do caminho cortado), já sem os pontos passados. Os membros não saltam: o grupo espera parado enquanto planeja (`Replanning`), como hoje.
14. **Caminho cortado no meio:** replaneja só o trecho cortado, do último da fila até o próximo ponto. Os pontos seguintes ficam.

### Quem usa e quem não usa

15. Usam (pergunta 1): todo grupo `TravelFaction.Village` que o jogador manda: `Deliver`, `Works`, `Expedition`, `Assault`, `Help`, `Rescue`, `Embassy`, `Tribute`, o reforço e a retomada do posto, a carroça buscada. Grupos que o jogo manda sozinho (condutor que vai buscar a carroça, despacho do prefeito) usam a rota livre, a não ser que a linha tenha caminho guardado.
16. Orcs e vizinhos nunca recebem pontos e não mudam de comportamento por causa deles.
17. **Ronda** (pergunta 6, opção a): a ronda de hoje passa a aceitar miliciano **convocado** (H2-6), além do lutador de ofício. Dispensado, ele sai da ronda e devolve a arma, como hoje. A ronda continua dentro da área carregada.

## Números (`RouteRules`, tabela nova; todos de teste)

| Nome | Valor | O que é |
| --- | --- | --- |
| `MaxPoints` | 8 | Pontos de passagem num caminho |
| `SnapReach` | 8 blocos | Distância em que o ponto procura chão de pé |
| `MinGap` | 6 blocos | Distância mínima entre dois pontos seguidos |
| `DetourWarn` | 2,0 | Caminho com mais que isso vezes o tempo da rota livre: diferença em terracota |
| `SavedPerLine` | 1 | Caminhos guardados por linha de carroça |
| `KnownWarn` | `CartRules.KnownReach` (16) | Trecho do caminho a esta distância de um trecho conhecido: aviso no cartão |

O tempo de cada trecho é o comprimento dele dividido pelo passo de quem anda: o do aldeão a pé, ou o da carroça por tipo de chão (`CartRules`). Sem número novo de velocidade.

## O que o jogador vê e faz

Fluxo (com a pergunta 7 em (a): prancha `Caminho-B`, peças do guia, família "Comércio e logística" e "Defesa"):

1. Na tela que manda o grupo (ficha da carroça, Atacar A, Grupo fora A, Expedição, Mandar ajuda), o botão **Traçar caminho** abre o mapa (Cidade › Mapa) com a ferramenta de pontos. A ferramenta é a mesma da ronda: chão põe ponto, ponto mostra o número, "Mover pontos", "Desfazer ponto", "Apagar", Enter conclui e Esc cancela. Funciona também no mundo, onde ele está desenhado.
2. A linha tracejada em mel liga os pontos. Cada trecho é pintado pelo tipo de chão que domina nele: estrada, trilha ou campo, como na prancha `Caminho-B`.
3. Uma **ficha lateral** lista os pontos, cada um com o trecho que o segue: tipo de chão e velocidade, "falta ponte · vão de 6", "escada · 2 toras", "trecho conhecido". No rodapé ficam o total em blocos e horas, a diferença para a rota livre, as toras e os trechos sem passagem.
4. Trecho sem passagem para a carroça: a linha mostra o que falta e o botão **Construir** (rampa ou ponte), que abre a frente de obra de H2-2 com o custo já calculado.
5. Ainda planejando: o cartão mostra "planejando…" no trecho, e os botões de partir ficam apagados com esse motivo.
6. **Guardar caminho** (só na linha fixa) e **Usar o caminho livre**.
7. Em viagem: no mapa (`Mapa-Grupos-A`), o marcador do grupo anda sobre a linha dos pontos. Os pontos já passados ficam apagados. A ficha de quem viaja diz "em viagem para X, ponto 2 de 4".

Sem texto que explica: o que o caminho custa (horas a mais, toras, trecho conhecido) está nos números e nos ícones da ficha.

## Casos de borda

- **Ponto inalcançável** (pergunta 5): o trecho que falha fica marcado com o motivo do planejador ("sem caminho", "falta ponte", "falta rampa", "faltam 3 toras"), e o grupo não parte. "Usar o caminho livre" parte pela rota de hoje. Para a carroça, a `CartBarrier` fica no fim do trecho que falhou.
- **Ponto em área não carregada:** é o caso normal. O planejamento é feito sobre o terreno gerado e as edições, e nada é carregado. A escada posta lá vira edição guardada (BASE-2).
- **Ponto que deixa de existir** (o jogador cava o chão dele, ou a lava cobre o lugar, H4-6): ao replanejar, o ponto procura chão a até `SnapReach`. Sem chão, o trecho falha como "sem caminho", e o grupo em viagem para e avisa, pela regra do caminho cortado.
- **Grupo atacado no meio:** o encontro acontece como hoje. Depois dele, o grupo volta à estrada onde parou e segue para o próximo ponto. Se ele virar para casa (assalto desfeito, carga roubada), a volta segue a pergunta 3.
- **Caminho que passa por outra área viva:** o grupo atravessa andando, como hoje. Um ponto dentro dessa área é alcançado a pé.
- **Ponto dentro do território do dragão ou da mancha** (H4-6, H4-4): não é recusado. O cartão mostra o perigo do trecho com o ícone da camada de ameaças, quando ela existir (H3-5).
- **Ordem cancelada:** "Cancelar" na ferramenta descarta os pontos novos e mantém os anteriores. Com o grupo já na estrada, "Chamar de volta" faz a meia-volta de hoje.
- **Destino deixa de existir:** a meia-volta de hoje, sem os pontos.
- **Save no meio:** salva com o grupo em qualquer trecho, planejando ou parado no ponto. Ao carregar, ele continua no mesmo trecho, com os mesmos pontos. Um planejamento em curso recomeça do mesmo `Tail`. A ferramenta aberta não vai para o save: ao carregar, ela está fechada e os pontos ainda não confirmados se perdem.
- **Carroça sem condutor no meio do caminho** (H2-2): quem vai buscá-la volta pela rota livre, a não ser que a linha tenha caminho guardado.

## Save

- Por grupo: a lista de pontos (célula) e, para cada ponto, o índice da rota onde ele cai (para saber os passados). Os pontos da volta, quando existem.
- Por linha de carroça: o caminho guardado (até 8 células).
- Por ronda: o turno e a política de hoje, mais a marca de quem é miliciano.

## O que NÃO entra

- Ronda longe da vila, em laço pela estrada (pergunta 6, opção b).
- Parada com tempo num ponto ("esperar 1 hora aqui"), emboscada armada pelo jogador e pontos com ordem de ação (colher, caçar, lutar) no caminho.
- Pontos para grupos orcs ou vizinhos, e rota desenhada a mão livre, célula por célula.
- Caminhos com nome, biblioteca de caminhos e mais de um caminho guardado por linha.
- Mudança no planejador: velocidade, escada, degrau e vau continuam como estão.

## Critérios de aceite

1. Grupo a pé com 2 pontos a 300 blocos: a rota contém as células dos dois pontos, em ordem crescente de índice.
2. Grupo sem pontos: rota igual à de hoje, célula por célula, com a mesma semente e o mesmo terreno.
3. Ponto clicado em água funda vai para o chão de pé mais perto, a até 8 blocos. Sem chão, o cursor recusa e mostra o motivo.
4. Trecho sem caminho entre os pontos 2 e 3: o grupo não parte, e o cartão marca o trecho 2–3 com "sem caminho". "Usar o caminho livre" parte com a rota de hoje.
5. Carroça com ponto do outro lado de um rio de 2 de fundo, sem ponte: a `CartBarrier` "falta ponte" fica na margem desse trecho.
6. Linha de posto com caminho guardado: 3 viagens seguidas passam pelos mesmos pontos. Apagado o caminho, a quarta viagem usa a rota livre.
7. Com a volta pelos mesmos pontos: a rota de volta de um ataque contém os pontos na ordem inversa.
8. Fosso cavado no trecho 2: o grupo replaneja só até o ponto 3, e os pontos 3 a n continuam na rota.
9. Pontos mudados com o grupo na estrada: a nova rota começa na célula do último da fila, e nenhum membro muda de posição mais que um passo num quadro.
10. Com um trecho conhecido no caminho da rota livre e pontos que o contornam a mais de 16 blocos, `Ambushes.RouteKnown` dá falso para a rota por pontos.
11. Toras de escada de três trechos são somadas. Faltando uma, o grupo não parte e diz "falta 1 tora para a escada".
12. Expedição com pontos: as regiões por onde os pontos passam ficam conhecidas na volta.
13. Ida e volta no save: grupo no trecho 2 de 4; grupo replanejando; linha com caminho guardado; ronda com miliciano convocado.
14. Planejar 8 trechos de 300 blocos não segura o quadro: o `WorstFrameMs` do `TravelSystem` fica abaixo do de uma rota sem pontos mais 1 ms.
15. Miliciano convocado posto na ronda anda os pontos no turno. Dispensado, sai da ronda.
16. Grupo orc e caravana vizinha nunca têm pontos e planejam como hoje.

Roteiro manual (15 min): mandar a carroça a um posto pela rota livre e ver o "trecho conhecido". Traçar 3 pontos por fora dele, ver "+40 min" na ficha, guardar o caminho e acompanhar duas viagens no mapa. Cavar um fosso no trecho 2 e ver o grupo replanejar só aquele trecho.

## Dependências

- BASE-2 (viagem, `WalkPlanJob`, replanejar por `Tail`) e H2-2 (carroça, `CartBarrier`, frente de obra): já no jogo.
- H2-3 (trecho conhecido) para o aviso, e H2-6 (milícia) para a ronda.
- H3-5: mapa que desenha só o conhecido e camada de ameaças. Sem a camada, o aviso de perigo do trecho fica só no conhecido de H2-3.
- Telas: `Caminho-B`, `Mapa-Grupos-A`, `Atacar-A`, `Atacar-Fora-A`, `Expedicao-B`, `Emboscada-B`. Com a pergunta 7 em (b), tudo espera a rodada nova.
- Arte: nenhuma de modelo. Os pontos e a linha são interface. O pino numerado é o da ronda.

## Como ficou (22/12)

Código: `Routes.cs` (números, ordens, cursor, linha, save), `TravelRoutes.cs` (pontos na estrada e prévia da ficha), `TravelPlan.cs` (`WalkPlanJob.Via`), `GameUI.Route.cs`. Testes: `RouteTests` (um por aceite), `RoutePerformanceTests`, `VillagerTests.Assault_ByPoints…` (aceite 7) e `VillagerTests.Patrols_AMusteredMilitiaman…` (aceite 15).

Diverge ou foi lido assim:

- **Corte (regra 14, aceite 8):** a rota nova vai do último da fila até o **primeiro ponto depois do corte** (passando pelos que faltam antes dele); do ponto em diante tudo fica igual.
- **Mudar na estrada (aceite 9):** a rota nova sai da célula do último da fila; quem está na frente volta pela própria fila até lá, para ninguém saltar.
- **Volta (regra 12):** ataque, socorro, ajuda e reforço voltam em grupo novo, que recebe os pontos ao contrário (valem por 2 dias, `ReturnKeepDays`, e só para voltar a até 64 blocos de onde saiu, `ReturnReach`: números provisórios).
- **Volta mais rápida** (escolhida na ficha, guardada na linha e no save): cumprido o recado, o grupo planeja a rota livre dali até em casa e espera por ela; sem rota livre (ou com escada que pede mais tora do que levam), volta por onde veio. As horas da ficha são as da ida (a volta é tratada como igual). A rota livre foge de escada nova e pode ser a mais lenta: na ficha ela só se chama "Mais rápida" quando é; senão, "Caminho livre". "Chamar de volta" continua a meia-volta de sempre.
- **Toras (regra 8):** contadas no job. Antes a conta corria no quadro, em toda viagem.
- **Construir:** leva ao lugar e abre a ferramenta de ponte ou rampa; o custo aparece ao marcar, não na ficha.
- **Partir:** a ficha conclui o caminho e volta à tela que manda o grupo; o botão de partir é o dela, e uma recusa diz o trecho.
- **Mapa:** os trechos são retos de ponto a ponto; só a rota livre é desenhada como é. Não mostra água.
- **Fica para depois:** o grupo e os pontos passados no mapa (`Mapa-Grupos-A`), e a camada de perigos (dragão, mancha) na ficha.
- Quem vai buscar uma carroça parada usa sempre a rota livre a pé.
