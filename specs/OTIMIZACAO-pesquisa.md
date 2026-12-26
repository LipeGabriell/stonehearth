# Otimização: plano técnico para 100 aldeões a 100 FPS

Pesquisa de 22/12, feita sobre o ramo `feat/horizontes-h3` (commit `01cfecd`). Não mexe em código. É o plano para a fase de otimização, que começa quando as implementações fecharem.

**Meta:** 100 aldeões a 100 FPS (10 ms por quadro), sem perder mecânica e sem picos.
**Piso que não pode falhar:** 40 aldeões a 60 FPS (16,7 ms).

Convenção usada em todo o texto:

- **[medido]**: número que já existe, com a origem.
- **[código]**: lido no código, com arquivo e função.
- **[estimado]**: projeção minha ou número da literatura, com link. Toda faixa de ganho deste documento é estimativa até ser medida no jogo.

---

## 1. Resumo

### O diagnóstico em quatro frases

1. **A simulação roda uma vez por quadro desenhado, com passo variável** [código: `ColonyClock.DeltaTime` em `Construction/Colony.cs`; o jogo deixa `FixedDeltaTime = 0`; só os testes fixam 1/30]. A 100 FPS ela roda 100 vezes por segundo. O custo da simulação cresce junto com o FPS, e os testes medem um regime (30 Hz) que o jogo não usa.
2. **Quase toda a simulação é código gerenciado na thread principal, entidade por entidade, via `EntityManager`** [código]. São 2.056 chamadas `GetComponentData<>` em `Voxels/Colony`, 588 mudanças estruturais diretas, nenhum `EntityCommandBuffer`, 3 `IJobEntity`/`IJobChunk`. Os jobs Burst que existem são agendados e completados na mesma chamada. Eles aceleram o laço, mas nunca deixam o trabalho correr ao lado do quadro.
3. **O desenho refaz tudo a cada quadro, sem culling próprio.** Isso vale para cada móvel do mundo carregado, cada árvore, cada tufo de grama e cada aldeão. Há alocação de lixo (strings, `Dictionary`) por aldeão e por objeto a cada quadro [código: `VillagerModel.Draw`/`PaletteOf`, `ObjectArtRenderSystem.OnUpdate`, `FloraRenderSystem.OnUpdate`]. O terreno é uma chamada de desenho por subchunk, repetida em cada passe (profundidade, até 4 cascatas de sombra, cor).
4. **Os picos vêm de trabalho periódico alinhado.** Na virada do dia rodam oito sistemas no mesmo quadro. A virada da hora traz os laços. Há sistemas contados por quadro (`% 30`, `% 60`, `% 90`) que coincidem a cada 180 quadros, a janela da interface que se refaz inteira a cada 1,2 s e o autosave síncrono. A isso se somam esperas imediatas de jobs (malha, geração, rotas de viagem com `CompleteAllTrackedJobs`).

### As 11 otimizações de maior retorno, em ordem

O ganho é sempre **[estimado]**. "Não pode quebrar" é o que os testes de regra precisam confirmar.

| # | Otimização | Onde | Ganho esperado | Risco | Esforço | Não pode quebrar |
|---|---|---|---|---|---|---|
| 1 | **Medir antes**: cena de referência em build, marcadores por sistema, p95/p99, alocação por quadro (seção 3) | `Tests/PlayMode/CityPerformanceTests.cs`, `testar.ps1` | 0 (é o juiz de tudo) | Nenhum | P | — |
| 2 | **Simulação em passo fixo** (30 Hz, o mesmo dos testes), com posição interpolada no desenho e os sistemas pesados repartidos entre os quadros do passo | `VoxelWorldSystemGroup`, `ColonyClock`, `VillagerModel` | Custo médio da simulação ÷3 a 100 FPS | Médio: ordem dos sistemas, "pop" de posição | M | Resultados iguais aos testes de regra (eles já rodam a 1/30) |
| 3 | **Zerar alocação gerenciada por quadro** no desenho e nos sistemas (strings, `Dictionary`, `HashSet`, `EntityQueryDesc`, `CreateEntityQuery` por quadro) | `VillagerModel`, `ObjectArtRenderSystem`, `FloraRenderSystem`, `GroundCoverRenderSystem`, `GameUI.UpdateNameTags`, `VillagerSystem.OnUpdate`, `Defense.RaidersAround` | Fim das coletas de lixo no meio do jogo; 0,5–2 ms por quadro | Baixo | P | Nada; é troca mecânica |
| 4 | **Desenho com cache e culling**: listas de matrizes por região, refeitas só quando a versão muda; vento no vertex shader; frustum por região | `ObjectArtRenderSystem`, `FloraRenderSystem`, `GroundCoverRenderSystem`, `ColonyRenderSystem` | 2–6 ms de CPU por quadro numa vila grande | Médio: o objeto que muda e não aparece | M | Contorno de seleção, ClipProbe, recorte de camada, vista de construção |
| 5 | **Espalhar o trabalho periódico** sem mudar o resultado: virada do dia/hora em fatias que calculam sobre a foto do instante; contadores por quadro trocados por tempo de jogo defasado; janela da interface atualizada sem `Clear()` | `LivesSystem`, `Bonds.Hour`, `Lives.HourThoughts`, os `*System` de `Day`, `TownRankSystem`, `GuideSystem`, `EncounterSystem`, `MilestoneSystem`, `GameUI.RenderWindow`, autosave | Remove picos de 10–35 ms | Médio: ordem de efeitos no mesmo instante | M | Mesmo instante de jogo para cada efeito; saves no meio de uma fatia |
| 6 | **Terreno em menos chamadas de desenho**: juntar subchunks em regiões de desenho, ou um buffer único com `RenderMeshIndirect`; frustum culling próprio; prioridade por distância | `SubchunkRenderSystem.Draw`/`RebuildDirty` | 1–4 ms de CPU de render na vista máxima | Médio | M–G | Corte por camada, vista de construção, névoa de borda, escuro das cavernas |
| 7 | **Malha e geração fora do quadro**: agendar num quadro e consumir no seguinte, com descarte por versão; pool de `Mesh` | `SubchunkRenderSystem`, `SubchunkStreamingSystem.OnUpdate`, `StreamAnchorSystem` | Remove picos de câmera voando (até ~10 ms de malha [medido: 0,30 ms por subchunk × 32]) | Médio: buraco de um quadro na borda | M | Quem lê o subchunk logo depois de carregar (`StreamAnchors`, testes) |
| 8 | **Índices em vez de varreduras na decisão**: itens por tipo/região, objetos por tipo, pilha por célula, luzes por versão | `VillagerJobs.TryHaul`, `FreeObject`, `NextTo`, `VillagerSystem.FindLights`, `CheckWatch`, `StockSystem.OnUpdate` | 1–5 ms na média com 100 aldeões, mais nos picos de decisão | Médio: desempate diferente | M | Quem ganha a reserva; ordem estável de desempate |
| 9 | **Caminho: nav grid e lote assíncrono** (etapa 3 de `reports/Pathfinding em colônia de voxels.md`); nenhum planejador de viagem síncrono | `NavCore.Search`, `VillagerSystem.StartWalk`, `Travel.PlanOnFoot`/`PlanOnce`, `Defense`, `OrcPatrols` | 5–20× por nó; a busca sai da thread principal | Alto (concorrência) | G | Paridade rota imediata × lote, caminho cortado no meio da busca |
| 10 | **Sombras e passes**: distância e cascatas por qualidade, resolução, filtro suave, quem projeta sombra, SSAO e cópia de cor só quando usados | `PC_RPAsset`, `GameSettings.Apply`, `RenderParams` dos itens pequenos | 1–4 ms de GPU; menos chamadas de sombra na CPU | Baixo–médio (visual) | P | O visual aprovado (comparar capturas) |
| 11 | **Player**: IL2CPP, Burst sem checagens no player, VSync ligado para ritmo liso | Perfis de build, `GameSettings.Apply` | 10–40% no código gerenciado (literatura, sem número do jogo) | Baixo | P | Reflexão/serialização (`JsonUtility`) no IL2CPP |

**O que fica para depois do plano, só se a medição pedir:** portar `UpdateNeeds`/`Explore`/`AdvanceWalk` para `IJobEntity` com `ComponentLookup` (G); oclusão de cavernas por conectividade de faces (M); LOD de terreno (não recomendado, seção 5).

---

## 2. Orçamento de quadro para 100 aldeões a 10 ms

### Proposta (thread principal, build de lançamento, com o passo fixo da recomendação 2)

