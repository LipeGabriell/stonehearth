# EXTRA-9 · Conquistas

O Felipe disse em 22/12: "algo que precisa ter são conquistas, sinto falta no jogo". Esta spec cria o registro permanente dos feitos do jogador, que sobrevive ao mundo onde aconteceram, com uma lista de 88 conquistas, 39 delas liberando um enfeite. (New Game+ ficou de fora, por decisão dele na mesma conversa.) **Spec para ler e aprovar: nada disto está implementado.**

## Decidido em 22/12

1. **As conquistas são do jogador** (perfil): valem entre mundos, num arquivo próprio fora do save, que sobrevive a saves descartados e a atualizações do jogo, com o registro de em que mundo e quando cada uma saiu.
2. **A recompensa é cosmética.** Nenhum bônus de poder.
3. **A tela abre nos dois lugares**: numa aba do Diário e no menu principal, fora da partida.
4. **Honestidade**: mundo em que a bancada de depuração foi usada não ganha conquistas; no Pacífico, as de combate não contam.

## Para o Felipe decidir

A spec segue a primeira opção de cada pergunta.

1. **O tamanho da lista?** (a) As 88 abaixo; risque as de que não gostar. (b) Só as 25 da primeira fatia por enquanto, e o resto você escolhe depois de jogar.
2. **As secretas aparecem na tela?** (a) Como "???", com a contagem delas. (b) Não aparecem até serem ganhas.
3. **Trocar a cor ou o brasão do estandarte?** (a) Alguém vai até ele com 1 tecido e 1 tinta e troca o pano. (b) Muda na hora, de graça, pela tela.
4. **Os ícones?** (a) Um por tema (17) e um próprio para cada lendária (6). (b) Um próprio para cada conquista (88).

## Objetivo

Dar ao jogador algo que fica quando a vila acaba, reconhecer jeitos opostos de jogar (pacífico ou conquistador, uma vila enorme ou muitas pequenas) e sugerir, só pela lista, coisas que ele não tentaria. Não orienta o começo do jogo (isso é das Metas) e não deixa a vila mais forte.

## O que existe hoje (lido no código em 22/12)

| O que | Onde | De quem é | O que dá |
| --- | --- | --- | --- |
| **Metas** (11, três escondidas) | `Milestones.cs`; Cidade › Metas | Do mundo, no save (`ColonyMilestones`) | 10 a 60 moedas e 15 pontos no nível da vila |
| **Título da vila** (Acampamento, Aldeia, Vila, Cidade, Centro Regional) | `TownRank.cs` | Do mundo | 50 a 800 moedas, escolha de caminho, governo |
| **Títulos, méritos e marcas** (9, 5 e 11) | `Deeds.cs`, `Marks.cs` | Do aldeão; morrem com ele e ficam no livro | Bônus permanente ou efeito nele |
| **Tutorial e guias** (5 passos, 6 guias) | `Guides.cs` | Do mundo | Nada: ensinam |
| **Diário** | `ColonyLog` | Do mundo | Nada. Guarda só as 40 últimas linhas |
| **Livro da vila** | `VillageRecord.cs` | Do mundo | Nada: os mortos, com causa, títulos e marcas |

**A diferença de papel:**

- **Meta** diz o que fazer agora, e paga por isso. É da vila.
- **Título e marca** dizem quem o aldeão virou, e mudam o que ele faz. São dele.
- **Conquista** diz o que **você** já fez no jogo, em qualquer vila. Não ajuda a vila e não se perde.

Nenhuma conquista repete a condição de uma Meta. Na aba Metas, a meta escondida aparece hoje com o texto "Conquista escondida" (`GameUI.Town.cs`); passa a "Meta escondida".

**O que falta para verificar conquistas:**

- Os feitos (`VillagerDeed`) são contados por aldeão. Quando ele morre, a conta some: o livro guarda títulos e experiência, não os feitos. **A vila não tem total de quase nada.**
- As Metas são verificadas por varredura, algumas vezes por segundo (`MilestoneSystem`), com consultas a todas as peças e obras. Onze metas aguentam; 88 conquistas, não.
- O mundo não tem identidade própria no save (só a semente e o nome da vila, que muda e pode se repetir).
- Não há nada guardado do jogador além das configurações (`PlayerPrefs`).

**Onde um enfeite pode se apoiar:**

- O pano do **estandarte da vila** já é um modelo separado do mastro (`props/banner_flag_0` a `_2`), e o do **estandarte de tecido** também (`furniture/clothbanner_cloth`): dá para trocar a cor e pintar um desenho sem modelo novo.
- **Tecido** e **tinta** já são itens, e a tinta quase não tem uso.
- O **nome da vila** é livre (`VillageName`); epíteto não existe.
- Estátua, chafariz, troféu do chefe e crânio do dragão já são peças de praça.

## A proposta

### O que é uma conquista

1. Registro permanente de um feito: **nome**, **condição** em uma frase, **tema**, **dificuldade** (fácil, média, difícil, lendária) e ícone. Ganha uma vez, não se perde.
2. Cada uma guarda **a primeira vez**: data do computador, nome da vila, dia do jogo, dificuldade do mundo e, se foi alguém, o nome e o ofício dele na hora. "Devolveu o favor · Vila do Rio, dia 74 · Brita, guarda."
3. **Secreta**: aparece como "???" até ser ganha.

### O perfil

4. Um arquivo só: `persistentDataPath/perfil/conquistas.json`, **fora** da pasta dos saves (`aconchego`). Um por usuário do computador. Gravado na hora de cada conquista, primeiro num arquivo temporário e depois trocado, com a versão anterior guardada como `.bak`.
5. Atualização do jogo não apaga nada: o que o arquivo tem e o jogo não conhece mais (id retirado) fica guardado e não aparece. O formato leva número de versão. É a única exceção à regra de saves descartáveis.
6. **Registro por mundo**: o perfil guarda também, para cada mundo, quais conquistas saíram nele e em que dia. Repetir num mundo novo uma já ganha não dá alerta: só uma linha no diário. A tela tem o filtro "Neste mundo".
7. Para isso o mundo ganha uma identidade (`WorldId`, sorteada ao criar e guardada no save).

