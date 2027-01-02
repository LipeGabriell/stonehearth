# Otimização: o que o jogo refaz sem precisar

Mapa de 26/12, sobre o ramo `feat/horizontes-h3` (código do commit `aff4a28e`). Nenhum código do jogo foi mexido. Completa [OTIMIZACAO-analise.md](OTIMIZACAO-analise.md) (diagnóstico e plano A1 a D4) e [OTIMIZACAO-pesquisa.md](OTIMIZACAO-pesquisa.md) (técnicas). O que já estava lá aparece aqui só com a referência. A parte de combate segue [BASE-5-combate-por-fichas.md](BASE-5-combate-por-fichas.md), seção 6.

Pedido do Felipe: mapear as tarefas repetidas para corrigir na otimização. Duas decisões dele em 26/12 entram no desenho:

- **Folga:** nem tudo precisa acontecer o tempo todo. Um aldeão pode ficar 1 ou 2 segundos parado de vez em quando enquanto o jogo calcula, e o princípio vale para tudo.
- **Prioridade:** quem está lutando "não pode esperar nadinha pra tomar decisões" e passa na frente no processamento.

**Origem dos números**

- **[medido]**: saiu dos logs dos testes de 26/12 (entre 0h51 e 4h19) que ainda estavam em `%TEMP%\Aconchego-*`. São do editor, com a máquina ocupada por outras rodadas. Servem para comparar partes.
- **[conta]**: multiplicação feita sobre o código, com uma vila de exemplo: 100 aldeões, 1 000 peças colocadas (300 delas cercas), 100 camas, 30 estoques de 25 vagas e 800 células de lavoura.
- **[estimado]**: julgamento, precisa de medida.

---

## 1. Resumo em uma página

O jogo gasta tempo de três jeitos que dá para evitar: pergunta de novo o que já sabe que não tem resposta, refaz a cada quadro uma conta que só muda quando alguém constrói ou mexe em algo, e cada sistema monta sozinho a mesma lista de moradores e de móveis que o vizinho acabou de montar.

| # | O que acontece à toa | O que mudar | Ganho esperado |
| --- | --- | --- | --- |
| 1 | **Obra sem acesso é procurada de novo por todo mundo.** Cada aldeão livre testa até 3 caminhos por obra, descobre que não chega, e o próximo aldeão repete tudo. | Lembrar por obra que não há caminho, até o terreno mudar. | O maior de todos. Com 100 aldeões em 4×, caminhos levam 32 a 38 ms de um quadro de 42 a 59 ms, e 8 em cada 10 falham [medido]. Também é o que mais atrasa quem luta. |
| 2 | **O relevo é calculado de novo pela conta lenta.** A pergunta "que altura tem o chão aqui?" usa o gerador do mundo sem compilar, para um chão que nunca muda: a câmera a cada quadro, cada aldeão a cada passo (para saber se está em caverna), as vilas vizinhas a cada 2 s, os peixes a cada 1 s. | Uma tabela de alturas guardada, preenchida por código compilado. | Alto e com pouco trabalho. Cada pergunta custa de 0,7 a 8 ms no editor [conta sobre teste medido]. |
| 3 | **O contorno branco das escavações é refeito a cada quadro.** Uma mina grande marcada pede até 192 mil consultas por quadro, com a imagem parada. | Guardar o contorno e refazer só quando um bloco sai ou entra. | Alto com mina marcada, zero sem mina. Poucas horas de trabalho. |
| 4 | **Todo aldeão que decide olha o mundo inteiro.** Quem não tem o que fazer percorre todas as vagas de estoque contra todos os estoques, todas as camas, todas as ordens de colheita, todos os bichos. | Listas prontas por tipo, montadas uma vez, e uma fila que reparte as decisões entre os quadros. | Alto em 3× e no anoitecer, quando todos escolhem cama juntos. |
| 5 | **Fome, sono, humor e doença de todos, a cada quadro.** Uns 17 pensamentos por pessoa são conferidos 100 vezes por segundo. | 10 vezes por segundo, em rodízio, com o tempo acumulado. | Alto: tira até 9 em cada 10 dessas contas a 100 FPS. |
| 6 | **A lista de lugares proibidos para andaime é montada duas vezes por quadro**, mesmo sem obra nenhuma, com todas as vagas de estoque e todos os móveis. | Uma vez, quando estoque ou móvel mudar. | Médio, constante, e cresce com a vila. |
| 7 | **Cercas, móveis, árvores, lavoura e pilhas são montados do zero para desenhar.** Cada cerca ainda faz uma consulta própria ao banco de dados do jogo para achar as vizinhas. | Desenho guardado por região, refeito quando algo ali muda. | Alto na vista da vila pronta. |
| 8 | **Orc sem caminho procura caminho a cada quadro.** O tempo de espera entre tentativas está escrito no código, mas não é respeitado. | Respeitar a espera. | Alto quando acontece. Há uma regra de jogo junto (seção 8). |
| 9 | **A janela aberta é apagada e refeita a cada 1,2 s**, a dica e o contador de FPS trocam de lugar entre si a cada quadro, e as marcas de ordem mexem em até 2 000 elementos por quadro. | Refazer só quando o conteúdo mudar, e mover as marcas sem recalcular a tela. | Médio a alto com janela aberta. Tira engasgos. |
| 10 | **Cada sistema monta a própria lista.** A lista de moradores é montada 8 ou mais vezes por quadro, a de peças outras 5 ou 6, e só a interface cria perto de 50 consultas descartáveis por quadro. | Um retrato do quadro, feito uma vez e lido por todos. | Médio somado. É a base que barateia os itens 4, 7 e 8. |

**Quem luta hoje espera atrás de lenhador.** O lutador que precisa decidir divide o mesmo limite de busca com a vila inteira, e uma única obra sem acesso gasta esse limite. A seção 5 mostra os oito atrasos e o que os tira.

**Duas famílias de custo, que pedem remédio diferente.** O custo **por segundo de jogo** (decidir, procurar caminho, carregar) triplica em 3× e quase some em 1× com FPS alto, mas aparece como engasgo. O custo **por quadro** (necessidades, listas, desenho) é o mesmo em qualquer velocidade e sobe junto com o FPS. A meta de 100 FPS em 1× depende mais do segundo grupo; a de 60 FPS em 3× depende dos dois. O teste dos 100 aldeões roda em 4× com passo de 1/30 s, então ele mostra bem o primeiro grupo e esconde o segundo.

**Aviso sobre a medida que existe.** `StressTests.AHundredVillagers` roda só o streaming, a edição de blocos e oito sistemas da vila (obras, estoque, aldeões, mecânica, vilas vizinhas, metas, título e guias). Cavernas, defesa, fauna, pântano, viagem, desenho e telas não entram na conta. O custo real com 100 aldeões é maior e ninguém mediu.

---

## 2. O que os testes já mostram

Rodadas de 26/12, médias por quadro [medido]:

| Teste | Quadro | Aldeões | Obras | Vilas vizinhas | Caminhos |
| --- | ---: | ---: | ---: | ---: | --- |
| 100 aldeões, 4× | 42 a 59 ms (35 a 36 de processador) | 45 a 56 ms | 1,1 a 1,3 ms | 0,7 a 1,0 ms | 7,9 buscas por quadro, 6,4 falham, 2 631 nós cada, 32 a 38 ms |
| 40 aldeões, 4× (várias parciais) | 11 a 14 ms (9 a 10 de processador) | 10 a 16 ms | 0,9 a 1,3 ms | 0,6 a 0,9 ms | 1,8 a 3,0 buscas, 0,4 a 0,8 falham, 2,4 a 7 ms |
| Capital de 24 e duas cidades de 12 | 5 a 10 ms, pior 219 a 592 ms | | | | |

As colunas da direita são parciais do quadro 450, por isso podem passar da média final (nos 900 quadros, a média ficou em 4,3 falhas por quadro). Três coisas saem daí:

1. **De onde vêm as falhas.** A análise dizia que não havia prova. O log da rodada das 3h41 lista os destinos: 3 833 falhas para só 202 lugares, e os cinco mais pedidos (1 344 falhas) ficam colados nas duas casas que o teste manda construir (`StressTests.cs:234` e `236`, a poucos blocos do estandarte). A memória de falhas de `StartWalk` impediria essa repetição, e `TrySites` busca sem passar por ela. A leitura que resta é `TrySites`; a confirmação final é marcar no log quem pediu.
2. **Uma decisão sozinha trava o quadro.** O pior passo da rodada das 3h41 foi uma decisão de 117 ms. O limite de 3 000 nós por quadro só é conferido **antes** de decidir (`VillagerSystem.cs:332`); dentro da decisão cabem três buscas por obra, obra após obra.
3. **`TownSystem` custa 0,6 a 1 ms por quadro sem ter o que fazer.** Um quadro com levantamento de lotes levou 8 a 14 ms (item E3).

**Correção à análise:** a velocidade contada em dobro (seção 1.2 de lá) já foi resolvida. `GameSpeed.cs` e `ColonyClock.DeltaTime` hoje aplicam a velocidade uma vez só.

---

## 3. Ritmo suficiente

### O que continua imediato

- Combate, fuga, socorro, área marcada no chão, lava, queda, veneno e fogo.
- Ordem direta e qualquer resposta de clique ou tecla.
- O passo já começado e tudo o que se mexe na frente da câmera.
- Estoque, dinheiro, reservas e save: a quantidade é escrita no instante da troca. Só a **contagem para mostrar ou consultar** pode atrasar.
- O instante de jogo da virada de hora e de dia. O cálculo pode ser repartido; a aplicação segue a ordem de sempre.

### Ritmo por assunto, perto e longe

"Perto" é visível na tela. "Longe" é fora da tela ou além da névoa. Tempo real, salvo quando diz "de jogo".

