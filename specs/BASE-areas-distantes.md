# Base · manter áreas distantes vivas sem travar

Pesquisa de 18/12, pedida pelo Felipe antes de especificar o posto avançado como vila de verdade. Serve também ao acampamento orc (H1-1) e às vilas vizinhas. Não é uma especificação fechada: termina numa recomendação e numa lista do que medir antes.

## O que o código faz hoje

Unidade: subchunk de 16 × 16 × 16; uma "coluna" tem 16 × 16 blocos e até 32 camadas. Mundo Pequeno 24 colunas de lado, Médio 32, Grande 44.

| Fato | Onde | Consequência |
| --- | --- | --- |
| Quem decide o que carrega é a câmera, num `MonoBehaviour` | `GameBootstrap.StreamAroundView` (L429–462) | Carrega até 3 colunas por quadro em anéis até 4, 6, 9 ou 12 colunas; descarrega além de raio + 3. |
| Única regra de "manter carregado" | `KeepNearVillage` (L466–483) | Poupa 4 colunas em volta do estandarte e **2 colunas em volta de cada aldeão** que não esteja `Away` nem cativo. |
| Não há lista de âncoras nem contagem de referência | `_streamed`, um `HashSet` no `MonoBehaviour` | O acampamento orc pede carga uma vez (`Defense.cs:891`) e a área nunca mais é descarregada, por acidente, não por regra. |
| Todo subchunk carregado ganha malha e é desenhado | `SubchunkRenderSystem` (L142, L309–331) | Não existe "só dados". O desenho percorre todas as malhas todo quadro, sem corte por distância. |
| Gerar e malhar terminam no mesmo quadro em que são pedidos | `SubchunkStreamingSystem` L178–181; malha, 32 por quadro | Carregar área nova longe da câmera pode dar engasgo. |
| Voxel não carregado é lido como ar, sem chão | `VoxelReader.Block`, `NavCore.IsStandable` | Caminho para na borda do carregado. Aldeão não anda por terreno descarregado. |
| Edição em área descarregada funciona | `VoxelEditSystem` L45–63 | A mudança vai para `Deltas` e é aplicada quando a área carrega. O posto de hoje minera assim. |
| Já existe leitura de terreno sem carregar | `CartSurface` (`CartRoutes.cs` L24–135) | Responde "sólido ou livre" por: célula carregada, senão `Deltas`, senão o gerador. A carroça planeja rota por terreno descarregado com isso, em Burst. |
| Aldeão `Away` não é simulado | `VillagerSystem` L233–245 | Sem fome, sem tarefa; só o relógio de volta. É o que o posto de hoje usa. |

O que cresce com a área carregada:

- `NavIslands`: confere até 96 colunas por quadro, com teto de 1,5 ms. Mais área deixa a atualização mais lenta, não mais cara por quadro.
- Água: só células ativas; água parada não custa.
- Desenho: cresce direto com o número de malhas. É o custo que mais sobe.
- Memória: 8 KB por subchunk de voxels, mais a malha.

O que cresce com o número de aldeões, e não com o lugar onde estão: `VillagerSystem`. Os testes de carga já pedem 40 aldeões abaixo de 10 ms por quadro.

## O que isso quer dizer para o posto

A parte cara já existe e já funciona: um aldeão que não está `Away` mantém as 2 colunas em volta dele carregadas e é simulado por inteiro, onde quer que esteja. Um posto com 4 a 6 moradores de verdade é, para a simulação, só mais 4 a 6 aldeões. O teto de aldeões do jogo é que limita, não a distância.

Os problemas reais são quatro, todos menores do que "simular em segundo plano":

1. **A regra de manter carregado mora na câmera.** Precisa virar dado do jogo.
2. **Área carregada longe é desenhada à toa.** Precisa existir subchunk com dados e sem malha.
3. **A viagem entre a vila e o posto.** Um aldeão andando 300 blocos arrasta uma bolha de 5 × 5 colunas, gerando terreno novo o caminho todo.
4. **Engasgo ao carregar longe da câmera.** Gerar e malhar no mesmo quadro.

## Recomendação

Cinco peças, nesta ordem. As três primeiras bastam para o posto e para o acampamento orc.

### 1. Âncoras de carga como dado do jogo

