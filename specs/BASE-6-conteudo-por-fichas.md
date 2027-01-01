# BASE-6 · Conteúdo por fichas

Pedido do Felipe (26/12), depois de aprovar o combate por fichas (BASE-5): "já verifica o que mais pode ser refeito pensando nesse mesmo problema que eu te apresentei...".

O problema procurado: acrescentar uma coisa nova obriga a mexer em muitos arquivos, copiar uma regra ou aumentar uma lista de casos. O combate ficou de fora, porque já tem a BASE-5. Aqui só aparecem as ligações com ele.

**Andamento (27/12):** F1 veio com a BASE-5 (`Voxels/Sheets`); feitos F2, P1, I1, I2 e I3. Faltam C1 a C3, Q1 a Q3 e B1 a B3. Diferenças do desenho:

- O carregador lê o JSON sem reflexão, então não há classe de ficha para o IL2CPP remover e o `link.xml` não foi preciso. O executável ainda não foi testado.
- Um tipo cujo id é nome do código (`SheetKind.Ids`) cobra ficha para todo nome.
- A receita tem `ordem`, para as listas e os pedidos automáticos ficarem como eram. Ela não precisa ser escrita numa receita nova.
- Ficaram em código, para o lote do assunto: o que cada poção é (Poções), quanto cada roupa protege (Q2), a que tarefa cada ferramenta serve (B1), as listas de comida vegetal, presentes e raridades.
- A falta de ícone e de modelo sai no `fichas conferir`, e não ao abrir o jogo: procurar 194 arquivos custa tempo.

Lido sobre `feat/horizontes-h3` em `f8306a45`. Nada foi rodado no Unity. As contagens vêm de um script que lê o C# e de buscas no código, sem contar testes nem a bancada de depuração. Os erros da seção 6 foram achados lendo o código, então cada um precisa de um teste que o mostre antes do conserto.

---

## 1. Resumo para o Felipe

Você acertou de novo: o problema do combate existe em outras partes do jogo. A diferença é que nem tudo merece ser refeito. Olhei 25 áreas. Cinco valem ser refeitas agora, seis esperam a mecânica que vai mexer nelas, três ficam para a otimização e o resto está bom como está.

**As cinco que mais valem:**

1. **Peças de colocar** (móveis, oficinas, enfeites). As informações de uma peça estão espalhadas em 51 listas de 14 arquivos: nome, tamanho, custo, beleza, menu, se queima, se dá luz. Ninguém consegue lembrar de todas. Por isso sete peças ficaram sem botão no menu Colocar, inclusive o altar que faz o Mago de Fogo, e o lampião de cristal ilumina o trabalho mas não aparece aceso na tela.
2. **Itens e receitas.** São 44 listas em 23 arquivos, e só três delas têm teste. Duas telas classificam os itens cada uma do seu jeito e discordam em 23 itens. Quase metade dos itens cai em "Outros", inclusive a lâmina estelar e a espada de aço negro.
3. **Roupa e equipamento do aldeão.** Cada peça de vestir é uma anotação própria no código, e a regra "só uma roupa no corpo" foi escrita cinco vezes. As cinco saíram diferentes: hoje dá para usar duas armaduras juntas, e quem veste escamas no frio pega os coletes do estoque um por um e some com eles. Os seis espaços de equipamento que você aprovou precisam disto pronto.
4. **Bônus.** A velocidade de trabalho multiplica 23 coisas, definidas em mais de 15 arquivos, e o jogador nunca vê a conta. Tudo multiplica tudo, então um lavrador com todos os bônus trabalha 11,5 vezes mais rápido que um comum. Sede, velhice, lendárias e novos ofícios vão somar mais linhas nessa conta.
5. **Pensamentos.** É a menor e a mais barata, então serve de piloto. Um pensamento novo pede seis listas, e 28 dos 77 ficaram sem frase. Quem perdeu um animal querido ou viu o dragão queimar a vila escreve no diário "Hoje foi um dia calmo".

**A solução é a mesma do combate.** Cada coisa ganha uma ficha de texto com tudo dela num lugar só. Um conferidor recusa a ficha incompleta e aponta o que falta. O que é comportamento continua em código: como o aldeão ordenha, como o fogo se espalha, o que a floresta pensa da vila.

**O que você ganha:** um enfeite novo custa hoje umas 20 linhas em 9 ou 10 arquivos, e passa a custar o nome, uma ficha e o modelo. Mudar um preço ou um bônus deixa de exigir recompilar. As telas mostram o número de verdade, porque leem do mesmo lugar que a regra.

**O que não muda:** o jogo se comporta igual em cada etapa. Antes de mexer, um teste tira um retrato de todos os valores de hoje, e depois compara com os das fichas.

**Tamanho:** 15 lotes para as cinco, contando a base comum. Um lote é um commit testado e jogável. A base serve também ao combate, então aquele trabalho encolhe um pouco.

Achei 14 erros reais no caminho (seção 6). Dois já estão consertados num ramo que espera integração. Os outros são quase todos pequenos e cabem num lote só, antes de qualquer reforma. Preciso de cinco respostas suas (seção 9), e nenhuma impede de começar.

---

## 2. As áreas, por ganho sobre esforço

**Ganho** de 1 a 5: quanto a fila vai usar, quantos lugares some, que erros evita. **Esforço** em lotes. Quando duas empatam, vem antes a de maior ganho.

