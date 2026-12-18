# H3-4 · Vivência e família

Independente das outras do Horizonte 3. As marcas de cativeiro, febre e fome usam H1-3, H2-5 e H2-1; enquanto essas não existirem, a marca correspondente fica sem como ser ganha.

## Decisão

Em quem investir e quem arriscar. Um aldeão passa a carregar o que viveu, e uma família passa a ser algo que o jogador reconhece e pode perder. Mandar o veterano para a luta, deixar o mestre ensinando, ou manter junta a família de ferreiros são escolhas que hoje não existem.

## Estado hoje

- **Personalidade** (`Trait`, 12 e "Tranquilo"): uma, sorteada. Tem efeito.
- **Linhagem** (`FamilyTrait`): Oficina, Horta, Despensa, Trilha; uma, herdada (`VillagerTraits.Inherit`); +8% no que toca.
- **Méritos** (`VillagerMerit`): 5, por contagem de feitos (construiu 80, fabricou 25, colheu 20, explorou, resgatou); +10% a +15%.
- **Títulos** (`Deeds.Titles`): 9 por contagem de feitos (Lenhador de mão cheia aos 50 cortes, Terror dos orcs aos 5 orcs, e os outros). Só nome.
- **Família** (`Families.cs`): adultos com humor ≥ 0,75 formam par pela ordem do número de registro; 3 dias felizes dão um filho; até 2. O filho mistura a aparência dos pais, herda a linhagem e sorteia a personalidade. Atributos não vêm dos pais. Não há sobrenome nem árvore.
- Luto existe como pensamento (`ThoughtKind.Mourning`) para a vila toda. Nada do que acontece a alguém deixa marca permanente.

## Parte A · Vivência

### Títulos passam a valer

Cada título de `Deeds.Titles` passa a dar um bônus permanente a quem o tem. Os limiares não mudam.

| Título | Ganho aos | Bônus |
| --- | --- | --- |
| Lenhador de mão cheia | 50 árvores | Corta 15% mais rápido |
| Toupeira da vila | 120 blocos cavados | Cava 15% mais rápido |
| Mãos de construtor | 250 blocos postos | Constrói 15% mais rápido |
| Artesão dedicado | 60 itens feitos | +1 faixa de qualidade no que faz |
| Mão verde | 60 colheitas | 10% de chance de colher 1 a mais |
| Catador de frutinhas | 40 arbustos | Colhe arbusto em metade do tempo |
| Pescador de histórias | 30 peixes | Pesca 20% mais rápido |
| Terror dos orcs | 5 orcs | Ataque +0,5 contra orcs |
| Anjo da guarda | 5 tratados | Trata e levanta caído 25% mais rápido |

Os 5 méritos de hoje ficam como estão. Um aldeão pode ter todos os títulos e méritos que ganhar.

### Marcas: o que aconteceu com ele

Camada nova, **Marca** (`VillagerMark`, bits salvos). Vem de acontecimentos, não de contagem de trabalho. Um aldeão guarda no máximo **3 marcas**; ganhando a quarta, o jogador escolhe qual sai (janela com pausa).

| Marca | Como ganha | Efeito |
| --- | --- | --- |
| Veterano | Lutou em 3 ataques que a vila venceu | Recua com 10 pontos de Coragem a mais. Milicianos e lutadores a até 6 blocos dele recuam com +5. |
| Cicatriz | Caiu em combate e foi levantado | Defesa +0,25. Na primeira luta depois disso, recua mais cedo (Coragem −15), uma vez só. |
| Liberto | Foi levado pelos orcs e resgatado | Ataque +0,5 contra orcs. Pensamento "Lembra do cativeiro" (−5) sempre que há aviso de ataque. |
| Enlutado | Perdeu parceiro, filho, pai ou mãe | Pensamentos ruins pesam 20% menos para ele. Não forma novo par por 10 dias. |
| Curado | Teve febre e sarou | Imune a febre. Resfriado dura metade. |
| Calejado de fome | Abandonou um posto por fome | Sente fome 8% mais devagar. Nunca mais aceita ser mandado para o mesmo posto. |
| Mestre | Chegou ao nível máximo de um ofício | Quem trabalha na mesma oficina que ele, no mesmo ofício, ganha experiência 25% mais rápido. |
| Viajado | Voltou de 3 expedições ou de 5 viagens de emissário | Em viagem, o grupo dele anda 10% mais rápido. Como emissário, +0,02 de relação por missão. |
| Pai ou mãe de família | Criou 2 filhos até adultos | Humor +5 enquanto um filho morar no mesmo assentamento. |
| Fundador | Estava no grupo que ergueu um posto que virou cidade | Humor +5 morando naquela cidade. Como prefeito dela, +1 decisão por despacho. |

Regras gerais:

- A marca é dada na hora do acontecimento, com uma linha no diário e um aviso ("[Nome] agora é Veterano").
- Cada marca só se ganha uma vez.
- A marca não passa para os filhos.
- Mercador e viajante que viram moradores chegam sem marcas.

## Parte B · Família

### Sobrenome e casa

- Todo adulto que chega (fundador, imigrante, vizinho que se muda) tem **sobrenome**, sorteado de uma lista, sem repetir na vila enquanto houver nome livre.
- Um casal mantém cada um o seu. O filho leva o sobrenome do pai ou da mãe de quem herdou a linhagem.
- **Família**, para o jogo, é o conjunto dos vivos com o mesmo sobrenome ligados por parentesco (casal, pais, filhos, irmãos, avós).
- A casa onde um casal dorme ganha, sem nome dado pelo jogador (`HouseName` vazio), o nome "Casa dos [Sobrenome]", com os dois sobrenomes se forem diferentes.

### Formar par

