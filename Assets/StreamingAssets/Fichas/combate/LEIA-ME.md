# Fichas: combate

Este arquivo é gerado a partir dos desenhos das fichas. Não edite: mude o desenho e rode o teste `FichasTests`.

Um lutador junta golpes; um golpe junta uma forma, efeitos e regras de uso. A especificação é specs/BASE-5-combate-por-fichas.md. O que está em `combate/bancada/` só existe para a bancada de depuração.

Vale para toda ficha: JSON sem comentário, campo que não está aqui é erro, distâncias em blocos e tempos em segundos na tela com o jogo em 1x (a pausa e a velocidade valem sozinhas). O id não muda depois de publicado. No console da bancada (F10), `fichas conferir` mostra os erros e `fichas recarregar` põe as mudanças no jogo aberto.

## Lutador

Um monstro, orc, bicho ou classe: vida, ataque, defesa, golpes, fases e o que deixa ao morrer.

Onde: `combate/lutadores/`, `combate/bancada/`. Um arquivo pode ter uma ficha ou uma lista delas.

Aceita `"base": "outra-ficha"`: copia tudo dela (menos definicoes, herdado) e troca só o que estiver escrito, em até 2 níveis.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `lado` | id de lado | obrigatório | De que lado está. |
| `natureza` | `vivo`, `pedra`, `gelo`, `morto` | `vivo` | De que é feito. O óleo só vale em quem é vivo. |
| `cerebro` | `parado`, `territorio` | `parado` | O código que decide para onde ir e quem atacar. |
| `vida` | número | obrigatório | Pontos. |
| `ataque` | número | `0` | Entra na conta: ataque × 2 ÷ (1 + defesa), por segundo. |
| `defesa` | número | obrigatório | Idem. |
| `corpo` | objeto |  | O tamanho e o passo. |
| `territorio` | objeto |  | Para o cérebro de território. |
| `presa` | objeto |  | Só em bicho que é caçado. |
| `caca` | objeto |  | Só em bicho que caça. |
| `resistencias` | `fisico`, `fogo`, `gelo`, `veneno`, cada um com um número |  | Multiplica o dano de cada elemento (0.5: metade). |
| `golpes` | lista de id de golpe | obrigatório | Os golpes que tem. A lista pode ser vazia. |
| `fases` | lista de objeto |  | Mudanças no meio da luta (até 8). |
| `ao_morrer` | objeto |  | O que fica. |
| `modelo` | texto |  | O nome do modelo. |
| `porte` | número | `1` | O tamanho do desenho (1: o do modelo). |
| `definicoes` | fichas de golpe |  | Os golpes escritos junto com ele. |
| `herdado` | objeto |  | Só em ficha que veio de antes. |

### corpo

O tamanho e o passo.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `raio` | número | `0.4` | Quem bate nele alcança tanto a mais. |
| `frente` | número | `0.4` | Do meio do corpo ao focinho, em blocos: ninguém chega mais perto que isso (bichos). |
| `lado` | número | `0` | Do meio do corpo ao ombro, em quem anda em pé e é mais largo que fundo. Zero: o raio. |
| `passo` | número | `2.4` | Blocos por segundo, atrás de alguém. |
| `calmo` | número | `1.6` | Blocos por segundo, só passeando (bichos). |
| `correr` | número | `0` | Blocos por segundo na arrancada, caçando ou fugindo (bichos). Zero: não arranca. |
| `folego` | número | `6` | Quantos segundos de arrancada aguenta. Descansa quatro vezes mais devagar. |

### territorio

Para o cérebro de território.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `raio` | número | `12` | Ataca quem chega a tanto do lugar dele. |
| `persegue_ate` | número | `24` | Larga o alvo a tanto do lugar dele. |
| `feras` | número | `0` | Ataca o orc ou a fera inimiga que chega a tanto dele (bichos). Zero: não liga. |

### presa

Para o bicho que é caçado.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `percebe` | número | `8` | Vê a fera que corre a até tantos blocos. |
| `percebe_espreita` | número | `4` | Vê a que se aproxima devagar a até tantos, em média (umas são mais atentas que outras). |
| `bando` | número | `6` | Foge junto quando outro foge a até tantos. |
| `ferida_x` | número | `0.75` | Multiplica o passo dela com metade da vida ou menos. |

### caca

