# EXTRA-10 · Fogueira em níveis, aliança de casamento e troféu da galhada

Aprovada pelo Felipe em 25/12/2026. Os números são **valores de teste** e ficam em `FireRules` (`VillageFire.cs`) e `RingRules` (`Rings.cs`).

## 1. A fogueira da vila em quatro níveis (no lugar do santuário)

A vila começa com uma fogueira ao lado do estandarte. Ela é o nível 1 e não custa nada. Os outros níveis crescem no mesmo lugar.

| Nível | Nome | Custo | Aquece até | Trabalho à noite sem perder ritmo até | Claro na caverna | Dá a mais | Libera |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | Fogueira | vem com a vila | 5 | 6 | 9 | | |
| 2 | Fogueira de pedra | 12 pedras, 4 toras | 8 | 10 | 12 | | Vila |
| 3 | Lareira da praça | 20 pedras, 16 tijolos de pedra, 4 barras de bronze | 10 | 12 | 14 | +5 de ânimo na festa da colheita e na Festa do reino | Cidade |
| 4 | Chama da capital | 8 barras de bronze, 4 barras de ouro, 4 cristais | 12 | 14 | 16 | +15% de chance de viajante por dia; imigrantes esperam 25% menos | Centro Regional (com as 2 cidades ligadas) |

- **Obra física.** O clique na fogueira abre a ficha; *Melhorar* pede o próximo nível. Nada sai do estoque ao pedir. Quem constrói busca cada material na pilha e entrega ali (até três pessoas, uma por material). Com tudo entregue, alguém trabalha no lugar: 30, 45 e 60 s. O que falta e tem receita vira pedido automático.
- **O fogo não apaga.** Durante a obra a fogueira continua no nível de antes, com luz, calor e gente em volta.
- **Lugar.** Do primeiro pedido em diante a fogueira guarda 3 × 3 blocos planos: ninguém passa por cima e nada mais cabe ali. Sem espaço, a ficha diz o motivo, e *Mover* leva a fogueira (com a obra) para outro ponto.
- **Desistir** deixa no chão o que já foi entregue; o nível não muda.
- **Chuva**: ao relento, a fogueira não aquece na chuva (como antes). Debaixo de um teto, aquece.

### Dá para chegar em qualquer mundo?

- Pedra, tora, tijolo de pedra: desde o começo. Bronze: cobre e estanho, veios do mundo todo, na fornalha.
- Ouro: veio fundo (de 30 blocos para baixo) no mundo todo, sem tábua de ruína; uma cidade amiga também vende o minério.
- Cristal: só em caverna profunda, com picareta de ferro, e o relevo Patamares não tem caverna profunda. Por isso o **cristal entrou nas encomendas raras**: uma cidade amiga (amizade 0,5) vende por 60 moedas cada. A tela da cidade mostra agora duas ofertas (minério de ouro e cristal).
- Nenhum material pede o título que o nível libera.

### O santuário saiu

`PartKind` 26 fica **reservado**. Saíram o catálogo, os menus (a categoria Marcos), o custo, os textos, o modelo e a conta de monumento na promessa "Obra de orgulho". A antiga peça "fogueira da vila" (2 × 2, pelo menu) também não se coloca mais: o custo dela é o do nível 2, e o número 25 passou a guardar o lugar da fogueira.

## 2. Aliança de casamento

- **Uma joia por pessoa.** Cada um do par busca uma joia no estoque, vai até o outro e a entrega. Assim cada aliança é uma joia de verdade: sai da pilha, vai na mão, fica com alguém e nunca se divide.
- Quem usa a aliança tem "Usa a aliança do casamento" (+4 de ânimo) enquanto o casamento dura.
- Formar par **não depende** de joia. A joia que sobra continua no estoque, para vender ou dar a vizinhos.
- Na morte, as alianças de quem se foi passam ao filho ou filha mais velho; sem filhos, ficam com o par; sem ninguém, caem no chão como joia. A aliança de quem ficou viúvo vira lembrança (não conta para o ânimo), e um casamento novo pede outra.
- A ficha (Vida › Família) mostra "Usa aliança", "Sem aliança" e quantas da família a pessoa guarda.

## 3. Troféu da galhada branca

- Peça de enfeite (`PartKind` 65): 1 galhada branca e 1 tora, 2 × 2 blocos na face de uma parede. Beleza 4, a do crânio do dragão.
- Em Colocar › Enfeites, o clique numa parede vira a peça para ela. Sem 2 × 2 de parede atrás, ou a mais de 2 blocos do chão de quem pendura, não vai.
- Se a parede sai, a galhada e a tora caem no chão. *Guardar* devolve a galhada ao estoque.
- Não entra no cajado do Druida (recusado pelo Felipe).

## Save

Nível, obra (entregue por material e trabalho feito) e lugar da fogueira; alianças de cada aldeão; o troféu, como toda peça.

## Arte

Nível 1: a fogueira de sempre. Nível 2: a fogueira A aprovada (lote 13, pedras baixas). Níveis 3 e 4 e o troféu: modelos nossos **provisórios** (`Tools/voxart/things.py`). O fogo é sempre partícula em cubinhos.

## Fora deste lote

Bônus de ferramenta comum, ferro e aço negro; eixo de bronze da carroça (EXTRA-8).
