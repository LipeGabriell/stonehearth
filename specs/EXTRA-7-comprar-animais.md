# EXTRA-7 · Comprar animais

O Felipe pediu em 22/12 comprar animais. Hoje o primeiro casal vem de graça de um vizinho e, depois disso, só a cria aumenta o rebanho; quem não conhece os pastores não tem gado nunca. A compra passa a ser a única porta de entrada do rebanho (depois, cresce por cria), e o animal comprado vem andando pela estrada. **Aprovada em 22/12; nada disto está implementado.**

Fecha o que EXTRA-1 deixou de fora ("comprar animais do mascate", LACUNAS M-054) e muda duas regras dela: "o vizinho dá um casal" e "o jogador escolhe o sexo".

## Decidido em 22/12

1. Compra-se por encomenda ao mascate ou mandando buscar com a carroça.
2. Vendem os pastores (ovelha e gado) e os lavradores (galinha).
3. **O primeiro casal grátis acaba**: todo animal é comprado.
4. **O sexo é sorteado**: comprar dois não garante um casal.
5. O animal pode se perder numa emboscada.

## O que existe hoje (lido no código em 22/12)

- **Preço pronto, sem uso** (`Herd.cs`): `HerdRules.BuyPrice` (galinha 15, ovelha 40, gado 120 moedas) e `SellPrice` (6, 18, 54, na venda do excedente). O comentário aponta `Herd.Buy`, que **não existe**.
- **Primeiro casal** (`Pens.Found`): o primeiro cercado de cada tipo recebe um macho e uma fêmea na hora, **dentro do cercado, sem ninguém trazer**. Gado só com pastores conhecidos (`KnowsHerders`: a vila que produz lã e pano); sem eles, o diário diz "o gado tem de ser comprado", e não há onde.
- **Animal** (`Animals.cs`): `Kind`, `Pen`, `Female`, `Grow`, `Name`, `Health`. O campo **`Yoke`** já o faz andar ao lado de um aldeão: é como o boi acompanha o condutor da carroça e o lavrador (`Carts.Yoke`, `Herd.Yoke`).
- **Vizinhos** (`TownKinds.cs`): cinco tipos ligados (mineiros, lavradores, lenhadores, pescadores, **pastores**); os sete temas visuais (Serra, Rio, Bosque, Costa, Colinas, Maciço, Brejo) são os de `ARTE-controle` E12. São 3, 5 ou 7 vilas pelo tamanho do mundo, com o tipo saindo do terreno: **um mundo pode não ter pastores**.
- **Mascate** (`Towns.cs`, `TraderVisit`): vem a pé a cada 0,9 a 2,2 dias; com a rota de carroça aberta vem como **caravana** (H2-3, `NeighbourCaravans.cs`), que pode ser emboscada. Vila rival ou inimiga não manda ninguém.
- **Nossa carroça** (H2-2): entrega a um vizinho e volta (`Trade.CartBack`); numa emboscada os orcs levam o boi (+30 de Suprimento, EXTRA-1).
- **Começo do jogo**: 15 a 65 moedas pelas provisões escolhidas (`ColonySetup.FillKit`; +20 na Costa). As primeiras metas pagam 10 a 30 cada (madeira 10, colheita 15, cama 15, casa 20) e a Aldeia, 50. **Nenhuma vila vizinha comercia antes de uma expedição do Cartógrafo encontrá-la**, e o Cartógrafo vem do caçador experiente. O casal grátis era o que cobria esse tempo.
- **Teto**: 1 galinha por 4 células, 1 ovelha por 8, 1 cabeça de gado por 12; 40 animais por assentamento. Zonas **Pasto** e **Galinheiro** aprovadas (`MECANICAS-APROVADAS-ASTRA.md` §3), por entrar no menu (LACUNAS I-003); pelagem do gado sorteada para fundadores e herdada.

## A proposta

### Quem vende