| Fatia | Orçamento | Observação |
|---|---:|---|
| Simulação (média por quadro) | 3,0 ms | A 30 Hz fixos, ≤ 9 ms por passo, espalhados pelos ~3 quadros do passo. Sem o passo fixo, a meta é 3,0 ms por quadro inteiro, o que hoje parece fora de alcance |
| Caminho na thread principal | 0,5 ms | Só montar pedidos e aplicar resultados; a busca vai para os workers |
| Streaming e malha (principal) | 0,5 ms | Aplicar malhas prontas e criar entidades; geração e greedy nos workers |
| Coleta e envio de desenho | 2,0 ms | Terreno, aldeões, objetos, flora, efeitos. Com cache e culling |
| Interface (UI Toolkit) | 0,8 ms | Inclui layout e texto; nada de reconstrução inteira |
| Motor (input, áudio, URP setup, sync GPU) | 1,2 ms | Medir; varia com o driver |
| Folga para picos | 2,0 ms | O p99 precisa caber aqui |
| **Total** | **10,0 ms** | GPU em paralelo, também ≤ 9 ms |

### De onde hoje se suspeita que o tempo vai

| Área | O que se sabe | Tipo |
|---|---|---|
| Simulação com 40 aldeões | `FortyVillagers_EverySystemAtOnce_AtFourTimesSpeed_StayWithinBudget` **falha** os limites (média < 10 ms, ≤ 8 quadros > 16 ms) | [medido, informado pelo coordenador; o número exato não está no repositório] |
| Simulação com 12 aldeões | `VillagerSystem` com média de 1,29 ms e 3 atualizações acima de 16 ms em 1 minuto (`PROGRESSO.md`); numa rodada posterior, 4 quadros acima de 16 ms com a máquina livre (limite: 3) | [medido] |
| Cidade de 48 pessoas | 2,9 ms de média de simulação e pico de 34 ms (`CityLoadTests`) | [medido, informado pelo coordenador] |
| Hora de laços | Pico de ~30 ms na virada da hora (`Bonds.Hour` + `Lives.HourThoughts`) | [medido, informado pelo coordenador; `LivesPerformanceTests` só verifica a média < 0,2 ms] |
| Caminhada de 128 aldeões | `VillagerSystem` completo com 44,26 ms por atualização, no editor (`AUDITORIA_DOTS.md`) | [medido] |
| A* | 1,3 µs por nó; uma busca que esgota 9.000 nós custa ~11,7 ms (`reports/Pathfinding em colônia de voxels.md`). Lote de 128 rotas: 84,95 ms sequencial e 15,57 ms em jobs (`AUDITORIA_DOTS.md`) | [medido, editor] |
| Malha | 0,30 ms por subchunk (commit `751cedd`); até 32 por quadro, completados no mesmo quadro | [medido] + [código] |
| Partida real com 7 moradores | 50,9 FPS em 1080p no editor, p95 de 26,3 ms (`PROGRESSO.md`) | [medido, editor] |
| Desenho do terreno | Na vista 12 com margem 3: 31×31 = 961 colunas desenhadas, com 2–4 subchunks com malha por coluna → 2.000–4.000 `RenderMesh` por passe, vezes depth-normals, 4 cascatas e cor | [código: `StreamRules`, `SubchunkRenderSystem.Draw`] + [estimado] |
| Objetos, flora e grama | Laço gerenciado sobre tudo o que está em volta, sem cache, com strings novas por item | [código] |
| Alocação por quadro | Por aldeão: um `Dictionary<string,Color>` com 15 entradas, 3 a 6 strings; por objeto, 1 string com boxing de enum; por arbusto, árvore e cogumelo, 1 a 2 strings | [código]; o volume em KB por quadro precisa ser medido |
| GPU | SSAO, Forward+, MSAA 4×, mapa de sombra 4096 com 4 cascatas e filtro "High" (7×7) no preset Alto | [código: `PC_RPAsset.asset`, `GameSettings.Apply`]; sem medição de GPU |

A suspeita principal é a ordem: (a) simulação a cada quadro, (b) envio de desenho sem cache, (c) picos periódicos. A GPU deve vir depois, mas isso ainda não foi medido.

---

## 3. Plano de medição antes de mexer

### 3.1 Cenas

Usar uma cena PlayMode determinística, com a mesma semente e o mesmo mapa. `CityPerformanceTests` já é a base. A cena precisa ter vila com casas, oficinas, pilhas, campos, cercado, rio com roda d'água e caverna.

| Cenário | População | Câmera | Duração | Para quê |
|---|---|---|---|---|
| A0 | 40 (o piso) | Parada na vila | 60 s a 1× | Prova do piso de 60 FPS |
| A1–A4 | 40, 60, 80, 100 | Parada na vila | 60 s a 1× e 30 s a 4× | Curva de custo por aldeão |
| B | 100 | Girando 360° em 20 s em volta do estandarte | 60 s | Envio de desenho, culling |
| C | 100 | Voando em linha reta a 40 blocos/s por 1.500 blocos, com a vista 12 | Até chegar | Streaming, geração, malha, flora nova |
| D | 100 | Parada, cortando 3 camadas (`[`) e voltando | 30 s | Reconstrução de malha por corte |
| E | 100 + ataque de orcs + patrulha + carroça em viagem | Parada | 3 min de jogo | Caminho e combate |
| F | 100 | Parada, cruzando a meia-noite e 3 viradas de hora a 4× | 2 min | Picos periódicos e autosave |
| G | Capital de 24 + 2 cidades de 12 + 2 postos (o `CityLoadTests` em PlayMode) | Parada na capital | 3 min | Lugares vivos fora de vista |

### 3.2 Métricas por cenário