### Os tipos de condição

| Tipo | O que é | Exemplo |
| --- | --- | --- |
| **Fato** | Aconteceu uma vez | "O cajado" |
| **Conta** | Um número no mundo; a tela mostra o progresso | "Roda gasta", 0/50 |
| **Coleção** | Um de cada, no mundo | "Canteiro de tudo", 0/7 |
| **Nunca** | Chegar a um ponto sem ter feito algo naquele mundo | "Mãos limpas" |
| **Do perfil** | Junta mundos diferentes | "Já vi de tudo", 0/5 |

## A lista

Colunas: **Dif.** F fácil, M média, D difícil, L lendária. **Pac.** vale no Pacífico (sim ou não). **De onde vem**: o ponto do código que avisa; "dia" é a conta feita uma vez por dia. **Novo** marca contador que hoje não existe (em "Contadores novos"). **Falta** diz a mecânica ainda não integrada: `OFI` cinco níveis e qualidade, `E3` mascote, `E5` sede e fome, `E6` velhice, `E7` comprar animais, `FUR` Fúria Vulcânica, `GUA` grande guardião. O sinal ★ marca as que liberam um enfeite (lista em "Os enfeites").

"Morador" não conta mascate, viajante nem emprestado. Todo número é de teste.

### Começo

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `porta-aberta` | A porta está aberta ★ | Aceite o primeiro imigrante. | F | sim | `AcceptImmigrant` (`Towns.cs`) |  |
| `todos-na-cama` | Todo mundo na cama | Amanheça com 6 moradores ou mais, todos tendo dormido em cama. | F | sim | dia (`SleptInBed`) |  |
| `foi-e-voltou` | Foi e voltou | Uma expedição volta com todos os que partiram. | F | sim | `Back` (`Journeys.cs`) |  |
| `volta-do-ano` | A volta do ano | Complete as quatro estações na mesma vila (24 dias). | F | sim | dia |  |
| `inverno-farto` | Inverno de barriga cheia | Passe um inverno inteiro sem nenhum morador faminto. | M | sim | dia, e quando alguém fica "Faminto" (novo) |  |

### Vila e casa

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `no-mapa` | Já está no mapa | A vila chega a Aldeia. | F | sim | `TownRanks.Update` |  |
| `quarto-de-rei` | Quarto de rei | Alguém dorme num quarto de 3 estrelas. | F | sim | fim do sono (`RoomStars`) |  |
| `rua-principal` | Rua principal | Tenha 10 casas prontas na vila. | M | sim | obra concluída, 0/10 |  |
| `bloco-sobre-bloco` | Bloco sobre bloco | A vila assenta 5 000 blocos à mão. | M | sim | `DoBuild` (novo), 0/5 000 |  |
| `todos-sorrindo` | Todo mundo sorrindo | Vire o dia com 10 moradores ou mais, todos Alegres ou Radiantes. | M | sim | dia |  |

### Ofícios e peças

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `um-de-cada` | Um de cada | Tenha gente em 12 ofícios diferentes ao mesmo tempo. | M | sim | `DoTakeProfession`, 0/12 |  |
| `obra-prima` | Obra-prima | Um artesão da vila faz um móvel obra-prima. | M | sim | `FinishCraft` |  |
| `tudo-gira` | Tudo gira | Uma só rede de eixos move 4 máquinas com energia cheia. | M | sim | recálculo da rede |  |
| `obra-assinada` | Obra assinada | Um artesão da vila faz a primeira peça Épica. | M | sim | `FinishCraft`, peça feita | OFI |
| `maos-de-mestre` | Mãos de mestre ★ | Um morador chega a Mestre no ofício. | D | sim | subida de nível | OFI |
| `ainda-corta` | Ainda corta | Um inimigo cai por uma arma Épica feita por alguém que já morreu. | D | não | `Defeated` (arma, autoria, livro) | OFI |

### Comida e criação

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `nasceu-no-pasto` | Nasceu no pasto | Nasce o primeiro filhote num cercado da vila. | F | sim | `Morning` (`Animals.cs`) |  |
| `mesa-variada` | Mesa variada | Faça pão, ensopado, torta e peixe assado. | F | sim | `FinishCraft` (novo), 0/4 |  |
| `canteiro-de-tudo` | Canteiro de tudo ★ | Colha as sete culturas: trigo, cenoura, nabo, milho, abóbora, linho e flor de tinta. | M | sim | `DoFarm` (novo), 0/7 |  |
| `cada-um-com-seu-nome` | Cada um com seu nome | Tenha 5 animais de cercado com nome, vivos ao mesmo tempo. | M | sim | `Morning` (`Animals.cs`), 0/5 |  |
| `despensa-cheia` | Despensa cheia | Vire o dia com 12 moradores ou mais e comida para 10 dias. | M | sim | dia |  |
| `a-seca-passou` | A seca passou | Atravesse uma seca do começo ao fim sem nenhum morador faminto. | M | sim | fim da seca, "Faminto" (novo) |  |