| Assunto | Hoje | Basta perto | Basta longe | O que não pode mudar |
| --- | --- | --- | --- | --- |
| Fome, sono, vida, humor | todo quadro | 10 por segundo, em rodízio | igual (vale para todos, dentro e fora da tela) | tempo acumulado, sem perda |
| Escolher tarefa de trabalho | até 0,4 s de jogo depois da anterior | fila, até 1 s | igual | seção 4 |
| Luta com aldeão dentro | seção 5 | dano todo quadro; alvo 5 por segundo e na hora em que apanha ou o alvo cai (BASE-5) | igual | nunca desce de ritmo |
| Criaturas brigando entre si | sistema a sistema | como acima | 1 por segundo com o tempo acumulado (BASE-5) | |
| Bichos de cercado e fauna em paz | todo quadro | posição todo quadro, escolha 2 por segundo | 5 por segundo com o tempo acumulado; sem gente a 45 blocos, 1 por segundo | caça, ataque e fuga imediatos |
| Orcs à toa | todo quadro | andar todo quadro, olhar 4 por segundo | 5 por segundo | viu gente, passa ao ritmo de luta |
| Água | 8 passos por segundo de jogo | 8 | 8 em rios, rodas e represas; canto parado já dorme | roda d'água, irrigação, inundação |
| Lava | 1 passo por segundo de jogo | igual | igual | já está no ritmo certo |
| Lavoura | todo quadro | 1 por segundo de jogo | 1 a cada 5 s de jogo | crescimento somado igual |
| Clima, vento, estações | todo quadro | 1 por segundo; o balanço das plantas fica no shader | igual | mudança de tempo com transição suave |
| Economia, vizinhos, governo, eventos | de todo quadro a 1 por segundo | 1 por segundo, espalhados | igual | prazos em tempo de jogo |
| Metas, título da vila, guias, encontros | por número de quadros | a cada 2 a 5 s | igual | cada meta conta uma vez |
| Contorno, marca e área no chão | todo quadro | só quando muda | nada | o clique refaz na hora |
| Janela aberta | 1,2 s | só quando muda, no máximo 1 por segundo | não se aplica | abrir, trocar aba, clicar |
| Etiqueta, balão, marca na tela | todo quadro | posição todo quadro, conteúdo 4 por segundo | nada | |
| Malha do terreno | 32 por quadro, na ordem de memória | bloco cavado no mesmo quadro | por distância, com teto de tempo | |
| Sombras | todo quadro, tudo | todo quadro para o que se mexe | grama e objetos miúdos sem sombra | aprovação visual do Felipe (A5 da análise) |
| Lampião, fumaça, fogo | todo quadro, todos | todo quadro até uns 60 blocos | nada além disso | |

**Cuidado com "longe" na simulação.** Se o ritmo depender da câmera, o mesmo dia dá resultados diferentes conforme o jogador olha. A regra segura é: na simulação, "longe" se mede pela distância até aldeões; a câmera só decide o que se desenha. Isso respeita a H3-1 (cidade fora de vista vale por inteiro), porque o relógio de cada um recebe o tempo todo acumulado. A única exceção aprovada é a da BASE-5: briga só entre criaturas, fora da vista.

---

## 4. A fila de decisões e caminhos

Usa a folga de 1 a 2 segundos e a prioridade de quem luta. Junta A1, B2 e B3 da análise com a seção 6 da BASE-5.

**Um fato ajuda:** o jogo já tem uma pausa entre tarefas. `ThinkInterval` é de 0,4 s de jogo (`VillagerSystem.cs:27`), contados depois que a tarefa acaba. Se a fila responder dentro desse prazo, ninguém percebe diferença em relação a hoje.

### As quatro faixas

| Faixa | Quem | Prazo | Orçamento |
| --- | --- | --- | --- |
| 1 | Em luta, fugindo, socorrendo, dentro de área marcada | mesmo quadro ou o seguinte | **sem limite**, atendida primeiro |
| 2 | Ordem direta do jogador e prioridade que ele marcou | mesmo quadro; caminho longo em até 0,3 s | antes da faixa 3 |
| 3 | A caminho da luta: convocado, em ronda, indo ao ponto de reunião, tripulando máquina. Também quem está com fome ou sono no zero | até 0,1 s | antes da faixa 4 |
| 4 | O resto da vila | tabela abaixo | o que sobrar |

Quando falta tempo, **só a faixa 4 cede**. Com luta à vista, a faixa 4 fica com um mínimo de um pedido por quadro, para a vila não parar de vez.

### Como funciona

1. **Orçamento por quadro para as faixas 2 a 4:** 1 ms na linha principal em 1×, e até 3 ms quando o alvo é 60 FPS em 3×. A conta é parada **dentro** da decisão e continua no quadro seguinte, o que evita os 117 ms de hoje. Nos testes, o limite é em número de pedidos e nós, para o resultado ser repetível.
2. **Contas separadas.** Os nós gastos pela faixa 4 não entram na conta da faixa 1. Hoje é um contador só.
3. **Na faixa 4, quem esperou mais vai primeiro.** Passou da metade do limite, sobe na frente. Passou do limite, é atendido mesmo estourando o orçamento, um por quadro, salvo com luta à vista.
4. **Próxima tarefa preparada antes.** Quando falta cerca de 1,5 s real para acabar a tarefa atual (ou no trecho final da caminhada), o aldeão já entra na fila. O alvo fica reservado com prazo. Na hora de usar, confere se o alvo existe, se a reserva vale e se o terreno não mudou; se mudou, pede de novo com prioridade.
5. **Caminho em segundo plano.** O pedido vai para os outros núcleos, como o transporte já faz (`FlushHaulRoutes`), e é recolhido no quadro seguinte em vez de esperado na mesma linha. Quem luta não depende disso: anda pelo campo de distâncias local, feito uma vez por alvo e usado por todos que vão até ele (BASE-5).
6. **Falha lembrada para todos.** Hoje a falha é guardada por lugar de partida e destino. Deve ser guardada por ilha de navegação e destino: se um não chega, ninguém daquela ilha chega. Vale até o terreno perto de uma das pontas mudar.
7. **Mudou de faixa, sai da fila.** Quem apanha, vê inimigo ou recebe ordem abandona o pedido da faixa 4 e é atendido pela faixa nova na hora.
8. **Pose de quem espera.** O aldeão usa a animação de olhar em volta que já existe para quem está parado. Nada de texto novo.
9. **Save.** A fila não é salva. Ao carregar, todos pedem de novo, espalhados em alguns quadros.

### Limite de cada pedido da faixa 4 (tempo real)

| Pedido | Alvo comum | Limite | Observação |
| --- | ---: | ---: | --- |
| Escolher a próxima tarefa de trabalho | 0,1 s | 1 s | com preparo antecipado, zero |
| Caminho curto (até 40 blocos) | 1 a 2 quadros | 0,5 s | |
| Caminho longo ou de viagem | 0,5 s | 2 s | a viagem já é assim |
| Escolher pilha, vaga, item no chão | 0,1 s | 1 s | reserva feita ao receber a resposta |
| Escolher cama, cadeira, comida | 0,3 s | 2 s | o anoitecer junta 100 pedidos; espalhar não se nota |
| Lazer, passeio, treino | 0,5 s | 2 s | |
| Obra sem acesso, planejar andaime | 1 s | 3 s por obra | uma conta por obra, para todos |
| Produção, pedidos de material | 1 s | 3 s | |

### Para o mesmo aldeão não esperar toda hora

Guardar por aldeão quando foi a última espera acima de 0,5 s. Quem esperou nos últimos 60 s reais entra na frente dentro da faixa 4. Medida de aceite, com 100 aldeões em 3× e sem luta: nenhum aldeão com mais de uma espera acima de 0,5 s por minuto, e 95% das respostas em até 0,3 s. Com luta, vale a meta da BASE-5: decisão de quem luta em até 2 quadros em 99% dos casos.

### Efeito em 2× e 3×

A espera conta em tempo real, então custa mais tempo de jogo quando a velocidade sobe. Para uma tarefa média de 12 s de jogo [estimado], o ritmo de trabalho perde:

| Espera real por tarefa | 1× | 2× | 3× |
| ---: | ---: | ---: | ---: |
| 0,1 s | 1% | 2% | 2% |
| 0,5 s | 4% | 8% | 11% |
| 1 s | 8% | 14% | 20% |
| 2 s | 14% | 25% | 33% |

Em 3× chegam três vezes mais pedidos por segundo real, justo quando cada espera pesa mais. Por isso 1 a 2 s só serve como exceção. Com resposta em até 0,13 s real em 3× (0,4 s de jogo), a espera cabe na pausa que já existe e o ritmo não muda. O preparo antecipado garante isso na maior parte das tarefas. Se a fila passar de 1 s em 3× de forma constante, o sinal é de que faltam as listas prontas do grupo A, e aumentar o orçamento só esconderia o problema.

Para quem luta, o quadro é a medida: em 3× cada quadro leva três vezes mais tempo de jogo, então 2 quadros a 60 FPS são 0,1 s de jogo. Um quadro travado de 100 ms vira 0,3 s de golpe perdido, e é por isso que tirar os engasgos da vila também melhora a luta.

---

## 5. O que hoje atrasa quem luta

Tudo lido no código; nada medido, porque o teste de carga não tem ataque.