Para o bicho que caça para comer: só o que a tabela de lados diz ("caca"), uma refeição por dia.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `alcance` | número | `90` | Procura presa a até tanto da toca. |
| `espreita` | número | `1.9` | Blocos por segundo, chegando devagar. |
| `bote` | número | `7` | Dispara quando chega a tanto dela. |
| `desiste_em` | número | `18` | Segundos de perseguição. |
| `descanso` | número | `45` | Segundos até tentar de novo. |
| `tentativas` | número inteiro | `3` | Quantas perseguições por dia. |
| `longe_de_gente` | número | `12` | Só escolhe presa a mais que tanto de qualquer pessoa. |
| `come_em` | número | `12` | Segundos comendo. |

### fases

Muda o lutador no meio da luta. Não volta atrás.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `id` | texto | obrigatório | O nome da fase, para o save e o comando. |
| `gatilho` | objeto | obrigatório | Quando começa. |
| `uma_vez` | `true` ou `false` | `true` | Falso: curado acima do gatilho e ferido de novo, ela acontece outra vez. |
| `aviso` | texto |  | A frase que o jogador lê. {nome} vira o nome do lutador. |
| `usa` | id de golpe |  | Um golpe usado na hora. |
| `recarga_x` | número | `1` | Multiplica as recargas dali em diante. |

### gatilho

O que liga a fase.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `vida_ate` | número | obrigatório | A vida (de 0 a 1) em que começa. |

### ao_morrer

Quando a vida acaba.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `queda` | lista de objeto |  | O que fica no chão. |

### queda

O que fica no chão.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `item` | um nome do jogo | obrigatório | O nome do item no código. |
| `n` | número inteiro | `1` | Quantos. |

### herdado

Só nas fichas que vieram de antes: repete uma diferença da conta antiga, para a luta não mudar na migração. A fase 7 da BASE-5 apaga estes campos.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `defesa_do_alvo` | número | `-1` | Bate em gente como se todos tivessem esta defesa (D1). |
| `defesa_do_civil` | número | `-1` | O mesmo, só contra quem não luta (D1). |
| `ataque_contra_civil` | número | `-1` | O ataque dele em quem não luta (D12). |
| `ignora_defender_se` | `true` ou `false` | `false` | O botão "Defender-se" não ajuda contra ele (D9). |
| `sem_cicatriz` | `true` ou `false` | `false` | A defesa da cicatriz não conta contra ele (D10). |
| `sem_pele_de_pedra` | `true` ou `false` | `false` | A poção de pele de pedra não conta contra ele (D15). |
| `sem_forma` | `true` ou `false` | `false` | A forma do Druida não conta na defesa nem na vida (D5). |
| `milicia` | `conta`, `bate-zero`, `de-fora` | `conta` | Como o miliciano entra na conta contra ele (D3). |
| `druida` | `conta`, `bate-zero`, `de-fora` | `conta` | Como o Druida em forma de luta entra na conta contra ele (D5). |
| `sem_aposentado` | `true` ou `false` | `false` | Lutador aposentado não bate nele (D23). |
| `cacador_sem_oleo` | `true` ou `false` | `false` | O óleo do caçador não vale contra ele. |
| `conta_como_orc` | `true` ou `false` | `false` | O título e a marca contra orcs valem contra ele (D11). |
| `defesa_usada` | número | `-1` | A defesa que a conta antiga usava no lugar da escrita (D14). |
| `ataque_contra_animais` | número | `-1` | O ataque dele em lobo de guarda, boi e mascote (D12, D14). |
| `defesa_contra_animais` | número | `-1` | A defesa dele quando esses batem (D12). |

## Golpe

Uma forma, os efeitos dela e as regras de uso. Um golpe pode ser citado por qualquer lutador ou camada.

Escrito dentro de outra ficha.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `quando` | objeto |  | Quando pode ser escolhido. |
| `aviso` | objeto |  | Sem ele, acerta na hora. |
| `recarga` | número | `0` | Segundos até poder de novo, contados do acerto. |
| `recuo` | número | `0` | Segundos que o bicho recua depois de acertar. |
| `prioridade` | número inteiro | `0` | Entre os prontos, o maior vai primeiro; empate é sorteado. |
| `continuo` | `true` ou `false` | `false` | Fere pelo tempo enquanto o alvo está ao alcance, sem marcar cada acerto. |
| `forma` | objeto com `tipo` | obrigatório | Onde pega. |
| `acerta` | objeto |  | Quem é ferido. |
| `movimento` | objeto com `tipo` |  | Se quem golpeia sai do lugar. |
| `efeitos` | lista de objeto com `tipo` | obrigatório | O que acontece, na ordem. |
| `desenho` | objeto |  | Como se vê e se ouve. |

