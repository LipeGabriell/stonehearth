# Especificações de mecânicas · proposta para discussão · 18/12/2026

Como reestruturar cada mecânica antes de implementar, a partir do que a [revisão](REVISAO_DE_MECANICAS.md) achou no código. Tudo aqui é proposta. Os números são pontos de partida para ajustar jogando. As decisões que dependem de você estão reunidas na seção 6.

## 1. Como uma mecânica passa a ser especificada

Toda mecânica nova ou refeita preenche esta ficha antes de qualquer código. Se um campo ficar vazio, a mecânica ainda não está pronta para implementar.

| Campo | Pergunta que responde |
| --- | --- |
| Decisão | Que escolha o jogador passa a ter que não tinha? |
| Laço | Sinal → decisão → consequência, em uma linha |
| Regras e números | Tabela, com a fonte de cada número |
| Estados | Lista de estados da entidade e o que causa cada troca |
| Usa e alimenta | Que sistemas existentes ela lê e quais passam a valer mais por causa dela |
| Perto e longe | Como se comporta na área carregada e fora dela |
| Save | O que persiste e como retoma no meio de cada estado |
| Tela | Onde o jogador vê, que aviso recebe e que motivo de bloqueio aparece |
| Bordas | Sem caminho, morte do envolvido, save no meio, alvo destruído, cancelamento |
| Aceite | Testes de regra, teste de ida e volta no save, roteiro manual de 10 minutos |
| Fora | O que fica de fora desta fatia |

**Pronto** quer dizer as cinco coisas juntas: dá para jogar a decisão do começo ao fim; sobrevive a salvar e carregar em qualquer estado; o jogador vê o estado e o motivo de bloqueio sem abrir o painel de desenvolvedor; tem teste de regra e de save; e o `MECANICAS.md` foi atualizado no mesmo commit. Fatia que cumpre só parte entra no `PROGRESSO.md` como "em fatia", não como integrada.

**Regras de trabalho** que atacam as causas do vai-e-volta:

1. Um assunto por commit. Função nova e correção não se misturam.
2. Uma sessão por branch. Arte e jogo em branches separadas, juntadas por você.
3. Nada distante nasce como relógio. Ou usa a base da seção 2, ou espera por ela.
4. Número de balanceamento mora em tabela, nunca em `if`.
5. Cada entrega traz um roteiro manual curto para você jogar, em vez de imagem para olhar.

## 2. A base que vem antes do conteúdo

Seis consolidações. Sem elas, cada recurso dos horizontes vai repetir o padrão de ser feito como contador e refeito depois.

| # | Consolidação | O que muda | Por que agora |
| --- | --- | --- | --- |
| B1 | **A simulação decide o que fica carregado** | Um componente de âncora (`raio`) em aldeão, grupo orc, carroça, posto e câmera. O sistema de carregamento sai do cliente e passa a somar as âncoras. | Hoje fora da área da câmera ninguém anda. Acampamento, fauna e postos dependem disso. |
| B2 | **Uma regra só de perto e longe** | Tudo que é do jogador é sempre físico (carrega uma âncora). O que é do mundo é físico perto de uma âncora e agregado longe, com dois tipos de dado: **Sítio** (lugar fixo: acampamento, vila vizinha, toca, ruína) e **Grupo** (em trânsito: patrulha, incursão, caravana, matilha, mercador). | Hoje há três simulações distantes diferentes. Com esta regra, posto e equipe deixam de precisar de abstração. |
| B3 | **Agente móvel comum** | Componentes compartilhados de corpo, vida e passos, e um perfil de navegação (corpo, subida, queda) passado ao buscador de caminho. A carroça vira um perfil (corpo 2, sobe 1). Porta e portão passam a ter dono: abrem para a facção e bloqueiam as outras. | Hoje cada entidade móvel custa de 8 a 14 arquivos, e muralha não barra ninguém. |
| B4 | **Save por módulo** | Cada sistema registra seu próprio bloco de captura e restauração, como Postos já faz. Um teste falha quando existe componente persistente sem bloco. Arquivo da colônia gravado de forma atômica. Contador de id de aldeão vai para o save. | 8 commits consertaram perda no save. |
| B5 | **Tabelas de conteúdo** | Uma linha por item, por ofício e por peça com todos os atributos; os `switch` derivam dela. Teste que percorre o enum e falha se faltar linha. O `MECANICAS.md` passa a ser gerado das tabelas. | Item novo custa de 9 a 12 pontos de edição; o documento já diverge do código. |
| B6 | **Reservas e limpeza num lugar só** | Um serviço único de reserva (item, bancada, alvo) com liberação automática quando o dono morre, cai, é capturado ou muda de tarefa. Um ponto único que zera os estáticos ao trocar de mundo e no início de cada teste. | Reservas vazam em interrupção; estáticos sobrevivem entre partidas. |