| # | Área | Prova medida | Ganho | Lotes | G/E | Veredito |
| ---: | --- | --- | ---: | ---: | ---: | --- |
| 1 | **Pensamentos e ânimo** | 6 listas em 3 arquivos; 28 de 77 sem fala, 43 no ícone padrão | 3 | 1 | 3,0 | **Refazer agora** (piloto) |
| 2 | Avisos do que aconteceu | 395 linhas de diário escritas à mão; 6 regras leem o texto mostrado ao jogador; a morte chama 7 sistemas pelo nome | 4 | 2 | 2,0 | **Junto com EXTRA-9** |
| 3 | Animais de criação | 15 listas em 4 arquivos; o nome do cercado escrito 3 vezes | 2 | 1 | 2,0 | **Junto com EXTRA-7** |
| 4 | Poções | 6 listas num arquivo; limite escondido de 15 poções, hoje são 14 | 2 | 1 | 2,0 | **Junto com a próxima poção**, depois dos bônus |
| 5 | **Peças de colocar** | 51 listas em 14 arquivos | 5 | 3 | 1,7 | **Refazer agora** |
| 6 | **Itens, materiais e receitas** | 44 listas em 23 arquivos; 3 com teste | 5 | 3 | 1,7 | **Refazer agora** |
| 7 | **Roupa, arma e ferramenta em uso** | 9 peças como campo sim/não, lidas em 26 arquivos; regra do corpo escrita 5 vezes | 5 | 3 | 1,7 | **Refazer agora**, depois do ramo Acesso |
| 8 | **Bônus e multiplicadores** (traços, títulos, méritos, linhagem, decretos, caminhos, clima no corpo) | 23 fontes no trabalho, 10 no passo; 26 textos com o número digitado à mão | 5 | 3 | 1,7 | **Refazer agora** |
| 9 | Ofícios | 23 listas em 8 arquivos; de 17 a 28 linhas por ofício | 3 | 2 | 1,5 | **Junto com BASE-5**, ou com o próximo ofício |
| 10 | Números no save | 77 conversões em 14 arquivos; tabela de números mantida à mão no MECANICAS | 2 | 2 | 1,0 | **Antes do primeiro save que precise durar** |
| 11 | Tarefas dos aldeões | 81 tarefas; 13 com atributo, 15 com bônus próprio, 12 com som, o resto cai calado no padrão | 3 | 3 | 1,0 | **Na otimização** |
| 12 | Blocos do mundo | 30 listas em 18 arquivos, muitas em Burst | 2 | 2 | 1,0 | **Na otimização** |
| 13 | Save do aldeão | 164 campos numa classe só, 3 lugares por campo; nenhum esquecido | 2 | 2 | 1,0 | **Na otimização** (o save vai ser partido em dois lá) |
| 14 | Fauna selvagem e criaturas de região | 5 componentes, 5 sistemas e 5 desenhistas parecidos | 4 | 0 aqui | | **BASE-5**, fases 3 a 5 |
| 15 | Eventos mundiais | 14 listas, 13 no mesmo arquivo, para 5 eventos | 1 | 1 | 1,0 | Deixar |
| 16 | Arte por item | O nome do arquivo já sai do nome do item | 1 | 1 | 1,0 | Deixar; o conferidor lista o que falta |
| 17 | Encontros e diplomacia | 4 listas por proposta, 8 propostas | 1 | 1 | 1,0 | Deixar |
| 18 | Governo, decretos e promessas | 4 listas por decreto (4) e por promessa (6) | 1 | 1 | 1,0 | Deixar; os números entram em Bônus |
| 19 | Plantações | Uma cultura nova são 3 ou 4 linhas num arquivo | 1 | 1 | 1,0 | Deixar |
| 20 | Clima | 4 listas, 8 tempos | 1 | 1 | 1,0 | Deixar (um erro para consertar) |
| 21 | Metas | 11 metas numa tabela e uma função | 1 | 1 | 1,0 | Deixar; conquistas nascem com ficha |
| 22 | Sons | 12 tarefas com som | 1 | 1 | 1,0 | Deixar; entra em Tarefas e Avisos |
| 23 | Árvores, biomas e lugares especiais | A geração nova está sendo escrita em outra frente | 2 | 5 | 0,4 | Deixar |
| 24 | Postos, cidades e vilas vizinhas | Regras diferentes de verdade, poucos tipos | 1 | 3 | 0,3 | Deixar |
| 25 | Telas e ferramentas do mouse | 42 arquivos de interface, 44 ferramentas | 2 | 6 | 0,3 | Deixar |

---

## 3. Uma ficha para o jogo inteiro

Vale o formato da BASE-5: JSON em `StreamingAssets`, lido com Newtonsoft, conferidor rígido, recarga com o jogo aberto. Ter dois formatos traria de volta o problema que estamos tirando. Esta seção só generaliza o que lá está escrito para o combate.

### 3.1 Onde ficam

```
Assets/StreamingAssets/Fichas/
  itens/        materiais.json  comida.json  ferramentas.json  pocoes.json ...
  receitas/     carpinteiro.json  ferreiro.json  alquimista.json ...
  pecas/        oficinas.json  moveis.json  enfeites.json  praca.json  engenharia.json ...
  pensamentos/  corpo.json  gente.json  lugar.json  acontecimentos.json
  bonus/        tracos.json  titulos.json  meritos.json  posturas.json ...
  animais/      criacao.json  mascotes.json
  combate/      (tudo da BASE-5: lutadores, classes, equipamento, estados, lados)
```

- **Pede um ajuste na BASE-5:** a pasta `StreamingAssets/Combate/` passa a ser `StreamingAssets/Fichas/combate/`, e o carregador e o conferidor saem de `Voxels/Combat/` para `Voxels/Fichas/`. Quem começar primeiro escreve a base, e o outro só registra os seus tipos.
- **Várias fichas por arquivo, separadas por tema**, em ordem alfabética de id. Dois ramos que acrescentam coisas ao mesmo tempo escrevem em pontos diferentes do arquivo, então quase não há conflito. Hoje todos escrevem no fim da mesma lista.
- O `testar.ps1` copia a pasta `Assets` inteira, então as fichas já vão para a cópia de teste.

### 3.2 Identificadores

