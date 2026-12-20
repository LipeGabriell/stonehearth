# Acompanhamento do Aconchego

## Defesa · 18/12

Foco único até ficar boa de jogar. Regras e números em `MECANICAS.md`, seção 6. Só testes de regra; nada visto em jogo.

- [x] Porta e portão barram invasores e animais selvagens; invasores arrombam.
- [x] O que os orcs quebram fica quebrado até um aldeão consertar, depois do ataque.
- [x] Inimigos só aparecem à vista de um aldeão; vigia em torre vê mais longe.
- [x] Um alvo por combatente, com linha de visão e bônus de altura para arco.
- [x] Sem caminho, invasores derrubam muralha; cercar o estandarte só compra tempo.
- [x] Balista e catapulta operadas à mão, com alvo marcado, manejo aprendido e engenheiro que ensina.
- [x] Vida dos orcs e dano recalibrados para um guarda valer por dois orcs, não por seis.
- [x] Escada de mão sem limite de altura, construída de cima para baixo.
- [x] Peças quebradas com modelo próprio: porta (em cada desenho de folha), portão, cama, mesa e cadeira.
- [x] Porta com batente e folha à escolha (6 folhas, 4 batentes); a reforçada usa ferro e aguenta o dobro.
- [x] Cama, mesa, mesinha e cadeira em três níveis (tosco, comum, fino), com custo e beleza próprios.
- [x] Virote e pedra voam da máquina; o dano acontece na chegada, em quem estiver lá.

Detalhes anotados para depois (não bloqueiam): peça quebrada própria dos níveis tosco e fino e da mesinha; linha "Modelo" também na janela de colocar objetos; poses da equipe na máquina e orc arrombando; sons das máquinas; portão redesenhado. O que falta de grande no Horizonte 1 está especificado em `specs/`.

Roteiro de teste: cercar a vila com muralha e portão; arqueiro numa torre; balista com um operador; catapulta com dois, mirando a frente do portão; esperar o ataque do dia 2. Conferir se o orc para no portão, se a catapulta acerta ali, se o arqueiro não acerta através do muro, e se a porta fica quebrada até o conserto.

Falta: acampamento como lugar de verdade e "Expulsar orcs" físico; som e animação das máquinas; peça quebrada dos níveis tosco e fino e da mesinha (usam a do comum ou o contorno); baú, bancada e cerca quebráveis; avisos de texto respeitando a visão.

## Fechamento do Horizonte 2 · 18/12

Revisão completa em [REVISAO_DE_MECANICAS.md](REVISAO_DE_MECANICAS.md) e proposta em [ESPECIFICACOES_DE_MECANICAS.md](ESPECIFICACOES_DE_MECANICAS.md). Decisão: fechar o H2 no modelo atual e só depois começar a base comum.

- [x] Ficha mostra o XP na escala atual (200 e 600). Treino vai até um ponto antes de especialista. Aposentados dão bônus aos 24 ofícios. Histórico de preços descarta o fechamento mais antigo.
- [x] Carroça sem caminho volta sozinha após um dia, ou pelo botão **Chamar de volta** na vila vizinha. A carga fica junto ao estandarte, nada é pago e o pedido segue aberto até o prazo.
- [x] Ofícios: besteiro, oleiro e apicultor fundidos em arqueiro, artesão de pedra e fazendeiro. São 18 ofícios além do trabalhador.
- [x] Lenhador, minerador, besteiro, oleiro e apicultor removidos do código; espátula removida. Save na versão 2: saves anteriores não abrem.
- 94 de 94 testes EditMode no grupo `h2` do `testar.ps1`. Sem validação em jogo.
- O grupo novo `tudo` mostra quatro falhas que já existiam antes deste fechamento: flora dentro da rocha (FortyVillagers), caminhos longos em terreno real (2 de mais de 8 destinos), muda que rende 2 toras em vez de 3, e carrinho que leva 5 toras onde o teste espera 4.

Para testar: arqueiro com 600 XP e uma besta no estoque; artesão de pedra com 200 XP e forno de olaria; fazendeiro com 200 XP, colmeia e fumigador; bloquear o caminho de uma carroça e chamá-la de volta.

Adiado para depois da base: carroça voltar a exigir rampa e ponte (hoje é içada e usa balsa), fundeiro como arma de milícia, aldeão cair em emboscada, cidade satélite.

