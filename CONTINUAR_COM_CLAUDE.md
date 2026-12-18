# Prompt para continuar o Aconchego

Claude, continue a implementação do meu jogo de vila voxel em Unity, em português brasileiro. Quero que você trabalhe no código, teste e faça commits locais pequenos quando compilar. Mantenha o PROGRESSO.md atualizado com o que está fazendo, o que já posso testar e o que falta. Não pare só no planejamento.

## Antes de editar

Trabalhe em D:\Projetos\stonehearth, branch observada feat/vila-arvore-oficios-mapa. Confira a pasta, git status --short, git log -15 --oneline, git diff e git diff --cached. Este arquivo foi escrito durante o trabalho. Pode haver alterações posteriores ou incompletas. Compare com PROGRESSO.md e o código antes de retomar. Preserve trabalho local, stashes e Assets/_Recovery. Não reaplique o stash antigo que já teve código recuperado. A pasta vizinha stonehearth-build é uma cópia para builds. Não edite nela como fonte.

Leia os quatro documentos DIRECAO_DE_*.md em C:\Users\felip\Downloads como referência de design. Dê prioridade aos meus feedbacks mais recentes. Quero um sucessor espiritual original, com construção modular, aldeões que executam fisicamente as tarefas, interfaces diretas, escolhas relevantes e bom desempenho com vilas grandes. Aproveite ECS, Burst e jobs em lote onde houver custo escalável. Não aumente a oferta de recursos para mascarar gargalos.

## Atualização mais recente

As entregas novas usam CartRouteJob, percorrem o terreno, aguardam caminho livre e só pagam no destino. A célula fica no save e a rota é recalculada ao carregar. Ver carroça fica em Vizinhos. Passaram 60 testes EditMode. Falta validação visual em jogo.

## Atualização mais recente

Carroças comerciais e de postos enfrentam um orc junto à carga na zona do acampamento. Enviar ajuda chama um combatente. Persistem vida do orc, posição e prazo. Testes de escolta, socorro, perda, paz, pagamento e save passaram em uma seleção de 62 EditMode. O orc está vinculado à carroça, sem perseguição independente. Falta PlayMode visual.

## Atualização mais recente

Defesa > Patrulhas permite uma rota por grupo com pontos em ordem e turnos Dia ou Noite por combatente. Clique de novo no ponto para apagar e no turno para desmarcar. Um ponto fixa a guarda. Testes de duas rotas e save passaram na seleção de 57 EditMode. Menu aberto em PlayMode e captura em Captures/H2/patrol-menu.png.

## Prioridade atual — fechar o Horizonte 2

1. Faça as caravanas comerciais existirem no mapa. Em Assets/Game/Voxels/Colony/Towns.cs, Trade.FulfilRequest já retira a carga e calcula DeliveryAt. TownSystem e SettleDelivery pagam uma vez no prazo. Hoje a viagem é simulada. Use Outposts.cs, OutpostSystem.cs, CartSurface, CartRouteJob e Client/OutpostRenderSystem.cs como referência para caminho e desenho da carroça. Verifique os limites do mapa e os trechos carregados. Trate destinos externos, rota bloqueada e retomada após carregar. Não teletransporte a carroça nem pague antes de chegar. Preserve saves anteriores e previna perda ou duplicação de carga e moedas.
2. Faça emboscadas físicas tanto nos postos quanto no comércio. Hoje a presença de escolta ou de ajuda próxima basta para repelir a ameaça do posto. Confira Defense.cs, RaidSystem, Raider, a lógica de escolta e os testes de OutpostTests. Os atacantes devem visar a carga, aparecer no terreno, enfrentar os defensores e poder ser derrotados sem disparar uma invasão da vila. Permita socorro, alerta com foco na carroça e perdas coerentes. Salve a viagem e o confronto. Evite duplicar inimigos ao recarregar.
3. Revise ofícios, receitas, promoções e estações. Separe ferramenta de promoção e bancada de produção. A fila ainda precisa refletir a bancada e o responsável de verdade. Preserve a devolução de ferramentas, a espada de madeira do carpinteiro para virar guarda, o upgrade de ferro do ferreiro e o trabalho básico de mineração e corte disponível por permissões individuais.
4. Cruze o restante do H2 com os documentos e os testes antes de marcar como fechado. Depois continue os horizontes seguintes. Também permanecem pendências de reforma de construções já executadas, fichas, animações, fauna, equilíbrio e desempenho. Não declare um horizonte pronto por ter feito apenas parte dele.

## Marcos verificados antes deste arquivo

- 44fd6ff e 3d1cb31 — modelos de portas e janelas e painel de construção em três grupos. Captura local em Captures/H1/construction.png.
- 0000a38 e cfa75be — encomenda da ferramenta pelo menu de promoção e ficha que encontra bancadas reservadas ou livres.
- 91b29f3 e 47599a7 — caminhos da vila e entregas comerciais temporizadas. O prazo do pedido vale para a saída.
- 31ff920 e 9aac734 — novos moradores chegam a pé pela direção do reino ou por uma rota sorteada. Mercadores já presentes mantêm a posição. Salvar no caminho preserva os passos restantes. Última seleção de testes EditMode passou em 47 de 47. Não foi recompilado o executável final nesta rodada.

## Validação

Confira ProjectSettings/ProjectVersion.txt. A versão usada foi Unity 6000.7.0f1. Use uma cópia de testes isolada com Assets, Packages e ProjectSettings atualizados, sem fechar o editor do Felipe. A cópia anterior ficava em %TEMP%\H1-review-b915cd385aa443a2936aaef292b0f315. Confira se ainda existe e se está livre. Para EditMode use -batchmode -nographics -projectPath, -runTests -testPlatform EditMode -testFilter, -testResults e -logFile com caminhos distintos por rodada. Para PlayMode com imagens use -force-d3d11 em vez de -nographics. Confira XML, erros de compilação e testes realmente executados. Houve aviso de alocações persistentes ao sair do Unity que ainda precisa ser investigado.

Inclua Hearth.Voxels.Tests.TownTests, OutpostTests, GameSaveTests e os testes de combate pertinentes com o namespace correto. Teste partida, viagem, bloqueio, socorro, derrota, pagamento único e save durante emboscada. Faça também PlayMode com captura para validar o que o jogador vê. Execute git diff --cached --check e faça commits apenas dos arquivos pertinentes. Informe quais testes passaram, limitações reais e se foi gerado um novo executável.
