# Lacunas que ficaram para trás

Levantamento de 22/12 sobre `feat/horizontes-h3` (b9635fe1). Entram também dois ramos ainda não juntados: `worktree-agent-a7d2ed86dfe9916d2` (H4-7, eventos mundiais) e `worktree-agent-a90b8e9ed7d8b5418` (ofícios: cinco níveis, qualidade, autoria e pedidos). O que vem deles está marcado **(ramo ainda não integrado)**. É só levantamento: nenhuma linha de jogo mudou.

Fontes: `specs/README.md` (o índice), `specs/PENDENCIAS-TELA-E-ARTE.md`, `MECANICAS.md`, `specs/INTERFACE-controle.md`, `specs/ARTE-controle.md`, as seções "Aceite" das 27 specs desta ponta (lidas critério por critério contra os testes), o código (por amostragem) e a lista do coordenador. "Conferido" quer dizer que olhei no código desta ponta; "não conferido" quer dizer que só a fonte afirma.

## Resumo

**Contagem por categoria** (238 abertas: 251 no levantamento, 15 fechadas, 10 em 22/12, 3 no lote 2, 1 no lote 5 e 1 no lote 8 da interface, na seção "Fechadas" no fim, I-038 e F-023 acrescentada):

| Categoria | Linhas |
|---|---|
| 1. Mecânica que falta | 60 |
| 2. Divergências e leituras assumidas | 37 |
| 3. Sem teste ou não verificado | 32 |
| 4. Defeitos conhecidos | 5 |
| 5. Telas | 32 |
| 6. Arte e animações | 39 |
| 7. Som | 3 |
| 8. Decisões abertas | 23 |
| 9. Desempenho | 10 |

Por quem resolve: 95 das abertas são "código, sem decisão".

**As 10 que mais pesam para quem joga agora (começo e meio do jogo):**
1. **T-001**: a defesa e o combate inteiros nunca foram vistos no jogo (MECANICAS §6). Dos roteiros manuais das specs, nenhum tem registro de ter sido feito (T-032).
2. ~~**X-001 e X-002**~~ (fechadas): no Reinado, "Nomear" na ficha não faz nada e não diz por quê; e "Deixar o cargo" deixa o rei abdicar, furando a regra do herdeiro.
3. ~~**X-003**~~ (fechada): "Pasto acaba em 0,0 dia" na aba Travando.
4. ~~**X-004**~~ (fechada): o texto de depuração (F3) fica por cima do resumo da vila no HUD novo.
5. **P-001**: o teste `TwelveVillagers_StayWithinTheFrameBudget` passa do limite de quadros lentos (de 4 a 19 quadros, contra o teto de 3).
6. ~~**A-001 e A-002**: o poço (2 × 2) e o suporte de armas (2,7 blocos de largura) transbordam do bloco que ocupam.~~ Fechadas em 22/12 (F-003).
7. **I-010**: para atacar o acampamento, reforçar ou retomar um posto e mandar ajuda numa emboscada, não se escolhe quem vai: vão todos os lutadores.
8. **M-010 e I-020**: a carroça não é peça colocada e não tem ficha (condutor, carga, rota).
9. ~~**M-003, M-004 e M-005**~~ (fechadas): as toras da escada, a tenda e as provisões da expedição saem do estoque sem ninguém andar até a pilha. Isso fura a regra 4 do README ("Tudo que o jogador faz é físico").
10. ~~**F-001**: os orcs escalam paredão de qualquer altura por regra provisória.~~ Fechada em 22/12: sobem só 2 blocos.

---

## 1. Mecânica que falta ou está pela metade

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte |
|---|---|---|---|---|---|
| M-001 | BASE-2 | Quem morre em viagem não deixa corpo no chão (não existe corpo no jogo). | M | código, sem decisão | README BASE-2: "o corpo no chão de quem morre em viagem (não há corpo no jogo…)" |
| M-002 | BASE-2 | "O destino deixa de existir" só é tratado para o acampamento orc. Falta conferir e tratar o posto e a cidade que somem com um grupo a caminho. | P | código, sem decisão | README BASE-2: "'destino deixa de existir' só para o acampamento (posto: H2-1)" |
| M-006 | BASE-2, H2-2 | A carroça não sobe a escada que o grupo constrói no paredão. | M | decisão do Felipe | README BASE-2: "a carroça não sobe escada, H2-2" |
| M-007 | BASE-3, H2-1, H2-4 | Falta a recusa de ordem direta "é de outro lugar", e a ordem sobre o posto tomado. Hoje não há ordem sobre objeto, só "andar até um ponto". | M | código, sem decisão | README BASE-3, H2-1 e H2-4 |
| M-008 | BASE-3, H2-1 | O ponto de reunião por assentamento está pela metade. A vila usa o ponto marcado e o posto usa o marco (`Defense.RallyPoint(em, settlement)`, conferido). O jogador não marca ponto num posto nem numa cidade. | P | código, sem decisão | README BASE-3 ("gancho em `Defense.RallyPoint`") e H2-1; `Defense.cs:472` |
| M-009 | BASE-3 | O crédito de material (`BuildCredit`) é um só para a colônia, não por assentamento (`BuildCredit.Of(em)`, conferido). Também faltam: o rebanho pertencer ao lugar pelo cercado, e o assentamento removido ficar "de ninguém" (hoje volta a ser da vila). | M | código, sem decisão | README BASE-3; `Construction/Colony.cs:409` |
| M-010 | H2-2 | A carroça não é peça colocada (2 × 1): fica estacionada perto do estandarte. | M | código, sem decisão | README H2-2; PENDENCIAS, Arte provisória, "Peça colocada na vila (2 × 1)" |
| M-011 | H2-2, H2-6 | Não existem a carroça quebrada nem o conserto pelo Engenheiro. | M | código, sem decisão | README H2-2 e H2-6 |
| M-013 | H2-2 | A marca de "falta rampa/ponte" não vai para o save. | P | código, sem decisão | MECANICAS, Carroça, Save: "A marca de 'falta rampa/ponte' não é salva" |
| M-014 | H2-1 | A carroça não vai uma última vez à ruína buscar o que sobrou; e falta definir quem a carrega lá. **Fechada em 22/12 (F-016): o jogador escolhe Buscar ou Ignorar; quem leva a carroça e a carrega lá é um morador da vila.** | M | decisão do Felipe | README H2-1 ("quem a carrega lá continua em aberto") |
| M-015 | H2-4 | Com Alerta de 50 a 74, o acampamento não escolhe entre o bando de estrada (H2-3) e o bando ao posto. A H2-3 já existe; o README ainda diz que não. | M | código, sem decisão | README H2-4: "a escolha entre o bando de estrada (H2-3, não existe ainda…) e o posto" |
| M-016 | H2-6 | Com o estandarte tomado, a expedição volta à vila em vez de ir ao assentamento de pé mais perto. | P | código, sem decisão | README H2-6 |
| M-017 | H2-6 | O tipo `Away` continua no código (81 referências), mas só o carregamento de save o põe (`GameSave.cs:1221`). É código morto (conferido). | P | código, sem decisão | README H2-6: "o tipo `Away` ainda existe (sem uso)" |
| M-018 | H1-3 | "Sem caminho" só aparece ao tentar atacar. A rota não é calculada antes para apagar o botão. | P | código, sem decisão | README H1-3 |
| M-019 | H1-3 | O grupo de ataque se junta onde entra na estrada, não no estandarte. | P | código, sem decisão | README H1-3 |
| M-020 | H1-2, H2-2 | A estrada no território da patrulha (gancho `RaidSystem.Works`). **Contradição:** o README H1-2 a dá como faltando, mas o MECANICAS diz que a patrulha já olha "obra, posto, estrada, rampa ou ponte marcada fora da vila". Conferir no código e corrigir o documento errado. | P | código, sem decisão | README H1-2 × MECANICAS §6, Patrulha |
| M-021 | H1-5 | Faltam os rastros da matilha no pasto (esperam a marca de rastro da H1-2). | P | código, sem decisão | README H1-5 |
| M-022 | H1-5, BASE-1 | A toca não tem âncora de carga própria. | P | código, sem decisão | README H1-5 |
| M-023 | H2-3 | A carroça da caravana vizinha é só desenho, não é entidade. | M | código, sem decisão | README H2-3; MECANICAS, Caravana vizinha |
| M-024 | H3-1 | Os viajantes não visitam a cidade: só chegam os imigrantes. | M | código, sem decisão | README H3-1 |
| M-025 | H3-2 | A patrulha rival não é grupo em viagem: a volta acontece por regra, na borda da área de interesse. | M | código, sem decisão | README H3-2 |
| M-026 | H3-2 | A gente do jogador não luta contra o guarda vizinho à vista. A ordem de ataque declara a guerra e marca o alvo (`WarTarget`), mas só há luta com os soldados invasores. | M | código, sem decisão | README H3-2; PENDENCIAS, H3-2 guerra |
| M-027 | H3-2 | O bando de guerra vizinho só ataca a vila; não ataca postos nem cidades. | M | código, sem decisão | README H3-2 |
| M-029 | H3-2 | Falta o tratamento dos feridos na hospedagem da aliada. Comer e dormir lá, pagando 1 moeda por pessoa, já existem. | P | código, sem decisão | README H3-2 |
| M-030 | H3-2 | A aliada não avisa quando vê orcs ("avisam quando veem orcs"). | P | código, sem decisão | README H3-2 |
| M-031 | H3-4 | A escolha de qual marca sai está pronta na API (`Marks.Replace`; conferido: ninguém a chama), mas hoje a quarta marca simplesmente não entra. | P | lote de interface 2 | README H3-4; PENDENCIAS, H3-4 vivência |
| M-032 | H3-4 | A marca Veterano conta quem tem tarefa `Defend` contra um `Raider` (`Lives.WatchRaid`, conferido). Falta conferir se o miliciano convocado entra nessa conta: o README diz "hoje só lutadores de ofício". | P | código, sem decisão | README H3-4; `Lives.cs:655-697` |
| M-033 | H3-5 | Faltam as linhas "carga esperando" (pede `WaitingSince`) e "item acabando" (pede `StockFlow`). Conferido: nenhum dos dois existe no código. | M | código, sem decisão | README H3-5; PENDENCIAS, H3-5 gestão |
| M-034 | H3-5 | As linhas silenciadas e os tempos da aba Travando não vão para o save. | P | código, sem decisão | README H3-5; PENDENCIAS, H3-5 |
| M-035 | BASE-4 | Falta a Parte C, inclusive `Journeys.Known` como conjunto. | G | código, sem decisão | README BASE-4 |
| M-036 | BASE-4 | Faltam as vilas de clima (frio, brejo, mata antiga), declaradas e desligadas. As vilas de pescadores e de pastores querem "grão e machado, provisório". | M | código, sem decisão | README BASE-4; MECANICAS §5, Cidades vizinhas |
| M-037 | H4-1 | O morcego (figurante) não existe. | P | código, sem decisão | README H4-1 |
| M-038 | H4-1 | O cartógrafo não cultiva o cogumelo luminoso. | P | código, sem decisão | README H4-1 |
| M-039 | H4-1, H3-5 | Falta a camada de recursos do mapa. Os dados estão em `DeepHallState`. | M | lote de interface 3 | README H4-1; PENDENCIAS, "H4-1 e H3-5" |
| M-040 | H4-2 | O grupo em viagem não leva poções além da cura dos lutadores. Hoje a expedição leva 1 dose de cura por pessoa e a milícia passa o óleo. | M | código, sem decisão | README H4-2 |
| M-041 | H4-3 | A carroça não para pela nevasca dentro de área carregada: lá o grupo anda a pé, a 60%. Só na estrada ele para. | P | código, sem decisão | README H4-3 |
| M-042 | H4-4 | O caçador não sai para caçar lagarto e sapo: ele e os lutadores só os ferem quando estão perto. | M | código, sem decisão | README H4-4 |
| M-043 | H4-4 | O passadiço dentro de um assentamento cobra só a tora, sem a resina. | P | código, sem decisão | README H4-4 |
| M-044 | H4-4 | A teia não se corta em 3 s: escava-se como bloco. | P | código, sem decisão | README H4-4 |
| M-045 | H4-6 | As flechas de obsidiana não entram no combate do arqueiro: só existe a receita. | P | código, sem decisão | README H4-6 |
| M-046 | H4-6 | As ferramentas e a espada de aço negro não são usadas: só existem as receitas. | M | código, sem decisão | README H4-6 |
| M-047 | H4-6 | A cinza não serve de adubo. | P | código, sem decisão | README H4-6 |
| M-048 | H4-6 | O dragão em voo não ataca caravanas. | M | código, sem decisão | README H4-6 |
| M-049 | H4-6 | O pote incendiário só queima: não fere. | P | código, sem decisão | README H4-6 |
| M-050 | H4-6, H4-5 | A coruja do Druida não está ligada à H4-6. | P | código, sem decisão | README H4-6: "a coruja do Druida (H4-5)" |
| M-051 | H4-6 | A carroça não queima como madeira: `Fire.Wooden` não a inclui. | P | código, sem decisão | README H4-6 |
| M-052 | EXTRA-1, H4-6 | O dragão não leva o boi (na emboscada da H2-3, já leva). | P | código, sem decisão | README EXTRA-1 |
| M-053 | EXTRA-1, H4-3 | A cabra de criação está declarada e desligada (`HerdRules.GoatEnabled = false`, conferido). | M | código, sem decisão | README EXTRA-1; `Herd.cs:56` |
| M-054 | EXTRA-1 | Não se compram animais do mascate. O primeiro casal vem do vizinho; gado, só com vila de pastores conhecida. | M | código, sem decisão | README EXTRA-1; MECANICAS, Criação |
| M-055 | EXTRA-1, BASE-2 | O lobo de guarda não acompanha o tratador em viagem. O campo `Follows` (`WildFauna.cs:76`) existe e ninguém o lê (conferido). | M | código, sem decisão | README EXTRA-1 |
| M-056 | EXTRA-1 | Os orcs não vão atrás do lobo de guarda: só batem nele quando estão colados (`Defense.cs` não foi mexido). | P | código, sem decisão | README EXTRA-1 |
| M-057 | EXTRA-1 | O filhote não fica 2 dias depois da morte da ursa. | P | código, sem decisão | README EXTRA-1 |
| M-058 | EXTRA-1 | Faltam os ganchos do rebanho com a caixa de gelo (H4-3), com o Druida (H4-5) e com a neve e a cinza sobre o pasto (H4-7). | M | código, sem decisão | README EXTRA-1 |
| M-059 | H4-7 | O acampamento do clã não tem estruturas, patrulhas, bando de estrada, batedor, depósito nem jaula: só números, guardas, totem e ataques. **(ramo ainda não integrado)** | G | código, sem decisão | ramo H4-7: README H4-7, "Faltam"; MECANICAS, "O que ainda supõe acampamento ou facção orc únicos"; coordenador |
| M-060 | H4-7 | O clã de passagem só ataca quem está de pé a até 40 do caminho. Falta o posto atacado de passagem. **(ramo ainda não integrado)** | M | código, sem decisão | ramo H4-7: README H4-7; coordenador |
| M-061 | H4-7 | Os sinais dos eventos (aves, rastros) só vão ao diário. **(ramo ainda não integrado)** | P | código, sem decisão | ramo H4-7: README H4-7; coordenador |
| M-062 | H4-7 | O bando do clã que foge some, em vez de voltar ao acampamento dele; e o cativo que ele levasse iria para a jaula do acampamento de H1-1. **(ramo ainda não integrado)** | M | código, sem decisão | ramo H4-7: MECANICAS, "O que ainda supõe…" |
| M-063 | Ofícios | A peça notável (autoria e qualidade) não acompanha a unidade em vários caminhos: venda na barraca a viajantes, saque de pilha pelos orcs na vila e no posto, estrago de comida, lava e fogo, a arma da milícia (onde o efeito não vale) e o farnel da viagem. Hoje a conferência do dia apaga a peça. **(ramo ainda não integrado)** | M | código, sem decisão | ramo ofícios: MECANICAS, "Ainda não ligados" |
| M-064 | Ofícios | O mestre que ensina o aprendiz enquanto trabalham juntos não tem regra nova. Ficaram as de antes: treino em dobro com alguém Experiente a 8 blocos e a marca Mestre. **(ramo ainda não integrado)** | M | decisão do Felipe | ramo ofícios: `specs/MECANICAS-APROVADAS-ASTRA.md` §1 ("Não foi definido multiplicador"); MECANICAS do ramo, Treino |
| M-065 | Ofícios | A qualidade das ferramentas muda só o preço, não o trabalho; e não vale na arma da milícia. **(ramo ainda não integrado)** | P | decisão do Felipe | ramo ofícios: MECANICAS, "Pendente para o Felipe" |