| Nº | Onde | O que acontece | Atraso | Quem gasta o tempo | O que libera | Esf. | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- |
| J1 | V/Colony/VillagerSystem.cs:332, contador em Nav.cs | **Um limite só para a vila inteira.** O lutador sem tarefa é pulado se `Nav.Expansions` já passou de 3 000. Uma busca falhada de obra gasta 2 600 a 3 500. | 1 quadro por vez, e vários seguidos enquanto houver gente livre na frente dele no laço | A1, A3, A4 | Faixa 1 fora do limite; percorrer primeiro quem luta | P | C |
| J2 | V/Colony/VillagerSystem.cs:333 a 336 | **Relógio de pensar de 0,4 s** vale também para lutador. Alguns casos zeram (alvo caiu, alvo saiu do alcance), os outros esperam. | até 0,4 s de jogo | Ninguém, é espera pura | Acordar por evento: apanhou, viu inimigo, alvo caiu, área marcada | P | C |
| J3 | V/Colony/VillagerJobs.cs:1476 e 1349 | **De guarda no ponto de reunião, a tarefa dura 2 s**, e `CheckWatch` pula quem já está em tarefa de defesa. Um orc que aparece só é visto quando os 2 s acabam. | até 2 s de jogo | Espera pura | Guarda sem alvo reage ao inimigo que entra no alcance | P | C |
| J4 | V/Colony/VillagerJobs.cs:1277 `CheckWatch` | O alarme roda a cada 0,5 s e percorre os moradores por orc e por bicho | até 0,5 s de jogo | A15 | Grade de inimigos do retrato, conferida todo quadro só para quem luta | P após D3 | C |
| J5 | V/Colony/VillagerJobs.cs:1487 `Chase` e 1465 | **Cada lutador faz a própria busca completa** toda vez que o alvo anda 1,5 bloco. Dez lutadores no mesmo orc são dez buscas quase iguais. | O tempo da busca, na linha principal | A própria luta | Campo de distâncias por alvo e passo direto (BASE-5) | M | C |
| J6 | V/Colony/VillagerJobs.cs:1466 | **Sem caminho até o alvo, desiste da defesa.** `TryDefend` devolve falso, nenhum outro alvo é tentado, e o lutador segue pela lista de tarefas civis. | Até a próxima decisão, já com outra tarefa na mão | Espera e trabalho perdido | Trocar de alvo na mesma decisão (BASE-5) | P | C |
| J7 | V/Colony/VillagerSystem.cs:259 e 260 | **Em ataque, a vila fica mais lenta.** Com `_raid` ligado, a caminhada em lote e a rota de carga em lote são desligadas para todos, inclusive quem só carrega tora. | Quadro mais longo justamente na luta | 100 caminhadas uma a uma | Desligar o lote só para quem persegue ou foge | P/M | C |
| J8 | V/Colony/Defense.cs:1432, 1587, 1997, 2073 | Orcs: leitor do mundo por orc, visão traçada entre todos os pares ao alcance, busca de caminho repetida a cada quadro sem saída | Quadro mais longo | F1, F2, F3 | Prazos respeitados já; o resto vem com a BASE-5 | P e M | C |

`TryDefend` também é caro por si (A16): cada lutador que decide percorre orcs × moradores × tarefas. E fica no meio de `Decide` (linha 122), depois de umas vinte perguntas; a ordem é regra de jogo (comer quando faminto vem antes) e deve ficar, mas as perguntas baratas de "não se aplica" podem ser puladas para a faixa 1.

**De onde sai o tempo para ele, em ordem de tamanho:**

1. **A1 e A4** (obra sem acesso e decisão sem freio): 32 a 38 ms do quadro no teste de 100 aldeões em 4× [medido]. Resolve J1 quase sozinho.
2. **Faixa 4 cede durante a luta**: a vila continua o que já estava fazendo e só atrasa a escolha seguinte.
3. **J7**: manter o lote para quem não luta.
4. **F1 e F2**: até 9 000 nós por orc por quadro quando o muro está fechado.
5. **B1 em rodízio, menos para quem luta**: a vida e o veneno dele seguem todo quadro.
6. **Engasgos de fora**: janela aberta (H9), levantamento das vilas (E3), salvamento (I7). O salvamento automático deve esperar a luta acabar, com um prazo máximo.

J1, J2, J3, J6 e J7 cabem antes da BASE-5 e não dependem das fichas. J5 e o grosso de J8 fazem parte dela. A BASE-5 entra depois da frente dos orcs, que está mexendo em `Defense.cs`, então F1 e F2 devem ser combinados com quem está nela.

---

## 6. Tabela completa

**Como ler.** `V` é `Assets/Game/Voxels`, `C` é `Assets/Game/Client`. Esforço: P (horas), M (um a três dias), G (mais). Situação:

- **C**: confirmado por mim no código, com quem chama e com que frequência.
- **C2**: confirmado no código por um segundo leitor nesta mesma tarefa; não reabri todas as linhas.
- **S**: suspeita. O texto diz o que falta conferir.

Custo é julgamento, salvo quando traz [medido] ou [conta]. A coluna "ritmo suficiente" vale para a faixa 4; quem luta segue a seção 5.

### Grupo A. Decidir e procurar caminho (família "por segundo de jogo")

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A1 | V/Colony/VillagerJobs.cs:3503 `TrySites` (busca em 3550, andaime em 3570 a 3591) | Até 3 buscas por obra sem perguntar às ilhas nem lembrar a falha. Sem saída, ainda planeja andaime e inunda 160 células, por aldeão. | Todo aldeão livre que pode construir, a cada decisão, por obra aberta | **Alto**: 6,4 falhas por quadro; todas as buscas somam 32 a 38 ms [medido] | Edição perto da obra, obra terminada, material novo | `NavIslands.Ask` antes; falha guardada por obra e ilha; espera por obra como `_digRetry` já faz | Reavaliar a obra a cada 2 s ou quando muda. Obra marcada "primeiro": 0,5 s | P/M | Baixo: "não" das ilhas precisa contar como sem acesso, para o andaime nascer | C |
| A2 | V/Colony/VillagerJobs.cs:3713 `DoBuild` | Refaz a rota que `TrySites` achou e jogou fora | Uma por bloco posto | Médio | Terreno mudou entre as duas | Guardar a rota com a tarefa e conferir a versão | Uma vez por tarefa | P | Baixo | C |
| A3 | V/Colony/VillagerJobs.cs:3641 `TryDig`; ConstructionSystem.cs:558 `DigLayer` | Percorre os blocos da escavação (com leitura do mundo e lista nova por bloco) e faz até 8 buscas. A espera de 2 s só vale quando não acha nada. | Por minerador, por bloco cavado | Médio; **alto** em mina de milhares de blocos | Bloco cavado, chão novo perto | Guardar por escavação a camada atual e os pontos de pé; ilhas antes da busca | Camada refeita quando um bloco dela sai | M | Baixo | C |
| A4 | V/Colony/VillagerSystem.cs:332 | O limite de nós é visto só antes de decidir | Uma decisão pode fazer 9 buscas seguidas com três obras | **Alto como engasgo**: 117 ms numa decisão [medido] | Não se aplica | Limite dentro da decisão, com continuação (seção 4) | Fila | M | Baixo | C |
| A5 | V/Colony/VillagerJobs.cs:3039 `TryRestock` | Para cada vaga ocupada pergunta a todos os estoques se há lugar melhor, sem guardar a resposta por item (o `TryHaul` guarda) | Todo carregador sem serviço, a cada decisão. 750 vagas × 30 estoques [conta] | **Alto** por decisão, e só quem está à toa paga: umas 22 mil leituras para concluir "nada" | Filtro ou prioridade de estoque, vaga que abre | Resposta por (item, prioridade); lista "fora do lugar" mantida quando algo é guardado ou o filtro muda | 1 vez a cada 2 s para a vila | P | Baixo | C |
| A6 | V/Colony/VillagerJobs.cs:2889 `TryHaul`, 3100 `GatherNearby` | Itens no chão × estoques (`PileAt`). Já sabido (B3 da análise). | Por carregador e por carga | Médio; alto com milhares de itens | Item criado ou recolhido, estoque mudado | Estoque por célula; itens por região | Fila, até 1 s | M | Médio: desempate igual | C |
| A7 | V/Colony/VillagerJobs.cs:2384 `ChooseBed`, 2367 `OwnerOf` | Para cada cama livre percorre os moradores para saber se o dono ainda existe; antes disso passa por todas as peças 2 ou 3 vezes | Todos ao anoitecer. 100 camas × 100 moradores por pessoa [conta] | **Alto como engasgo**: centenas de milhares de leituras em poucos segundos | Dono muda, morador chega ou sai, cama posta | Conjunto de números de moradores (uma vez por quadro) e lista de camas por lugar | Fila, até 2 s | P | Baixo: manter a ordem de escolha | C |
| A8 | V/Colony/VillagerJobs.cs:3973 `TryHarvestOrder`, 4108 `HasRipeFruit` | Para cada árvore frutífera marcada procura a árvore no gerador, monta um leitor do mundo e conta as frutas, **antes** de ver se a ordem já tem dono. `TryForage` faz isso para qualquer aldeão livre. | Por decisão × ordens de fruta | **Alto** com pomar marcado | Fruta colhida ou madura, ordem nova | Conferir reserva primeiro; guardar árvore e contagem por ordem | Frutas: 1 vez por hora de jogo ou quando uma é colhida | P | Baixo | C |
| A9 | V/Colony/VillagerJobs.cs:4240 `TryFarm` | Todas as células de todos os campos, por fazendeiro | Por tarefa de lavoura. 800 células [conta] | Médio | Célula que muda de estágio | Lista de células prontas por serviço, atualizada pelo crescimento | Fila | M | Baixo | C |
| A10 | V/Colony/VillagerJobs.cs:4283 `FetchWater`, 1138 `TryFish` | Inunda 1 200 (água) ou 600 células (pesca) em C# comum, com conjunto e fila novos. Na pesca, cada célula de água ainda abre outra inundação de 20. | A cada balde e a cada peixe | Médio por vez, com lixo de memória | Água ou terreno perto | Guardar "beiras d'água" por região; tentar primeiro a última beira que deu certo | Beiras: a cada 30 s ou edição perto | M | Baixo | C |
| A11 | V/Colony/VillagerPets.cs:19, 122, 155; VillagerJobs.cs:335, 493, 625 | Adoção, comida e brincadeira do mascote, doma e caça percorrem todos os bichos do mundo. `TryAdoptPet` roda duas vezes na mesma decisão (linhas 143 e 2856). | 3 a 5 varreduras por decisão de quem está livre | Médio | Bicho adotado, com fome, marcado | Sair cedo se ninguém marcou adoção ou não há mascote; listas "com dono" e "alvo de caça" | Fila; ordem de adotar do jogador, faixa 2 | P | Nenhum | C |
| A12 | V/Colony/VillagerJobs.cs:2515 `FreeObject`, 2536 `NextTo`; bancadas em 4667 a 4730 | Peças × peças para achar cadeira com mesa; várias varreduras de peças por pedido na fila do artesão. Primeira parte já sabida. | Por refeição, por decisão de artesão | Médio | Peça posta ou tirada | Índice por tipo (C6) e "cadeira com mesa" guardado na peça | Só quando muda | M | Baixo | C |
| A13 | V/Colony/VillagerJobs.cs:3202 `TryGetDown`, 3491 `SomeoneUpOn` | Mede a caixa da obra somando todos os blocos a cada pergunta | Por aldeão livre × obra | Médio com casas grandes | A planta só muda quando é editada | Guardar mínimo e máximo na obra | Uma vez por versão da planta | P | Nenhum | C |
| A14 | V/Colony/VillagerSystem.cs:1180 `ReleaseAll` | Percorre todas as reservas e cria duas listas por tarefa encerrada. Já sabido. | Por tarefa | Baixo a médio | Não se aplica | Reservas por dono | Na hora (é quantidade) | P | Nenhum | C |
| A15 | V/Colony/VillagerJobs.cs:1277 `CheckWatch` | 7 consultas novas e cada orc ou bicho × os moradores, em passadas separadas por papel do orc. Já sabido em parte. | A cada 0,5 s de jogo (6 por segundo em 3×) | Médio | Posições | Uma lista de inimigos e a grade de moradores do retrato | Quem luta: todo quadro. O resto: 2 por segundo | P após D3 | Médio: é alarme de perigo | C |
| A16 | V/Colony/VillagerJobs.cs:1408 `TryDefend` | Orcs × (moradores + tarefas) para cada lutador que decide | Só em ataque | Médio | Posições, quem já tem alvo | Contagem de atacantes por orc feita uma vez | Todo quadro (combate) | P após D3 | Médio | C |
| A17 | V/Colony/Stockpiles.cs:235 `Drop` | Percorre todo item do chão a cada item largado (bloco cavado, árvore cortada). Já sabido. | Por item largado | Médio com muito entulho | Item criado ou recolhido | Índice por célula | Na hora | P | Nenhum | C |

