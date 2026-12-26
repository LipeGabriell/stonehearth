# Otimização: análise e plano

Base: commit `f2ee7a18`. Meta do Felipe: 100 aldeões a 100 FPS na vista de longe, sem perder mecânica nem fluidez. Piso: 40 aldeões a 60 FPS. Máquina: i7-9700K (8 núcleos, 8 threads), 32 GB, RTX 4060, 1920×1080 a 143 Hz, preset Alto.

Nada foi medido para este documento, porque a máquina estava ocupada. Cada número traz a sua origem:

- **[medido]**: saiu de um teste do repositório, com a origem ao lado. Quase todos são do **editor**, com checagens de segurança ligadas. Servem para comparar partes entre si, não para prever o FPS do jogo gerado.
- **[código]**: lido no código, com arquivo e função.
- **[estimado]**: conta ou julgamento meu. Precisa de medida antes de virar decisão.

"Logs de teste" são os `unity.log` e `resultado.xml` que `Tools/build/testar.ps1` deixa em `%TEMP%\Aconchego-*` (18 a 22/12).

**A lacuna principal:** não achei nenhuma medida do jogo gerado (o .exe), nem da vista de longe, nem de 100 aldeões. O único FPS com imagem registrado é o de `PROGRESSO.md` (linha 213): 7 moradores, 50,9 FPS de média e p95 de 26,3 ms, em 1080p, no editor [medido]. A primeira tarefa é preencher essa lacuna (seção 5).

---

## 1. Diagnóstico

### 1.1 Resumo

1. **O gargalo provável é a thread principal da CPU, não a placa de vídeo.** Quase toda a simulação e toda a montagem do desenho são C# gerenciado, numa thread só, a cada quadro.
2. **Parte grande do custo de decisão é busca de caminho que falha e se repete.** No cenário de 40 aldeões, as buscas somam de 4,4 a 4,8 ms dos 10,7 a 11,9 ms do quadro, com uma busca falhada por quadro [medido].
3. **Os pedaços demoram ao voar por três causas somadas:** cota de carga por quadro, cota de malha por quadro e fila de malha sem prioridade. Refazer 32 malhas já ocupa de 9 a 10 ms do quadro.
4. **O desenho recolhe tudo de novo a cada quadro:** cada aldeão, árvore, tufo e móvel recalcula matriz, nome de modelo e lote, sem corte por tela, e gera lixo de memória.
5. **Os picos vêm de trabalho concentrado num quadro só:** virada de hora e de dia, salvamento automático com foto, criação das vilas e religação das ilhas de navegação.

### 1.2 O laço de simulação

| Fato | Onde | Marca |
| --- | --- | --- |
| A simulação roda uma vez por quadro desenhado, com `dt` variável. A 100 FPS ela custa 100 vezes por segundo; a 50, 50. | `ColonyClock.DeltaTime` (`Construction/Colony.cs`), usado por todos os sistemas | [código] |
| São cerca de 45 sistemas em `SimulationSystemGroup`; o miolo fica em `VoxelWorldSystemGroup`, nesta ordem: streaming, obras, estoque, aldeões, viagem e postos, edição de voxel, água, lava, mecânica. | `SubchunkStreamingSystem.cs` e os atributos `UpdateAfter`/`UpdateBefore` | [código] |
| Jobs existem, mas quase todos são esperados na linha seguinte (`Schedule(...).Complete()`). Usam os núcleos, mas a thread principal fica parada. | `VillagerSystem.FlushWalks` e `FlushHaulRoutes`, `WildFaunaSystem`, `StockSystem`, `SubchunkStreamingSystem.OnUpdate`, `SubchunkRenderSystem.RebuildDirty` | [código] |
| A exceção boa é a rota de viagem longa, que corre em segundo plano e é recolhida depois. É o modelo a copiar. | `TravelSystem` (`_pending`, `WalkPlanJob`) | [código] |
| Fora dos testes há 576 linhas com `ToEntityArray` e 821 com `CreateEntityQuery`; em Colony, Construction, Mechanics e Client, 3 127 `GetComponentData`. Não há `EntityCommandBuffer`. | contagem por busca de texto | [código] |
| A água roda em Burst, mas na thread principal (`.Run()`), 8 passos por segundo, no máximo 4 por quadro e 16 384 células por passo. | `WaterSimulationSystem.OnUpdate` | [código] |

**Achado à parte: a velocidade do jogo parece contar em dobro.** `GameUI.SetSpeed` põe `Time.timeScale = scale` **e** `ColonyClock.TimeScale = scale`. O `UpdateWorldTimeSystem` do pacote Entities lê `Time.deltaTime`, que já vem multiplicado por `timeScale`; depois `ColonyClock.DeltaTime` multiplica de novo. Pela leitura, 2× anda 4× e 3× anda 9×; ½× anda ¼ [código, a confirmar em jogo]. Os testes não veem isso, porque só mexem no relógio da colônia. Importa aqui porque, a 3×, os aldeões decidem, andam e gastam caminho 9 vezes mais rápido por segundo real. Corrigir muda o ritmo que o Felipe conhece, então é pergunta (seção 7), não conserto automático.

### 1.3 Aldeões

**O que já se mediu** (editor, só simulação, sem imagem):

| Cenário | Média por quadro | Pior quadro | Origem |
| --- | ---: | ---: | --- |
| 12 aldeões, só `VillagerSystem` | 1,6 a 2,3 ms (rodadas normais) | 17 a 53 ms | `[Scale]`, `GameScenarioTests` |
| 24 na vila e 6 num posto | 2,4 a 3,2 ms | 25 a 78 ms | `StreamLoadTests` |
| Capital de 24 e duas cidades de 12 | 2,9 a 3,5 ms | 35 a 191 ms | `CityLoadTests` |
| 20 carregadores e 3 000 itens, a 4× | 2,7 a 3,6 ms | 17 a 62 ms | `StressTests` |
| 40 aldeões de todos os ofícios, a 4×, primeiros 450 quadros | **10,7 a 11,9 ms**, sendo 9,2 a 10,2 de `VillagerSystem` | não registrado | `StressTests` |

