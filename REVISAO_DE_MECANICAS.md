# Revisão de mecânicas · 18/12/2026

Leitura do código em `Assets/Game` (cerca de 79 mil linhas, 211 commits em 7 dias) cruzada com `PROGRESSO.md`, `MECANICAS.md`, os quatro documentos de direção e os mods do fórum do Stonehearth. Nada foi executado: tudo aqui é leitura de código. Onde está escrito "provável", o erro foi deduzido e ainda precisa ser reproduzido.

As propostas de como reestruturar cada mecânica estão em [ESPECIFICACOES_DE_MECANICAS.md](ESPECIFICACOES_DE_MECANICAS.md).

> **Atualização de 18/12, depois da auditoria.** A leitura acima foi feita sobre o commit `d5f7d4c` (17/12, 22h31). Onze commits entraram depois e mudam estes pontos:
>
> - **Caravanas dos vizinhos com escolta** já existem (`f9c5416`). A linha "caravanas de vizinhos não existem" da seção 4.3 não vale mais.
> - **A carroça comercial é içada em paredões naturais de até 13 blocos e atravessa rio por balsa** (`b8f0438`, `163106e`). Isso contorna a regra "sobe 1, exige rampa e ponte" e foi tratado como desvio da direção: volta a exigir obra quando houver ferramenta de rampa e ponte.
> - **Carroça bloqueada** espera o terreno mudar perto do corredor, em vez de tentar a cada 8 s (`9be8833`). Continua sem limite de tempo e sem cancelar.
> - **Rondas por pontos, turnos e postura por grupo** já existem (`cdf38b5`, `4cfbac7`), o que cobre a ideia de pontos de patrulha da seção 6.
> - **Defensores acordam e perseguem** patrulhas e predadores (`d6d71e3`).
> - **O fazendeiro rega os canteiros na estiagem** (`5f50b52`), o que alivia o alcance de 1 célula da irrigação.
>
> O restante da revisão não foi reconferido contra esses commits.

## 1. O resultado em uma página

O núcleo da vila é sólido: construção, produção com fila, estoque físico, lavoura, clima, água e a caminhada dos aldeões funcionam de verdade e têm teste. O problema está no que foi construído por cima nos últimos dias.

1. **Os Horizontes 1 a 4 estão marcados como integrados, mas quase tudo neles é contador, marca ou desenho.** Posto avançado, cidade satélite, prefeito, cerco, emboscada, governo, linhagem, mérito, doença de rebanho e exploração de cavernas existem no save e na tela, mas não mudam o que o jogador decide.
2. **Há furos que desmontam um pilar inteiro.** A ameaça orc pode ser desligada para sempre no dia 2 com um guarda e um cavaleiro. Muralha, porta e portão não barram ninguém. A engenharia tem um único consumidor, que duas manivelas de 1 tora já saturam.
3. **O retrabalho tem causa estrutural, não é azar.** Cada sistema distante foi feito primeiro como relógio e depois refeito como físico. O save é escrito à mão num arquivo só. Os números de balanceamento estão espalhados em código. Duas sessões editam a mesma branch.
4. **A direção dos documentos continua certa.** O que falta é uma base comum para tudo que existe fora da vila, antes de continuar empilhando recursos sobre ela.

## 2. Alegado × verificado, por horizonte

| Horizonte | O PROGRESSO diz | O código mostra |
| --- | --- | --- |
| 1 · Mundo vivo | Acampamento, patrulhas, estandarte, predadores, caça, ferro | Um acampamento só, sem níveis, feito de 17 blocos decorativos. Os atacantes nascem a 36 blocos do estandarte, não saem do acampamento. Duas patrulhas andam em círculo e voltam no mesmo instante em que morrem. Fauna: os animais aparecem em volta dos moradores; são sempre 2 lobos e 1 urso no mundo. Caça e ferramentas de ferro funcionam. |
| 2 · Vizinhos e logística | Postos, entregas, carroças, vizinhos, seca, doença, escoltas, lobos de guarda | Posto é um objeto desenhado, sem voxel nem obra; a equipe é teleportada e tem fome e sono congelados. A carroça percorre rota real, mas estrada não muda nada para ela. Vizinhos são dois números e até 6 cabanas vazias. Seca é evento fixo de calendário. Doença é pausa de 3 dias curada por botão. Lobo de guarda é uma aura imortal. |
| 3 · Capital e traços | Linhagens, méritos, governo, Centro Regional | Linhagem dá +8% numa tarefa; mérito dá +10 a 15% e sai quase sozinho (80 blocos, 25 fabricações, 1 expedição). Governo é um número fixo escolhido uma vez. Cidade satélite é o mesmo posto renomeado. Prefeito é um campo que só muda uma borda na tela. |
| 4 · Fantasia | Cavernas, cultivo, encosta gelada | Registrar caverna ao andar no subsolo, até 4 canteiros de 1 bloco, um botão que troca 2 cogumelos por 1 chá, e uma encosta fria que dá resfriado sem colete. |