### Grupo B. Vida dos aldeões e relógios (família "por quadro")

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| B1 | V/Colony/VillagerSystem.cs:378 `UpdateNeeds` | Já sabido (B1 da análise). Detalhe novo: uns 17 pensamentos conferidos, cada um percorrendo a lista; teste de teto lendo até 10 blocos (621); cópia do mapa do mundo por pessoa para saber do pântano (VillagerSwamp.cs:48); regravação de humor e histórico iguais. | Todo quadro × 100 | **Alto**, constante | Cruzar um limite (fome, sono), evento | Rodízio com tempo acumulado; pensamento só quando o limite é cruzado; teto só quando muda de célula | 10 por segundo. Quem luta, lava, veneno e queda: todo quadro | M | Médio: comparar um dia de jogo antes e depois | C |
| B2 | V/Colony/VillagerSystem.cs:493 `WorkSpeed` | Já sabido. Umas 15 perguntas por trabalhador, incluindo caverna e luz. | Todo quadro × quem trabalha | Médio | Humor, saúde, ferramenta, lugar, hora | Calcular ao começar e a cada 0,5 s | 2 por segundo | P | Baixo | C |
| B3 | V/Colony/VillagerSystem.cs:195 a 249 | Refaz conjuntos de células ocupadas (3 por pessoa), contagiosos, aposentados por ofício, festa, caminho da vila, origem, regras, clima | Todo quadro × 100 | Baixo a médio | Posição; aposentadoria; escolha do jogador | Aposentados e regras por evento; ocupação com o retrato | Ocupação todo quadro; o resto quando muda | P | Nenhum | C |
| B4 | V/Colony/VillagerSystem.cs:679 `FindLights`; C/Ambience.cs:125 `LightLamps`; V/Colony/DeepCaves.cs:357 `Refresh` | A mesma lista de lampiões montada por três donos. O do desenho ainda cria lista e ordena todos para acender 8. | Todo quadro à noite nos dois primeiros, 0,5 s de jogo no terceiro. 1 000 peças cada | Médio | Lampião posto, pronto ou quebrado; anoitecer | Lista única de luzes, mantida pelo índice de peças. Escolher os 8 a cada 0,25 s | Quando muda; brilho todo quadro | P | Nenhum | C |
| B5 | V/Colony/VillagerSystem.cs:1113 `CheerBySquare` | Todas as peças para achar estátua e chafariz | A cada 2 s de jogo | Baixo | Monumento posto | Índice de peças | A cada 5 s | P | Nenhum | C |
| B6 | V/Colony/VillagerJobs.cs:4213 `GrowCrops` | Cresce cada célula por um passo minúsculo; em tempo seco olha água em 8 vizinhos; cria lista e vetor por quadro | Todo quadro × 800 células | Médio na seca, baixo no resto (já é compilado) | Tempo passa; água muda | Somar o tempo e rodar em fatias | 1 por segundo de jogo | P | Baixo: estágio muda até 1 s depois | C |
| B7 | V/Colony/Bonds.cs:217 `Hour`; Lives.cs:456 `HourThoughts` | Já sabido. Várias buscas de lista por par de vizinhos. | 1 vez por hora de jogo, tudo num quadro | Pico de 20 a 34 ms com 60 [medido na análise] | Não se aplica | Repartir o cálculo, aplicar na mesma ordem | Espalhar em 0,5 s | M | Médio | C |
| B8 | V/Colony/NavIslands.cs, `UpdateNow` | Confere 96 colunas por quadro procurando edição, refaz a lista de colunas a cada 60 quadros e, após qualquer bloco posto, copia todas as ligações e numera todas as ilhas de novo | Todo quadro; a parte cara a cada edição, ou seja, sempre que há obra | Médio, com engasgos: nas rodadas de 40 aldeões, de 11 a 38 quadros lentos foram das ilhas [medido] | Edição de bloco (a lista de edições já existe) | Avisar pela edição em vez de procurar; refazer só as ilhas tocadas | Religar a cada 0,25 s | M | Baixo | C |

### Grupo C. Obras, peças e estoque

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| C1 | V/Construction/ConstructionSystem.cs:857 `CollectAvoid`, chamada em 93 e 538 | Monta do zero o conjunto de células proibidas para andaime: 3 por vaga de estoque e toda célula de todo móvel | **Duas vezes por quadro**, para sempre depois da primeira obra (a casa pronta continua sendo uma obra). A da linha 93 nem é usada quando são os aldeões que constroem. | **Médio a alto**: 2 a 10 mil inserções por vez [conta] | Estoque desenhado, peça posta ou tirada | Tirar a primeira; a segunda só ao planejar andaime, com versão | Só quando muda | P | Nenhum | C |
| C2 | V/Construction/ConstructionSystem.cs:120 a 143 | Já sabido. Confere cada bloco de cada obra aberta contra o mundo. | Todo quadro | Médio: 0,9 a 1,3 ms com três casas, somado a uma das chamadas de C1 [medido] | Bloco editado (o pedaço tem versão) | Conferir só blocos de pedaços editados | 2 por segundo; bloco posto pelo aldeão marca na hora | P/M | Baixo | C |
| C3 | V/Colony/Stockpiles.cs:332 `SyncContainers` | Percorre todas as peças e cria um conjunto novo para ver se um baú ficou sem estoque | Todo quadro, também em pausa | Médio com 1 000 peças, com lixo de memória | Baú pronto, movido ou tirado | Fazer no evento de pronto e de remoção | Quando muda | P | Baixo | C |
| C4 | V/Colony/Stockpiles.cs:388 `OnUpdate` | Já sabido. Reconta tudo e copia os itens do chão. | Todo quadro, também em pausa | Baixo no teste (0,07 a 0,11 ms) [medido]; cresce com vagas | Troca no estoque | Somar na troca; conferir com contagem completa a cada 10 s nos testes | Na troca | M | **Alto se errar**: é quantidade | C |
| C5 | V/Mechanics/MechanicsSystem.cs:85 | Três passadas por todas as peças para achar rodas e moinhos; duas consultas novas por moinho (239) | Todo quadro, também em pausa | Médio com 1 000 peças (0,06 a 0,3 ms com uma dúzia [medido]) | Peça mecânica posta, água, vento | Consultas próprias para fonte e máquina; sair se não há nenhuma | Ângulo todo quadro se visível; potência 4 por segundo | P | Nenhum | C |
| C6 | `MechanicalPart` varrida inteira: V/Colony/Defense.cs:197, DeepCaves.cs:378, SwampSystem.cs:117, LavaColony.cs:256, Milestones.cs:144, Travellers.cs:53, Frost.cs:261, Alchemy.cs:292, WallPieces.cs:78, e uma dúzia de funções de VillagerJobs.cs | Procurar um tipo de peça entre todas | De todo quadro a 2 s, conforme o lugar | Médio somado | Peça posta, pronta, quebrada, movida ou tirada | **Índice por tipo e por lugar**, com versão, mantido em `MechanicsApi` | Quando muda | M | Baixo: conferir contra a varredura nos testes | C |
| C7 | V/Colony/VillagerJobs.cs:4980 `ScheduleOrders`, 5088 `RequestBuildingMaterials` | Pedidos × (moradores + peças), e soma de material de todos os blocos de todas as obras | 1 por segundo de jogo (3 por segundo em 3×) | Médio, como engasgo pequeno e regular | Pedido, estoque, obra | Material que falta guardado na obra; usar as bancadas já listadas em vez de `StationExists` | 1 por segundo **real**, repartido por pedido | P/M | Baixo | C |