Junto com a base, as correções pequenas já localizadas: escala de XP na ficha (200 e 600), vetor de aposentados (24 posições), histórico de preços, armadilha, buraco do escavador, botão de cancelar entrega, textos antigos de custo de obra, remoção dos menus mortos, e uma decisão sobre compatibilidade de save (seção 6).

Nos testes: um grupo "tudo" para rodar em segundo plano, um grupo por domínio, e um único cenário que monta o mundo pela lista real de sistemas.

## 3. Mecânicas reestruturadas

### 3.1 Ameaça orc

**Decisão.** Onde expandir, quando conter e quando atacar. Hoje a única decisão é apertar "Expulsar".

**Laço.** O acampamento cresce com o tempo e com o que saqueia → manda batedores e patrulhas que o jogador vê → o jogador contém (mata patrulha, queima suprimento) ou se prepara → a incursão gasta guerreiros reais do acampamento → defender bem enfraquece o acampamento e abre a janela para destruí-lo.

**O acampamento passa a ser um Sítio com três números:**

| Número | Sobe com | Cai com |
| --- | --- | --- |
| Guerreiros | +1 a cada 2 dias se Suprimento > 50, até o teto do nível | Cada orc morto, em patrulha ou incursão |
| Suprimento (0 a 100) | Caça da região (ligada à fauna), saque de incursão bem-sucedida | Cada incursão custa de 20 a 40; depósito queimado tira 50 |
| Alerta (0 a 100) | Patrulha vê morador (+5), vê construção, estrada ou posto no território (+10, uma vez por conjunto), orc morto (+8), posto no território (+2 por dia), carroça avistada (+3) | −2 por dia sem contato; pedágio −30 |

**Níveis.** Acampamento (teto 6 guerreiros, 1 patrulha), Fortificação (14, 2 patrulhas, paliçada e torre), Fortaleza (26, 3 patrulhas, chefe). Sobe de nível com guerreiros no teto e Suprimento ≥ 80 por 3 dias, e no mínimo 8 dias no nível atual. O nível depende do tempo do mundo e do que o jogador deixa acontecer, nunca da população da vila.

**Comportamento pelo Alerta.**

| Alerta | O que o acampamento faz | Sinal para o jogador |
| --- | --- | --- |
| 0 a 24 | Só patrulha o próprio território | Fumaça na direção do acampamento, mais densa por nível |
| 25 a 49 | Manda batedor até a borda da vila; se ele volta, +15 | Batedor visível; matá-lo antes de voltar impede o ganho |
| 50 a 74 | Incursões pequenas em postos, carroças e campos afastados | Rastros perto do alvo na véspera; viajantes trazem boato |
| 75 a 100 | Incursão na vila; com chefe (Fortaleza), vai ao estandarte | Tambores na noite anterior, com 6 horas ou mais de aviso |

**Contra-jogo**, tudo físico, com os lutadores andando até lá (o grupo carrega âncora):

- Emboscar patrulha: baixa guerreiros, sobe Alerta.
- Queimar depósito: tira Suprimento, atrasa a próxima incursão e pode impedir a subida de nível.
- Resgatar cativos, que passam a estar presos de fato no acampamento.
- Destruir o acampamento: derrubar o totem com o chefe morto ou ausente. A região fica segura. Em mapa Médio e Grande há mais de um acampamento.

**Derrota.** A contagem no estandarte passa a ser disputável em vez de zerar: sobe enquanto só há orcs a 4 blocos e desce enquanto só há defensores. Três avisos (chefe saiu, chefe entrou na vila, estandarte sendo tomado). A derrota é salva. Só acampamento em nível Fortificação ou acima manda chefe, então as primeiras incursões não acabam com a partida.

**Sai.** Seed fixa do acampamento, atacantes que nascem a 36 blocos do estandarte, "Expulsar" por soma de força, reposição instantânea de patrulha, pedágio sem limite (passa a custar mais a cada uso e não vale contra o chefe).

