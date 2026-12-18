# H3-1 · Cidade satélite e capital

Depende de BASE-3 (assentamentos), H2-1 (posto), H2-2 (carroça), H2-4 (posto atacado) e H2-6 (milícia).

## Decisão

Promover um posto a cidade. A cidade cresce sozinha, recebe gente própria e é cuidada por um prefeito, o que devolve a atenção do jogador para a capital. Em troca ela come mais, vira alvo, e o jogador passa a dirigi-la por uma diretriz em vez de ordem por ordem.

## Laço

Um posto dá certo → o jogador constrói a sede e concede a carta, escolhendo o prefeito → marca lotes e escolhe a diretriz → o prefeito planeja casas, enfileira produção, dá ofício a quem chega e convoca a milícia → a cidade manda excedente e imposto pela carroça → a capital sobe de nível com as cidades que mantém ligadas.

## Estado hoje

`Outposts.Charter` (`Outposts.cs`): botão que marca `Satellite = true` no posto antigo; a equipe máxima sobe de 4 para 6 e o ícone muda. `Outpost.Mayor` é um rótulo sem efeito. `TownRank` exige 2 satélites para o Centro Regional (`RegionalSatellites`); "capital" não existe. Tudo isso foi desligado por H2-1.

Sai: `Charter`, `CharterBlocked`, `Outpost.Satellite`, `Outpost.Mayor`, `Appoint`. Fica: `Mayors` (prefeito da vila principal, sem mudança) e a exigência de 2 cidades no `TownRank`, lida do jeito novo.

## Regras (`CityRules`)

### Conceder a carta

Na ficha do posto, **Conceder carta**. O posto precisa de tudo isto, e a ficha mostra o que falta:

| Requisito | Valor |
| --- | --- |
| Moradores | 6, o teto do posto |
| Casas | Cama sob teto para todos, em pelo menos 3 casas separadas |
| Comida própria | Lavoura ou cercado em uso no posto, e comida no estoque para 5 dias |
| Trabalho | 2 oficinas diferentes, cada uma com alguém do ofício morando lá |
| Entregas | 10 viagens de carroça que trouxeram carga do posto para a vila |
| Humor médio dos moradores | 0,6 ou mais |
| Idade do posto | 15 dias sem ter sido tomado |
| Sede construída | A peça **Mesa do prefeito** (nova) dentro de um cômodo com teto, que não seja casa de ninguém |
| A vila principal | Nível Vila ou acima |

A ideia é que a carta só saia de um posto que já funciona: cheio, com casa, comendo do que planta, produzindo e mandando carga há um tempo. O grupo fundador (2 a 6, H2-1) nunca cumpre isso ao chegar.

- **Mesa do prefeito:** peça 2 × 1, Carpinteiro, 4 toras e 1 pano. Uma por assentamento.
- Ao conceder, o jogador escolhe o **prefeito** entre os moradores adultos do posto.
- O assentamento passa de `Kind` Posto para Cidade. Não custa mais nada.

### O que muda ao virar cidade

| | Posto | Cidade |
| --- | --- | --- |
| Teto de moradores | 6 | 12 |
| Raio da área (BASE-1) | 3 colunas | 4 colunas |
| Imigrantes e viajantes | Não | Sim, pela regra da vila, com o humor médio da cidade |
| Casais e filhos | Sim | Sim |
| Marco | Marco de posto | Estandarte de cidade |
| Quem administra | O jogador | O prefeito, pela diretriz; o jogador continua podendo tudo |
| Conta para a capital | Não | Sim, se ligada |

O limite de 3 assentamentos além da vila (H2-1) não muda: podem ser os três cidades.

### O prefeito

Um morador de verdade, com casa na cidade. Mantém o ofício dele e trabalha normalmente, menos nas horas de despacho.

- **Despacho:** duas vezes por dia (manhã e tarde) ele anda até a mesa e fica 20 s de jogo. É aí que as decisões abaixo são tomadas. Sem chegar à mesa, nada é decidido naquele turno.
- **Qualidade:** `Mente` do prefeito. Com Mente ≥ 5, cada despacho toma até 3 decisões; abaixo disso, até 2.
- **Humor da cidade:** os moradores ganham "Temos prefeito" (+5, o mesmo pensamento de `Mayors`).
- **Trocar:** o jogador nomeia outro quando quiser. Prefeito morto, levado ou que saiu da cidade: se o jogador não nomeia em 1 dia, assume o adulto de maior Mente, com aviso.