## 3. Os furos que derrubam um pilar

Estes vêm antes de qualquer conteúdo novo.

| Furo | Evidência | Consequência |
| --- | --- | --- |
| "Expulsar orcs" encerra a ameaça para sempre | `Defense.cs:466-600`: soma de força ≥ força do acampamento + 3; com 0 ou 1 ataques isso é 4, ou seja, um guarda e um cavaleiro. `Cleared = true` desliga ataques, patrulhas, emboscadas e cerco. | O pilar de ameaça some no dia 2 com um botão. |
| A derrota quase não acontece e não persiste | `Defense.cs:955, 1214-1248`: a contagem de 12 s zera sempre que o chefe leva dano; `ColonyDefeat` não é salvo. | Um combatente perto do estandarte impede a derrota; recarregar desfaz. |
| Muros, portas e portões não defendem | `VoxelReader.cs:95-96`: porta e portão são passáveis para todos; orcs e lobos usam o mesmo caminho dos aldeões. | Fortificar não serve para nada. A dica do portão afirma o contrário. |
| O combate é uma aura | `Defense.cs:880-950`: todo combatente no alcance fere todos os orcs ao mesmo tempo, sem alvo nem linha de visão. | Arqueiro acerta através de parede; um guarda vence a incursão máxima. Posicionamento e composição não importam. |
| A engenharia não gera decisão | `MechanicalParts.cs:285-288`: só o moinho de pedra consome força (demanda 4). Manivela dá 2 sem ninguém girar. | Roda d'água (12) e moinhos de vento (até 45) não têm onde gastar. |
| A carroça ignora estrada | `CartRoutes.cs:142`: custo fixo `10 + 3×desnível`. | A regra "carroça sobe 1, exige estrada e ponte" existe só pela metade: o desnível vale, a estrada não. |
| Entrega pode travar para sempre | `Towns.cs:750-756`: rota bloqueada tenta de novo a cada 8 s sem limite, sem botão de cancelar; a vila não gera pedido novo enquanto isso. O teste aceita a carroça parada. | Comércio com aquela vila fica preso. |
| A fauna dá carne infinita | `WildFauna.cs`: lobos e urso são repostos em até 4 s e ficam fora da contagem por região. | Não existe ecologia para gerir. |
| As moedas sobram | `TownRank.cs:253-265`: o caminho Ofício rende 2% ao dia sobre o cofre inteiro, sem teto. Não há gasto recorrente. | Economia sem tensão no meio do jogo. |

## 4. Auditoria por área

### 4.1 Aldeões e ofícios

O enum tem 24 ofícios: Trabalhador, 21 escolhíveis e os dois legados (Lenhador e Minerador, ainda presentes em aptidão, cores, modelos e dezenas de testes).

| Ofício | O que tem de próprio no código | Veredito |
| --- | --- | --- |
| Fazendeiro, Carpinteiro, Artesão de pedra, Cozinheiro, Ferreiro, Pescador, Guarda | Tarefas ou receitas próprias | Mantém |
| Caçador | Caça real; os laços são uma tarefa sem objeto (ponto aleatório, 15 s, 50%) | Mantém, unifica a caça |
| Arqueiro | Único que usa posto de vigia | Mantém |
| Curandeiro | Colhe o triplo de ervas, levanta caído em 2 s | Raso, mas útil |
| Pastor | Tosa e alimenta ovelhas | Raso |
| Bardo | Toca 30 s a cada 90 s | Raso |
| Tecelão | 6 receitas | Raso |
| Cavaleiro | Só ataque 2 e defesa 3 | Raso |
| Cartógrafo | Nada fora do botão de expedição | Raso |
| Engenheiro de cerco | Basta um de pé em qualquer lugar para balistas e catapultas atirarem | Raso |
| Oleiro | 3 receitas atrás de Artesão especialista | Raso, portão caro |
| Apicultor | Só colhe mel ×1,5 | Redundante com Fazendeiro |
| Curtidor | 1 receita, na bancada do carpinteiro | Redundante |
| Fundeiro | Só ataque 1,5 e alcance 5 | Redundante com Arqueiro |
| Besteiro | Só ataque 2,5 e alcance 9; nem usa vigia | Redundante com Arqueiro |

