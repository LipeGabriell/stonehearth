# Fichas: pensamentos

Este arquivo é gerado a partir dos desenhos das fichas. Não edite: mude o desenho e rode o teste `FichasTests`.

Um pensamento novo pede o nome no enum `ThoughtKind`, a ficha aqui e a linha de código que o faz aparecer.

Vale para toda ficha: JSON sem comentário, campo que não está aqui é erro, distâncias em blocos e tempos em segundos na tela com o jogo em 1x (a pausa e a velocidade valem sozinhas). O id não muda depois de publicado. No console da bancada (F10), `fichas conferir` mostra os erros e `fichas recarregar` põe as mudanças no jogo aberto.

## Pensamento

O que um aldeão tem na cabeça, e quanto isso pesa no ânimo dele. Quando ele aparece é regra em código.

Onde: `pensamentos/`. Um arquivo pode ter uma ficha ou uma lista delas.

O `id` é o nome no código, e todo nome do código tem de ter a sua ficha.

| Campo | Valor | Padrão | O que faz |
| --- | --- | --- | --- |
| `nome` | texto | obrigatório | O que o jogador lê na ficha do aldeão. |
| `humor` | número inteiro | obrigatório | Centésimos de ânimo: 10 soma 0,10. |
| `dias` | número | `0` | Quanto dura a lembrança. Zero: dura enquanto a causa durar. |
| `fala` | texto |  | O que ele pode dizer dela no diário. |
| `icone` | texto | `pixel/heart` | O desenho do balão: um item pelo nome do código (Stew), um desenho (icons/people, uiicons/fever) ou um glifo (pixel/heart, pixel/sleep, pixel/snow). |
| `cor` | `framboesa`, `tinta`, `tinta-suave`, `mel`, `terracota`, `azul-frio`, `original` | `framboesa` | A cor do desenho ou do glifo ("original" deixa o desenho com as dele). O item já tem a dele. |
| `medo` | `true` ou `false` | `false` | Conta como medo ou luto quando a assembleia pesa a promessa de segurança. |