## 2. Divergências da spec e leituras assumidas

Aqui ficam só as leituras que mudam o jogo ou que o Felipe pode querer diferentes. A lista completa de cada spec está na coluna "Estado" do README.

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte |
|---|---|---|---|---|---|
| D-001 | H4-3 | Quem leva a oferenda ao troll não é atacado no caminho (`Massif.cs:402`, `TaskKind.Offering`, conferido). A spec só dá passagem por 5 dias depois de o troll comer a oferenda; a regra foi acrescentada (segundo o coordenador, para um teste passar). **Fechada em 22/12 (F-020): a regra saiu.** | P | decisão do Felipe | README H4-3, última leitura; spec H4-3, linha 139; coordenador |
| D-002 | H4-4 | A spec pede o veneno de lâmina como dano por 10 s depois do golpe e só nas criaturas do pântano. Hoje é +1 por segundo enquanto o alvo apanha, em qualquer alvo. | P | código, sem decisão | README H4-4; MECANICAS, Pântano, Poções; coordenador |
| D-003 | H4-4 | O junco colhido vale trigo, porque o sapê do jogo é feito de trigo. | P | decisão do Felipe | README H4-4; coordenador |
| D-004 | H4-4 | A turfa só vale carvão nas receitas próprias "(turfa)" da lanterna e do aço negro, 2 turfas por carvão, porque as fornalhas queimam tora. | P | decisão do Felipe | README H4-4; coordenador |
| D-005 | H4-4 | O "bioma" pântano é uma marca na coluna, não um `Biome` novo. | P | decisão do Felipe | README H4-4 |
| D-006 | H3-3 | A promessa "Roupa e ferramenta" conta o adulto sem casaco de pele que está no "bioma Frio **ou** acima da neve eterna". | P | decisão do Felipe | README H3-3; MECANICAS, República; coordenador |
| D-007 | H3-3 | O Racionamento faz a mesma comida render 1/0,75 na refeição; não há meia refeição. | P | decisão do Felipe | README H3-3 |
| D-008 | H3-3 | O tributo assume um acampamento só (`StanceActions.SendTribute` com `OrcCamps.Has`), e a carroça do tributo passa por qualquer grupo `TravelFaction.Orcs`. Com o segundo acampamento da H4-7, o tributo iria sempre ao de H1-1. | M | código, sem decisão | README H3-3, "Para a revisão dos clãs orcs"; MECANICAS, Postura |
| D-009 | H3-2 | O bando de guerra vizinho viaja como `TravelFaction.Orcs`: por isso é aliado de todo bando orc e inimigo de toda caravana vizinha. | M | decisão do Felipe | README H3-2; MECANICAS §5 |
| D-010 | H3-2 | Todos os vizinhos são uma facção só. `TravelFaction` tem só `Village`, `Orcs` e `Neighbour`, e `TravelRules.Enemies` só separa orc de não orc (conferido). Grupos de duas vilas em rixa, ou de uma vila em guerra com o jogador, não lutam na estrada entre si nem com a nossa gente. A inimizade por vila é só a marca `NeighbourSoldier.Town` num invasor. É a mesma suposição já registrada para os clãs orcs. | M | decisão do Felipe | `Travel.cs:20` e `:194`; README H3-2 ("a inimizade por vila não virou facção + identificador"); coordenador |
| D-011 | H3-2, H2-3 | O código supõe que todo vizinho tem a mesma aparência. Moradores à vista (`TownFolk`), enviado, mercador e guardas da caravana são aldeões comuns com rosto e cores sorteados, sem as cores nem o tema da vila. O soldado é um invasor do `RaidSystem`, desenhado como orc. Nenhum dado guarda o tema de cada vila. Ver A-038. | M | lote de arte, aguardando pacote | PENDENCIAS, Arte provisória (H2-3 caravana vizinha; H3-2 vizinhos e guerra); MECANICAS, Caravana vizinha ("cores sorteadas: provisório"); coordenador |
| D-012 | H3-2 | O ataque a vizinho sai do acampamento único (`TownRaids.Daily` e `Start` com `OrcCamps.Has`), e quem leva o estandarte tomado é o chefe único (`Banners.Taker` e `Chief`). | M | código, sem decisão | README H3-2; MECANICAS §5 |
| D-013 | H4-6 | O território do dragão só afasta a patrulha do acampamento único (`OrcPatrols.ChoosePoints`). | P | código, sem decisão | MECANICAS, Vulcão, "Para a revisão dos clãs orcs" |
| D-014 | H2-6 | O "mestre" Engenheiro foi lido como 1 200 de experiência, porque o jogo tinha três faixas. O ramo de ofícios troca isso pelos cinco níveis. | P | decisão do Felipe | README H2-6; ramo ofícios, MECANICAS, Engenheiro |
| D-015 | H2-6 | Leituras da H2-6: "minerador" virou Trabalhador; a lente monta em 10 s; os orcs passam a quebrar o suporte e as máquinas; a primeira rolagem de perigo da expedição é ao chegar. | P | decisão do Felipe | README H2-6 |
| D-016 | H2-1 | Leituras da H2-1: a pilha do posto tem até 20 de um item; o pensamento "Passei fome no posto" vale −10 (provisório). | P | decisão do Felipe | README H2-1, "Dúvidas no relato de 19/12"; MECANICAS, Posto, Fome |
| D-017 | H2-4 | Leituras da H2-4: sem ninguém defendendo, o bando fica até tomar o posto; "fora de casa" quer dizer sem teto em cima. Muralha e portão do posto usam o código da vila. | P | decisão do Felipe | README H2-4; MECANICAS, Posto atacado |
| D-018 | H1-4 | Leituras do estandarte: o chefe a mais de 2 e até 4 blocos, sozinho, segura o medidor; o prazo de 10 dias não reinicia; no chão a mais de 48 blocos ninguém vai buscar e ele volta sozinho em 1 dia. | P | decisão do Felipe | README H1-4 |
| D-019 | H1-2 | Leituras da patrulha: os dois orcs são escolhidos a cada saída; "bate" quer dizer bater até derrubar; o batedor que foge sem ter olhado não soma. | P | decisão do Felipe | README H1-2 |
| D-020 | H2-2 | A frente de obra sai sozinha, sem tela de escolha (a cada 30 s, quando há carroça, gente e material); a obra leva 4 s por bloco; o boi volta ao cercado entre as viagens. | P | decisão do Felipe | README H2-2; MECANICAS, Frente de obra |
| D-021 | H2-3 | Leituras da emboscada: o trecho fica conhecido na hora em que a patrulha vê a carroça; uma rota passa pelo trecho se chega a até 16 blocos dele; o bando de estrada não foge ferido; a caravana vizinha leva 4 pilhas; a ajuda espera um caído por no máximo 2 horas. | P | decisão do Felipe | README H2-3 |
| D-022 | H3-1 | Leituras da cidade: "Construtor" é o Trabalhador; os despachos são das 8 às 14 e das 14 às 20; o imigrante da cidade entra sem o jogador aceitar; a diretriz começa em Manter. | P | decisão do Felipe | README H3-1 |
| D-023 | H3-3 | Leituras do governo: o herdeiro é o filho adulto mais velho; "quem mora há mais tempo" é o número de morador mais baixo; a assembleia fecha com metade dos adultos ali por 30 s ou depois de 2 h; o Mutirão põe na obra também quem não tem a marca de construir; o dia já treinado não vai para o save. | P | decisão do Felipe | README H3-3; MECANICAS, Governo |
| D-024 | H4-1, H4-3 | O rastejante, o troll e os elementais andam em linha reta, sem busca de caminho. | M | decisão do Felipe | README H4-1 e H4-3 |
| D-025 | H4-2 | A bancada de alquimia é a peça do carpinteiro montada com o vaso; o óleo vale também contra lobo e urso. | P | decisão do Felipe | README H4-2 |
| D-026 | H4-5 | O Druida em forma de bicho luta só na luta da vila: não em encontro, nem na caverna, nem contra bicho. O arco longo vale só na luta da vila. O cervo só acelera a viagem quando o Druida viaja sozinho. | M | decisão do Felipe | README H4-5; MECANICAS, Druida |
| D-027 | H4-6 | A lança e o muro do Mago queimam só blocos, nenhuma peça; o muro só barra os orcs, não os bichos. | P | decisão do Felipe | README H4-6 |
| D-028 | H4-7 | Leituras do ramo: o primeiro intervalo conta do começo do jogo; a semente fica a 300 da borda do berço; o coração nascido da semente tem teto 60; a comida das carroças do clã é pão; "disperso" quer dizer metade morta. **(ramo ainda não integrado)** | P | decisão do Felipe | ramo H4-7: README H4-7 |
| D-029 | H4-7 | Os orcs do clã usam `TravelFaction.Orcs` (aliados de todo grupo orc); o ataque do clã a vizinho reusa `TownRaids`; o bando da cratera sai do acampamento de H1-1. **(ramo ainda não integrado)** | M | código, sem decisão | ramo H4-7: MECANICAS, "O que ainda supõe…" |
| D-030 | Ofícios | **Contradição sobre o save.** O arquivo de decisões do ramo pede "Preservar desbloqueios e progresso dos saves existentes"; o MECANICAS do mesmo ramo diz "Save feito antes deste lote de Ofícios não carrega (… sem migração, por decisão do Felipe em 22/12)"; e a memória do projeto fala em "5 níveis de ofício com migração de save". **(ramo ainda não integrado)** | P | decisão do Felipe | ramo ofícios: `specs/MECANICAS-APROVADAS-ASTRA.md` §1 × MECANICAS do ramo |
| D-031 | Ofícios | Os limiares de 200 e 600 mudaram de nome: o que pedia "experiente" pede Praticante, e o que pedia "especialista" pede Experiente. Especialista e Mestre não trazem nada novo para os militares nem para quem não fabrica. **(ramo ainda não integrado)** | P | decisão do Felipe | ramo ofícios: MECANICAS, Ofícios |
| D-032 | Ofícios | Leituras do ramo: assina só a peça Épica de um Mestre; quando parte de um estoque sai, as peças comuns saem primeiro e quem usa leva a melhor; o artesão vizinho que se muda chega com 0, 200, 600 ou 1 500 de experiência. **(ramo ainda não integrado)** | P | decisão do Felipe | ramo ofícios: MECANICAS, "Pendente para o Felipe" |
| D-033 | BASE-1 | **Contradição:** o README diz "posto ainda sem dono no jogo: só a API", e o MECANICAS diz que o posto (H2-1) já põe âncora de raio 3. O README está desatualizado. | P | código, sem decisão | README BASE-1 × MECANICAS, Carga de áreas e Posto |
| D-034 | H3-4 | **Contradição:** o README H3-4 e o MECANICAS (Vivência) dizem que Calejado de fome, Fundador e as viagens de emissário "só têm a função". O código já chama os três (`OutpostSystem.cs:455`, `Cities.cs:639`, `Envoys.cs:342`), e os postos já usam `Lives.MoveByOrder`. Conferido: os dois documentos estão desatualizados. | P | código, sem decisão | README H3-4; MECANICAS, Vivência; código |
| D-035 | H4-1 | **Contradição:** o PENDENCIAS diz que a lente "não se monta: falta a ordem de montar" e que o sino espera a milícia. O MECANICAS e o código já têm "Montar lente" (`GameUI.Gearbox.cs:115`) e o sino ligado à milícia (`VillagerMilitia.cs:60` e `:174`). Conferido: o PENDENCIAS está desatualizado. | P | código, sem decisão | PENDENCIAS, H4-1 lente e sino × MECANICAS |
| D-036 | Terreno | **Contradição:** o MECANICAS (Geração) e o código (`TerrainStyles.Name`: "Natural (teste)") ainda oferecem o relevo Patamares e chamam o Natural de "teste". A decisão de 13/12, guardada na memória do projeto, é só o relevo Natural. **Respondida em 22/12 (F-021): os Platôs amplos ficam e são o padrão; Natural continua, sem o "(teste)".** | P | decisão do Felipe | MECANICAS §1, Geração; `TerrainGenerator.cs:233`; memória "Terrain style decision" |
| D-037 | H4-5 | A porta e o portão ancestrais queimam na lava, mas o bloco de madeira ancestral e o tronco não. `Fire.Wooden` conta `Door` e `Gate` de qualquer estilo, e `Lava.Burns` não tem a madeira ancestral (conferido). A H4-5 diz que a madeira ancestral não queima. | P | código, sem decisão | coordenador; `LavaColony.cs:22`; `Lava.cs:247`; MECANICAS, Floresta, Itens |