Outros achados:

- **XP não está ligado ao ofício.** Cortar e minerar somam XP no ofício atual, qualquer que seja. Lutadores não ganham XP lutando. Para virar Cavaleiro, o Guarda precisa de 600 XP que na prática vêm de cortar árvore.
- **Escala de XP inconsistente.** O jogo usa 200 e 600; a ficha usa 20 e 60 e mostra "Faltam -130 XP". O teto do treino é 59, da escala antiga, então treinar nunca leva a experiente.
- **Bônus de aposentados ignora 8 ofícios** (`VillagerSystem.cs:54`: vetor de 16 posições para 24 ofícios).
- **Reservas vazam em interrupção** (provável): quando um aldeão cai, é capturado ou sai em viagem, itens e pedidos reservados não são liberados, o que pode travar pedidos de repetição.
- **A morte limpa pela metade**: bancada pessoal, pet e pedidos na fila do morto ficam órfãos; o viúvo pode ter mais dois filhos.
- **Atributos**: Músculo diz afetar "carregar" e não afeta. Espírito só entra em aptidão. Aptidão vale apenas +6 de humor.
- **O que está bom**: necessidades, humor por pensamentos (os 40 têm gatilho), promoção por ferramenta, motivo de ociosidade visível em quatro lugares.

### 4.2 Ameaça, combate e fauna

Além dos furos da seção 3:

- A primeira incursão é timer puro (dia 2). As seguintes exigem um morador a 14 blocos de uma patrulha que circula a 74 blocos da vila, ou um posto a 30 blocos do acampamento. Na prática o jogador ou nunca mais é atacado, ou é sem entender por quê.
- O pedágio de 60 moedas pode ser pago sem limite, inclusive contra o chefe.
- Escalador e escavador só agem quando não há caminho, e têm erros prováveis: buraco de 2 de altura para corpo de 3, madeira que cai na primeira batida, escada que só sobe um lado. Nenhum tem teste.
- Armadilha atordoa para sempre (provável): não é consumida e o orc não sai da célula.
- Existem três formas de caçar (ordem de abate, zona de caça, laços) com rendimentos diferentes para o mesmo coelho.
- O aviso "Defender-se" é uma decisão sem custo: apertar é sempre certo.
- Seca e doença são relógios. Doença de lavoura não existe.

### 4.3 Mundo externo e logística

- **Três simulações distantes diferentes, sem regra comum**: postos (teleporte e contadores), caravanas (rota real com carroça desenhada) e viagens (o aldeão some por 2 dias). O posto ainda reaproveita a marca de "em viagem até o ano infinito" para dizer "lotado no posto".
- **Cinco arquivos de exploração sem modelo comum**: jornada do cartógrafo, reembarque (que se chama Expedition), descoberta regional, cavernas e névoa. O saque da jornada não depende da região, e a jornada leva 2 dias seja qual for a distância.
- **Mercado estático**: o preço fica em ±2,5 a 7,5% da âncora e não reage ao que o jogador vende. O mercador vende 6 itens fixos; Mesa e Pedra, que as vilas pedem, não podem ser vendidas a ele. O histórico de preços congela nos primeiros 30 dias (erro em `MarketExchange.cs:153-158`).
- **Título da vila é pontuação**: qualquer obra com mais de 40 blocos conta como casa (40 pontos), o estoque soma sem teto, o título nunca cai e os três caminhos acabam todos adquiridos, então caminho não é escolha.
- **O que está bom**: mercador, viajante e imigrante chegam andando e são os pedaços mais sólidos da área. O save de postos e carroças é completo.

### 4.4 Produção, itens e economia

