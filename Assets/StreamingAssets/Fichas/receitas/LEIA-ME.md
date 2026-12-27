# Fichas: receitas

Este arquivo é gerado a partir dos desenhos das fichas. Não edite: mude o desenho e rode o teste `FichasTests`.

Uma receita nova pede só a ficha aqui (e o item que ela faz, se for novo). Um arquivo por ofício.

Vale para toda ficha: JSON sem comentário, campo que não está aqui é erro, distâncias em blocos e tempos em segundos na tela com o jogo em 1x (a pausa e a velocidade valem sozinhas). O id não muda depois de publicado. No console da bancada (F10), `fichas conferir` mostra os erros e `fichas recarregar` põe as mudanças no jogo aberto.

## Receita

Quem faz, onde, com o quê e em quanto tempo.

Onde: `receitas/`. Um arquivo pode ter uma ficha ou uma lista delas.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê. |
| `ordem` | número inteiro | `100000` | O lugar nas listas; a primeira que faz um item é a dos pedidos automáticos. Sem ela, vai para o fim. |
| `oficio` | um nome do jogo | obrigatório | O nome do ofício no código. |
| `oficina` | um nome do jogo | obrigatório | O nome da peça onde se faz, no código. |
| `usa` | um nome do jogo, cada um com um número | obrigatório | Um ou dois materiais, e quantos de cada. |
| `faz` | um nome do jogo, cada um com um número | obrigatório | O que sai, e quantos por lote. |
| `segundos` | número | obrigatório | Quanto demora à mão. A máquina com força é mais rápida. |
| `nivel` | número inteiro | `0` | O nível do ofício que ela pede: 0 qualquer, 1 Praticante, 2 Experiente, 3 e 4 os seguintes. |
| `forjada` | `true` ou `false` | `false` | Na bigorna, com uma forja perto. |
| `frasco` | `true` ou `false` | `false` | Uma poção: gasta um frasco por dose, e do Experiente em diante sai uma dose a mais. |
| `liberada_por` | lista de texto |  | Só aparece quando tudo isto valer: tabua:Alembic (a tábua de uma ruína), espirito:MoonTea, bruxa:Antidote, meteoros, origem:Valley. |