## Rios e cachoeiras

A queda usa uma superfície contínua por trecho, reflexos verticais e uma crista clara. Há uma ligação sobre degraus curtos entre quedas. Os rios refletem a cor do céu e têm ondulações menores. A captura local Captures/H2/waterfall.png mostra uma queda de 13 blocos. O teste PlayMode passou de novo após o ajuste da borda. Ainda se vê a mudança de largura onde a queda passa por um degrau.

## Céu de fantasia

Aumentei a resolução da pixel art do céu, com nuvens altas, aurora e lua com anéis. A iluminação acompanha o horário e a chuva. Capturas locais de PlayMode em Captures/H2, nos arquivos sky-day.png, sky-sunset.png, sky-moonrise.png e sky-night.png.

## Água no campo

Durante a seca ou uma estiagem que já reduz o crescimento, o fazendeiro vai à margem e volta para regar até 3 × 3 células do mesmo campo. A rega dura um dia de cultivo e fica no save. Plantas ao lado da água recebem irrigação automática. A ficha do campo mostra quantas estão sem água. Buscar água não reduz o volume do rio. A busca considera até 1.200 posições alcançáveis a partir do fazendeiro.

Unity EditMode — 67 testes passaram, incluindo o percurso até a margem e de volta, o crescimento com canais e a simulação da água.

## Caravanas visitantes

As cidades conhecidas enviam carroças pela estrada de volta com escolta. A ficha da cidade permite localizar os visitantes e enviar socorro. O mercador desembarca perto do estandarte e faz o trecho final a pé. A entrega da vila pode seguir na direção contrária ao mesmo tempo. A primeira rodada de 71 testes passou, incluindo o retorno do mesmo comerciante. Mais 59 testes passaram na seleção com socorro, perda de carga e save durante duas emboscadas simultâneas. Validação visual dos visitantes pendente.

## Rotas comerciais persistentes

Na criação das cidades, o jogo prepara o caminho do estandarte a cada vizinha. A estrada fica no save com a posição da carroça e as travessias de balsa. Cada nova entrega reutiliza o trajeto. Obras que bloqueiam a passagem preservam o trecho anterior ao obstáculo. A carroça também verifica o próximo passo enquanto anda.

Unity EditMode — 71 testes passaram. As oito entregas chegaram em quatro mapas. No cenário de obra, uma edição distante não gerou busca, a parede gerou uma e a segunda entrega reutilizou o desvio. No mapa grande, as cinco buscas para três vizinhas somaram 308,7 ms no editor.

Teste manual sugerido — mande duas entregas ao mesmo destino e erga uma parede alta atravessando o caminho entre elas. Confira o desvio e salve durante a segunda viagem. Ao carregar, confira se a carroça continua de onde parou.

O cálculo usa jobs em paralelo por destino, com espera no mesmo quadro. Caminhos longos podem exigir mais de uma busca. Ainda falta medir o custo em uma build com a vila em atividade.

## Travessias comerciais

A balsa atende rios naturais, com custo de rota superior ao caminho por terra. As 8 carroças em 4 mundos chegaram. O teste agora exige a chegada de todas elas. Validação visual da balsa ainda pendente.

## Guincho comercial · 17/12

A carroça comercial usa um guincho em paredões naturais de até 13 blocos, com tempo proporcional à altura. Construções e postos mantêm o limite anterior. Resultado de terreno em quatro mundos passou de 0 para 7 de 8 chegadas. As 71 verificações EditMode passaram. O guincho ainda precisa de conferência visual.

## Rondas diretamente no mapa · 17/12

Defesa → Patrulhas. Clique no chão para traçar, clique em um ponto para alternar vigia e use Mover pontos para reposicionar. Clique ou arraste guardas livres para a ficha. Os turnos são Dia, Noite ou Sempre. Enter confirma e Esc cancela. PlayMode conferiu a abertura do painel e o cancelamento. [Captura com quatro pontos](Captures/H2/patrol-menu.png).

## Patrulhas e defesa noturna