- **Itens sem destino**: ouro, prata, bronze e estanho só vendem. Vela não tem uso. Tijolo de pedra só entra no santuário. Carne, milho e laranja não têm receita. Mel e cera não têm cadeia. A picareta comum é consumida pelos postos e vendida por Pedravale; o machado comum só serve de ícone. A bancada do carpinteiro não tem receita.
- **Receitas sem escolha**: pão com frutinha ou com ovo dá o mesmo pão; três ou quatro receitas dão o mesmo ensopado. O pedido automático usa sempre a primeira receita. Nenhuma cadeia passa de 3 etapas e cada receita aceita no máximo 2 insumos.
- **Sem reserva de insumos**: dois artesãos e uma obra disputam o mesmo material; quem perde anda, falha e decide de novo. Transporte é a última prioridade do aldeão. O jogador não vê nenhum dos dois gargalos.
- **Criação em espiral**: o filhote passa a lotação, o cercado adoece. A política padrão (vender) só resolve com comerciante presente. Dá para fundar pasto muito antes de existir Pastor.
- **Qualidade** só existe em móveis e é um contador da vila, não acompanha o item.
- **Comida**: 15 alimentos, mas só dois pratos têm efeito. O pão domina.
- **Peixe cru** estraga e entra em festival, mas não conta como comida.
- **O que está bom**: fila de produção com manter estoque e cadeia automática, estoque físico com filtro e prioridade, forja em três etapas, lavoura com estação e clima.

### 4.5 Construção, engenharia e água

- **Dois modelos de casa e dois motores de obra**: casa por cômodo e casa à mão, cada uma com seu editor; e um motor abstrato que só os testes usam, enquanto o jogo usa outro.
- **Obras concluídas somem no save** (provável): depois de carregar, a tecla V não esconde o telhado do que foi construído antes, e "Desmontar parede" não acha paredes soltas.
- **Cancelar obra em andamento** deixa blocos e andaimes sem dono (provável).
- **Faltam as ferramentas de território**: não existem ponte, rampa, represa, canal, poço nem muralha como ferramenta. Ponte hoje só bloco a bloco.
- **Irrigação alcança 1 célula** e só vale durante a seca. Num campo de 14×14 só a borda junto ao canal é protegida.
- **A roda d'água rende conforme a velocidade do jogo** (provável): a 2× rende o dobro. Há também suspeita de que 3× vire 9× no tempo da simulação; precisa ser medido.
- **Código morto**: menu antigo de construção e de defesa em `GameUI.Hud.cs:431-588`, ferramentas Cômodo e Sobrado sem botão, etapa `Mechanisms` nunca usada.
- **O que está bom**: validação de apoio, andaimes, desfazer em 32 passos, água com represa salva, postos de vigia pela altura da torre construída.

### 4.6 Arquitetura

Os dez riscos, em ordem de gravidade:

1. **A simulação não controla o que está carregado.** Quem decide é a câmera, no cliente. Fora da área carregada ninguém anda, exceto a carroça. Acampamento, fauna e reinos distantes dependem disso.
2. **Três simulações distantes sem contrato comum.** Cada sistema novo vai inventar a quarta.
3. **Save monolítico e manual.** `Capture` tem 373 linhas e `RestoreColony` 542, tocadas em 31 commits; 8 commits corrigem algo que "perdia no save". Não há teste que avise quando um componente novo ficou de fora. O `colony.json` não é gravado de forma atômica.
4. **Política de versão de save indefinida.** Você decidiu que saves antigos são descartáveis, mas o código mantém ramos de compatibilidade e o `CONTINUAR_COM_CLAUDE.md` pede para preservá-los.
5. **Sem modelo comum de agente móvel.** Aldeão, orc, animal selvagem, animal de cercado e pet têm cada um sua posição, vida, passos e dano. Corpo de 3 e subida de 2 são constantes globais; a carroça tem outro buscador de caminho. Uma entidade móvel nova custa de 8 a 14 arquivos.
6. **Estado estático com recarga de domínio desligada.** 321 campos estáticos; contador de id de aldeão que não é salvo (o id de um morto pode ser reutilizado); dicionários por entidade que nunca são limpos ao trocar de mundo.
7. **`VillagerSystem` é um monólito** de 5 mil linhas com 13 dicionários de reserva e falha fora do save.
8. **Ordem implícita**: os sistemas de ataque e de fauna escrevem vida e posição dos aldeões sem ordem declarada. Os testes montam a lista de sistemas à mão, então a ordem real só roda em jogo.
9. **Conteúdo espalhado em `switch` por enum.** Um item com receita custa de 9 a 12 pontos de edição. Um caso esquecido vira erro em tempo de jogo, não de compilação. O estoque tem teto de 127 tipos de item (hoje são 102).
10. **Suposições de mapa pequeno.** Tudo nasce a menos de 110 voxels do estandarte por raio fixo. Para 2000 a 3000 voxels, a geração do mapa custaria cerca de 18 vezes mais e várias varreduras crescem junto.