### Defesa e orcs

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `portao-fechado` | Portão fechado | Vença o primeiro ataque dos orcs à vila. | F | não | `EndRaid` (`Lives.cs`) |  |
| `cade-o-chefe` | Cadê o chefe? ★ | Derrube um chefe orc. | M | não | `Defeated` (`Defense.cs`) |  |
| `tres-numa-pedrada` | Três numa pedrada | Uma só pedra de catapulta acerta 3 orcs. | M | não | impacto da pedra (`SiegeEngines.cs`) |  |
| `fogueira-apagada` | Fogueira apagada | Destrua um acampamento orc. | M | não | `CampAssaults.Destroy` |  |
| `nem-um-arranhao` | Nem um arranhão ★ | Vença um ataque de 5 orcs ou mais sem ninguém cair, ser levado ou morrer. | D | não | `EndRaid`, `KnockDown` (novo) |  |
| `de-volta-ao-mastro` | De volta ao mastro | Traga para casa o estandarte que o inimigo já tinha fincado no lugar dele. | D | não | `Banners.Raised` (novo: esteve fincado) |  |

### Postos e estradas

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `segunda-fogueira` | Segunda fogueira | Funde um posto avançado. | F | sim | `Found` (`OutpostSystem.cs`) |  |
| `roda-gasta` | Roda gasta ★ | As carroças da vila completam 50 viagens com carga. | M | sim | chegada da carroça (novo), 0/50 |  |
| `quatro-cantos` | Os quatro cantos ★ | Conheça o maciço gelado, o pântano, a floresta ancestral e o vulcão do mesmo mundo. | M | sim | região conhecida (`Regions.PlaceOf`), 0/4 |  |
| `estrada-limpa` | Estrada limpa | Vença uma emboscada sem perder uma pilha de carga nem uma pessoa. | M | não | fim do encontro (novo) |  |
| `de-volta-para-casa` | De volta para casa | Retome um posto que os orcs tomaram. | D | não | `PostRaids.Retaken` |  |

### Cidade e governo

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `virou-cidade` | Virou cidade | A vila chega a Cidade. | M | sim | `TownRanks.Update` |  |
| `o-nome-continua` | O nome continua ★ | No Reinado, o filho do governante herda o governo. | D | sim | sucessão (`Government.cs`) |  |
| `centro-de-tudo` | No centro de tudo ★ | A vila chega a Centro Regional. | D | sim | `TownRanks.Update` |  |
| `de-tudo-um-pouco` | De tudo um pouco | Governe 10 dias sob cada um dos quatro governos. Vale somar mundos. | D | sim | dia (novo, perfil), 0/4 |  |

### Vizinhos

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `trocou-de-endereco` | Trocou de endereço | Um morador de vila vizinha se muda para a sua. | M | sim | `AcceptImmigrant` (com origem) |  |
| `pode-chamar` | Pode chamar ★ | Firme uma aliança. | M | sim | `Resolve` (`Envoys.cs`) |  |
| `chegamos-a-tempo` | Chegamos a tempo | Seu socorro chega e a vila vizinha resiste ao ataque dos orcs. | M | não | `End` (`TownRaids.cs`) |  |
| `boa-vizinhanca` | Boa vizinhança ★ | Conheça todas as vilas do mundo e tenha todas como amigas ao mesmo tempo (relação 0,35). | D | sim | `Diplomacy.Change` |  |

### Família e vidas

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `choro-novo` | Choro novo | Nasce a primeira criança da vila. | F | sim | `BeBorn` (`Families.cs`) |  |
| `focinho-gelado` | Focinho gelado | Alguém volta para casa com um mascote. | F | sim | fim da adoção | E3 |
| `aprendeu-em-casa` | Aprendeu em casa | Um filho começa no ofício do pai ou da mãe já com parte da experiência dele. | M | sim | `Lives.OnTookTrade` |  |
| `vida-inteira` | Uma vida inteira ★ | Um morador morre de velhice, depois de alguém ir se despedir dele. | M | sim | morte de velhice | E6 |
| `cabe-mais-um` | Cabe mais um | Uma criança órfã, acolhida por outro casal, cresce. | D | sim | `Day` (`Families.cs`, `GuardianId`) |  |
| `devolveu-o-favor` | Devolveu o favor ★ | Alguém que já foi solto da jaula dos orcs volta lá e solta outra pessoa. | D | não | `CampAssaults.FreeCaptives` (marca Liberto) |  |
| `tres-geracoes` | Três gerações ★ | Nasce uma criança com avô ou avó que mora ou morou na vila. | D | sim | `BeBorn` (`ParentA`, `ParentB`, livro) |  |

### Mundo profundo

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `fundo-do-fundo` | O fundo do fundo | Alguém da vila acha um salão profundo. | F | sim | salão achado (`DeepHallState`) |  |
| `prateleira-de-frascos` | Prateleira de frascos ★ | Faça 7 poções diferentes no mesmo mundo. | D | sim | `FinishCraft` (novo), 0/7 |  |
| `as-seis-tabuas` | As seis tábuas ★ | Leve as seis tábuas antigas para a vila. | D | sim | `DeepKnowledge.Deliver`, 0/6 |  |
| `coracao-de-pedra` | Coração de pedra | Derrube uma sentinela de pedra. | D | não | morte da sentinela (`DeepCaveSystem.cs`) |  |

### Montanhas

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `lona-e-lenha` | Lona e lenha ★ | Um grupo espera uma nevasca na tenda e todos chegam ao destino. | M | sim | chegada do grupo (`TravelTent`, novo) |  |
| `visita-educada` | Visita educada ★ | O troll come 3 oferendas suas e continua vivo. | M | sim | `Offer` (`Massif.cs`, novo), 0/3 |  |
| `a-mesa-e-nossa` | A mesa é nossa ★ | Derrube o troll da montanha. | D | não | morte do troll (`Massif.cs`) |  |

### Pântano

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `fregues-da-bruxa` | Freguês da bruxa | Aprenda as quatro receitas da bruxa. | M | sim | `DoVisitWitch`, 0/4 |  |
| `a-terra-respira` | A terra respira ★ | Mate o coração da corrupção. | D | sim | `Swamps.KillHeart` |  |

