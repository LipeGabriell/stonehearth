# H4-2 · Alquimia

Depende de H4-1 (a tábua do alambique libera tudo aqui, e de lá vêm os ingredientes). O tônico de febre usa H2-5. As regiões seguintes (H4-3 a H4-6) acrescentam receitas a esta bancada; cada uma traz a sua.

## Decisão

Em que gastar ingredientes raros. Cada poção resolve um aperto de um jeito que nada mais resolve, mas os ingredientes vêm do fundo da caverna, em pouca quantidade. Guardar para o ataque, gastar para descer mais fundo, ou vender caro ao vizinho.

## Laço

A segunda ruína dá a tábua do alambique → o jogador monta a bancada e dá o ofício a alguém → grupos trazem ingredientes das cavernas → o alquimista faz doses → o jogador define quando cada poção é usada → um ataque, uma febre ou uma descida gasta as doses → falta ingrediente, e é preciso descer de novo.

## Estado hoje

- Chá de ervas (Cozinheiro, forno, 2 ervas → 2 chás): cura resfriado.
- Atadura (Cozinheiro ou Tecelão).
- "Infusão" (`RegionalDiscovery.Brew`): curandeiro, 2 cogumelos → 1 chá. Sai: é um atalho que duplica o chá.
- Receitas têm no máximo dois insumos (`RecipeDef.In1`, `In2`). As poções respeitam isso.
- Nenhum efeito temporário de item existe em aldeão.

## Regras (`AlchemyRules`)

### Ofício e bancada

- **Alquimista:** ofício novo, só disponível depois da tábua do alambique. Ferramenta: **almofariz** (item novo; Pedreiro, bancada de pedreiro, 2 pedras). Aptidão: Mente, com Curiosidade e Diligência.
- **Bancada de alquimia:** peça 2 × 1; Carpinteiro monta com 3 toras, 1 cristal e 1 vaso. Precisa estar sob teto.
- **Frasco:** item novo; Pedreiro, forno de cerâmica, 1 argila → 2 frascos. Cada receita abaixo gasta os insumos e 1 frasco por dose, tirado do estoque; sem frasco, a receita fica parada com o motivo. O frasco volta ao estoque quando a dose é usada.
- Nível do alquimista: do nível 2 em diante, cada receita rende 1 dose a mais.

### As poções

Sete, cada uma com um efeito que nada mais no jogo dá.

| Poção | Insumos → doses | Tempo | Efeito | Dura |
| --- | --- | --- | --- | --- |
| **Poção de cura** | 2 ervas, 1 cogumelo → 2 | 12 s | Devolve 50% da vida na hora. Dada a um caído, ele se levanta com 50%. | Instantânea |
| **Tônico de febre** | 2 ervas, 1 peixe cego → 2 | 12 s | Cura a febre num tratamento só (H2-5). Num cercado, cura a doença do rebanho de uma vez. | Instantânea |
| **Elixir de visão** | 2 cogumelos luminosos → 2 | 14 s | Quem bebe não sofre nada por estar no escuro (H4-1): trabalha e enxerga normal. Rastejantes continuam atacando quem está fora do claro. | 1 dia |
| **Óleo de rastejante** | 1 glândula, 1 cera → 3 | 14 s | Passado na arma: ataque +1 contra criaturas vivas (não vale contra a sentinela de pedra). | 1 dia |
| **Tônico de vigor** | 2 ervas, 1 mel → 2 | 12 s | Trabalho 20% mais rápido e não sente sono. | 1 dia, e no dia seguinte "Ressaca": trabalho 10% mais lento |
| **Pele de pedra** | 1 coração de pedra, 1 cristal → 4 | 20 s | Defesa +1,5. Passo 15% mais lento. | 10 minutos de jogo |
| **Adubo alquímico** | 1 peixe cego, 2 cogumelos → 3 | 12 s | Espalhado num canteiro (1 dose por 9 blocos): a próxima colheita dali cresce 50% mais rápido. | Uma colheita |

- **Um efeito por vez:** um aldeão sob efeito de uma poção que dura não bebe outra que dura; a nova só entra quando a primeira acaba. Cura e tônico de febre não contam.
- Poção não estraga.
- Vender: cada dose vale de 25 a 60 moedas (tabela de preço em `MarketExchange`); as vilas vizinhas passam a poder querer poções (`Wants`).

### Quando cada poção é usada

Ninguém bebe sozinho por capricho. O jogador define a regra de cada poção num painel; o padrão é o da tabela.

| Poção | Regras possíveis (padrão em negrito) |
| --- | --- |
| Cura | **O curandeiro usa ao tratar caído ou ferido abaixo de 30%.** · Lutadores levam 1 dose cada quando há aviso de ataque e bebem sozinhos abaixo de 30% (3 s) · Guardar |
| Tônico de febre | **O curandeiro usa ao tratar febre.** · Guardar |
| Elixir de visão | **Guardar** · Quem entra em salão profundo bebe 1 antes |
| Óleo de rastejante | **Guardar** · Lutadores de ofício passam na arma quando há aviso de ataque · E a milícia também |
| Tônico de vigor | **Guardar** (só por ordem) |
| Pele de pedra | **Guardar** · Lutadores corpo a corpo bebem quando o inimigo chega a 20 blocos |
| Adubo | **Guardar** · O lavrador aplica nos canteiros marcados pelo jogador |