### O que o prefeito decide

Sempre na mesma ordem; cada linha que resulta em ação gasta uma decisão do despacho.

| # | Quando | O que faz |
| --- | --- | --- |
| 1 | Há aviso de ataque à cidade | Convoca a milícia (H2-6). Dispensa no primeiro despacho sem ameaça. |
| 2 | Morador novo sem ofício | Dá o ofício que a diretriz pede e para o qual há ferramenta no estoque. |
| 3 | Comida abaixo de 2 dias | Enfileira receitas de comida nas oficinas que existem, e ajusta a linha de suprimento para levar mais comida da capital. |
| 4 | Morador sem cama | Planeja uma casa num lote livre, com a planta do lote. |
| 5 | Ferramenta em falta para um ofício em uso | Enfileira a receita, se há oficina; senão pede pela linha de suprimento. |
| 6 | Nada acima | Segue a diretriz (tabela seguinte). |

**Diretriz**, escolhida pelo jogador na ficha da cidade, trocável a qualquer hora:

| Diretriz | Ofício que dá a quem chega | O que faz com decisão livre |
| --- | --- | --- |
| Crescer | Lavrador, depois Construtor | Planeja uma casa a mais que o necessário, enquanto houver lote. |
| Produzir | O ofício da oficina que está sem ninguém | Mantém em fila a receita marcada pelo jogador como "produto da cidade" (uma, na ficha). |
| Defender | Guarda até 1 a cada 4 moradores | Enfileira lança e funda até haver uma arma por miliciano. |
| Manter | Trabalhador | Nada. |

O prefeito **nunca**: cava, corta árvore fora de zona, derruba construção, coloca peça de máquina, muda a diretriz, manda ou chama gente da capital. Essas ordens são só do jogador.

### Lotes

Zona nova, **Lote**, marcada pelo jogador na área de uma cidade. Cada lote guarda uma **planta** (das plantas salvas, `Blueprints`) e uma direção. O prefeito só constrói em lote, e só a planta que o lote guarda.

- O lote precisa caber a planta em chão que não precise ser cavado nem aterrado em mais de 1 bloco; senão o cursor recusa com o motivo.
- Sem lote livre, a decisão 4 não acontece e a ficha mostra "sem lote para casa".
- Lote com obra pronta deixa de ser lote.

### Ligada à capital

Uma cidade está **ligada** quando: tem prefeito, não está tomada (H2-4), e uma carroça completou a viagem entre ela e a capital nos últimos 3 dias.

- **Capital:** a vila principal passa a se chamar capital quando tem a primeira cidade ligada. É só nome e tela; a regra está no que cada cidade ligada dá.
- **Pontuação:** `TownScore` da capital soma metade da pontuação própria de cada cidade ligada (casas, estoque, humor, monumento, calculados só com o que é da cidade). As pessoas da cidade deixam de contar direto na capital.
- **Centro Regional:** continua exigindo 2 cidades, agora "ligadas".
- **Imposto:** cada cidade ligada junta 2 moedas por morador adulto por dia num cofre na mesa do prefeito. A carroça leva o cofre junto com a carga, e as moedas só entram no tesouro quando ela chega à capital. Carroça saqueada perde o imposto que levava (H2-3).
- Cidade que deixa de estar ligada: para de somar pontos e o imposto se acumula lá, até 100 moedas.

### Cidade infeliz ou vazia

- Humor médio abaixo de 0,35 por 3 dias: imigração para, e a cada dia um morador (o de pior humor) viaja para a capital e passa a morar lá. Aviso com pausa no primeiro dia.
- Menos de 3 moradores por 3 dias: a cidade volta a ser posto. A mesa fica; a carta pode ser concedida de novo quando os requisitos voltarem.
- Fome: vale a regra do posto (H2-1), mas o prefeito tenta antes a decisão 3.

### Ataque

A cidade é atacada pelas regras de H2-4. O estandarte de cidade pode ser tomado do mesmo jeito que o marco do posto. Cidade tomada não está ligada.