### Floresta

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `a-floresta-respondeu` | A floresta respondeu | Alguém da vila fala com o espírito da floresta. | F | sim | fim da conversa (`VillagerForest.cs`) |  |
| `o-cajado` | O cajado | Um morador se torna Druida. | D | sim | fim do rito (`Rite`) |  |
| `nem-um-galho` | Nem um galho ★ | Chegue a Guardiã (Favor 80) sem nunca ter derrubado uma árvore ancestral. | D | sim | mudança de faixa (`AncientTreeState.Felled`) |  |
| `raizes-que-lutam` | Raízes que lutam ★ | O grande guardião luta ao lado da vila e vocês vencem. | L | não | fim da defesa | GUA |

### Vulcão e dragão

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `passos-de-la` | Passos de lã | Tire 5 peças do tesouro, uma depois da outra, sem acordar o dragão. | D | sim | `DoSteal` (novo), 0/5 |  |
| `tres-dias-no-calor` | Três dias no calor ★ | Um morador se torna Mago de Fogo. | D | sim | fim do rito (`FireMage.cs`) |  |
| `nao-voltou-mais` | E não voltou mais ★ | O dragão do vulcão foge do mundo, ferido pela sua gente. | D | não | `Vanquish` (`Dragon.cs`) |  |
| `cranio-na-praca` | O crânio na praça ★ | Mate um dragão e exponha o crânio dele na vila. | L | não | peça pronta (`DragonSkull`) |  |
| `furia-vencida` | Depois da fúria ★ | Vença o dragão em Fúria Vulcânica sem ninguém morrer na luta. | L | não | `Vanquish`, mortes na luta (novo) | FUR |

### Eventos

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `colheita-na-cinza` | Colheita na cinza ★ | Colha um canteiro que ficou sob a cinza da erupção. | M | não | `DoFarm` (`FieldCell.Ashen`) |  |
| `cortada-pela-raiz` | Cortada pela raiz | Encerre um surto cortando uma raiz, ou corte a semente antes de ela virar coração. | M | não | `RootCut`, `KillSeed` (`Surge.cs`) |  |
| `lamina-do-ceu` | A lâmina do céu ★ | Forje uma lâmina estelar. | D | sim | `FinishCraft` |  |
| `o-cla-nao-chegou` | O clã não chegou | Disperse um clã orc na estrada, antes de ele montar acampamento. | D | não | clã disperso (`Migration.cs`) |  |
| `ja-vi-de-tudo` | Já vi de tudo ★ | Viva os cinco eventos mundiais do começo ao fim. Vale somar mundos. | D | sim | fim do evento (novo, perfil), 0/5 |  |

### Estilos e desafios

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `mata-de-volta` | A mata de volta ★ | Cem mudas plantadas pela vila viram árvore. | M | sim | muda crescida (`Saplings.cs`, novo), 0/100 |  |
| `poucos-e-bons` | Poucos e bons ★ | Chegue a Vila sem nunca ter passado de 6 moradores. | D | sim | `TownRanks.Update` (novo) |  |
| `gente-por-toda-parte` | Gente por toda parte ★ | Tenha 3 assentamentos além da vila, cada um com 6 moradores. | D | sim | mudança de moradia, 0/3 |  |
| `tudo-num-lugar-so` | Tudo num lugar só ★ | Tenha 30 moradores na vila sem nunca ter fundado um posto. | D | sim | chegada e nascimento (novo) |  |
| `livro-em-branco` | Livro em branco ★ | Chegue a Cidade sem ninguém ter morrido. Velhice não conta. | D | não | `TownRanks.Update`, livro |  |
| `casca-grossa` | Casca grossa ★ | Chegue a Cidade no Desafiador. | D | não | `TownRanks.Update` |  |
| `maos-limpas` | Mãos limpas ★ | Chegue a Cidade, com orcs no mundo, sem a vila ter matado nenhum. | L | não | `TownRanks.Update`, `Defeated` (novo) |  |
| `terra-arrasada` | Terra arrasada ★ | No mesmo mundo, destrua 3 acampamentos orcs e arrase uma vila inimiga. | L | não | `Destroy`, `Raze` (novo) |  |
| `vida-dura` | Vida dura ★ | Chegue a três gerações com o Rigor da vida em Dura. | L | sim | `BeBorn` (`Families.cs`) | E5, E6 |

### Secretas

| Id | Nome | Como se ganha | Dif. | Pac. | De onde vem | Falta |
| --- | --- | --- | --- | --- | --- | --- |
| `atchim` | Atchim! ★ | Cinco moradores resfriados ao mesmo tempo. | F | sim | alguém pega resfriado (`VillagerSystem.cs`) |  |
| `quatro-iguais` | Quatro iguais | Compre 4 animais de uma vez e venham todos do mesmo sexo. | F | sim | sorteio da compra | E7 |
| `quem-acordou` | Quem foi que acordou? | Alguém acorda o dragão mexendo no tesouro. | M | sim | `DoSteal` |  |
| `forno-do-mundo` | O forno do mundo | Asse pão num forno aquecido pela lava. | M | sim | `FinishCraft` (forno a 2 da lava) |  |
| `puxao-de-lingua` | Puxão de língua | O mesmo morador é puxado três vezes por um sapo-boi e vive para contar. | M | sim | puxão do sapo (novo) |  |
| `que-silencio` | Que silêncio | Derrube a árvore-mãe. | M | sim | `FelledAncient` |  |
| `briga-de-vizinhos` | Briga de vizinhos | Dois dragões se enfrentam sobre o vulcão. | D | não | encontro dos dois (`WanderingDragon.cs`) |  |
| `troco` | Troco | Quem já esteve na jaula dos orcs derruba o chefe deles. | D | não | `Defeated` (marca Liberto) |  |

### Contagem

