# Especificações

Cada arquivo desta pasta fecha uma mecânica: as decisões já estão tomadas, com números. Quem implementa não decide design; se algo aqui não fechar com o código, para e pergunta ao Felipe em vez de improvisar.

## Como implementar uma especificação

1. Ler o arquivo inteiro e os trechos de código que ele aponta. Os números de linha são de 18/12 e podem ter andado; o nome da função é o que vale.
2. Um arquivo por lote de trabalho, na ordem do índice. Não misturar duas especificações num commit.
3. Número de balanceamento vai em constante nomeada numa tabela (`Combat`, `CampRules`, `FaunaRules`), nunca solto num `if`.
4. Tudo que o jogador faz é físico: alguém anda até lá e faz. Nada novo nasce como relógio.
5. Saves antigos são descartáveis: não escrever migração nem compatibilidade.
6. Tela nova ou redesenhada: antes do código, um mockup com 2 ou 3 versões para o Felipe escolher. Sem texto que explica o óbvio; o que uma escolha dá ou custa fica visível.
7. Arte nova (modelos, animações) está listada em "Arte" em cada arquivo. Fazer primeiro a prévia em imagem e mostrar; usar o que existe como provisório até lá e dizer isso no relato.
8. Testar com `Tools/build/testar.ps1` (cópia isolada; falha com erro de Burst). Grupo `h2` para regras, `arte` para sobreposição de animação. Acrescentar ao grupo os testes novos.
9. No mesmo commit: `MECANICAS.md` atualizado e a linha do índice abaixo marcada. Commit local, sem push.
10. "Pronto" quer dizer: joga-se a decisão do começo ao fim; sobrevive a salvar e carregar em qualquer estado; o jogador vê o estado e o motivo de bloqueio; tem teste de regra e de save. Se cumprir só parte, marcar "em fatia" e dizer o que faltou.

## Índice