Defesa > Patrulhas permite uma rota por grupo com pontos em ordem e turnos Dia ou Noite por combatente. Clique num ponto para alternar a parada de vigia. Clique no retrato da ficha para liberar o guarda. Um ponto fixa a guarda. Testes de duas rotas e save passaram na seleção de 57 EditMode. Menu aberto em PlayMode e captura em Captures/H2/patrol-menu.png.

## Rodada de 17/12 à noite · para testar

- **Ofícios** · o botão da barra voltou a abrir a faixa com um ladrilho por ofício (o painel era montado e nunca ia para a tela). Clicar num ofício abre as receitas dele. Conferido em jogo: [faixa](Captures/H2/trades-menu.png) e [receitas](Captures/H2/trades-carpenter.png).
- **Fila de pedidos** · cada pedido mostra a bancada e quem faz, com "bancada própria", "bancada livre" ou "sem bancada", ou então "aguarda carpinteiro" / "sem carpinteiro". Compila e os testes passam. Falta captura dessa aba.
- **Guarda defensivo** · na postura Defensiva o guarda ignorava qualquer orc a mais de 14 blocos do ponto de reunião, mesmo batendo em morador. Agora vai até o orc que estiver a até 9 blocos de qualquer morador, ou que esteja levando alguém ou carga. Orc longe de todos continua sem perseguição.
- **Carroça comercial** · a rota era pedida de uma vez só e a busca não alcançava cidades a um terço do mundo: nos 4 mundos testados a carroça nunca saía do estandarte. Agora viaja em trechos até o ponto mais próximo que encontra e pede o trecho seguinte dali. O prazo mostrado acompanha a estrada real, também depois de carregar.
- **Emboscada** · orc a dois blocos da carroça, e o socorro para ao lado dele. Antes os três ficavam um dentro do outro. Capturas: [estrada](Captures/H2/caravan-road.png), [emboscada](Captures/H2/caravan-ambush.png), [luta](Captures/H2/caravan-fight.png), [painel](Captures/H2/caravan-ambush-panel.png).
- **Testes** · EditMode 44 de 44 (postos, cidades, save, ordens diretas, bancadas, regiões) e depois 32 de 32 (defesa, postos, save). PlayMode 3 de 3 (Ofícios, caravana com emboscada e socorro, oficina). Sem erro de Burst nos logs. Não foi gerado executável novo.

### Decisão pendente · carroça no terreno natural

Mesmo em trechos, 0 de 8 carroças chegaram ao vizinho em 4 mundos (pequeno, dois médios, grande). A carroça sobe 1 voxel e o relevo natural tem degraus de 2, então ela para no primeiro degrau e espera, com a carga inteira e sem pagar. "Ver carroça" mostra onde. Hoje uma entrega só chega se o jogador abrir rampa ou estrada até lá, a 150–300 blocos.

### Patrulhas · referência anterior

Três versões da tela no artefato "Aconchego — patrulhas": https://claude.ai/artifact/YTHtdYbidpz3crLkwT5s2v. A versão sobre o mapa foi implementada depois desta rodada.

### Ainda falta no Horizonte 2

- Conferir visualmente as caravanas visitantes. Revisão de ofícios reservada ao Felipe e ao Fable.
- Orc da emboscada como inimigo de verdade (hoje é um orc preso à carroça, sem perseguir nem fugir). Fica no chão da carroça, pode flutuar em encosta.
- Auditoria dos ofícios (engenheiro, curtidor logístico, grupos de expedição, milícia).
- Modelo da carroça ainda é de caixas simples, sem animal nem condutor.

## Emboscadas

Carroças comerciais e de postos enfrentam um orc junto à carga na zona do acampamento. Enviar ajuda chama um combatente. Persistem vida do orc, posição e prazo. Testes de escolta, socorro, perda, paz, pagamento e save passaram em uma seleção de 62 EditMode. O orc está vinculado à carroça, sem perseguição independente. Falta PlayMode visual.

## Caravanas físicas

As entregas novas usam CartRouteJob, percorrem o terreno, aguardam caminho livre e só pagam no destino. A célula fica no save e a rota é recalculada ao carregar. Ver carroça fica em Vizinhos. Passaram 60 testes EditMode. Falta validação visual em jogo.

## Chegada à vila · 17/12