| Tema | F | M | D | L | Total |
| --- | --- | --- | --- | --- | --- |
| Começo | 4 | 1 | — | — | 5 |
| Vila e casa | 2 | 3 | — | — | 5 |
| Ofícios e peças | — | 4 | 2 | — | 6 |
| Comida e criação | 2 | 4 | — | — | 6 |
| Defesa e orcs | 1 | 3 | 2 | — | 6 |
| Postos e estradas | 1 | 3 | 1 | — | 5 |
| Cidade e governo | — | 1 | 3 | — | 4 |
| Vizinhos | — | 3 | 1 | — | 4 |
| Família e vidas | 2 | 2 | 3 | — | 7 |
| Mundo profundo | 1 | — | 3 | — | 4 |
| Montanhas | — | 2 | 1 | — | 3 |
| Pântano | — | 1 | 1 | — | 2 |
| Floresta | 1 | — | 2 | 1 | 4 |
| Vulcão e dragão | — | — | 3 | 2 | 5 |
| Eventos | — | 2 | 3 | — | 5 |
| Estilos e desafios | — | 1 | 5 | 3 | 9 |
| Secretas | 2 | 4 | 2 | — | 8 |
| **Total** | **16** | **34** | **32** | **6** | **88** |

9 esperam mecânica ainda não integrada; 26 não valem no Pacífico; 39 liberam enfeite.

### Reservadas, sem entrar na conta

Dependem de specs que ainda não existem (`CLAS-ORCS-direcao.md`): vencer cada um dos sete clãs (do perfil), derrubar um senhor da guerra, usar uma relíquia dos senhores e completar o Salão dos Sete. Quem escrever a spec dos clãs escreve também as conquistas dela.

## Os enfeites

1. **O que são**: cinco tipos, 41 ao todo. A maioria das conquistas é só registro; toda lendária dá uma peça de praça.
2. **Valem em todo mundo** depois de ganhos: no mesmo mundo na hora, nos outros desde o começo, inclusive no Pacífico e em mundo de testes. Ficam no perfil; o mundo guarda no save só o que está em uso.
3. **Nenhum dá vantagem.** A peça de praça tem o custo (150 moedas mais os materiais), a beleza e os pontos da estátua de hoje: é outra cara para a mesma peça. Cor, brasão, epíteto e moldura não têm número nenhum.
4. **Nada já aprovado fica trancado.** As três estátuas, os estandartes de tecido e o resto da arte aprovada continuam livres para todos. Só o que for feito para esta spec se ganha.
5. **Trocar o pano é físico** (pergunta 3): escolhida a cor ou o brasão, um morador livre leva 1 tecido e 1 tinta ao estandarte e troca o pano em 10 s. Com o estandarte fora do lugar, não se troca. O pano novo vale no estandarte da vila e nos estandartes de tecido colocados, e vai junto quando os orcs o levam.
6. **A peça de praça** aparece em Colocar › Praça, ao lado da estátua, e se faz e se ergue como ela.
7. **O epíteto** vem depois do nome da vila ("Vila do Rio, a Teimosa") no cabeçalho da Cidade, no cartão do mundo no menu e no registro das conquistas. Um por vez, ou nenhum. Escolhe-se onde se muda o nome.
8. **A moldura** vale nas páginas do Livro da vila. Uma por vez.

### Cores do estandarte (sem arte: troca de paleta)

A cor de hoje é a de partida.

| Cor | Conquista |
| --- | --- |
| Ocre | Canteiro de tudo (`canteiro-de-tudo`) |
| Carmesim | Cadê o chefe? (`cade-o-chefe`) |
| Turquesa | Os quatro cantos (`quatro-cantos`) |
| Azul-gelo | Lona e lenha (`lona-e-lenha`) |
| Verde-musgo | A mata de volta (`mata-de-volta`) |
| Cinza-carvão | Colheita na cinza (`colheita-na-cinza`) |
| Roxo | Prateleira de frascos (`prateleira-de-frascos`) |
| Branco | Livro em branco (`livro-em-branco`) |
| Dourado | No centro de tudo (`centro-de-tudo`) |

### Brasões do estandarte (arte a aprovar: 12 desenhos em pixel art)

O pano sem brasão é o de partida. Provisório: o ícone do tema, reduzido e em uma cor.

| Brasão | Conquista |
| --- | --- |
| Roda | Roda gasta (`roda-gasta`) |
| Duas mãos | Pode chamar (`pode-chamar`) |
| Panela | Visita educada (`visita-educada`) |
| Escudo | Nem um arranhão (`nem-um-arranhao`) |
| Grilhão aberto | Devolveu o favor (`devolveu-o-favor`) |
| Árvore de três ramos | Três gerações (`tres-geracoes`) |
| Montanha | A mesa é nossa (`a-mesa-e-nossa`) |
| Broto | A terra respira (`a-terra-respira`) |
| Galhada | Nem um galho (`nem-um-galho`) |
| Chama | Três dias no calor (`tres-dias-no-calor`) |
| Asa | E não voltou mais (`nao-voltou-mais`) |
| Estrela | A lâmina do céu (`lamina-do-ceu`) |

### Epítetos da vila (sem arte)

| Epíteto | Conquista |
| --- | --- |
| a Acolhedora | A porta está aberta (`porta-aberta`) |
| a Espirrenta | Atchim! (`atchim`) |
| dos Mestres | Mãos de mestre (`maos-de-mestre`) |
| a Boa Vizinha | Boa vizinhança (`boa-vizinhanca`) |
| a Pequenina | Poucos e bons (`poucos-e-bons`) |
| a Grande | Tudo num lugar só (`tudo-num-lugar-so`) |
| de Muitos Fogos | Gente por toda parte (`gente-por-toda-parte`) |
| a Teimosa | Casca grossa (`casca-grossa`) |
| a Mansa | Mãos limpas (`maos-limpas`) |
| a Temida | Terra arrasada (`terra-arrasada`) |