Sobre os testes: são cerca de 290 em modo de edição, e cobrem bem as regras em mundos mínimos de 64 voxels. Não cobrem a ordem real dos sistemas, entidades em terreno descarregado nem carregar duas vezes na mesma sessão. Dos 52 testes em modo de jogo, 44 só abrem uma tela e gravam imagem para alguém olhar. O `testar.ps1` tem três grupos; não há grupo para defesa, fauna, vizinhos, postos, navegação ou água, nem um grupo "tudo".

## 5. Por que o vai-e-volta acontece

| Causa | Evidência | O que muda |
| --- | --- | --- |
| Recurso feito primeiro como relógio, depois refeito como físico | Entregas (timer, depois carroça), emboscada (cálculo, depois orc desenhado), posto (contador) | Decidir a regra de perto e longe uma vez, antes do próximo recurso |
| Horizonte marcado como integrado com uma fatia mínima | Tabela da seção 2 | "Pronto" passa a ter critério: jogável, salvo, visível e testado |
| Função nova e correção no mesmo commit, 5 a 15 arquivos | Histórico | Um assunto por commit |
| Balanceamento em código | Primeiro ataque mudou em 3 commits, custo de obra em 3 | Tabelas de dados |
| Documento diverge do código | `MECANICAS.md`: 4 blocos (são 24), pão rende 4 (são 2), 38 pensamentos (são 40), fila de 7 (sem limite), 4 patamares (são 5) | Gerar as tabelas do documento a partir dos dados |
| Duas sessões na mesma branch | Um stash ativo com 9 arquivos, 4 cenas em `Assets/_Recovery`, commit "…recuperados" | Uma sessão por branch, ou donos por pasta |
| Validação visual depende de olhar imagem | 44 de 52 testes de jogo só gravam PNG | Roteiro manual curto por entrega |
| Sistema removido pouco depois de feito | Tábuas e serraria, torre de vigia | Especificar antes de implementar |

## 6. O que os mods do Stonehearth ensinam

Fontes: 170 tópicos de mods atuais e 72 de mods antigos do fórum, lidos pela postagem de abertura; as notas de versão do ACE (0.9.2 a 0.9.6), os oito diários de design dele e os textos do repositório; e 90 tópicos de sugestões e críticas de design. As respostas dos jogadores nos tópicos longos foram só amostradas, e nenhum arquivo de regras do ACE foi aberto, então os números dele não estão aqui.

**Padrões.** Os mods mais curtidos são de conteúdo e mundo novos (pescador com arquipélago, pântano com clã goblin, cânion) e de decoração. Os mais vistos em proporção às curtidas são ferramentas de gestão: filtros de estoque melhores, fabricação automática de intermediários, pontos de patrulha, painel da vila. Os mods ambiciosos de magia e classes morreram quase todos no primeiro lançamento, e três autores admitem que não sabiam balancear. Em 2026 a comunidade ainda pede roda d'água movendo moinho e serraria, que é exatamente o que este jogo já tem.

**Ideias que valem trazer**, na ordem em que encaixam no que já existe:

| Ideia | Mod | Onde encaixa |
| --- | --- | --- |
| Pontos de patrulha colocáveis pelo jogador | Patrol Points | Guardas, vigias e a rota da carroça. Dá resposta legível à ameaça |
| Combatente trabalha quando não há ameaça, sem alternar à mão | UnitFramePlus | Guardas e milícia |
| Mostrar a composição da ameaça com antecedência | Tower Defense | Perigo legível, a partir de sinais territoriais e não de timer |
| Mercenários contratados por estandarte, com recarga | Ideia de 2025 | Escolta de caravana e ralo de moedas |
| Portão levadiço, ponte levadiça, escotilha | Fortify | Muralhas que defendem de verdade, movidas por engenharia |
| Tocha de mão que dá coragem à noite | Torch Mod | Luz como recurso de defesa |
| Lápide com o símbolo do ofício | Commemorative Tombstones | Peso para a morte, que já existe |
| Minério só em veios, com serras que não têm todos | Ore Scarcity | Motivo real para posto e expedição |
| Couro em etapas passivas: secar no varal, limpar, curtir na tina | Trapper+ | Dá corpo ao Curtidor |
| Esterco vira composto, que aduba o campo; seco, vira combustível | ACE Composting | Fecha o ciclo pasto e campo e dá resposta à seca |
| Comida podre vira composto | Building Colors | Dá destino à perda por estrago |
| Irrigação que melhora o solo com o tempo; poço com raio | Water Mod | Liga água, campo e seca |
| Embreagem que um aldeão aciona; máquina que pede torque mínimo | MechanicalMod | Decisão real na engenharia |
| Máquinas que também gastam combustível | MechanicalMod | Carvão e lenha passam a ter demanda |
| Nível de equipamento antes do metal | Primitive Armory | Preenche o início do jogo |
| Receita que exige traço, humor ou mérito do artesão | Custom Crafting Requirements | Liga mérito à produção, com poucas receitas especiais |
| Itens raros só achados explorando, com receita por pergaminho | Roll for Need | Razão para expedição; base para magia rara |
| Cristal em veios regionais que habilita um ofício | ZalMod | Modelo direto de magia rara por região |
| Runa em duas etapas, por dois ofícios | Enchanter | Magia como cadeia de produção |
| Painel fixo com itens acompanhados e o que falta para o próximo morador | Town Monitor | Tela de gargalos |
| Opções de geração do mundo (rios, lagos, marcos) | Extra Map Options | Barato e aumenta a rejogabilidade |

**O que não copiar.**

- Estoque ilimitado compartilhado, mochilas e baús gigantes: resolvem o estoque apagando a logística, que é o centro da direção.
- Transmutação de recursos e recurso infinito plantável: eliminam a razão de explorar e comerciar.
- Esteiras: concorrem com carroça, estrada e ponte.
- Classes de magia por talismã, sem custo nem limite: viram um soldado melhor. Os próprios autores não conseguiram balancear.
- Sede como necessidade: contraria a regra de não criar necessidade por realismo. Bebida pode entrar como conforto, nunca como obrigação.
- Decoração e armaria em massa, biomas só de aparência, reinos só de tema: são conteúdo de lista.
- Rei sem função: agrada e não dá jogo.
- Ofício de varredor e poeira: manutenção constante.

### 6.1 O ACE, o maior mod do Stonehearth

O ACE é a continuação do jogo feita pela comunidade com autorização dos criadores. Vale mais pelas lições do que pelo conteúdo.

**As três regras de ouro deles**, que servem para este jogo:

1. Nada mais complexo nem com mais microgerenciamento do que o jogo base já tem.
2. Tudo deve parecer feito pela equipe original.
3. Expandir com sistemas novos, não com mais do mesmo. Nas palavras do líder, a primeira cadeira cria jogo e a centésima só cria lista.

**Os recuos deles**, que poupam os mesmos erros aqui:

| O que fizeram | O que deu errado | Como consertaram |
| --- | --- | --- |
| Combustível como ingrediente de cada receita | Punia o deserto; o artesão buscava item a cada receita | A bancada é abastecida e uma unidade rende várias receitas |
| Aldeões bebendo de rios e lagos | Desempenho | Removido; poço cavável desde o início |
| 12 tipos de erva com sementes | Críticas e enquete | A vila "sabe" plantar; 8 tipos por função |
| Limite numérico de armadilhas de peixe | Artificial | Armadilhas próximas reduzem o rendimento umas das outras |
| Títulos por tudo | Excesso de avisos | Menos títulos e opção de silenciar |
| Um bônus de vila claramente melhor | Escolha óbvia | Reduzido, e cada escolha ganhou um parceiro comercial exclusivo |
| Feridas com remédio próprio | Risco de microgerenciamento | O remédio entra na fila sozinho |
| Moldes e intermediários só para alongar cadeia | Fila eterna no oleiro | Ainda reclamado em 2021 |

Dois avisos de processo: cada tarefa de transporte eliminada foi tratada como ganho de desempenho (comer direto do baú, combustível na bancada, material entregue no canteiro); e a raça dos anões, o conteúdo-vitrine, está adiada desde 2018 porque "terminar a base" nunca acaba.

**O que vale trazer do ACE:**