1. Vende quem comercia com a vila (de desconfiada para cima; rival e inimiga não). Pastores: ovelha e gado. Lavradores: galinha; em mundo sem pastores, também ovelha e gado, 50% mais caros. Em mundo sem uma nem outra, a vila mais perto do estandarte vende os três, 50% mais caros.
2. Cada vila tem um **estoque de animais** pequeno, que se refaz: um animal vendido volta ao estoque em 5 dias. Sem estoque, a linha diz "volta em N dias".
3. **Preço**: a tabela × a cotação do dia, como qualquer item. Valem os descontos que já existem (tratado 10%, artesão amigo 10%). Só se vende adulto; a pelagem vem sorteada.
4. **Sorteio do sexo**: cada animal, 50% macho e 50% fêmea, sem compensação pelos anteriores. Sai de um hash do mundo, da vila e do número da compra, na hora de pagar: carregar o save não muda o resultado. O preço é o mesmo.
5. **Antes de pagar**, a linha mostra: o preço; "macho ou fêmea, 50%"; o que há no cercado e o que já vem ("no pasto: 2 fêmeas, sem macho"); e a chance de ficar com casal com a quantidade escolhida ("com 2: 50%", "com 3: 75%"; com um dos sexos já em casa, a chance do que falta). **Depois de pagar**, o sexo aparece na encomenda. Não há troca nem devolução; o que sobra sai pela venda de excedente do cercado.

### Encomendar ao mascate

6. Na janela do vizinho, com o mascate na vila, a linha do animal tem a quantidade, o que a regra 5 manda mostrar e **Encomendar**. Paga-se na hora.
7. Na visita seguinte o mascate traz o animal **andando ao lado dele** (`Yoke` no mascate): 1 por visita a pé; 2 com caravana. Galinha vem em gaiola, às costas, até 4 de uma vez.
8. Na estrada o mascate com gado anda a 90% do passo, como o boi.

### Mandar buscar

9. Na mesma linha, **Buscar com a carroça**: uma carroça livre, com condutor e escolta, viaja até a vila, paga ao chegar e volta com os animais andando ao lado. Até **4 animais** de uma vez (gado conta 2), e galinha em gaiola ocupa 1 pilha da carga cada 4. A carroça pode levar entrega na ida: é a mesma viagem.
10. Pastam nas paradas, pela regra do boi; sem pasto, comem 1 grão por dia da carga (gado 2). Sem comida, o grupo anda na metade do passo. Nenhum morre de fome (EXTRA-1).

### Chegar em casa

11. O animal chega à barraca do mascate (ou à carroça). O **Pastor**, ou um carregador livre, vai até ele, põe a corda (10 s) e o leva andando ao cercado do tipo com vaga mais perto. Só então ele entra no rebanho.
12. A compra exige lugar: sem cercado do tipo com vaga, contando o que já vem a caminho, o botão fica apagado com "sem vaga no pasto" ou "sem galinheiro".
13. Se o cercado some no meio, o animal fica amarrado onde chegou, com "sem pasto para [ovelha]" na aba Travando. Amarrado, é alvo de lobo e dragão como animal fora de cercado.
14. Cercado novo nasce **vazio**, com o botão "Comprar" na ficha.

### Os primeiros animais

15. **Tocador**: com um cercado pronto, vazio **ou sem casal**, e nenhuma vila que venda aquele animal já conhecida, a vila vendedora mais perto manda um tocador a pé. Ele chega 1 dia depois, com até 4 galinhas **ou** 2 ovelhas, e volta a cada 4 dias enquanto as duas condições durarem. Gado ele não traz: espera a vila conhecida.
16. O tocador vende na hora, pela tabela, com o mesmo sorteio e a mesma linha da regra 5. Aceita moedas ou **mercadoria do estoque**, pelo preço que o mascate paga. Só vende animal: a vila dele continua por descobrir, sem comércio, pedido nem relação.
17. **Quanto custa começar**: 1 galinha 15 moedas (cabe em qualquer começo; 23 em mundo sem lavradores, e aí a troca por mercadoria completa), 2 galinhas 30, 2 ovelhas 80. Até sair um casal compram-se 3 animais em média: 45 moedas em galinhas, 120 em ovelhas, 360 em gado.
18. **Sem travar**: nada da vila depende do rebanho (lavoura, caça, pesca e frutas dão a comida). Uma fêmea sozinha já dá ovo ou leite, e ovelha de qualquer sexo dá lã; o casal só é preciso para criar. Se o primeiro sai galo, o tocador volta em 4 dias, porque o cercado continua sem casal. Não se doma animal de rebanho no mato: não há galinha nem ovelha selvagem, e criá-las pediria fauna e arte novas.