| Ordem | Arquivo | Estado |
| --- | --- | --- |
| — | [HORIZONTE_1.md](HORIZONTE_1.md) | Lista prometido × entregue (referência) |
| 0a | [BASE-1-ancoras-de-carga.md](BASE-1-ancoras-de-carga.md) | Feito em fatia (posto ainda sem dono no jogo: só a API) |
| 0b | [BASE-2-viagem-sem-terreno.md](BASE-2-viagem-sem-terreno.md) | Feito em fatia: o `RoadFight` da carroça virou encontro de verdade (H2-3: o bando de estrada é um grupo orc em viagem; um encontro pode ter mais de dois lados); falta o marcador do grupo no mapa e o botão de chamar de volta (pedem tela; a API `Travel.Recall` existe), o corpo no chão de quem morre em viagem (não há corpo no jogo, e a fome não mata), "destino deixa de existir" só para o acampamento (posto: H2-1), e o teleporte da equipe do posto (sai com H2-1). Paredões: o grupo constrói escada com as toras que leva (feito; a carroça não sobe escada, H2-2, e a busca das toras no estoque é instantânea, sem ir até a pilha); rota a pé em dois níveis, planejada em segundo plano (feita; sem limite de comprimento; a checagem de rota do bando orc também em segundo plano, 19/12); carroça com condutor como grupo (H2-2) |
| 1 | [H1-1-acampamento-orc.md](H1-1-acampamento-orc.md) | Feito em fatia: ficha do acampamento no jogo (Acampamento A, 19/12: ao clicar no chão do acampamento ou em "Ver acampamento" da faixa de Defesa). Arte ligada (totem, fogueira com fogo de cubos à noite, tendas, depósito em três enchimentos, jaula; sem borda de estacas); as estruturas não põem bloco no mundo. −50 do depósito queimado e as estruturas como alvo: feitos em H1-3. Regra provisória: orcs escalam paredão na viagem (`CampRules.ClimbWalkPerBlock`) e saem da estrada a 36 blocos do estandarte |
| 2 | [H1-2-patrulhas.md](H1-2-patrulhas.md) | Feito em fatia: "patrulha fora" aparece na ficha do acampamento (Acampamento A, 19/12); falta a arte (marca de rastro, batedor, orc carregando: provisório em cubos e o orc de hoje com a carga sobre a cabeça), o som dos tambores (não há som livre), a estrada no território (H2-2: gancho em `RaidSystem.Works`). Leituras assumidas: os dois da patrulha são escolhidos a cada saída; "bate" é bater até derrubar; o batedor que foge sem ter olhado não soma |
| 3 | [H1-3-atacar-o-acampamento.md](H1-3-atacar-o-acampamento.md) | Feito em fatia: falta a tela de ataque (a ficha do acampamento existe desde 19/12, com Atacar abrindo a faixa de Defesa; a escolha de quem vai, a lista do grupo e a barra do objetivo esperam mockup; hoje são linhas e botões na faixa de Defesa e vão todos os lutadores em condição, com o motivo de quem não pode), "sem caminho" só aparece ao tentar (não se calcula a rota para apagar o botão), o grupo junta-se onde entra na estrada e não no estandarte, retomar o estandarte (H1-4), a arte nova (depósito em chamas e queimado, totem caído, aldeão carregando outro: provisório em cubos, o modelo deitado e o caído some do mundo na estrada como em BASE-2) e o marcador do grupo no mapa (BASE-2) |
| 4 | [H1-4-derrota-no-estandarte.md](H1-4-derrota-no-estandarte.md) | Feito em fatia: faltam as telas que pedem mockup (barra do medidor no alto com o ícone do estandarte, contador de dias no mesmo lugar, marcador no mapa, botão de carregar save na tela de fim; hoje: uma linha na faixa de Defesa com o medidor ou onde está e os dias, o botão "Ver estandarte", avisos no diário com pausa, e a tela de fim de hoje com "Voltar ao menu") e a arte (chefe carregando, caído, fincado, mastro vazio: provisório com o modelo de hoje girado e sem a bandeira). Leituras assumidas: chefe a mais de 2 e até 4 blocos, sozinho, segura o medidor; o prazo de 10 dias não reinicia se o estandarte volta ao acampamento; no chão longe da vila (mais de 48 blocos, como no acampamento destruído) ninguém vai buscar e ele volta sozinho em 1 dia; quem o pega no chão é qualquer adulto, um por vez |
| 5 | [H1-5-predadores.md](H1-5-predadores.md) | Feito em fatia: faltam os rastros no pasto (esperam a marca de H1-2), o uivo como som (não há som livre no pacote), a âncora de carga da toca (BASE-1). Arte das tocas ligada em 19/12 (modelos aprovados; a mancha de terra ou pedra no chão continua) |
| — | [BASE-areas-distantes.md](BASE-areas-distantes.md) | Pesquisa que deu origem a BASE-1 e BASE-2 (referência) |
| 6 | [BASE-3-assentamentos.md](BASE-3-assentamentos.md) | Feito em fatia: faltam as telas que pedem mockup (barra de estoque com o lugar ao lado, hoje só o nome no título; filtro por lugar na lista de moradores; avisos e log com o lugar), a recusa de ordem direta "é de outro lugar" (não há ordem sobre coisa de outro lugar hoje: só andar até um ponto), o ponto de reunião da defesa por assentamento (gancho em `Defense.RallyPoint`), o crédito de material (`BuildCredit`) por assentamento, o rebanho pelo cercado e o "não pertence a ninguém" de assentamento removido (hoje volta a ser da vila) |
| 7 | [H2-1-posto-avancado.md](H2-1-posto-avancado.md) | Feito em fatia: falta a carroça ir uma última vez à ruína buscar o que sobrou (H2-2 responde quem a leva: um morador da vila vai buscá-la, `CartSystem.Fetch`; quem a carrega lá continua em aberto), a arte da carroça carregada (provisório: a carroça de hoje; o marco já tem o modelo aprovado, ligado em H1-3), a recusa de ordem direta "é de outro lugar" e o ponto de reunião da defesa por posto (BASE-3: ainda não há ordem sobre objeto; `Defense.RallyPoint` fica para quem mexe na defesa). Dúvidas no relato de 19/12: tamanho da "pilha" (assumido: até 20 de um item, porque 24 unidades não cabem o mínimo de fundação), valor do pensamento "Passei fome no posto" (−10, provisório), o que o vigia do posto adianta quando a vila já tem aviso |
| 8 | [H2-2-carroca-estrada-e-ponte.md](H2-2-carroca-estrada-e-ponte.md) | Feito em fatia: faltam as telas que pedem mockup (ficha da carroça com condutor, carga, destino e a rota por trechos de velocidade; marcador de "falta rampa/ponte" no mapa, hoje linha no diário com clique e estaca provisória no mundo; painel da frente de obra, hoje automática com aviso no diário; prévia com custo no cursor existe, sem painel), a carroça como peça colocada (hoje estacionada perto do estandarte, sem peça), a carroça quebrada e o conserto pelo Engenheiro (H2-6: não existe carroça quebrada no jogo), o arreio aplicado por alguém (hoje entra sozinho), a arte (carroça carregada/vazia/com arreio, condutor puxando, tabuleiro e estaca: provisórios em cubos e blocos). Leituras assumidas: a frente sai sozinha quando há carroça, gente e material (sem tela de escolha); 4 s por bloco de obra; a carroça parada sem condutor é buscada pelo trabalhador livre mais perto; o boi volta ao cercado entre as viagens. Ganchos para H2-3: `CartSystem.Deliveries` e `OutpostSystem.Threat` (emboscada ainda pelo `RoadFight`) e `TravelCart.HoldUntil`
| 9 | [H2-3-emboscada.md](H2-3-emboscada.md) | Feito em fatia: faltam as telas que pedem mockup (linha de escolta e Mandar ajuda na ficha da carroça, hoje linhas na janela Postos, na do vizinho e na faixa de Defesa, com um botão por assentamento que manda todos os lutadores livres de lá; o trecho conhecido marcado no mapa, hoje só a linha do diário que leva ao ponto) e a arte (orc carregando pilha, guarda e mercador vizinhos, a carroça da caravana: provisórios em PENDENCIAS). Leituras assumidas: o trecho fica conhecido na hora em que a patrulha vê a carroça (não ao voltar, como as obras da H1-2); "trecho" é o ponto visto, e uma rota passa por ele a até 16 blocos; o bando de estrada não foge ferido e quem luta vai primeiro em quem defende; o condutor que não luta, com escolta, fica onde a carroça parou (não vai para trás dela); a caravana vizinha anda a passo de quem anda, a carroça dela é só desenho, leva 4 pilhas do que a vila produz, e os de fora voltam à estrada sem andar até ela depois do encontro; a ajuda que chega sem luta espera um caído no máximo 2 horas. Acampamento destruído: o bando de tocaia (na estrada) some na hora, como os outros na estrada em H1-3 |
| 10 | [H2-4-posto-atacado.md](H2-4-posto-atacado.md) | Feito em fatia: faltam as telas que pedem mockup (escolher quem vai no reforço e na retomada: hoje vão todos os lutadores de fora do posto em condição, com o motivo de quem não pode na dica; "Ir ao local" e "Mandar reforço" dentro do aviso; o estado em uma palavra no cartão e o "O" com os dias no mapa estão sem mockup próprio), a arte do poste dos orcs (provisório: estaca de tora com bloco escuro), a escolha entre o bando de estrada (H2-3, não existe ainda: com alerta 50–74 só há o bando ao posto) e o posto, e a recusa de ordem direta sobre o posto tomado (não há ordem sobre objeto). Leituras assumidas: com ninguém defendendo (todos abrigados ou caídos) o bando fica até tomar o posto, e só vai embora carregado se alguém defende; "fora de casa" = sem teto em cima; o orc leva uma carga (até 6, como na vila) e no sexto dia cada um da guarnição leva uma pilha (até 20); o batedor alterna vila e posto só enquanto há posto ao alcance não descoberto, e a vila conta como conhecida depois do primeiro batedor que a olhou; o aviso do vigia diz os minutos até chegar; o batedor que chega à área do posto sem caminho até o ponto de olhar conta como tendo visto o posto. Muralha e portão no posto usam o código da vila (não há teste próprio do portão arrombado no posto) |
| 11 | [H2-5-seca-e-doenca.md](H2-5-seca-e-doenca.md) | Feito em fatia: previsão em ícones e número da Secura sob o relógio no jogo (Tempo C, 19/12; a faixa de aviso da mesma prancha espera confirmação); faltam as telas que pedem mockup (dia da seca marcado na previsão, só na dica hoje; ficha do doente com dias e tratamentos, filtro "doentes" na lista, priorizar o tratamento do cercado), a arte do poço (provisório: baú de pedra) e o ícone de febre (provisório: o do resfriado) |
| 12 | [H2-6-milicia-engenheiro-e-expedicao.md](H2-6-milicia-engenheiro-e-expedicao.md) | Feito em fatia (19/12): as três partes no jogo e com save. **Milícia**: marca na ficha (Coragem 50+ chega marcado), lança de milícia e suporte de armas do carpinteiro, carregadores enchem o suporte, convocar/dispensar por assentamento na faixa de Defesa, pegar e devolver a arma no suporte (ou do chão), luta pelas regras de lutador, emergência de fome/sono, Vigília longa, Defendi a vila, experiência de Guarda, arma no chão ao cair, o sino de prata convoca e apressa, óleo pela regra da milícia; o civil corajoso não luta mais; o Fundeiro saiu (Profession renumerada: Curtidor 16, Engenheiro 17, Alquimista 18). **Engenheiro**: só ele monta (40/60 s, −10% por nível) e conserta máquinas, progresso guardado na peça, mão do mestre (+5% de alcance por nível), Desmontar devolve o material, lente na balista; a carroça é dele. **Expedição**: viagem de verdade (BASE-4 C) com até 3 acompanhantes, provisões (metade com caçador), meio dia no destino, pilhas por ofício, perigo por dia, ferida/morte, dose de cura que anula a ferida, regiões do caminho no mapa. Faltam: as telas que pedem mockup (ficha, painel de milícia, suporte, janela de expedição: hoje botões na ficha, linha por assentamento na Defesa e o compasso do Mapa), a arte (lança, suporte, estocada: provisórios em PENDENCIAS), o motivo no contorno da peça (só na ficha), a carroça quebrada (não existe no jogo), voltar ao assentamento de pé mais perto com o estandarte tomado (volta à vila), as provisões tiradas do estoque sem andar até ele, e o tipo `Away` ainda existe (sem uso). Leituras assumidas: nível 3 = mestre com 1 200 de experiência; "minerador" = Trabalhador; lente em 10 s; a expedição leva 1 dose de cura por pessoa acima da reserva; orcs passam a quebrar suporte e máquinas; a primeira rolagem de perigo é ao chegar |
| — | [HORIZONTE_2.md](HORIZONTE_2.md) | Lista prometido × entregue (referência); todas as especificações escritas |
| — | [HORIZONTE_3.md](HORIZONTE_3.md) | Lista prometido × entregue (referência); todas as especificações escritas |
| 13 | [H3-1-cidade-satelite-e-capital.md](H3-1-cidade-satelite-e-capital.md) | A implementar (depende de 6, 7, 8, 10 e 12) |
| 14 | [H3-2-vizinhos-e-diplomacia.md](H3-2-vizinhos-e-diplomacia.md) | A implementar (depende de 0a, 0b, 1, 8 e 9) |
| 15 | [H3-3-governo.md](H3-3-governo.md) | A implementar (postura e caminhos: independentes; governo depende de 12, 13 e 14) |
| 16 | [H3-4-vivencia-e-familia.md](H3-4-vivencia-e-familia.md) | Feito em fatia: faltam as telas que pedem mockup (ficha redesenhada com rostos clicáveis de parceiro, pais, filhos e amigos; árvore da família; agrupar por família na lista; janela de escolher qual marca sai, hoje a quarta não entra e o diário avisa, com `Marks.Replace` pronto; livro da vila), os ícones de marcas e títulos, e os gatilhos que dependem do que não existe: Calejado de fome (H2-1: `Marks.OnLeftPostForHunger`), Fundador e o prefeito fundador (H3-1: `Marks.OnCityFounded`), viagens de emissário e a relação do Viajado (H3-2: `Marks.OnEnvoyTrip`), o Veterano para milicianos (H2-6: hoje só lutadores de ofício), a ordem de mandar alguém a um posto (H2-1: `Lives.MoveByOrder` só muda a quem pertence) |
| 17 | [H3-5-telas-de-gestao.md](H3-5-telas-de-gestao.md) | Parte A em fatia (19/12, Gargalos B): aba Travando da Cidade, por lugar, com botão e contagem junto do relógio; faltam as linhas que pedem dados novos (carga esperando: `WaitingSince`; item acabando: `StockFlow`; cidade desligada: H3-1) e guardar no save as linhas silenciadas. Estoque, transporte e camadas do mapa esperam mockup |
| — | [HORIZONTE_4.md](HORIZONTE_4.md) | Lista prometido × entregue (referência); todas as especificações escritas |
| 17a | [BASE-4-geracao-de-mundo.md](BASE-4-geracao-de-mundo.md) | Feito em fatia: Partes A e B (tamanhos, planta com berço, quatro lugares especiais e vilas em dois anéis, empurrões de clima e relevo, conferência com até 8 tentativas, vilas pelo terreno). Ficam para as H4: o cone do vulcão (H4-6), os biomas e blocos novos de pântano, maciço e floresta (H4-3 a H4-5), as vilas de clima (os salões profundos e as 6/8/10 ruínas vieram com a H4-1) (itens ainda não existem). Terras da vila destacadas na escolha do estandarte no jogo (Berço A, 19/12). Faltam as telas que pedem mockup (barra de progresso, planta no painel de desenvolvedor) e a Parte C (inclusive `Journeys.Known` como conjunto) |
| 18 | [H4-1-cavernas-profundas.md](H4-1-cavernas-profundas.md) | Feito em fatia (a lente na balista e o sino com a milícia vieram com a H2-6): Partes A a D no jogo (camada profunda com fenda, cristal, cogumelo luminoso, ninho e 6/8/10 ruínas; luz como regra, vela, escuro; rastejante e sentinela; ruína, tábuas na ordem fixa, relíquia no pedestal; peixe cego; save). Falta: o morcego (figurante, não existe), o cultivo do cogumelo luminoso pelo cartógrafo, as telas que pedem mockup (sobreposição de luz, janela de conhecimento, vela e "No escuro" na ficha, confirmação ao marcar a porta: hoje um aviso no diário), a camada do mapa (H3-5), relíquia e joia como presente (H3-2), a arte (provisórios em PENDENCIAS). Leituras assumidas: caverna é o vão gerado a mais de 3 blocos do céu (galeria cavada não conta); a vela só se acende dentro da caverna e apagada na luta não volta; quem entra sem vela vai buscar uma na próxima tarefa; a tábua sai do estoque ao chegar; a porta abre com os dois blocos fora; a sentinela volta a acordar quando alguém entra de novo no salão; a ruína fica onde o teto dá 8 sobre a sala, não colada na parede; o rastejante anda em linha reta (sem busca de caminho) e a sentinela pelo caminho do jogo, parando no degrau de 2; o ninho repõe até 4 |
| 19 | [H4-2-alquimia.md](H4-2-alquimia.md) | Feito em fatia: ofício, almofariz, bancada sob teto, frasco por dose (volta ao estoque), as sete poções com os efeitos, um efeito por vez, regras de uso com reserva, ordem direta, dose levada (cai no chão, perde-se com os orcs), adubo nos campos marcados, pedidos de poções dos vizinhos, a infusão removida, save. Falta: as telas que pedem mockup (painel de alquimia, efeito e "Dar poção" na ficha, poções na janela de grupo: hoje provisórios no cartão da receita, numa faixa da ficha e na janela do campo), o grupo de viagem levar poções além da cura dos lutadores (a expedição leva 1 dose de cura por pessoa e anula o "volta ferido", e a milícia passa o óleo: H2-6), a arte (provisórios em PENDENCIAS). Leituras assumidas: a bancada é a peça do carpinteiro (3 toras e 1 cristal) montada com o vaso no lugar (receita tem 2 insumos); o frasco é do artesão de pedra experiente, como a cerâmica; o alquimista nasce da raiz; "nível 2" é especialista; o elixir "antes do salão profundo" é bebido ao estar no salão; o óleo vale também contra lobo e urso |
| 20 | [H4-3-montanhas-congeladas.md](H4-3-montanhas-congeladas.md) | A implementar (o frio como regra é independente; o resto depende de 0b, 5 e 19) |
| 21 | [H4-4-pantano-corrompido.md](H4-4-pantano-corrompido.md) | A implementar (depende de 0a, 8, 11, 14 e 19) |
| 22 | [H4-5-floresta-ancestral-e-druida.md](H4-5-floresta-ancestral-e-druida.md) | A implementar (depende de 0a, 0b e 19; um poder do Druida depende de 21) |
| 23 | [H4-6-vulcao-dragao-e-mago-de-fogo.md](H4-6-vulcao-dragao-e-mago-de-fogo.md) | A implementar (três partes em ordem: lava, vulcão e dragão, Mago; depende de 0a, 0b, 12, 18 e 19) |
| 24 | [H4-7-eventos-mundiais.md](H4-7-eventos-mundiais.md) | A implementar (cada evento depende da região ou sistema que usa; meteoros só da base) |
| 12a | [EXTRA-1-rebanho-e-fauna.md](EXTRA-1-rebanho-e-fauna.md) | Feito em fatia: falta o boi levado pelo dragão (H4-6; em emboscada, H2-3, feito), a cabra (H4-3: tipo declarado, desligado), comprar animais do mascate (o primeiro casal vem do vizinho; gado só com vila de pastores conhecida), o lobo de guarda acompanhando o tratador em viagem (BASE-2: campo `Follows`, não ligado), os orcs indo atrás do lobo de guarda (`Defense.cs` não mexido: hoje ele só leva golpe de orc colado nele), o filhote da ursa que fica 2 dias depois de ela morrer, os ganchos de caixa de gelo (H4-3), dragão (H4-6), Druida (H4-5) e neve e cinza sobre o pasto (H4-7), as telas que pedem mockup (ficha do cercado, do boi, do lobo de guarda, poupar fêmeas na ficha do caçador; dos gargalos falta "[lobo] com fome", os de cercado sem casal e pasto acabando estão na aba Travando) e a arte (provisórios em PENDENCIAS) |

