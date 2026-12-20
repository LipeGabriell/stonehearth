# Auditoria de Burst e DOTS

## O que foi medido

Teste no Unity 6000.7.0f1 em EditMode na cópia local. Cada ponto é a mediana de 13 amostras após três aquecimentos. As duas buscas usam os mesmos destinos alcançáveis e orçamento. O tempo indica a duração do lote inteiro.

| Rotas | A* sequencial em Burst | NavBatch em Jobs | Razão sequencial/lote |
| ---: | ---: | ---: | ---: |
| 1 | 0,674 ms | 0,726 ms | 0,93 |
| 16 | 10,454 ms | 2,186 ms | 4,78 |
| 64 | 44,791 ms | 7,985 ms | 5,61 |
| 128 | 84,953 ms | 15,568 ms | 5,46 |

Uma segunda execução confirmou a tendência. Com 128 rotas levou 76,50 ms na versão sequencial e 12,46 ms em lote. O sistema completo com 128 caminhantes em rotas prontas ainda levou 44,26 ms por atualização nessa segunda execução. Isso inclui necessidades e exploração. Os resultados são do editor e não permitem prever FPS na build.

Para repetir, rode os métodos explícitos `EstablishedWalkers_MedianUpdate` e `ReachableRoutes_NavFindPathVsNavBatch_Median` em `VillagerMovementTests`.

## O que mudou

- Patrulha isolada usa busca direta. Carregadores com pelo menos quatro pedidos compatíveis no quadro usam lotes de até 16. Caminhadas já iniciadas usam Jobs em grupos de 16 ou mais. Os limites são heurísticas e precisam de medição em cenários mistos.
- Estoques somam espaços no mesmo percurso que conta o conteúdo, com dois mapas de bits para filtros de materiais. A contagem paralela começa em 32 depósitos. Um aldeão consulta vaga uma vez por tipo de carga a cada decisão.
- Aldeões e animais de criação entram em grades espaciais separadas. Fauna, crescimento de plantações e rotas de carroça têm trabalhos paralelos. A ordem de entrega, reservas de carga, consequências sobre entidades e escrita de voxels continuam centralizadas.
- A interface e as ordens individuais permanecem na thread principal. O maior candidato restante é o A* das obras, que ainda procura pontos de trabalho em sequência. Antes de ampliar, verificar dependências de leitura de subchunks, esperas imediatas e avisos de alocação do editor.

## Avisos de memória a investigar

No encerramento de EditMode, o log de 80 testes sinalizou 56 alocações persistentes. Uma rodada anterior também emitiu um aviso de JobTempAlloc. O log sem pilhas não identifica o proprietário. Reproduzir com rastreamento de alocações nativas e medir a evolução ao carregar, sair da vila e abrir outro mundo. Conferir o ciclo de vida dos caches de navegação e dos mapas do mundo antes de atribuir a causa a um sistema.

## Diagnóstico inicial e critérios de verificação

