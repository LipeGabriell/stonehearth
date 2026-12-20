# H2-3 · Emboscada como combate de verdade

Depende de BASE-2 (encontros), H1-1 (acampamento), H1-2 (patrulhas) e H2-2 (carroça com condutor).

## Decisão

Mandar a carroça sozinha ou com escolta, e por qual caminho. Escolta tira lutadores da defesa da vila; carroça sozinha pode perder a carga e o condutor.

## Laço

Uma patrulha orc vê a carroça passar → o acampamento manda um bando esperar naquele caminho → o jogador vê rastros perto da estrada → põe escolta, muda a rota, ou arrisca → se o bando pega a carroça, há luta de verdade ali; o que os orcs levam vai para o depósito deles, de onde pode ser recuperado (H1-3).

## Estado hoje

`RoadFight` (`Outposts.cs:13–137`): quando uma carroça com carga passa a 12 blocos do acampamento, começa um relógio de 1 hora de jogo e uma reserva de 10 de vida (`Combat.AmbushHealth`). Lutadores ao alcance da carroça tiram dessa reserva; um orc é desenhado, mas não existe. Se o relógio acaba, metade da carga some. O lutador alvo nunca cai abaixo de 20% de vida. Escolta só existe para a carroça do posto. A caravana vizinha tem "guarda = 1", um número.

Tudo isso sai: `RoadFight`, `AmbushHealth`, `AmbushUntil`, `PassedPatrol`, `LostCargo`, `Repelled`, e o orc desenhado em `OutpostRenderSystem`.

## Regras (`CampRules`, `CartRules`)

### Quando os orcs emboscam

1. **Precisam ter visto.** Uma patrulha ou batedor (H1-2) que vê uma carroça em viagem marca aquele trecho da rota como conhecido e soma Alerta +3. Aviso no log: "Uma patrulha orc viu nossa carroça". Sem isso, não há emboscada naquele caminho.
2. **Com Alerta entre 50 e 74**, Guerreiros ≥ 4 e um trecho conhecido a até 80 blocos do acampamento, o acampamento manda um **bando de estrada**: 2 ou 3 guerreiros (3 com Guerreiros ≥ 6). No máximo um bando de estrada por vez, e um a cada 2 dias.
3. O bando viaja até o trecho (BASE-2) e fica parado ali, de tocaia, por até 1 dia. Deixa rastros (H1-2) nos últimos 20 blocos antes do ponto.
4. Sem carroça em 1 dia, volta ao acampamento e o trecho deixa de ser conhecido.
5. Na dificuldade Pacífica não há emboscada.

### O encontro

Quando um grupo de carroça chega a 10 blocos do bando de tocaia, vale o encontro de BASE-2: âncora de carga no ponto, todos viram entidades normais, e a luta segue as regras de combate da vila (alvo, linha de visão, altura). Aviso com pausa: "Emboscada na estrada", com botão para levar a câmera.

O que cada um faz:

| Quem | Comportamento |
| --- | --- |
| Orcs | Metade (arredondando para cima) luta; os outros vão à carroça e cada um pega 1 pilha (5 s) e parte para o acampamento. Quem luta, ao ficar sem inimigo de pé, também pega 1 pilha e parte. Um orc de mãos livres ao sair leva um caído como cativo, se houver. |
| Escolta | Luta. Protege a carroça: prioriza o orc que está pegando carga. |
| Condutor que luta (ofício de combate ou Coragem ≥ 50) | Luta ao lado da carroça. |
| Condutor que não luta | Sem escolta de pé, foge para o assentamento mais perto, em viagem. Com escolta, fica atrás da carroça. |

Não há relógio: o encontro acaba quando um lado não tem ninguém de pé a 20 blocos, ou quando os orcs foram embora com o que pegaram.

### Depois

- O que os orcs carregam vira Suprimento e saque no depósito ao chegarem ao acampamento (H1-1). Orc morto no caminho deixa a pilha no chão.
- A carroça segue viagem com o que sobrou, se tiver condutor de pé. A entrega é paga pelo que chegar (regra de hoje, proporcional).
- Sem condutor: a carroça fica ali, com a carga (H2-2).
- Caído que ninguém levou e ninguém socorre: vale a regra normal de ferido.

### Escolta

Na ficha de qualquer carroça (do posto ou de comércio): **Escolta**, de 0 a 3 moradores que lutam. Viajam com ela e voltam com ela. Enquanto estão fora, não contam na defesa da vila.

