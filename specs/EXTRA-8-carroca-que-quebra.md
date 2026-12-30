# EXTRA-8 · Carroça que quebra

O Felipe pediu em 22/12 a carroça que quebra. Ela passa a ter um **estado** que cai com o caminho, pouco na estrada boa e muito no mato, e o Engenheiro a conserta. Quem cuida dela não vê quebra nenhuma; quem a manda gasta vê a conta antes de partir. Quebrada no meio do caminho, a carroça, a carga e o condutor ficam lá de verdade. **Aprovada em 22/12 e implementada em 27/12**, com o eixo de bronze decidido em 25/12.

Fecha a lacuna de H2-2 e H2-6 "a carroça quebrada e o conserto pelo Engenheiro" (LACUNAS M-011).

## Decidido em 22/12

1. A carroça tem um estado visível, de 100 a 0; só quebra em 0.
2. O Engenheiro conserta. O condutor pode fazer **um só remendo, que não se repete até o Engenheiro consertar a carroça de verdade**.
3. Manutenção automática abaixo de 60.
4. A linha que não aguenta a viagem não parte; o jogador tem "mandar assim mesmo".
5. Emboscada em que os orcs pegam carga tira 20 de estado.
6. O condutor sem remendo espera 1 dia e volta a pé, e a carroça quebrada **fica marcada no mapa e no minimapa**, com a carga que ficou e as ordens.

## O que existe hoje (lido no código em 22/12)

- **Carroça** (`Carts.cs`, componente `Cart`): lugar, grupo, dono (posto, entrega, obra), condutor fixo, boi, arreio e o motivo de não partir (`Why`). **Sem estado, vida ou desgaste.** Feita só pelo Engenheiro (4 toras, 1 barra de ferro, 30 s); 24 pilhas, 32 com arreio, 40 com boi, 48 com os dois.
- **Caminho** (`CartRules`, `CartSurface.CartSeconds`): estrada e ponte 2,6 blocos/s; trilha 2,1; chão 1,6; subida de 1 a 1,0; vau 0,8; degrau de 2 em terra aberto em 20 s. O jogo já calcula **o tempo de cada passo da rota** (`TravelCarts.RefreshPace`, buffer `CartPace`), só quando a rota ou o terreno muda; o avanço por quadro só lê esse buffer.
- **Parada no caminho**: condutor caído, a carroça fica onde está com a carga (`CartStops`), e o trabalhador livre mais perto vai buscá-la (`CartSystem.Fetch`). Sem ninguém, diz "sem condutor livre".
- **Emboscada** (H2-3, `Ambushes.cs`): os orcs pegam pilhas, o boi ou um caído; a carroça em si não sofre nada. Patrulha que vê uma carroça marca o trecho como conhecido.
- **Engenheiro** (H2-6, `Engineers.cs`): monta e conserta balista e catapulta, só ele; `MendExperience` 8 por conserto; −10% de tempo por nível. O conserto de peça (`Wreckage`, `Broken`) pede 1 tora e espera enquanto há invasor.
- **Telas**: `Carroca-A` (condutor, carga, rota por trechos, Seguir, Chamar de volta) e `Carroca-B`, com a escolha em aberto (F-018).

## A proposta

### O estado

1. Cada carroça tem um **estado** de 0 a 100; nova, 100. Quem gasta é o caminho: cada passo da rota soma o desgaste do chão dele, multiplicado pela carga. Sem sorteio.
2. **Desgaste por passo** (tabela): estrada e ponte quase nada, trilha pouco, chão o quíntuplo da estrada, e mais em subida, vau e degrau aberto. Carga cheia desgasta 50% mais que vazia. O boi não muda o desgaste: muda a capacidade.
3. **Faixas**: até 50, boa; abaixo de 50, **gasta** (passo ×0,9); abaixo de 25, **frágil** (passo ×0,75, aviso no diário e pino em terracota); em 0, **quebrada**.
4. O que mais tira estado: emboscada em que os orcs pegaram carga, −20. Lava e fogo queimam a carroça como madeira (M-051), fora daqui.

### Antes de partir

5. Ao planejar a rota, o jogo soma o desgaste dela (ida e volta) no mesmo passo em que já calcula o tempo. A ficha mostra "gasta 13 · chega com 48".
6. Se a conta passa do estado, as linhas automáticas (posto, imposto, entrega, frente de obra) **não partem**: "precisa de conserto". O jogador pode mandar assim mesmo, e a ficha mostra em que ponto da rota ela quebra. Assim, quebra só vem de quem mandou, de emboscada ou de caminho cortado que fez dar a volta.

### Manutenção