### Molduras do Livro da vila (arte a aprovar: 4)

Provisório: a moldura de hoje, com outra cor de linha.

| Moldura | Conquista |
| --- | --- |
| Flores secas | Uma vida inteira (`vida-inteira`) |
| Lacre de cera | O nome continua (`o-nome-continua`) |
| Runas | As seis tábuas (`as-seis-tabuas`) |
| Constelação | Já vi de tudo (`ja-vi-de-tudo`) |

### Peças de praça (arte a aprovar: 6 modelos em voxel)

Uma por lendária. Provisório: a estátua de hoje.

| Peça | Conquista |
| --- | --- |
| Aldeão de pedra com o pé no crânio | O crânio na praça (`cranio-na-praca`) |
| Dragão de pedra caído | Depois da fúria (`furia-vencida`) |
| Guardião de pedra | Raízes que lutam (`raizes-que-lutam`) |
| Pombal de pedra | Mãos limpas (`maos-limpas`) |
| Totem orc quebrado num pedestal | Terra arrasada (`terra-arrasada`) |
| Avô, filho e neto em pedra | Vida dura (`vida-dura`) |

## Como o jogo verifica

1. **Por aviso, nunca por varredura.** Quem faz a coisa acontecer chama `Feats.Report(em, FeatKind, quantidade, quem, dado)`, na mesma linha onde já posta no diário, soma um feito ou dá uma marca. Cada `FeatKind` aponta para as poucas conquistas que dependem dele, e só essas são olhadas.
2. **Uma vez por dia**, às 8 h, a lista curta de condições de estado (coluna "dia") faz uma passada nos moradores. É o único trabalho sem aviso.
3. Conquista já ganha **neste mundo** sai da lista: não é olhada de novo.
4. `Report` é do lado gerenciado, na linha principal, como `ColonyLog.Post`. Nada dele entra em código Burst; o que nasce em job usa a fila de eventos que aquele sistema já devolve.
5. Os contadores ficam num registro da colônia (`FeatLedger`), salvo com o mundo. Os do perfil ficam no arquivo do perfil.
6. Uma tabela única (`Achievements.All`): id, nome, condição escrita, tema, dificuldade, secreta, Pacífico, tipo, alvo, enfeite. Número nenhum solto num `if`.

### Pontos que já existem

| Aviso | Onde já acontece |
| --- | --- |
| Título da vila | `TownRanks.Update`, no degrau novo |
| Ataque vencido ou perdido | `Lives.cs` (`EndRaid`) |
| Caído, levado, morto | `Defense.cs` (`KnockDown`, `TakenToTheCamp`, `Die`) |
| Orc caído, com quem o derrubou | `Defense.cs` (`Defeated`, `StruckBy`) |
| Resgate, acampamento destruído, estandarte de volta | `CampAssaults.FreeCaptives`, `CampAssaults.Destroy`, `Banners.Raised` |
| Peça feita, bloco posto, colheita, ofício | `VillagerJobs.cs` (`FinishCraft`, `DoBuild`, `DoFarm`, `DoTakeProfession`) |
| Nascer, crescer, aprender em casa | `Families.cs` (`BeBorn`, `Day`), `Lives.OnTookTrade` |
| Expedição, posto, retomada, entrega | `Journeys.cs` (`Back`), `OutpostSystem.cs` (`Found`), `PostRaids.Retaken`, `Towns.cs` (`Delivered`) |
| Aliança, socorro, guerra | `Envoys.cs` (`Resolve`), `TownRaids.cs` (`End`), `WarBands.cs` (`Raze`) |
| Sentinela, tábua, troll, coração, ritos, dragão | os métodos das tabelas; todos já postam no diário |
| Eventos mundiais | a troca de fase do evento (`WorldEventSystem`) |

### Contadores novos

No save do mundo:

1. Blocos assentados pela vila (hoje a conta é de cada aldeão e se perde com ele).
2. Viagens de carroça que chegaram com carga (hoje só as do posto contam, para a carta).
3. Mudas plantadas pela vila que cresceram.
4. Culturas já colhidas, pratos e poções já feitos (um bit por tipo).
5. Se alguém ficou "Faminto" neste inverno; nesta seca.
6. No ataque em curso: o maior número de orcs, e se alguém caiu, foi levado ou morreu. O mesmo para a emboscada (pilhas perdidas, gente) e para a luta com o dragão (mortes).
7. Orcs mortos pela vila. `StruckBy` só marca o aldeão; máquina de cerco, lobo de guarda, Mago e guardião precisam marcar também.
8. Acampamentos destruídos, vilas arrasadas, o maior número de moradores, e se algum posto já foi fundado.
9. Se o estandarte chegou a ser fincado pelo inimigo; peças do tesouro tiradas em seguida; oferendas comidas pelo troll; se o grupo em viagem esperou nevasca na tenda; puxões de sapo por aldeão.
10. A identidade do mundo (`WorldId`) e se os contadores correm desde o primeiro dia.
11. O enfeite em uso: cor, brasão, epíteto, moldura.

No perfil: dias sob cada governo, eventos vividos.

## O que o jogador vê

### O aviso

1. Um alerta na pilha sob o relógio (`GameUI.Alertar`, chave `conquista-<id>`): o ícone e "Conquista: Devolveu o favor". Não pausa. Clicar abre a tela na conquista. Some em 2 horas de jogo (2 minutos a 1×).
2. A pilha tem 5 lugares: conquista **nunca empurra um alerta de perigo**. Várias juntas viram uma linha só: "3 conquistas".
3. **Difícil ou lendária**: também uma faixa no alto, ao centro, com ícone grande, nome, condição e o enfeite que ela libera, por 6 segundos de relógio real. Não pausa nem bloqueia o clique. Durante um ataque, espera acabar.
4. Uma linha no diário, do tipo Meta (`MessageKind.Goal`), com quem fez.

