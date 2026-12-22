# EXTRA-7 · Comprar animais

O Felipe pediu em 22/12 comprar animais. Hoje o primeiro casal vem de graça de um vizinho e, depois disso, só a cria aumenta o rebanho; quem não conhece os pastores não tem gado nunca. A compra resolve o cercado sem casal, o macho que morreu e o gado, e o animal comprado vem andando pela estrada. **Spec para ler e aprovar: nada disto está implementado.**

Fecha o que EXTRA-1 deixou de fora ("comprar animais do mascate", LACUNAS M-054).

## Para o Felipe decidir

A spec segue a primeira opção de cada pergunta.

1. **Como se compra?** (a) Dos dois jeitos: **encomenda** ao mascate, que traz na visita seguinte, e **mandar buscar** na vila com a nossa carroça. (b) Só a encomenda ao mascate.
2. **Quem vende?** (a) Pastores vendem ovelha e gado; lavradores vendem galinha; em mundo sem vila de pastores, os lavradores vendem também ovelha e gado, 50% mais caro. (b) Toda vila que comercia vende todo animal.
3. **O primeiro casal de graça continua?** (a) Sim, como hoje: galinha e ovelha sempre, gado só com pastores conhecidos. (b) Acaba: todo animal é comprado.
4. **O sexo do animal:** (a) o jogador escolhe. (b) Vem sorteado.
5. **O animal pode ser perdido no caminho?** (a) Sim: numa emboscada os orcs o levam, como já levam o boi; encomenda perdida pelo mascate é devolvida em moedas. (b) Não: chega sempre.

## O que existe hoje (lido no código em 22/12)

- **Preço pronto, sem uso** (`Herd.cs`): `HerdRules.BuyPrice` (galinha 15, ovelha 40, gado 120 moedas) e `SellPrice` (6, 18, 54, na venda do excedente). O comentário aponta `Herd.Buy`, que **não existe**.
- **Primeiro casal** (`Pens.Found`): o primeiro cercado de cada tipo recebe um macho e uma fêmea na hora, **dentro do cercado, sem ninguém trazer**. Gado só com pastores conhecidos (`KnowsHerders`: a vila que produz lã e pano); sem eles, o diário diz "o gado tem de ser comprado", e não há onde.
- **Animal** (`Animals.cs`): `Kind`, `Pen`, `Female`, `Grow`, `Name`, `Health`. O campo **`Yoke`** já o faz andar ao lado de um aldeão: é como o boi acompanha o condutor da carroça e o lavrador (`Carts.Yoke`, `Herd.Yoke`).
- **Vizinhos** (`TownKinds.cs`): cinco tipos ligados (mineiros, lavradores, lenhadores, pescadores, **pastores**); os sete temas visuais (Serra, Rio, Bosque, Costa, Colinas, Maciço, Brejo) são os de `ARTE-controle` E12. São 3, 5 ou 7 vilas pelo tamanho do mundo, com o tipo saindo do terreno: **um mundo pode não ter pastores**.
- **Mascate** (`Towns.cs`, `TraderVisit`): vem a pé a cada 0,9 a 2,2 dias; com a rota de carroça aberta vem como **caravana** (H2-3, `NeighbourCaravans.cs`), que pode ser emboscada. Vila rival ou inimiga não manda ninguém.
- **Nossa carroça** (H2-2): entrega a um vizinho e volta (`Trade.CartBack`); numa emboscada os orcs levam o boi (+30 de Suprimento, EXTRA-1).
- **Teto**: 1 galinha por 4 células, 1 ovelha por 8, 1 cabeça de gado por 12; 40 animais por assentamento. Zonas **Pasto** e **Galinheiro** aprovadas (`MECANICAS-APROVADAS-ASTRA.md` §3), por entrar no menu (LACUNAS I-003); pelagem do gado sorteada para fundadores e herdada.

## A proposta

### Quem vende

1. Vende quem comercia com a vila (de desconfiada para cima; rival e inimiga não). O que cada uma oferece está na pergunta 2.
2. Cada vila tem um **estoque de animais** pequeno, que se refaz: um animal vendido volta ao estoque em 5 dias. Sem estoque, a linha diz "volta em N dias".
3. **Preço**: a tabela × a cotação do dia, como qualquer item. Valem os descontos que já existem (tratado 10%, artesão amigo 10%). Fêmea e macho custam o mesmo. Só se vende adulto; a pelagem vem sorteada.