### Grupo D. Listas e consultas repetidas

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| D1 | V/Construction/Colony.cs:1393 `Colony.Ensure`; Weather.cs:300 a 333; MechanicsSystem.cs:378 `State`; `TerrainContextOf`, `Defense.Rules`, `TownPaths.Has`, `NeedsPolicy.Of`, `BuildCredit.Of`, `VillageSpots.Campfire` | Cada ajudante cria e descarta uma consulta. Um aldeão livre faz pelo menos 12 numa decisão. | Dezenas a centenas por quadro | Médio somado | Troca de mundo | Uma classe por mundo com as consultas guardadas; entidade da colônia guardada e conferida | Não se aplica | M, mecânico | Baixo: limpar ao trocar de mundo e nos testes | C |
| D2 | V/VoxelReader.cs:104 `Create` | 6 consultas por leitor. Cada sistema faz o seu, `UpdateRaiders` faz um por orc (Defense.cs:1587), `FruitSystem.Count` um por árvore. | 10 a 20 por quadro numa vila comum [estimado] | Médio | Troca de mundo; o cache interno também vence após mudança estrutural | Um leitor por quadro, com renovação barata do cache | 1 por quadro | P/M | Baixo: não reaproveitar o cache depois de criar ou destruir entidade | C |
| D3 | Moradores varridos com filtros parecidos: VillagerSystem.cs:241, Defense.cs:1459, SwampSystem.cs:98, DeepCaveSystem.cs:187, AncientForestSystem.cs:75, Trails.cs:97, StreamAnchors.cs:334; C/Sight.cs:38, ColonyRenderSystem.cs:155, ObjectArtRenderSystem.cs:643, GameUI.cs:1635, ToolController.cs:1062, Sounds.cs:99 | A mesma lista: quem é, onde está, se viaja, se caiu, se luta | 8 a 13 vezes por quadro × 100 | Médio somado | Movimento, mudança de estado | **Retrato do quadro** (seção 7) | 1 por quadro | M | Baixo: queda no meio do quadro precisa atualizar o retrato | C |
| D4 | V/Colony/Defense.cs:445 `RaidersAround` | Já sabido. Novo: `Wreckage.Waits` refaz por peça quebrada (VillagerJobs.cs:4436). | 3 por quadro, mais por peça | Baixo a médio, com lixo | Orc entra ou sai | Uma vez por quadro | 1 por quadro | P | Nenhum | C2 |

### Grupo E. Relevo calculado de novo, sem compilar

Todos chamam `TerrainGenerator.Column` ou `SurfaceHeight` a partir de código comum. O comentário da própria função (TerrainGenerator.cs:1350) avisa que ela é lenta em quantidade. O teste da nota de caça, com até 64 regiões e umas 200 a 300 colunas por região, leva de 13 a 149 s conforme o ramo, o que dá entre 0,7 e 8 ms por coluna no editor [conta, com contagem de colunas aproximada]. No jogo gerado ninguém mediu. O resultado depende só da semente e **nunca muda**.

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| E1 | V/Colony/DeepCaveSystem.cs:207 `Candles`; DeepCaves.cs:503 `InCave`, 493 `ColumnAt` | Pergunta "está em caverna?" para todos. Coluna ainda não vista passa pelo gerador. A cada 10 s de jogo **a tabela inteira é apagada** (DeepCaves.cs:373 a 376), embora o relevo original não mude. | Todo quadro × 100; uma conta por coluna nova pisada | **Alto, talvez o maior fora de A1**: 50 pessoas andando pisam até 150 colunas por segundo [conta] | `_columns`: só trocar de mundo. O céu aberto: escavação | Não apagar `_columns`; "não há caverna aqui" vale para sempre; olhar só quando a célula muda | Ao mudar de célula; céu a cada 5 s | P | Baixo | C |
| E2 | C/CameraRig.cs:169 e 233 `TryGround` | Altura do chão sob o foco | **Todo quadro**, com a câmera parada, na ferramenta Selecionar | **Alto** para uma conta tão pequena | O foco mudou de coluna | Guardar a última coluna | Quando muda de coluna | P (minutos) | Nenhum | C |
| E3 | V/Colony/Towns.cs:740; TownLots.cs:26 `Settle` | Para cada vizinha com lote vago calcula a altura do centro e desiste, porque o lugar não está carregado | A cada 2 s de jogo × 3 a 7 vilas, a partida inteira | Médio na média (0,6 a 1,0 ms), **engasgo** de 8 a 14 ms [medido; a causa é leitura minha] | Nada; carga do terreno | Perguntar primeiro se a coluna está carregada; altura guardada na vila | Só quando o lugar carrega | P (minutos) | Nenhum | C |
| E4 | C/FishFx.cs:156 `Look` | Procura rios e lagos e calcula o relevo de cada trecho e de cada peixe | A cada 1 s real, mesmo com a câmera parada. Perto de rio, dezenas de colunas (até 60 peixes) | **Alto como engasgo** perto de água; o valor real falta medir | A câmera andou uns 16 blocos | Refazer só quando muda de região; guardar por trecho de rio | Quando a câmera muda de região | P | Nenhum | C |
| E5 | C/SwampRenderSystem.cs:119 `Wisps`; C/ForestRenderSystem.cs, `Night` | Refaz a lista de flores de 81 × 81 colunas a cada 16 blocos de câmera. No pântano, toda coluna dentro dele passa pelo gerador. | À noite, com a câmera sobre o pântano ou a floresta | **Travada provável**: até 6 561 colunas num quadro. A repetição está no código; a duração falta medir | Nada | Usar uma varredura compilada, como a da grama (`GroundCoverScanJob`) | Por região, uma vez | P/M | Nenhum | S |
| E6 | V/Colony/AncientForestSystem.cs:587 `Guardians` | Mesma coluna, para achar onde o guardião mora | Todo quadro × 3 a 5 guardiões, até a floresta carregar pela primeira vez | **Alto** | Nada | Gravar a altura uma vez | Uma vez | P (minutos) | Nenhum | C |
| E7 | V/Colony/DiplomacySystem.cs:70, Towns.cs:411 `TownGate`, WarBands.cs:181 e 311, TownRaids.cs:376 | Altura do portão da vizinha | A cada 2 s; em guerra ou ataque, por soldado e por orc a cada quadro | Médio em paz, **alto** em guerra | Nada | Campo na vila, gravado na criação | Uma vez | P | Nenhum | C2 |
| E8 | V/Colony/WildFauna.cs:569 `EnsureLocalFauna`, 796 `Habitat` | Até 12 tentativas × 8 pontos de relevo; só depois confere se a região ainda tem bicho | A cada 4 s de jogo com menos de 10 presas | Médio a alto como engasgo | População da região | Conferir a população antes; guardar o habitat por célula | 1 tentativa por quadro | P | Baixo: muda o sorteio, a regra fica | C2 |
| E9 | V/Colony/TravelCarts.cs:172 `RefreshPace` | Tempo de cada passo da rota da carroça na linha principal, 3 colunas por célula, esperando todos os trabalhos do jogo | Na partida, na volta e a cada degrau aberto. Rota de 500 células = 1 500 colunas [conta] | **Alto em pico** | Edição na rota | Calcular no plano da viagem, que já tem as colunas; no degrau, só as células tocadas | Uma vez por rota | M | Baixo | C |
| E10 | V/Colony/Frost.cs:169, Government.cs:558; C/WindFx.cs:160 | Bioma por morador a cada hora, altura por risco de vento | Algumas por segundo | Baixo cada, soma com o resto | Nada | Mesma tabela | Uma vez por coluna | P com E1 | Nenhum | C |

### Grupo F. Orcs, regiões, viagem e vizinhos

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| F1 | V/Colony/Defense.cs:2073 `GoTo` | Falhou o caminho, procura de novo no quadro seguinte: `RepathAt` é gravado, mas o teste usa "ou". Chegou, também procura: para a 1 bloco e a tolerância é 0,85. | Todo quadro × 5 a 9 orcs do acampamento, sempre carregado | **Alto** na falha (até 9 000 nós por orc), médio na chegada | Alvo mudou, edição perto, prazo | Respeitar o prazo também na falha; aceitar 1 bloco como chegada | Alvo alcançável 1,5 s; sem caminho 3 a 5 s, ou outro alvo na hora se está em luta | P | Baixo | C (quantas vezes falha numa partida: medir) |
| F2 | V/Colony/Defense.cs:1997 `TakeBanner`; OutpostRaidOrcs.cs:326 | O mesmo, com várias buscas em sequência por tentativa | Todo quadro, com muro sem porta | **Alto** em ataque | Muro aberto, prazo | Respeitar o prazo | 3 s | P | **Muda a dureza dos muros** (seção 8) | C |
| F3 | V/Colony/Defense.cs:1432 `UpdateRaiders` | O corpo de combate inteiro roda porque os orcs do acampamento existem sempre | Todo quadro: 100 moradores + 5 a 9 orcs | Médio a alto, constante | Alguém perto de um orc | Sem morador a 30 blocos e sem ataque, só andar. A BASE-5 substitui o resto | Em luta todo quadro; à toa 5 a 10 por segundo | M | Médio: ordem dos golpes | C |
| F4 | V/Colony/OrcPatrols.cs:787 `Look`, 586 `Works`; Defense.cs:1167 | Visão da patrulha, lista de obras perto e estado do acampamento | Todo quadro, `Works` até com a patrulha em casa | Médio | Posições; obra nova; guerreiro ganho | `Look` alternado; `Works` só com patrulha fora | 4 por segundo; 1 por segundo no resto | P | Baixo | C2 |
| F5 | V/Colony/SwampSystem.cs:75 a 93 | Lista de moradores com duas perguntas de pântano por pessoa e aplicação do estado do pântano ao mapa | Todo quadro em mundo com pântano, sem ninguém lá | Médio | Alguém chega perto; o pântano muda | Olhar 1 por segundo se há gente a 45 blocos; aplicar por versão | 1 por segundo; com criatura e gente, todo quadro | P | Baixo: incluir surto e semente fora do pântano | C |
| F6 | V/Colony/AncientForestSystem.cs:52 a 76 | Mesma coisa na floresta | Todo quadro | Médio a baixo | Idem | Idem | 1 por segundo | P | Baixo | C |
| F7 | V/Colony/Travel.cs:955 `Start` | Copia todas as edições do mundo e a água guardada, par a par, para cada busca de rota, esperando todos os trabalhos | Por grupo que parte, por replanejamento e por prévia | **Alto em pico**, e cresce com a idade da vila | Edição do mundo | Uma cópia com versão, partilhada | Quando a versão muda | M | Baixo | C |
| F8 | V/Colony/CartSystem.cs:129 `Fetch` e `Crews`; Travel.cs:1969 `Edits` | Carroça ou obra sem rota: manda gente, falha, desfaz, manda de novo. Na obra, tira material do estoque e joga no chão a cada vez. | De 1 por segundo a 1 a cada 30 s enquanto durar | Médio, mais trabalho inútil dos aldeões | Edição entre os dois pontos | Conferir a rota antes; lembrar a falha; espera crescente | 30 a 60 s | P/M | Baixo, melhora o jogo | C2 |
| F9 | V/Colony/Travel.cs:1558 `Build`; Trails.cs:142 `Count` | `CompleteAllTrackedJobs` a cada quadro na escada (mesmo pronta) e 4 vezes por segundo de jogo nas trilhas; `Convert` percorre a tabela pisada duas vezes | Com viagem; com qualquer um andando | Médio: para os outros núcleos | Edição; passo novo | Esperar só a leitura de blocos; escada pronta guardada; trilhas incrementais | 1 por segundo real | P | Baixo | C2 |
| F10 | V/Colony/Pets.cs:1094 `Plan` | Caminho do mascote tentado de novo a cada segundo; todos no mesmo quadro | 1 por segundo × mascotes | Médio, pico com muitos | Dono mudou de lugar; edição | Lembrar a falha; espalhar por número | 1 s; falha 5 s | P | Nenhum | C2 |
| F11 | V/Colony/OrcPatrols.cs:540 `ChoosePoints`; Towns.cs:556 `ArrivalRoute` | Até 48 e até 8 buscas seguidas num quadro só | 2 por dia; a cada chegada | Engasgo possível | Não se aplica | Uma por quadro | Espalhar em 1 a 2 s | P | Baixo | C2 |
| F12 | V/Colony/WildFauna.cs:869 `UpdateAnimals` | Dois leitores, dicionário de ordens, espera imediata, regrava todos | Todo quadro | Médio | Não se aplica | Recolher no quadro seguinte; bicho sem gente perto em passo maior | Tabela da seção 3 | M | Médio | C2 |
| F13 | V/Colony/TownRaids.cs:256 e 378, WarBands.cs:313 | Cada orc e cada soldado varre todos para achar o mais perto | Todo quadro × 3 a 6, só na área carregada | Médio | Posições | Retrato por vila | Alvo 4 por segundo, passo todo quadro | P após D3 | Baixo | C2 |
| F14 | V/Colony/OutpostSystem.cs:112, CitySystem.cs:40 | Moradores de cada posto procurados e ordenados mais de uma vez por passo | A cada 0,5 a 1 s por posto | Baixo a médio com cidades | Mudança de casa | Lista por assentamento | Quando muda | P | Nenhum | C2 |
| F15 | V/Colony/WildFauna.cs:712 `Quarry`; SwampSystem.cs:561 `RiseSpot` | Cercado testado por inundação; 289 colunas para achar onde emergir, sem lembrar que não há | A cada 4 s à noite | Baixo a médio | Cerca ou portão; água | Guardar por cercado e por região | Quando muda | P | Nenhum | C2 |