- **O que o código cita pelo nome** (itens, peças, ofícios, tarefas, pensamentos) usa como id o próprio nome do enum: `MilitiaSpear`, `Oven`. A BASE-5 já faz assim com `"item": "Meat"`. O mesmo nome serve para procurar no código, no modelo (`items/militiaspear.vox`), no ícone, no save e na ficha.
- **O que só existe em ficha** usa minúsculas com hífen, como `rubro.mergulho`.
- O id nunca muda depois de publicado. O nome que o jogador lê fica em `nome` e pode mudar à vontade.
- O enum em C# continua. São 2 563 usos de `Item.` em 95 arquivos, e trocá-los não traria nada. O conferidor garante que todo valor do enum tem ficha e que toda ficha tem valor no enum.
- **Item sem uma linha de código** (só ficha e modelo) fica para quando o primeiro aparecer. Vai pedir que `item.ToString()` deixe de ser usado para achar a arte (`CozyTheme.cs:145`, `VillagerModel.cs:706`).

### 3.3 Exemplos

Um enfeite, com tudo que hoje está em dez listas:

```json
{ "id": "AntlerTrophy", "nome": "troféu da galhada branca",
  "menu": { "grupo": "Enfeites", "icone": "icons/award", "texto": "Clique numa parede para pendurar." },
  "custo": { "WhiteAntler": 1, "Log": 1 },
  "ocupa": { "caixa": [0, 0, 0, 1, 1, 0] }, "na_parede": true,
  "beleza": 4, "queima": true, "volta_ao_estoque": true,
  "modelo": "furniture/antlertrophy" }
```

Um item:

```json
{ "id": "StarBlade", "nome": "Lâmina estelar", "plural": "lâminas estelares", "tipo": "arma",
  "valor": 260, "carga": 1, "cor": "AABEEC", "resiste_a_lava": true,
  "vem_de": "ferreiro, com três barras de ferro-do-céu" }
```

O ataque, a classe e o espaço dela ficam em `combate/equipamento/armas.json`, como a BASE-5 já definiu. O item não repete esses números.

Um pensamento e um traço:

```json
{ "id": "DragonFire", "nome": "O dragão queimou a vila", "humor": -10, "dias": 3,
  "fala": "Ainda sinto cheiro de queimado.", "icone": "icons/campfire" }

{ "id": "Diligent", "nome": "Caprichoso", "frase": "trabalha {trabalho} mais rápido",
  "bonus": [ { "em": "trabalho", "vezes": 1.15 } ] }
```

O texto do traço usa o número da ficha. Quem mudar 1,15 para 1,2 muda a regra e a frase juntas.

### 3.4 O conferidor

É o da BASE-5 (`SheetCheck`), com mais tipos. Roda ao abrir o jogo, no comando `fichas conferir` e num teste.

- **Erro, não carrega:** campo desconhecido, obrigatório ausente, id repetido, referência a algo que não existe, valor do enum sem ficha.
- **Obrigatório por tipo:** toda peça diz o `menu` ou o motivo de estar fora dele (`"fora_do_menu": "vai no vão da parede"`). Toda peça diz se queima. Todo item diz o `tipo`. O esquecimento vira erro com arquivo e linha.
- **Aviso, carrega e lista:** sem ícone próprio (hoje são 117 de 194 itens), sem modelo (121), usando arte provisória, sem fala, sem uso nenhum.

### 3.5 Burst, memória e build

- Só dois jobs em Burst leem estas tabelas hoje: o crescimento das plantas (`Crops`) e o movimento da fauna (`Professions`). O resto é C# comum, então **uma lista em memória, indexada pelo número, basta**. Não vale fazer BlobAsset para tudo.
- Quando a otimização levar necessidades e estoque para Burst, os campos numéricos usados lá viram um blob, feito a partir das mesmas fichas.
- Ler um vetor custa menos que passar por um `switch` de 194 casos. O ganho deve ser pequeno e não foi medido.
- A otimização quer testar IL2CPP, que remove código que parece sem uso. As classes de ficha precisam ser preservadas (`link.xml`), senão as fichas carregam no editor e falham no jogo gerado. Isto vale também para a BASE-5.

### 3.6 O que não entra

- Fórmula, `se/senão` ou variável dentro da ficha. Precisou de lógica, a ficha cita uma função registrada pelo nome.
- Editor visual de fichas.
- Uma ficha genérica com campos livres. Cada tipo tem os seus campos, e um campo só entra quando a primeira ficha o usa.
- Tarefa, comportamento, geração de mundo ou tela descritas em dados.

---

## 4. As que valem refazer

Cada fase é um lote. A regra é a mesma em todas: primeiro o teste que tira o retrato dos valores de hoje, depois a troca, depois a comparação. As funções que o resto do jogo chama (`ItemCatalog.Name`, `PartCatalog.Beauty`) ficam com o mesmo nome e passam a ler da ficha. Assim o resto do código não muda na mesma hora.

### 4.0 Base (2 lotes)

- **F1.** `Voxels/Fichas/`: carregador, conferidor, recarga, comandos da bancada (`fichas`, `ficha id=`, `fichas recarregar`, `fichas conferir`) e `FichasTests`. É o mesmo código que a BASE-5 pede na Fase 1 dela.
- **F2.** O retrato: um teste chama toda função de catálogo para todo valor de cada enum e grava em `Tests/Ouro/catalogos.json`. É barato, porque as funções já existem e não precisam de mundo.

### 4.1 Pensamentos (1 lote)

**Problema:** o que é um pensamento está em seis listas, e a lista esquecida não reclama.

**Prova:** `Thoughts.cs:159, 243, 286, 369` (nome, fala, valor, duração), `GameUI.Balloons.cs:436` (ícone), `Government.cs:597` (os que contam como medo). A lista `lives` do teste em `ExplorationAndStatsTests.cs` também cresce a cada um.

**O que vem:** sede (2), velhice e luto (2 ou mais), clãs, lendárias.

**Ficha:** `nome`, `humor`, `dias` (0 dura enquanto a causa durar), `fala`, `icone`, `medo`.