### quando

Quando o golpe pode ser escolhido.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `alvo_de` | número | `0` | Só com o alvo a pelo menos tantos blocos. |
| `alvo_ate` | número | `0` | Só com o alvo a até tantos blocos, mais o raio do corpo dele. Zero: o alcance da forma. |

### aviso

O tempo entre marcar e acertar. O alvo e a área ficam fixos no começo dele.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `segundos` | número | obrigatório | Quanto dura. |

### forma: `eu`

Só quem golpeia.

### forma: `corpo-a-corpo`

Um alvo só, de perto.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `alcance` | número | `1.7` | Blocos, mais o raio do corpo do alvo. |

### forma: `projetil`

Vai de quem golpeia até onde o alvo estava.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `velocidade` | número | `20` | Blocos por segundo. Zero: chega na hora. |
| `raio` | número | `1.2` | Fere quem estiver a tanto de onde cai. |
| `altura` | número | `3` | Diferença de altura que ainda conta. |
| `por_cima` | `true` ou `false` | `false` | Faz um arco e passa por cima do que há no meio. |

### forma: `cone`

À frente de quem golpeia.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `comprimento` | número | obrigatório | Blocos. |
| `abertura` | número | `90` | Graus, de uma borda à outra. |
| `altura` | número | `3` | Diferença de altura que ainda conta. |

### forma: `circulo`

Uma ou várias áreas redondas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `centro` | `eu`, `alvo`, `alvos` | `eu` | Onde fica: em quem golpeia, no alvo, ou uma em cada um dos alvos mais perto. |
| `raio` | número | obrigatório | Blocos. |
| `altura` | número | `3` | Diferença de altura que ainda conta. |
| `quantos` | número inteiro | `1` | Quantas áreas. |
| `espalhar` | número | `0` | As áreas que sobram caem a até tanto do alvo. |

### forma: `linha`

Uma faixa.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `centro` | `eu`, `alvo` | `eu` | Começa em quem golpeia e vai na direção do alvo, ou passa pelo alvo. |
| `comprimento` | número | obrigatório | Blocos. |
| `largura` | número | obrigatório | Blocos. |
| `altura` | número | `3` | Diferença de altura que ainda conta. |
| `folga` | número | `0.5` | Blocos a mais em cada borda. |

### acerta

Quem é ferido por estar na forma.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `quem` | `hostis`, `todos` | `hostis` | Os inimigos, ou todos (também o próprio lado). |
| `parede_protege` | `true` ou `false` | `true` | Quem está atrás de parede não é ferido. |
| `abrigo_protege` | `true` ou `false` | `false` | Quem está debaixo de teto não é ferido. |

### movimento: `avanca-na-forma`

Depois do aviso, quem golpeia percorre a faixa, pelas regras de andar do jogo, e fere quem alcança.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `passo` | número | obrigatório | Blocos por segundo. |
| `ao_bater` | objeto |  | Se um bloco o parar. |

### ao_bater

O que acontece se um bloco o parar no meio.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `estado` | id de estado | obrigatório | O estado que ele ganha. |
| `segundos` | número | `0` | Por quanto tempo. Zero: o tempo da ficha do estado. |

### efeitos: `dano`

Tira vida.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `peso` | número | `1` | Quantos segundos de golpe o acerto vale (ataque × 2 ÷ (1 + defesa), por segundo). |
| `fracao` | número | `0` | Em vez do peso: esta parte da vida máxima, sem olhar a defesa. |
| `elemento` | `fisico`, `fogo`, `gelo`, `veneno` | `fisico` | Para as resistências. |
| `ignora_defesa` | `true` ou `false` | `false` | A defesa do alvo não conta. |
| `cai_em` | número | `0.1` | A vida (de 0 a 1) em que o aldeão cai. O golpe por peso para ali; o por fração pode ir a zero. |

### efeitos: `estado`