### Na estrada

19. **Emboscada** (H2-3): orc sem carga a pegar leva um animal, como leva o boi; vale Suprimento pela tabela. Animal encomendado que o mascate perde: moedas devolvidas, e a encomenda pode ser refeita.
20. Lobo só ataca animal em viagem dentro de área carregada, pelas regras de rebanho fora de cercado.

### Com o animal de estimação (EXTRA-3)

21. Mascote não se compra: pela direção recomendada lá, ele é um coelho selvagem que um aldeão adota. Se o Felipe escolher a direção (b) daquela spec (cão e gato úteis), o filhote entra nesta mesma lista de encomenda, sem outra mecânica.

## Números (`HerdRules`, `AnimalTradeRules`; todos de teste)

| Nome | Valor | O que é |
| --- | --- | --- |
| `BuyPrice` | 15 / 40 / 120 | Galinha, ovelha, gado (o de hoje) |
| `NoHerdersMarkup` | ×1,5 | Animal vendido por vila que não é a do ofício |
| `TownStock` | pastores: 4 ovelhas, 2 cabeças de gado; lavradores: 6 galinhas | Animais à venda |
| `RestockDays` | 5 | Um animal vendido volta ao estoque |
| `PeddlerBrings` | 1 a pé, 2 em caravana; 4 galinhas | Por visita |
| `CartBrings` | 4 vagas (gado 2) | Buscar com a carroça |
| `LedPace` | 0,9 com gado, 1,0 sem | Passo de quem leva animal |
| `LeadSeconds` | 10 s | Pôr e tirar a corda (o `YokeSeconds` do boi) |
| `RoadGrain` | 1, gado 2 por dia | Sem pasto na parada |
| `FemaleShare` | 50% | Sorteio do sexo |
| `DroverDays`, `DroverEvery` | 1 dia, a cada 4 | Tocador: primeira vinda e as seguintes |
| `DroverHens`, `DroverSheep` | 4 ou 2 | O que o tocador traz |
| `StolenSupply` | galinha 5, ovelha 10, gado 30 | Suprimento para os orcs |

**Quando pesa.** Early game: um dia depois do primeiro galinheiro, o tocador vende galinhas a uma vila que já tem as 30 a 60 moedas das primeiras metas, ou toras para trocar. O gado espera a primeira expedição e 240 a 360 moedas; é ele que é o que mais muda a vila: leite, boi na carroça e no arado. Depois a compra é conserto: repor o macho morto, encher um pasto novo.

## O que o jogador vê e faz

- **Janela do vizinho** (`vizinhos-lista`, a grade de comércio): uma faixa **Animais** com ícone, preço, "tem 2", "macho ou fêmea, 50%", a chance de casal, Encomendar e Buscar com a carroça. Motivos no botão apagado: "sem vaga no pasto", "faltam 40 moedas", "sem carroça livre", "volta em 3 dias".
- **Ficha do cercado** (`Cercado-A`): "a caminho: 1 vaca"; vazio ou sem casal, o botão Comprar leva à vila que vende, ou diz "tocador em 1 dia".
- **Travando**: "[Pasto] sem casal" ganha o mesmo atalho; "animal amarrado sem pasto".
- **Mapa** (EXTRA-4): o pino da carroça que volta com gado mostra o animal.
- Componentes do guia (linha de custo, cartão, seletor). Sem tela nova.

## Casos de borda

- **Save no meio**: a encomenda paga (vila, tipo, sexo já sorteado), o número da compra, o tocador e quando volta, o animal andando com o mascate ou na carroça, amarrado, sendo levado ao cercado. O `Yoke` do boi não vai no save hoje; o do animal comprado vai.
- **Mascate que não vem** (guerra, vila arrasada, rival): a encomenda paga volta em moedas quando a vila deixa de comerciar.
- **Mascate que vira morador** ou morre com o animal em mãos: o animal fica amarrado onde ele estava.
- **Condutor caído na volta**: a carroça para (H2-2) e os animais ficam com ela.
- **Posto e cidade**: "Buscar com a carroça" leva ao assentamento de onde a carroça saiu; o mascate só vem à vila.
- **Tocador e perigo**: com ataque em curso ele não vem; pego por orcs ou lobos, outro vem em 4 dias. No cercado cheio ou apagado antes de ele chegar, dá meia-volta.
- **Dois do mesmo sexo**: o cercado fica "sem casal" (Travando) e funciona sem cria.
- **Teto de 40** do assentamento: conta como sem vaga.
- **Dificuldade**: Pacífico não tem emboscada; nada mais muda.

