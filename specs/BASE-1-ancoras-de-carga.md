# BASE-1 · Âncoras de carga e terreno só de dados

Peças 1 e 2 de `BASE-areas-distantes.md` (ler antes). Vem antes de H1-1.

## Para que serve

O jogo passa a decidir que áreas ficam vivas, em vez da câmera. Uma área viva longe da câmera é simulada por inteiro e não é desenhada. Não muda nenhuma regra de jogo: é base para o acampamento orc, o posto avançado e as vilas vizinhas.

## Estado hoje

- `GameBootstrap.StreamAroundView` (`Client/GameBootstrap.cs`, L429–462) carrega em volta da câmera e descarrega além de raio + 3; guarda o que pediu num `HashSet<int2> _streamed`.
- `KeepNearVillage` (L466–483) poupa 4 colunas em volta do estandarte e 2 em volta de cada aldeão que não esteja `Away` nem cativo.
- `Defense.cs:891` e `LoadAround` pedem carga uma vez e nunca descarregam.
- Todo subchunk carregado nasce com `MeshDirty` ligado e é malhado e desenhado (`SubchunkStreamingSystem` L142–143, `SubchunkRenderSystem` L309–331).

## Regras

### Âncoras

Um buffer `StreamAnchor` numa entidade única do mundo:

| Campo | Significado |
| --- | --- |
| `Column` | Coluna central (int2) |
| `Radius` | Raio em colunas |
| `Kind` | Câmera, Estandarte, Aldeão, Acampamento, Posto, Encontro |
| `Owner` | Entidade dona, para remover quando ela some |
| `Draws` | Verdadeiro só para a câmera |

Tabela de raios (`StreamRules`):

| Âncora | Raio | Observação |
| --- | --- | --- |
| Câmera | `GameSettings.ViewRadius` (4, 6, 9, 12) | Única que desenha. Margem de descarga de +3, como hoje. |
| Estandarte | 4 | Como hoje. |
| Aldeão presente | 2 | Como hoje. Não vale para `Away`, cativo nem "em viagem" (BASE-2). |
| Acampamento orc | 2 | Substitui o pedido avulso de `Defense.cs:891`. |
| Posto avançado | 3 | No máximo 3 postos por mundo. |
| Encontro | 1 | Temporária; criada e removida por BASE-2. |

Um sistema novo (`StreamAnchorSystem`, no grupo de simulação, não no cliente) a cada quadro:

1. Atualiza as âncoras de câmera e de aldeão (posição muda); as outras são postas e tiradas por quem as possui.
2. Calcula o conjunto de colunas desejadas: a união de todas.
3. Pede carga do que falta e descarga do que sobrou, pelas filas que já existem (`SubchunkLoadRequest`, `SubchunkUnloadRequest`).

Ritmo de carga: câmera, 3 colunas por quadro em anéis, como hoje. Demais âncoras, 1 coluna por quadro no total, a mais próxima do centro primeiro.

Sai do `GameBootstrap`: `StreamAroundView`, `KeepNearVillage`, `_streamed`. O cliente só informa onde a câmera está e o raio de visão.

### Só de dados

Uma coluna carregada é **desenhada** se estiver no raio de alguma âncora com `Draws` (mais a margem de +3), e **só de dados** caso contrário.

- Subchunk em coluna só de dados: `MeshDirty` e `WaterMeshDirty` desligados; se tinha malha, ela é liberada.
- Ao passar a desenhada: `MeshDirty` ligado; a malha é feita no limite de 32 por quadro que já existe.
- Ao deixar de ser desenhada sem deixar de estar carregada: a malha é liberada, os dados ficam.
- Edição de voxel em subchunk só de dados altera os dados e não liga `MeshDirty`.

Nada mais muda: `VoxelReader`, água, caminho, obra, `NavIslands` leem dados, não malha.

Objetos desenhados por cima do terreno (móveis, aldeões, orcs, árvores) continuam com os cortes que já têm; conferir que nenhum sistema de desenho quebra quando há entidade numa coluna sem malha.

## Save

As âncoras não são salvas: cada dono repõe a sua ao carregar (estandarte, postos, acampamento), e as de aldeão e câmera se refazem sozinhas. O save continua percorrendo todos os subchunks carregados (`GameSave.cs:798`), agora incluindo os só de dados.

## Tela

Nenhuma. No painel de desenvolvedor: colunas carregadas, quantas desenhadas, quantas só de dados, e as âncoras ativas.

## Bordas

- Duas âncoras sobre a mesma coluna: a coluna fica enquanto houver uma. Não há contagem; o conjunto desejado é recalculado inteiro.
- Câmera sai de cima de um posto: as colunas dele passam a só de dados no mesmo quadro; a simulação lá não percebe.
- Âncora posta em coluna fora do mundo: ignorada.
- Dono destruído sem tirar a âncora: o sistema remove âncoras cujo `Owner` não existe mais.
- Mundo Pequeno com vista "Muito longe": tudo carregado e desenhado, como hoje.

## Aceite

1. Com a câmera longe, uma coluna dentro do raio de um posto está carregada (`VoxelReader.IsLoaded`) e não tem malha.
2. Levar a câmera até lá cria a malha; afastar libera a malha e mantém os dados.
3. Remover a âncora do posto descarrega as colunas que nenhuma outra âncora cobre.
4. Um aldeão andando numa área só de dados acha caminho e trabalha (obra avança) igual a um na vila.
5. O acampamento orc deixa de ficar carregado quando perde a âncora (ao ser destruído, H1-3).
6. Teste de carga novo, grupo `desempenho`: vila com 24 aldeões e uma segunda área a 300 blocos com 6 aldeões e âncora de posto, câmera na vila, 1800 quadros. Média abaixo de 10 ms por quadro e no máximo 8 quadros acima de 16 ms (o orçamento que `StressTests` usa para 40 aldeões).
7. Os testes existentes que dependem de área carregada em volta do estandarte e dos aldeões continuam passando sem mudança.

Medir e anotar no relato, sem critério de aprovação: quantos subchunks uma coluna tem em média no mapa padrão, e se `Graphics.RenderMesh` já descarta sozinho o que está fora da câmera.

## Fora

Carga agendada em trabalho que termina em outro quadro, ritmo reduzido para aldeões distantes (`IRateManager`), nível de detalhe de malha para terreno distante.