Sai a escolta só do posto (`Outpost.Escort`).

### Mandar ajuda

Durante um encontro, o aviso e a ficha da carroça têm **Mandar ajuda**: o jogador escolhe lutadores de um assentamento; eles viajam até o ponto (BASE-2) e entram na luta ao chegar. Chegam quando chegarem; a luta não espera.

Substitui `RescueCart`/`SendHelp`.

### Caravana vizinha

O grupo da caravana passa a ser: a carroça, o mercador e de 1 a 3 guardas (1, mais 1 a cada 40 de população da vila de origem, até 3), todos personagens da facção Vizinho, que lutam contra orcs.

- Emboscada a uma caravana vizinha acontece pela mesma regra, se ela passa por trecho conhecido.
- Se o encontro é a até 100 blocos de um assentamento do jogador, o jogador é avisado e pode mandar ajuda.
- Caravana que chega: a visita acontece como hoje.
- Caravana que perde a luta: a visita é cancelada e a próxima vem 1 dia depois (regra de hoje). Se o jogador mandou ajuda e a caravana se salvou: relação +0,1 com a vila de origem.
- Mercador ou guarda mortos não voltam; a vila de origem perde 1 de população por morto.

## Perto e longe

Tudo por BASE-2: o bando de tocaia é um grupo em viagem parado, que não carrega terreno. O terreno só carrega (âncora de raio 1) enquanto durar o encontro.

## Save

Trechos conhecidos pelos orcs; bando de estrada (membros, ponto, desde quando espera, o que cada um carrega); o encontro em andamento (posições, vida, carga já tirada da carroça); escolta de cada carroça; grupo de ajuda em viagem.

## Tela

- Ficha da carroça (mockup de H2-2): linha de escolta e, em encontro, Mandar ajuda.
- No mapa: trecho de rota que os orcs conhecem, marcado, depois que o jogador soube (pelo aviso da patrulha).
- Avisos: patrulha viu a carroça; emboscada (pausa); carga levada, com quantas pilhas; caravana vizinha em apuros.

## Bordas

- Encontro em ponte ou vau: a âncora procura chão firme a até 8 blocos (BASE-2); a carroça fica onde está.
- Ajuda chega depois de tudo acabado: volta para casa; se há caído no local, socorre antes.
- Bando de tocaia é visto por um grupo do jogador que não é carroça (frente de obra, grupo de ataque): também vira encontro.
- Jogador muda a rota da carroça para fora do trecho conhecido: o bando espera à toa e volta.
- Acampamento destruído com bando de estrada fora: o bando foge para a borda do mapa.
- Salvar no meio do encontro: retoma com cada um onde estava e a carga como estava.
- Dois grupos de carroça chegam juntos à tocaia: um encontro só, com todos.

## Arte

Orc carregando pilha (o mesmo de H1-2), guarda e mercador vizinhos com roupa própria. Provisório: aldeão com as cores da vila vizinha.

## Aceite

1. Sem nenhuma patrulha ter visto carroça, nenhuma emboscada acontece, com qualquer Alerta.
2. Depois de vista, com Alerta 60, um bando de 2 ou 3 orcs reais fica de tocaia no trecho, e Guerreiros no acampamento conta com eles fora.
3. Carroça sem escolta e condutor que não luta: o condutor foge, os orcs levam 1 pilha cada, e o Suprimento do acampamento sobe 10 por pilha quando chegam.
4. Carroça com 2 guardas de escolta contra 2 orcs: há luta com as regras da vila (um arqueiro sem linha de visão não acerta), e orc morto baixa Guerreiros.
5. Lutador ferido na emboscada pode cair; não existe piso de 20% de vida.
6. Ajuda mandada da vila chega no tempo de viagem e entra na luta.
7. Caravana vizinha com 2 guardas vence 2 orcs sem o jogador; com 1 guarda contra 3, perde, e a visita é cancelada.
8. Não existe mais `RoadFight` nem orc só desenhado.
9. Ida e volta no save: bando de tocaia; encontro no meio; orcs voltando com carga.

Roteiro manual (15 min): fazer uma entrega sem escolta por um caminho perto do acampamento até uma patrulha vê-la; na entrega seguinte achar os rastros; mandar com dois guardas; assistir à luta; seguir os orcs que fugiram com uma pilha.

## Fora

Bandidos humanos, lobos atacando carroça, emboscada preparada pelo jogador contra o bando, pedágio na estrada, seguro de carga.