## O que NÃO entra

- Vender animal vivo a vizinho por viagem (o excedente continua vendido como hoje), leilão, feira de gado, raça e genética, animal selvagem à venda, montaria.
- Cabra: espera o tipo ser ligado (`GoatEnabled`); quando for, os pastores a vendem.
- Filhote à venda, aluguel de boi, animal como presente diplomático.

## Critérios de aceite

1. Encomendar 1 ovelha tira 40 moedas × cotação e mostra o sexo que saiu; na visita seguinte o mascate chega com ela ao lado, e ela só conta no rebanho depois de levada ao cercado.
2. Sem vaga no cercado, contando os que vêm, o botão fica apagado com o motivo.
3. Buscar 2 cabeças de gado: a carroça viaja, paga na chegada, volta a 90% do passo, e as duas entram no pasto andando.
4. A mesma carroça que leva uma entrega na ida traz os animais na volta.
5. Emboscada na volta: um orc livre leva 1 ovelha e o acampamento ganha 10 de Suprimento.
6. Mascate emboscado com encomenda: as moedas voltam ao cofre e a encomenda some.
7. Mundo sem pastores: os lavradores vendem gado a 180 × cotação; mundo com pastores não descobertos: "os pastores ainda não são conhecidos".
8. O primeiro cercado de cada tipo fica vazio: ninguém dá animal, nem com pastores conhecidos.
9. Vendido o estoque da vila, a linha diz em quantos dias volta, e volta.
10. Cercado sem macho com 1 carneiro comprado volta a dar cria pelas regras de EXTRA-1.
11. Em 400 compras de sementes diferentes, as fêmeas ficam entre 45% e 55%; salvar antes de pagar e carregar dá o mesmo sexo.
12. A chance de casal na linha bate com o cercado: vazio e 2 animais, 50%; já com 1 macho e 2 animais, 75%.
13. Vila nova, sem vizinho conhecido, com 15 moedas e um galinheiro vazio: o tocador chega em 1 dia e vende 1 galinha; saindo galo, volta 4 dias depois; sem moeda nenhuma, aceita toras do mesmo valor. A vila dele não fica conhecida.
14. Conhecida uma vila que vende aquele animal, o tocador não vem mais por ele.
15. Ida e volta no save em cada estado: tocador a caminho, encomenda paga, animal na estrada, amarrado, sendo levado.

Roteiro manual (10 min): abrir um galinheiro e comprar do tocador, uma vez com moedas e outra com toras; encomendar uma vaca; mandar a carroça buscar outra com um boi; ver o pastor levá-los ao pasto.

## A observar em jogo

- **Azar no sorteio**: 1 em cada 4 vilas ainda não tem casal com 3 animais, 1 em cada 8 com 4. Em gado, 4 animais são 480 moedas. Se irritar, o ajuste mais simples é o preço do gado ou a venda do que sobra.
- **Moedas do começo**: se 30 a 60 moedas nas galinhas atrasarem as outras compras, ou se a troca por toras sair barata demais.
- **O tocador** a cada 4 dias: se basta, ou se tira a pressa de explorar.
- **Gado só depois da expedição**: quando a primeira vaca chega de fato, numa partida normal.

## Dependências e ordem

- EXTRA-1, H2-2, H2-3, H3-2: no jogo. Pasto e Galinheiro em Zonas (I-003) de preferência antes. EXTRA-4 dá o pino.
- Ordem sugerida entre as cinco: **a segunda**, logo depois da EXTRA-4: é a menor e não mexe no ritmo de sobrevivência.
- Arte (aprovar antes): corda no animal, gaiola de galinha (às costas e na carroça), o tocador com a vara, ícone Animais no comércio. Provisório: o animal andando sem corda e o ícone do cercado. As 25 peças da fauna de criação já aprovadas (lote X) entram com o lote delas.

## Custo

**M**: a compra é pequena; o trabalho está no animal que viaja (mascate, tocador e carroça) e no save dele.