7. Carroça estacionada abaixo do limite entra no trabalho do Engenheiro do lugar: ele leva o material e conserta ali, até 100. Custa 1 tora e 15 s a cada 25 pontos; começou abaixo de 25, mais 1 barra de ferro (o eixo). Os níveis dele encurtam o tempo, como nas máquinas, e ele ganha a experiência de conserto de hoje.
8. Posto e cidade com Engenheiro consertam na ponta de lá; sem, só na vila. Com invasor por perto, espera.

### Quebrada na estrada

9. Em 0 ela **para onde está**. Carga, boi e condutor ficam lá; a escolta também. Aviso com pausa "A carroça de [condutor] quebrou", e o pino fixo da EXTRA-4. O grupo come da carga e dorme no lugar, como em viagem.
10. **Remendo**: toda carroça sai com 2 toras de reserva, fora da carga. O condutor gasta as duas e 60 s, e ela volta a 15: frágil, anda ainda cerca de 650 blocos de chão com meia carga. Ela segue para a ponta mais perto e ali espera conserto. **O remendo não se repete**: a carroça fica marcada "remendada" até um Engenheiro a consertar, na vila ou na estrada, mesmo que faça outras viagens. Quebrou remendada, só o Engenheiro resolve. As 2 toras de reserva voltam a ela no conserto.
11. Quebrada, a ficha e o pino dão três ordens: **Mandar conserto** (o Engenheiro vai a pé, com 3 toras e 1 barra de ferro, e conserta no lugar até 60, em 40 s), **Buscar a carga** (outra carroça livre vai, passa a carga em 5 s por pilha e segue a entrega), **Largar** (condutor e escolta voltam a pé, o boi com eles; a carga fica).
12. Sem ordem, o condutor espera 1 dia e volta a pé. A carroça largada fica no lugar com a carga e **não some**. **Pino próprio** no mapa e no minimapa (EXTRA-4), com a roda partida, "quebrada há 3 dias", as pilhas que ficaram e se já foi remendada; dele se mandam as ordens de conserto e de buscar a carga a qualquer tempo. O pino sai quando ela é consertada ou trazida; o que os orcs levarem some da conta quando alguém do jogador vir.
13. **Perigo**: patrulha orc que vê a carroça parada marca o trecho, como hoje; um bando que chega a ela encontra quem estiver lá e luta pelas regras de H2-3. Sem ninguém, cada orc leva 1 pilha, uma vez.

## Números (`CartWear`, tabela nova; todos de teste)

| Nome | Valor | O que é |
| --- | --- | --- |
| `WearRoad`, `WearTrail`, `WearGround` | 0,003 · 0,007 · 0,015 | Por bloco andado, vazia |
| `WearSlope`, `WearFord` | 0,05 · 0,10 | Por subida ou descida de 1; por bloco de vau |
| `WearOpen` | 2 | Por degrau de 2 aberto |
| `WearLoad` | ×1 a ×1,5 | Vazia a cheia (pilhas ÷ capacidade) |
| `WornAt`, `FragileAt` | 50 (×0,9) · 25 (×0,75) | Faixas e passo |
| `AmbushWear` | 20 | Emboscada com carga levada |
| `KeepAbove` | 60 (muda na ficha) | Manutenção automática |
| `MendLogs`, `MendSeconds` | 1 tora e 15 s por 25 pontos | Na vila; +1 barra de ferro abaixo de 25 |
| `PatchLogs`, `PatchSeconds`, `PatchTo` | 2 · 60 s · 15 | Remendo do condutor, um até o próximo conserto do Engenheiro |
| `FieldTo`, `FieldSeconds` | 60 · 40 s | Conserto do Engenheiro na estrada |
| `StrandedDays` | 1 | O condutor espera isso e volta |
| `PeacefulWear` | ×0,5 | Desgaste no Pacífico |

**O que dá na prática**, numa linha de 300 blocos (600 ida e volta), com meia carga em média:

| Caminho | Gasta por viagem | Viagens de 100 até 25 |
| --- | --- | --- |
| Chão com 1 subida a cada 20 blocos | ~13 | 5 ou 6 |
| Trilha pisada, mesmas subidas | ~7 | 10 |
| Estrada, mesmas subidas | ~4 | 18 |

Conserto típico: 2 toras e 30 s de Engenheiro a cada 3 ou 4 viagens no mato; a cada 10 na estrada. É mais uma razão para pavimentar, somada ao tempo que a estrada já poupa.

**Quando pesa.** A primeira carroça nasce em 100 e o Engenheiro que a fez está na vila. A primeira manutenção vem depois da terceira ou quarta viagem longa, já com posto ou rota aberta: mid game. Quem não usa carroça não vê nada disto.

## O que o jogador vê e faz

