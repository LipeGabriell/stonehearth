# Fichas: animais

Este arquivo é gerado a partir dos desenhos das fichas. Não edite: mude o desenho e rode o teste `FichasTests`.

Uma espécie nova pede o nome no enum (`AnimalKind` na criação, `PetSpeciesId` nos mascotes), a ficha aqui e a arte. O `id` é o nome no código, e todo nome do código tem de ter a sua ficha.

Vale para toda ficha: JSON sem comentário, campo que não está aqui é erro, distâncias em blocos e tempos em segundos na tela com o jogo em 1x (a pausa e a velocidade valem sozinhas). O id não muda depois de publicado. No console da bancada (F10), `fichas conferir` mostra os erros e `fichas recarregar` põe as mudanças no jogo aberto.

## Animal de criação

Um bicho que mora num cercado, dá alguma coisa e cria.

Onde: `animais/criacao.json`. Um arquivo pode ter uma ficha ou uma lista delas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `ligada` | `true` ou `false` | `true` | Pode ter cercado e ser comprada. Desligada, espera a mecânica ou a arte. |
| `especie` | objeto | obrigatório | Como se fala da espécie toda. |
| `femea` | objeto | obrigatório | Como se fala da fêmea. |
| `macho` | objeto | obrigatório | Como se fala do macho. |
| `filhote` | objeto | obrigatório | Como se fala do filhote. |
| `titulo` | texto | obrigatório | O título no cartão da zona. |
| `grupo` | texto | obrigatório | O botão que escolhe a espécie do pasto. |
| `rende` | texto | obrigatório | O que o jogador lê que ela dá. |
| `cercado` | objeto | obrigatório | O cercado dela. |
| `cria` | objeto | obrigatório | A criação. |
| `come` | objeto | obrigatório | O que um adulto come num dia. |
| `da` | objeto |  | O que ela dá. |
| `macho_trabalha` | `true` ou `false` | `false` | O macho adulto puxa arado e carroça e revida lobo. |
| `vida` | número | `0` | A vida de quem pode ser ferido por lobo. Zero: não se conta. |
| `pelagens` | número inteiro | `0` | Quantas pelagens há para sortear e herdar. |
| `preco` | objeto | obrigatório | Em moedas. |
| `abate` | objeto | obrigatório | O que dá abatida. |
| `vendida_por` | objeto | obrigatório | Quem a vende. |
| `viaja` | objeto | obrigatório | Como vem pela estrada. |
| `arte` | objeto | obrigatório | O desenho. |

### especie

Um nome do bicho.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | Na ficha dele: "Vaca". |
| `um` | texto | obrigatório | Com o artigo, no meio de uma frase: "uma vaca". |
| `conta` | texto | obrigatório | Depois do número 1: "vaca". |
| `contas` | texto | obrigatório | Depois dos outros números: "vacas". |

### femea

Um nome do bicho.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | Na ficha dele: "Vaca". |
| `um` | texto | obrigatório | Com o artigo, no meio de uma frase: "uma vaca". |
| `conta` | texto | obrigatório | Depois do número 1: "vaca". |
| `contas` | texto | obrigatório | Depois dos outros números: "vacas". |

### macho

Um nome do bicho.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | Na ficha dele: "Vaca". |
| `um` | texto | obrigatório | Com o artigo, no meio de uma frase: "uma vaca". |
| `conta` | texto | obrigatório | Depois do número 1: "vaca". |
| `contas` | texto | obrigatório | Depois dos outros números: "vacas". |

### filhote

Um nome do bicho.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | Na ficha dele: "Vaca". |
| `um` | texto | obrigatório | Com o artigo, no meio de uma frase: "uma vaca". |
| `conta` | texto | obrigatório | Depois do número 1: "vaca". |
| `contas` | texto | obrigatório | Depois dos outros números: "vacas". |

### cercado

O cercado de uma espécie.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `zona` | `pasto`, `galinheiro` | obrigatório | De que zona ele é. |
| `nome` | texto | obrigatório | O nome do cercado pronto. |
| `escolha` | texto | obrigatório | O nome quando se decide o que fazer de uma cerca. |
| `celulas` | número inteiro | obrigatório | Células por cabeça: é o teto do cercado. |
| `lado` | número inteiro | `2` | O menor lado. |
| `cuida` | `Farmer`, `Shepherd` | obrigatório | O ofício que enche o cocho. |

### cria

De quanto em quanto tempo nasce um filhote.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `dias` | número inteiro | obrigatório | Dias alimentada entre uma cria e outra. |
| `cresce` | número inteiro | obrigatório | Dias do filhote até ser adulto. |
| `com_choco` | `true` ou `false` | `false` | Só cria com o choco ligado no cercado. |