Sai o par pela ordem do registro. Uma vez por dia, entre os adultos solteiros com humor ≥ 0,75 que moram no mesmo assentamento, forma-se o par dos dois que **mais tempo passaram perto um do outro** nos últimos 5 dias (a até 6 blocos, acordados; um contador por dupla, só entre solteiros). Empate: o par com idades de chegada mais próximas. Parentes até primos não formam par.

### O que o filho herda

| Do filho | Regra |
| --- | --- |
| Aparência | Como hoje (mistura). |
| Linhagem | Como hoje. Se os dois pais têm a mesma, ela vem **forte**: o bônus é 12% em vez de 8%. |
| Personalidade | 25% a do pai, 25% a da mãe, 50% sorteada. |
| Mente, Corpo e Espírito | Cada um é a média dos pais, arredondada, com −1, 0 ou +1 ao acaso, dentro dos limites de hoje. |
| Bônus de atributo | Sorteados, como hoje. |
| Marcas, títulos e méritos | Nada. |
| Ofício | Ao crescer, se receber o ofício de um dos pais, começa com 25% da experiência que aquele pai tem nele ("aprendeu em casa"). |

### Viver junto

- **Morar perto:** quem mora no mesmo assentamento que o parceiro e os filhos menores tem "Família por perto" (+5). Separado deles por ordem do jogador (mandado a um posto, H2-1): "Longe da família" (−8) enquanto durar. Expedição e viagem curta não contam.
- **Criança acompanha:** mandar um adulto para um posto leva junto os filhos menores dele, se o parceiro também vai ou não existe.
- **Luto de família:** além do luto geral que já existe, parceiro, pais e filhos do morto recebem "Luto na família" (−15, 5 dias) e a marca Enlutado.
- **Órfão:** criança sem pai nem mãe vivos é acolhida pelo casal mais feliz do assentamento, que ganha "Acolheu uma criança" (+5, 5 dias). Ela mantém o sobrenome.
- **Viúvo:** pode formar novo par depois de 10 dias.
- O limite de 2 filhos por casal não muda.

### Árvore

Cada aldeão guarda o registro do pai e da mãe (`Parents`: dois números de registro, 0 para quem chegou de fora). Os mortos ficam num **livro da vila** (`VillageRecord`): nome, sobrenome, pais, rosto, ofício, títulos e marcas, dia e causa da morte. É o que permite desenhar a árvore com quem já morreu.

## Save

Marcas; contadores que levam a cada marca (ataques vencidos, expedições, viagens de emissário, filhos criados); sobrenome; pais; linhagem forte; contador de convivência entre solteiros; o livro da vila.

## Tela (mockup antes do código)

- **Ficha do aldeão** (redesenho da parte de traços): quatro grupos lado a lado, cada um com o efeito escrito: personalidade, linhagem, títulos e méritos, marcas. Sobrenome no nome. Parceiro, pais e filhos com rosto, clicáveis.
- **Árvore da família:** janela aberta pela ficha; vivos e mortos, com rosto, ofício e marcas; clicar num vivo leva à ficha.
- **Lista de moradores:** opção de agrupar por família.
- **Escolher qual marca sai**, ao ganhar a quarta.
- **Livro da vila:** os mortos, em ordem, com a causa.

## Bordas

- Os dois pais morrem antes de o filho crescer: vale a regra do órfão; "aprendeu em casa" ainda vale, com a experiência que o pai tinha ao morrer (guardada no livro).
- Aldeão com 3 marcas e o jogador não escolhe (fecha a janela): a marca nova não entra.
- Casal em que um é mandado para o posto e o outro fica: os filhos ficam com quem fica.
- Vizinho que se muda para a vila (H3-2): traz o sobrenome dele; não tem pais no livro.
- Todos os sobrenomes da lista em uso: repete, e a família continua sendo definida pelo parentesco.
- Título ganho por alguém que já tem o mérito do mesmo trabalho: os dois bônus se multiplicam.
- Morador levado e nunca resgatado: entra no livro como "levado pelos orcs".

## Arte

Nenhuma no mundo. Na interface: ícone para cada marca e cada título (pixel art, quadrado), e as linhas da árvore.

## Aceite

1. Aldeão com 50 cortes ganha o título e passa a cortar 15% mais rápido; o mesmo teste para cada título com bônus de velocidade.
2. Lutar em 3 ataques vencidos dá Veterano; um miliciano a 6 blocos dele recua mais tarde do que um longe.
3. Cair e ser levantado dá Cicatriz, com a defesa maior e o recuo mais cedo só na luta seguinte.
4. Quarta marca abre a escolha; sem escolher, nada muda.
5. Todo adulto novo tem sobrenome; o filho leva o do pai ou da mãe de quem veio a linhagem.
6. Dois pais com Tradição de oficina dão um filho com a tradição forte (12%).
7. Em 400 nascimentos com sementes fixas, a personalidade vem de um dos pais em cerca de metade, e cada atributo do filho nunca fica a mais de 1 da média dos pais.
8. Filho que recebe o ofício do pai começa com 25% da experiência dele.
9. Solteiros que passam os dias na mesma oficina formam par antes de dois que nunca se encontram.
10. Morte de um parceiro: o outro recebe "Luto na família" e a marca Enlutado, e não forma par por 10 dias.
11. Adulto mandado a um posto sem a família: "Longe da família".
12. A árvore mostra um avô morto, com rosto e causa da morte.
13. Ida e volta no save: marcas, sobrenomes, pais, livro da vila, contador de convivência.

## Fora

Amizade e inimizade entre aldeões, ciúme e separação, casamento como cerimônia, herança de bens, idade e morte por velhice, gêmeos, adoção por escolha do jogador, casamento com morador de vila vizinha, traços negativos de nascença, marca que passa de pai para filho.
