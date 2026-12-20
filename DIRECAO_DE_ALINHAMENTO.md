# Direção de Alinhamento do Projeto

> Revisão de dezembro. O roteiro combina os textos de gameplay, desenvolvimento e fantasia com o [inventário de mecânicas](MECANICAS.md). Consulte [o andamento](PROGRESSO.md) e [as medições de desempenho](AUDITORIA_DOTS.md) para saber o que já está no jogo.

## Revisão para a próxima partida

A ordem que proponho é começar pela construção manual e pelas primeiras decisões da vila. O primeiro abrigo precisa ensinar a buscar material, chegar à obra e montar uma cobertura. A primeira colheita precisa depender do campo. Depois vale testar um único posto de mineração e o retorno da primeira carga antes de acrescentar outras escalas de governo e fantasia.

- **Ameaça e escolha.** A derrota definitiva do alinhamento conflita com a possibilidade de recuperar o estandarte. Adotei uma janela de 12 segundos para interromper a ocupação pelo chefe. O modo Pacífico continua disponível e a derrota preserva saves anteriores.
- **Ordem dos horizontes.** Gameplay pede o posto cedo, desenvolvimento prioriza a gestão interna e fantasia começa no subterrâneo. Um posto piloto liga as etapas. O cartógrafo, o estoque e a logística dão utilidade às descobertas.
- **Cortes recomendados.** Adiar portos, máquinas movidas a cristais, nova moeda mágica e classes duplicadas. Preservar os códigos de profissões legadas para carregar partidas antigas. Separar postura militar da forma de governo e evitar exigir conquista para a progressão civil.
- **Escala.** Antes de ampliar o mapa, medir trânsito de cargas e rotas com 128 moradores e câmera viajando entre regiões. Os tempos de A* isolado ainda não medem o custo de uma cidade inteira.

## 1. Visão Unificada e Princípios Inegociáveis

1. **Identidade central:** Simulação de vila e civilização voxel focada em aldeões, economia, construção e comunidade — **não** um jogo puramente de combate ou RPG. A vila é a **base de operações** pela qual o jogador projeta influência sobre um mundo vivo.
2. **Profundidade e conexão antes de volume:** Todo sistema novo deve aproveitar mecânicas existentes e gerar decisões inéditas, evitando "conteúdo de lista" ou sistemas isolados.
3. **Mundo reativo e derrota real:** O mundo reage ao que o jogador faz (expansão, rotas, limpeza de bases) em vez de escalar dificuldade automaticamente só por população. Consequências devem ter sinais prévios legíveis, mas perder mal tem peso real: **se os orcs dominarem/destruírem o estandarte, é derrota definitiva** *(mantendo o modo Pacífico sem ataques como opção)*.
4. **Early e Mid Game primeiro:** O núcleo atual já tem amplitude interna, mas carece de tensão, objetivos externos e vida no mapa. A prioridade imediata é fazer as primeiras horas de jogo serem envolventes antes de expandir para fantasia de late game.
5. **Consolidação cirúrgica em paralelo:** Em vez de uma fase longa e invisível só de refatoração, a consolidação (auditoria de ofícios, save de estado em trânsito, UI de gargalos) e a migração para **DOTS/Multithread** acontecem em conjunto com entregas jogáveis incrementais.

---

## 2. Como este Alinhamento Resolve Divergências dos 3 Documentos