**Aceite.** Uma partida em que o jogador não faz nada e é atacado no dia X com aviso; outra em que mata dois batedores e o ataque atrasa; outra em que queima o depósito e o acampamento não sobe de nível; salvar e carregar em cada estado.

### 3.2 Combate e fortificação

**Decisão.** Onde postar quem, e o que construir. Hoje posição e composição não importam.

- **Alvo e cadência.** Cada combatente tem um alvo e um intervalo de ataque; à distância exige linha de visão. Acaba a aura.
- **Três papéis, três funções.** Guarda segura a linha e o portão. Arqueiro ataca de longe e ganha alcance e proteção em altura e atrás de ameia. Cavaleiro atrai os inimigos próximos para si.
- **Fundeiro e Besteiro deixam de ser ofícios.** A funda vira a arma da milícia; a besta vira equipamento do Arqueiro especialista (mais dano e alcance, cadência menor).
- **Milícia.** Um sino convoca os civis com Coragem ≥ 50; pegam funda ou lança no estoque, defendem e voltam ao trabalho quando o sino para. Convocar custa um pensamento ruim nos convocados e a produção parada.
- **Muralha que defende.** Portão e porta bloqueiam facções inimigas (base B3). Cada bloco e portão tem resistência pelo material: madeira cede a machado, pedra só a escavador ou aríete. Escalador e escavador viram a contramedida legível: matar quem carrega a escada interrompe a escalada.
- **Máquinas de cerco são operadas à mão** (decidido em 18/12). Vale a regra geral do jogo: nada funciona sem um aldeão fisicamente no lugar.
  - **Balista:** um operador, que recarrega e atira. Mira sozinha num inimigo por vez, com linha de visão.
  - **Catapulta:** dois operadores, um que recarrega e um que atira. O jogador clica nela, escolhe **Escolher alvo** e marca uma área no chão dentro do alcance (4 a 16 blocos); ela bate sempre ali, em todos os que estiverem na área, sem precisar de linha de visão. Sem alvo marcado não atira, e só atira quando há inimigo na área.
  - **Recarga depende de quem recarrega:** quanto mais Músculo, mais rápido.
  - **Qualquer aldeão pode operar** (decidido em 18/12). Um recém-chegado opera no nível básico.
  - **Manejo se aprende operando.** Cada aldeão guarda experiência de manejo de máquinas, na mesma gaveta em que já guarda a de cada ofício; ela sobe ao operar e ao treinar na máquina em tempo de paz, e melhora recarga e pontaria. Experiência guardada de Arqueiro também ajuda na pontaria da balista.
  - **O Engenheiro faz as máquinas e ensina.** Ele é quem constrói balista, catapulta e o resto da engenharia. Sem obra para fazer, vai até uma máquina com operador e ensina: quem treina ou opera com um engenheiro por perto aprende em dobro, pela regra de mentor que o treino já usa (8 blocos).
  - Sem operador a postos, a máquina fica parada. O alvo da catapulta é salvo com a peça.
- **Feridas.** Quem cai e é tratado volta com a vida máxima reduzida até descansar em leito de enfermaria. O remédio entra na fila sozinho.
- **Lutador ganha XP lutando e treinando**, não cortando árvore.
- **"Defender-se"** sai como botão sem custo. O aviso de ataque continua pausando e leva a câmera ao local.
- **Pontos de patrulha** colocáveis; guardas alternam entre eles e trabalham quando não há alerta.

### 3.3 Fauna e natureza

**Decisão.** Quanto caçar e quanto desmatar em cada região, e onde pôr o pasto.

- **Uma população só**, por região, para todas as espécies (hoje lobo e urso ficam de fora). Os animais vistos são essa população materializada perto de uma âncora. Matar um tira da contagem; reposição lenta, por dia.
- **Natureza selvagem** como número da região: cai com construção e desmate, sobe com mata. Define o teto de presas. É a ideia do ACE que une caça, coleta e território.
- **Cadeia simples.** Lobos comem cervos. Com poucos cervos, a matilha procura rebanho. Assim, caçar demais perto de casa traz lobo ao pasto, e o jogador entende por quê.
- **Matilha como Grupo** com toca (Sítio) e território. Uivo na noite em que entra numa região com moradores ou rebanho; rastros na manhã seguinte. Urso tem toca em região de serra e não sai dela.
- **Cerca barra animal** (base B3). Pasto volta a exigir cerca fechada.
- **Uma forma de caçar.** A zona de caça é a única; o Caçador abate dentro dela respeitando uma cota por espécie que o jogador ajusta. Os laços viram objeto físico colocado na zona, para caça pequena. A ordem de abate avulsa fica como prioridade sobre um animal.
- **Lobo de guarda** come carne por dia, pode ser ferido e morrer, e luta de verdade.