## 3. Sem teste ou não verificado

Nas 27 specs desta ponta, os critérios de aceite foram lidos um a um contra os testes. Os critérios cobertos por inteiro não entram aqui. Cobertura por spec: H1-1 7/7, H1-2 7/7, H1-3 6/6, H1-4 7/7, H1-5 5/6, H2-1 10/10, H2-2 8/10, H2-3 8/9, H2-4 10/10, H2-5 11/11, H2-6 19/19, BASE-1 6/7, BASE-2 8/8, BASE-3 5/6, BASE-4 5/11, EXTRA-1 17/18, H3-1 11/11, H3-2 16/16, H3-3 11/11, H3-4 13/17, H3-5 1/13, H4-1 14/14, H4-2 9/13, H4-3 13/14, H4-4 12/13, H4-5 16/17, H4-6 19/21. Em BASE-1, BASE-3 e BASE-4, o critério que falta é "a bateria inteira continua passando", que não tem teste próprio.

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte |
|---|---|---|---|---|---|
| T-001 | H1, H2-6 | A defesa e o combate inteiros nunca foram vistos no jogo: "os números são ponto de partida". O `PROGRESSO.md` tem o roteiro de teste da defesa escrito, mas não o resultado. | G | código, sem decisão | MECANICAS §6: "Nada desta seção foi visto em jogo ainda"; `PROGRESSO.md`, "Defesa · 18/12" |
| T-002 | H3-3 | A reeleição da República e o herdeiro do Reinado não têm teste: os testes só gravam `NextElectionAt` e `RulerId` no save (conferido). | P | código, sem decisão | coordenador; `GovernmentTests.cs` |
| T-003 | H3-3 | A Festa do reino e os efeitos do Recrutamento e do Racionamento não têm teste. Só são testados o intervalo do decreto e o preço da festa no caminho Aconchego. | P | código, sem decisão | coordenador; `GovernmentTests.cs:440` e `:820` |
| T-004 | H3-3 | A revenda de um mascate a outro na feira (`StanceActions.Resell`) não tem teste. | P | código, sem decisão | coordenador; `GovernmentTests.cs:237` |
| T-005 | H3-3 | Bastião e Expansão só são testados pelos valores (`FivePaths_…`). Falta o efeito em situação real: aviso mais cedo, vigília, portão, 4 postos, carta em 10 dias e degrau em 13 s. | M | código, sem decisão | coordenador; `GovernmentTests.cs:354` |
| T-006 | H3-3 | A promessa de roupa só é testada com um adulto no frio sem casaco (`TheClothesPromise_…`). Ver D-006. | P | código, sem decisão | coordenador; `GovernmentTests.cs:924` |
| T-007 | H4-4 | Que o incenso desvia lobos (aceite 12) não tem teste: `RepellentIncense_KeepsSwampCreaturesTenBlocksAway_AndWolvesAvoidIt` só põe um lagarto. Não há lobo em nenhum lugar de `SwampTests` (conferido). | P | código, sem decisão | coordenador; `SwampTests.cs:571` |
| T-008 | H4-4 | Nada foi visto no jogo com o pântano longe da vila. | M | código, sem decisão | coordenador (não conferido) |
| T-009 | H2-4 | O portão arrombado no posto não tem teste próprio. | P | código, sem decisão | README H2-4 |
| T-010 | Arte lote A | A cor nova do bloco Farmland (topo 643822, lados 784E34) não foi vista em captura. | P | lote de arte A | coordenador (não conferido); ARTE-controle §5 |
| T-011 | BASE-4 | O vale que liga o pântano ao mar foi aprovado em 18/12 e ainda não foi visto. | P | decisão do Felipe | PENDENCIAS, Para olhar com calma |
| T-012 | BASE-1 | Nas 18 capturas da névoa aparecem: uma placa escura no canto inferior esquerdo com a câmera baixa; o olho dentro da névoa no zoom máximo; nuvens na altura da câmera. | M | código, sem decisão | PENDENCIAS, Para olhar com calma |
| T-013 | Interface | O último commit desta ponta fez o teste da ficha esperar o layout antes de escolher o bloco do arrasto. Conferir se outros testes de interface têm a mesma corrida. | P | código, sem decisão | `git log` b9635fe1 (não conferido) |
| T-014 | H1-5 | Aceite 3: o teste usa uma ovelha solta fora do cercado; não testa um cercado aberto (cerca incompleta ou portão aberto). | P | código, sem decisão | `VillagerTests.Predators_AHungryPack_TakesTheFlockOutsideAClosedPen_…` |
| T-015 | H2-2 | Aceite 6: o teste da frente de obra é a poucos blocos, não a 200, e não confere se a comida gasta bate com o tempo fora. | P | código, sem decisão | `CartTests.ACrewBuildsTheBridgeWithWhatItCarries_…` |
| T-016 | H2-2 | Aceite 9 ("nenhum guincho nem balsa"): só a rota do aceite 1 é conferida. | P | código, sem decisão | `CartTests.TheSameRouteOfTwoHundredBlocks_…` |
| T-017 | H2-3 | Aceite 4: o teste da escolta não tem arqueiro nem linha de visão. | P | código, sem decisão | `AmbushTests` (aceites 4 e 5) |
| T-018 | BASE-4 | Aceites 1 e 2: "todos os lugares em terra" e "caminho por terra até cada lugar" não têm asserção. Só a checagem interna do plano é conferida (`PlanFailures == 0`). | P | código, sem decisão | `WorldPlanTests.ThePlan_HoldsInThirtySeeds` |
| T-019 | BASE-4 | Aceite 4: falta conferir que nenhum rio corta o cone do vulcão. | P | código, sem decisão | `WorldPlanTests.TheTerrain_FollowsThePlan`; `VolcanoGenerationTests` |
| T-020 | BASE-4 | Aceite 8: o orçamento de carga de BASE-1 não é testado no mundo Grande: `StreamLoadTests` não usa `WorldSize.Large`. | M | código, sem decisão | `StreamLoadTests.cs` |
| T-021 | BASE-4 | Aceite 11: falta conferir que a expedição nunca recebe `Away` e que as regiões do caminho ficam conhecidas. | P | código, sem decisão | `MilitiaEngineerExpeditionTests.TheCartographerAlone_…` |
| T-022 | EXTRA-1 | Aceite 18: o save do boi atrelado à carroça em viagem não é testado. | P | código, sem decisão | `HerdTests.HerdAndFauna_RoundTrip` |
| T-023 | H3-4 | Aceites 2, 3 e 9c (Veterano, Cicatriz, amigo perto): só a Coragem é medida (`Lives.FightCourage`); o recuo numa luta de verdade não é simulado. | M | código, sem decisão | `LivesTests` |
| T-024 | H3-4 | Aceite 12: a árvore da família na tela (o avô morto com rosto e causa) não é testada; só os dados do livro. | P | lote de interface 2 | `LivesTests.TheBook_KeepsADeadGrandparent_…` |
| T-025 | H3-5 | Aceites 1, 2 e 6. No 1 ("Falta comida em [posto]" em até 1 h, e o clique abre o estoque), só a existência da linha é testada. Os 2 (5 pedidos parados viram 1 linha com contagem) e 6 ("Sem lugar" entra no painel depois de 6 h) não têm teste, embora `OrdersStopped` e `NoPlace` existam no código. | M | código, sem decisão | `SettlementTests.Bottlenecks_GoByPlace_…`; `Bottlenecks.cs` |
| T-026 | H3-5 | Aceites 4, 5 e 7 a 13 não têm teste nem código: `StockFlow` e "Acabando", a tela de transporte, o recálculo da hora abaixo de 2 ms com a capital e 3 cidades, e o save de tudo isso. O mapa (só o que foi visto, bando visto, área de interesse, clique leva a câmera, save) entrou com a EXTRA-4, com teste. Ver M-033 e I-023. | G | código, sem decisão | spec H3-5, Aceite; levantamento de cobertura |
| T-027 | H4-2 | Aceites 2, 5, 6 e 9, cobertos só em parte. Insumos e frasco: só a poção de cura é testada. Elixir de visão: o ataque do rastejante não é testado. Óleo: só o bônus, sem luta contra orc, rastejante ou sentinela. Adubo: a colheita seguinte, no tempo normal, não é medida. | M | código, sem decisão | `AlchemyTests` |
| T-028 | H4-3 | Aceite 5: a carroça parada pela nevasca no frio não tem teste. Ver M-041. | P | código, sem decisão | `FrostTests.InTheBlizzard_…` |
| T-029 | H4-5 | Aceite 14 ("curar a terra limpa a mancha num raio de 6 por 5 dias") não tem teste. O teste só confere a recusa num mundo sem pântano, mas o efeito existe em `Swamps.cs:311`. | P | código, sem decisão | `AncientForestTests.Grow_…HealLandWaitsForTheSwamp…` |
| T-030 | H4-6 | Aceite 3: o rio da cratera é testado numa vala de teste, sem cratera e sem a marca de cerca de 80 blocos. | P | código, sem decisão | `LavaTests.ThinStillLava_…` |
| T-031 | H4-6 | Aceite 10: a patrulha fora do território é conferida em 3 saídas, não em 20 dias de jogo. | P | código, sem decisão | `DragonTests.NoPatrolPointFallsInTheTerritory_…` |
| T-032 | Todas | Nenhum roteiro manual tem registro de ter sido feito, nem no `PROGRESSO.md` nem no `git log`. São os roteiros de H1-1 a H1-5, H2-1 a H2-5, BASE-4, EXTRA-1, H3-1, H3-2, H4-1 e H4-3 a H4-6 (de 20 a 30 min cada). As medições pedidas por BASE-1 e BASE-4 também não têm critério de aprovação. | G | código, sem decisão | seções "Roteiro manual" das specs; levantamento de cobertura |