- **Ordem direta:** na ficha de qualquer aldeão, "Dar poção": ele anda até o estoque, pega e bebe (3 s). Vale para todas.
- Usar é sempre físico: alguém anda até a dose, ou a leva consigo. Quem leva dose e cai, deixa a dose no chão.
- "Guardar N": cada regra automática respeita uma reserva mínima definida pelo jogador, por poção.

### Em viagem

Grupo de expedição, de ataque ou de escolta pode levar poções: na janela do grupo, uma linha por poção com a quantidade. Em encontro (BASE-2), valem as mesmas regras de uso. Na expedição além da borda (H2-6): cada dose de cura levada anula um "volta ferido" e, se houver ferido que morreria, o salva, gastando a dose.

### Ingredientes

| Ingrediente | De onde |
| --- | --- |
| Ervas, cogumelo, mel, cera, argila | Já existem |
| Cogumelo luminoso, peixe cego, glândula de rastejante, coração de pedra, cristal | H4-1 |

Cada região seguinte traz ingredientes e receitas próprias; elas entram nesta bancada e neste painel de regras, sem mudar o que está aqui.

## Save

Ofício e ferramenta; bancada; doses em estoque (são itens); efeito ativo em cada aldeão (qual, quanto falta, ressaca pendente); dose levada por cada lutador; canteiros com adubo; regras de uso e reservas.

## Tela (mockup antes do código)

- **Painel de alquimia:** as sete poções com o efeito em uma linha, doses em estoque, a regra de uso e a reserva.
- **Ficha do aldeão:** efeito ativo com o tempo que resta; "Dar poção".
- **Janela de grupo:** poções levadas.
- As receitas entram na árvore de receitas que já existe (`GameUI.RecipeTree`).

## Bordas

- Poção de cura dada a alguém com vida cheia: recusada com o motivo.
- Lutador levando dose é levado pelos orcs: a dose vai com ele e se perde.
- Tônico de vigor em quem já está com ressaca: o efeito entra, e a ressaca seguinte dura 2 dias.
- Elixir de visão acaba com o aldeão no fundo: ele passa a sofrer o escuro na hora e procura o claro, como quem fica sem vela.
- Pele de pedra em arqueiro: permitido por ordem direta; a regra automática só vale para corpo a corpo.
- Adubo num canteiro já adubado: recusado.
- Bancada sem teto (o teto foi tirado): receitas param com o motivo.
- Alquimista único morre: as doses ficam; nada mais é feito até outro receber o ofício e o almofariz.

## Arte

Bancada de alquimia (alambique de cobre e vidro em blocos, frascos), almofariz, frasco vazio e cheio em sete cores, pose de trabalho na bancada, gesto de beber (3 s), marca visual discreta em quem está sob efeito (cubinhos da cor da poção subindo, pela regra de partículas quadradas). Provisório: bancada do cozinheiro e o gesto de comer.

## Aceite

1. Antes da tábua do alambique, o ofício de Alquimista e a bancada não aparecem; depois, aparecem.
2. Cada receita gasta os insumos e 1 frasco por dose; sem frasco, para com o motivo; o frasco volta ao ser usada a dose.
3. Poção de cura num caído: ele levanta com 50% da vida.
4. Tônico de febre cura num tratamento, e cura um cercado doente de uma vez.
5. Com elixir de visão, um mineiro no escuro trabalha na velocidade normal; um rastejante ainda o ataca.
6. Óleo: o ataque sobe 1 contra orc e contra rastejante, e não sobe contra a sentinela.
7. Tônico de vigor: +20% no dia e −10% no dia seguinte.
8. Pele de pedra: defesa +1,5 e passo mais lento por 10 minutos.
9. Adubo: a colheita seguinte do canteiro chega 50% mais rápido; a outra depois dela, no tempo normal.
10. Um aldeão sob elixir de visão não bebe tônico de vigor até o primeiro acabar.
11. Com a regra "lutadores levam cura", cada lutador pega 1 dose no aviso de ataque e bebe abaixo de 30%; a reserva mínima é respeitada.
12. A "infusão" do curandeiro não existe mais.
13. Ida e volta no save: aldeão com efeito ativo e ressaca pendente; lutador com dose; canteiro adubado; regras e reservas.

## Fora

Poção que dá atributo permanente, veneno contra aldeões, bomba e explosivo, transmutação de metal, poção inventada por experimento (combinar ingredientes às cegas), efeitos colaterais além da ressaca, alquimista que encanta ferramenta ou máquina (sem tecnomagia), poções de magia (ficam com os magos).