Todos [medido]. Três ressalvas:

- O teste dos 40 **não chega ao fim** nas rodadas que achei: falha com um aldeão dentro da rocha no quadro 900 (log de 18/12). O orçamento que ele deveria vigiar está sem vigia.
- Em 22/12 às 13h34 os mesmos testes deram de 7 a 11 ms. Pelo horário, a máquina tinha outras rodadas; não uso esses valores.
- O número da `AUDITORIA_DOTS.md` (128 caminhantes, 44 ms; 46,6 ms em 22/12) **exagera a caminhada comum**. O teste corre num salão subterrâneo, onde cada célula nova dispara `Exploration.Reveal`, uma varredura gerenciada de 7 passos. Na superfície isso só ocorre ao entrar em região nova. O número vale para mineiros, não para a vila.

**De onde vem o custo:**

- **Buscas que falham e se repetem.** `StartWalk` pergunta antes às ilhas (`NavIslands.Ask`) e guarda a falha (`_noWay`). `TrySites` e `TryDig` (`VillagerJobs.cs`) **não fazem nem um nem outro**: chamam `Nav.FindPath` direto, até 3 vezes por obra e até 8 por escavação. No teste dos 40: 2,9 buscas por quadro, 1,0 falhada, cada falha com 2 779 nós [medido]. Não provei que todas vêm de obras; é o caminho sem proteção que o código mostra.
- **A falha também atrasa a vila.** O limite é de 3 000 nós por quadro (`PathBudget`). Uma falha de 2 779 quase o esgota, e os outros aldeões sem tarefa esperam o quadro seguinte. Com 100, isso vira gente parada [código; efeito estimado].
- **A rota achada é jogada fora.** `TrySites` busca só para saber se dá; `DoBuild`, passo 2, chama `StartWalk` e busca de novo [código].
- **`UpdateNeeds` roda inteiro por aldeão a cada quadro.** Lê e grava necessidades, passa por poções, doença, calor, lava e miasma, faz cerca de 20 `Thoughts.Set` (cada um varre a lista de pensamentos) e grava o histórico de humor [código].
- **`WorkSpeed` é refeito por quadro para quem trabalha**, incluindo a pergunta de luz da caverna (`DeepLight.For`) [código].
- **`Decide` é uma fila de mais de 60 tentativas**, muitas com lista própria de bichos, cercados, pilhas ou peças. `TryHaul` cruza itens no chão com pilhas. `StockpileOps.Drop` percorre todos os itens do chão a cada item largado [código].
- **`ReleaseAll` varre as tabelas de reserva inteiras** e cria duas listas a cada tarefa terminada [código].

### 1.4 Mundo: por que os pedaços demoram ao voar

A câmera anda a `0,9 × distância` blocos por segundo, com Shift ×2,5 (`CameraRig.Update`). Na vista "muito longe" o raio é de 12 colunas; cruzar uma coluna de 16 blocos pede 25 colunas novas.

| Situação | Colunas pedidas por segundo | Entregues a 60 FPS | Entregues a 100 FPS |
| --- | ---: | ---: | ---: |
| Zoom 55, sem Shift | 77 | 180 | 300 |
| Zoom 55, com Shift | 193 | 180 | 300 |
| Zoom 200, sem Shift | 281 | 180 | 300 |
| Zoom 200, com Shift | 703 | 180 | 300 |

Conta sobre `StreamRules.CameraColumnsPerFrame = 3` [código], voando num eixo; na diagonal a demanda é maior. **Primeira causa:** a cota é por quadro, não por tempo. Quanto pior o FPS, mais devagar o mundo aparece.

**Segunda causa: a malha.** `SubchunkRenderSystem.MaxMeshesPerUpdate = 32`. Cada subchunk novo marca os seis vizinhos para refazer (`SubchunkDirty.MarkFaceNeighbours`). Com 5 a 6 camadas por coluna, três colunas novas pedem perto de 50 malhas por quadro, contra 32 permitidas [estimado]. Um mesmo pedaço pode ser malhado várias vezes conforme os vizinhos chegam.

**Terceira causa: a ordem.** `RebuildDirty` pega os 32 primeiros de `_dirtyQuery.ToEntityArray`, na ordem de armazenamento. Um pedaço na frente da câmera pode esperar atrás de outro que a névoa cobre [código].

**O custo por quadro é alto.** Cada malha custa de 0,285 a 0,315 ms de parede (`MeshBenchmarkTests`, 248 pedaços, editor) [medido]. Trinta e duas dão **de 9 a 10 ms**, com a thread principal esperando. Sozinho isso ocupa o quadro da meta. Aumentar as cotas sem tirar a espera só troca demora por engasgo.

Outros pontos:

- `RequestLoadAroundSurface` agenda e espera um job **por coluna** pedida e repete a tabela de sítios que o streaming calcula depois [código].
- `NavIslands` só responde quando a fila de colunas está vazia. Voando, ou logo após uma edição, quase toda pergunta volta "não sei" e a busca completa roda [código].
- Quando a fila esvazia, `NavIslands.UpdateNow` religa todas as colunas pendentes **sem limite de tempo**, e `LinkColumn` copia o conjunto inteiro de ligações para cada uma [código]. Candidato forte a engasgo depois de um voo.
- `FloraRenderSystem.RegionSites` e a cobertura do chão varrem uma região inteira, com espera, na primeira vez que ela entra na vista. As tabelas nunca são esvaziadas [código].
- Cavar custa pouco: um mineiro, 1,1 a 1,4 ms de mediana por quadro; dez trabalhadores, 2,2 a 2,5 ms (`[EditBench]`, editor) [medido].

### 1.5 Desenho