### Grupo G. Desenho

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| G1 | C/ColonyRenderSystem.cs:220 `DrawMarks` | Refaz o contorno de tudo o que está marcado para cavar: 12 arestas por bloco, 4 consultas por aresta | **Todo quadro**, também em pausa e fora da tela. Até 4 000 blocos = 192 mil consultas [conta] | **Alto** com mina grande | Bloco cavado, ordem nova, corte de camada | Guardar as matrizes por versão da escavação | Quando muda | P | Nenhum | C |
| G2 | C/Vox/ObjectArtRenderSystem.cs:634 | Já sabido (B6). Novo: cada **cerca e tapete** cria uma consulta (43, 57) e a cerca compara o fim do nome em texto (63); `IndexFootprints` (470) monta um dicionário que `MechanicsState.Occupancy` já tem pronto; eixos e moinhos criam vetores (132); cofre cria consulta (741); cada porta percorre os 100 moradores (416). | Todo quadro × 1 000 peças, sem corte de tela | **Alto** | Peça posta, pronta, tirada, vizinha mudou | Lote por região refeito quando muda; lista "viva" só para porta, máquina e tampa | Parado: quando muda. Porta e máquina: todo quadro se visível | M | Baixo: seleção, corte e `ClipProbe` | C |
| G3 | C/VillagerModel.cs:282, 305, 662 | Já sabido (A4). Novo: `ByADoor` cria uma consulta por aldeão para saber se há porta perto. | Todo quadro × 100 | Alto, com lixo | Ofício, roupa, aparência; célula | Paleta e nomes guardados na pessoa; ocupação lida uma vez | Quando muda | P | Nenhum | C |
| G4 | C/Vox/FloraRenderSystem.cs:124, GroundCoverRenderSystem.cs:44 | Já sabido (A6): confere bloco, monta nome e matriz por planta | Todo quadro × milhares | **Alto** em mata | Bloco da região, fruta, corte | Lote por região; vento no shader | Quando muda | M | Baixo | C |
| G5 | C/ColonyRenderSystem.cs, `DrawField` | Matriz, vento e modelo de cada célula plantada | Todo quadro × 800 | Médio | Estágio da célula | Entra no mesmo lote de G4 | Quando muda | P após G4 | Nenhum | C |
| G6 | C/ColonyRenderSystem.cs, `DrawStockpile` e `DrawCrates`; VillagerModel.cs:734 `DrawHeap` | Recalcula a arrumação de cada pilha | Todo quadro × 750 vagas e itens no chão, sem limite de distância | Médio a alto | Quantidade da vaga | Guardar por vaga (item, quantidade) | Quando muda | P/M | Nenhum | C |
| G7 | C/CubeFx.cs:201 `Fire`, 236 `Smoke`; Ambience.cs:217 | Fogo e fumaça de toda fornalha, forno e chaminé, a qualquer distância | Todo quadro, alguns a dezenas de cubos cada | Baixo a médio | Não se aplica (é animação) | Só até uns 60 blocos e na tela | Todo quadro perto; nada longe | P | Visual: conferir o limite | C |
| G8 | V/SubchunkRenderSystem.cs, `Draw` | Já sabido (A3): uma chamada por pedaço, inclusive coberto pela névoa | Todo quadro × 2 a 4 mil [estimado na pesquisa] | **Alto** | Malha nova, câmera | Corte pela névoa e junção | Câmera | M | Baixo | C |
| G9 | C/SwampRenderSystem.cs:79 a 89 | Desce até 40 colunas bloco a bloco para achar o chão dos esporos | Todo quadro perto da mancha | Baixo a médio | A câmera andou 4 blocos | Guardar as 40 alturas | Quando muda | P | Nenhum | C |
| G10 | C/LavaRenderSystem.cs:43 a 61 | Um pedaço de lava mudou, percorre todas as células de lava | A cada passo da lava que muda algo | Médio em erupção | Pedaço | Lista por pedaço | 1 por segundo | P | Nenhum | C |

### Grupo H. Telas