## 4. Defeitos conhecidos

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte |
|---|---|---|---|---|---|
| X-005 | H4-5 | A porta e o portão ancestrais queimam na lava. Ver D-037. | P | código, sem decisão | coordenador |
| X-007 | H3-1 | A mesa do prefeito usa o modelo da mesa comum (2 × 2) numa peça 2 × 1 e passa um bloco da ocupação. | P | lote de arte C | PENDENCIAS, Arte provisória, H3-1 |
| X-008 | Interface | `ToggleSubmenu` (os botões antigos `AddSubButton` e `AddGroup`) é código morto e inalcançável. | P | lote de interface 1 | INTERFACE-controle, inventário |
| X-009 | H2-6 | A lança tem 4,1 blocos: na estocada, a ponta vai a 4 blocos do corpo. | P | decisão do Felipe | ARTE-controle §5, decisões abertas |
| X-010 | H4-6 | O Guarda com espada de ferro que pega a de aço negro devolve a de ferro ao estoque e volta a contar como tendo a de madeira. Ao deixar o ofício, devolve uma espada de madeira que já tinha devolvido: sobra uma. `VillagerJobs.TakeBlackSword` e `ReturnProfessionTool`. | P | lote de equipamentos (seis espaços) | relatório do lote Acesso, 26/12 |

O item do coordenador "soldados de vila vizinha desenhados como orcs" não está aqui. Pela fala do Felipe, não é defeito para corrigir com um visual genérico: virou A-038, com D-010 e D-011.

## 5. Telas