- **Tempo:** quadro inteiro, thread principal, thread de render e GPU via `FrameTimingManager`, que funciona em DX11/DX12/Vulkan com atraso de 4 quadros ([doc](https://docs.unity.com/en-us/engine/6000.0/manual/analysis/graphics-performance-profiling/profile-rendering/frame-timing-manager/manager)).
- **Estatísticas:** média, mediana, p95, p99, pior quadro, quadros acima de 10 / 16,7 / 33 ms, e desvio entre quadros seguidos (a "fluidez").
- **Por sistema:** `ProfilerRecorder` sobre os marcadores de cada `SystemBase`/`ISystem` e marcadores próprios (`ProfilerMarker`) nos trechos quentes: `Decide`, `FlushWalks`, `NavIslands.Update`, `Bonds.Hour`, `RenderWindow`. `ProfilerRecorder` funciona em player release e pode ler sem alocar ([doc](https://docs.unity.com/en-us/engine/6000.0/script-reference/unity/profiling/profilerrecorder)). Hoje há só 4 marcadores fora dos testes [código].
- **Memória:** "GC Allocated In Frame", "GC Reserved Memory", contagem de coletas por minuto, memória nativa. Antes e depois de sair da vila e abrir outro mundo, porque `AUDITORIA_DOTS.md` já viu 56 alocações persistentes vazando.
- **Desenho:** chamadas de desenho e lotes do SRP (`DrawCounts` já existe), triângulos, número de subchunks desenhados.
- **Simulação:** nós de A* por quadro, buscas por quadro, decisões por quadro, malhas por quadro.

### 3.3 Automação

1. Acrescentar ao `testar.ps1` um grupo `medidas-build`. Ele gera o player de desenvolvimento com `gerar-exe.ps1` e roda com `-batchmode` não, mas com um argumento `-benchmark <cenário>`. Para isso, um `BenchmarkRunner` em `GameBootstrap` monta o cenário, mede por N segundos, grava JSON em `reports/medidas/<data>-<commit>.json` e fecha. **Medir em build, não no editor:** o editor tem checagens de segurança, o Jobs Debugger e a própria UI ([CristianQiu](https://github.com/CristianQiu/Unity-Pathfinding-Jobs-StressTest/blob/master/README.md) recomenda desligá-los).
2. Manter os testes EditMode do grupo `desempenho` como guarda de regressão rápida. Eles medem só simulação, a 30 Hz fixos, no editor.
3. Avaliar o pacote `com.unity.test-framework.performance`. Ele oferece `Measure.Frames()` com aquecimento e `ProfilerMarkers(...)` ([doc](https://docs.unity3d.com/Packages/com.unity.test-framework.performance@3.0/manual/measure-frames.html)) e recomenda VSync desligado nos testes ([doc](https://docs.unity3d.com/Packages/com.unity.test-framework.performance@3.0/manual/index.html)).
4. Um script compara dois JSON e falha se p95 ou p99 piorarem mais de 5% ou se aparecer alocação por quadro onde era zero.
5. Rodar cada cenário 3 vezes e usar a mediana das rodadas, sempre com a mesma máquina e a mesma resolução (1080p e 1440p), VSync desligado para medir. Para jogar, VSync fica ligado.
6. Antes de qualquer mudança, guardar a referência: Mono × IL2CPP, preset Alto × Médio, vista 6 × 12.

---

## 4. Por área

### 4.1 Terreno e streaming

**Estado atual [código]**

- `StreamAnchorSystem.OnUpdate` (`Colony/StreamAnchors.cs`) é `SystemBase` gerenciado.
  - A câmera pede 3 colunas por quadro (`CameraColumnsPerFrame`); as outras âncoras juntas, 1 coluna.
  - Cada aldeão é uma âncora de raio 2. Quando algo muda, refaz a união e percorre todas as colunas possuídas contra todas as âncoras (`Drawn(list, c)`): O(colunas × âncoras) no quadro em que um aldeão cruza uma coluna.
- `VoxelWorldBootstrap.RequestLoadAroundSurface` roda o `TerrainColumnJob` com `.Schedule(...).Complete()` na hora.
- `SubchunkStreamingSystem.OnUpdate` é `ISystem` com Burst.
  - Cria entidades, faz `ResizeUninitialized` do buffer de 4.096 `ushort` e agenda `GenerateSubchunksJob` em paralelo.
  - Completa no mesmo quadro ("Completed here for now", no comentário).
  - O descarregamento é `DestroyEntity` um a um, mais marcar vizinhos.
- Voxel: `DynamicBuffer<VoxelCell>` (2 bytes) por subchunk de 16³ (`VoxelCell.cs`). Leitura via `VoxelReader`, com `NativeHashMap<int3, Entity>` e cache de 4 KB (`VoxelReader.cs`).
- Água (`WaterSimulationSystem.OnUpdate`): Burst `WaterStepJob.Run()` na thread principal, 8 passos/s, até 4 por quadro. Em parte dos quadros roda um passo e em outros nenhum, o que dá uma oscilação de período curto.
- Luz de caverna (`CaveLight.cs`): calculada no job de malha, com janela de topos por subchunk. É Burst e não pesa à parte.

**Problemas**

1. Geração e malha são síncronas: o trabalho em paralelo existe, mas a thread principal espera.
2. Quando a câmera voa, os 3 pedidos por quadro geram picos que dependem do relevo.
3. A água oscila entre quadros com e sem passo.

**Recomendações**

| O quê | Como aqui | Fonte |
|---|---|---|
| Geração em dois tempos | Agendar `GenerateSubchunksJob` no quadro N com as entidades já criadas e marcadas "gerando" (componente ligável) e completar no N+1, antes de quem lê. `VoxelReader` trata "gerando" como não carregado | Mudança estrutural força sync point: [Entities](https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/concepts-structural-changes.html) |
| Lote único de criação/destruição | `CreateEntity(archetype, n)` já é usado; fazer o mesmo no descarregamento com `DestroyEntity(NativeArray)` | [Otimizar mudanças estruturais](https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/optimize-structural-changes.html): por query 3,5 ms contra 35 ms por array em 1 M entidades |
| Água em job de fundo | Agendar `WaterStepJob` no começo da simulação e completar no fim, com dependência explícita sobre `VoxelCell`/`WaterCell` (o `WaterFallsSystem` já pede `CompleteDependencyBeforeRO`). No passo fixo (rec. 2), 8 passos/s ficam sempre no mesmo quadro do passo | — |
| `StreamAnchorSystem` incremental | Guardar, por coluna, a contagem de âncoras que a querem; ao mover uma âncora, subtrair o quadrado antigo e somar o novo | — |

**Ordem:** água em job → geração em dois tempos → âncoras incrementais.

### 4.2 Malha e vértice

**Estado atual [código]**

- `SubchunkMeshJob` (`GreedyMesher.cs`): Burst, `IJobParallelFor`, greedy com face culling e escrita direta em `Mesh.MeshData`. Usa `AllocateWritableMeshData` e `ApplyAndDisposeWritableMeshData` com `DontRecalculateBounds | DontValidateIndices`. A API está certa.
- Vértice `VoxelVertex` de 32 bytes:
  - posição `float3`;
  - normal `float3`;
  - UV `float2`, com o índice de paleta e a escuridão somada em `u`.
- Índice `UInt32`.
- `SubchunkRenderSystem.RebuildDirty`: até 32 por quadro (`MaxMeshesPerUpdate`), na ordem da query, sem prioridade por distância, com `.Complete()` imediato. `new Mesh` por subchunk novo, `Object.Destroy` quando sai, sem pool.
- O corte por camada (`ViewSlice`) e a vista de construção sujam muitas malhas de uma vez.

**Recomendações**

| O quê | Como aqui | Fonte |
|---|---|---|
| **Vértice de 8 bytes** | Posição local (0–16 por eixo, 5 bits cada), face (3 bits: a normal vira índice), índice de paleta (12 bits), escuridão (2 bits): cabe em 2 × `UInt32`, ou em `UInt16×4` com o layout aceito pela `SetVertexBufferParams`, em que cada atributo precisa ter múltiplo de 4 bytes ([doc](https://docs.unity.com/en-us/engine/current/script-reference/unityengine/mesh/setvertexbufferparams)). O `BlockLitForwardPass.hlsl` decodifica no vertex shader. De 32 para 8 bytes: **4× menos memória e banda de vértice** | Sodium usa 20 bytes por vértice ([CompactChunkVertex](https://raw.githubusercontent.com/CaffeineMC/sodium/dev/common/src/main/java/net/caffeinemc/mods/sodium/client/render/chunk/vertex/format/impl/CompactChunkVertex.java)); binary-greedy-meshing usa 8 bytes **por quad** com vertex pulling ([cgerikj](https://github.com/cgerikj/binary-greedy-meshing)) |
| Índice `UInt16` | Um subchunk de 16³ tem no máximo 6 × 16³ / 2 quads expostos; conferir o máximo real e usar `UInt16` quando couber (metade da memória de índice) | — |
| Prioridade por distância | Ordenar os sujos pela distância ao foco da câmera antes de cortar em 32 (um job de ordenação, ou baldes por anel) | — |
| Pool de `Mesh` | Guardar as malhas que saem numa pilha; ao reusar, `Mesh.Clear(true)` mantém o layout ([doc](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/mesh/clear)) | — |
| Malha em dois tempos | Agendar no N, aplicar no N+1, descartar o resultado se o `SubchunkVersion` mudou (o comentário em `RebuildDirty` já prevê) | `MeshData` pode ser escrita de qualquer thread; é melhor uma chamada com N malhas do que N chamadas ([doc](https://docs.unity.com/en-us/engine/current/script-reference/unityengine/mesh/allocatewritablemeshdata)) |
| Orçamento por tempo | Trocar "32 por quadro" por "até X ms de workers", medido com a média móvel de 0,30 ms por subchunk | [medido: commit `751cedd`] |

**Atenção ao corte por camada:** baixar uma camada deixa sujas todas as colunas visíveis. Com prioridade por distância, o centro da vista refaz primeiro e a borda alcança em poucos quadros. Medir no cenário D.

**Ordem:** prioridade e pool (P) → malha em dois tempos (M) → vértice de 8 bytes (M, junto com o shader; ver seção 7).

### 4.3 Culling e LOD

**Estado atual [código]**

- Nenhum frustum culling próprio. `Graphics.RenderMesh` é chamado para todo subchunk "desenhado" (dentro do raio + 3 colunas de margem), e o culling de câmera do Unity descarta por bounds depois do envio.
- Objetos, flora e grama: corte só por distância do foco (`Reach` de 96 e de 56), sem frustum.
- A névoa de borda (`EdgeFog`, `HearthFog.hlsl`) fecha em 100% do raio, e nada além dele se vê.
- Câmera em perspectiva, pitch de 2° a 88° (`CameraRig`).

**Recomendações**

| Técnica | Vale aqui? | Como |
|---|---|---|
| **Frustum culling próprio por subchunk/região** | **Sim, primeiro.** Corta na CPU antes de montar a chamada, e o envio é o custo | Planos da câmera uma vez por quadro (`GeometryUtility.CalculateFrustumPlanes`) e AABB do subchunk; num job Burst sobre a lista de coordenadas, se houver milhares. Também para os lotes de flora/objetos por região (4.4) |
| **Oclusão de cavernas por conectividade de faces** ("cave culling", 15 bits por chunk e busca em largura a partir da câmera) | **Depois, se a medição pedir.** No Minecraft PE cortou 50–99% da geometria com cavernas e custou 0,1–0,2 ms por chunk em thread de fundo ([Checchi, parte 1](https://tomcc.github.io/2014/08/31/visibility-1.html), [parte 2](https://tomcc.github.io/2014/08/31/visibility-2.html)); o Sodium refina com mais 5–25% ([Hitchman](https://cod.ifies.com/voxel-visibility)). Aqui o subsolo já é carregado com só 1 camada abaixo da superfície (`LayersBelow = 1`), e o inexplorado vira "rocha escura". O ganho é menor que no Minecraft e cresce com a câmera rasante ou com o corte por camada | Calcular os 15 bits no `SubchunkMeshJob` (já tem o volume acolchoado) e guardar num componente; busca em largura no `Draw` |
| **GPU Resident Drawer e GPU occlusion culling do URP 6** | **Não, como está.** O GRD só pega GameObjects com `MeshRenderer`, shader com DOTS instancing e sem `MaterialPropertyBlock` ([requisitos](https://docs.unity3d.com/6/Documentation/Manual/urp/gpu-resident-drawer.html), [compatibilidade](https://docs.unity.com/en-us/engine/current/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/make-object-compatible-gpu-rendering)). O jogo desenha tudo por `Graphics.RenderMesh*` com `MaterialPropertyBlock`, e o `BlockLit.shader` não tem `DOTS_INSTANCING_ON` [código]. A oclusão na GPU exige o GRD e tem custo de GPU próprio ([doc](https://docs.unity.com/en-us/engine/current/manual/analysis/graphics-performance-profiling/in-urp/gpu-culling)) | — |
| **Hi-Z próprio** | Não agora: exige compute e desenho indireto para valer; o cave culling resolve o caso das cavernas mais barato | — |
| **LOD de terreno** | Não (seção 5). A névoa corta a vista em 64–192 blocos, a câmera olha de cima, e LOD de greedy em cubos exige costura entre níveis ([Transvoxel](https://docs.rs/transvoxel) não se aplica a cubos) | — |
| **LOD de modelos** | Só para a flora e a grama distantes: a partir de ~60% do raio, desenhar a árvore sem os detalhes (`_crown` simplificado) e cortar a grama (já cortada em 56). Pedir o modelo simplificado à frente de arte | Sem fonte primária; é prática comum |

**Ordem:** frustum próprio (P) → medir o cenário B com câmera rasante → cave culling, se o subsolo pesar.

### 4.4 Desenho de personagens e objetos

**Estado atual [código]**

- **Aldeões** (`VillagerModel.Draw`, chamado por `ColonyRenderSystem.OnUpdate`): cerca de 12–18 partes `.vox` por aldeão (botas, torso, mãos, ferramenta, cabeça, cabelo, barba, chapéu), cada uma com matriz montada em C#.
  - As partes já vão em lote instanciado por malha (`VoxArt.Draw` → `VoxArt.Flush`, `RenderMeshInstanced` até 1023 por chamada), com a paleta de cada aldeão num atlas de 128 faixas (`_PALETTE_ATLAS`, `_PaletteRow` por instância). **Isso está bom.**
  - Problema 1, alocação por aldeão por quadro:
    - `PaletteOf` monta `$"{look}:{job}:{trader}:{origin}"` e um `new Dictionary<string, Color>` de 15 entradas antes de olhar o cache;
    - `ClipProbe.Owner = $"villager#{v.Index}"`;
    - `GearOf` concatena `"villager/tool_" + ...`;
    - `"villager/torso_" + Outfit(...)` e `"villager/hair_" + ...`.
  - Problema 2: o atlas tem 128 faixas e nunca libera. Com 100 aldeões, mercadores, guardas vizinhos e trocas de ofício (cada troca é uma paleta nova), passa de 128 numa partida longa. Daí cada aldeão novo vira chamadas avulsas (`slot == -1`).
  - Problema 3: sem frustum, e cada aldeão faz uma dúzia de `GetComponentData`/`HasComponent`.
- **Objetos** (`ObjectArtRenderSystem.OnUpdate`), a cada quadro:
  - percorre todos os `MechanicalPart` do mundo e refaz `IndexFootprints` (um `Dictionary<int3, Entity>` de todas as células);
  - monta `$"{part.Kind}#{e.Index}"` por peça (boxing do enum e uma string nova);
  - escolhe o modelo de cerca e de tapete olhando vizinhos;
  - desenha portas, janelas e máquinas com animação.
  - Não há culling. Numa vila de 100 pessoas, com móveis, cercas, portas e janelas, isso dá milhares de peças por quadro.
- **Flora** (`FloraRenderSystem.OnUpdate`), a cada quadro:
  - todos os locais das regiões a até 96 blocos do foco, cada um conferido no `VoxelReader`;
  - matriz com o balanço do vento calculado na CPU (`Wind.Lean`);
  - nome do modelo montado por item (`$"flora/bush_{hb % 2}"`, `model + "_wood"`, `model + "_crown"`).
  - A primeira visita a uma região roda `TreeScanJob.Scan` na thread principal, o que dá um pico ao voar.
- **Grama** (`GroundCoverRenderSystem`): o mesmo padrão, a até 56 blocos.
- **Itens, pilhas, campos, cercados, orcs, bichos** (`ColonyRenderSystem`): laços por entidade a cada quadro; pilhas e campos desenham cubos e modelos item a item.
- **Efeitos** (`CubeFx`, `WaterFx`): já em lote instanciado; o `WaterFx` monta as matrizes num job Burst (0,07 ms para 36 quedas, commit `751cedd`).

**Recomendações**

| O quê | Como aqui | Ganho / fonte |
|---|---|---|
| **Paleta por aldeão guardada na entidade** | Um componente gerenciado ou um `int` de faixa calculado quando aparência, ofício ou origem mudam; `PaletteOf` só no evento. Liberar faixas do atlas que ninguém usa (contagem de referências) e subir para 256 faixas | Zera ~2 KB de lixo por aldeão por quadro [estimado] |
| **Strings fora do quadro** | `ClipProbe.Owner` só quando `ClipProbe.Recording`; nomes de modelo resolvidos para `Mesh` uma vez (tabela por `PartKind`, `Profession`, estilo de cabelo); flora com `Mesh` guardado no `Site` | Fim do GC por quadro |
| **Lotes estáticos por região para objetos e flora** | Regiões de 32×32 blocos. Cada uma guarda listas de `Matrix4x4` por malha, refeitas só quando muda a versão: uma peça entra ou sai, um bloco é editado na região ou o corte de camada muda. O quadro só faz frustum por região e chama `RenderMeshInstanced` com as listas prontas. Portas, janelas, máquinas, camas ocupadas e estações em uso ficam numa lista "viva" pequena, refeita por quadro | 2–6 ms de CPU [estimado]. `RenderMeshInstanced` faz culling das instâncias juntas pelo `worldBounds` ([doc](https://docs.unity.com/en-us/engine/current/script-reference/unityengine/graphics/rendermeshinstanced)), por isso a região precisa ser pequena |
| **Vento no vertex shader** | O balanço de árvore, arbusto e grama (`Wind.Lean`) vira função da posição e do tempo no `BlockLitForwardPass.hlsl`, com a direção e a rajada em variáveis globais. A matriz fica estática e o lote não precisa ser refeito | Tira um laço por planta por quadro [estimado] |
| **Matrizes 3×4 e um job para os aldeões** | Coletar o estado dos aldeões num `NativeArray` (via `ToComponentDataArray`, uma vez) e montar as matrizes das partes num job Burst. O `WaterFx` já faz assim | A [amostra de BRG da Unity](https://unity.com/blog/engine-platform/batchrenderergroup-sample-high-frame-rate-on-budget-devices) usa float3x4 (48 bytes em vez de 64) e jobs Burst |
| **Animação dos aldeões** | Manter partes rígidas instanciadas (é o estilo e já está em lote). Não trocar por VAT nem skinning: as partes são separadas por design (memória "Viking furniture" e "No clipping") e a arte está mudando | VAT serve para multidões de malha única ([80.lv](https://80.lv/articles/6-000-agents-on-one-game-thread-novel-high-performance-framework-for-gpu-driven-crowd-systems/)) |
| **BRG ou Entities Graphics** | Não agora. `RenderMeshInstanced` com listas em cache resolve o envio. O BRG exige shader com DOTS instancing e reescrita do desenho; só se o envio continuar acima de 2 ms depois do cache | [Entities Graphics](https://docs.unity3d.com/Packages/com.unity.entities.graphics@1.2/manual/entities-graphics-performance.html): com poucos objetos iguais pode perder para o SRP Batcher |

**Ordem:** strings e paleta (P) → objetos e flora em lotes por região, com frustum (M) → vento no shader (P, junto com a frente de shader) → job de matrizes dos aldeões (P–M).

### 4.5 Sombras e shaders

**Estado atual [código]**

- `PC_RPAsset.asset`: Forward+ (`m_RenderingMode: 2`), SSAO como renderer feature, `RequireDepthTexture` e `RequireOpaqueTexture` ligados, HDR, sombras suaves com qualidade 3 (High), GPU Resident Drawer desligado.
- `GameSettings.Apply` sobrescreve por preset:

  | Preset | Distância de sombra | Cascatas | Resolução | MSAA |
  |---|---|---|---|---|
  | Baixo | 60 | 2 | 2048 | 1× |
  | Médio | 90 | 4 | 2048 | 2× |
  | Alto | 130 | 4 | 4096 | 4× |

- O terreno projeta sombra (`ShadowCastingMode.On`), e cada subchunk entra em cada cascata em que cair.
- Itens, partes e pilhas projetam sombra por padrão (`VoxArt.Draw(..., shadows = true)`, `Cubes.Draw`).
- `BlockLit.shader` é cópia do Simple Lit com luz por bloco; tem `multi_compile_instancing`, mas não DOTS instancing.
- `BlockWater` e o céu estão com outra sessão (seção 7).

**Recomendações**

| O quê | Como aqui | Fonte |
|---|---|---|
| Medir a GPU antes | `FrameTimingManager` no cenário B, preset Alto × Médio, 1080p e 1440p | [doc](https://docs.unity.com/en-us/engine/6000.0/manual/analysis/graphics-performance-profiling/profile-rendering/frame-timing-manager/manager) |
| Cascatas pelo enquadramento | A câmera olha de cima a ~52°, e a névoa fecha em 64–192 blocos. Testar 2 cascatas no Alto com distância ligada ao raio de vista e ao zoom (não fixa em 130): mais cascatas são mais chamadas no passe de sombra | [doc](https://docs.unity3d.com/6000.2/Documentation/Manual/shadow-cascades-performance.html) (b) |
| Resolução 4096 → 2048 no Alto | Comparar capturas; com a distância menor, 2048 fica nítido | [doc](https://docs.unity3d.com/Manual/urp/shadow-resolution-urp.html) (b) |
| Filtro suave Medium | High é um filtro de tenda 7×7; Medium, 5×5. O custo é só de GPU | [enum do URP](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@14.0/api/UnityEngine.Rendering.Universal.SoftShadowQuality.html), [doc](https://docs.unity3d.com/Manual/shadows-optimization.html) (b) |
| Quem projeta sombra | Grama, cogumelos, moedas, itens no chão, sulcos de campo e partículas sem sombra (já é assim nas partículas). Aldeões, árvores, casas e terreno com sombra | — |
| Passes que sobram | Conferir quem usa a `_CameraOpaqueTexture` (a água?) e a profundidade. Se só a água usa, decidir com a frente da água (seção 7). SSAO no preset Médio pode ir a meia resolução ou sair | — |
| Shadow caching | Sem suporte nativo documentado no URP para a luz principal (sem fonte). Não perseguir | — |
| Variantes | Os `multi_compile` do `BlockLit` herdados do Simple Lit (Meta Quest, lightmap, decals, cookies) não são usados; enxugar reduz compilação e memória, não o FPS | — |

**Ordem:** medir a GPU → presets de sombra (P) → quem projeta sombra (P) → passes que sobram (depois da frente da água).

### 4.6 Aldeões e decisões

**Estado atual [código]**

- `VillagerSystem.OnUpdate` (`Colony/VillagerSystem.cs`), `SystemBase` gerenciado, roda a cada quadro.
- Antes do laço:
  - 6 `CreateEntityQuery` novos (`Pet`, `KnockedOut`, `Away`, `Captive`, `OnJourney`, `Assaulting`) só para saber se estão vazios;
  - `Defense.RaidersAround`, que cria um `EntityQueryDesc` com arrays novos;
  - `NavIslands.Update`, com orçamento de até 1,5 ms por quadro;
  - `CheerBySquare` (a cada 2 s, todas as peças e todos os aldeões);
  - `FindLights`: **a cada quadro de noite**, todas as `MechanicalPart` do mundo;
  - `CountRetired` e `DailyComment` (este percorre todos uma vez por dia);
  - `GrowCrops` e `Saplings.Grow`.
- No laço por aldeão (a partir de um índice que gira a cada quadro):
  - `UpdateNeeds` com ~15 `Get`/`SetComponentData`, pensamentos e o teste de abrigo na neve;
  - `Unbury` e `Explore`;
  - caminhada em lote (`FlushWalks`: `WalkJob` em Burst, só com 16 ou mais caminhando e sem ataque);
  - ou `Decide` a cada 0,4 s (`ThinkInterval`), com orçamento de 3.000 nós de A* por quadro (`PathBudget`) mais uma busca longa.
- `VillagerJobs.cs` (5.103 linhas) tem 92 chamadas `ToEntityArray`/`ToComponentDataArray`/`CreateEntityQuery`. Os piores casos:

  | Função | O que faz por chamada |
  |---|---|
  | `TryHaul` | Percorre todos os itens no chão; para cada candidato mais perto, `PileAt` percorre todas as pilhas com `GetComponentData` + `GetBuffer`: **O(itens × pilhas)** por decisão |
  | `FreeObject` com `requireTable` | Chama `NextTo` por peça; `NextTo` copia todas as `MechanicalPart`: **O(peças²)** |
  | `CheckWatch` | A cada 0,5 s, 6 queries criadas e, para cada orc ou bicho, todas as pessoas com 5 `HasComponent` cada |
  | `Begin`/`SetStatus` | Montam strings (`"carregando " + nome.ToLowerInvariant()`) a cada tarefa nova |

- `Bonds.Hour` (`Colony/Bonds.cs`): grade de 6 blocos (bom), mas cada par chama `Bonds.Add`, que faz até 8 `GetBuffer`. Com 100 pessoas juntas na fogueira, isso dá milhares de buscas de buffer num quadro.
- `Lives.HourThoughts` aloca dicionários, listas e um `new[] { ParentA, ParentB }` por aldeão.
- `StockSystem.OnUpdate` (`Colony/Stockpiles.cs`): **a cada quadro** reconta todas as pilhas (em job só com 32 ou mais) e copia todos os itens do chão.
- `ConstructionSystem.OnUpdate`: **a cada quadro**, todas as tarefas de todas as obras, com `IsSatisfied` lendo voxel.
- `MechanicsSystem.OnUpdate`: todas as peças a cada quadro, filtrando `PowerSource` por `HasComponent`.

**Recomendações**

| O quê | Como aqui | Não pode mudar |
|---|---|---|
| **Passo fixo da simulação** (rec. 2) | `VoxelWorldSystemGroup` e as colônias com `RateManager` de passo fixo (1/30 s) e `ColonyClock.FixedDeltaTime = 1/30` no jogo, como nos testes. O desenho interpola a posição entre o passo anterior e o atual (`VillagerBody` com `PrevPosition`). Para não criar quadros "com passo" pesados e "sem passo" leves, repartir: os sistemas leves e a caminhada a cada passo; decisões e laços espalhados (abaixo) | Resultado igual ao dos testes de regra, que já rodam assim. A 4×, o passo de jogo é 4/30 s, também como nos testes |
| **Queries no `OnCreate`** | As 6 queries de existência, `RaidersAround`, `VoxelReader.Create`, `Colony.Ensure`, `NavIslands`: guardar em campos; `IsEmptyIgnoreFilter` | Nada |
| **Luzes por versão** | `FindLights` só quando uma peça de luz entra, sai ou termina, ou quando a noite começa | Nada |
| **Índices para a decisão** | (a) Itens no chão por `(Item, região 16×16)`, mantidos onde o item nasce ou some (`StockpileOps.Drop`, `DestroyEntity` do item). (b) Pilha por célula: um `NativeHashMap<int3, Entity>` refeito quando uma pilha muda. (c) Peças por `PartKind` e assentamento. (d) Vaga por item no estoque (já existe o mapa de bits `room`, de `StockSystem`) | Desempate igual: hoje é "o mais perto, e o pedido primeiro". O índice precisa devolver o mesmo vencedor (distância, depois ordem estável da entidade). Teste: `ThousandsOfItems_AreHauled_AndNoneIsLost` e paridade lado a lado no mesmo mundo |
| **Estoque e obras por mudança** | `StockSystem`: recontar só a pilha cujo buffer mudou (`ChangeFilter` ou versão); itens no chão por contador. `ConstructionSystem`: conferir só as tarefas de subchunks cuja `SubchunkVersion` mudou | Contagem do estoque a qualquer instante; obra que perde um bloco volta a ser trabalho |
| **Laços sem caça ao buffer** | Em `Bonds.Hour`, guardar o `DynamicBuffer<Bond>` de cada pessoa uma vez (`BufferLookup`) e somar num `NativeHashMap<(int,int), int>` antes de escrever. Depois, um job Burst sobre a grade, com a escrita na thread principal | Mesmos ganhos e a mesma ordem de entrada de laço novo quando a lista enche (ordenar por id) |
| **Hora e dia em fatias, sem mudar o instante** | Os efeitos da hora são calculados sobre a foto tirada no instante da virada e aplicados no mesmo instante de jogo. Espalhar só o **cálculo** em 4–8 quadros, com "aplicar tudo" no último; ou rodar o cálculo num job iniciado na virada e completado alguns quadros depois. Na virada do dia, defasar os 8 sistemas em minutos de jogo diferentes (cada um no seu, fixo e igual em todo save) | O teste de regra decide; se algum teste prende o efeito ao quadro exato da virada, aplicar na virada e espalhar só o cálculo |
| **Contadores por quadro → tempo de jogo** | `TownRankSystem` (`% 60`), `GuideSystem` e `EncounterSystem` (`% 90`), `MilestoneSystem` (`% 30`) contam quadros: a cadência muda com o FPS e eles coincidem a cada 180 quadros. Trocar por "a cada N s de jogo" com fase própria. É também correção: hoje o jogo a 100 FPS checa mais vezes do que a 30 | Os mesmos gatilhos; os testes rodam a 30 Hz, então N = 60 quadros vira 2 s |
| **Hot loops em `IJobEntity`** | Depois do resto: `UpdateNeeds` (fome, sono, saúde, pensamentos que não dependem de outras entidades), o avanço da caminhada (já em `WalkJob`, mas só com 16 ou mais e sem ataque) e `Explore` | Ordem de efeitos entre aldeões (hoje sequencial; tudo que lê outro aldeão fica fora do job) |

**Ordem:** queries e luzes (P) → contadores por tempo (P) → passo fixo (M) → hora/dia em fatias (M) → índices de decisão e estoque/obra por mudança (M) → jobs de necessidades (G).

### 4.7 Caminho

**Estado atual [código e relatório anterior]**

- A* em Burst (`NavCore.Search`, `DisableSafetyChecks`), chamado de forma **síncrona** da thread principal por `VillagerSystem.StartWalk`, `VillagerJobs` (2), `Defense` (invasores), `OrcPatrols`, `Towns` (2), `DeepCaveSystem` e `WildFauna`.
- Nós em `NativeHashMap<int3, Node>`, leitura de voxel via `VoxelReader`. É a causa dos 1,3 µs por nó apontada em `reports/Pathfinding em colônia de voxels.md`.
- Feito desde aquele relatório: ilhas (`NavIslands`, portão O(1)), `NavBatch` em jobs para carregadores (lotes de até 16) e caminhadas, orçamento de 3.000 nós por quadro.
  - O lote ainda faz `.Schedule(...).Complete()` no mesmo método (`FlushHaulRoutes`, `FlushWalks`).
  - `NavIslands.Update` gasta até 1,5 ms por quadro.
- Viagem: o planejador em dois níveis roda em segundo plano (`TravelSystem.Schedule`, com `Handle.IsCompleted`).
  - Ainda há caminhos **síncronos com `EntityManager.CompleteAllTrackedJobs()`**: `TravelSystem.PlanOnFoot`/`PlanOnce`/`RouteOnFoot`, `OutpostSystem.CartRoute`, `RoadWorks`, a escada da viagem, `MeetingGround` e `Trails.Count` (este a cada 0,25 s).
  - `CompleteAllTrackedJobs` espera **todo** job do mundo.
  - A busca a pé expande até 600.000 nós, e uma busca dessas levou 0,1 a 1 s (MECANICAS.md, medido em 19/12).

**Recomendações** (detalhadas no relatório anterior, que segue válido):

1. **Etapa 3 do relatório anterior: nav grid.** Máscara de movimento por célula em arrays planos, carimbo de geração, heap 4-ário. Alvo de 50–150 ns por nó [estimado no relatório anterior].
2. **Fila assíncrona de pedidos.** O aldeão pede rota e fica "pensando" até a resposta (até 2 quadros). Os resultados levam a época da nav grid e revalidam se o trecho mudou. É o desenho do RimWorld 1.6, com pathfinding multithread em lote ([RimWorld Internals #003](https://devizomb.github.io/Rimworld-Internals/003-parallel-safe-code-en.html)), e do Factorio, assíncrono com orçamento por tick ([FFF #317](https://www.factorio.com/blog/post/fff-317)).
3. **Nenhum `CompleteAllTrackedJobs` em caminho de jogo.**
   - `PlanOnFoot` síncrono, quando chamado por botão da interface (por exemplo, "sem caminho" da carroça), vira pedido com resposta no quadro seguinte.
   - `Trails.Count` pede só a dependência de `VoxelCell` (`CompleteDependencyBeforeRO<VoxelCell>`), não a de todos os jobs.
4. **A* ponderado** para buscas longas (w de 1,2 a 1,5), já recomendado.

**Cuidado com a regra:** a decisão hoje recebe a resposta "tem caminho" na mesma chamada e escolhe a alternativa se não tiver. A fila assíncrona muda isso para "no quadro seguinte". É mudança de comportamento: quando a resposta chega, a tarefa precisa ser revalidada (o alvo ainda existe? a reserva ainda é minha?). O `AUDITORIA_DOTS.md` já pede paridade entre rota imediata e em lote.

**Ordem:** tirar `CompleteAllTrackedJobs` (P) → A* ponderado (P) → nav grid (G) → fila assíncrona (M).

### 4.8 Colônia e sistemas periódicos

**Estado atual [código]**

Sistemas que rodam a cada quadro:

| Sistema | O que faz |
|---|---|
| `StockSystem` | Recontagem do estoque |
| `ConstructionSystem` | Percorre todas as tarefas |
| `MechanicsSystem` | Todas as peças |
| `RaidSystem` | `Defense.cs` |
| `TravelSystem` | Viagem |
| `TownSystem` | `Towns.cs`, com levantamento a cada 2 s |
| `WildFaunaSystem` | Tem jobs |
| `AnimalSystem` | — |
| `PetSystem` | — |
| `TrailSystem` | Copia todos os caminhantes por quadro |
| `ObjectArtRenderSystem` e `ColonyRenderSystem` | Desenho |

Os sistemas de dia (`BeeSystem`, `FamilySystem`, `FaunaSystem`, `FruitSystem`, `FoodSpoilSystem`, `LivesSystem.Day`, `MarketSystem.CloseDay`, `WeatherSystem`) disparam todos na mesma virada. `CitySystem` e `OutpostSystem` têm passo de 1 s; `DiplomacySystem` percorre as vilas a cada quadro.

H3-1 decidiu: "a cidade fora de vista é simulada por inteiro". Nada de resumo.

**Recomendações**

- As mesmas de 4.6: tempo de jogo com fase em vez de quadro, virada do dia defasada, estoque e obras por mudança.
- `MechanicsSystem`: uma query própria para `PowerSource` (em vez de `HasComponent` em todas as peças) e outra para as máquinas com receita.
- `TrailSystem`: só quem mudou de célula, o que pode vir do `WalkJob` como lista de saída.
- Cidades e postos: medir no cenário G; não resumir.

### 4.9 Interface

**Estado atual [código]**

- `GameUI.Update`, a cada quadro:
  - `panel.Pick` e dica;
  - `UpdateNameTags`: `new HashSet<Entity>()` e `new List<Entity>()` por quadro, e `style.left/top` por etiqueta visível. Mexer em `left/top` reflui o layout;
  - balões (`UpdateBalloons`, também com `new HashSet` por quadro);
  - marcas de tarefa, campos, faixa de defesa e mapa de patrulha.
- A cada 0,4 s, `RefreshHud`.
- A cada 3 × 0,4 = 1,2 s, `RenderWindow`: `Clear()` de corpo, abas, rodapé e sobreposição, e reconstrução inteira da janela aberta. A lista de Moradores com 100 pessoas é reconstruída inteira a cada 1,2 s.
- `CountPeople` cria query e percorre todos.
- Nenhum `usageHints` no código.

**Recomendações** (para a interface nova, que está sendo refeita: seção 7)

| O quê | Como | Fonte |
|---|---|---|
| Etiquetas e balões por `translate`, não `left/top` | `style.translate` com `UsageHints.DynamicTransform` em cada etiqueta: a transformação vai para a GPU, sem relayout | [Guia de desempenho do UI Toolkit](https://docs.unity.com/en-us/engine/current/manual/best-practice-guides/bpg-uiad-index/optimizing-performance) |
| Listas longas em `ListView` | Moradores, estoque, diário: `ListView` virtualizado, com `bindItem` atualizando só os itens visíveis | mesma fonte |
| Atualizar, não reconstruir | Cada janela guarda seus elementos e só troca `text`/`style` quando o valor muda (comparar um número de versão). `Clear()` só ao trocar de janela ou de aba. Ou binding em runtime com `[CreateProperty]` e `IDataSourceViewHashProvider` para pular os que não mudaram | mesma fonte |
| Esconder com `display: None` | Já é o que se faz nas etiquetas; evitar `RemoveFromHierarchy` em painel que volta logo | mesma fonte |
| Coleções reaproveitadas | `HashSet`/`List` como campos, com `Clear()` | — |
| Dados da interface sem query por quadro | Um sistema de "resumo da vila" que publica contagens 2× por segundo; a interface só lê | — |

**Ordem:** etiquetas e coleções (P, já no código atual) → o resto entra como regra da interface nova.

### 4.10 Memória e GC

**Estado atual [código]**

- `gcIncremental: 1` no `ProjectSettings`.
- Backend de script do Windows não definido, logo Mono por padrão. Os perfis de build não mudam isso. **Verificar no editor**.
- Burst 2.0.0, Entities 6.7.0. Sem o pacote de testes de desempenho.
- Fontes de alocação por quadro (lista não exaustiva):
  - `VillagerModel.PaletteOf`, `GearOf` e as strings de partes;
  - `ClipProbe.Owner` em `VillagerModel.Draw` e `ObjectArtRenderSystem.OnUpdate`;
  - nomes de modelo em `FloraRenderSystem`;
  - `GameUI.UpdateNameTags` e `UpdateBalloons`;
  - `Defense.RaidersAround` e `CheckWatch` (`EntityQueryDesc` com arrays);
  - `Lives.HourThoughts` (por hora);
  - `Begin`/`SetStatus` com strings novas (por tarefa);
  - `ColonyLog.Post` com interpolação (por evento, aceitável).
- Save: `GameSave` faz `JsonUtility.ToJson` + `File.WriteAllText` e `EncodeToPNG` da miniatura, tudo síncrono. O autosave é uma vez por dia de jogo (`GameBootstrap`, `_nextAutosave`).

**Recomendações**

| O quê | Como | Fonte |
|---|---|---|
| Meta de zero alocação por quadro na simulação e no desenho | Medir "GC Allocated In Frame" nos cenários e caçar até zero; o GC incremental só reparte a coleta e não a acelera, além de pôr write barriers | [GC incremental](https://docs.unity.com/en-us/engine/6000.0/manual/analysis/performance-memory/managed-memory/incremental-garbage-collection) |
| Alocadores | `Allocator.Temp` no quadro (já é o padrão); trocar `TempJob` dos lotes por `World.UpdateAllocator` (rewindable, liberado sozinho a cada 2 quadros) | [Alocadores](https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/allocators-overview.html) |
| Autosave sem pico | Capturar o estado (o que precisa de `EntityManager`) no quadro e serializar e gravar numa `Task` fora da thread principal; miniatura por `AsyncGPUReadback`. Medir quanto o `Capture` sozinho custa com 100 aldeões | — |
| Vazamentos | Investigar as 56 alocações persistentes de `AUDITORIA_DOTS.md` com rastreamento de pilha (`NativeLeakDetection.Mode = EnabledWithStackTrace`) | — |
| IL2CPP | Gerar o player com IL2CPP e comparar com Mono nos cenários. Atenção a `JsonUtility` e reflexão (o save) e ao tempo de build | Sem número publicado para este caso |

---

## 5. O que não fazer

| Técnica | Por que não aqui |
|---|---|
| **Simulação resumida de quem está longe** (cidades, postos, aldeões fora de vista com menos ticks) | Muda o jogo: H3-1 decidiu "simulado por inteiro". As regiões "só de dados" já não têm malha, e essa é a economia permitida |
| **Pensar menos vezes quem está fora da câmera** | Muda quem pega qual tarefa e quando. Repartir em baldes fixos por id só vale se for **igual para todos**, independente de câmera e de FPS |
| **Passo de simulação maior que 1/30 s** | Os testes de regra rodam a 1/30; um passo maior muda colisões de tempo (golpes, quedas, água) |
| **Pular a água fora da vista** | Represas, rodas e a seca dependem dela; o `WaterKeep` já guarda a água das colunas que saem |
| **GPU Resident Drawer / GPU occlusion do URP** | Não pega `Graphics.RenderMesh*` nem `MaterialPropertyBlock`, e o shader não tem DOTS instancing ([doc](https://docs.unity.com/en-us/engine/current/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/make-object-compatible-gpu-rendering)). Migrar o mundo para GameObjects iria contra a arquitetura |
| **Migrar o desenho para Entities Graphics** | Exige shader DOTS, entidades de render por parte de aldeão e reescrever o atlas de paletas; o ganho sobre lotes em cache não é claro ([doc](https://docs.unity3d.com/Packages/com.unity.entities.graphics@1.2/manual/entities-graphics-performance.html)) |
| **LOD de terreno** (Transvoxel, Distant Horizons) | A névoa corta a vista em 64–192 blocos; LOD de cubos pede costura e gera "pop" no meio da tela |
| **VAT ou skinning para aldeões** | Partes rígidas já vão instanciadas; a regra de sem sobreposição (`ClipProbe`) e a arte que muda pedem as partes separadas |
| **JPS/JPS+, HPA\* completo, D\* Lite, flow fields para tudo** | Ver a tabela "O que não compensa" de `reports/Pathfinding em colônia de voxels.md`. O JPS+ só vale em grade estática de custo uniforme ([Rabin, GDC 2015](https://www.gdcvault.com/play/1022094/)) |
| **`targetFrameRate` sem VSync para "travar" a 100** | No desktop é temporizado por software e pode dar microtravadas; para ritmo liso, VSync ([doc](https://docs.unity3d.com/ScriptReference/Application-targetFrameRate.html)) |
| **Otimizar o visual agora** | Memória "Look first, optimize later": nada de passe de otimização visual enquanto a direção estiver sendo aprovada |

---

## 6. Riscos de jogo e de "pop" visual

| Mudança | Risco | Como testar |
|---|---|---|
| Passo fixo (rec. 2) | Aldeão "andando aos trancos" sem interpolação; ordem de sistemas diferente no quadro sem passo | Bateria `h2` e `construcao` inteiras antes e depois; um teste novo que roda 1 minuto de jogo com o relógio do jogo e com o dos testes e compara o estado (posições, estoque, tarefas) |
| Hora/dia em fatias | Efeito aplicado num instante de jogo diferente; save no meio da fatia | `LivesTests`, `GameSaveTests`; teste novo: salvar no quadro 2 de 8 da fatia e carregar |
| Índices na decisão | Desempate diferente, item esquecido, reserva dupla | `StressTests.ThousandsOfItems_AreHauled_AndNoneIsLost`, `VillagerTests`; teste de paridade: as mesmas 1.000 decisões com varredura e com índice |
| Malha e geração em dois tempos | Buraco de um quadro na borda; quem lê o subchunk logo depois de pedir | `StreamLoadTests`, `VoxelWorldTests`; captura de tela no cenário C comparando quadro a quadro |
| Lotes estáticos de objetos e flora | Peça que muda (porta, cama ocupada, árvore cortada) e não aparece; contorno de seleção some | `GameDemoCapture` (grupo `interface`), `AnimationClipTests` (`ClipProbe`); teste: cortar uma árvore e conferir que some no quadro seguinte |
| Vento no shader | Balanço diferente do atual | Captura lado a lado; o Felipe aprova |
| Frustum culling | Sombra de objeto fora da tela some (a árvore fora da vista projeta sombra dentro) | Alargar o frustum para o passe de sombra (planos da luz) ou uma margem; captura no pôr do sol |
| Cave culling | Câmera rasante ou corte de camada mostra um buraco | Cenário D e câmera a 2° de pitch |
| Vértice compacto | Fissuras ou cor errada | Captura comparada pixel a pixel com o vértice antigo, no mesmo quadro |
| Caminho assíncrono | Aldeão parado um quadro a mais; resposta para tarefa que já mudou | `VillagerMovementTests`, paridade de lote, `GameSaveTests` round-trip de invasão |
| Sombras e presets | Mudança visual | Capturas por preset; o Felipe aprova |

**Regra geral:** cada otimização entra num commit próprio. Passa nos grupos `h2`, `construcao`, `arte` e `desempenho`, e o cenário de medição não pode piorar p99.

---

## 7. Dependências com outras frentes

| Frente | O que esperar dela | O que dá para fazer já |
|---|---|---|
| **Shaders da água e o céu** (outra sessão) | O vértice compacto e o vento no shader mexem em `BlockLitForwardPass.hlsl`; o `BlockWater` usa o mesmo layout de vértice do terreno (`SubchunkWaterMeshJob`) e talvez a `_CameraOpaqueTexture`. Esperar a água fechar antes de trocar o layout ou desligar a textura opaca | Prioridade por distância e pool de malha; frustum culling; malha em dois tempos (não toca shader) |
| **Interface refeita** | As regras de 4.9 entram como requisito da interface nova (sem `Clear()` periódico, `ListView`, `translate` com `DynamicTransform`) | Etiquetas e balões (são do mundo, não das janelas) e coleções reaproveitadas no código atual |
| **Arte dos modelos** (Astra, `MODELOS_PARA_REVER.md`) | O número de partes por aldeão, o modelo simplificado de árvore para a distância e quem projeta sombra dependem da arte final | Cache de `Mesh` por nome, paleta na entidade, lotes por região (independem de qual modelo é) |
| **H4 em diante** (lava, frio, pântano) | A lava usa a lógica da água: o job de água em segundo plano vale para ela | Água em job (4.1) |

---

## 8. Perguntas para o Felipe (só as que mudam o plano)

1. **Passo fixo de 30 Hz na simulação, com o desenho interpolado:** pode? Muda a sensação só se a interpolação falhar, e é o maior ganho do plano. Se não puder, a meta de 100 FPS com 100 aldeões fica improvável, porque a simulação roda 100 vezes por segundo.
2. **Que máquina é a referência para "100 FPS"?** CPU, GPU, resolução e preset (Alto ou Médio). Sem isso não há como fechar o orçamento de GPU.
3. **A distância de vista máxima (12) precisa valer com 100 aldeões a 100 FPS**, ou o alvo é na vista padrão?
4. **IL2CPP no build final** pode? Deixa o build mais lento e pede cuidado com o save em JSON.
5. **Mudanças visuais de desempenho** (sombra a 2048, 2 cascatas no Alto, grama sem sombra, filtro Medium): decide você pela captura, ou ficam a critério de quem otimiza desde que não "pareça diferente"?

---

## 9. Fontes

**Do próprio projeto**

- `AUDITORIA_DOTS.md`: A* × NavBatch, 128 caminhantes, vazamentos
- `reports/Pathfinding em colônia de voxels.md`: ilhas, 1,3 µs/nó, plano de nav grid e o que não compensa
- `PROGRESSO.md`: 12 aldeões a 1,29 ms; 7 moradores a 50,9 FPS, p95 26,3 ms
- `MECANICAS.md`: âncoras, só de dados, busca a pé de 600.000 nós em 0,1–1 s
- `specs/README.md`: H3-1, cidade simulada por inteiro
- Commit `751cedd`: malha a 0,30 ms por subchunk; `WaterFx` a 0,07 ms

**Unity**

- GPU Resident Drawer: https://docs.unity3d.com/6/Documentation/Manual/urp/gpu-resident-drawer.html
- Compatibilidade com o GRD: https://docs.unity.com/en-us/engine/current/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/make-object-compatible-gpu-rendering
- Desempenho do GRD: https://docs.unity.com/en-us/engine/current/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer-performance
- GPU occlusion culling: https://docs.unity.com/en-us/engine/current/manual/analysis/graphics-performance-profiling/in-urp/gpu-culling
- SRP Batcher: https://docs.unity3d.com/Manual/SRPBatcher-Materials.html
- `RenderMeshInstanced`: https://docs.unity.com/en-us/engine/current/script-reference/unityengine/graphics/rendermeshinstanced
- `RenderMeshIndirect`: https://docs.unity.com/en-us/engine/current/script-reference/unityengine/graphics/rendermeshindirect
- Amostra BatchRendererGroup: https://unity.com/blog/engine-platform/batchrenderergroup-sample-high-frame-rate-on-budget-devices
- Entities Graphics, desempenho: https://docs.unity3d.com/Packages/com.unity.entities.graphics@1.2/manual/entities-graphics-performance.html
- `AllocateWritableMeshData`: https://docs.unity.com/en-us/engine/current/script-reference/unityengine/mesh/allocatewritablemeshdata
- `ApplyAndDisposeWritableMeshData`: https://docs.unity3d.com/ScriptReference/Mesh.ApplyAndDisposeWritableMeshData.html
- `SetVertexBufferParams`: https://docs.unity.com/en-us/engine/current/script-reference/unityengine/mesh/setvertexbufferparams
- `MeshUpdateFlags`: https://docs.unity.com/en-us/engine/current/script-reference/unityengine/rendering/meshupdateflags
- `Mesh.Clear`: https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/mesh/clear
- MeshApiExamples (combinar 11.466 malhas: 760 ms → 60 ms): https://github.com/Unity-Technologies/MeshApiExamples
- Mudanças estruturais: https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/concepts-structural-changes.html
- Otimizar mudanças estruturais (números com 1 M entidades): https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/optimize-structural-changes.html
- Componentes ligáveis: https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/components-enableable-intro.html
- ISystem × SystemBase: https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/systems-comparison.html
- Alocadores: https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/allocators-overview.html
- Uso de chunks: https://docs.unity3d.com/Packages/com.unity.entities@1.4/manual/performance-chunk-allocations.html
- Menu do Burst (safety checks): https://docs.unity3d.com/Packages/com.unity.burst@1.8/manual/editor-burst-menu.html
- GC incremental: https://docs.unity.com/en-us/engine/6000.0/manual/analysis/performance-memory/managed-memory/incremental-garbage-collection
- `ProfilerRecorder`: https://docs.unity.com/en-us/engine/6000.0/script-reference/unity/profiling/profilerrecorder
- `FrameTimingManager`: https://docs.unity.com/en-us/engine/6000.0/manual/analysis/graphics-performance-profiling/profile-rendering/frame-timing-manager/manager
- Performance Testing, `Measure.Frames`: https://docs.unity3d.com/Packages/com.unity.test-framework.performance@3.0/manual/measure-frames.html
- Performance Testing, visão geral: https://docs.unity3d.com/Packages/com.unity.test-framework.performance@3.0/manual/index.html
- `targetFrameRate` e VSync: https://docs.unity3d.com/ScriptReference/Application-targetFrameRate.html
- UI Toolkit, desempenho: https://docs.unity.com/en-us/engine/current/manual/best-practice-guides/bpg-uiad-index/optimizing-performance
- `UsageHints.GroupTransform`: https://docs.unity3d.com/ScriptReference/UIElements.UsageHints.GroupTransform.html
- Cascatas de sombra: https://docs.unity3d.com/6000.2/Documentation/Manual/shadow-cascades-performance.html
- Resolução de sombra: https://docs.unity3d.com/Manual/urp/shadow-resolution-urp.html
- Otimização de sombras: https://docs.unity3d.com/Manual/shadows-optimization.html
- `SoftShadowQuality`: https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@14.0/api/UnityEngine.Rendering.Universal.SoftShadowQuality.html

**Voxel e jogos**

- 0fps, meshing: https://0fps.net/2012/06/30/meshing-in-a-minecraft-game/
- binary-greedy-meshing (8 bytes por quad): https://github.com/cgerikj/binary-greedy-meshing
- Nick McDonald, vertex pooling: https://nickmcd.me/2021/04/04/high-performance-voxel-engine/
- Sodium, `CompactChunkVertex` (20 bytes): https://raw.githubusercontent.com/CaffeineMC/sodium/dev/common/src/main/java/net/caffeinemc/mods/sodium/client/render/chunk/vertex/format/impl/CompactChunkVertex.java
- Checchi, cave culling: https://tomcc.github.io/2014/08/31/visibility-1.html e https://tomcc.github.io/2014/08/31/visibility-2.html
- Hitchman, visibilidade no Sodium: https://cod.ifies.com/voxel-visibility
- Transvoxel: https://docs.rs/transvoxel
- RimWorld, alcançabilidade: https://ludeon.com/blog/2013/07/reachability-at-last
- RimWorld Internals #003: https://devizomb.github.io/Rimworld-Internals/003-parallel-safe-code-en.html
- RimWorld ticks (wiki da comunidade): https://rimworldwiki.com/wiki/Ticks
- Dwarf Fortress (Tarn Adams): https://stackoverflow.blog/2021/07/28/700000-lines-of-code-20-years-and-one-developer-how-dwarf-fortress-is-built/
- Factorio FFF #317: https://www.factorio.com/blog/post/fff-317
- Oxygen Not Included, entrega espalhada em quadros: https://steamcommunity.com/games/457140/announcements/detail/1590258590945977141
- Timberborn Update 7: https://steamdb.info/patchnotes/18607236
- Going Medieval 1.0.100: https://foxyvoxel.io/2026/06/09/patch-notes-1-0-100/
- Stonehearth Alpha 12 (IA em C++, Subspace Pathfinder): https://stonehearth.fandom.com/Alpha_12_dev-2647
- Starlight: https://gist.github.com/Spottedleaf/6cc1acdd03a9b7ac34699bf5e8f1b85c
- Lithium: https://github.com/CaffeineMC/lithium-fabric
- CristianQiu, A* em jobs (500 agentes): https://github.com/CristianQiu/Unity-Pathfinding-Jobs-StressTest/blob/master/README.md
- Rabin, JPS+ (GDC 2015): https://www.gdcvault.com/play/1022094/
- HPA\*: https://webdocs.cs.ualberta.ca/%7emmueller/ps/hpastar.pdf
- VAT em multidão: https://80.lv/articles/6-000-agents-on-one-game-thread-novel-high-performance-framework-for-gpu-driven-crowd-systems/

**Sem fonte primária encontrada:**

- o post da Radiant sobre o lag do Stonehearth com muitos hearthlings (só as notas do Alpha 12);
- cache de sombra no URP;
- Burst safety checks em player IL2CPP;
- detalhes técnicos de Vintage Story, Distant Horizons e Teardown;
- "8 bytes por vértice" do Vercidium como fonte primária;
- a causa do "FPS death" do Dwarf Fortress dita pelo desenvolvedor.

Afirmações marcadas com (b) foram vistas só no trecho da busca, sem abrir a página.