Os relógios da interface são de tempo real: 2× e 3× não os multiplicam.

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| H1 | C/GameUI.cs:1333 e 1422 | A dica e o contador de FPS querem ser o último da tela. Cada um sai e entra de novo na árvore. | **Todo quadro**, mesmo escondidos | Médio a alto: suja a tela a partir da raiz | Não se aplica | Uma camada de cima com os dois | Nunca | P (minutos) | Nenhum | C |
| H2 | C/GameUI.TaskMarks.cs:50 a 119 | Reposiciona cada marca de corte, colheita e escavação por `left` e `top` e balança | Todo quadro, até 160 marcas de uns 13 elementos | **Alto** com mata marcada | Câmera, ordem | Um elemento por marca, `translate`; balanço no shader | Posição todo quadro; quem aparece, 4 por segundo | M | Nenhum | C |
| H3 | C/GameUI.TaskMarks.cs:117 | Com mais de 640 posições guardadas, esquece todas e procura cada árvore de novo, pela conta sem compilar | Todo quadro enquanto houver tantas ordens e poucas ao alcance da câmera | **Alto**, raro | Ordem sai da lista | Tirar só as que saíram | Quando muda | P | Nenhum | C |
| H4 | C/ToolController.cs:308, 346, 1333 a 1370, 1805 a 1850 | Refaz tudo sob o cursor: moradores, bichos, peças, árvore, obras. Raio na caixa de uma obra testa cada bloco dela. | Todo quadro, mesmo com o mouse parado | Médio; alto sobre obra grande | Mouse, câmera, mundo | Pular se nada mexeu; índice por célula | Mouse andando todo quadro; parado 10 por segundo. Clique na hora | M | Baixo | C2 |
| H5 | C/GameUI.cs:1623, Balloons.cs:100 | Já sabido. Projeta os 100 na tela embora só apareçam até dois nomes. | Todo quadro × 100 | Médio, com lixo | Câmera, posição | Só quem aparece; decisão de balão em fatias | Posição todo quadro; decisão 4 por segundo | M | Nenhum | C |
| H6 | `CreateEntityQuery` em C/GameUI*.cs e ToolController.cs | Consultas descartáveis | Perto de 50 por quadro com o mouse sobre o chão | Médio | Troca de mundo | Com D1 | Não se aplica | M | Baixo | C2 |
| H7 | C/Sounds.cs:90 a 128 | Última linha do diário vira texto a cada quadro; cada batida cria e destrói um objeto | Todo quadro; até 1,5 som por segundo por trabalhador perto | Médio, com lixo | Mensagem nova | Contador; fontes reaproveitadas; teto de sons | 5 por segundo | P | Baixo: som com muita gente muda um pouco | C2 |
| H8 | C/ToolController.cs:2046; V/Colony/RoadWorks.cs:268, 322, 373 | Replaneja rampa, ponte ou passadiço e espera todos os trabalhos do jogo | Todo quadro com a ferramenta na mão | **Alto** durante o uso | Célula sob o cursor | Guardar o plano por célula | Quando a célula muda | P | Nenhum | C2 |
| H9 | C/GameUI.Hud.cs:2023 e 763 `RenderWindow` | Já sabido. Estado de hoje: a rolagem ficou, e corpo, abas e rodapé ainda são refeitos. Moradores com 100 são uns 4 600 elementos. | A cada 1,2 s com janela aberta, também em pausa | **Alto como engasgo** | O conteúdo | Assinatura do conteúdo por janela; depois lista que só monta as linhas visíveis | Quando muda, no máximo 1 por segundo. Clique na hora | P, depois M | Baixo: teto de 5 s cobre dado esquecido | C |
| H10 | C/GameUI.Ficha.cs:834 `HouseOf`; House.cs:33 `BedsIn` | Para cada casa, percorre todas as peças até achar a cama da pessoa; duas vezes na aba Vida | A cada 1,2 s com a ficha. 50 casas × 1 000 peças [conta] | **Alto** | Dono da cama, casa pronta | Testar a cama contra a caixa de cada casa | 5 s ou quando muda | P | Nenhum | C |
| H11 | C/GameUI.Hud.cs:1660 a 1775 | Grade do mundo com um elemento por região e várias consultas por célula | A cada 1,2 s com o mapa aberto. 576 a 2 304 células | **Muito alto** com a aba aberta | Região explorada, posto, toca | Uma imagem, com marcadores por cima | Quando muda | M | Nenhum | C2 |
| H12 | C/GameUI.Outposts.cs:223 a 321, 467, 550; City.cs:59 | Lista de moradores do posto refeita por morador; requisitos da cidade duas vezes | A cada 1,2 s. Até 100 × 100 | **Alto** com cidade cheia | Chegada, saída | Uma lista por atualização | 3 a 5 s | M | Nenhum | C2 |
| H13 | C/GameUI.Hud.cs:1240, 1373 a 1479; Oficios.cs:41 | Por pedido, varre moradores e bancadas; monta a dica das 136 receitas | A cada 1,2 s | Médio a alto | Pedido, ofício | Uma passada só; dica ao passar o mouse | 2 s | M | Nenhum | C2 |
| H14 | C/GameUI.Town.cs:84, City.cs:267 e 292, Storage.cs:161 | Pontos da vila recalculados em três lugares; plantas relidas do **disco**; tipos de item reagrupados | A cada 1,2 s na aba | Médio; alto no caso do disco | Vila, planta salva | Usar o valor já gravado; lista em memória | 5 s | P | Nenhum | C2 |
| H15 | C/GameUI.Hud.cs:2034, 2050, 2130, 2237 | Contagem de gente, textos do relógio, quadro do selecionado e do candidato refeitos | A cada 0,4 s | Baixo a médio | Valor mudou | Trocar só valores | 1 a 2 por segundo; seleção na hora | P | Nenhum | C2 |
| H16 | C/ZoneMarks.cs:73, GameUI.cs:1586 | Copia as células de todo estoque e campo para ver que nada mudou | Todo quadro | Baixo | Área editada | Número de versão | Quando muda | P | Nenhum | C2 |
| H17 | C/Portraits.cs:19 | Primeira abertura de Moradores desenha até 100 retratos num quadro | Uma vez | O tamanho do tranco falta medir | Não se aplica | 1 ou 2 por quadro após carregar | Espalhar | P | Nenhum | S |
| H18 | `HearthPanel.asset` | Retratos de 96 px não cabem no limite de 64 do atlas, então cada rosto pode virar desenho separado | Com muitos rostos na tela | Falta medir as chamadas | Não se aplica | Subir o teto do atlas | Não se aplica | P | Nenhum | S |
| H19 | C/GameUI.cs:1429; V/Colony/StreamAnchors.cs:223 | Já sabido: o texto do F3 percorre os pedaços carregados | 2 por segundo, ligado de fábrica | Baixo a médio | Coluna carregada | Contador mantido | 1 por segundo | P | Nenhum | C2 |

### Grupo I. Mundo, pausa e contadores

| Nº | Onde | O que repete | Frequência e tamanho | Custo e por quê | O que invalida | Correção | Ritmo suficiente | Esf. | Risco no jogo | Sit. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| I1 | V/Colony/StreamAnchors.cs:255 a 326 | Um aldeão cruzou a divisa de 16 blocos e tudo é refeito: o quadrado de cada um dos 100, a câmera, e cada coluna possuída contra todas as âncoras. Já sabido em parte. | Com 50 pessoas andando, umas 9 vezes por segundo em 1× e 28 em 3× [conta]. Mais de mil colunas × 103 âncoras | Médio a alto, em picos | Âncora mudou de coluna | Contar âncoras por coluna e mexer só na diferença; só a câmera desenha, testar só ela | Aldeão 2 por segundo; câmera todo quadro | M | Baixo: chão carregado antes de o aldeão chegar | C |
| I2 | V/SubchunkRenderSystem.cs, `RebuildDirty` e `RebuildWater`; SubchunkStreamingSystem.cs:191 | Já sabido (A2): malha e geração esperadas no mesmo quadro, sem prioridade | Voando ou cavando | **Alto**: 9 a 10 ms por lote cheio [medido na análise] | Não se aplica | Recolher depois; ordem por distância | Tabela da seção 3 | M/G | Médio | C |
| I3 | V/WaterSimulationSystem.cs:139 | Já sabido (D1): passo da água na linha principal | 8 por segundo de jogo | Médio | Não se aplica | Agendar e recolher | 8 por segundo | M | Médio | C |
| I4 | `StockSystem`, `MechanicsSystem`, `TownSystem`, `TreeEntitySystem`, parte de `SwampSystem` e todo o desenho | Continuam trabalhando em pausa. Obras, aldeões, defesa, fauna e viagem já param. | Todo quadro parado | Médio | Ordem do jogador em pausa | Sair cedo com `dt` zero, menos o que responde a clique | Nada em pausa | P | Baixo: planejar em pausa precisa continuar aparecendo | C |
| I5 | V/Colony/TownRank.cs:538, Guides.cs:162, Encounters.cs:265, Milestones.cs:165 | Já sabido (D3 da análise): contam quadros, então rodam mais a 100 FPS e caem juntos a cada 180 | A cada 30, 60 e 90 quadros, também em pausa. O título da vila soma moradores, obras e peças | Baixo na média; Metas e Guias somam 1,6 a 2,8 ms no quadro em que rodam, com 100 aldeões [medido] | Obra, morador, peça | Tempo em vez de quadro, cada um com sua fase | 2 a 5 s | P | Nenhum | C |
| I6 | V/Colony/TreeEntities.cs:89 a 134 | Confere todas as árvores conhecidas e varre de novo regiões que não carregaram | A cada 0,5 s real, também em pausa. Cresce com o que se explora | Médio | Bloco de tronco editado, região carregada | Avisar pela edição; varrer quando a coluna carrega | 2 s, em fatias | P | Baixo | C |
| I7 | V/Colony/GameSave.cs:378; C/GameBootstrap.cs:563 | Já sabido (A7): salva, tira foto e comprime no mesmo quadro | Salvamento automático | **Engasgo** | Não se aplica | Retrato num instante, escrita depois; esperar a luta acabar, com prazo | Espalhar em 1 s | M | Médio: retrato coerente | C |

---

## 7. Grupos que se resolvem juntos

### 7.1 Retrato do quadro (D1 a D4; base para A7, A15, A16, B3, F3, F5, F6, F13, H5, J4)

Um sistema roda no começo do quadro e publica, para todos lerem:

- **Moradores**: entidade, número, posição, célula, ofício, casa, se viaja, caiu, foi levado, luta, dorme. Em lista, por número e numa grade.
- **Orcs e bichos** com posição e papel.
- **Mundo**: um leitor de blocos, o tempo, o clima, as regras de defesa, a entidade da colônia, o mapa por referência.

Quem muda estado no meio do quadro (queda, morte, captura) atualiza o retrato junto. Nos testes, uma conferência compara o retrato com a varredura antiga. A BASE-5 (3.13) prevê um índice espacial próprio para a luta: os dois devem ser **o mesmo**, para ninguém montar a grade duas vezes.

### 7.2 Índice de peças e estoque por lugar (C1, C3 a C6, A5, A6, A12, B4, B5, G2, H10)

Peças por tipo e por assentamento, com um número de versão por tipo. `MechanicsApi` já é a porta de colocar, mover e tirar; falta avisar "ficou pronta" e "quebrou". O estoque ganha vaga por célula e por item.

### 7.3 Tabela do relevo (grupo E, H3)

Uma tabela por mundo com altura, bioma e caverna por coluna, preenchida por um trabalho compilado que aceita uma ou muitas colunas. `TreeLookupJob` (Flora.cs:626) já faz isso para árvores e serve de modelo. Trocar as chamadas diretas de `TerrainGenerator.Column` fora da geração.

### 7.4 Fila com faixas (grupo A, F1, F2, F8, F10, F11, J1, J2, J6)

Seções 4 e 5. Orcs, mascotes e carroças usam a mesma memória de falhas.

### 7.5 Desenho por região (G2, G4, G5, G6, G8)

Um só mecanismo: região de 32 blocos, lista de matrizes por modelo, caixa própria para o corte, versão que sobe quando algo ali muda. Móveis, plantas, lavoura e pilhas entram como fornecedores.

### 7.6 Assinatura das janelas (H9 a H15)

Cada janela calcula um número barato dos dados que mostra. Igual ao anterior, não refaz.

### Remendar ou refazer?

| Parte | Recomendação | Por quê |
| --- | --- | --- |
| Desenho de peças, plantas, lavoura e pilhas | **Refazer** | Quatro sistemas com o mesmo defeito. Um mecanismo novo é menor que quatro remendos e não toca em regra de jogo. |
| Consultas e listas (retrato do quadro) | **Fazer novo** e migrar aos poucos | Cada sistema migra sozinho, com conferência nos testes. |
| Relevo consultado fora da geração | **Fazer novo** (pequeno) | Resolve dez itens com uma peça. |
| Combate | **Refazer, já decidido na BASE-5** | Até lá, só os prazos ignorados (F1, F2) e a prioridade de quem luta (J1, J2, J3, J6, J7). Mexer no resto agora seria trabalho jogado fora. |
| Decisão dos aldeões | **Remendar agora, refazer depois se a medida pedir** | A1, A4, A5, A7 e A8 são correções locais e atacam a maior parte do custo medido. O passo seguinte seria um quadro de serviços: obra, estoque e lavoura publicam o que há para fazer, e o aldeão escolhe numa lista curta. É um trabalho grande, com mais de 60 regras de prioridade para preservar. |
| Pântano, caverna, floresta, montanha, vulcão | **Remendar** | O mesmo portão ("há alguém perto?") em cada um, lendo o retrato. As criaturas deles migram na BASE-5. |
| Janelas | **Remendar**, com lista nova só em Moradores | A assinatura resolve quase todas. |
| Âncoras de carga | **Refazer** a conta, manter as regras | O cálculo por diferença é outro algoritmo, dentro do mesmo arquivo. |