**Continua em código:** quando o pensamento aparece. As 54 chamadas de `Thoughts.Add` e as 28 de `Set` são regra de jogo.

**Fase:** P1, as seis listas viram ficha. As 28 falas que faltam são texto novo, então vão num commit separado, para você ler. **Risco:** baixo. **Esforço:** 1 lote.

### 4.2 Peças de colocar (3 lotes)

**Problema:** uma peça tem uns 25 fatos simples, cada um numa lista própria.

**Prova:** 49 listas em 13 arquivos (apêndice A), mais o menu (`GameUI.Submenus.cs:57`) e uma cópia velha dele que nunca é mostrada (`GameUI.Hud.cs:496`). O troféu da galhada, a peça mais simples possível, tocou 21 linhas em 10 arquivos, uma delas nessa cópia morta. O poste de oferenda tocou 19 linhas em 10 arquivos e mesmo assim ficou sem botão.

**O que vem:** barril de água (EXTRA-5), lápide (EXTRA-6), seis peças de praça (EXTRA-9), lendárias instaladas ou expostas, e as peças do Astra com arte própria.

**Ficha:** nome, grupo do menu, ícone, texto, custo, moedas, ocupação, beleza, marco da praça, queima, luz (alcance e se aparece na tela), fogo para o frio, aquecida pela lava, passável, barra invasores, quebrável, contêiner, na parede, tem modelos, volta ao estoque, modelo e modelo provisório.

**Continua em código:** desenho de porta, janela, cerca e máquina; encaixe de eixos; o uso de cada peça (dormir, sentar, trabalhar); regras de lugar próprias, como a do altar perto da lava, citadas pelo nome.