### 3.4 Postos e logística

**Decisão.** Vale manter gente naquela região? O que construir para a carga chegar?

- **Posto é construído.** Uma expedição leva um estandarte de posto e o finca; isso abre uma área onde o jogador usa as mesmas ferramentas de construção, ou escolhe uma planta salva. O posto precisa de cama, estoque e comida para a equipe.
- **A equipe mora lá de verdade.** São aldeões normais, com fome, sono e humor, que carregam âncora. Acabam o teleporte e a marca de viagem infinita.
- **A função vem do que se faz lá**, não de um tipo escolhido em menu: marcar mineração, corte, caça ou vigia no local, como na vila.
- **Linha de suprimento com dois limiares** que o jogador ajusta por posto: manter N de comida e ferramenta; despachar quando houver M de carga. A carroça faz o resto.
- **Carroça é um agente** com o perfil corpo 2, sobe 1. Estrada reduz o custo do passo; sem rota de carroça, carregadores levam a pé um quinto da carga, mais devagar, em vez de travar.
- **Ferramentas de território**: ponte (vão com apoio nas duas margens), rampa (converte degrau de 2 em dois de 1), além da estrada. São obras normais, com custo e etapas. A tela de rota mostra onde a carroça para e por quê.
- **Carroça bloqueada** espera um tempo limitado, avisa, e o jogador pode cancelar e reaver a carga.
- **Ataque ao posto** é uma incursão pequena física (seção 3.1), não uma marca.
- **Cidade satélite** fica para depois do posto estar bom. Proposta: ao graduar, o posto ganha autonomia, com população própria e um prefeito que decide sozinho; o jogador define política (especialização, tributo, rota) e não microgerencia.

### 3.5 Vizinhos, caravanas e comércio

**Decisão.** Com quem negociar, o que escoltar, que rota proteger.

- **Vila vizinha como Sítio**: estoque agregado por categoria, população que cresce e cai, necessidades que mudam com a estação e com o que recebe. Perto de uma âncora, materializa praça de mercado, casas com moradores de rotina simples e guardas. As casas saem das plantas do próprio sistema de construção.
- **Caravana como Grupo** nas estradas: dos vizinhos (com guardas) e do jogador (com escolta que ele escolhe). Longe de âncora, avança pela rota e resolve encontros por força; perto, é física.
- **Emboscada** acontece em qualquer território hostil (orc ou matilha), não só a 12 blocos de um ponto. Aldeão pode cair. Socorrer caravana vizinha dá relação e recompensa.
- **Mercador** chega de manhã, ocupa a barraca e fica o dia, com estoque e moedas finitos. Paga mais pelo que a vila dele quer. É salvo.
- **Preço reage** ao que o jogador vende e à situação da vila de origem.
- **Baú de pedido**: ao aceitar um pedido, os itens são separados e protegidos.
- **Mapa maior** é pré-requisito para vizinhos físicos e fica condicionado a medir antes (seção 6).

### 3.6 Ofícios

De 24 valores no enum para 18 ofícios, cada um com algo que só ele faz.

| Mudança | Como fica |
| --- | --- |
| Lenhador, Minerador | Saem do enum, dos modelos e dos testes |
| Fundeiro | Sai; a funda é a arma da milícia |
| Besteiro | Sai; a besta é equipamento do Arqueiro especialista |
| Oleiro | Vira especialização do Artesão de pedra: com forno de olaria, o artesão experiente faz cerâmica |
| Apicultor | Vira tarefa do Fazendeiro experiente com fumigador |
| Curtidor | Ganha cadeia própria: varal de secagem, tina de curtimento. Produz mochila (mais carga por viagem), selaria da carroça, armadura leve e odre de expedição |
| Engenheiro de cerco | Vira **Engenheiro**: carroças, pontes, portões com guincho, máquinas de cerco, e as peças mecânicas que hoje são do carpinteiro. Opera fisicamente |
| Cartógrafo | Papel de navegador em expedição de grupo; mantém o mapa (seção 3.11) |
| Bardo | Além da música, canta os feitos: quando alguém ganha um mérito, a vila recebe um pensamento bom |
| Pastor | Trata rebanho, doma lobo em nível alto, e o pasto só pode ser fundado havendo um |
| Curandeiro | Cuida de feridos em leito, de rebanho doente e de lavoura doente |
| Caçador | Rastreia: revela rastros de matilha e de batedor orc antes dos outros |