### Encomendar ao mascate

4. Na janela do vizinho, com o mascate na vila, a linha do animal tem o sexo, o preço e **Encomendar**. Paga-se na hora.
5. Na visita seguinte o mascate traz o animal **andando ao lado dele** (`Yoke` no mascate): 1 por visita a pé; 2 com caravana. Galinha vem em gaiola, às costas, até 4 de uma vez.
6. Na estrada o mascate com gado anda a 90% do passo, como o boi.

### Mandar buscar

7. Na mesma linha, **Buscar com a carroça**: uma carroça livre, com condutor e escolta, viaja até a vila, paga ao chegar e volta com os animais andando ao lado. Até **4 animais** de uma vez (gado conta 2), e galinha em gaiola ocupa 1 pilha da carga cada 4. A carroça pode levar entrega na ida: é a mesma viagem.
8. Pastam nas paradas, pela regra do boi; sem pasto, comem 1 grão por dia da carga (gado 2). Sem comida, o grupo anda na metade do passo. Nenhum morre de fome (EXTRA-1).

### Chegar em casa

9. O animal chega à barraca do mascate (ou à carroça). O **Pastor**, ou um carregador livre, vai até ele, põe a corda (10 s) e o leva andando ao cercado do tipo com vaga mais perto. Só então ele entra no rebanho.
10. A compra exige lugar: sem cercado do tipo com vaga, contando o que já vem a caminho, o botão fica apagado com "sem vaga no pasto" ou "sem galinheiro".
11. Se o cercado some no meio, o animal fica amarrado onde chegou, com "sem pasto para [ovelha]" na aba Travando. Amarrado, é alvo de lobo e dragão como animal fora de cercado.
12. **O primeiro casal** (pergunta 3) passa a vir pelo mesmo caminho: o mascate do vizinho traz os dois na visita seguinte ao cercado pronto, sem cobrar. Deixa de aparecer dentro do cercado.

### Na estrada

13. **Emboscada** (H2-3, pergunta 5): orc sem carga a pegar leva um animal, como leva o boi; vale Suprimento pela tabela. Animal encomendado que o mascate perde: moedas devolvidas, e a encomenda pode ser refeita.
14. Lobo só ataca animal em viagem dentro de área carregada, pelas regras de rebanho fora de cercado.

### Com o animal de estimação (EXTRA-3)

15. Mascote não se compra: pela direção recomendada lá, ele é um coelho selvagem que um aldeão adota. Se o Felipe escolher a direção (b) daquela spec (cão e gato úteis), o filhote entra nesta mesma lista de encomenda, sem outra mecânica.

## Números (`HerdRules`, `AnimalTradeRules`; todos de teste)

| Nome | Valor | O que é |
| --- | --- | --- |
| `BuyPrice` | 15 / 40 / 120 | Galinha, ovelha, gado (o de hoje) |
| `NoHerdersMarkup` | ×1,5 | Ovelha e gado dos lavradores em mundo sem pastores |
| `TownStock` | pastores: 4 ovelhas, 2 cabeças de gado; lavradores: 6 galinhas | Animais à venda |
| `RestockDays` | 5 | Um animal vendido volta ao estoque |
| `PeddlerBrings` | 1 a pé, 2 em caravana; 4 galinhas | Por visita |
| `CartBrings` | 4 vagas (gado 2) | Buscar com a carroça |
| `LedPace` | 0,9 com gado, 1,0 sem | Passo de quem leva animal |
| `LeadSeconds` | 10 s | Pôr e tirar a corda (o `YokeSeconds` do boi) |
| `RoadGrain` | 1, gado 2 por dia | Sem pasto na parada |
| `StolenSupply` | galinha 5, ovelha 10, gado 30 | Suprimento para os orcs |

**Quando pesa.** Early game: o casal de galinhas ou de ovelhas chega na primeira visita (dia 2 a 4), sem custo. Com 200 a 300 moedas (por volta da primeira estação) dá para o primeiro gado, que é o que mais muda a vila: leite, boi na carroça e no arado. A partir daí a compra é conserto: repor o macho morto, encher um pasto novo.