**Terreno.** Um `Graphics.RenderMesh` por subchunk não vazio (`SubchunkRenderSystem.Draw`). A malha gulosa já é muito boa: 14 876 triângulos em 248 pedaços, 60 por pedaço [medido, `MeshBench`]. Na vista de longe são cerca de 3 400 pedaços e 200 mil triângulos, pouco para a RTX 4060 [estimado]. **O problema é a quantidade de chamadas**, não de vértices: provavelmente de 1 300 a 2 900 por quadro [estimado], repetidas em cada passe. Além disso:

- A área carregada é um quadrado de 25 × 25 colunas (625), e a margem de descarga chega a 31 × 31 (961). A névoa fecha num **disco** de 12 colunas de raio, cerca de 450. Entre um quarto e metade do terreno é enviado totalmente coberto pela névoa [código, conta].
- Cada pedaço carregado cria duas `Mesh`, terreno e água, mesmo vazias, e o laço percorre todas a cada quadro [código].

**Aldeões.** De 7 a 11 peças cada (`VillagerModel.Draw`), com cerca de 7 a 8 mil triângulos (contei as faces dos `.vox`: cabeça 1 720, cabelo de 2 900 a 3 800, tronco 912, botas 688, mãos 640) [código, contagem]. Cem aldeões dão perto de 750 mil triângulos **por passe**. O `VoxMesher` faz um quadrado por face de voxel, sem fundir.

- Na câmera mais afastada (200 blocos), um voxel de modelo ocupa 0,65 pixel; a 55 blocos, 2,4 pixels [conta]. De longe se paga por triângulos menores que um pixel.
- `PaletteOf` monta uma chave de texto e um dicionário de 17 cores **por aldeão por quadro**, antes de olhar o cache. `ClipProbe.Owner = $"..."` cria outro texto por aldeão e por peça, mesmo sem ninguém gravando [código].
- O atlas de paletas tem 128 lugares e nunca devolve nenhum (`VoxArt.SlotOf`). Cada troca de ofício ocupa outro. Com 100 aldeões, viajantes e vizinhos ele enche, e daí cada **peça** vira uma chamada separada [código]. É uma queda de FPS que só aparece em partida longa.

**Flora e cobertura do chão.** Por quadro, para cada planta ao alcance: confere o voxel, monta o nome do modelo como texto novo, calcula a inclinação do vento na CPU e refaz a matriz (`FloraRenderSystem`, `GroundCoverRenderSystem`) [código].

- `RenderMeshInstanced` corta e ordena todas as cópias **como um objeto só** [F1]. Os lotes cobrem a área toda, então árvores atrás da câmera e fora de cada cascata são processadas do mesmo jeito.
- `VoxArt.DrawInstanced` liga sombra sempre: cada tufo de grama entra nas quatro cascatas [código].
- As árvores só aparecem até 96 blocos do foco, mesmo com vista de 192 [código]. Hoje a "vista de longe" tem terreno sem árvores na metade de fora. Levá-las até o fim custa mais (pergunta na seção 7).

**Passes do URP no Alto** (`PC_RPAsset`, `PC_Renderer`, `GameSettings.Apply`):

- Forward+, HDR, MSAA 4×, sombra de 130 blocos em 4 cascatas de 4 096, sombra suave no nível máximo [código].
- SSAO em resolução cheia com fonte Depth Normals, o que exige um passe que **redesenha toda a geometria opaca** [F2]. O efeito some a 100 blocos do olho (`Falloff: 100`; `SSAO.hlsl` do pacote). Com a câmera a mais de 100 blocos de tudo que se vê, passe e efeito são pagos sem mudar um pixel [código].
- Textura opaca e de profundidade ligadas para todos. Nenhum shader do jogo lê as duas pelo nome [código]; confirmar no Frame Debugger que nenhum recurso do URP as usa.
- Com a câmera no zoom máximo, o chão fica a mais de 130 blocos e não recebe sombra, mas os lotes instanciados ainda podem entrar no passe [código; custo a medir].

**Móveis e máquinas.** `ObjectArtRenderSystem` refaz o índice de ocupação, os estados e as matrizes de todas as peças por quadro, sem corte por tela. Cada porta percorre todos os aldeões [código].

### 1.6 Interface

- Etiquetas de nome, balões e marcas de tarefa rodam a cada quadro (`GameUI.Update`) e mudam `style.left` e `style.top`, que podem forçar novo cálculo de layout. O manual recomenda `translate` com `UsageHints.DynamicTransform` [F3]. O projeto não usa nenhuma dica de uso [código].
- Há uma etiqueta por aldeão mesmo escondida, e um `HashSet` e uma lista novos por quadro [código].
- O HUD se refaz a cada 0,4 s. Uma **janela aberta é apagada e montada de novo a cada 1,2 s** (`RefreshHud`, `RenderWindow`) [código].
- O texto do F3 vem ligado e, a cada meio segundo, percorre todos os subchunks carregados (`StreamAnchorSystem.Counts`). O medidor atrapalha o que mede [código].

### 1.7 Picos e trabalho periódico

| O que | Tamanho conhecido | Onde |
| --- | --- | --- |
| Primeira atualização de `TownSystem` (cria as vilas) | ~1 800 ms no teste sem aquecimento [medido; a causa é leitura minha] | `TownSystem.CreateTowns` |
| Laços, uma vez por hora de jogo, 60 aldeões | cerca de 7 ms por hora na média, pior hora 20 a 34 ms [medido] | `LivesSystem`, `Bonds.Hour` |
| Mancha do pântano que cresce | 1,7 a 2,3 ms por pedaço nas rodadas quentes, 18 ms numa delas; até 6 por quadro [medido] | `SwampSystem` |
| Salvar 40 aldeões e 36 objetos | 8 a 62 ms, com pouquíssimas edições [medido] | `GameSave.Save` |
| Foto do save: desenha a câmera de novo, lê da placa e comprime PNG | não medido | `GameBootstrap.TakePicture` |
| Virada do dia: frutas, laços, mancha, vilas e save | não medido em conjunto | vários |
| Planejar a caravana da vizinha: até 8 buscas seguidas | não medido | `Trade.ArrivalRoute` |

