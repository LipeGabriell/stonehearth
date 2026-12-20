# Prompt para continuar o Aconchego

Claude, continue a implementação do meu jogo de vila voxel em Unity, em português brasileiro. Quero que você trabalhe no código, teste e faça commits locais pequenos quando compilar. Mantenha o PROGRESSO.md atualizado com o que está fazendo, o que já posso testar e o que falta. Não pare só no planejamento.

## Prioridades atualizadas

Felipe considerou as caravanas suficientes por enquanto. A revisão dos ofícios está com ele e o Fable. Pule esses dois blocos. A rega manual em estiagens já está no jogo e passou no teste de percurso. Veja PROGRESSO.md para a revisão de céu e água.

## Rotas no Horizonte 2

TownSystem prepara as rotas comerciais quando cria as cidades. O buffer OutpostRoad persiste entre entregas e no save. VoxelEditSystem avisa quais colunas mudaram. Preserve a validação de obstáculos e a retomada das emboscadas. Meça RouteSearches e SearchMilliseconds separadamente do tempo total de geração do mundo. Se o cálculo travar a simulação, investigue a espera por CartRouteJob em AdvanceCaravans.

## Antes de editar

Trabalhe em D:\Projetos\stonehearth, branch observada feat/vila-arvore-oficios-mapa. Confira a pasta, git status --short, git log -15 --oneline, git diff e git diff --cached. Este arquivo foi escrito durante o trabalho. Pode haver alterações posteriores ou incompletas. Compare com PROGRESSO.md e o código antes de retomar. Preserve trabalho local, stashes e Assets/_Recovery. Não reaplique o stash antigo que já teve código recuperado. A pasta vizinha stonehearth-build é uma cópia para builds. Não edite nela como fonte.

Leia os quatro documentos DIRECAO_DE_*.md em C:\Users\felip\Downloads como referência de design. Dê prioridade aos meus feedbacks mais recentes. Quero um sucessor espiritual original, com construção modular, aldeões que executam fisicamente as tarefas, interfaces diretas, escolhas relevantes e bom desempenho com vilas grandes. Aproveite ECS, Burst e jobs em lote onde houver custo escalável. Não aumente a oferta de recursos para mascarar gargalos.

## Estado da implementação · noite de 17/12

- O Claude já entregou d5f7d4c, com rotas comerciais em trechos, correção da faixa de ofícios e guarda defensivo. Capturas em Captures/H2.
- Defesa noturna e patrulhas vieram depois. O guarda acorda por ameaça próxima. A ronda é editada sobre o mapa com pontos de vigia, turnos e posturas. Confira Captures/H2/patrol-menu.png. Esc cancela a edição em curso. Para cada patrulha mantenha a atribuição individual e a persistência no save.
- O comércio já usa CartRouteJob, rende pagamento único e guarda a posição da carroça. A escolta dos postos, o comando de socorro e o combate junto à carroça já existem. Verifique PROGRESSO.md e os testes de terreno antes de alterar o roteamento. Nunca conclua que todas as entregas chegaram só porque o teste passou. Confira os totais impressos por TradeCart_ReachesTheNeighboursWhereTheWorldPutsThem.

## Prioridade atual — fechar o Horizonte 2

1. As caravanas visitantes agora têm escolta e socorro na ficha da cidade. Valide a apresentação em PlayMode, o desembarque e a escolta. A luta ainda usa RoadFight junto à carroça. Verifique o trajeto visual, o carregamento dos trechos, o custo de busca e a passagem por água. Preserve obstáculos construídos.
2. Aprofunde o combate móvel. O orc de RoadFight recebe e causa dano mas permanece junto à carga. Dê a ele aproximação, recuo e fuga no terreno, sem disparar uma invasão geral. Preserve o prazo, as perdas, a vida e a identidade dos envolvidos após recarregar.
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