## O que o jogador vê e faz

- **Janela do vizinho** (`vizinhos-lista`, a grade de comércio): uma faixa **Animais** com ícone, sexo, preço, "tem 2", Encomendar e Buscar com a carroça. Motivos no botão apagado: "sem vaga no pasto", "faltam 40 moedas", "sem carroça livre", "volta em 3 dias".
- **Ficha do cercado** (`Cercado-A`): "a caminho: 1 vaca"; sem casal, o botão "Comprar um macho" leva à vila que vende.
- **Travando**: "[Pasto] sem casal" ganha o mesmo atalho; "animal amarrado sem pasto".
- **Mapa** (EXTRA-4): o pino da carroça que volta com gado mostra o animal.
- Componentes do guia (linha de custo, cartão, seletor). Sem tela nova.

## Casos de borda

- **Save no meio**: a encomenda paga (vila, tipo, sexo), o animal andando com o mascate ou na carroça, amarrado, sendo levado ao cercado. O `Yoke` do boi não vai no save hoje; o do animal comprado vai.
- **Mascate que não vem** (guerra, vila arrasada, rival): a encomenda paga volta em moedas quando a vila deixa de comerciar.
- **Mascate que vira morador** ou morre com o animal em mãos: o animal fica amarrado onde ele estava.
- **Condutor caído na volta**: a carroça para (H2-2) e os animais ficam com ela.
- **Posto e cidade**: "Buscar com a carroça" leva ao assentamento de onde a carroça saiu; o mascate só vem à vila.
- **Teto de 40** do assentamento: conta como sem vaga.
- **Dificuldade**: Pacífico não tem emboscada; nada mais muda.

## O que NÃO entra

- Vender animal vivo a vizinho por viagem (o excedente continua vendido como hoje), leilão, feira de gado, raça e genética, animal selvagem à venda, montaria.
- Cabra: espera o tipo ser ligado (`GoatEnabled`); quando for, os pastores a vendem.
- Filhote à venda, aluguel de boi, animal como presente diplomático.

## Critérios de aceite

1. Encomendar 1 ovelha fêmea tira 40 moedas × cotação; na visita seguinte o mascate chega com ela ao lado, e ela só conta no rebanho depois de levada ao cercado.
2. Sem vaga no cercado, contando os que vêm, o botão fica apagado com o motivo.
3. Buscar 2 cabeças de gado: a carroça viaja, paga na chegada, volta a 90% do passo, e as duas entram no pasto andando.
4. A mesma carroça que leva uma entrega na ida traz os animais na volta.
5. Emboscada na volta: um orc livre leva 1 ovelha e o acampamento ganha 10 de Suprimento.
6. Mascate emboscado com encomenda: as moedas voltam ao cofre e a encomenda some.
7. Mundo sem pastores: os lavradores vendem gado a 180 × cotação; mundo com pastores não descobertos: "os pastores ainda não são conhecidos".
8. O primeiro cercado de ovelhas não cria animal nenhum na hora; o casal chega com o mascate seguinte.
9. Vendido o estoque da vila, a linha diz em quantos dias volta, e volta.
10. Cercado sem macho com 1 carneiro comprado volta a dar cria pelas regras de EXTRA-1.
11. Ida e volta no save em cada estado: encomenda paga, animal na estrada, amarrado, sendo levado.

Roteiro manual (10 min): abrir um pasto e esperar o casal chegar andando; encomendar uma vaca; mandar a carroça buscar outra com um boi; ver o pastor levá-los ao pasto.

## Dependências e ordem

- EXTRA-1, H2-2, H2-3, H3-2: no jogo. Pasto e Galinheiro em Zonas (I-003) de preferência antes. EXTRA-4 dá o pino.
- Ordem sugerida entre as cinco: **a segunda**, logo depois da EXTRA-4: é a menor e não mexe no ritmo de sobrevivência.
- Arte (aprovar antes): corda no animal, gaiola de galinha (às costas e na carroça), ícone Animais no comércio. Provisório: o animal andando sem corda e o ícone do cercado. As 25 peças da fauna de criação já aprovadas (lote X) entram com o lote delas.

## Custo

**M**: a compra é pequena; o trabalho está no animal que viaja com o mascate e na carroça, e no save dele.