| Fase | O que entra | Prova |
| --- | --- | --- |
| C1 | Os fatos simples: beleza, custo, moedas, queima, luz, fogo, passável, quebrável, na parede | Retrato igual para as 65 peças |
| C2 | Menu, ícone, texto e nome. Junta com `PlaceCatalog`, que o ramo Acesso criou. Apaga a cópia morta | Todo grupo do menu com as mesmas peças; nenhuma peça sem menu ou motivo |
| C3 | Ocupação em caixas e modelo por ficha. Formas estranhas (moinhos, roda d'água, porta) seguem em função com nome | As mesmas células nas 8 direções; `AnimationClipTests` |

**Risco:** baixo em C1 e C2, médio em C3. **Esforço:** 3 lotes.

### 4.3 Itens e receitas (3 lotes)

**Problema:** o item é o conteúdo mais comum do jogo e o que tem mais listas.

**Prova:** 44 listas em 23 arquivos (apêndice B). O teste que varre os itens confere nome, cor e valor. As outras não têm varredura, e as que esquecem um item caem num padrão calado: carga 10, "Outros", "Procure no mercado". Há duas funções `IsTool` com listas diferentes (`Pieces.cs:116`, `Outposts.cs:192`) e duas `IsWeapon` (`Pieces.cs:110`, `Militia.cs:89`). As receitas já são uma tabela de 136 linhas, o que é bom, mas têm seis campos diferentes para dizer "ainda não liberada" (`Origin`, `Knowledge`, `Alchemy`, `Spirit`, `Witch`, `Sky`), e o lugar na lista é a identidade delas no save. A wiki de receitas lê o C# com expressões regulares (`Tools/wiki/extract_recipes.py`).

**O que vem:** cantil, barril, lápide, sete lendárias, equipamentos novos, bens das vilas de clima.

**Ficha do item:** nome, plural, tipo (comida, material, metal, ferramenta, arma, roupa, móvel, poção, outro), valor, carga, cor, alimento, prato, estrago por dia, forma da pilha, resiste à lava, combustível, de onde vem, ícone provisório. **Ficha da receita:** id, ofício, oficina, ingredientes, saída, segundos, nível, forjada, frasco, e um campo `liberada_por` (`"tabua:Alembic"`, `"bruxa:1"`, `"origem:vale"`).

**Continua em código:** o que o item faz. Beber, vestir, acender e plantar são ações.

| Fase | O que entra | Prova |
| --- | --- | --- |
| I1 | Os números e nomes de `ItemCatalog`, estrago, pilha, lava | Retrato igual para os 194 itens |
| I2 | O tipo do item vale para as duas telas, para `IsWeapon`, `IsArmor`, `IsTool`, `IsFurniture` e para "de onde vem" | Retrato igual nas regras. Nas telas muda de propósito, com a tabela de antes e depois |
| I3 | As 136 receitas em ficha, com id e `liberada_por` em função registrada. A wiki passa a ler o JSON | Cada receita com os mesmos ingredientes, tempo e motivo de bloqueio |

**Risco:** baixo. A quantidade é grande e o retrato cobre tudo. **Atenção:** `Item.Log` é o número zero, igual a "nenhum item" no C#. A ficha escreve a ausência do campo, e nenhum código novo deve comparar item com `default`. **Esforço:** 3 lotes.

### 4.4 Roupa, arma e ferramenta em uso (3 lotes)

**Problema:** cada peça de vestir é um campo sim/não no aldeão. Uma nova pede campo, save em três lugares, defesa, tela, regra de vestir, regra de tirar e regra de largar ao morrer.

**Prova:** `Equipment` tem 9 peças assim (`Defense.cs:219`), mais 2 ferramentas em `ToolGrade` e `Villager.IronSword`. O componente é lido em 26 arquivos. A regra do corpo está em `VillagerJobs.cs:1555` e `:1599`, `VillagerFrost.cs:327`, `VillagerSwamp.cs:154` e `VillagerHeat.cs:107`, e nenhuma é igual à outra. Dar efeito às peças de aço negro, à flecha de obsidiana e à cinza tocou 21 arquivos de código (`a84c7562`, ramo Acesso), que ainda acrescentou outra lista para quem morre (`Belongings.cs`).

**O que vem:** os seis espaços aprovados (arma, mão livre, cabeça, corpo, acessório, ferramenta), as lendárias, o cantil no cinto.

**Desenho:** o aldeão passa a ter seis espaços, cada um com o item e o registro da peça (autor e qualidade). O espaço e os números vêm de `combate/equipamento/` (BASE-5, seção 9.2). Para fora da luta, a ficha ganha `serve`: `{"frio": 2}`, `{"calor_do_vulcao": true}`, `{"miasma": 0.5, "dias": 5}`.

**Continua em código:** a decisão de ir se vestir (com frio, no aviso de ataque, na mancha) e a comparação entre duas peças.

| Fase | O que entra | Prova |
| --- | --- | --- |
| Q1 | Os seis espaços no lugar dos campos, por trás das perguntas de hoje ("tem elmo?"). Save, tela e largar ao morrer viram um laço só | As mesmas defesa, ataque, frio e Miasma em todas as combinações possíveis hoje, inclusive as erradas |
| Q2 | Uma função só de vestir e trocar, com `serve`. Corrige os erros E1 e E2 | Um item por espaço; o que sai volta ao estoque; nenhuma peça some |
| Q3 | Ferramentas e armas de ofício entram nos espaços; `IronSword` e `ToolGrade` saem | Tempo de corte e de mina iguais por peça e qualidade |

**Risco:** médio, porque mexe no save e na luta. **Quando:** depois de integrar o ramo Acesso e a frente dos orcs, e antes da Fase 6 da BASE-5 e da tela de equipamentos. **Esforço:** 3 lotes.

### 4.5 Bônus (3 lotes)

**Problema:** cada mecânica nova acrescenta o próprio multiplicador numa linha de código, e ninguém vê a conta inteira.

**Prova:** `VillagerSystem.WorkSpeed` (`VillagerSystem.cs:493`) junta 23 fontes. O `MECANICAS.md` (linha 357) lista 8. O passo junta outras 10 (`PrepareWalk`, `:974`). Fome, cansaço, sono e cura têm mais umas 18 em `UpdateNeeds`. O valor final só é lido pelos testes (`WorkSpeedNow`). Os mesmos grupos de tarefas ("arar, plantar, colher") aparecem escritos em cinco lugares. Há 26 textos de traço, título, mérito, linhagem e prato com o valor digitado à mão, e um deles troca "8%" por "12%" com busca de texto (`VillagerTraits.Effect`).

A conta do melhor caso, na lavoura: ânimo 1,2 × mão verde 2 × origem do vale 1,2 × linhagem 1,12 × mérito 1,12 × corpo 1,15 × prato 1,1 × aposentados 1,3 × tônico 1,2 × enxada épica 1,35 × mestre 1,2 = **11,5**. Fabricando, o melhor caso dá 5,5.

**O que vem:** fraqueza da Dura (EXTRA-5), velho a ×0,8 e ensino ×1,5 e ×2 (EXTRA-6), carroça gasta (EXTRA-8), efeitos por ofício, lendárias, decretos novos.

**Desenho:** uma lista de bônus por aldeão e outra por vila. Cada linha diz de onde vem, no que mexe, em que grupo de tarefa, quanto e até quando.

```
valor = (base + tudo que soma) × tudo que multiplica, dentro do mínimo e do máximo da conta
```

A ordem é fixa e escrita num lugar só. Como hoje todo bônus de trabalho multiplica, o resultado fica igual. O combate segue a ordem própria dele (BASE-5, 3.6) e lê a mesma lista.

- **Contas:** trabalho, passo, fome, cansaço, sono, cura, experiência, preço de compra, preço de venda, visitas, alerta dos orcs, amizade com vizinhos.
- **Grupos de tarefa**, escritos uma vez: obra, fabrico, lavoura, corte, mina, coleta, pesca, cura.
- **Vira ficha:** o que é fixo (12 traços, 9 títulos, 5 méritos, 4 linhagens, 11 marcas, posturas, governos, caminhos, origens, faixas de frio e Miasma).
- **Continua em código:** o que depende do momento (estar no escuro, ter luz perto, ressaca). A função diz se vale, e o número vem da ficha.
- **Ajuda o que você pediu sobre trabalho repetido:** hoje a conta é refeita por aldeão a cada quadro de trabalho. Com a lista, ela só é refeita quando algo muda, ou poucas vezes por segundo. Fecha com o item B1 da otimização.

| Fase | O que entra | Prova |
| --- | --- | --- |
| B1 | Trabalho e passo pela lista | Mesmo número, com diferença até 0,00001, em 2 000 aldeões sorteados com todas as tarefas |
| B2 | Fome, cansaço, sono, cura e as contas da vila | Um dia de jogo com os mesmos valores no fim |
| B3 | A ficha do aldeão mostra "Trabalho 138%" com as linhas que formam o número; os textos usam o valor da ficha | Todo número mostrado vem da lista |

**Risco:** médio: é o número que mais mexe no ritmo do jogo. O sorteio de 2 000 casos cobre isso. **Esforço:** 3 lotes.

### 4.6 As que esperam a mecânica delas

**Avisos do que aconteceu (2 lotes, abrindo a EXTRA-9).** Hoje quem faz algo acontecer chama pelo nome cada interessado. Uma morte (`Defense.Die`) chama alianças, família, prefeito, livro, governo, milícia e luto. As conquistas pedem 88 interessados. A EXTRA-9 já desenhou a saída certa (`Feats.Report`, uma linha por acontecimento). Só peço que ela sirva a todos: quem quiser saber se inscreve, e som, metas e tela deixam de ler o texto do diário (erro E12). O primeiro lote faz o aviso e muda morte, nascimento, fabricação e ataque vencido. O segundo é a tabela de conquistas, que já nasce em ficha. A chamada direta continua onde a ordem importa, como a aliança que precisa sair antes de o casamento acabar.

**Animais de criação (1 lote, com EXTRA-7). Feito em 27/12:** `Fichas/animais/criacao.json` e `mascotes.json`, lidas por `AnimalSheets`; o retrato dos valores de antes está em `AnimaisTests`. São 4 espécies e 15 listas, e a cabra, já declarada, cai no valor padrão em dez delas. O mascote mostra o caminho: `PetRules.Species` tem uma linha por espécie, e "nenhum outro lugar pergunta 'é coelho?'". Ficha com nomes por sexo e idade, dias de cria e de crescer, vaga, preços, abate, o que come e o que dá. A tabela de mascotes vai junto, sem mudar.

**Ofícios (2 lotes, com a Fase 2 da BASE-5).** Um ofício novo custa de 17 a 28 linhas em 8 a 11 arquivos, sem contar as tarefas dele. A fila não tem nenhum civil novo, então não vale parar para isso. A BASE-5 vai criar as fichas de guarda, arqueiro e cavaleiro, e as outras entram com os mesmos campos: nome, ferramenta, de qual ofício vem e em que nível, aptidão, cores, chapéu, o que acha na expedição, benefício por nível. As tarefas de cada um continuam em `Decide`.

**Poções (1 lote, com a próxima).** Item, efeito, duração, regras de uso e descrição numa ficha só. O efeito que dura vira uma linha na lista de bônus. Conserta o limite de 15 (E13).

### 4.7 As que ficam para a otimização

**Tarefas (3 lotes).** A escolha do que fazer (`Decide`, com umas 80 tentativas em ordem) é o coração do jogo e **deve continuar em código**, como `OTIMIZACAO-analise.md` já recomenda. O que cabe em tabela são os fatos de cada tarefa: atributo que usa, grupo de bônus, som, pose, se o alarme a interrompe, se conta como trabalho no campo. Hoje isso está em umas 15 listas soltas. Entra com B1 e B2 da otimização, que vão abrir `VillagerJobs.cs` de qualquer jeito.

**Blocos (2 lotes).** `BlockDefinition` já é um blob com marcas de sólido e opaco. As outras perguntas (queima, derrete, é chão natural, é rápido de andar) entram como marcas ali, e o Burst lê um número no lugar de 30 comparações. Nenhuma mecânica da fila pede bloco novo.

**Save do aldeão (2 lotes).** Conferi os 164 campos do aldeão e os 162 da vila: todos são gravados e lidos. O sistema dá trabalho e funciona. A otimização vai separar "copiar os dados" de "escrever no disco" (A7), e essa é a hora de cada parte do aldeão ganhar o próprio bloco, como os módulos `FrostSave` e `SwampSave` já fazem.

**Números no save (2 lotes).** O save guarda números, e o `MECANICAS.md` tem uma tabela para os ramos não escolherem o mesmo. O conserto é gravar no começo do save a lista de nomes de cada enum e traduzir ao carregar. Depois disso a tabela à mão acaba e uma ficha pode mudar de lugar. Como os saves de hoje são descartáveis, só precisa estar pronto antes do primeiro que você queira conservar.

---

## 5. A ordem, casada com a fila

| Passo | Quando | O que | Lotes |
| ---: | --- | --- | ---: |
| 0 | Já | Integrar o ramo Acesso. Consertar os erros da seção 6 que sobrarem | 1 |
| 1 | Já | Base: F1 e F2 | 2 |
| 2 | Já | Pensamentos, o piloto. Você abre uma ficha, muda um número e vê no jogo | 1 |
| 3 | Junto de EXTRA-4, que não toca em nada disto | Peças (C1 a C3) e itens (I1 a I3) | 6 |
| 4 | Com EXTRA-7 | Animais de criação em ficha | 1 |
| 5 | Antes de EXTRA-8, EXTRA-5 e EXTRA-6, que trazem bônus novos | Bônus (B1 a B3) | 3 |
| 6 | EXTRA-8, EXTRA-5 e EXTRA-6 | Barril, cantil e lápide já entram como ficha | 0 |
| 7 | Com EXTRA-9 | Avisos e conquistas | 2 |
| 8 | Depois da frente dos orcs, antes da Fase 6 da BASE-5 | Equipamento em espaços (Q1 a Q3) | 3 |
| 9 | Com a BASE-5 | Ofícios em ficha, na Fase 2 dela | 2 |
| 10 | Na otimização | Tarefas, blocos, save em blocos e números no save | 9 |

- As cinco áreas com a base somam **15 lotes** (passos 1, 2, 3, 5 e 8). O conserto dos erros é mais 1.
- O passo 3 precisa terminar **antes de EXTRA-5**, que é a primeira a trazer peça e item novos.
- BASE-5 e BASE-6 podem andar ao mesmo tempo em ramos separados, desde que a base F1 seja feita uma vez só. Os arquivos que as duas tocam são `Defense.cs`, `Pieces.cs` e `VillagerComponents.cs`, no passo 8.
- As listas de peças e itens são o lugar onde mais ramos se cruzam. Avisar as outras frentes antes do passo 3 e fazer C1, C2, I1 e I2 em sequência rápida.

---

## 6. Erros encontrados

Todos lidos no código, nenhum reproduzido. "Acesso" é o ramo `worktree-agent-acd8df735c69363a0`, que ainda não foi integrado.

| # | O que acontece | Onde | Situação |
| --- | --- | --- | --- |
| E1 | Quem veste armadura de escamas, colete de escamas ou traje e sente frio, sem casaco no estoque, vai buscar um colete. O colete é gasto e não é vestido. Como ele continua sem colete, busca o próximo, até acabar o estoque | `VillagerFrost.cs:327` pede; `VillagerJobs.cs:1599` recusa depois de gastar | Consertado (26/12) |
| E2 | Dá para usar duas roupas de corpo. O lutador com colete de escamas põe a armadura de escamas por cima e soma +3 e +1,25 de defesa. O casaco e o traje também entram por cima das escamas | `VillagerJobs.cs:1557` e `:1577`, `VillagerFrost.cs:327`, `VillagerHeat.cs:107`; soma em `Defense.cs:331` | Consertado (26/12) |
| E3 | Tenda, caixa de gelo, câmara fria, tapete de pele, poste de oferenda, altar ígneo e crânio do dragão não têm botão no Colocar. Sem o altar, o jogador não chega ao Mago de Fogo | `GameUI.Submenus.cs:57` | Consertado no Acesso |
| E4 | A podridão aparece na faixa da ficha como "Resfriado", que passa em infinitos dias e pode virar febre. A etiqueta de cima diz certo | `GameUI.FichaVida.cs:191` | Consertado (26/12) |
| E5 | Quem está com febre ou podridão tem o pensamento "Está resfriado" | `VillagerSystem.cs:448` | Consertado (26/12) |
| E6 | Na nevasca, o relógio e a previsão mostram sol (ou lua) | `GameUI.Hud.cs:90` | Aberto |
| E7 | 28 pensamentos sem fala. 13 deles são ruins, e o aldeão reclama com "Hoje foi um dia calmo" | `Thoughts.cs:243`, usado em `VillagerSystem.cs:353` | Consertado (26/12) |
| E8 | O lampião de cristal ilumina o trabalho (até 12 blocos na caverna) e não acende luz na tela | `Ambience.cs:141` só conhece a lamparina e o poste | Consertado (26/12) |
| E9 | O estoque da Cidade e a janela do armazém classificam por listas diferentes: discordam em 23 itens. "Outros" tem 92 itens numa e 82 na outra. Onze armas, roupas e ferramentas caem em "Outros" no armazém. A regra do "Barro" nunca vale, porque procura com maiúscula | `GameUI.Town.cs:360-374`, `GameUI.Storage.cs:37` | Consertado (26/12) |
| E10 | Minério e barra de ferro-do-céu queimam na lava, embora a regra diga que minério e metal resistem. A escama de dragão também queima | `LavaColony.cs:278` | Consertado (26/12) |
| E11 | "Como fazer" manda procurar no mercado 33 dos 55 insumos brutos, inclusive escama de dragão. Também cita o apicultor, que deixou de existir; o menu ainda fala do oleiro | `GameUI.RecipeTree.cs:277`, `GameUI.Submenus.cs:113` | Consertado (o oleiro em 26/12; o resto no Acesso) |
| E12 | Seis regras dependem do texto que o jogador lê. Mudar a frase muda o jogo, e há um script que troca frases depois de cada integração | `CartSystem.cs:147` ("perto"), `Towns.cs:391` ("falta"), `VillagerForest.cs:356`, `GameUI.FichaVida.cs:81` ("com febre"), `Sounds.cs:124`, `GameUI.Town.cs:373` | Consertado (26/12) |
| E13 | A lista de reservas de poção comporta 15 e já há 14. A segunda poção nova quebra | `Alchemy.cs:117` | Consertado (26/12) |
| E14 | O peixe cru vale como comida no catálogo e nas telas, mas ninguém o come. Peixe cego e carne crua são comidos | `Colony.cs:1277` e `:1289` | Consertado (26/12) |

**Cuidado na integração do Acesso:** o `PlaceCatalog.cs` dele foi escrito antes da EXTRA-10. Ainda cita o santuário, que saiu, e não tem o troféu da galhada. O teste de varredura que ele traz deve acusar o troféu, o que mostra o valor de conferir por varredura.

**Documento atrasado (acertado em 26/12):** a fórmula da velocidade de trabalho no `MECANICAS.md` (linha 357) lista 8 fatores e o código tem 23.

**Código morto (apagado em 26/12):** o ramo `colocar` em `GameUI.Hud.cs:496` nunca é alcançado e ainda recebe manutenção. A Fase C2 o apaga.

**Já conhecido em `LACUNAS.md`, e causado pelo mesmo problema:** aço negro e flecha de obsidiana só tinham a receita (M-045 e M-046, resolvidos no Acesso), e as vilas do frio, do brejo e da mata continuam desligadas com bens provisórios, embora os bens delas já existam (M-036, `TownKinds.cs:46`).

---

## 7. O que deixar como está

- **Plantações:** acrescentar uma cultura são 3 ou 4 linhas num arquivo, e o modelo é achado pelo nome.
- **Clima:** oito tempos e quatro listas. Falta só o ícone da nevasca.
- **Eventos mundiais:** os cinco têm arquivo próprio e as mesmas etapas. As 13 listas estão juntas e fáceis de ver. No sexto evento, uma tabela com as funções de cada um resolve em meio lote.
- **Diplomacia, enviados, governo e promessas:** poucos casos, cada um com regra própria. Os números entram na lista de bônus e as ações ficam em código.
- **Postos, cidades e vilas vizinhas:** são sistemas diferentes de verdade. Uma ficha os esconderia.
- **Biomas, árvores e lugares especiais:** a geração nova já está juntando isso numa função só (`PlaceShape`), em outra frente. Mexer agora criaria conflito.
- **Metas:** onze, numa tabela que serve. Passam a ouvir os avisos quando eles existirem.
- **Telas:** há 42 arquivos porque as telas são diferentes. As listas dentro delas (menu, categorias, ícones) já somem com as fichas.
- **Ferramentas do mouse:** cada uma tem o próprio jeito de clicar e arrastar.
- **Arte por item:** achar o modelo pelo nome do item funciona bem. O conferidor só passa a listar o que falta.
- **Mascotes:** a tabela de espécies da EXTRA-3 já é o modelo a seguir.
- **`Decide`, a escolha do que cada aldeão faz:** a ordem das tentativas é o comportamento do jogo e se lê bem em código.

---

## 8. Riscos e aceite

| Risco | O que fazer |
| --- | --- |
| Reformar no meio de muitas frentes e gerar conflito | Fases pequenas, na ordem da seção 5, com as funções antigas mantidas por fora |
| Um valor mudar sem ninguém notar | O retrato de F2, comparado em toda fase |
| Erro de digitação numa ficha chegar ao jogador | Conferidor no teste e ao abrir o jogo |
| Virar um sistema que prevê tudo | Seção 3.6: um campo só entra com a primeira ficha que o usa |
| Funcionar no editor e falhar no jogo gerado | Um teste de fumaça no executável, com `link.xml`, já na F1 |
| Código gerenciado escapar para o Burst | Os dois jobs que leem catálogos recebem números prontos; procurar "Burst error" nos logs |

**Pronto quer dizer:**

1. Todo valor de `Item`, `PartKind` e `ThoughtKind` tem ficha, e tirar um campo obrigatório faz o teste falhar com arquivo, linha e id.
2. O retrato bate em todos os valores, fora os que uma linha da seção 6 mandou mudar.
3. Um enfeite novo entra no jogo só com o nome no enum, a ficha e o modelo: aparece no menu, é construído, dá beleza, queima, é salvo e carregado. Um teste faz isso com uma peça de mentira.
4. Mudar um preço ou um bônus na ficha e rodar `fichas recarregar` muda o jogo aberto.
5. Nenhum aldeão usa duas peças no mesmo espaço, e nenhuma peça some ao trocar de roupa.
6. A ficha do aldeão mostra o trabalho total e cada linha que o forma.
7. Buscar no código por listas de itens ou peças fora do carregador só acha ações, nunca fatos.

---

## 9. Decisões do Felipe

**Respondidas em 26/12:** as cinco como recomendado ("pode seguir com as cinco"). Pensamentos, peças e itens viram fichas antes da EXTRA-5; bônus iguais na reforma, com a conta visível e o teto decidido depois; veste-se a roupa do perigo do momento, e em ataque a armadura; peixe cru se come só sem outra comida e a escama de dragão resiste à lava; save durável quando outras pessoas jogarem.

| # | Pergunta | Recomendado |
| --- | --- | --- |
| 1 | Paramos para refazer essas cinco antes das próximas mecânicas? | Sim para pensamentos, peças e itens, antes da sede (EXTRA-5). O resto entra na hora marcada na seção 5. |
| 2 | Os bônus de trabalho continuam multiplicando entre si, até 11,5 vezes? | Manter igual na reforma. Depois, com a conta visível na ficha do aldeão, decidir se põe um teto. Um teto de 3 vezes seria um bom ponto de partida para testar. |
| 3 | Quando faltar espaço no corpo, o que o aldeão veste? | A roupa que protege do perigo do momento (frio, calor, mancha, luta), e a que sai volta ao estoque. Em ataque, a armadura ganha. |
| 4 | Peixe cru pode ser comido, como a carne crua? | Sim, só quando não houver outra comida. Escama de dragão deve resistir à lava. |
| 5 | A partir de quando um save precisa continuar valendo nas versões seguintes? | Quando você der o jogo para outras pessoas jogarem. Até lá, saves seguem descartáveis e os nomes no save podem esperar. |

---

## Apêndice A. As 51 listas de uma peça

`MechanicalParts.cs` (24): `IsWindmill` 231, `SailRadiusOf` 235, `BowspritOf` 244, `WindCapacityOf` 253, `Name` 261, `IsMechanical` 331, `AllowsDiagonal` 334, `IsSource` 337, `IsMachine` 339, `LocalFootprint` 344, `LocalPorts` 503, `UseOf` 548, `Passable` 585, `Bars` 588, `ForceSeconds` 591, `OnWall` 598, `Beauty` 602 e 606, `CoinCost` 628, `IsMonument` 636, `Configurable` 653, `HasTiers` 705, `IsAncient` 712, `Reinforced` 714.

Regras na vila (17): custo `VillagerComponents.cs:983`, gostos `VillagerComponents.cs:523`, quebrável `Defense.cs:170`, máquinas `Defense.cs:276-278` (3), `SiegeEngines.cs:45-47` (3), `Engineers.cs:47`, madeira `LavaColony.cs:22`, aquecida `LavaColony.cs:153`, luz `Lighting.cs:14` e `DeepCaves.cs:459`, fogo `Frost.cs:249`, contêiner `Stockpiles.cs:325`, incenso `SwampCreatures.cs:294`.

Tela (10): menu `GameUI.Submenus.cs:57`, ícone 69, texto 103, menu morto `GameUI.Hud.cs:496`, modelos em `ObjectArtRenderSystem.cs:92, 132, 227, 533, 609, 625`. A luz desenhada (`Ambience.cs:141`) é uma condição solta e ficou fora da contagem.

## Apêndice B. As 44 listas de um item

`Construction/Colony.cs` (11): nome 516, plural 716, cor 879, valor 1071, alimento 1265, comidas 1289, prato 1292, móvel 1297, minérios 1306 e 1308, carga 1319.

Regras na vila (24): `Pieces.cs:110, 113, 116, 127`, `Spoilage.cs:14, 33`, `StackLayout.cs:35`, `Stockpiles.cs:35`, `LavaColony.cs:155, 278`, `Outposts.cs:192`, `Militia.cs:89, 91`, `Alchemy.cs:145`, `AncientForest.cs:568`, `Diplomacy.cs:265, 688`, `Journeys.cs:122`, `Pets.cs:161`, `Spending.cs:134`, `Travellers.cs:182`, `VillagerComponents.cs:522, 600`, `VillagerJobs.cs:1917`.

Tela (9): `CozyTheme.cs:143`, `GameUI.Storage.cs:37`, `GameUI.Town.cs:360, 366, 372`, `GameUI.RecipeTree.cs:277`, `GameUI.Balloons.cs:463, 466`, `VillagerModel.cs:691`.