- Moradores e a carpinteira visitante entram a pé. Mercadores presentes continuam na mesma posição. Sem entrada, o pedido permanece disponível até o prazo. A ficha indica a cidade de origem quando conhecida. Salvar no caminho preserva os passos restantes. A rodada final passou em 47 de 47 testes EditMode.

## Horizonte 2 · entregas a vizinhos

- A carga sai uma vez, o tempo depende da distância e o pagamento ocorre na chegada. Prazo persistente, 45 testes EditMode passaram. Viagem ainda simulada, sem carroça física nem emboscada.

## Caminhos da vila · 17/12

- Comércio oferece contrato e visita antecipada quando há vizinho disponível, com 25% a mais nos novos pedidos. Ofício acelera fabricação e Aconchego acelera descanso em 20%. EditMode passou em 44 de 44 testes.

## Ficha de ofício · 17/12

- Mostra cada tipo de oficina da profissão e abre a pessoal ou livre existente. EditMode passou em 32 de 32 testes.

## Promoções · 17/12

- Encomenda direta da ferramenta na árvore, sem repetir pedido ativo. Removida a procura de bancada na promoção. EditMode passou em 32 de 32 testes.

## Painel de construção · 17/12

- Decoração, estrutura e opções lado a lado. Teste PlayMode em 1600×900 com projeto, movimento, rotação e desfazer. Captura em Captures/H1/construction.png.

## Portas e janelas · 17/12

- Três modelos de cada peça. O save mantém o modelo na planta e na instalação. Unity EditMode passou em 29 de 29 testes, incluindo a instalação da janela de pedra.

## Guarda · 17/12

- Espada de madeira do carpinteiro para assumir o ofício. A de ferro do ferreiro aumenta o dano base de 3 para 4,5. Trocar de arma ou deixar o ofício devolve a arma anterior. Unity EditMode passou em 28 de 28 testes.

## Fila de testes do Felipe · 17/12

Antes de avançar nos sistemas maiores dos horizontes, acompanhar aqui os problemas relatados em partida.

- [x] Controle direto pela ficha em “Ir até…”. Um combatente próximo socorre a carroça. A ordem respeita o acesso e preserva sono, refeições, atendimento, comércio na barraca e fabricação em andamento. Passaram 13 testes de deslocamento e postos.
- [x] Construção · melhorar material e faces do projeto, eliminar cintilação no chão, aplicar V antes e durante a obra, conferir espaço de móveis desenhados e limpar a marcação sob objetos e zonas.
- [x] Primeiro ataque adiado para o dia 2, com pausa e aviso de chegada. Só o chefe pode tomar o estandarte e causar a derrota.
- [x] Organizar pilhas nos estoques e baús preserva custo e deterioração. Toras, pedra e minério vão em lotes de até cinco, ou oito com carrinho. Cada viagem pode incluir mais dois tipos de material próximo, até cinco de cada, respeitando os filtros de estoque. Extras não incluem perecíveis, ferramentas ou móveis. Interromper a viagem ou salvar deixa os extras no chão aos pés do morador. Passaram 16 testes.
- [x] Prioridades · Coleta → Priorizar por área, obras, instalação, produção e socorro. Troca o trabalho comum quando há tarefa urgente viável e mãos livres. Preserva as reservas se não houver substituição. 12 testes passaram, incluindo troca de pilha e salvamento.
- [x] Móveis de projeto já entram na fila de produção ao confirmar a casa. Verificação de paredes, portas, janelas e peças vizinhas. Passaram 35 testes de obras e produção.
- [x] Mais 17 receitas de móveis, decoração e oficinas. A primeira bancada vem no estoque. Se faltar, o carpinteiro pode montá-la com uma tora. Testados kit, reposição e fabricação com instalação de uma única lamparina. Passaram 20 testes.
- [x] Mineração · chance base dos veios reduzida em 40%, veios menores e uma unidade a cada quatro blocos de minério. Em duas sementes de teste, minério ocupou 0,90% e 0,62% da rocha.
- [x] Lobos recuam entre mordidas. Moradores reagem com coragem a partir de 50 ou tentam fugir. Um aviso vermelho pausa a simulação no início da agressão. Em PlayMode o cartão ficou dentro das bordas, pausou a partida e retomou a velocidade anterior após “Defender-se”. Essa ação reduz o dano pela metade durante 10 segundos. Ainda falta avaliar o ritmo em partida longa.
- [x] Horizonte 2 retomado pela domesticação de lobos.