**XP por ofício.** Só ações do ofício contam. Corte e mineração do Trabalhador não dão XP de outro ofício. Lutadores ganham em treino e em combate. O teto do treino acompanha a escala nova.

**Aptidão** passa a valer algo: quem trabalha no ofício em que tem jeito aprende mais rápido.

### 3.7 Aldeões: traços, mérito e história

**Decisão.** Quem mandar para a tarefa arriscada, quem promover, quem proteger.

- **Personalidade** (inata): mantém os 12 traços, com os multiplicadores alinhados (hoje um vale ×2 e os outros ×1,15 a ×1,3).
- **Linhagem** (herdada): em vez de +8%, o filho de um especialista começa com parte do XP do ofício dos pais e aprende esse ofício mais rápido. Colonos iniciais e imigrantes também chegam com uma.
- **Mérito** (conquistado): deixa de ser multiplicador automático por contador. Passa a vir de acontecimentos raros e a mudar comportamento.

| Mérito | Como se ganha | O que muda |
| --- | --- | --- |
| Veterano | Sobreviveu a 3 incursões lutando | Não foge; quem luta ao lado ganha coragem |
| Matador de lobos | Abateu uma matilha | Lobos evitam a zona onde ele caça |
| Mestre | Fez uma obra-prima | Pode assinar itens; ensina aprendiz mais rápido |
| Resgatado | Voltou do cativeiro | Menos coragem, mais compaixão; pensamento bom duradouro por quem o resgatou |
| Desbravador | Voltou de 3 expedições | Expedição com ele anda mais e se perde menos |
| Enlutado | Perdeu parceiro ou filho | Luto longo; depois, laço mais forte com a família que restou |

- **Crônica da vila**: o diário passa a guardar os feitos por morador; a ficha mostra os três maiores. Lápide com o símbolo do último ofício. Item obra-prima guarda o nome de quem fez.
- **Renome**: mérito vale renome; conviver com alguém renomado alegra.
- **Morte** limpa tudo: bancada pessoal, pet, pedidos na fila, equipamento devolvido.
- **Famílias**: tela mostra parceiro e filhos; não se formam pares com ausentes, cativos ou caídos.

### 3.8 Produção e economia

- **Todo item tem destino.** Proposta para os órfãos:

| Item | Destino |
| --- | --- |
| Bronze (e estanho) | Nível intermediário de ferramenta e arma, antes do ferro |
| Cobre | Peças mecânicas (engrenagens, guinchos) |
| Ouro, prata | Moeda cunhada na vila e presentes diplomáticos; monumentos |
| Vela, cera | Luz interna: cômodo iluminado à noite permite ofício noturno sem penalidade |
| Mel | Hidromel na taverna (conforto, nunca necessidade) e remédio |
| Carne, milho, laranja | Receitas próprias com efeito distinto |
| Tijolo de pedra | Passa a ser o que a obra de tijolo consome |
| Carvão | Combustível da bancada: fornalha, forja e forno abastecidos, uma unidade rende várias receitas; lenha serve com rendimento menor |

- **Receitas alternativas produzem itens diferentes** ou saem. Pedido automático escolhe a receita cujos insumos existem.
- **Até 4 insumos por receita**, para móveis em níveis (simples, confortável, ornamentado) pedirem mais de um ofício, como você já tinha pedido.
- **Reserva de insumos** (base B6) e **material entregue no canteiro**: o carregador leva ao local da obra ou à caixa de entrada da bancada, e o artesão só trabalha.
- **Duas filas na oficina** (fazer N e manter), com o motivo de cada pedido parado. Uma tela de gargalos lista o que está bloqueado por insumo, por bancada, por transporte e por falta de ofício.
- **Qualidade acompanha o item** e vale para ferramenta, arma e comida, com efeito: ferramenta fina trabalha mais rápido, arma fina fere mais, comida fina alegra mais.
- **Comida**: menos alimentos que são só "comer cru", mais pratos com efeito distinto. Peixe cru conta como comida de emergência.
- **Criação**: pasto exige Pastor; política padrão é abater o excedente; doença tem causa visível (lotação, falta de ração, água suja) e é tratada por um aldeão, não por botão. Esterco vira composto, que aduba o campo.
- **Estrago**: perda gradual em vez da pilha inteira; comida podre vira composto.
- **Moedas**: juro do cofre sai. Entram gastos recorrentes ligados a escolhas: soldo de guardas e mercenários, manutenção de estrada e ponte, tributo ou presente a vizinhos. Mercador com moedas finitas.

