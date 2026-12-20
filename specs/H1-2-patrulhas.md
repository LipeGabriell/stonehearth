# H1-2 · Patrulhas com propósito

Depende de H1-1 (Guerreiros, Suprimento, Alerta, estruturas).

## Decisão

Deixar a patrulha passar, evitá-la ou emboscá-la. Matar patrulha passa a enfraquecer o acampamento, e deixá-la ver a vila passa a custar.

## Laço

A patrulha anda pelo território e deixa rastros → vê morador, obra ou caça → leva isso de volta ao acampamento (Alerta ou Suprimento) → o jogador que a mata antes corta esse ganho, ao preço de alertar pelo corpo.

## Estado hoje

Dois orcs (`OrcPatrol`, `Defense.cs:48`) andam em círculo a 8 blocos do acampamento (`PatrolWalk`, `Defense.cs:1481`), perseguem morador a até 14 blocos e antecipam o ataque. São repostos no mesmo instante em que morrem (`MaintainCampAndPatrols`).

## Regras (`CampRules`)

### Composição

Uma patrulha de 2 orcs, tirados dos Guerreiros (contam no número). Só existe com Guerreiros ≥ 4. Mortos não são repostos: uma nova patrulha se forma 1 dia depois, se ainda houver 4 guerreiros.

### Rota

- Território: 40 blocos em volta do acampamento.
- A cada saída, sorteia 4 a 6 pontos alcançáveis no território, com metade deles no lado da vila, e os percorre em ordem, parando 20 s em cada um.
- Sai ao amanhecer e ao meio do dia. À noite todos ficam na fogueira: o acampamento está cheio à noite e mais vazio de dia.

### O que a patrulha faz ao ver algo

Visão: 14 blocos, com linha de visão (`Combat.Sees`).

| Vê | Faz | Efeito |
| --- | --- | --- |
| Morador sozinho que não luta | Persegue até 30 blocos da rota, bate; depois volta à rota | Alerta +5, no máximo uma vez por saída |
| Lutadores em número igual ou maior | Recua para o acampamento, andando | Alerta +5 ao chegar; se morrerem antes, não soma |
| Obra, estrada ou posto no território | Vai até lá e fica 15 s olhando | Alerta +10 ao voltar ao acampamento, uma vez por obra |
| Pilha de estoque sem guarda a 10 blocos da obra investigada | Um deles pega 1 pilha e leva ao acampamento | Suprimento +10 ao chegar |
| Cervo ou coelho no território (1 vez por dia) | Abate e carrega ao acampamento | Tira 1 da contagem da região (`Fauna.Take`); Suprimento +6 ao chegar |

Tudo que soma só soma quando o orc chega ao acampamento. Matar a patrulha no caminho impede o ganho; cada orc morto dá Alerta +8 (H1-1).

### Batedor

Com Alerta entre 25 e 74, uma vez por dia, um orc sozinho sai do acampamento, vai até 20 blocos do estandarte, fica 30 s parado olhando e volta. Se chega de volta: Alerta +15. Foge de qualquer lutador que se aproxime a menos de 10 blocos.

### Sinais de presença

| Sinal | Regra |
| --- | --- |
| Fumaça | Coluna de cubos sobre a fogueira do acampamento, visível de qualquer distância carregada, sem depender de visão de aldeão. Mais alta com Suprimento farto. |
| Rastros | A patrulha, o batedor e o bando deixam uma marca no chão a cada 6 blocos. Dura 1 dia. Só aparece onde um aldeão tem visão (`Sight`). |
| Relato | O primeiro aldeão que vê um rastro no dia posta uma linha no log, com a direção ("rastros de orc a leste"), e clicar leva a câmera. Uma por dia. |
| Tambores | Som enquanto um bando se reúne (H1-1), se houver som livre no pacote do projeto; senão fica só o aviso. |

## Perto e longe

O território da patrulha (40 blocos) é maior que a âncora do acampamento (raio 2, 32 a 48 blocos do centro), então parte da rota fica fora da área viva. A patrulha carrega a própria âncora de raio 1 enquanto está fora do acampamento (BASE-1, tipo Encontro, dona a patrulha). O batedor vai e volta da vila como grupo em viagem (BASE-2).

## Save

Membros, rota sorteada e índice do ponto atual, estado (andando, parado, perseguindo, investigando, carregando, recuando), o que carrega, hora da próxima saída, obras já investigadas. Rastros não são salvos.

## Tela

Sem tela nova. Patrulha e batedor seguem a regra de visão já existente (só aparecem à vista de aldeão). A ficha do acampamento (H1-1) mostra "patrulha fora" ou "todos no acampamento".

## Bordas

- Morador perseguido entra em casa e fecha a porta: a patrulha não arromba (só bando arromba); desiste após 20 s.
- Patrulha encontra animal de rebanho fora de cercado: trata como caça.
- Obra investigada é cancelada antes de a patrulha voltar: o Alerta soma do mesmo jeito.
- Acampamento destruído com patrulha fora: os dois fogem para a borda do mapa.
- Um dos dois morre: o outro termina a saída sozinho.

## Arte

Marca de rastro (dois ou três cubos escuros rasos), orc carregando caça. Provisório: cubos do `Cubes.Draw` e o orc de hoje com o item sobre a cabeça.

## Aceite

1. Patrulha morta não reaparece antes de 1 dia, e Guerreiros cai 2.
2. Patrulha que vê obra no território soma Alerta 10 só ao chegar; morta no caminho, não soma.
3. Com lutadores em número maior à vista, a patrulha recua em vez de atacar.
4. Caça abatida reduz a contagem da região e soma Suprimento ao chegar.
5. Batedor que volta soma 15; morto, não.
6. À noite não há patrulha fora.
7. Ida e volta no save em cada estado.

Roteiro manual: achar rastros de manhã, segui-los até a patrulha, emboscar com 3 guardas, conferir na ficha do acampamento que os guerreiros caíram e que nenhuma patrulha sai no dia seguinte.

## Fora

Mais de uma patrulha, rotas entre bases, mensageiros, orcs procurando recursos minerais.