Põe um estado em quem foi atingido.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `estado` | id de estado | obrigatório | Qual. |
| `segundos` | número | `0` | Por quanto tempo. Zero: o tempo da ficha do estado. |

### efeitos: `empurrar`

Anda passo a passo para longe, pelas regras do jogo: para em parede e não sobe.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `blocos` | número | obrigatório | Até quantos. |

### efeitos: `invocar`

Cria outros lutadores em volta.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `ficha` | id de lutador | obrigatório | Qual. |
| `n` | número inteiro | `1` | Quantos. |
| `raio` | número | `4` | A até tantos blocos. |
| `teto` | número inteiro | obrigatório | No máximo tantos vivos de uma vez, deste dono. |

### efeitos: `area`

Deixa uma área no chão, por onde a forma passou.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `area` | id de area | obrigatório | Qual. |
| `segundos` | número | obrigatório | Quanto dura. |
| `largura` | número | `1` | Blocos (só na linha). |
| `teto_de_celulas` | número inteiro | `64` | No máximo tantas células. |

### desenho

Como se vê e se ouve.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `animacao` | texto | `golpe` | O nome da animação no modelo. |
| `particula` | `fogo`, `fumaca`, `fagulhas`, `pedra`, `veneno`, `aura` |  | Cubinhos na hora do acerto. |
| `som` | texto |  | Na hora do acerto: um nome da pasta de sons, sem o número do fim (mine toca mine_0, mine_1 ou mine_2). |

## Camada

Um pedaço que se soma a um lutador na hora de criar: patente, clã, elmo.

Onde: `combate/camadas/`, `combate/bancada/camadas.json`. Um arquivo pode ter uma ficha ou uma lista delas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `vida_x` | número | `1` | Multiplica a vida. |
| `ataque_x` | número | `1` | Multiplica o ataque. |
| `defesa` | número | `0` | Soma à defesa. |
| `porte` | número | `1` | Multiplica o tamanho do desenho. |
| `golpes` | lista de id de golpe |  | Golpes a mais. |

## Estado

Algo que dura em alguém: veneno, fogo, atordoado.

Onde: `combate/estados.json`. Um arquivo pode ter uma ficha ou uma lista delas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `segundos` | número | obrigatório | Quanto dura, se o golpe não disser outra coisa. |
| `soma` | `renova` | `renova` | Posto de novo em quem já o tem. renova: fica o prazo mais distante. |
| `fracao_por_segundo` | número | `0` | Tira esta parte da vida máxima por segundo. |
| `para_em` | número | `0.05` | Não tira abaixo desta vida (de 0 a 1), e não derruba. |
| `elemento` | `fisico`, `fogo`, `gelo`, `veneno` | `fisico` | Para as resistências. |
| `parado` | `true` ou `false` | `false` | Não anda nem bate. |

## Area

Uma área que fica no chão e põe um estado em quem pisa.

Onde: `combate/areas.json`. Um arquivo pode ter uma ficha ou uma lista delas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `estado` | id de estado | obrigatório | O que pega em quem pisa. |
| `segundos_do_estado` | número | `0` | Por quanto tempo depois de sair. Zero: o tempo da ficha do estado. |
| `particula` | `fogo`, `fumaca`, `fagulhas`, `pedra`, `veneno`, `aura` |  | Cubinhos que sobem dela. |

## Lado

Um lado da luta e o que ele faz com os outros.

Onde: `combate/lados.json`. Um arquivo pode ter uma ficha ou uma lista delas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `padrao` | `ignora`, `revida`, `ataca`, `caca` | `ignora` | O que faz com quem não está em trata. |
| `trata` | id de lado, cada um com `ignora`, `revida`, `ataca`, `caca` |  | O que faz com cada lado. caca: persegue para comer, só com fome. |

## Tamanho

O espaço que ocupa quem ainda não tem ficha de lutador (o aldeão, o orc): ninguém fica dentro de ninguém.

Onde: `combate/tamanhos.json`. Um arquivo pode ter uma ficha ou uma lista delas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `raio` | número | obrigatório | Do meio do corpo ao peito, em blocos. |
| `lado` | número | `0` | Do meio do corpo à ponta da mão, em quem anda em pé. Zero: o raio. |
| `frente` | número | `0` | Do meio do corpo ao focinho, em quem anda em quatro patas. Zero: o raio. |