Tudo aqui é provisório e espera mockup ou o lote de interface do guia (`specs/GUIA-INTERFACE-ASTRA.md`). O inventário do lote 1 (`INTERFACE-controle.md`) tem 66 linhas: **portada 11**, **só tema 49** (herda tokens, bordas e cabeçalho, mas o conteúdo ainda é o antigo) e **pendente 6**. As linhas abaixo estão agrupadas por família do guia. O número do lote é uma sugestão de ordem, não um lote já planejado.

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte |
|---|---|---|---|---|---|
| I-001 | Base | Falta portar às pranchas o conteúdo dos 49 itens "só tema" e dos 6 "pendentes" (balões, marcas de tarefa, setas do projeto, etiquetas do mundo e o código morto). | G | lote de interface 2 | INTERFACE-controle, totais |
| I-002 | Base, Eventos | A pilha de alertas só recebe o cartão de perigo. Os avisos de `origin/feat/telas-defesa` (`GameUI.Avisos.cs`, "Avisos A") devem entrar por `Alertar` e `TirarAlerta`. | M | lote de interface 2 | INTERFACE-controle, Lacunas registradas |
| I-005 | Ficha | Tela de equipamentos: os espaços em volta do aldeão, a lista compatível e a comparação com autoria e qualidade. Ainda não existe. | G | lote de interface 3 | ramo ofícios, `MECANICAS-APROVADAS-ASTRA.md` §2 |
| I-006 | Moradores | Janela da quarta marca (escolher qual sai). O resto da linha foi feito no lote 4 da interface: filtros de doentes, sem cama, sem ofício, milícia e lugar, famílias, e o livro da vila no Diário. | M | lote de interface 2 | PENDENCIAS (H2-5, BASE-3, H3-4), "Escolhidas em 20/12" |
| I-007 | Ficha | Ficha do aldeão, o que ainda é faixa provisória: Calor e Miasma como barras (`Ficha-Calor-A` aprovado), a vela e o "No escuro", o efeito de poção e "Dar poção", e as ordens da floresta, da bruxa, do Mago, do altar, do tesouro e do troll (juntas na aba Ordens desde o lote 5 da interface). | G | lote de interface 2 | PENDENCIAS (H4-3, H4-1, H4-2, H2-6, H4-6, H4-5, H4-4) |
| I-009 | Defesa | Painel de milícia (marcados, armados, armas por suporte, convocar), ficha do suporte e o motivo de bloqueio no contorno da peça ("precisa de um Engenheiro"). A Milícia B foi escolhida. | M | lote de interface 2 | README H2-6; PENDENCIAS, H2-6 |
| I-010 | Defesa | Escolher quem vai: no ataque ao acampamento (Atacar A e Grupo fora A escolhidos), no reforço e na retomada do posto, e no "Mandar ajuda" da emboscada (Emboscada B). Hoje vão todos os lutadores em condição. | M | lote de interface 2 | README H1-3, H2-3 e H2-4; PENDENCIAS |
| I-011 | Defesa | Estandarte: a barra do medidor no alto (Tomado B), o contador de dias (Com os orcs A) e a tela de fim com carregar save (Derrota A). Hoje há uma linha na faixa de Defesa e o botão "Voltar ao menu". | M | lote de interface 2 | README H1-4; PENDENCIAS, H1-4 |
| I-012 | Defesa | Posto atacado: a janela B, a linha na pilha de avisos, e "Ir ao local" e "Mandar reforço" dentro do aviso. | P | lote de interface 2 | PENDENCIAS, H2-4 |
| I-013 | Eventos | Avisos que hoje são linhas do diário: os do dragão (primeira vista, irado, caiu, fugiu), da diplomacia (enviado, socorro, queixa, rixa, aliança rompida), do governo (assembleia, decreto, promessa) e da emboscada (carga levada). | M | lote de interface 2 | PENDENCIAS (H4-6, H3-2, H3-3, H2-3) |
| I-015 | Vizinhos | Camada de ameaças do mapa (`Mapa-Ameacas-A` aprovado, com outra pessoa): a mancha agora e em 10 dias, raízes, marcos, palafita, território, ninho e rota do dragão. No ramo H4-7 entram o caminho do clã e do dragão errante, o raio de cinza, as bocas e as quedas (`ClanRoute` e `WandererStop` já existem). | G | lote de interface 3 | PENDENCIAS (H4-4, H4-6); ramo H4-7 |
| I-016 | Mundo | Sobreposições de luz (escolhida), de frio e de calor: nenhuma existe. A regra da luz existe (`DeepLight.IsLit`). | M | lote de interface 3 | PENDENCIAS (H4-1, H4-3, H4-6) |
| I-017 | Base | Na previsão do tempo, marcar o dia em que a seca começa (hoje só na dica) e a nevasca com o dia. | P | lote de interface 2 | README H2-5; PENDENCIAS, H2-5 e H4-3 |
| I-018 | Cidade | Governo-A e Caminhos-A, ainda sem escolha: o painel do governo, os caminhos e a ação da postura. Desde o lote 3 da interface seguem os quadros e placas do guia, sem prancha própria. | M | decisão do Felipe | README H3-3; PENDENCIAS, H3-3 |
| I-019 | Cidade | Carta-A, Lote-A (planta fantasma em blocos) e Capital-A (título "Capital" no topo), ainda sem escolha. A cidade segue a prancha `prefeito` desde o lote 3 da interface. | M | decisão do Felipe | README H3-1; PENDENCIAS, H3-1 |
| I-020 | Comércio e logística | Ficha da carroça: condutor (e fixar um), carga, destino, rota por trechos, escolta e boi. A escolha entre Carroça A e B está em aberto. A API existe (`Cart.Driver`, `Cart.Why`). | M | decisão do Felipe | README H2-2; PENDENCIAS (H2-2, H2-3, EXTRA-1) |
| I-021 | Comércio e logística | Marcador de "falta rampa/ponte" que leva a câmera e painel da frente de obra (os dois escolhidos); prévia com custo da rampa, da ponte e do passadiço. | M | lote de interface 2 | PENDENCIAS, H2-2 e H4-4 |
| I-022 | Comércio e logística | Janela de expedição (A ou B, em aberto); janela do grupo em viagem (roupa, tenda, poções, aviso de rota fria). O botão de chamar de volta e a ficha do grupo entraram com a EXTRA-4. | M | decisão do Felipe | README H2-6, BASE-2, H4-2 e H4-3; PENDENCIAS |
| I-023 | Comércio e logística | Aba Transporte (sem mockup) da janela Cidade; o nome do lugar junto da barra de estoque. A aba Estoque foi feita no lote 3 da interface. | M | lote de interface 2 | README H3-5; PENDENCIAS, H3-5 e BASE-3 |
| I-024 | Vizinhos | Guerra-A, ainda sem escolha; o rosto do artesão na grade do comerciante; o retrato do chefe. A ficha da vila e a proposta seguem `vizinhos-lista` e `vizinhos-tratado` desde o lote 3 da interface. | M | decisão do Felipe | README H3-2; PENDENCIAS, H3-2 |
| I-025 | Mundo, animais | Fichas do boi e do lobo de guarda (a do lobo foi escolhida; a do cercado já está feita); "Poupar fêmeas" na ficha do caçador (escolhido); a linha "[Lobo] com fome"; priorizar o tratamento de um cercado; comprar animal escolhendo o sexo. | M | lote de interface 2 | README EXTRA-1; PENDENCIAS (EXTRA-1, H2-5) |
| I-026 | Mundo/oficinas | Painel de alquimia (Alquimia B escolhida, com os cartões por poção) e a marcação do canteiro para o adubo. O pedido da poção na janela da oficina já mostra efeito, uso e reserva. | M | lote de interface 2 | README H4-2; PENDENCIAS, H4-2 |
| I-027 | Mundo | Cavernas: janela do conhecimento das tábuas, confirmação ao marcar a porta da ruína (porta escolhida) e a relíquia como presente. | P | lote de interface 2 | README H4-1; PENDENCIAS, H4-1 |
| I-028 | Mundo | H4-3: cursor da ordem com "frio 2, sem roupa"; escolher ervas ou flor-da-neve no horto; ícone próprio do gargalo "gelando" (hoje o casaco). | P | lote de interface 2 | PENDENCIAS, H4-3 |
| I-029 | Mundo | H4-5: janela do espírito (`Espirito-A`) e ficha do Druida (`Druida-A`), sem escolha; confirmação do corte de árvore ancestral e da quebra do pacto; aviso de mudança de faixa; porta ancestral no seletor de porta (a regra existe, `PartStyles.Ancient`). | M | decisão do Felipe | README H4-5; PENDENCIAS, H4-5 |
| I-030 | Mundo | H4-4: janela da bruxa (`Bruxa-A`) e confirmação do corte da raiz (`Raiz-A`), aprovadas e com outra pessoa. Hoje é a faixa de `GameUI.Swamp.cs`. | M | lote de interface 2 | README H4-4; PENDENCIAS, H4-4 |
| I-031 | Eventos | H4-6: fichas do dragão (`Dragao-A`) e do Mago (`Mago-A`), sem escolha; ícone próprio de "Lava a N blocos"; cursor "vai queimar". | M | decisão do Felipe | README H4-6; PENDENCIAS, H4-6 |
| I-032 | Eventos | H4-7: aviso, linha e ficha do evento (`Evento-A`, com outra pessoa; os rótulos de fase e de colunas foram reprovados); previsão de 1 ou 3 dias; ícones dos gargalos de lava e de cinza. **(ramo ainda não integrado)** | M | lote de interface 2 | ramo H4-7: PENDENCIAS |
| I-033 | Início | Barra de progresso ao criar o mundo e a planta do mundo no painel de desenvolvedor. | P | lote de interface 2 | README BASE-4; PENDENCIAS, BASE-4 |
| I-035 | Pranchas | ~~"Caminho por pontos"~~ (feita em 22/12, EXTRA-2) e "Avisos" foram publicadas e esperam a reação do Felipe. | P | decisão do Felipe | PENDENCIAS, "Escolhidas em 20/12" |
| I-037 | H4-6 | O dragão tem um modelo só em terra: pousado, dormindo e caído usam a mesma pose. Faltam modelos próprios para dormir e para caído. | M | arte (Astra) | CENAS-relatorio, defeito 10 |
| I-038 | Ofícios | 62 itens ainda sem miniatura própria (`Resources/Sprites/itemicons`), com ícone emprestado: mesa do prefeito, pele grossa, casaco de pele, tenda, gelo, cristal glacial, flor-da-neve, pele de urso-gigante, caixa de gelo, câmara fria, elixir de calor, tapete de pele, obsidiana, enxofre, cinza, minério de ferro negro, barra de aço negro, cristal ígneo, núcleo ígneo, couro de salamandra, escama de dragão, traje de salamandra, armadura de escamas, flecha de obsidiana, pote incendiário, catalisador, poste de oferenda, altar ígneo, crânio do dragão, picareta de aço negro, machado de aço negro, espada de aço negro, tora ancestral, seiva, flor-da-lua, muda ancestral, galhada branca, cajado de druida, arco longo, chá da lua, bálsamo de seiva, pedra de pé, turfa, resina, flor-do-brejo, fungo tóxico, erva-de-bruxa, essência, couro escamado, seda, máscara de ervas, colete de escamas, marco de contenção, antídoto, incenso repelente, veneno de lâmina, tônico de sangue, minério de ferro-do-céu, barra de ferro-do-céu, estilhaço estelar, lâmina estelar, astrolábio. Em 26/12 entraram 55 miniaturas aprovadas (S1 a S28 e S50 a S76). | M | arte (Astra) | lote 2 da interface, `OficiosTelas.Telas` |

## 6. Arte e animações