| Prioridade | O que existe hoje | Próxima intervenção e critério |
| --- | --- | --- |
| P1 · Navegação de aldeões | O A* já roda em Burst. `StartWalk` ainda chama a busca de forma síncrona. O job novo avança caminhos existentes com lote mínimo de 16 e espera no mesmo método. Invasão desativa o lote e caça, quedas e outras transições têm execução serial. [Busca dos aldeões](Assets/Game/Voxels/Colony/VillagerSystem.cs#L456) · [Movimento e espera](Assets/Game/Voxels/Colony/VillagerSystem.cs#L590) · [Condições do lote](Assets/Game/Voxels/Colony/VillagerSystem.cs#L153) | Separar pedidos de rota e aplicação de resultados. Reusar `NavBatch` primeiro para deslocamentos civis com pouca disputa. Preservar filtros de conectividade, cache de falhas e recuperação de rota. Aceitar se cair o tempo da main thread com paridade entre rota imediata e em lote, inclusive caminho bloqueado durante a busca. |
| P1 · Estoque e transporte | Cada carregador que procura tarefa pode copiar e percorrer todos os itens do chão, consultando vagas. O estoque reprocessa recipientes e slots e consulta espaço por tipo de item encontrado no chão. [Seleção de carga](Assets/Game/Voxels/Colony/VillagerJobs.cs#L1706) · [Sincronização e capacidade](Assets/Game/Voxels/Colony/Stockpiles.cs#L179) | Indexar vagas por tipo e cargas por região com invalidação por mudança. Rodar classificação de candidatos em Jobs e confirmar reservas em ordem estável. Aceitar se cair o número de candidatos e consultas de capacidade sem perder itens nem duplicar reservas em concorrência. |
| P2 · Fauna e caça | Há um índice espacial de aldeões em `IJobEntity` e movimento/contatos em Burst. Alcance de lobos ainda pode varrer todo o rebanho por lobo. O caçador aldeão busca entidades de fauna na main thread. A aplicação dos contatos espera o job na mesma atualização. [Jobs e busca de presa](Assets/Game/Voxels/Colony/WildFauna.cs#L84) · [Agendamento](Assets/Game/Voxels/Colony/WildFauna.cs#L350) · [Caça dos aldeões](Assets/Game/Voxels/Colony/VillagerJobs.cs#L228) | Indexar fauna e rebanhos por região. Usar o índice para sugerir alvos, com desempate explícito e revalidação antes de reservar caça ou aplicar dano. Aceitar com retirada e ataque corretos, sem alvo morto ou descarregado, e com redução das varreduras por animal. |
| P2 · Patrulha e invasão | Patrulhas já submetem rotas ao `NavBatch`, com espera imediata. Visão por patrulha percorre aldeões em pé, o combate cruza invasores e defensores e invasores ainda buscam caminhos de forma síncrona. [Combate](Assets/Game/Voxels/Colony/Defense.cs#L725) · [Rotas e visão](Assets/Game/Voxels/Colony/Defense.cs#L1115) · [Rotas dos invasores](Assets/Game/Voxels/Colony/Defense.cs#L1206) | Reusar a partição espacial para visão e alcance, respeitando o instante em que as posições são publicadas. Agrupar rotas de perseguição e fuga quando a validade do pedido puder ser conferida. Aceitar com os mesmos gatilhos de incursão, captura, soltura, roubo e retirada em cenários controlados. |
| P3 · Obras e mecânica | Obra ativa com mão de obra dos aldeões confere o buffer de tarefas na atualização. Mecânica percorre peças em várias passagens e já condiciona a reconstrução de redes. [Obras](Assets/Game/Voxels/Construction/ConstructionSystem.cs#L73) · [Redes](Assets/Game/Voxels/Mechanics/MechanicsSystem.cs#L71) | Priorizar atualização por células e redes alteradas se os testes com obras e máquinas grandes apontarem custo relevante. Avaliar suporte e produção em Jobs antes de efetivar consumo, mudanças de rede e edições de voxels. Validar suporte perdido, desmontagem, estoques e potência. |
| P3 · Streaming e apresentação | Geração, malhas e varreduras de terreno já usam Burst/Jobs, com pontos explícitos de espera. A apresentação da colônia materializa listas de entidades separadamente. [Streaming](Assets/Game/Voxels/SubchunkStreamingSystem.cs#L175) · [Malhas](Assets/Game/Voxels/SubchunkRenderSystem.cs#L211) · [Apresentação](Assets/Game/Client/ColonyRenderSystem.cs#L143) | Medir picos de câmera, construção e carregamento em trilhas separadas. Se a espera de streaming dominar, distribuir o trabalho entre atualizações e consumir resultados no ponto necessário. Se for a apresentação, atacar coleta, visibilidade e envio de desenhos. |

## Ordem de implementação

1. **Medir a referência.** Rodar os cenários de estresse existentes com a mesma seed, velocidade e configuração em cada comparação. Incluir aldeões com caminhos estabelecidos, picos de replanejamento, milhares de itens e uma incursão com patrulhas, caça e streaming. Registrar tempo de simulação e apresentação, mediana e p95, espera por jobs, alocações, expansões A* e filas de pedidos. [Estresse](Assets/Game/Voxels/Tests/StressTests.cs#L185) · [Perfil de cena](Assets/Game/Voxels/Tests/PlayMode/CityPerformanceTests.cs#L175)
2. **Reduzir trabalho repetido e consolidar lotes.** Começar por estoque e pelos pedidos civis de rota. Medir o lote atual com população pequena e grande. `NavBatchJob` aloca estruturas de busca a cada pedido e reserva espaço de saída por rota. Medir custo e volume antes de decidir entre reutilizar memória, compactar saídas ou ajustar o limite. [Buffers e alocações do lote](Assets/Game/Voxels/Colony/NavBatch.cs#L39)
3. **Atrasar a espera até o consumo seguro.** Dividir coleta, cálculo e aplicação. A visão de voxels compartilha mapas de subchunks, ocupação e dados de terreno. Toda edição, descarga, alteração de ocupação ou reaproveitamento desses dados precisa respeitar o job de leitura. Usar dependências explícitas ou um snapshot cuja vida útil seja controlada. Ao aplicar o resultado, conferir entidade, tarefa e validade das células. [Dados compartilhados com Jobs](Assets/Game/Voxels/VoxelReader.cs#L18)
4. **Estender aos sistemas com efeitos disputados.** Aplicar o padrão de candidatos em paralelo e confirmação ordenada a transporte, caça, combate e obras. Preservar quem ganha uma reserva ou recebe crédito, a ordem de dano e captura e a contabilidade de itens. Manter caminho síncrono onde depender de decisão imediata e o perfil justificar.

## Verificação

- Usar a paridade de movimento individual e em lote, os testes de truncamento de rotas e o round-trip de invasão como base. Acrescentar casos com edição e descarga do terreno durante o cálculo, mudança de tarefa, dois agentes disputando o mesmo alvo e pausa de simulação. [Movimento](Assets/Game/Voxels/Tests/VillagerMovementTests.cs#L13) · [Navegação](Assets/Game/Voxels/Tests/VillagerTests.cs#L1934) · [Salvamento](Assets/Game/Voxels/Tests/GameSaveTests.cs#L354)
- Promover cada mudança quando a redução do custo na main thread for repetível no cenário-alvo, sem regressão material na vila pequena, no pico de streaming ou nas invariantes acima. As medições acima cobrem navegação e caminhada. Ainda falta o perfil da cidade em uma build de desenvolvimento.