`TownRankSystem` conta **quadros** (a cada 60): a 100 FPS atualiza mais vezes que a 50 [código]. O pior quadro de 35 a 191 ms da `CityLoadTests` continua sem causa conhecida; o teste não diz o sistema.

### 1.8 Memória

O coletor é incremental (`gcIncremental: 1`): reparte a coleta, mas não a torna mais barata, e a recomendação do Unity é ficar perto de zero alocação por quadro [F4]. As fontes por quadro que achei: paletas e textos por aldeão, nomes de modelo por árvore e planta, conjuntos e listas da interface, listas de `ReleaseAll`. Minha estimativa é de 200 a 500 KB por quadro com 100 aldeões numa mata [estimado].

### 1.9 Projeto e build

- O executável usa **Mono**: `scriptingBackend` só define Android, e no desktop o padrão é Mono [F5]. O módulo IL2CPP do Windows **não está instalado** nesta máquina (só há variações `mono` na pasta do editor).
- O `Player.log` mostra Direct3D 12 com `SplitJobs`; os testes com imagem forçam Direct3D 11 sem thread de desenho (`testar.ps1`). **O FPS dos testes não representa o jogo.**
- O VSync vem ligado. Num monitor de 143 Hz sem taxa variável, quem não fecha 7 ms por quadro tende a alternar entre 143 e 71,5. **Cem FPS estáveis só aparecem com G-Sync/VRR ou com VSync desligado e limite.**

---

## 2. Orçamento de quadro

Cena: 100 aldeões, vista de 12 colunas, preset Alto, velocidade 1×, câmera parada ou em voo normal. Metas de projeto, não previsões.

| CPU, thread principal | ms |
| --- | ---: |
| Aldeões: necessidades, decisão, tarefas, movimento | 2,5 |
| Resto da simulação: água, defesa, fauna, estoque, obras, mecânica, eventos | 1,0 |
| Streaming e entrega de malhas (teto por tempo) | 1,0 |
| Recolher o desenho: aldeões, objetos, flora, partículas | 1,5 |
| URP: corte e gravação dos passes | 1,5 |
| Interface | 0,8 |
| Motor, entrada, som, coleta de lixo | 0,7 |
| Folga | 1,0 |
| **Total** | **10,0** |

| Placa de vídeo | ms |
| --- | ---: |
| Sombras | 1,5 |
| Profundidade, normais e SSAO | 1,5 |
| Opacos com MSAA 4× | 2,8 |
| Água, chuva e transparentes | 0,8 |
| Pós-processamento e interface | 0,9 |
| Folga | 2,5 |
| **Total** | **10,0** |

Thread de desenho: até 6 ms.

### A meta é alcançável?

**40 aldeões a 60 FPS: sim, com boa confiança.** A simulação de 48 pessoas em três lugares custa de 3 a 3,5 ms no editor [medido]. Tirando as buscas repetidas e a espera da malha, o que sobra cabe em 16,6 ms.

**100 aldeões a 100 FPS, a 1×: possível, mas não garantido.** Extrapolando em linha reta os 60 a 70 µs por aldeão da `CityLoadTests`, 100 aldeões pedem de 6 a 7 ms de simulação no editor [estimado]. O jogo gerado não carrega as checagens do editor e deve ser mais rápido, mas **não sei quanto**. Para caber em 2,5 ms é preciso todo o bloco A abaixo, parte do B e, provavelmente, IL2CPP. Eu prometeria a média de 100 FPS só depois das medidas da seção 5, e trataria o p95 em 100 FPS como objetivo final.

**100 aldeões a 100 FPS a 3×: não prometo.** Se a velocidade de fato conta em dobro (1.2), 3× é nove vezes o trabalho por segundo. Corrigida, continua sendo três vezes. Alvo razoável para 3×: 60 FPS.

**Observação de regra:** `MECANICAS.md` limita a imigração a 20 moradores na vila, 12 por cidade e 6 por posto. Mesmo com quatro cidades cheias são 68, fora nascimentos. A cena de 100 precisa ser montada por comando, e convém saber se o Felipe quer subir esses tetos.

---

## 3. As otimizações, em ordem de retorno

Esforço: P (pequeno), M (médio), G (grande). Ganhos sem marca de medida são estimativas.

### Bloco A: maior retorno, menor risco

**A1. Parar de repetir buscas de caminho sem saída** · esforço P/M · risco baixo
- **O quê:** `TrySites` e `TryDig` perguntam primeiro a `NavIslands` e usam a memória `_noWay`. A rota achada passa para `DoBuild`, em vez de ser buscada de novo.
- **Onde:** `VillagerJobs.cs` (`TrySites`, `TryDig`, `DoBuild`), `VillagerSystem.PrepareRoute`/`ApplyRoute`.
- **Ganho:** até 4 ms dos 11 no cenário dos 40, se as falhas vierem mesmo daí. Melhora também a prontidão dos aldeões.
- **Não pode quebrar:** o andaime nasce quando a obra é inalcançável. A resposta "não" das ilhas precisa contar como inalcançável e seguir para o andaime. Terreno alterado libera nova tentativa.
- **Teste:** `ConstructionAndMechanicsTests`, `VillagerTests.Villagers_BuildAHouse`, `Islands` e um novo: obra num platô isolado ganha andaime no mesmo prazo de hoje. Contar `Nav.Failures`.

**A2. Streaming por prioridade e por tempo, sem espera** · esforço M/G · risco médio
- **O quê:** (1) cota em milissegundos, não em colunas ou malhas; (2) fila única por distância ao foco, com o que está à frente do voo primeiro; (3) disco em vez de quadrado; (4) malhar um pedaço só quando os vizinhos de lado já chegaram, ou uma vez com borda provisória; (5) agendar geração e malha num quadro e recolher no seguinte.
- **Onde:** `StreamAnchorSystem.LoadRings`, `SubchunkStreamingSystem.OnUpdate`, `SubchunkRenderSystem.RebuildDirty`, `RequestLoadAroundSurface`.
- **Ganho:** tira os 9 a 10 ms de espera durante o voo e reduz as malhas repetidas. É a resposta direta ao que o Felipe viu.
- **Risco:** job lendo voxel enquanto alguém edita. O código já prevê isso: comparar `SubchunkVersion` e jogar fora a malha velha. **Edição do jogador continua no mesmo quadro**, por caminho próprio, para cavar não ganhar atraso.
- **Começar por:** itens 1 a 3, que não mudam a dependência dos jobs.
- **Teste:** `StreamAnchorTests`, `StreamLoadTests` e um novo: voo reto a 180 blocos/s, medindo a idade do pedaço visível mais atrasado.