## Decisões do Felipe ainda em aberto

Cada especificação segue a opção recomendada; se ele decidir diferente, o arquivo muda antes de implementar.

| Onde | Pergunta | Recomendado (o que o arquivo assume) |
| --- | --- | --- |
| H1-3 | Destruído o acampamento, a ameaça volta? | Sim: outro bando se instala em 12 a 18 dias, em outro ponto. |
| H1-3 | Queimar o depósito destrói o que foi roubado da vila? | Sim: é a troca entre enfraquecer rápido e recuperar o saque. |
| H2-1 | O posto tem tipos escolhidos num menu? | Não: o posto é o que você constrói nele; só o vigia de fronteira tem regra própria. |
| H2-1 | Morador faminto no posto morre ou volta para a vila? | Volta andando e o posto pode acabar abandonado. |
| H2-1 | Cidade satélite e prefeito, que existem hoje, ficam? | Ficam desligados até o Horizonte 3. |
| H2-2 | O condutor abre sozinho os degraus de 2 em terra na primeira viagem? | Sim: sem isso toda rota exigiria dezenas de rampas marcadas à mão. |
| H2-2 | Vizinhos só mandam caravana depois de o jogador abrir a rota? | Sim. |
| H2-2 | Quem faz a carroça? | O Engenheiro (4 toras e 1 barra de ferro); o Curtidor faz o arreio, que aumenta a carga. |
| H2-3 | Os orcs só emboscam um caminho depois de uma patrulha ver carroça nele? | Sim: dá aviso e tempo de reagir. |
| H2-3 | Lutador pode cair e ser levado numa emboscada? | Sim: some o piso de 20% de vida. |
| H2-4 | O que acontece com um posto tomado que ninguém retoma? | Em 6 dias os orcs o esvaziam e vão embora; fica a ruína, que pode ser refundada. |
| H2-4 | Posto longe do acampamento é atacado? | Não: só a até 120 blocos do acampamento, e só depois de descoberto. |
| H2-5 | Aldeão passa a ter sede? | Não: a seca pesa pela lavoura, pela roda d'água e pela caça. |
| H2-5 | Febre sem tratamento mata? | Sim: 10% de vida por dia. |
| H2-5 | Água represada evapora na seca? | Não: é o que dá valor à represa. |
| H2-6 | O Fundeiro continua sendo ofício? | Não: a funda vira arma de milícia, ao lado da lança. |
| H2-6 | Civil corajoso ainda luta sem ser convocado? | Não: só luta quem está marcado, armado e convocado. |
| H2-6 | A milícia se dispensa sozinha quando o ataque acaba? | Não: o jogador dispensa; depois de 4 horas vem a "Vigília longa". |
| H2-6 | Sem Engenheiro, outro morador monta máquina mais devagar? | Não: não há substituto. |
| H2-6 | Alguém pode morrer numa expedição? | Sim, só sem lutador e sem curandeiro: 25% para o ferido. |
| H3-1 | A cidade fora de vista é simulada por inteiro ou resumida? | Por inteiro: o prefeito existe para ela andar sem o jogador, não para poupar processamento. |
| H3-1 | O prefeito constrói o que quiser? | Não: só casas, só em lotes que o jogador marcou, só com a planta do lote. |
| H3-1 | O prefeito cava, derruba ou põe máquinas? | Nunca. |
| H3-1 | Quantos moradores tem uma cidade? | Até 12 (o posto, até 6). |
| H3-1 | O imposto entra direto no tesouro? | Não: vai na carroça e pode ser saqueado. |
| H3-2 | Como a guerra com um vizinho começa e acaba? | Decidido em 18/12 que existe e não tem volta. Assumido: começa por ataque do jogador a um rival ou por ultimato de terra; só acaba arrasando a vila. |
| H3-2 | O bando de guerra vizinho leva cativos? | Não. O estandarte ele toma (decidido em 18/12), pelas regras de H1-4, com 4 soldados ou mais. |
| H3-2 | Morador vizinho conhecido pode morrer num ataque? | Sim: o item dele some por 5 dias, até um aprendiz assumir. |
| H3-2 | A relação sobe sozinha com o tempo? | Não: volta devagar para zero e só muda por atos. |
| H3-2 | Os orcs atacam as vilas vizinhas? | Sim, a cada 8 a 12 dias, e uma vila pode ficar arrasada por 15 dias. |
| H3-2 | Ocupar terra perto de um vizinho gera queixa? | Sim: pagar foro, dividir, ignorar ou sair. |
| H3-3 | Quando se escolhe o governo? | Na Cidade, não no Centro Regional; e pode ser reformado a cada 30 dias, com 3 dias de humor ruim. |
| H3-3 | Os caminhos continuam sendo três? | Passam a cinco (entram Bastião e Expansão) e a vila escolhe três. |
| H3-3 | A postura Pacífica pode pagar tributo aos orcs? | Sim: 30 de comida baixam o Alerta em 20, a cada 6 dias. |
| H3-3 | O rei é hereditário? | Sim: no Reinado assume o filho adulto do governante. |
| H3-4 | Quantas marcas de vivência um aldeão guarda? | Três; na quarta, o jogador escolhe qual sai. |
| H3-4 | Como se forma um casal? | Por dois solteiros felizes que já são amigos, não mais pela ordem do registro. |
| H3-4 | Existe inimizade entre aldeões? | Não: só amizade (decidida em 18/12, versão enxuta), até 3 amigos por aldeão. |
| H3-4 | O filho herda atributos e personalidade? | Atributos: média dos pais, com ±1. Personalidade: metade das vezes a de um dos pais. |
| H3-4 | Aldeão envelhece e morre de velhice? | Não. |
| H3-5 | Há minimapa fixo no HUD? | Não: o mapa é uma tela que se abre. |
| H3-5 | O mapa mostra o mundo todo? | Só o que a câmera já desenhou ou um aldeão já pisou; ameaça só enquanto vista. |
| H4 | Quantas criaturas novas por região? | Decidido em 18/12: quantas couberem e fizerem sentido. |
| H4-6 | A lava escorre? | Decidido em 18/12: sim, pela lógica da água com outros parâmetros; queima madeira. |
| H4-1 | Os rastejantes sobem à superfície? | Não: ficam no salão deles e nunca entram no claro. |
| H4-1 | O conhecimento das ruínas vem em ordem fixa ou sorteado? | Fixa: lampião, alquimia, lente, mapa, sino de prata, ourivesaria. |
| H4-1 | Aldeão sem vela entra na caverna? | Entra, e trabalha 30% mais devagar no escuro. |
| H4-1 | Cristal renasce? | Não. |
| H4-2 | Aldeão bebe poção sozinho? | Só pela regra que o jogador define por poção, com reserva mínima; ou por ordem direta. |
| H4-2 | Pode acumular efeitos de poção? | Não: um efeito que dura por vez. |
| H4-2 | Poção estraga? | Não. |
| H4-3 | O frio vale na vila comum? | Vale no mundo todo, mas numa vila temperada só pesa ao relento em noite de inverno. |
| H4-3 | Frio mata? | Sim: a 0 de Calor perde 5% de vida por hora. |
| H4-3 | O troll pode ser contornado sem luta? | Sim: oferenda de 10 de comida dá 5 dias de passagem. |
| H4-3 | O que o gelo abre? | Guardar comida sem estragar (caixa de gelo, câmara fria). |
| H4-4 | Acabar com a corrupção tem volta? | Não: sem coração, os ingredientes corrompidos deixam de existir naquele mundo. |
| H4-4 | A corrupção cresce sem limite? | Não: até 30 blocos além do pântano; marcos de contenção a seguram. |
| H4-4 | A bruxa é inimiga? | Não: vende receitas e informação, e não pode ser atacada. |
| H4-4 | Miasma mata? | Indiretamente: a 100 vira podridão, que mata sem tratamento. |
| H4-5 | Quantos Druidas? | Um por floresta; morto, outro só depois de 20 dias, com Favor 80. |
| H4-5 | Dá para ter a madeira e a amizade da floresta? | Não ao máximo: derrubar custa 15 de Favor por árvore; galhos caídos dão pouca madeira sem custo. |
| H4-5 | O Druida perde o dom? | Sim, enquanto o Favor estiver abaixo de 0; volta com 40. |
| H4-5 | O poder do Druida se refaz em qualquer lugar? | Não: só na floresta ou num bosque em casa com a muda ancestral crescida. |
| H4-6 | O fogo se espalha de uma casa para outra? | Não: só queima o que a lava, o sopro, o Mago ou o pote incendiário tocam. |
| H4-6 | A lava cresce para sempre? | Não: lava rasa e parada vira basalto em 1 dia. |
| H4-6 | O dragão é visto sem um aldeão vendo? | Sim, em voo: é a única exceção à regra de vista. |
| H4-6 | O dragão pode ser contornado sem luta? | Sim: oferenda de rebanho baixa a Ira; e o território dele afasta orcs e lobos. |
| H4-6 | O dragão morre ou foge? | Com 25% de vida foge para sempre; só morre se não puder voar. Morto dá mais. |
| H4-6 | Pote incendiário entra, tendo ficado "bomba" de fora da alquimia? | Sim, como munição de catapulta feita pelo Engenheiro; só queima madeira. |
| BASE-4 | Que tamanhos de mundo? | Decidido em 18/12: 1 536, 2 304 e 3 072 blocos de lado, e todo mundo tem todas as regiões. |
| BASE-4 | Quantas vilas vizinhas? | Decidido em 18/12: 3, 5 e 7 por tamanho. Assumido: em dois anéis, com o tipo de cada uma saindo do terreno. |
| BASE-4 | O jogador escolhe onde ficam as regiões? | Não: a planta sai da semente; ele escolhe só o lugar do estandarte, dentro do berço. |
| BASE-4 | O Deserto é garantido? | Não: continua saindo do ruído, porque não tem conteúdo próprio. |
| BASE-4 | A expedição ainda vai "além da borda"? | Não: viaja de verdade dentro do mundo, e o cartógrafo mapeia por onde passa. |
| H4-7 | Quando os eventos começam? | Só com a capital em Cidade ou depois do dia 60; um por vez, a cada 25 a 40 dias. |
| H4-7 | Um evento pode acabar com a partida? | Não: muda o mundo e pode custar caro, mas não é derrota. |
| H4-7 | A corrupção e o dragão podem voltar depois de vencidos? | Sim, por evento: a semente da corrupção e o dragão errante que ocupa o ninho vazio. |
| H4-7 | Quantos acampamentos orcs? | Até dois, o segundo só pela migração. |
| H4-7 | Há Mago de Fogo sem enfrentar o dragão? | Sim: o estilhaço estelar dos meteoros vale por um núcleo ígneo. |
| EXTRA-1 | Rebanho morre de fome? | Não: continua só parando de dar e de criar. |
| EXTRA-1 | Quanto pesa macho e fêmea? | Três regras: cria só com casal, um macho para até 6 fêmeas, ovo e leite só da fêmea. |
| EXTRA-1 | Fauna selvagem tem sexo por bicho? | Não: uma parte de fêmeas por região; a aparência é sorteada. "Poupar fêmeas" age nessa conta. |
| EXTRA-1 | Lobo de guarda come e morre? | Sim: 1 carne por dia, e pode morrer lutando. |
| BASE-2 | Como o grupo a pé atravessa paredão? | Decidido em 18/12: constrói escada de verdade com a madeira que leva (1 tora por 4 blocos), e a escada fica. |
| BASE-4 | O vale que liga o pântano ao mar fica? | Decidido em 18/12: fica. |
| H1-1 | O primeiro ataque continua vindo por volta do dia 2 ou 3 para quem não faz nada? | Sim: o Alerta sobe sozinho um pouco por dia. |

## Ideias anotadas, ainda sem especificação

| Ideia | De quando | Nota |
| --- | --- | --- |
| Vacas e bois; macho e fêmea nos animais, com cria | Felipe, 18/12 | Especificado em EXTRA-1. |