Um buffer `StreamAnchor { Column, Radius, Owner }` numa entidade única. Câmera, estandarte, cada posto, o acampamento orc e cada grupo em viagem a pé são âncoras. O sistema de streaming carrega a união delas e descarrega o que não pertence a nenhuma. Sai o `HashSet` do `MonoBehaviour`; a câmera vira só mais uma âncora, a única que pede malha.

Limites em tabela: raio do posto 3 colunas (7 × 7, 112 blocos de lado), raio do acampamento 2, no máximo 3 postos por mundo. Três postos somam 147 colunas, menos do que a câmera em "Média" (169).

### 2. Subchunk só de dados

Subchunk carregado por âncora que não é a câmera não ganha malha. Ganha quando entra no raio de visão da câmera e perde quando sai. A simulação (voxel, água, caminho, obra) não muda. Isso corta o custo que mais cresce e resolve de graça o desenho sem corte por distância.

### 3. Viagem sem terreno

Quem vai da vila ao posto, ou de volta, não anda voxel a voxel pelo meio do mapa. Entra em estado "em viagem": tem uma rota calculada pelo `CartSurface` (o mesmo da carroça), uma posição ao longo dela e velocidade de caminhada. Fome e sono continuam correndo. É desenhado na rota quando a câmera está perto. Ao chegar à borda da área do destino, volta a ser um aldeão normal andando.

É a generalização do que a carroça já faz, e serve para: equipe do posto, grupo que ataca o acampamento (H1-3), bando orc indo à vila (H1-1), caravanas. Com isso o "corredor carregado" de H1-1 deixa de ser necessário, e essa especificação deve ser ajustada para usar esta peça quando ela existir.

Emboscada e encontro no caminho: quando dois grupos em viagem se cruzam, ou um deles passa por uma área com âncora, uma âncora temporária pequena (raio 1) é criada ali e os dois viram entidades normais para lutar.

### 4. Carga em fatias longe da câmera

Para âncora que não é a câmera: 1 coluna por quadro, e a geração agendada como trabalho que pode terminar no quadro seguinte. Para a câmera, fica como está.

### 5. Ritmo reduzido, só se a medição pedir

O Unity tem pronto um jeito de rodar um grupo de sistemas menos vezes por segundo (`IRateManager`). Daria para atualizar os aldeões de um posto que a câmera não vê a cada 2 ou 4 quadros. Não recomendo começar por aqui: muda o comportamento (aldeão lento fora da tela) e só vale se a medição mostrar que 20 aldeões a mais pesam.

### O que não fazer

Simular o posto por contas quando a câmera não está lá e "materializar" quando ela chega. É o modelo de hoje, e é a origem do que a auditoria chamou de contador: a equipe não come, não morre e não pode ser atacada. Com as peças 1 a 3 o posto é simulado igual à vila, e a única coisa abstrata é a caminhada entre os dois.

## Referências de fora

- Minecraft separa distância de desenho de distância de simulação e tem "áreas de tick" que ficam ativas longe do jogador, com limite de quantidade e tamanho. É o desenho das peças 1 e 2.
- O Unity Entities oferece `IRateManager` para rodar grupos de sistemas em ritmo próprio. É a peça 5.

As buscas não trouxeram descrição técnica de como RimWorld ou Dwarf Fortress tratam assentamentos fora da tela; não há o que citar deles aqui.

## Medir antes de fechar a especificação

Nenhum teste de hoje mede duas áreas carregadas longe uma da outra. Antes de escrever a especificação do posto:

1. Teste de carga novo: vila com 24 aldeões e um posto a 300 blocos com 6, as duas áreas carregadas, câmera na vila. Orçamento: o mesmo dos 40 aldeões (média abaixo de 10 ms, no máximo 8 quadros acima de 16 ms).
2. Quantos subchunks uma coluna tem de fato (relevo e cavernas mudam isso), para confirmar a conta de memória.
3. Se `Graphics.RenderMesh` já descarta sozinho o que está fora da câmera.
4. O que `Nav.TryRescue` faz com um aldeão na borda do carregado.
5. Se uma obra avança numa área carregada só por âncora, sem câmera (deve avançar; não foi conferido).

## Como isto se liga ao resto

Estas peças são a base B1 (âncoras) e parte da B2 (perto e longe) de `ESPECIFICACOES_DE_MECANICAS.md`, agora com o desenho definido pelo que o código já tem. A ordem sugerida: peças 1 e 2 antes de H1-1; peça 3 antes de H1-3 e do posto.
