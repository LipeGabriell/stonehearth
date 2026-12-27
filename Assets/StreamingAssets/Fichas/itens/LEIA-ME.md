# Fichas: itens

Este arquivo é gerado a partir dos desenhos das fichas. Não edite: mude o desenho e rode o teste `FichasTests`.

Um item novo pede o nome no fim do enum `Item` (e em `ItemCatalog.Last`), a ficha aqui e o modelo `items/nome`. O arquivo é só arrumação: vale o que está na ficha.

Vale para toda ficha: JSON sem comentário, campo que não está aqui é erro, distâncias em blocos e tempos em segundos na tela com o jogo em 1x (a pausa e a velocidade valem sozinhas). O id não muda depois de publicado. No console da bancada (F10), `fichas conferir` mostra os erros e `fichas recarregar` põe as mudanças no jogo aberto.

## Item

O que se carrega, guarda, fabrica ou vende. O que ele faz é código.

Onde: `itens/`. Um arquivo pode ter uma ficha ou uma lista delas.

O `id` é o nome no código, e todo nome do código tem de ter a sua ficha.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `um` | texto |  | Como se conta um: "1 pote de mel". Sem ele, o nome em minúsculas. |
| `plural` | texto | obrigatório | Como se contam dois ou mais: "2 potes de mel". |
| `tipo` | `comida`, `madeira`, `pedra`, `tecido`, `ferramenta`, `roupa`, `pocao`, `movel`, `outro` | obrigatório | O grupo dele no estoque da Cidade, no armazém e nas receitas. |
| `valor` | número inteiro | obrigatório | Quanto vale, em moedas. |
| `carga` | número inteiro | obrigatório | Quantos uma pessoa leva por viagem. |
| `cor` | texto | obrigatório | A cor do volume dele no mundo e nas telas, em seis dígitos: RRGGBB. |
| `comida` | objeto |  | Só no que se come. |
| `estraga` | número | `0` | Parte do frescor que se perde por dia numa pilha aberta. Em 1, some num dia. |
| `so_no_frio` | `true` ou `false` | `false` | Baú e pote não ajudam a conservar: só a caixa de gelo e a câmara fria. |
| `pilha` | `lado-a-lado`, `toras`, `sacos` | `lado-a-lado` | Como se empilha no estoque. |
| `resiste_a_lava` | `true` ou `false` | `false` | Não queima no chão tomado pela lava. |
| `minerio` | `true` ou `false` | `false` | Sai de um veio da rocha comum. |
| `combustivel` | `true` ou `false` | `false` | Numa receita da fornalha, da forja ou do forno, a lava por perto o dispensa. |
| `movel` | `true` ou `false` | `false` | Um móvel inteiro: tem qualidade, cabem dois num carrinho e volta ao estoque. |
| `volta_ao_estoque` | `true` ou `false` | `false` | A peça posta com ele o devolve ao ser desmontada. Todo móvel já volta. |
| `equipamento` | `arma`, `roupa`, `ferramenta`, `municao` |  | Arma, roupa e ferramenta duram e guardam autor e qualidade; munição se gasta. |
| `acelera` | número | `1` | Multiplica a velocidade de minerar (picareta) ou de cortar (machado). |
| `vem_de` | texto |  | De onde vem o que nenhuma receita faz (a aba Como fazer). {rocha} e {fragmentos}: quantos dão uma pedra. |
| `icone_provisorio` | texto |  | O desenho emprestado de um item que ainda não tem o seu. |
| `cor_provisoria` | texto |  | A cor desse desenho, se não for a do item. |

### comida

Só no que se come.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `mata_fome` | número | obrigatório | A parte da fome que uma porção mata. |
| `ordem` | número inteiro | obrigatório | O lugar na ordem de escolher o que comer: o menor vem antes. Os crus ficam no fim. |
| `cru` | `true` ou `false` | `false` | Só se come quando não há outra comida. |
| `prato` | `trabalho`, `passo` |  | O que um prato quente melhora até a pessoa dormir. |
| `fruta` | `true` ou `false` | `false` | Dá-se de presente a um amigo. |