---

## 8. Achados à parte, que são defeito ou decisão

1. **Muro cai rápido demais na mão do chefe orc, e a velocidade depende do FPS (F2).** *Resolvido em 30/12 pelo cerco novo (`Siege.cs`): o trabalho conta pelo tempo, não por chamada. Uma camada de pedra leva 84 s de um orc comum, 56 s do chefe, e 29 s com três trabalhando; madeira, 28 s, 19 s e 11 s. Sem caminho, a busca respeita o prazo (F1 também). O Felipe pediu meio-termo em 01/01; os números de hoje ficam.* O que era: `BreakIn` soma 3 segundos de trabalho por chamada, contando com uma chamada a cada 3 s. Sem caminho, ele é chamado a cada quadro. Corrigir o prazo deixa os muros bem mais resistentes do que hoje. **Pergunta para o Felipe:** qual dureza ele quer, dentro da regra de a vila nunca ficar invencível?
2. **Lutador de guarda demora até 2 s para ver o orc, e sem caminho volta ao serviço civil (J3, J6).** São atrasos por relógio, então dá para corrigir sem esperar a otimização.
3. **Os avisos do canto param depois de 40 mensagens.** *Consertado em 26/12.* O diário guarda 40 e `UpdateBulletins` (GameUI.Hud.cs) só vê novidade quando o tamanho cresce. Lido no código, falta ver em jogo.
4. **Previsão do tempo e linha de evento atrasam.** `_forecastTimer` (GameUI.Hud.cs:2078) e `_eventTimer` (GameUI.WorldEvents.cs:30) descontam o tempo de um quadro, mas são chamados a cada 0,4 s. A 100 FPS, "1 segundo" vira uns 40.
5. **A janela refeita apaga escolha em andamento** *Consertado em 26/12.*: a confirmação de excluir peça e a quantidade a comprar voltam ao começo em até 1,2 s. A assinatura (H9) alivia, e guardar a escolha fora da janela resolve.
6. **Obra sem rota joga material no chão em ciclo (F8).** *Consertado em 26/12.* Além do custo, os aldeões trabalham à toa.

---

## 9. Ordem sugerida

Casada com a ordem da análise (seção 3 de lá) e com a BASE-5. Cada linha é um lote, com medida antes e depois.

| Lote | O que entra | Na análise | Por que aqui |
| --- | --- | --- | --- |
| 0 | Medição: todos os sistemas no teste dos 100; um teste de carga com ataque; marcar no log de falhas quem pediu o caminho; cronometrar `TerrainGenerator.Column`; cena de desenho | Seção 5 | Diz o tamanho real dos grupos E, F, G e J, que hoje ninguém mede |
| 1 | Correções pequenas e separadas: A1, A5, A7, A8, A13, C1, E1, E2, E3, E4, E6, G1, H1, H3, H10, I5 | A1 e parte de A8 | Maior retorno por hora de trabalho. Podem ser feitas antes da fase de otimização |
| 2 | Quem luta primeiro: J1, J2, J3, J6, J7, e F1 e F2 (com a resposta do Felipe sobre os muros) | Novo | Decisão dele. Combinar F1 e F2 com a frente dos orcs, que está em `Defense.cs` |
| 3 | Tabela do relevo (o resto de E) e consultas guardadas (D1, D2, D4, H6) | Item 3 da pesquisa | Mecânico, espalha o ganho |
| 4 | Portões: F4 a F6, F8, F10, F11, I4 | Novo | Depende pouco do resto |
| 5 | Retrato do quadro e índice de peças (D3, C3 a C6, B4, J4) | B3 | Base dos dois lotes seguintes e do índice espacial da BASE-5 |
| 6 | Rodízio de necessidades (B1, B2, B3, B6) e fila com faixas completa (A2 a A4, A6, A9 a A12) | B1 e B2 | Usa a folga do Felipe |
| 7 | Desenho por região (G2 a G8), assinatura e marcas (H2, H4, H5, H9, H11 a H16) | A3, A4, A6, A8, B6 | Pode andar em paralelo com 5 e 6 |
| 8 | Picos: malha em segundo plano, âncoras, save, hora e dia, viagem (I1 a I3, I7, B7, B8, E9, F7, F9) | A2, A7, D1 | Mais delicado; entra com medida boa |
| 9 | Nova medida com 100 aldeões em 1× e 3×, com e sem ataque. Só então decidir passo fixo de simulação, quadro de serviços e IL2CPP | D2, B4 | O passo fixo fica mais fácil de aceitar com a folga nova, e pode dispensar parte do lote 6 |

F3, J5 e J8 ficam com as fases da BASE-5.

### Como medir cada grupo

| Grupo | Medida | Ferramenta que já existe | O que falta |
| --- | --- | --- | --- |
| A | Falhas e nós por quem pediu; pior decisão; espera de cada aldeão (mediana, 95%, máxima) | `Nav.FailureLog`, `VillagerSystem.SlowStepMs`, `AHundredVillagers` | Nome de quem pediu; relógio de espera |
| B | Tempo de `UpdateNeeds`; um dia de jogo comparado (comida, sono, mortes, tarefas) | Custos por sistema do teste | Marcador próprio e teste de igualdade |
| C | Tempo de obras, estoque e mecânica com 1 000 peças | Custos por sistema | Cena com vila pronta; o teste de hoje tem uma dúzia de peças |
| D | Consultas criadas por quadro; bytes de lixo por quadro | Profiler | Contador |
| E | Chamadas de `Column` por quadro e tempo de cada uma | Nenhuma | Contador e cronômetro |
| F | `LastMs` de pântano, floresta e caverna; pior quadro de viagem | `LastMs`, `WorstFrameMs` | Incluir no teste dos 100 |
| G | Tempo de cada sistema de desenho, lotes e lixo, com câmera parada sobre a vila pronta | `DrawCounts` | Cena M2 da análise, no executável |
| H | Tempo com cada janela aberta e com 160 marcas | Marcadores de `GameUI` para nomes, balões, marcas e HUD | Marcador em `RenderWindow` |
| I | Pior quadro voando, salvando e virando o dia | `StreamLoadTests`, `CityLoadTests` | Idade do pedaço visível |
| J | Quadros entre o evento (apanhou, orc à vista, alvo caiu) e a nova decisão, com 100 aldeões, 40 inimigos e três obras sem acesso | Nenhuma | O teste de carga pedido na BASE-5. Aceite: até 2 quadros em 99% |

Medir sempre em 1× (custo por quadro) e em 3× (custo por segundo de jogo), porque as duas famílias respondem a correções diferentes.

---

## 10. O que já está bom

- Caminhada e transporte em lote (fora de ataque), memória de falhas de `StartWalk`, viagem longa em segundo plano.
- Ordem de andar do jogador: aplicada antes do laço dos aldeões, sem passar pelo limite de busca.
- `TryHaul` guarda por decisão a resposta de vaga por item. É o modelo para A5.
- Frio: 1 vez por hora de jogo por pessoa, com a foto do quadro reaproveitada.
- Água, lava, crescimento, malha, geração e a procura de quedas d'água já são compiladas. A água parada dorme.
- Rebanho: 0,11 ms para 40 animais [medido].
- Governo, gargalos, feitos, mercado, frutas, comida estragada, abelhas e famílias: por segundo, hora ou dia, com saída cedo.
- Ataque ao acampamento, cativos, caídos e dragão dormindo: saem cedo.
- `Sight` (o que a vila vê) é feito uma vez por quadro e partilhado.
- Malhas de zona, retratos, sprites e sons: guardados. Tutorial, alertas e ícones do clima só refazem quando mudam.
- `Fauna.RatingOf`: corrigido em 25/12.
- Peças de aldeão desenhadas em lote com paleta em atlas: a ideia está certa, o defeito é só o que se refaz antes (G3).

---

## 11. O que não foi lido

A leitura seguiu o que roda por quadro ou por segundo. São 343 arquivos e 134 mil linhas fora dos testes, e o mapa cobre os pontos de entrada (`OnUpdate`, `Update`, `LateUpdate`) e as funções quentes que eles chamam. Ficaram de fora ou lidos só em parte:

- **Simulação**: `War.cs`, `NeighbourCaravans.cs`, `TownFolk.cs`, `Routes.cs`, `TravelRoutes.cs`, `TravelPlan.cs`, `TravelProbe.cs`; `Cities.cs`, `Outposts.cs`, `Envoys.cs`, `Journeys.cs`, `RoadWorks.cs`, `Government.cs`, `Druid.cs`, `DragonFury.cs`, `GuardWolves.cs`, `AncientForest.cs`, `Swamps.cs` e os eventos mundiais só nas partes por quadro ou segundo; dos arquivos `Villager*.cs`, boa parte das funções `Do...` de cada tarefa.
- **O ramo dos orcs em andamento**: só o que está em `feat/horizontes-h3` foi lido. As linhas de `Defense.cs` vão mudar.
- **Geração do mundo** (`TerrainGenerator`, `WorldMap`, `Karst`, `TreeShapes`, `WorldPlan`): só o necessário para saber quem chama.
- **Save** (`*Save.cs`): só a entrada.
- **Telas**: `GameUI.Submenus.cs`, `GameUI.Banner.cs`, `GameUI.Bench.cs`, `WorldGenMap.cs`, boa parte de `CozyTheme.cs` e `CozyGuia.cs`.
- **Shaders e configuração do URP**: cobertos pela análise, não reabertos.
- **Bancada de depuração** (`Colony/Debug`, `DebugTools`): fora do jogo.