**A3. Corte pela névoa e terreno em blocos maiores** · esforço M · risco baixo
- **O quê:** (1) não enviar o que está além do raio em que a névoa fecha; vale para terreno, água, objetos, flora e aldeões; (2) juntar os pedaços de cada 2 × 2 ou 4 × 4 colunas numa malha só fora da área em edição; (3) não criar `Mesh` para pedaço vazio.
- **Onde:** `SubchunkRenderSystem.Draw`, `EdgeFog`, `FogRules`.
- **Ganho:** (1) corta de um quarto a metade do terreno enviado, **sem mudar um pixel**; (2) divide as chamadas restantes por 4 ou mais.
- **Risco:** (1) é seguro com folga de uma coluna, e deve excluir sombra vinda de fora do disco. Em (2), bloco grande demais encarece cavar; por isso a área em edição fica separada.
- **Teste:** `FogCapture` antes e depois, comparando pixels; `DrawCounts.Terrain`.

**A4. Desenho dos aldeões sem lixo e sem estouro de atlas** · esforço P · risco baixo
- **O quê:** guardar paleta e modelos por aldeão e refazer só quando ofício, rosto ou equipamento mudar; `ClipProbe.Owner` só quando grava; devolver os lugares do atlas e aumentá-lo; pular quem está fora da tela e não projeta sombra nela.
- **Onde:** `VillagerModel.PaletteOf`/`Draw`, `VoxArt.SlotOf`, `BlockLitForwardPass.hlsl` (`PALETTE_SLOTS`).
- **Ganho:** some com a maior fonte de lixo que achei e evita milhares de chamadas soltas em partida longa.
- **Teste:** `AnimationClipTests` (depende de `ClipProbe`), `ArteCapture`, e um novo que troca o ofício de 150 aldeões e confere que nenhuma peça sai avulsa.

**A5. SSAO, sombras e texturas do URP** · esforço P · risco baixo, com aprovação visual
- **O quê:** desligar o SSAO quando nada visível está a menos de 100 blocos do olho; testar meia resolução e fonte Depth; tirar a sombra de tufos, flores e frutas; desligar as texturas opaca e de profundidade se o Frame Debugger confirmar; pular o passe de sombra quando nada visível está ao alcance.
- **Ganho:** no zoom afastado, elimina um redesenho completo da cena. Os três primeiros são os mais certos.
- **Risco:** o primeiro e o último não mudam a imagem. Os outros precisam de par de capturas para o Felipe.

**A6. Flora e cobertura do chão por região** · esforço M · risco baixo
- **O quê:** guardar a lista de matrizes por região de 32 blocos e refazer só quando um voxel dela mudar; um lote por região, com `worldBounds` próprio, para cortar pela câmera e pela cascata; vento no shader; varredura de região nova em segundo plano; esquecer regiões distantes.
- **Onde:** `FloraRenderSystem`, `GroundCoverRenderSystem`, `VoxArt.DrawInstanced`, `Wind`.
- **Ganho:** tira da CPU um laço por planta por quadro e dá corte de verdade à flora.
- **Não pode quebrar:** fruta por estágio, árvore derrubada no mesmo quadro, corte de vista, contorno sob o mouse, mancha do pântano. A copa e a fruta precisam continuar juntas no vento.
- **Atenção:** regiões menores fazem mais chamadas. Medir 32 contra 64.

**A7. Espalhar os picos** · esforço M · risco médio
- **O quê:** hora e dia viram fila com teto por quadro, em ordem fixa; save em duas partes (copiar os dados num quadro, escrever em segundo plano) e foto com leitura assíncrona, em quadro diferente; religação de `NavIslands` com teto e atualização só das ligações da coluna; criação das vilas durante a tela de carga.
- **Risco:** regra diária que depende de outra precisa manter a ordem. O save deve ser retrato de **um** instante: a cópia não pode ser fatiada, só a escrita.
- **Teste:** `GameSaveTests`, `LivesTests`, `TownTests`, e um teste do maior quadro nas 48 horas seguintes.
- **Referência:** a Klei fez isso em Oxygen Not Included para tirar "um pico a cada segundo" [F6].

**A8. Interface que não recalcula layout** · esforço M · risco baixo
- **O quê:** `translate` e `DynamicTransform` em etiquetas, balões e marcas; criar etiqueta só para quem aparece e reaproveitá-la; atualizar os valores da janela aberta, em vez de apagá-la; F3 desligado de fábrica e com contagem mantida pelo sistema.
- **Ganho:** pequeno na média, visível com muitos balões ou janela aberta.
- **Teste:** grupos `interface` e `hud`. Começar pelas janelas Moradores e ficha.

### Bloco B: necessário para os 100 aldeões

**B1. Necessidades e humor em fatias, depois em Burst** · esforço M, depois G · risco médio
- **O quê, passo 1:** cada aldeão atualiza necessidades e pensamentos a cada poucos quadros (alvo de 10 por segundo), com o tempo acumulado, em rodízio. Movimento, trabalho, combate, lava e veneno seguem por quadro.
- **Passo 2:** mover para `IJobEntity` com Burst só a parte de números. Efeitos (morrer, avisar, criar item) saem numa lista, aplicada na thread principal na mesma ordem.
- **Por que a regra não muda:** fome, sono e vida são proporcionais ao tempo, e a chance de adoecer já é `1 − (1 − p)^tempo`, que dá o mesmo com passos maiores (`VillagerSystem.Catch`). O que muda é o instante de cruzar um limite, em até 0,1 s de jogo a 1×.
- **Ganho:** o passo 1 deve cortar a maior parte de `UpdateNeeds`; é o melhor custo-benefício da simulação depois de A1.
- **Teste:** rodar um dia de jogo com e sem fatias e comparar fome, sono, vida e humor com tolerância; `LivesTests`, `DroughtAndIllnessTests`, `FrostTests`, `SwampTests`.