Pacote aprovado (`ARTE-controle.md`): dos 188 VOX, **34 estão integrados** (lote A: lavoura, lança, suporte e poço), **121 estão a integrar** e **33 dependem de outra frente** (25 da fauna de criação e 8 das portas 2/3/4). Os 76 sprites dependem da interface. Dos 57 itens sem VOX isolado (E1 a E57), estão integrados E1, E2, E56 e E57.

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte |
|---|---|---|---|---|---|
| A-001 | H2-5 | O poço aprovado tem 2 × 2, e a peça ocupa 1 bloco: o modelo passa meio bloco para cada vizinho. **Fechada em 22/12 (F-003): o poço ocupa 2 × 2.** | P | decisão do Felipe | ARTE-controle §5; PENDENCIAS, lote A; coordenador |
| A-002 | H2-6 | O suporte tem 2,7 blocos de largura e 4,5 de altura com as lanças, numa peça de 1 × 1 × 2. **Fechada em 22/12 (F-003): o suporte ocupa 3 × 1 × 2 e pede 5 blocos livres acima do chão.** | P | decisão do Felipe | ARTE-controle §5; coordenador |
| A-003 | H2-6 | As fundas guardadas não aparecem no suporte: o estudo aprovado só mostra lanças. | P | decisão do Felipe | ARTE-controle §5; PENDENCIAS, H2-6; coordenador |
| A-004 | Arte | Lote B, vegetação: árvores nos portes, mudas, plantas menores e trilha pisada A/B (E32, E33, E4). | G | lote de arte B | ARTE-controle §4 |
| A-005 | Arte | Lote C, móveis da casa (22 VOX): camas, cadeiras, mesas, baú, caixote, cofre, lampião, tapetes que se juntam e vasos; tampas móveis. | G | lote de arte C | ARTE-controle §4 |
| A-006 | Arte | Lote D, oficinas: 10 em repouso e em uso, a mó lateral e o tecido do tear pela produção (E34 a E36). Conferir a ocupação da fundição e do tear. | G | lote de arte D | ARTE-controle §4 |
| A-007 | Arte | Lote E, construção (72 VOX): folhas de porta, batentes, janelas, portão e cerca. | G | lote de arte E | ARTE-controle §4 |
| A-008 | Arte | Lote F, praça e vila: estátuas, barracas, vasos pintados, postes, estandartes, colmeia, troféu, fogueira A e chafarizes. | G | lote de arte F | ARTE-controle §4 |
| A-009 | Arte | Lote F: tirar o santuário do jogo (E44). Antes, conferir as dependências de progressão: Vila e Cidade exigem santuário, e a promessa Obra de orgulho conta santuários. | M | lote de arte F | ARTE-controle E44; MECANICAS, Rank; `MECANICAS-APROVADAS-ASTRA.md` §3 (ramo ofícios) |
| A-010 | Arte | Lote G, fauna selvagem: cervos, coelhos, lobos, ursos, ártico, peixes, filhotes, lobo de guarda com coleira e os portes do lote 14. Substitui os provisórios de H4-3 e de EXTRA-1: lebre, cabra, lobo-das-neves e urso-gigante sem recolorir; filhote do tamanho do adulto; macho igual à fêmea. | G | lote de arte G | ARTE-controle §4; PENDENCIAS, EXTRA-1 e H4-3 |
| A-011 | Arte | Lote H, orcs e defesa: orc com o cesto do saque (hoje a carga vai sobre a cabeça), batedor, rastros, poste de caveira do posto tomado, orcs por função, resgate (aldeão carregando outro), estandarte carregado, caído, fincado e mastro vazio, avisos da carroça, carroças inclinadas e mochila. | G | lote de arte H | ARTE-controle §4 (E7 a E10, E27 a E29, E47); PENDENCIAS (H1-2, H1-4, H2-2, H2-4) |
| A-012 | Arte | Lote I, cavernas e alquimia: rastejante, sentinela, morcego, cristal, cogumelo, ninho, tijolo antigo, porta e arca por tema, lampião de cristal, relíquias, bancada, frascos, pedestal, sino, lente, vela na mão, almofariz e os movimentos do lote 14. | G | lote de arte I | ARTE-controle §4 (E14 a E22, E24, E48); PENDENCIAS, H4-1 e H4-2 |
| A-013 | EXTRA-1 | Fauna de criação (25 VOX: vaca, boi e bezerro em três pelagens; galinha, galo, pinto, ovelha, carneiro e cordeiro em A/B/C), as poses do gado, o arado, a canga e o pasto rapado. A mecânica de pelagem e herança existe desde o lote 8 da interface (`Animal.Coat`: 0 malhada, 1 castanha, 2 serra): falta desenhar. | G | lote de arte X (depende da mecânica de animais) | ARTE-controle 4 a 28, E3, E25 e E26; PENDENCIAS, EXTRA-1 |
| A-014 | Construção | Portas de 2 × 4, 3 × 4 e 4 × 4 (8 VOX): pedem escolher o tamanho no menu e tirar a união automática das portas. | M | lote de arte E (com a frente de construção) | ARTE-controle 179 a 186 |
| A-015 | Arte | Ainda em aberto no pacote: trilha por construção (E5), ponte (E6), tecidos personalizados (E37: falta a regra), fonte de parede (E42), porta-escudos e relíquias equipadas (E54). | M | decisão do Felipe | ARTE-controle §2 |
| A-016 | Arte | O chafariz de 5 × 5 (E40) pede uma ocupação nova. | P | decisão do Felipe | ARTE-controle E40 |
| A-017 | Orcs | Clãs, patentes e classes dos orcs (E30, E53) esperam a direção dos clãs. | G | lote de arte X (depende da frente dos clãs) | ARTE-controle E30 e E53 |
| A-018 | H2-5 | Ícone e pensamento de febre: hoje o balão do resfriado serve para os dois. | P | lote de interface 2 | PENDENCIAS, Arte provisória |
| A-019 | H1-3 | Ruínas do acampamento: depósito em chamas e queimado, totem caído, tendas, jaula e fogueira (E11, lote H). | M | lote de arte H | PENDENCIAS, H1-3; ARTE-controle E11 |
| A-020 | H2-2 | A carroça como peça colocada (2 × 1); o tabuleiro e a estaca de ponte e a trilha pisada, hoje blocos lisos provisórios; os ícones da carroça e do arreio; a canga do boi. | M | lote de arte H | PENDENCIAS, H2-2 e "Arte aprovada pelo Felipe em 20/12" |
| A-021 | H3-1 | Mesa do prefeito, estandarte de cidade, cofre de imposto na carroça e a pose de despacho, sentado. | M | lote de arte X (sem prévia ainda) | PENDENCIAS, H3-1 |
| A-022 | H3-2 | Enviado com roupa própria, retrato do chefe e a ruína da vila arrasada (hoje as casas ficam de pé). | M | lote de arte, aguardando pacote | PENDENCIAS, H3-2 |
| A-023 | H3-3 | Poses de proclamação, de assembleia e de treino junto ao suporte. A spec não lista arte. | P | lote de arte X (sem prévia ainda) | PENDENCIAS, H3-3 |
| A-024 | H4-3 | Gelo translúcido, cristal glacial, neve funda (não existe) e flor-da-neve; tenda armada e enrolada, caixa de gelo, câmara fria, tapete de pele e mesa do troll; casaco no aldeão (hoje o torso do colete); troll e elemental de gelo em blocos; itens recoloridos. | G | lote de arte X (sem prévia ainda) | PENDENCIAS, H4-3 |
| A-025 | H4-3 | A nevasca não cai do céu, porque `DayNight.cs` é da frente do céu. A linha pronta é `snowing = kind == WeatherKind.Snow \|\| kind == WeatherKind.Blizzard`. A vista não diminui, e a respiração visível é um cubinho. | P | código, sem decisão | README H4-3; PENDENCIAS, H4-3 efeitos |
| A-026 | H4-4 | Blocos do pântano (lama, lama corrompida, relva morta, turfa, teia); plantas (salgueiro, junco, flor-do-brejo, fungo, erva); estruturas (coração, raiz, palafita, marco, passadiço); criaturas em cubos, sem a língua do sapo nem a teia sendo tecida; bruxa sem retrato; máscara e colete no aldeão; Miasma e esporos. | G | lote de arte X (sem prévia ainda) | PENDENCIAS, H4-4 |
| A-027 | H4-4 | Faltam a água parada do pântano, a água contaminada com cor própria e a neblina baixa: são da frente da água e do céu. No ramo H4-7, `Surge.DarkFog` está pronto para essa frente. | M | código, sem decisão | README H4-4; PENDENCIAS, H4-4 água; ramo H4-7 |
| A-028 | H4-5 | Blocos ancestrais lisos; árvore ancestral em blocos, sem modelo; flor-da-lua igual de dia e de noite; muda em blocos; pedra de pé no pedestal; guardião, espírito, fadas e coruja em cubos; cervo-branco e javali com os modelos de hoje; Druida só com a cor da roupa e sem a passagem de forma. | G | lote de arte X (sem prévia ainda) | PENDENCIAS, H4-5 |
| A-029 | H4-6 | Blocos do vulcão lisos; lava sem malha própria; chama em blocos; fumarola; vapor (não existe); poste de oferenda, altar e crânio em peças emprestadas; traje e armadura que não mudam o aldeão; abutre, escaravelho, salamandra, elemental e dragão em cubos; Mago sem roupa própria, e lança e muro sem efeito visível. | G | lote de arte X (sem prévia ainda) | PENDENCIAS, H4-6 |
| A-030 | H4-7 | Erupção (coluna de fumaça, cinza sobre chão e telhados, céu escuro, tremor); surto (pulso, neblina); dragão errante (não é desenhado); carroças e coluna do clã; risco e clarão dos meteoros; ferro-do-céu com pontos claros; astrolábio; lâmina estelar. **(ramo ainda não integrado)** | G | lote de arte X (sem prévia ainda) | ramo H4-7: PENDENCIAS; coordenador |
| A-031 | Ofícios | Marca visível da assinatura do mestre na peça (hoje só o campo `Piece.Signed`). **(ramo ainda não integrado)** | P | lote de arte X (sem prévia ainda) | ramo ofícios: PENDENCIAS |
| A-032 | H2-6 | Ícone da lança de milícia (hoje as espadas recoloridas). A trouxa de viagem nas costas também falta, mas a spec aceita sem ela. | P | lote de interface 2 | PENDENCIAS, H2-6 |
| A-033 | H2-1 | Ícones de "Não trazer" e da carroça na tela (hoje o cadeado e a bolsa). | P | lote de interface 2 | PENDENCIAS, H2-1 |
| A-034 | BASE-2 | Ícone de "em viagem": hoje é o de mapa, e o sprite S30 já existe no pacote. | P | lote de interface 2 | PENDENCIAS, BASE-2; ARTE-controle S30 |
| A-035 | H4-2 | Pose de trabalho na bancada de alquimia e gesto de beber (hoje a pose de oficina e o gesto de comer); marca de quem está sob efeito (E23). | P | lote de arte I | PENDENCIAS, H4-2; ARTE-controle E23 |
| A-036 | H1-5 | A mancha de terra ou pedra no chão das tocas continua debaixo do modelo. | P | lote de arte G | PENDENCIAS, "Arte aprovada pelo Felipe em 19/12" |
| A-037 | Animações | Cada modelo e animação nova precisa passar por `AnimationClipTests` (ClipProbe), pela regra "sem voxel dentro de voxel". Até agora só o miliciano em estocada foi acrescentado. | M | lote de arte A | ARTE-controle §5; memória "No clipping in animations" |
| A-038 | H3-2, H2-3 | Aparência dos vizinhos: aplicar as 7 temáticas dos reinos (guarda, soldado, mercador, enviado e moradores de cada vila), que o Felipe definiu com o Astra "na mesma ideia dos orcs". O pacote do Astra ainda não foi entregue. Hoje o soldado é desenhado como orc e os outros são aldeões comuns (D-010, D-011). **Contradição a conferir:** o ARTE-controle já lista "E12 · Guardas e mercadores das vilas vizinhas · 10 A a G, um par por vila (`vilas-sete.png`) · a integrar", no lote H. Ver se é o mesmo pacote. | G | lote de arte, aguardando pacote | coordenador (fala do Felipe); PENDENCIAS, H3-2 guerra e H2-3 caravana; ARTE-controle E12 |

## 7. Som

Não há som livre no pacote, e nenhum som foi feito.

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte |
|---|---|---|---|---|---|
| S-001 | H1-2 | Os tambores do acampamento quando o bando se reúne (hoje fica só o aviso). | P | som | README H1-2; MECANICAS §6, Sinais |
| S-002 | H1-5 | O uivo da matilha à noite (hoje só uma linha no diário). | P | som | README H1-5; PENDENCIAS, Arte provisória |
| S-003 | Geral | O único som do jogo é o trovão sintetizado. Antes do lote de som, levantar nas specs tudo que pede som: só a H1-2 e a H1-5 aparecem nos documentos de estado. | P | som | MECANICAS, Clima ("raios com trovão sintetizado") |

## 8. Decisões abertas do Felipe