### A tela

5. **Onde abre**: aba **Conquistas** na janela do Diário, ao lado de Dias e Livro da vila; e botão **Conquistas** no menu principal, com a mesma tela fora da partida.
6. **O que mostra**: o total ("31 de 88"); a lista por tema; em cada cartão, ícone, nome, condição, dificuldade e o enfeite que ela dá, se der. Ganha: vila, dia e quem fez. Por ganhar, com contador: "37/50", do mundo aberto (fora da partida, só as do perfil têm contador). Bloqueada neste mundo: o motivo em uma ou duas palavras ("mundo de testes", "Pacífico", "posto já fundado").
7. **Filtros**: tema; Todas, Ganhas, Por ganhar; e, na partida, "Neste mundo".
8. **Secretas**: cartão "???" com o ícone do cadeado. Ganha, abre como as outras.
9. **Escolher o enfeite**: na janela da vila, onde hoje se mudam nome, estandarte e fogueira. Só os ganhos, com amostra; os que faltam se veem na tela de conquistas. Quando o pano espera material ou alguém livre, a janela diz ("falta 1 tinta").
10. **Componentes comuns** (`INTERFACE-controle.md`): `Cozy.Cabecalho`, `Cozy.Aba`, `Cozy.Seletor` para os filtros e para o enfeite, `Cozy.Cartao` para cada conquista, `Cozy.LinhaCusto` para o pano, `Cozy.Icone`, os tokens `Ganho` e `Rotulo`, e a pilha `Alertar`. Modelos do guia: `diario-livro` para a aba, `moradores-familias` para a grade, `cidade-geral` fora da partida. Família Diário (azul). Nenhum componente novo além da faixa da regra 3.

### Ícones

- Pixel art 36 × 36, no estilo dos 28 de `Resources/Sprites/icones`, desenhados a 36 ou 72.
- **Opção (a): 17 temas e 6 lendárias.** Doze temas aproveitam ícone que existe: Começo `campfire`, Vila `house`, Ofícios `hammer`, Comida `bread`, Defesa `sword`, Cidade `flag`, Vizinhos `church`, Família `heart`, Profundo `vela`, Floresta `arvore`, Desafios `award`, Secretas `cadeado`. **Novos: 5 de tema** (Postos, Montanhas, Pântano, Vulcão, Eventos) **e 6 de lendária: 11 ao todo.**
- **Provisório até você aprovar a arte**: o ícone do tema em todas; nos cinco temas sem ícone, `tower`, `stone`, `harvest`, `campfire` e `sol`.
- A dificuldade aparece pela moldura quadrada do ícone (madeira, cobre, prata, ouro), sem arte nova, e pela palavra escrita.

## Honestidade

1. **Mundo de testes não ganha conquista.** A bancada de depuração (F10, em ramo próprio) já marca o mundo (`BenchWorld`, salvo) quando um comando o muda. `Report` olha essa marca primeiro e sai. O **painel F9 não marca nada**, nem hoje nem naquele ramo: passa a chamar a mesma marca. Mundo de largura fora dos três tamanhos também não conta.
2. A marca vale dali em diante. O que o mundo já tinha dado fica; um save anterior à marca continua limpo. Mundo marcado não soma nos contadores do perfil.
3. **Pacífico**: não valem as que têm "não" na coluna. São as de combate, contra orcs ou criaturas; as que dependem de eventos que lá não acontecem (só há meteoros); "Casca grossa", que pede o Desafiador; e a "Livro em branco", porque o que ela pede é atravessar o perigo sem perder ninguém. A dificuldade já não muda depois de criar o mundo.
4. **Conquista de "nunca"**: a marca de "já fez" mora no save. Carregar um save anterior ao erro volta também a marca, e a conquista fica possível de novo: naquela história, não aconteceu. O jogo não tenta impedir quem recarrega.
5. **Mundo criado antes deste sistema**: os fatos valem dali em diante; as de "nunca" ficam bloqueadas nele, porque ninguém contou desde o primeiro dia.
6. **Conquista ganha não volta atrás**, nem o enfeite dela, mesmo que o jogador carregue um save de antes.
7. Mundo que recebeu veteranos e itens no re-embarque vale normalmente: a conquista pede que a coisa aconteça ali, não que ela exista ali.

## Plataforma

O jogo hoje é um executável sem loja, e nada aqui depende de uma. Para virar conquista do Steam depois:

- **Os ids não mudam nunca**, nem quando o nome ou o texto mudar. Id retirado não é reusado.
- Uma porta só: quando uma conquista é ganha, `Achievements` avisa quem estiver ouvindo. Hoje, só a tela; depois, também a loja. Na primeira abertura com a loja, o perfil manda o que já tinha.
- O perfil no computador continua sendo a fonte, e funciona sem internet.
- O teto de conquistas e o tamanho das imagens que a loja aceita se conferem na hora. Os ícones de 36 ampliam sem borrar.

## Bordas

- Duas ou mais no mesmo instante ("Virou cidade", "Livro em branco", "Casca grossa"): todas valem; um alerta agrupado, uma faixa por vez.
- Condição cumprida por quem morre no mesmo golpe: vale. O nome fica guardado como texto, não como referência ao aldeão.
- Fechar o jogo logo depois de ganhar, sem salvar o mundo: a conquista fica. O mundo pode voltar ao estado de antes dela.
- Arquivo do perfil estragado: abre o `.bak`; sem ele, começa vazio, e o arquivo ruim é guardado com outro nome. Nunca trava a partida.
- Sem permissão de escrita: vale na sessão, com um aviso na tela de conquistas.
- Dois jogos abertos ao mesmo tempo: ao gravar, junta com o que está no arquivo; nunca apaga uma ganha.
- Mundo com um enfeite que o perfil deste computador não tem: ele continua à vista; trocado, só volta depois de ganho.
- "Salvar como" cria uma cópia com o mesmo `WorldId`: é o mesmo mundo no registro.
- Derrota: o mundo acaba, o que ele deu fica.
- "Tudo num lugar só": posto planejado e desfeito antes de o marco subir não conta como fundado.
- "Três gerações": avós que chegaram de fora contam, desde que tenham morado na vila.
- "Boa vizinhança": vila arrasada para sempre não conta entre as do mundo. Se foi o jogador que a arrasou, a conquista fica bloqueada naquele mundo.
- "Pode chamar": aliança desfeita depois não tira a conquista.