| Tema | Conflito / Lacuna nos Docs Originais | Decisão Alinhada |
|---|---|---|
| **Ordem de execução** | *Gameplay* pedia Orcs/Postos já; *Desenvolvimento* pedia Fase 1 interna + Fase 2 Vizinhos antes de Orcs/Postos; *Fantasia* começava por Cavernas/Vulcão. | **Ordem híbrida orientada à motivação de jogo:** (1) Mundo Vivo + Orcs territoriais + Base DOTS/Jobs → (2) Reinos vizinhos visíveis + Postos avançados + Logística/Carroças + Seca/Doenças → (3) Cidades satélites + Traços em camadas + UI de gestão → (4) Fantasia por camadas. |
| **Escala de ameaça e derrota** | *Gameplay* cogitava perda do estandarte; a versão anterior escalava ataques por `1 + dia/8 + moradores/8` e só usa timer de 3–5 dias (`Defense.cs`). | **Ameaça territorial visível desde o início**, provocada por expansão/visibilidade/proximidade. Limpar uma base torna a região segura. **Dominar/destruir o estandarte = fim de jogo.** |
| **Vilas vizinhas no mapa** | *Desenvolvimento* alertava contra simular cada aldeão vizinho igualmente; a versão anterior de `Towns.cs` mantinha a vila abstrata. | **Mapa contínuo único + Simulação Híbrida:** reinos vizinhos e acampamentos existem fisicamente no mesmo mapa voxel, mas com economia agregada leve nos bastidores e rotinas simples em Jobs quando carregados. |
| **Obras e Portos** | *Desenvolvimento* citava "Portos" entre obras coletivas. | **Portos cortados** do escopo atual (não há mecânica naval prevista). Foco em estradas, pontes, muralhas/portões, torres de vigia e represas/aquedutos. |
| **Ofícios (24 códigos, 22 selecionáveis incluindo Trabalhador)** | *Desenvolvimento* sugeria auditar antes de criar novos; `MECANICAS.md` lista legados (*Lenhador/Minerador*) e sistemas dormentes (`IronTool()`, *Coragem/Compaixão*). | **Enxugar redundâncias e integrar:** ocultar legados da seleção e manter seus IDs, avaliar fusões (ex.: Fundeiro/Arqueiro, Oleiro/Artesão de Pedra), ampliar Engenheiro de Cerco para Engenheiro (carroças/mecanismos), ligar `IronTool()`, dar uso real a Coragem/Compaixão e caça real ao Caçador. |
| **Engenharia vs. Magia** | *Fantasia* sugeria máquinas alimentadas por cristais e armas de cerco elementais. | **Separação estrita:** Engenharia continua **100% mecânica e física** (sem "eletricidade mágica"). **Magia é rara**, obtida por exploração difícil em regiões especiais, e dá habilidades extraordinárias a aldeões/unidades (ex.: Mago de Fogo, Druida), não energia a máquinas. |
| **Fauna e cães de guarda** | *Gameplay* citava "cães" para proteger pastos; `Fauna.cs` só tem contagem abstrata e `Wildlife.cs` é só cenário. | **Fauna real unificada a `Fauna.cs`** (Cervos, Lobos em matilha, Ursos). **Sem "cachorro" separado:** o **Pastor** em nível alto (Espírito/*Compaixão*) pode **domesticar lobos** para guarda de rebanhos e patrulha. |

---

## 3. Arquitetura Técnica: Mundo Contínuo, Simulação Híbrida e DOTS/Multithread

### 3.1. Diagnóstico de partida, anterior à revisão
Referência inicial em `Assets/Game/Voxels/`.
* O mundo é gerado em escala limitada de **384×384** (Pequeno), **512×512** (Médio) ou **704×704** voxels (Grande) em `WorldSize.cs`, dividido em regiões de **64×64** (`Regions.cs`).
* `SubchunkStreamingSystem.cs` já é `ISystem` + `[BurstCompile]` projetado para carregar subchunks por **atividade do jogo**.
* `NavCore.cs` é `[BurstCompile]`, porém `Nav.cs` o chama de forma **síncrona na main thread** usando um único buffer `Scratch` estático.
* Praticamente toda a simulação da colônia (`VillagerSystem`, `RaidSystem`, `TownSystem`, `AnimalsSystem`, `ConstructionSystem`, `WaterSimulationSystem`) roda como `SystemBase` na **main thread**.
* `GameSave.cs` ainda não persiste caminhos, tarefas em andamento nem mercadores em trânsito.

### 3.2. Diretrizes de arquitetura para os novos sistemas
1. **Mapa limitado, porém expansível em escala:**
   * O mundo **não será infinito** (para manter orçamento previsível de memória e simulação).
   * Os tamanhos em `WorldSizes` e `Regions.Size` podem ser ampliados conforme necessidade (ex.: **2.000–3.000+ blocos** de lado e regiões maiores) para acomodar confortavelmente a vila inicial, cidades satélites, reinos vizinhos, bases orcs e regiões fantásticas sem comprimir o mapa.
2. **Tudo no mesmo mapa + Simulação Híbrida:**
   * Vila do jogador, postos avançados, acampamentos orcs, fauna e reinos vizinhos coexistem no mesmo espaço contínuo navegável.
   * **Perto / em subchunks ativos:** entidades físicas reais com pathfinding e renderização voxel.
   * **Longe / fora dos subchunks carregados:** simulação agregada leve por região/assentamento/caravana (progresso em rota, estoques, crescimento, encontros regionais), materializando em entidades físicas apenas quando entra em área ativa ou interage com o jogador.
3. **Virada estratégica para DOTS / Multithread:**
   * **Pathfinding paralelo em batch:** refatorar `Nav.cs` para eliminar o `Scratch` único na main thread e agendar buscas em worker threads (`IJobParallelFor` com buffers temporários por job), suportando dezenas de aldeões, patrulhas, lobos e caravanas simultaneamente.
   * **Agentes, percepção e grade espacial em Jobs (`ISystem` + `[BurstCompile]`):** movimentação, checagem de proximidade/visão (patrulhas orcs detectando caravanas ou postos, lobos buscando presas, vigias detectando ameaças) e atualização de fauna rodando fora da main thread usando particionamento espacial leve.
   * **Save confiável por etapa:** todo sistema externo adicionado (bases orcs, postos avançados, caravanas em trânsito, estado regional de fauna, traços acumulados) deve nascer já integrado ao `GameSave.cs`.

---

## 4. Pilares de Gameplay Integrados

### 4.1. Ameaças Regionais (Orcs) e Eventos Não-Militares
* **Presença desde o dia 1:** Acampamentos orcs reais construídos no terreno (evoluindo regionalmente entre *Acampamento*, *Fortificação* e *Fortaleza*) enviam **patrulhas visíveis** desde o início do jogo, com sinais no ambiente (fogueiras, rastros, relatos).
* **Gatilho reativo:** Ataques organizados a postos ou à vila respondem a proximidade, abertura de estradas/postos em área disputada, tráfego de caravanas e batedores que observam a vila — nunca apenas um timer cego ligado à quantidade de moradores.
* **Contra-jogo estratégico:** Além da defesa frontal, o jogador pode interceptar patrulhas/mensageiros, cortar suprimentos, resgatar prisioneiros ou organizar expedições para destruir bases. Limpar uma base reduz de fato a ameaça daquela região.
* **Derrota definitiva:** Ocupação ou destruição do estandarte encerra a partida.
* **Eventos não-militares (Early/Mid):** **Seca prolongada** (exige estoque, represas/aquedutos e comércio) e **doenças** em rebanhos/plantações (valoriza Curandeiro e manejo). Eventos cósmicos/cataclísmicos (como chuva de meteoros) ficam para o Late Game.

### 4.2. Logística, Postos Avançados, Carroças e Infraestrutura
* **Postos Avançados como sub-bases:** Possuem estoque próprio e **equipe fixa designada** (que mora, come e trabalha no posto, sem cruzar o mapa todo dia).
* **Linha de suprimento automática:** Um vínculo simples entre Vila Principal ↔ Posto Avançado mantém comida/ferramentas no posto e escoa recursos extraídos por regras de limiar (sem microgerenciamento manual de carga).
* **Regra física de Carroça (1 voxel vs. 2 voxels):**
  * Aldeões a pé sobem até **2 voxels** (`CharacterScale.MaxClimb`) e cruzam vaus/trilhas.
  * **Carroças sobem no máximo 1 voxel** e exigem **estradas, rampas e pontes** para vencer rios e desníveis, dando utilidade concreta e imediata à engenharia civil e à construção de infraestrutura no território.
* **Caravanas reais no mapa:**
  * Reinos vizinhos enviam caravanas visíveis pelas estradas com **guardas próprios**. Se forem interceptadas por orcs perto da área do jogador e alguém avistar, o jogador pode intervir para ajudá-las (ganhando relação/recompensas).
  * O jogador pode despachar **caravanas próprias** até os reinos vizinhos (exigindo escolta para não sofrer saque) para atender pedidos grandes ou lucrar com excedentes.

### 4.3. Ofícios, Papéis Temporários e Fauna Viva
* **Revisão dos ofícios.** Preservar os códigos antigos de Lenhador e Minerador para ler saves, avaliar fusões de redundâncias (como *Fundeiro/Arqueiro* ou *Oleiro/Artesão de Pedra*), expandir *Engenheiro de Cerco* para **Engenheiro** (máquinas, carroças, obras de cerco), ligar ferramentas de ferro (`IronTool()`), dar produção de bolsas/selas/armaduras de couro ao *Curtidor* e caça ativa ao *Caçador*.
* **Papéis temporários:**
  * **Expedições em grupo multi-papel:** Combinar ofícios existentes (*Cartógrafo, Guarda, Caçador, Curandeiro, Trabalhador*) sem exigir troca permanente de profissão.
  * **Milícia:** Convocação temporária de civis (pesando *Coragem*) em emergências.
* **Fauna e Ecologia (`Fauna.cs` + entidades físicas):**
  * **Cervos** em rebanhos (carne + couro para Curtidor).
  * **Lobos** em matilhas territoriais (atacam ovelhas/galinhas desprotegidas, coletores isolados e caravanas sem escolta; avisam por uivos/rastros).
  * **Ursos** em regiões selvagens/montanhosas (alto risco territorial e recursos próprios).
  * **Lobos domesticados pelo Pastor:** Em nível alto (valorizando Espírito/*Compaixão*), o **Pastor** pode domesticar lobos para proteger rebanhos e patrulhar.

### 4.4. Aldeões, Traços em Camadas, Hierarquia Territorial e Governo
* **Traços em camadas acumuláveis:** Substituir o `Trait` único atual por 3 camadas balanceadas:
  1. **Personalidade** (inatos);
  2. **Família / Linhagem** (herdados via `Families.cs`);
  3. **Mérito / Vivência** (conquistados permanentemente via feitos em `Deeds.cs`, expedições, resgates e eventos em `Thoughts.cs`).
* **Rank por marcos, Cidades Satélites e Capital:**
  * `TownRank` passa a depender de marcos concretos no mundo, evoluindo até **Centro Regional**.
  * Postos avançados bem-sucedidos podem evoluir para **cidades satélites** próprias (com líder/prefeito local sob simulação híbrida), e o nível da **Capital** passa a depender também do desenvolvimento dessas cidades conectadas.
  * Ao atingir escala regional, o jogador escolhe uma **linha de governo** (ex.: *Reinado/Império*, *República/Presidência*, *Federação Comercial*) expandindo o atual `TownStance`, alinhada às ambições de longo prazo (*Bastião, Comércio, Comunidade, Expansão*).
* **UI e Legibilidade:** Desenvolver em momento oportuno painéis claros de gargalos (produção, estoque, transporte), motivos de ociosidade e camada tática/diplomática no mapa do mundo.

### 4.5. Fantasia, Magia Rara e Regiões Especiais (Longo Prazo)
* **Exploração por risco e identidade:** Cada região especial oferece um ecossistema, mistério, perigo e recompensa funcional única:
  1. **Cavernas profundas** *(ponte mais rápida aproveitando `Karst.cs` e `CaveLight.cs`)*: cogumelos cultiváveis, alquimia, cristais, ruínas e criaturas que reagem à luz.
  2. **Biomas extremos** (*Montanhas congeladas, Floresta ancestral, Pântano corrompido*): sobrevivência ambiental, dilemas ecológicos/diplomáticos com espíritos e ingredientes raros.
  3. **Vulcões e Dragões:** perigo territorial máximo de late game.
* **Magia rara e temática por região:**
  * A magia depende de exploração em áreas difíceis e infraestrutura específica para despertar/formar magos raros vinculados à região explorada (ex.: rubi/núcleo do vulcão → **Mago de Fogo**; relíquia da floresta ancestral → **Druida** que se transforma em animais).
  * **Sem tecnomagia:** máquinas e produção continuam estritamente dependentes da engenharia mecânica e física; magia atua nas habilidades extraordinárias dos aldeões/magos (com no máximo raríssimas exceções exclusivas que a tecnologia não faz).
* **Eventos Mundiais de Late Game:** Erupção vulcânica, corrupção mágica, migração de dragões e chuva de meteoros entram apenas após a consolidação do early e mid game.

---

## 5. Roadmap de Execução em Horizontes

### Horizonte 1 — Mundo Vivo, Tensão Territorial e Base DOTS *(Prioridade Imediata)*
* **Objetivo:** Resolver a sensação de "vila sem motivo para crescer", criando perigo visível e base performática desde os primeiros minutos.
* **Entregas:**
  * [x] Patrulhas, acampamento físico, aviso e derrota por ocupação do estandarte.
  * [x] Caça de coelhos e cervos com carne e pele, lobos junto ao rebanho, urso territorial e ferramentas de ferro.
  * [x] Salvar patrulhas, cativos, animais e estado da incursão.
  * [ ] Ampliar as rotas em lote além de patrulhas e transporte. Medir picos de trabalho real e observar a reação da vila à primeira incursão.

### Horizonte 2 — Reinos Vizinhos Visíveis, Logística e Crises Civis
* **Objetivo:** Dar corpo físico aos vizinhos e tornar a expansão territorial estratégica.
* **Entregas:**
  * Renderizar e simular de forma híbrida os reinos vizinhos no mapa contínuo (avaliando ampliação de `WorldSizes`/`Regions.Size`).
  * Implementar **Postos Avançados** (sub-bases com equipe fixa e linha automática de suprimento) e **Carroças** (regra de subida máx. 1 voxel, exigindo estradas e pontes).
  * Implementar **Caravanas** (vizinhas com guardas, intervenção do jogador em emboscadas próximas e caravanas próprias com escolta).
  * Executar a **revisão dos 22 ofícios selecionáveis** (incluindo *Engenheiro* para carroças/cerco, *Curtidor* logístico, grupos de expedição multi-papel, milícia e domesticação de lobos pelo *Pastor*).
  * Adicionar eventos não-militares iniciais: **Seca prolongada** (valorizando represas/aquedutos) e **Doenças**.

### Horizonte 3 — Império/Capital, Traços em Camadas e Legibilidade
* **Objetivo:** Dar profundidade social de médio/longo prazo e clareza de gestão em escala regional.
* **Entregas:**
  * Evoluir postos avançados em **Cidades Satélites** com líder/prefeito, ligando seu progresso ao ranking da **Capital** e ao nível **Centro Regional** do `TownRank`.
  * Implementar escolha de **linha de governo** (Reinado/Império, Presidência, etc.) sobre `TownStance`.
  * Implementar **Traços em 3 camadas** (Personalidade, Família/Linhagem, Mérito/Vivência via `Deeds.cs` e `Thoughts.cs`).
  * Dedicar ciclo específico à **UI de legibilidade** (gargalos de estoque/produção/transporte e mapa tático/político).

### Horizonte 4 — Camadas Fantásticas e Late Game
* **Objetivo:** Expandir o teto de descoberta sem quebrar a base mecânica.
* **Entregas:**
  * **Cavernas profundas** sobre `Karst.cs` (cogumelos, alquimia, cristais, ruínas).
  * **Floresta ancestral, Montanhas congeladas e Pântano corrompido** com recursos exclusivos e linhas de magia temática (ex.: Druida).
  * **Vulcão, Dragão territorial, Mago de Fogo** e **Eventos Mundiais** de late game (erupção, corrupção, migrações, meteoros).