### 3.9 Engenharia e água

- **Manivela** só gera enquanto alguém gira, e gera pouco.
- **Mais consumidores**, cada um ligado a um pilar:

| Máquina | Efeito | Pilar |
| --- | --- | --- |
| Serraria | Tábuas para obra | Construção (volta com as tábuas, se você aprovar) |
| Fole da fornalha, martelo da forja | Fundição e forja mais rápidas | Ferreiro |
| Bomba d'água | Leva água a canal em terreno alto | Seca |
| Guincho de portão e de ponte levadiça | Abre e fecha portão pesado | Defesa |
| Triturador | Mais minério por bloco | Mineração e postos |
| Tear mecânico | Tecido mais rápido | Tecelão |

- **Cada máquina tem demanda própria**, de modo que uma manivela não baste e roda d'água e moinho de vento passem a ser a resposta.
- **A roda rende o mesmo em qualquer velocidade de jogo** (corrigir e testar em 0,5×, 2× e 3×).
- **Irrigação**: o campo é irrigado se houver água a até N células de qualquer célula dele (proposta: 4), com o solo em três cores. Vale o ano todo, com bônus pequeno fora da seca.
- **Ferramenta de canal e de represa**, como obra. Represa com vazão finita pelo rio que a alimenta. Poço como ponto de água para campo e rebanho longe do rio.

### 3.10 Crises civis

Cada crise tem prenúncio, início, pico e fim, e pelo menos três respostas possíveis.

| Crise | Prenúncio | Respostas |
| --- | --- | --- |
| Seca | Previsão do tempo, nível do rio caindo nos dias anteriores | Canal e represa; poço; cultura resistente; estoque; comprar comida de vizinho; racionar |
| Doença de rebanho | Causa visível no cercado (lotação, ração, água) | Tratar com Curandeiro; separar os doentes; abater; reduzir lotação |
| Praga de lavoura | Campos grandes de uma cultura só, repetida | Alternar culturas; pousio com efeito real; queimar o campo afetado |

A seca deixa de ser fixa em todo verão: chance por ano, maior em bioma seco, com o prenúncio valendo como aviso. A dificuldade muda frequência e duração.

### 3.11 Progressão, governo e exploração

- **Título por marcos**, não por pontos. Cada título pede alguns marcos concretos de uma lista maior, para caber mais de um estilo de jogo. Exemplo para Vila: três de [mercado com barraca ativa, muralha fechada com portão, posto ativo, rota com vizinho, celeiro que atravessa o inverno, oficina com força mecânica].
- **Caminho é escolha de verdade**: um por partida, ou no máximo dois dos três.
- **Governo** muda como o jogo é jogado, não um número. Proposta: cada forma abre uma mecânica (Reinado: convocar milícia sem custo de humor e nomear um herdeiro; República: moradores votam uma prioridade por estação, com humor alto se atendida; Federação: contratos de fornecimento longos com vizinhos; Conselho de Fronteira: um posto a mais e equipe maior).
- **Expedição de grupo** substitui a jornada solitária de 2 dias. O jogador monta o grupo (navegador, combatente, curandeiro, carregador), escolhe destino e objetivo; o grupo anda de verdade (é um Grupo do jogador, sempre físico), leva ração e volta com o que aquele lugar tem.
- **Mapa em quatro estados**: à vista, desconhecido, conhecido (desbota sem visita) e cartografado (fixo, feito pelo Cartógrafo).
- **Um só registro de descobertas** no lugar dos três atuais. O reembarque muda de nome para não se confundir com expedição.
- **Fantasia** segue para o fim, como na direção. Dois modelos dos mods servem de base quando chegar a hora: recurso raro em veio regional que habilita um ofício, e magia como cadeia em duas etapas por dois ofícios. Cavernas ficam como hoje até lá.

## 4. O que sai ou se funde