## Horizonte 2 · Lobos de guarda

- Um caçador ou pastor especialista leva uma carne ao lobo marcado. Compaixão reduz o tempo de domesticação. A vigilância usa a grade espacial do job Burst da fauna. O lobo protege ovelhas e galinhas num raio de oito blocos.
- O destino inicial é o pasto mais próximo ou o ponto de domesticação. Use “Mudar área de guarda” na ficha do lobo. O jogo verifica o caminho antes de trocar o destino.
- 32 testes em EditMode passaram, incluindo as duas profissões, defesa do rebanho e restauração do lobo e da prioridade de coleta após carregar o jogo.

## Horizonte 2 · Transporte dos postos

- Na equipe do posto, escolha um combatente para escoltar a carroça enquanto ela estiver na vila. Ele acompanha a carga e deixa de extrair minério durante a viagem.
- Ao passar perto de um acampamento orc ativo sem escolta, a carroça carregada espera uma hora do jogo por socorro. Um combatente a até 10 blocos protege a carga. Sem ajuda, os orcs levam metade, arredondada para cima. O posto sitiado ainda precisa ser liberado.
- A escolta, o prazo e as perdas ficam no save. Passaram 17 testes de postos e salvamento. Ainda faltam as caravanas comerciais entre reinos e o combate físico nas emboscadas.

## Editor de construção

- Ctrl+Z e Desfazer recuperam até 32 alterações em projetos. Confirmar ou descartar encerra o histórico. Validação no Unity com 28 testes de construção e mecânica.
- Pisos seguem a altura do primeiro bloco. Os construtores limpam terreno natural no espaço livre, substituem solo no lugar das peças e preenchem desníveis. As estradas continuam seguindo o relevo. Passaram 32 testes no Unity.
- Clique na planta em modo Selecionar. Cada seta move um bloco no eixo indicado. Os botões dourados giram 90° para cada lado. A ficha lateral repete os comandos. Só funciona antes de confirmar a obra.
- Ao mover, o jogo recalcula fundações, preserva a orientação relativa de paredes, aberturas e móveis e rejeita destinos sem apoio ou ocupados por outra obra.
- Passaram 42 testes de construção, mecânica, aldeões, cômodos e salvamento em EditMode. Em PlayMode, o teste abriu a ficha, acionou Y+, girou, desfez com Ctrl+Z e fechou a ficha.
- Ainda falta avaliar em partida longa casas com paredes compartilhadas, encostas profundas e rotas de acesso. As setas sobre a planta aceitam clique e arraste contínuo com encaixe por bloco. Solte para confirmar, Esc para cancelar e Ctrl+Z para desfazer o deslocamento inteiro.

## Ameaça e mineração

- O primeiro ataque sai de um acampamento ativo no dia 2, com um orc. Horário alvo de 18h no Normal e 12h no Desafiador, com pelo menos 6 h de aviso. Avisos ativos de saves antigos mantêm o prazo. O modo Pacífico não gera o ataque. Os seguintes voltam a responder a avistamentos. Com estoque vazio, os orcs avançam até o estandarte antes de recuar.
- A mineração testa mais pontos de trabalho por camada. Andaimes podem ligar patamares intermediários e uma base inacessível volta a ser considerada quando o terreno pode ter mudado.
- 11 testes de ataque, mineração, construção e save passaram no Unity. Depois, 9 testes confirmaram o ataque com estoque cheio ou vazio e a persistência do estado de defesa.

## Custo das obras e troca de ofício

- Uma unidade de material cobre 24 blocos estruturais. A tarifa anterior cobria 4. Móveis, bancadas e toras de andaime contabilizam seus custos próprios.
- O morador devolve a ferramenta antiga ao estoque ao trocar de ofício ou voltar a ser trabalhador. Equipamentos de trabalho de ferro continuam com o morador.
- 35 testes passaram no Unity. Foram validados o abrigo, a cabana, a compra e devolução de materiais estruturais, o andaime entre patamares e a devolução da ferramenta.

## Feedback da partida de 17/12