O Felipe respondeu todas em 22/12 (coluna "Resposta"). As marcadas **Fechada** foram implementadas nesse dia, no ramo das decisões; as outras ficam para os lotes de cada uma.

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte | Resposta (22/12) |
|---|---|---|---|---|---|---|
| F-001 | H1-1 | Os orcs continuam escalando paredão de qualquer altura (hoje provisório: `CampRules.ClimbWalkPerBlock`, cada bloco subido custa 3 blocos de caminhada), ou ficam com o alcance a pé de 2 blocos? | M | decisão do Felipe | README H1-1; MECANICAS, Viagem, Grupos orcs | Só 2 blocos, como os aldeões. **Fechada**: sem escalada (sai `CampRules.ClimbWalkPerBlock`); diante de uma barreira sem abertura o bando vai até onde chega a pé, a qualquer distância, e abre caminho (arromba, derruba, põe escada, faz passagem). Princípio do Felipe: nenhuma construção do jogador deixa a vila fora de alcance. Os acampamentos só nascem de onde um bando chega a pé. |
| F-002 | H3-3 | Os Caminhos continuam escolha exclusiva (os dois que ficam de fora ficam para sempre, como hoje)? | P | decisão do Felipe | coordenador; MECANICAS, Rank | Os Caminhos ficam escolha exclusiva: três de cinco, os de fora para sempre. |
| F-003 | H2-5, H2-6 | O poço passa a ocupar 2 × 2, ou o modelo encolhe para 1 bloco? E o suporte (peça de 1 × 1 × 2, modelo de 2,7 de largura)? Ver A-001 e A-002. | P | decisão do Felipe | ARTE-controle §5; coordenador | Poço 2 × 2 e suporte 3 × 1 × 2. **Fechada**: as duas ocupações no jogo; o suporte pede 5 blocos livres acima do chão (as lanças chegam a 4,5). |
| F-004 | H2-6 | Onde e como pendurar as fundas no suporte? | P | decisão do Felipe | ARTE-controle §5 | Fundas penduradas, até 4. **Fechada**: penduradas na travessa, no lugar de arma como as lanças (até 4 no total); desenho provisório a rever (PENDENCIAS). |
| F-005 | H2-5 | A faixa de aviso da seca no alto da tela (da prancha Tempo C) entra? | P | decisão do Felipe | PENDENCIAS, "Telas já escolhidas" | Decidida pelo guia de interface (`specs/GUIA-INTERFACE-ASTRA.md`), sem nova votação. |
| F-006 | BASE-1 | O zoom máximo fica limitado ao raio da área desenhada, para o olho não ficar dentro da névoa? | P | decisão do Felipe | PENDENCIAS, Para olhar com calma; coordenador | Sem resposta. |
| F-007 | Pranchas | ~~A rota por pontos ("Caminho por pontos", mecânica nova pedida pelo Felipe) entra? Antes, ela precisa de spec.~~ | M | decisão do Felipe | PENDENCIAS, "Escolhidas em 20/12"; coordenador; EXTRA-2 | Rota por pontos: escrever a spec e mostrar antes de implementar. **Fechada**: spec EXTRA-2 aprovada e feita (tela `Caminho-B` na ficha do caminho). |
| F-008 | Pets | ~~A mecânica do animal de estimação vai ser revista, como ele pediu? Também precisa de spec.~~ | M | fechada | `specs/EXTRA-3-animal-de-estimacao.md` | Pet: escrever proposta de revisão e mostrar. **Fechada**: EXTRA-3 aprovada (direção a, com tabela de espécies e o lobo do Caçador na caça) e implementada. |
| F-009 | Ofícios | Que benefício próprio Especialista e Mestre têm fora da fabricação (militares e ofícios que não fabricam)? **(ramo ainda não integrado)** | M | decisão do Felipe | ramo ofícios: MECANICAS, "Pendente para o Felipe"; coordenador | Especialista +1 degrau e Mestre +2 do bônus que o ofício já dá. |
| F-010 | Ofícios | O pedido reservado a um artesão que ficou indisponível de vez (morreu, trocou de ofício, foi embora) fica parado até a troca à mão, como hoje, ou volta a Automático? **(ramo ainda não integrado)** | P | decisão do Felipe | ramo ofícios: MECANICAS, Pedido; coordenador | O pedido para e a troca é à mão (como está). |
| F-011 | Ofícios | Quem assina a peça: só a Épica feita por um Mestre, como hoje, ou outra regra? **(ramo ainda não integrado)** | P | decisão do Felipe | ramo ofícios; coordenador | Toda Épica é assinada. |
| F-012 | Ofícios | Como conciliar a obra-prima dos móveis com a qualidade nova? E o título Artesão dedicado e o caminho Ofício também passam a valer para a qualidade nova? **(ramo ainda não integrado)** | M | decisão do Felipe | ramo ofícios; coordenador | Móveis com as duas regras separadas. |
| F-013 | Ofícios | Os números de efeito e de preço por qualidade (×1,1 a ×1,5 e ×1,5 a ×5) e as chances por nível são de teste: quais ficam? **(ramo ainda não integrado)** | P | decisão do Felipe | ramo ofícios: `MECANICAS-APROVADAS-ASTRA.md` §1 | Ficam os números de teste. |
| F-014 | Ofícios | O save de antes do lote de Ofícios é migrado ou descartado? Ver D-030. **(ramo ainda não integrado)** | P | decisão do Felipe | ramo ofícios | Saves descartados, sem migração. |
| F-015 | H4-5 | Convocar o grande guardião: qual o custo, quanto Favor, quanto dura e qual a recarga? | M | decisão do Felipe | coordenador (sem outra fonte nesta ponta) | Valores de teste: exige Favor 80, gasta 40, dura 1 dia, recarga 15 dias. |
| F-016 | H2-1 | A carroça volta à ruína para buscar o que sobrou? E quem a carrega lá? Ver M-014. | P | decisão do Felipe | README H2-1 | Opção de mandar buscar ou ignorar. **Fechada**: Buscar / Ignorar na pilha de alertas e na ficha da ruína; buscar manda um morador da vila com uma carroça livre, que carrega lá e traz de volta. |
| F-017 | H2-1 | O que o vigia do posto adianta quando a vila já tem o aviso? O pensamento "Passei fome no posto" fica em −10? | P | decisão do Felipe | README H2-1 | O vigia não adianta nada a mais; "Passei fome no posto" fica em −10. |
| F-018 | H2-6, H2-2 | Expedição A ou B? Carroça A ou B? | P | decisão do Felipe | PENDENCIAS, "Em aberto" | Decidida pelo guia de interface (`specs/GUIA-INTERFACE-ASTRA.md`), sem nova votação. |
| F-019 | H3, H4 | Qual versão fica, entre os mockups publicados e ainda sem escolha: Carta-A, Cidade-A/B, Lote-A, Capital-A, Vizinho-A/B, Proposta-A, Guerra-A, Governo-A, Caminhos-A, Espirito-A, Druida-A, Dragao-A e Mago-A? | M | decisão do Felipe | PENDENCIAS, "Mockups do que ainda vai entrar" | Decidida pelo guia de interface (`specs/GUIA-INTERFACE-ASTRA.md`), sem nova votação. |
| F-020 | H4-3 | Fica a regra acrescentada de que o troll não ataca quem leva a oferenda? Ver D-001. Recomendação, com base na spec: tirar, porque a spec só dá passagem depois de o troll comer a oferenda. | P | decisão do Felipe | spec H4-3, linha 139 | Tirar a regra do troll. **Fechada**: quem leva a oferenda é atacado como qualquer um; a passagem só depois de o troll comer. |
| F-021 | Terreno | Os Patamares continuam no jogo, ou fica só o relevo Natural, sem o "(teste)" no nome? Ver D-036. | P | decisão do Felipe | memória "Terrain style decision"; MECANICAS | O relevo em patamares ("Platôs amplos") fica e é o padrão; Natural continua como opção, sem o "(teste)" no nome. **Fechada a troca de nome** (`TerrainStyles.Name`). |
| F-022 | H3-2 | A inimizade por vila vira facção mais identificador na viagem (grupos de vilas inimigas lutando na estrada), como já foi apontado para os clãs orcs? Ver D-010. | M | decisão do Felipe | README H3-2, "Para a revisão dos clãs orcs" | Cada vila vira um lado próprio e vilas inimigas lutam na estrada (lote próprio, ainda não feito). |
| F-023 | H3-3 | No Reinado o governante pode abdicar (deixar o cargo em vida)? Se pode, quem assume: o herdeiro na hora, ou o jogador nomeia com "Tempos incertos"? A spec só trata a morte. Hoje (X-002, 22/12) a ficha não deixa: o botão fica apagado com o motivo. | P | decisão do Felipe | spec H3-3, linha 70; X-002 | Sem resposta. |

## 9. Desempenho

O plano está em `specs/OTIMIZACAO-pesquisa.md`, que **não está nesta ponta**: fica no ramo `worktree-agent-ac4b71716247cccf3` (commit 7e5d804f, 585 linhas). A meta é 100 aldeões a 100 FPS, com piso de 40 aldeões a 60 FPS. Pela regra do Felipe, a otimização só começa depois das implementações.

| # | Spec | Lacuna | Tamanho | Quem resolve | Fonte |
|---|---|---|---|---|---|
| P-001 | Geral | O teste `TwelveVillagers_StayWithinTheFrameBudget` passa do limite de quadros lentos. Ele aceita até 3 quadros acima de 16 ms em 1 800 e dá de 4 a 19, conforme a carga da máquina. O próprio teste diz que só vale com a máquina quieta. | M | otimização | coordenador; `GameScenarioTests.cs:568-623` |
| P-002 | BASE-1 | Ao voar com a câmera, os pedaços demoram a aparecer. O Felipe disse "agora não": fica para a fase de otimização. | M | otimização | coordenador; OTIMIZACAO-pesquisa (ramo), item 7 |
| P-003 | Geral | A simulação roda com passo variável, uma vez por quadro desenhado (`ColonyClock.DeltaTime`, `FixedDeltaTime = 0`), e os testes medem a 30 Hz, um regime que o jogo não usa. | M | otimização | OTIMIZACAO-pesquisa (ramo), §1 e item 2 |
| P-004 | Geral | Há alocação gerenciada a cada quadro no desenho e nos sistemas (`VillagerModel.Draw`, `ObjectArtRenderSystem`, `FloraRenderSystem`, `GameUI.UpdateNameTags`…). | M | otimização | OTIMIZACAO-pesquisa (ramo), item 3 |
| P-005 | Geral | O desenho refaz tudo a cada quadro, sem culling próprio, e o terreno é uma chamada de desenho por subchunk em cada passe. | G | otimização | OTIMIZACAO-pesquisa (ramo), itens 4 e 6 |
| P-006 | Geral | Picos do trabalho periódico que cai no mesmo quadro: a virada do dia (oito sistemas juntos), a virada da hora, os contadores `% 30/60/90`, a janela da interface refeita a cada 1,2 s e o autosave síncrono. | M | otimização | OTIMIZACAO-pesquisa (ramo), item 5 |
| P-007 | Geral | A decisão do aldeão faz varreduras (`TryHaul`, `FreeObject`, luzes), e a busca de caminho roda na thread principal (`NavCore.Search` e os planejadores de viagem síncronos). | G | otimização | OTIMIZACAO-pesquisa (ramo), itens 8 e 9 |
| P-008 | H4-4 | Gerar de novo o pedaço da terra que sara custa cerca de 18 ms (um por quadro). Está medido no grupo desempenho (`SwampPerformanceTests`). | P | otimização | MECANICAS, Pântano |
| P-009 | H4-7 | O campo de basalto da erupção vai ao chão a 4 pontos por segundo, e a 1 por quadro quando há fila (mediana de 1,3 ms). **(ramo ainda não integrado)** | P | otimização | ramo H4-7: log de commits |
| P-010 | H2-2 | A rota de uma carroça para muito longe leva uns 15 s para ser planejada (em segundo plano, sem travar o jogo). | M | fase de otimização | CENAS-relatorio, defeito 2 |

---

## Ordem sugerida de ataque

Só entra o que é "código, sem decisão", em lotes pequenos e independentes, do que pesa no começo do jogo para o fim (o Felipe testa o começo e o meio primeiro). Cada lote fecha com teste de regra e de save, como manda o README.

1. **Textos e botões que enganam** (começo e meio): X-001, X-002, X-003, X-004, X-006. **Fechado em 22/12** (ver "Fechadas").
2. **Tudo físico: alguém anda até a pilha**: M-003, M-004, M-005, M-012, M-028. **Fechado em 22/12** (ver "Fechadas").
3. **Defesa vista no jogo**: o roteiro da defesa com captura (T-001), o portão arrombado no posto (T-009), o Veterano do miliciano (M-032), o recuo numa luta real (T-023) e o arqueiro sem linha de visão na escolta (T-017).
4. **Rebanho e fauna** (começo): M-053, M-054, M-055, M-056, M-057, M-021, T-014, T-022.
5. **Carroça e estrada** (meio): M-010, M-011, M-013, M-018, M-019, M-020, M-023, T-015, T-016.
6. **Assentamentos e postos** (meio): M-002, M-007, M-008, M-009, M-015, M-016, M-017, T-021.
7. **Aba Travando completa**: M-033, M-034, T-025, mais a parte de regra de T-026 (`StockFlow`, "Acabando", save).
8. **Governo testado** (meio): T-002, T-003, T-004, T-005, T-006.
9. **Cidade e vizinhos** (meio e fim): M-024, M-025, M-026, M-027, M-029, M-030, D-012 e D-008 (o tributo com dois acampamentos, quando a H4-7 entrar).
10. **Documentos em dia** (rápido, sem código de jogo): D-033, D-034, D-035, e a linha da H2-4 no README sobre a H2-3 (parte de M-015).
11. **Geração conferida**: T-018, T-019, T-020, T-012.
12. **H4, o que só tem receita ou está pela metade** (fim): M-045, M-046, M-047, M-049, M-051, D-037 e X-005, M-043, M-044, D-002, M-042, M-041 e T-028, M-040, M-048, M-052, A-025.
13. **H4, testes que faltam**: T-007, T-027, T-029, T-030, T-031; e T-008 por captura.
14. **Depois de integrar a H4-7 e os ofícios** (fim): M-059, M-060, M-061, M-062, D-029, M-063.

Ficam fora desta ordem tudo que é decisão do Felipe (seção 8), os lotes de interface e de arte, o som e o desempenho (P-001 e P-002 entram na fase de otimização).

---

## Fechadas

Linhas tiradas das seções acima quando fechadas, com o commit e o que passou a acontecer no jogo. A coluna Lacuna é a do levantamento.