| Sai | Motivo |
| --- | --- |
| Lenhador, Minerador, Fundeiro, Besteiro como ofícios | Legado ou redundância |
| "Expulsar orcs" por soma de força | Desliga o pilar |
| Juro de 2% ao dia no cofre | Gera sobra sem decisão |
| Botão "Defender-se" | Decisão sem custo |
| Botão de tratar rebanho, botão de infusão | Ação sem aldeão |
| Motor de obra abstrato usado só em testes | Os testes passam a usar o motor do jogo |
| Menus mortos de construção e defesa, ferramentas Cômodo e Sobrado | Código inalcançável |
| Cidade satélite e prefeito atuais | Voltam quando o posto estiver bom |
| Governo como modificador único | Refeito na seção 3.11 |

| Funde | Em |
| --- | --- |
| Oleiro | Artesão de pedra |
| Apicultor | Fazendeiro |
| Três formas de caçar | Zona de caça |
| Casa por cômodo e casa à mão | Um modelo de casa |
| Jornada, descoberta regional e cavernas | Expedição de grupo e um registro só |
| Posto, caravana e viagem | Sítio e Grupo |
| Emboscada duplicada em dois arquivos | Uma só |

## 5. Ordem proposta

| Etapa | Conteúdo | Você testa |
| --- | --- | --- |
| 0 · Limpeza | Correções localizadas da seção 2, remoção de código morto, decisão de save | Ficha de XP certa, cancelar entrega, armadilha |
| 1 · Base | B1 a B6 | Nada muda à vista; os testes novos passam |
| 2 · Defesa que importa | Combate com alvo, portão e muralha que barram, feridas, milícia, patrulha | Uma muralha segura uma incursão; um arqueiro na torre faz diferença |
| 3 · Ameaça viva | Acampamento como Sítio, três números, sinais, contra-jogo, derrota disputável | Os quatro roteiros de aceite da seção 3.1 |
| 4 · Natureza | População única, natureza selvagem, matilha com território, cerca, caça unificada | Caçar demais traz lobo ao pasto |
| 5 · Posto de verdade | Posto construído, equipe que mora, carroça agente, ponte e rampa, limiares | Fundar um posto mineiro, ligar por estrada, defender de uma incursão |
| 6 · Produção com decisão | Destino dos itens, combustível, canteiro, filas, tela de gargalos, engenharia com consumidores | Uma roda d'água que vale a pena construir |
| 7 · Ofícios e aldeões | Árvore de 18, XP por ofício, méritos, crônica | Um veterano que você não quer perder |
| 8 · Vizinhos e caravanas | Mapa maior, vila como Sítio, caravanas, mercador com estoque | Escoltar uma caravana até uma vila que existe |
| 9 · Crises e progressão | Seca e doença com respostas, título por marcos, governo, expedição de grupo | — |
| 10 · Satélites e fantasia | Como na direção | — |

As etapas 2 e 3 são o que os documentos de direção chamam de primeira fatia vertical, agora sobre uma base que não precisa ser refeita.

## 6. Decisões que dependem de você

1. **Base antes de conteúdo.** Aceita gastar as etapas 0 e 1 sem nada novo à vista? É a principal recomendação deste documento.
2. **Saves.** Descartáveis (apago os ramos de compatibilidade e subo a versão a cada mudança) ou preservados? Sua decisão anterior é a primeira; o `CONTINUAR_COM_CLAUDE.md` diz a segunda.
3. **Ofícios.** De acordo com tirar Fundeiro e Besteiro e fundir Oleiro e Apicultor?
4. **Tudo do jogador sempre físico.** Aceita o custo de manter carregada a área de cada posto e carroça, em troca de não haver simulação abstrata do que é seu? Implica um limite de postos (proposta: 3 ou 4).
5. **Mapa maior.** Medir primeiro o custo num mundo de 2000 voxels antes de decidir o tamanho, ou fixar o alvo já?
6. **Tom da ameaça.** A derrota pelo estandarte continua definitiva? Proposta complementar: ao perder, oferecer reembarcar com os sobreviventes.
7. **Tábuas e serraria.** Foram removidas na semana passada. Voltam como consumidor de força mecânica, ou a engenharia ganha consumidores sem elas?
8. **Bebida.** Entra como conforto de taverna (hidromel) ou fica de fora?
9. **Duas sessões em paralelo.** Passa a ser uma branch por sessão?