- **Ficha da carroça** (`Carroca-A` ou B): barra de estado, "gasta 13 · chega com 48", o limite da manutenção com o seletor, Consertar agora, e as três ordens quando quebrada.
- **Rota no mapa**: o trecho que mais gasta em terracota; junto dele, o atalho para a obra de estrada ou rampa de H2-2.
- **Pino** (EXTRA-4): frágil em terracota; quebrada, o pino próprio com a carga e as três ordens.
- **Travando** (H3-5): "A carroça de [posto] precisa de conserto", "Sem Engenheiro para a carroça".
- Componentes do guia: barra, linha de custo, faixa de estado, aviso com pausa. Sem tela nova.

## Casos de borda

- **Save no meio**: estado, limite, se está remendada, quebrada desde quando, quem espera, o Engenheiro a caminho e o que leva, a carga passando de uma para outra. O desgaste da rota refaz-se com o passo (`PaceDirty`).
- **Sem Engenheiro** na vila: a carroça segue até ficar frágil e a linha para, com "sem Engenheiro". O remendo continua valendo na estrada. Sem Engenheiro também não há carroça nova, como hoje.
- **Viagem de fundação de um posto**: a mesma conta; se não aguenta, o cartão diz antes de juntar o grupo.
- **Imposto da cidade**: fica na carga da carroça quebrada e chega quando ela chegar.
- **Quebrada em vau, ponte ou área viva**: para na última célula seca; quem passa atravessa a célula dela, como hoje com a parada.
- **Chamar de volta** uma carroça quebrada: é a ordem Largar.
- **Caravana vizinha** e as carroças do clã: não têm estado (são desenho).
- **Dificuldade**: Pacífico, metade do desgaste; Normal e Desafiador iguais.

## O que NÃO entra

- Peças separadas (roda, eixo, lona), tipos de carroça, melhorias de carroça, carrinho de mão que quebra, boi que adoece na viagem.
- Desgaste de estrada e de ponte, lama, clima e neve no desgaste, oficina ou garagem de carroças.
- Chance escondida de quebra e quebra em carroça parada.

## Critérios de aceite

1. Numa rota de 600 blocos de chão plano, a carroça gasta o previsto na ficha, com erro de até 1 ponto.
2. A mesma rota coberta de estrada gasta menos de um quarto.
3. Cheia gasta 1,5 vez o que gasta vazia.
4. Carroça cujo estado não cobre a viagem: a linha do posto não parte e mostra "precisa de conserto"; "mandar assim mesmo" parte, e ela quebra no ponto que a ficha previu.
5. Estacionada com 55 e limite 60, o Engenheiro a conserta até 100 com 2 toras; com 20, usa 4 toras e 1 barra de ferro.
6. Quebrada na estrada: a carga e o condutor continuam ali; o remendo a leva a 15 e ela chega à ponta mais perto; na viagem seguinte, sem ter passado pelo Engenheiro, ela quebra de novo e o remendo não aparece; consertada por ele, volta a aparecer.
7. Mandar conserto: o Engenheiro viaja com o material, conserta até 60 e volta com o grupo.
8. Buscar a carga: outra carroça recebe as pilhas, uma a uma, e entrega; o pagamento é pelo que chegou.
9. Sem ordem, o condutor volta depois de 1 dia; 10 dias depois a carroça e a carga continuam lá, e o pino, no mapa e no minimapa, mostra as pilhas e dá as ordens.
10. Emboscada em que os orcs levam 1 pilha tira 20 de estado; emboscada vencida sem perda, nada.
11. Gasta anda a ×0,9 e frágil a ×0,75.
12. Sem Engenheiro, a linha para com o motivo.
13. Ida e volta no save: quebrada com o condutor esperando; Engenheiro a caminho; remendo pela metade.
14. O desgaste não custa por quadro: é somado do buffer da rota ao avançar.

Roteiro manual (15 min, com o estado posto em 30 pelo F9): mandar uma entrega longa "assim mesmo", ver a quebra no ponto previsto, o remendo, a volta mancando e o conserto; pavimentar metade do caminho e comparar a conta na ficha.

## Dependências e ordem

- H2-2, H2-3, H2-6: no jogo. EXTRA-4 (o pino e a ficha do grupo): antes. EXTRA-2 (rota por pontos): a conta de desgaste segue a rota escolhida, e um desvio pela estrada passa a valer por dois motivos.
- Ordem sugerida entre as cinco: **a terceira**, depois de EXTRA-4 e EXTRA-7.
- Arte (aprovar antes): carroça quebrada (roda caída, inclinada, com e sem carga), pose de conserto ajoelhado com martelo, ícone de estado da carroça e o do pino (roda partida). Provisório: a carroça de hoje inclinada, a pose de construir, o ícone do martelo.

## Custo

**M**.