**B2. Caminhos em segundo plano para todas as tarefas** · esforço M/G · risco médio
- **O quê:** estender a quase todas as tarefas o que o transporte já faz com `NavBatch`: pedir, seguir a vida, receber depois. O ganho do lote já é conhecido: 128 rotas caem de 77,4 para 13,1 ms (editor) [medido, 22/12]. Recolher no quadro seguinte tira também a espera.
- **Risco:** o mundo muda durante o cálculo. Ao receber, conferir tarefa, posição, reserva e versão do terreno. Defesa e fuga continuam imediatas.
- **Efeito em jogo:** de 1 a 2 quadros para sair andando.
- **Referência:** RimWorld 1.6 refez a busca de caminho em lote, com várias threads e Burst [F7].

**B3. Índices no lugar de varreduras** · esforço M · risco médio
- **O quê:** uma foto por quadro do que as decisões perguntam: vagas por item e assentamento, itens no chão por região, estações por tipo, bichos por região, camas livres. Reservas com lista por dono. Trocar `CreateEntityQuery` dentro dos laços por consultas guardadas.
- **Não pode quebrar:** desempate (o mais perto, a prioridade da pilha) e reserva única. Manter a varredura antiga em teste, comparando as escolhas.

**B4. IL2CPP no jogo final** · esforço P para tentar, M para fechar · risco baixo
- **O quê:** instalar o módulo IL2CPP do Windows, gerar a build final com ele e comparar com Mono na mesma cena. O Unity recomenda IL2CPP para partida mais rápida e desempenho mais previsível [F5].
- **Por que aqui vale:** o grosso do custo é C# gerenciado, exatamente o que muda. Não toca em regra.
- **Custo:** builds mais demoradas. Usar só na final; o editor segue em Mono. Pode subir para o topo da lista se a medida confirmar.
- **CoreCLR não:** no Unity 6.7 é experimental e "não serve para produção" [F8].

**B5. Modelos mais leves de longe** · esforço M · risco visual médio
- **O quê:** segunda versão de cada modelo, gerada na importação, com faces fundidas e voxels de 2 × 2 × 2, usada quando o voxel do modelo fica abaixo de 1 pixel. Primeiro cabelo, cabeça, copas e máquinas grandes (há peça com 47 mil triângulos, a fonte).
- **Ganho:** reduz muito os triângulos de aldeões e árvores no zoom afastado, em todos os passes. Só vale antes dos outros itens se a placa for o limite.
- **Não pode quebrar:** cor média e silhueta. A sombra pode usar a versão leve bem antes.

**B6. Objetos parados guardados** · esforço M · risco baixo
- **O quê:** móveis, cercas e paredes de janela ficam em lotes por região, refeitos quando a peça muda. Só o que se mexe é recalculado. A porta consulta uma grade de aldeões.
- **Onde:** `ObjectArtRenderSystem`, `ColonyRenderSystem.DrawStockpile`.

### Bloco C: o que o Felipe citou, e quanto vale aqui

| Técnica | Vale quanto aqui | Por quê |
| --- | --- | --- |
| **Culling por névoa e distância** | **Muito** (A3) | Até metade do terreno é enviado já coberto. |
| **Culling por tela** | **Muito para flora, aldeões e móveis; já existe no terreno** | O Unity corta cada `RenderMesh` pela caixa dele, mas os lotes instanciados entram inteiros [F1]. |
| **Culling por sombra** | **Bastante** (A5, A6) | Caixas por região e grama sem sombra aliviam as quatro cascatas. |
| **Culling por oclusão** | **Pouco agora** | A câmera olha de cima, e caverna não explorada já nem é malhada (`SubchunkMeshJob.FillHidden`). O grafo de visibilidade do Minecraft rende em cena cheia de cavernas vista de dentro [F9]. Reavaliar se o corte subterrâneo pesar. |
| **Vertex compression** | **Pouco** | O vértice tem 32 bytes e caberia em 12 a 16, mas o terreno tem só uns 200 mil triângulos, perto de 13 MB [estimado]. Economiza memória e envio, quase nada de quadro. Índices de 16 bits são ganho fácil junto de A2. Escadas e andaimes têm posições quebradas e impedem o formato mais compacto. |
| **Object pooling de chunks** | **Médio** | Reaproveitar `Mesh` ao descarregar evita criar e destruir centenas em voo. O maior ganho vem de não criar as vazias (A3). As entidades de subchunk podem ser reaproveitadas também, mas só se o perfil apontar mudança estrutural. Fazer dentro de A2. |
| **Burst e DOTS** | **Muito, no lugar certo** (B1 a B3) | O pesado já está em Burst: geração, malha, água, A*. Falta a parte de números dos aldeões e tirar as esperas. |
| **Shaders** | **Médio** | O Block Lit é o Simple Lit do URP com luz por bloco. O alívio está em passes (A5), sombra suave um nível abaixo e variantes a menos na build. Medir na placa antes. |
| **BatchRendererGroup** | **Médio, depois** | É a API para muitas instâncias com corte próprio [F10]. Exige shader com variante DOTS (o Block Lit já inclui `DOTS.hlsl`) e reescrever o envio. Só se A3, A4 e A6 não bastarem. |
| **GPU Resident Drawer** | **Não se aplica direto** | Só atende objetos com Mesh Renderer [F11]. O jogo desenha sem GameObjects. |

### Bloco D: depois, se a medida pedir