- [x] Reduzir provisões, madeira, pedra, colheitas e porções por receita. Persistir as frações de mineração.
- [x] Abrir a árvore de receitas pelos Ofícios e pela ferramenta de promoção na ficha. Mostrar estoque, componentes, estação e profissão.
- [x] Aceitar pedidos incompletos, editar a quantidade dos lotes e voltar a um lote ao trocar de receita.
- [x] Quantidade digitável por item no comércio com o comerciante visitante.
- [x] Cortar árvores em massa sem depender da altura inicial da seleção.
- [x] Mostrar a caixa de ocupação no posicionamento. A grade extra foi removida após teste em partida.
- [x] Abrir as receitas da bancada ou da fornalha com um clique.
- [x] Área recorrente de caça para cervos e coelhos, com alvos destacados ao usar a ferramenta. A área é salva e pode ser substituída ou removida.
- [x] Caça e pasto · cervos e coelhos fogem de moradores próximos. Lobos podem ser domesticados.
- [x] Escadas com degraus e andaimes com tábuas e pilares no mesh do terreno. Clique na escada para solicitar desmontagem vertical. Passaram os testes de geometria, acesso e desmontagem.
- [x] Fichas de objetos e bancadas com Mover, Guardar para peças de estoque e Excluir com confirmação. Recipientes cheios preservam os itens ao mudar de posição e precisam ser esvaziados para remoção. Passaram 10 testes em EditMode.
- [x] Manter o objetivo do primeiro abrigo no tutorial até a casa ficar pronta.
- [x] Fazer o calendário correr 2× e dar à Defesa um atalho para localizar o acampamento orc assim que ele aparecer.
- [x] Platôs amplos como padrão de mundos novos, com opção Natural. Em três sementes de 512 × 512, 4.543 amostras secas e planas de 16 × 16 contra 2.156 no Natural. A amostragem usa janelas sobrepostas antes de considerar árvores. Passaram 48 testes com construção, terreno, cavernas e fundição.
- [x] Objetivo de mapear a fronteira. Em PlayMode com 7 moradores, a vila instalou a fornalha e produziu ferro. Média de 50,9 FPS em 1080p a 1× por 10 s no editor, p95 de 26,3 ms. Ainda falta avaliar a versão distribuída.
- [x] 13 pontos distribuídos entre os três atributos, máximo de 6 por atributo. Removido limite de sete tarefas na fila individual. 58 testes passaram.
- [x] Seleção por bloco nas plantas manuais, material da parede, altura de 4 a 12 e alteração de telhado antes da confirmação. Em cômodos fechados a altura é conjunta. A janela usa a altura do clique dentro da parede. Removidos os atalhos Cômodo e Sobrado. 54 testes em EditMode.
- [x] Caça manual de lobo selvagem fora da domesticação. O artesão de pedra pode assumir o ofício sem bancada.
- [ ] Modelos de portas e janelas, mesa 1×1, paletas de construção e ficha dos moradores.
- [x] Bancadas pessoais e submenu por ofício, mesa 1×1 usando a peça de mesa, artesão de pedra monta a primeira bancada com uma pedra. 22 testes passaram.
- [ ] Especialização do acampamento, paleta de construção em três grupos e variações de esquadrias.

## No projeto Unity · depois do último executável

- Escassez e construção · 52 testes passaram em EditMode antes das mudanças no calendário. Após o calendário e os atalhos, 46 passaram em outro recorte.
- Caça e salvamento · 11 testes passaram em EditMode, incluindo caçar em zona e recuperar a área após carregar.
- Oficina e zonas · 2 testes passaram em PlayMode na versão final do lote. O teste da oficina percorre a árvore, abre o ofício e enfileira um item com requisito pendente.
- Desempenho · 12 aldeões, 1,29 ms em média no sistema de aldeões e 3 atualizações acima de 16 ms no cenário de EditMode. O FPS da partida precisa de medição renderizada.

- [x] `b802498` · Pausar mantém o progresso e protege a obra ao descartar plantas. A ficha mostra estoque e custo quando falta material. 35 testes passaram em EditMode.
- [x] `1ebf1de` · Setas ao lado do retrato percorrem os moradores em ordem alfabética. Avançar e voltar passaram em PlayMode. Captura conferida em 1600 × 900.
- [x] Cora chega a partir das 9h do primeiro dia com 3 toras ou 3 pães. No segundo dia, a partir das 9h, pede 3 toras do estoque por 12 moedas. Dá para recusar sem penalidade.