| # | Spec | Lacuna | Fechado em | O que mudou |
|---|---|---|---|---|
| X-001 | H3-3 | No Reinado, "Nomear prefeito(a)" e "Trocar o prefeito(a)" na ficha não fazem nada enquanto o governante vive, e não dizem por quê. `Mayors.Appoint` volta em silêncio e o botão fica aceso. Falta apagar o botão e mostrar o motivo. Conferido. | `7c8776c4` | No Reinado, com o governante vivo, "Nomear prefeito(a)"/"Trocar o prefeito(a)" na ficha de outro fica apagado com o motivo no tooltip ("No Reinado o cargo é vitalício: passa ao herdeiro quando o governante morre"; `Mayors.AppointProblem`). Testes: `GovernmentTests.AKingdom_TheSheetCannotAppointAnotherNorResign_WhileTheRulerLives_AlsoAfterASave` e `GameDemoCapture.Lacunas_ReinadoNaFicha_EFpsForaDoHud`. |
| X-002 | H3-3 | No Reinado, "Deixar o cargo" na ficha do rei chama `Mayors.Appoint(em, 0)`, que a trava do Reinado deixa passar. Com o cargo vazio, `LifeRuler` deixa de valer e qualquer um pode ser nomeado: o rei abdica e fura a regra do herdeiro. Achado neste levantamento e conferido no código. | `7c8776c4` | "Deixar o cargo" na ficha do rei fica apagado com o mesmo motivo; o clique também confere a regra. A spec não trata abdicação: virou F-023. Mesmos testes de X-001. |
| X-003 | EXTRA-1, H3-5 | A aba Travando mostra "Pasto acaba em 0,0 dia". A linha entra com `pasture >= 0`, e `Bottlenecks.Days` escreve "0,0 dia" quando a grama já acabou (conferido). | `1f111ee9` | A linha diz "Pasto acabou" quando não há grama; abaixo de 0,1 dia, "menos de 0,1 dia"; a falta de comida com estoque vazio diz "sem estoque" (`Bottlenecks.PastureTitle`, `Bottlenecks.Days`). Teste: `HerdTests.ThePastureLine_SaysItIsGone_NotZeroDays`. |
| X-004 | Interface | O texto de depuração do F3 (FPS, colunas e âncoras) fica por cima do resumo da vila no HUD novo. O rótulo fica no alto, ao centro, e cresce em várias linhas (`GameUI.cs:1413-1451`). A sobreposição não foi vista em captura. | `87767cac` | O texto do F3 foi para o canto de baixo à esquerda, com 200 px de largura (quebra em linhas) e abaixo da ficha do selecionado: não cobre o resumo, o relógio, os alertas nem a barra. Teste: `GameDemoCapture.Lacunas_ReinadoNaFicha_EFpsForaDoHud` (1600 × 900 e 1280 × 720). |
| X-006 | H1-5 | Os bichos da toca podem nascer dentro do modelo dela, porque nascem perto do ponto da toca. | `4a5b77e8` | Os bichos nascem diante da boca da toca (o lado da vila, a 3 células), nunca dentro do modelo (`Lairs.InsideModel`); sem lugar fora, esperam o próximo passo. Teste: `VillagerTests.Predators_TheDensAnimals_AreBornOutsideItsModel_AlsoAfterALoad`. Descansando ou de passagem, contornam o modelo em vez de entrar nele, e um save de verdade os devolve fora dele (25/12): `VillagerTests.Predators_TheDensAnimals_AreAtItsMouth_AfterARealSave`. |
| M-003 | BASE-2 | As toras da escada saem do estoque na hora da partida, sem ninguém ir até a pilha. | `33f7d274` | Na partida as toras ficam reservadas (`TravelPacks`); cada um de mãos vazias anda até a pilha e pega a sua parte antes da estrada; o grupo só sai quando todos buscaram. Faltou ou sem caminho: motivo no balão e no diário, e o grupo desiste depois de 2 horas do jogo. Vai no save. Testes: `TravelTests.AWallSixHigh_NeedsTwoLogs_TheLadderStays_AndTheWayBackIsFree` e `TravelTests.TheLadderLogs_AreFetchedFromThePile_AlsoAcrossASaveOnTheWayThere`. O estoque que conta é o do lugar de onde partem (vila, posto ou cidade), e alguém impedido (com febre, com os orcs, caído) por 2 horas também desfaz o grupo, com o motivo (25/12): `TravelTests.TheLadderLogs_ComeFromThePlaceTheyLeave`, `TravelTests.AMemberWhoCannotGo_ForTwoHours_TheGroupGivesUp_AndSaysWhy`, `TravelTests.APileWithNoWayToIt_TheGroupGivesUp_AndTheFoodStaysThere`. |
| M-004 | H4-3 | A tenda e as 2 toras do grupo em viagem saem do estoque na hora, sem ninguém ir até a pilha. | `33f7d274` | O primeiro do grupo anda até a pilha e pega a tenda e as 2 toras dela; só então o grupo tem a tenda. Sem tenda livre, vai sem e ninguém espera. Teste: `TravelTests.TheTent_IsFetchedFromThePileBeforeTheRoad_AlsoAcrossASave_AndWithoutOneTheGroupGoesWithout`. Longe de casa (voltando de um acampamento), o grupo não espera pela tenda da vila (25/12): `TravelTests.AGroupLeavingFarFromHome_DoesNotWaitForTheVillagesTent`. |
| M-005 | H2-6 | As provisões da expedição saem do estoque sem ninguém andar até a pilha. | `33f7d274` | Cada um anda até a pilha e põe a sua parte das provisões no farnel antes da estrada; acabou aquela comida, troca pela mais farta. Teste: `MilitiaEngineerExpeditionTests.TheProvisions_AreFetchedFromThePile_BeforeTheRoad_AlsoAcrossASave`. A troca vale para a parte inteira, e a comida já pegada volta ao chão, sem virar a outra; se o grupo desiste, o farnel também volta. A dose de cura (H4-2) sai pela mesma busca (25/12): `TravelTests.WhenTheFoodRunsOut_AnotherIsTakenForTheWholeShare_AndNeitherChangesIntoTheOther`, `TravelTests.MissingProvisions_TheGroupGivesUpAfterTwoHours_AndWhatWasFetchedComesBack`, `TravelTests.TheHealingDose_IsFetchedFromThePile_LeavingTheReserve_AlsoAcrossASave`, `TravelTests.AnExpeditionFromAPost_CountsAndTakesOnlyThePostsStock`. |
| M-012 | H2-2 | O arreio entra na carroça sozinho: ninguém anda até ela para pôr. | `33f7d274` | O arreio não entra sozinho: um carregador o leva do estoque à carroça parada sem arreio e o põe (5 s, provisório: a spec não dá o tempo). Teste: `CartTests.TheHarness_IsCarriedToTheCartBySomeone_AlsoAcrossASave`. |
| M-028 | H3-2 | Na divisão de terra, a coleta sai do estoque sem a caravana viajar até lá. | `7c30fe3f` | O mercador da vila vizinha viaja com a carroça, para junto do estandarte e vai e volta à pilha com o que leva na mão, até a parte (contada ao chegar) estar na carroça; só então a coleta conta (+0,02). Sem caminho, sem o item, divisão acabada ou caído no caminho: não leva (o que já tinha pegado fica no chão), e a próxima vem em 3 dias. Vai no save. Teste: `DiplomacyTests.TheShare_IsFetchedByTheirCarrier_PileByPile_AlsoAcrossASave`. Morto o mercador, a próxima coleta espera o aprendiz assumir (5 dias), em vez de o morto voltar (25/12): `DiplomacyTests.TheSharesCarrier_KilledHalfway_DropsTheLoad_AndAnotherComesLater`, `DiplomacyTests.TheShareEndingHalfway_TheCarrierLeavesTheLoad_AndGoesHomeWithNothing`. |
| I-003 | Colher e Zonas | Pasto e Galinheiro no submenu Zonas, com a escolha entre ovelhas e gado (hoje o submenu só ganhou o tecido). | interface lote 8 | Zonas tem Estoque, Campo, Pasto (ovelhas ou gado, com o ícone, a área e a capacidade de `HerdRules`), Galinheiro e Caça; um clique dentro de uma cerca fechada pega o cercado inteiro; a pelagem do gado é sorteada nos fundadores, herdada meio a meio e guardada no save. Testes: `ObrasTelas.Zonas`, `ZoneMouseTests.Fences_AndPastures_TheCursorSaysItBeforeTheClick`, `HerdTests.FoundersCoats_…`, `HerdTests.ACalf_TakesItsMothersOrItsFathersCoat_…`, `HerdTests.AZoneInsideAClosedFence_…` e `HerdTests.HerdAndFauna_RoundTrip`. |
| I-004 | Ofícios | Tela de Ofícios com receitas à esquerda, pedido no centro e fila à direita. Hoje é a janela antiga, com o botão Automático/artesão e a qualidade só nas dicas. **(ramo ainda não integrado)** | interface lote 2 | A janela da oficina segue as pranchas `oficios-*`: receitas à esquerda, pedido no centro (material para a quantidade, Automático ou um artesão com a chance de cada qualidade), fila à direita e a fila inteira em "Gerenciar fila", com arrastar, pausar, cancelar e mudar a quantidade. Testes: `OficiosTelas.Telas` e `OficiosTelas.PedidosPelaTela`. |
| I-034 | Ofícios | Os nomes dos cinco níveis nas telas: só o texto foi trocado. Falta cor ou moldura por qualidade. **(ramo ainda não integrado)** | interface lote 2 | Cada qualidade tem a sua cor (`Cozy.CorQualidade`) nas chances e na melhor peça do estoque, com quem a fez e se é assinada; o nível do artesão aparece por extenso no pedido, na lista de escolha e no cabeçalho. A dica da pilha e a ficha do lutador continuam em texto, até a tela de equipamentos (I-005). |
| I-036 | Ofícios | Regra para toda receita: o ingrediente que falta em vermelho e o parcial como "1/2". O ramo de ofícios fez isso só nos pedidos; falta nas receitas. | interface lote 2 | Em toda receita e em todo pedido, o ingrediente mostra "tem / precisa" para a quantidade escolhida: o que falta em vermelho, o completo em verde; o pé da janela soma o que falta. Vale também em "Como fazer". Teste: `OficiosTelas.PedidosPelaTela`. |
| I-008 | Ficha | Ícones de marcas e títulos (pixel art, quadrados): hoje são reaproveitados e se repetem. Os 76 sprites do pacote (S1 a S76) esperam a interface. | interface lotes 3 e 5 | As dez marcas e os nove títulos têm o desenho aprovado (`Resources/Sprites/marcas`), usado na aba Vida; as 55 miniaturas de item do pacote entraram em `itemicons`. Febre e Em viagem entraram e ainda não são usados: na ficha esses estados são texto, como na prancha. |
| I-014 | EXTRA-4 | No mapa não havia marcador de grupo em viagem, grupo atacando, estandarte, trecho conhecido, tocas, área de interesse, floresta nem posto tomado. | `99db9684` | Todos têm pino no mapa grande e no minimapa (`MapPins`), com o nome na dica e uma camada para cada família; a área de interesse da vila vizinha vai na cor da relação. Testes: `MapTests` e `MapScreenTests`. |
| I-022 (parte) | EXTRA-4 | Não havia botão de chamar de volta nem ficha do grupo em viagem. | `99db9684` | A ficha do grupo mostra gente, vida, carga, horas e estado, com Seguir e Chamar de volta. A roupa, a tenda, as poções e o aviso de rota fria seguem em aberto na I-022. |
| T-026 (parte) | H3-5, EXTRA-4 | O mapa não tinha teste nem código: só o que foi visto, bando visto, área de interesse, clique leva a câmera, save. | `99db9684` | O mapa pinta só o que a câmera desenhou ou alguém pisou, e vai no save. O resto da T-026 segue aberto. |