- **D1.** Água e lava como job agendado no começo do grupo e recolhido antes de quem lê. M.
- **D2.** Simulação em passo fixo (30 por segundo) com posição interpolada no desenho. Reduz muito a conta a 100 FPS, mas o quadro com passo leva todo o custo, então só funciona depois de B1 a B3. G.
- **D3.** Trocar contagem por quadro por contagem de tempo (`TownRankSystem`, cotas de `NavIslands`). P.
- **D4.** `Exploration.Reveal` em Burst, pulando regiões já vistas. P/M. Ajuda minas com muita gente.

### Ordem sugerida

1. Medição (seção 5) e conserto do teste dos 40.
2. A1, A4, A5, itens 1 a 3 de A2 e a parte da névoa de A3. São mudanças pequenas e separáveis.
3. Teste de IL2CPP (B4), para saber o tamanho real do resto.
4. B1 passo 1, A6, A7, A8, o resto de A2 e A3.
5. Nova medida com 100 aldeões. Só então escolher entre B2, B3, B5, B6 e o bloco D.

---

## 4. O que não fazer

- **Simular menos quem está fora da tela.** RimWorld reduz o ritmo fora da câmera [F7], mas aqui a regra é que cidade e posto valem por inteiro (`specs/README.md`, H3-1). As fatias de B1 são iguais para todos, dentro e fora da tela.
- **Trocar aldeões distantes por contas.** `BASE-areas-distantes.md` já descartou, com razão: quem não come nem morre deixa de ser aldeão.
- **Diminuir a vista, o MSAA ou as sombras do Alto para bater a meta.** O alvo vale na vista de longe. Aliviar o preset seria mudar a pergunta.
- **Aumentar as cotas de coluna e malha sem tirar a espera.** O mundo aparece antes, e o quadro engasga mais.
- **Reescrever os aldeões em ECS puro de uma vez.** São mais de 60 decisões e dezenas de tarefas entrelaçadas. O risco de perder mecânica é alto e o ganho está em poucas partes.
- **Mover aldeões e móveis para GameObjects** só para usar o GPU Resident Drawer.
- **CoreCLR agora** [F8].
- **Cache de sombra feito à mão.** O sol anda sem parar (`DayNight`), e não achei suporte pronto no URP.
- **Compressão de vértice como primeiro passo.** É trabalho em geometria que não pesa.

---

## 5. Plano de medição

### Antes de mexer

1. **Consertar o teste dos 40 aldeões** (`StressTests`), que hoje para no quadro 900.
2. **Criar um modo de medida no executável:** `Aconchego.exe -medir <cena>`, que monta a cena, espera, percorre um trajeto fixo e grava um arquivo. Rodar em build final e em build de desenvolvimento.
3. **Usar a bancada de cenas** (`Tools/cenas`, em outro ramo na data deste documento), que já cria aldeões, clima e câmera por comando.
4. **Não usar `CityPerformanceTests` como referência da meta.** Ela roda no editor, com até 40 aldeões, sem ajustar a distância de vista, muda só o relógio da colônia e não está em nenhum grupo do `testar.ps1`. Serve para comparar presets.

### Cenas

| Cena | O que prova |
| --- | --- |
| M1. Vila com 40, zoom 55, vista 12, 1× | O piso |
| M2. 100 aldeões na vila, zoom 55, vista 12, 1× | A meta |
| M3. M2 com zoom 200 | Subpixel, névoa, SSAO |
| M4. Voo reto de 60 s a 180 blocos/s, depois com Shift | Pedaços atrasados e engasgos |
| M5. 100 entre capital, cidades e postos | Várias áreas vivas |
| M6. M2 em tempestade, a 3× | O pior caso normal |
| M7. M2 com ataque de orcs | Sem lote de caminhada, muita perseguição |
| M8. M2 atravessando um dia inteiro | Hora, dia e save |
| M9. Dez obras inalcançáveis e uma mina grande | A1 |

Mesma semente, mesmo trajeto, três rodadas, máquina livre, VSync desligado, primeiro minuto descartado.

### Métricas

- Quadro: mediana, p95, p99, pior, e quantos passam de 10, 16,6 e 33 ms. A média sozinha esconde engasgo.
- Thread principal, thread de desenho e placa em separado (`FrameTimingManager` via `ProfilerRecorder`, também em build final) [F12].
- Tempo por sistema, espera por jobs, bytes alocados por quadro.
- Buscas de caminho, falhas e nós (`Nav`), com a tarefa que pediu.
- Chamadas e triângulos por passe; malhas refeitas; `DrawCounts`.
- **Idade do pedaço:** tempo entre entrar no disco visível e ter malha. É a métrica do que o Felipe reclamou.
- **Prontidão:** tempo que o aldeão passa sem tarefa por falta de cota.

### Automatizar

- Grupo `medir` no `testar.ps1`, que gera o executável, roda M1 a M9 e compara com o último resultado guardado.
- Reprovar por piora relativa (10% na mediana ou 20% no p95), não por valor fixo. As rodadas de 22/12 mostram o quanto a carga da máquina distorce.
- **Teste de igualdade de jogo:** um dia simulado antes e depois da mudança, comparando comida, tarefas terminadas, blocos postos, itens e mortes.

---

## 6. Riscos das mudanças grandes

| Mudança | Risco no jogo | Risco visual | Como conter |
| --- | --- | --- | --- |
| A1 buscas | Obra deixa de pedir andaime; aldeão demora a notar passagem nova | Nenhum | "Não" conta como inalcançável; edição perto libera nova tentativa |
| A2 streaming | Leitura de voxel durante edição; área que demora a aceitar ordem | Costura entre pedaços por um quadro | Versão por pedaço, edição síncrona, borda provisória |
| A3 corte e junção | Nenhum | Sombra de morro que some; buraco ao cavar na divisa | Folga de uma coluna; comparar capturas |
| A5 passes | Nenhum | Cantos mais claros, grama sem sombra | Pares de imagem para aprovar |
| A6 flora | Colher fruta que já caiu na tela | Vento com outro jeito | Refazer a região no quadro da edição |
| A7 picos | Ordem das regras diárias; save incoerente | Nenhum | Fila em ordem fixa; retrato num só instante |
| B1 fatias | Limite cruzado até 0,1 s depois | Nenhum | Lava, veneno e combate seguem por quadro |
| B2 caminhos | Dois indo ao mesmo alvo; rota velha | Um ou dois quadros parado | Reserva antes do pedido; conferir ao receber |
| B3 índices | Escolha diferente em empate | Nenhum | Comparar com a varredura antiga |
| B5 modelos leves | Nenhum | Troca visível de modelo | Trocar só abaixo de 1 pixel, com margem |
| D2 passo fixo | Tempo de reação; ordem entre sistemas | Tremor se interpolar mal | Fazer por último |