## Disponível para testar

**Windows · 17/12/2026** — [Aconchego.exe](Builds/TesteConstrucao/Aconchego.exe) na máquina local. Perfil Final, 113 MB, código do commit `188c607`. Mantenha os arquivos vizinhos ao executável. A build não está no Git. A inicialização em segundo plano permaneceu ativa por 18 segundos sem exceção no log. Falta uma partida manual completa.


**1d29720** · 59 testes em EditMode passaram na cópia isolada do projeto.

- [x] Piso, paredes e cobertura conectados no mesmo projeto. Quinas compartilhadas contam uma vez.
- [x] Construtor busca material, anda até o alvo e trabalha dentro do alcance. Sem ele a obra espera.
- [x] Mirar no alto das paredes planejadas. Clique para cobrir o retângulo ou arraste para definir outra área.
- [x] Fichas, caça, orcs, fauna, estoque, primeiros lotes Burst, postos e progressão regional integrados.

**188c607** · 80 testes de EditMode passaram. Na interface, seis cenários foram capturados em PlayMode. Depois de corrigir sobreposições, os três cenários repetidos também passaram. A cópia de testes fica separada do editor de trabalho.

- [x] Menu de construção sem avisos cobrindo os botões. Conferido em captura de 1600 × 900.
- [x] Reconhecer o cômodo desenhado à mão e preservar portas e janelas no save.
- [x] Guiar o começo da partida com atalhos opcionais e premiar a primeira colheita real.

## Evidências locais

- [Menu de construção](Captures/H1/build-menu.png)
- [Ficha sem caçador](Captures/H1/game-deer.png) e [com caçador](Captures/H1/game-hunt.png)
- [Modelos articulados](Captures/H1/animals-assembled.png)
- [Mapa da vila](Captures/H1/neighbors-map-contact.png)

## Em validação

- [x] Gerar executável em uma pasta separada e verificar inicialização.
- [ ] Investigar o aviso do Unity sobre alocações persistentes ao encerrar o editor de testes.

## Como repetir a verificação

Abra o PowerShell na pasta do jogo. Cada rodada usa uma cópia nova em Temp. O script imprime a pasta onde ficam log, relatório XML e capturas. As cópias podem ocupar bastante espaço por causa da Library do Unity.

```powershell
.\Tools\build\testar.ps1 -Grupo construcao
.\Tools\build\testar.ps1 -Grupo interface
.\Tools\build\testar.ps1 -Grupo desempenho
```

Use `-Listar` para conferir os filtros sem abrir o Unity. A rodada de 80 testes incluiu cenários extras de caça, cidades, regiões, postos, agricultura e sociedade.

## Próximas etapas

1. Jogar os dois primeiros dias até a primeira casa. Conferir se o jogador entende quando faltam materiais, acesso ou mão de obra. Testar uma casa irregular, duas casas geminadas, expansão de uma obra concluída e controles em telas menores.
2. Revisar as demais telas, começando pelos avisos e ações desabilitadas. Medir construção, busca de materiais e rotas simultâneas na cidade grande.
3. Completar o ciclo de caravanas e os eventos territoriais. Revisar governo e gargalos de produção antes de ampliar as regiões fantásticas.

## Escopo dos horizontes

| Horizonte | Já integrado | Pendente |
| --- | --- | --- |
| 1 | Caça, peles, predadores, patrulhas, acampamento, estandarte, ferramentas de ferro | Mais rotas em lote, rotinas e animações do acampamento, modelos finais da fauna e testes de equilíbrio |
| 2 | Postos, entregas, relevo para carroças, vizinhos, seca, doença no rebanho, escoltas dos postos e lobos de guarda | Caravanas comerciais entre reinos, combate nas emboscadas e revisão completa dos ofícios |
| 3 | Linhagens, méritos, governo e Centro Regional | Gestão de gargalos e visualização política completa |
| 4 | Exploração de cavernas, cultivo e encosta gelada | Floresta, pântano, ruínas, vulcão, dragão e eventos mundiais |

Ver [como jogar](COMO-JOGAR.md), [revisão das decisões](DIRECAO_DE_ALINHAMENTO.md) e [medições do Unity](AUDITORIA_DOTS.md).