## Aceite

1. Ganhar uma conquista grava o perfil na hora: fechar o jogo sem salvar o mundo e reabrir a mostra ganha.
2. Apagar todos os saves não muda a tela de conquistas nem os enfeites ganhos.
3. Um perfil com um id desconhecido abre sem erro e o mantém ao regravar.
4. Com o arquivo principal estragado, o `.bak` é usado.
5. Cada conquista da fatia tem um teste que provoca o aviso e a vê sair, e um que chega perto e não a vê sair.
6. Num mundo com `BenchWorld`, nenhum aviso dá conquista nem soma no perfil; o painel F9 marca o mundo.
7. No Pacífico, "Livro em branco" não sai ao chegar a Cidade, nem "Coração de pedra" ao derrubar a sentinela.
8. "Tudo num lugar só": fundar um posto bloqueia; carregar o save de antes da fundação desbloqueia.
9. Matar um orc com a balista ou com o lobo de guarda tira "Mãos limpas" daquele mundo.
10. "Devolveu o favor" não sai com um socorrista que nunca foi cativo, e sai com um que foi.
11. A mesma conquista, num segundo mundo, só escreve no diário e aparece no filtro "Neste mundo".
12. Com 5 alertas de perigo na pilha, uma conquista não tira nenhum.
13. Os contadores, o `WorldId` e o enfeite em uso voltam iguais depois de salvar e carregar.
14. Trocar a cor do estandarte gasta 1 tecido e 1 tinta, levados por alguém; sem tinta, nada muda e a janela diz o que falta.
15. A peça de praça de uma lendária custa, embeleza e pontua exatamente como a estátua; antes da conquista, não aparece em Colocar.
16. Com 100 aldeões, quadro sem aviso não faz trabalho nenhum; 1 000 avisos num quadro ficam abaixo de 0,2 ms (medido no grupo `desempenho`).
17. Nenhuma linha "Burst error" nova no log.
18. A tela cabe e se lê em 1280 × 720 e 1920 × 1080, com perfil vazio e com tudo ganho.

Roteiro manual (15 min): abrir a tela pelo menu com o perfil vazio; começar um mundo, aceitar um imigrante, ver o alerta e escolher o epíteto "a Acolhedora"; chegar a Aldeia; fechar sem salvar e conferir; criar um segundo mundo e usar o epíteto desde o começo; usar o F9 e ver "mundo de testes" na tela.

## Dependências

- **Já dá para fazer** sobre a base de hoje (H1 a H4, HUD B). Nenhuma mecânica pendente trava o sistema.
- **Esperam integração**: as 9 conquistas com a coluna "Falta" preenchida. Cada uma entra, com o aviso dela, no lote da sua mecânica ou logo depois.
- **Bancada de depuração** (ramo próprio): a regra 1 da honestidade usa a marca dela. Se as conquistas chegarem antes, criam a marca com o mesmo nome.
- **Interface**: a aba nasce no lote Diário do guia do Astra. Se ele não tiver saído, entra como aba da janela de hoje.
- **Arte a aprovar**: 12 brasões, 4 molduras, 6 peças de praça e 11 ícones, sempre com prévia antes. Até lá, os provisórios.

## Custo e primeira fatia

| Parte | Custo |
| --- | --- |
| Sistema, perfil, contadores e save | M |
| Tela, aviso e botão no menu | M |
| Enfeites sem arte: cores, epítetos, troca do pano | P |
| Avisos da primeira fatia (25) | P |
| Avisos do resto que não depende de nada (54) | M |
| Arte: brasões, molduras, peças de praça e ícones | M na opção (a) da pergunta 4; G na (b) |

**Primeira fatia**: o sistema inteiro, a tela, as cores e os epítetos, e estas 25, todas sobre o que já está no jogo:

`porta-aberta`, `todos-na-cama`, `foi-e-voltou`, `volta-do-ano`, `no-mapa`, `quarto-de-rei`, `rua-principal`, `um-de-cada`, `obra-prima`, `nasceu-no-pasto`, `canteiro-de-tudo`, `portao-fechado`, `cade-o-chefe`, `fogueira-apagada`, `segunda-fogueira`, `roda-gasta`, `virou-cidade`, `pode-chamar`, `choro-novo`, `devolveu-o-favor`, `tres-geracoes`, `fundo-do-fundo`, `a-floresta-respondeu`, `livro-em-branco`, `atchim`.

Têm de tudo: fatos, contas, coleção, uma de "nunca", duas de história e uma secreta. Os contadores novos que não dependem de mecânica pendente entram **todos** já nesta fatia, mesmo os das conquistas que vêm depois, para os mundos começados nela não ficarem bloqueados.

## Fora

Pontos e nível de jogador; qualquer recompensa com efeito na partida; conquista por aldeão (são os títulos e marcas); ranking, internet e comparação com amigos; conquistas diárias ou por tempo limitado; conquista por uso de interface, por horas jogadas ou por ver o tutorial; zerar o perfil dentro do jogo; New Game+; conquista criada pelo jogador; editor de brasão; enfeite comprado; som próprio (não há efeito livre escolhido); cor de roupa e de tecido dos móveis (ideia E37 do controle de arte, ainda sem regra).