| Ideia | Onde encaixa |
| --- | --- |
| "Natureza selvagem" como número por área: cai com construção e desmate, sobe com mata; decide quanta caça e coleta há | Une fauna, caça e território num medidor só. Substitui a fauna que aparece em volta dos moradores |
| Material entregue no canteiro e descontado; o construtor só assenta | Foi o maior ganho de velocidade de obra deles. Resolve a disputa de insumos nas obras |
| Bancada abastecida com combustível | Dá uso ao carvão sem criar tarefa por receita |
| Mercador que chega de manhã, ocupa uma estrutura de mercado e fica o dia; paga mais por itens coerentes com quem ele é; o jogador puxa ou veta categorias | Dá cara aos vizinhos e direção ao comércio |
| Feridas que baixam a vida máxima até serem tratadas, com leito do curandeiro | Consequência para o combate e trabalho de longo prazo para o Curandeiro |
| Duas filas na oficina (fazer N e manter), com o motivo do bloqueio na dica | É a tela de gargalos dentro da oficina |
| Ingrediente bom aumenta a chance de produto bom; proficiência por categoria cresce com o uso | Liga lavoura, criação e ofícios; serve ao mérito por feitos |
| Títulos por estatística com "renome": conversar com um renomado alegra | Mérito com efeito social, não um multiplicador |
| Clima coerente com a fase da estação, e que afeta os inimigos também | Perigo legível e justo |
| Baú de pedido: junta e protege os itens de uma entrega aceita | Acaba com item de pedido sendo consumido pela vila |
| Umidade e luz como dois valores que somam bioma, estação, clima e irrigação; solo em três cores | Unifica seca, represa e lavoura. Cobertura sobre o campo reduz a luz |
| Visitante que ensina quando a condição dispara | Tutorial sem janela de texto |
| Ingrediente raro só é usado se faltar o comum | Protege material nobre sem ordem manual |
| Panela comunitária que qualquer um abastece | Boa para posto avançado |

A força mecânica do ACE ainda não foi lançada (prevista para a versão 1.0). Este jogo está à frente deles nisso.

### 6.2 O que as críticas dos jogadores dizem

Os textos longos do fórum convergem em cinco diagnósticos:

- **"Nenhum propósito para qualquer estrutura"**: dá para todos viverem ao relento. A cura proposta é o prédio ganhar função pelo que tem dentro. Aqui isso vale para muralha, taverna e oficina.
- **"O jogo virou caixa de areia com 25 aldeões"**: promessas de missões, comércio e múltiplas colônias não cumpridas com profundidade.
- **Sem alvo fixo, o jogador evacua**: se os inimigos vão atrás dos aldeões, basta fugir. A proposta de um monumento central que, se cair, encerra a partida é o que este jogo já faz com o estandarte. A mesma postagem propõe um contador de "consciência" do mundo que sobe com construções, estradas e postos, que é a ameaça reativa da direção.
- **Dificuldade boa vem de monstros e ambiente; a ruim é morrer por um detalhe invisível.** O exemplo dado: as ferramentas de pedra quebraram sem aviso e a vila acabou. Vale como regra para seca, doença e desgaste.
- **O jogador nada em ouro** e o preço alto não dá valor a nada.

Há um desacordo que só você resolve: uma crítica pede conflito mais intenso para haver história; outra pede que não se copie o tom de RimWorld, porque a positividade é o valor do Stonehearth. A direção atual (perigo com sinal prévio, derrota real, morte permitida) fica no meio.

Ideias destes tópicos que entraram nas especificações: bando orc que só alcança até onde suas fogueiras chegam; cobertura e altura nas muralhas; cercos com contramedida (madeira quebra, pedra não); tropa fora da vila leva ração; mapa em quatro estados (à vista, desconhecido, conhecido que desbota, cartografado); prédio que atrai visitantes pelo conteúdo; crônica de feitos.

## 7. O que ficou sem verificar

- Nenhum teste nem o Unity foram rodados. Os números de testes aprovados do `PROGRESSO.md` não foram conferidos.
- Todos os erros marcados como prováveis precisam ser reproduzidos antes de corrigir.
- Tempo real do `testar.ps1`, erros de Burst nos registros e o dono das 56 alocações persistentes.
- Persistência de barracas, armadilhas e monumentos.
- Se o conteúdo do stash ativo (trabalho em `WildFauna.cs`) já está no HEAD.