---

## 7. Perguntas para o Felipe

1. **Velocidade:** 2× e 3× parecem andar 4× e 9×. Quer que passem a ser 2 e 3 de verdade, ou manter o ritmo atual com o nome certo?
2. **A meta vale em qual velocidade?** Proponho 100 FPS a 1× e 60 FPS a 3×.
3. **Seu monitor usa G-Sync ou taxa variável?** Sem isso e com VSync ligado, 100 FPS estáveis não aparecem na tela de 143 Hz.
4. **Cem aldeões onde?** Pelas regras a vila recebe imigrantes até 20, a cidade 12 e o posto 6. Os tetos vão subir, ou o teste é com todos somados?
5. **Árvores de longe:** hoje somem a 96 blocos, mesmo com vista de 192. Quer que apareçam até a névoa? Custa mais e pede os modelos leves (B5).
6. **Modelos simplificados**, só quando o voxel fica menor que um pixel: aceita, vendo antes pares de imagem?
7. **Grama e flores sem sombra** e **SSAO em meia resolução:** aceita se o par de imagens não mostrar diferença?
8. **IL2CPP:** posso instalar o módulo do Unity e deixar a build final mais demorada?

---

## 8. Fontes

- **[F1]** Unity 6.7, `Graphics.RenderMeshInstanced`: instâncias cortadas e ordenadas como um só objeto, limites de 1 023 e 511. https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/graphics/rendermeshinstanced
- **[F2]** Unity, referência do SSAO no URP: fonte Depth Normals, distância de queda, meia resolução. A página "atual" pode descrever versão mais nova que a do projeto; o corte a 100 blocos eu conferi no `SSAO.hlsl` do URP 17.7. https://docs.unity.com/en-us/engine/current/manual/lighting-overview/lighting/shadows-in-urp/post-processing-ssao/ssao-renderer-feature-reference
- **[F3]** Unity, dicas de uso da UI Toolkit e `DynamicTransform`. https://docs.unity3d.com/Manual/UIE-use-usage-hints-to-reduce-draw-calls-and-geometry-regeneration.html · https://docs.unity3d.com/ScriptReference/UIElements.UsageHints.DynamicTransform.html
- **[F4]** Unity 6.7, coleta de lixo incremental. https://docs.unity.com/en-us/engine/6000.7/manual/analysis/performance-memory/managed-memory/incremental-garbage-collection
- **[F5]** Unity 6.7, comparação Mono e IL2CPP. https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/intro
- **[F6]** Klei, notas da atualização 371502 de Oxygen Not Included (custo espalhado por vários quadros). https://oxygennotincluded.wiki.gg/wiki/Versions/LU-371502
- **[F7]** Ludeon, notas públicas do RimWorld 1.6 (ritmo variável, caminhos em lote com Burst). https://docs.google.com/document/d/e/2PACX-1vRCjqVtPQDFGu4POiKTUd_8o3U2Asdhx99SOvcgU66ABdYtk3Cgndd53yJ6BC4tZX530pp_m6lf4Z9P/pub
- **[F8]** Unity 6.7, CoreCLR experimental. https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/coreclr
- **[F9]** Tommaso Checchi, "The Advanced Cave Culling Algorithm" (Minecraft). https://tomcc.github.io/2014/08/31/visibility-1.html
- **[F10]** Unity, BatchRendererGroup. https://docs.unity.com/en-us/engine/current/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/batch-renderer-group
- **[F11]** Unity, GPU Resident Drawer e objetos compatíveis. https://docs.unity3d.com/Manual/urp/gpu-resident-drawer.html · https://docs.unity3d.com/Manual/urp/make-object-compatible-gpu-rendering.html
- **[F12]** Unity, FrameTimingManager. https://docs.unity3d.com/6000.1/Documentation/Manual/frame-timing-manager.html

[F3], [F4], [F6], [F11] e [F12] foram consultadas pelo resumo da busca, sem abrir a página inteira.

Leitura complementar: Factorio, sobre manter fora da atualização o que está parado (https://factorio.com/blog/post/fff-421). Unity, sobre o custo das cascatas (https://docs.unity3d.com/Manual/shadow-cascades-performance.html).

Do repositório: `AUDITORIA_DOTS.md`, `MECANICAS.md`, `specs/README.md`, `specs/BASE-areas-distantes.md`, `PROGRESSO.md` e os testes `StressTests`, `StreamLoadTests`, `CityLoadTests`, `MeshBenchmarkTests`, `VillagerMovementTests`, `LivesTests`, `SwampPerformanceTests` e `CityPerformanceTests`.

---

## 9. Anotações de 25/12, para medir na fase de otimização

- **`Fauna.RatingOf`** (nota de uma região de caça): avaliar 64 regiões levava uns 150 s no teste, na linha principal e sem Burst, e a virada de cada dia refazia a conta para toda região conhecida. Em 25/12 a nota passou a ser guardada por região. Resta o custo da primeira vez de cada região: candidato a job com Burst.
- **100 aldeões** (`StressTests.AHundredVillagers`, máquina cheia): 32,55 ms de processador por quadro, com 3 833 buscas de caminho que falham em 900 quadros. Buscas sem saída seguem como o primeiro alvo.
- **Reestruturação liberada pelo Felipe (25/12):** a otimização fica por último e pode refazer partes inteiras quando compensar, com a gameplay igual.