### come

A comida de um dia.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `pasto` | número inteiro | `0` | Células de capim. Zero: só come grão. |
| `grao` | número inteiro | obrigatório | Grãos do cocho num dia sem pasto. É também a ração da estrada. |
| `capim_frio` | `true` ou `false` | `false` | Também pasta o capim do frio. |

### da

O produto e o jeito de tirar.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `jeito` | `nada`, `ovo`, `tosquia`, `ordenha` | `nada` | Põe ovo sozinha, espera a tosquia ou espera a ordenha. |
| `item` | um nome do jogo | `Meat` | O item. A cotação dele no dia vale para o preço do animal. |

### preco

Os preços de um adulto.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `compra` | número inteiro | obrigatório | O que a vila paga por um, antes da cotação. |
| `venda` | número inteiro | obrigatório | O que recebe por um excedente. |

### abate

O que um animal abatido dá.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `carne` | número inteiro | `0` | Carnes. |
| `couro` | número inteiro | `0` | Peles. |

### vendida_por

A vila que vende a espécie.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `vila` | `Miners`, `Farmers`, `Woodcutters`, `Fishers`, `Herders`, `Frost`, `Bog`, `OldWood` | obrigatório | O tipo da vila. |
| `estoque` | número inteiro | obrigatório | Quantas a vila tem à venda. |

### viaja

O animal comprado, na estrada.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `vagas` | número inteiro | `1` | Vagas que ocupa ao lado da carroça. |
| `gaiola` | número inteiro | `0` | Quantas cabem numa gaiola. Zero: anda na corda. |
| `passo` | número | `1` | O passo de quem a leva, em fração do normal. |
| `suprimento` | número | obrigatório | O que vale para os orcs que a levam. |

### arte

O modelo e os desenhos.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `modelo` | texto | obrigatório | O modelo no mundo. |
| `escala` | número | `1` | O tamanho do modelo. |
| `retrato` | texto | obrigatório | O bicho do retrato. |
| `icone` | texto | obrigatório | O ícone pequeno. |
| `desenho` | texto | obrigatório | O desenho do menu de zonas. |
| `modelo_emprestado` | `true` ou `false` | `false` | O modelo é de outro bicho: o cartão mostra o desenho. |

## Mascote

Um bicho que um aldeão adota e que anda com ele.

Onde: `animais/mascotes.json`. Um arquivo pode ter uma ficha ou uma lista delas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `ligada` | `true` ou `false` | `false` | Pode ser adotada. Desligada, espera a arte. |
| `nome` | texto | obrigatório | O nome do bicho. |
| `um` | texto | obrigatório | Com o artigo: "um coelho". |
| `vem_de` | objeto | obrigatório | O bicho selvagem que é adotado. |
| `come` | `vegetal`, `carne` | obrigatório | A comida. |
| `come_a_cada` | número inteiro | obrigatório | Dias entre uma refeição e outra. |
| `passo` | número | obrigatório | Blocos por segundo ao seguir. |
| `distancia` | número | obrigatório | A distância que guarda do dono. |
| `brincar` | número inteiro | obrigatório | Centésimos de ânimo por brincar. |
| `sono` | número | `0` | O sono a mais com ele ao lado da cama. |
| `luto` | número | `0` | Os dias a menos de luto. |
| `adocao` | objeto | obrigatório | Como se adota. |
| `foge` | `true` ou `false` | `false` | Foge de ameaça. |
| `e_presa` | `true` ou `false` | `false` | O lobo selvagem o caça. |
| `luta` | `true` ou `false` | `false` | Luta ao lado do dono. |
| `vai_a_caca` | `true` ou `false` | `false` | Vai junto à caça. |
| `come_da_presa` | `true` ou `false` | `false` | Come da presa abatida. |
| `arte` | texto | obrigatório | O retrato e o desenho. |

### vem_de

O bicho selvagem.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `bicho` | `Deer`, `Wolf`, `Bear`, `Rabbit`, `WhiteDeer`, `MossBoar` | obrigatório | O tipo. |
| `variante` | `normal`, `neve`, `gigante`, `cabra`, `qualquer`, `nenhuma` | `normal` | A variante dele. |

### adocao

As tentativas de adotar.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `segundos` | número | obrigatório | Cada tentativa. |
| `chance` | número | obrigatório | A chance de cada uma. |
| `tentativas` | número inteiro | obrigatório | Quantas antes de o bicho fugir. |
| `quem` | `qualquer-adulto`, `cacador` | `qualquer-adulto` | Quem pode. |
| `nivel` | número inteiro | `0` | O nível de ofício de quem adota. |
| `por_dono` | número inteiro | `1` | Quantos cada um pode ter. |