## Perto e longe

A cidade é uma área viva como o posto (BASE-1), só com raio maior. Não há simulação resumida: o prefeito existe para que ela ande sem o jogador olhando, não para economizar processamento. Os moradores contam no teto de aldeões do jogo; o teste de carga de BASE-1 passa a incluir uma capital e duas cidades cheias.

## Save

`Kind` do assentamento; prefeito; diretriz; produto da cidade; lotes com planta e direção; cofre de imposto; último dia em que a carroça ligou a cidade; dias de humor baixo e de população baixa; último despacho.

## Tela (mockup antes do código)

- **Ficha da cidade:** prefeito (com Mente e botão de trocar), diretriz com o que cada uma faz, produto da cidade, lotes livres, cofre de imposto, "ligada" ou o motivo de não estar, e as últimas decisões do prefeito (5 linhas).
- **Ficha do posto:** lista de requisitos da carta, com o que falta.
- **Zona Lote:** cursor com a planta fantasma e o motivo de recusa.
- **Painel da vila:** nome "Capital" e a parcela de pontos que vem de cada cidade.

## Bordas

- Prefeito convocado na milícia ou doente de cama: não despacha; a ficha mostra o motivo.
- Mesa do prefeito quebrada por orcs: sem despacho até ser consertada.
- A planta de um lote é apagada do disco: o lote fica sem planta e avisa.
- Jogador dá uma ordem que contraria o prefeito (cancela a obra que ele planejou): a ordem do jogador vale, e o prefeito não replaneja naquele lote por 2 dias.
- Cidade com 12 moradores: imigração para; filhos que crescem além do teto ficam, sem contar para nova imigração.
- Duas cidades e uma só carroça: cada linha precisa da sua carroça (H2-2); sem carroça, a cidade não fica ligada.
- Cidade volta a posto com mais de 6 moradores: ninguém é expulso; só não entra mais ninguém.
- Salvar durante o despacho: retoma com as decisões já tomadas contadas.

## Arte

Mesa do prefeito, estandarte de cidade (maior que o marco, menor que o da capital), cofre de imposto na carroça, pose de despacho (sentado à mesa escrevendo). Provisório: mesa comum, marco do posto, sem cofre visível.

## Aceite

1. Posto que cumpre todos os requisitos da tabela: a carta é concedida. Grupo fundador de 6 recém-chegado: não é. Tirando qualquer um dos requisitos, o botão fica apagado e diz qual falta.
2. Com diretriz Crescer e um lote com planta, um morador sem cama faz o prefeito planejar a casa no despacho seguinte, e os moradores a constroem com material da cidade.
3. Sem lote livre, nenhuma casa é planejada e a ficha mostra o motivo.
4. Imigrante que chega à cidade com diretriz Produzir e uma serraria sem ninguém recebe o ofício da serraria, se houver ferramenta.
5. Aviso de ataque à cidade: a milícia é convocada no despacho seguinte e dispensada depois.
6. O prefeito nunca cava nem derruba: um teste percorre 20 dias de cidade e confere que nenhuma ordem dessas foi criada por ele.
7. Uma cidade ligada soma metade da pontuação dela à capital; cortando a carroça por 3 dias, deixa de somar.
8. Com 2 cidades ligadas e os pontos, a capital chega a Centro Regional; com 1, não.
9. O imposto só entra no tesouro quando a carroça chega.
10. Humor baixo por 3 dias: um morador por dia volta à capital.
11. Ida e volta no save: cidade com prefeito em despacho, lote com obra pela metade, cofre com moedas, cidade desligada.

Roteiro manual (20 min): levar um posto a 6 moradores com casas, lavoura e duas oficinas, construir a sede, conceder a carta, marcar três lotes com uma planta de cabana, escolher Crescer, voltar à capital por 5 dias e conferir na volta que a cidade tem casas novas, gente nova com ofício e mandou imposto.

## Fora

Cidade com comércio próprio com vizinhos, mercado e mascate na cidade, eleição ou revolta do prefeito, lealdade, lei ou imposto ajustável, cidade que funda posto, prefeito que cava ou planeja muralha, simulação resumida de cidade fora de vista.
