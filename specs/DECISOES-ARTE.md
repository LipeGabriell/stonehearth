# Decisões tomadas com o Astra (arte, animação e regras)

Uma linha por decisão do Felipe, com a hora, o que vale e onde está a fonte. O que não está aqui não foi decidido. Quando uma decisão muda, a linha antiga fica e a nova diz "substitui".

As prévias ficam em `D:\Projetos\stonehearth\Captures\Arte\` e os geradores em `D:\Projetos\stonehearth\Tools\voxart\` (fora do Git, só leitura).

## 26/12/2026, com o Astra

Fonte: conversa do Felipe com o Astra, lida com a autorização dele.

| Hora | Peça | Decisão | Fonte | Estado no jogo |
| --- | --- | --- | --- | --- |
| 13:20 | Combate dos aldeões: espada, escudo, esquiva, golpe forte, arco, socorro, tambor | **Aprovadas as três versões (A, B, C) das sete ações**, variando pela situação e pela experiência. A lança fica como está. | `Modelos-Astra/Lote-3/`, `preview_combate3.py` | **no jogo** (26/12): espada, escudo, arco e socorro na luta, escolhidos pela situação e pela experiência (`CombatArt`); esquiva, golpe forte e tambor prontos e com nome (`CombatPose`), à espera da BASE-5, só na bancada |
| 13:34 | Rubro, rugido | **Aprovado** (v2) | `rubro-v2-1.mp4`, `preview_rubro_furia2.py` | **no jogo** (26/12) |
| 13:34 | Rubro, sopro no chão | **Aprovado** (v2) | `rubro-v2-2.mp4`, `preview_rubro_furia2.py` | **no jogo** (26/12) |
| 13:34 | Rubro, mergulho em círculo (v2 e v3) | **Recusado**. Substituído pela queda, abaixo. | | não usar |
| 13:44 | Rubro, asas | **Aprovadas as asas V4**: ombro, cotovelo, pulso, cinco dedos e membrana que dobra. Valem para todos os movimentos dele. | `preview_rubro_asa4.py`, `Rubro-V4.mp4` | **no jogo** (26/12), no Rubro e no errante, em todos os movimentos |
| 13:47, 14:03, 14:17 | Rubro, mergulho | **Aprovada a queda**: sobe no mesmo lugar, sopra um cone de fogo nos inimigos, despenca com todo o peso, arremessa quem está embaixo e **fica no chão, 2 segundos desorientado**. Não volta a voar em seguida. | `rubro-queda.mp4`, `preview_queda.py` | **no jogo** (26/12), com a regra (`MECANICAS.md`, Fúria Vulcânica) |
| 14:20, 14:27 | Rubro, golpe de asas | **Aprovado com as duas pisadas**, a segunda junto com a batida. Sem sair do chão. Substitui as versões A e B e a sem pisadas. | `rubro-asas-pisadas.mp4`, `preview_asas_pisadas.py` | **no jogo** (26/12); na decolagem da Fúria, ele levanta voo depois da batida |
| | Rubro, erupção de magma | **Sem decisão**: ele não comentou a v2. | `rubro-v2-3.mp4` | esperar |
| | Rubro, números novos do mergulho (dano, recarga, alcance) | **Sem decisão**: eram proposta do Astra para a versão recusada. | | dano, recarga, alcance e aviso são os de antes; os tempos e as áreas da queda foram escolhidos na integração, para ele rever (`MECANICAS.md`) |
| 14:41 | Druida, repouso das quatro formas | **Aprovado** (v1, mantido na v2) | `druida-repouso-v2.mp4` | **no jogo** (26/12) |
| 14:41 | Druida, coruja: voo e mergulho com as garras | **Aprovados** | `preview_druida_bosque_v2.py` | **no jogo** (26/12) o voo; o mergulho está pronto, mas a coruja não luta pela regra: só na bancada |
| 14:45 | Druida, transformação, passos e ataques | **Aprovada a v2**: os voxels do druida se reorganizam até virar o bicho; patas com apoio no chão; ninguém avança e recua sozinho no ataque. Lobo morde. Urso morde e também fica de pé e bate com as patas. Cervo dá chifrada e, em quem está atrás, coice. | `druida-bosque-v2.mp4`, `preview_druida_bosque_v2.py` | **no jogo** (26/12): transformação (ida e volta), passos e golpes do lobo e do urso; chifrada e coice prontos, mas o cervo não luta pela regra: só na bancada |
| 14:47 | Druida humano e Mago, direção | **Aprovada a direção**: repouso, caminhada, ataque e uma animação própria para cada poder. | texto da conversa | |
| | Druida humano e Mago, animações prontas | **Sem decisão**: os créditos acabaram antes de ele ver. | `magia-bosque-brasa.mp4`, `preview_magia_bosque_brasa.py` | esperar |

Continua de fora: javali próprio (decisão anterior dele).

## 27/12/2026, ainda com o Astra (0h44 às 2h16)

Fonte: a mesma conversa, lida até 2h16, e `Captures/Arte/Modelos-Astra/DECISOES.md` (o registro do Astra, que continua com o chat de arte do Claude). Substitui as linhas "sem decisão" do Druida humano e do Mago, acima.

| Hora | Peça | Decisão | Fonte | Estado no jogo |
| --- | --- | --- | --- | --- |
| 0:44, 1:29 | Druida, transformações e retorno | **Aprovadas**, também com as partículas da Unity ("as transformações tão top") | `ps-formas.mp4`, `preview_magia_fundos.py` (`shape`) | **no jogo** a troca de voxels (26/12, `BeastMorph`), com cubinhos do `CubeFx`; **próximo passo**: as partículas que acompanham a mudança (`shape`) |
| 0:44 a 1:29 | Magias v1, v2 e `ps-*` do Druida e do Mago | **Recusadas** ("falta ser mais épico, mais UAU") | `magia-*.mp4`, `bosque-brasa-v2.mp4`, `ps-*.mp4` | não usar |
| 1:11 | Partículas | **Particle System da Unity, com cubos**, em magias e efeitos orgânicos; `CubeFx` em indicação de construção e marcação de alcance. | `particulas-ab.mp4` | falta medir o custo no jogo |
| 0:53, 0:58 | Fluidez | Todas as poses a 30 FPS **quando todas as animações do jogo estiverem fechadas**. As partículas seguem o tempo decorrido, em qualquer FPS. | texto da conversa | depois |
| 1:59 | **As 16 magias** do Druida e do Mago | **Aprovadas todas** ("curti tudo, bora manter todas então") | `rituais-todos.mp4`, `preview_rituais.py`, `EstudoFx60/Assets/Editor/Ritual.cs` | a integrar, com spec |
| 2:05 | Quatro magias novas do Mago: Passo de brasa, Égide de cinzas, Coração da forja, Voo da fênix | **Aprovadas** ("curti todas") | `brasas-novas.mp4`, `preview_brasas.py` | a integrar, com spec |
| 2:16 | Fênix: corpo e asas da B com a crista da A, pontas das penas virando chama | **Aprovada** ("curti") | `fenix-BA.vox`, `fenix-BA.mp4`, `preview_fenix_voo.py` | a integrar |
| depois das 2:16, no chat de arte do Claude | **Iluminação das prévias no jogo**: noite azul-arroxeada, chão frio, todo fogo e magia emitindo luz quente | **Pedido de integração** ("deixar a iluminação igual à dos previews [...] adorei ela!!!!") | `voo-da-fenix.mp4`, `fenix-magia/ILUMINACAO.md` | no jogo, em `specs/ILUMINACAO.md`; o dia fica como está |
| depois das 2:16, no chat de arte do Claude | Prévias | Regra dele: a prévia só vale se o jogo reproduz igual. Sem raios de luz em leque nem distorção de calor. | `Modelos-Astra/DECISOES.md` | vale |
| 10:17 | Voo da Fênix completo | **Aprovado** ("o voo da fenis eu aprovo"), com a cura onde ela se desfaz | `voo-da-fenix.mp4`, `preview_fenix_magia.py` | EXTRA-13, lote 4 |
| 10:19 | Acalmar fera, o bicho que vai embora | **Aprovado** | `fera-recua.mp4`, `preview_fera_recua.py` | a integrar |
| 10:19 | Fim das magias, os seis trechos | **Aprovado** ("curti demais"); o modelo do carvalho ainda muda | `fim-das-magias.mp4` | EXTRA-13, lotes 3 a 5 |
| 10:22 | Balões do combate: Troca A, Cuidado B, Recuar A | **Aprovados**. Aqui e Ferido voltam para nova rodada. | `baloes-combate/`, `preview_baloes_combate.py` | esquadrões |
| 10:17 | Carvalho desperto | Prefere o B; novas opções em avaliação | `carvalho-desperto-opcoes-2.png` | sem decisão |
| 1:29 | Classe secreta que junta Mago de Fogo e Druida, e outras combinações | Ideia dele, **para depois** | texto da conversa | não começar |

**Progressão aprovada** (1:59), nos cinco níveis de ofício do jogo (Aprendiz, Praticante, Experiente, Especialista, Mestre):

| Nível | Druida | Mago de Fogo |
| --- | --- | --- |
| 1 | Fazer crescer, Acalmar fera, lobo | Bola de fogo |
| 2 | Raízes aprisionadoras, cervo | Lança de fogo, Passo de brasa |
| 3 | Revoada, Espinheiros, coruja | Muro de chamas, Égide de cinzas |
| 4 | Pele de carvalho, Curar a terra, urso | Esfriar a lava, Coração da forja |
| 5 | Chamado da alcateia, Tempestade | Chamar a lava, Voo da fênix |
| Especial | Despertar da floresta | Acalmar o dragão |

Cada magia tem três modos na ficha: **Automático**, **Sob comando** e **Desativado**. No automático, o aldeão evita fogo perto das construções, usa raízes contra grupos, protege aliado ameaçado e guarda energia para emergência. Números e o que libera as especiais: em aberto, para a spec.

## Regras do jogo decididas nas conversas (20 a 26/12)

Conferido em 26/12: todas as mensagens do Felipe (772 na conversa, somando os dois lados), as respostas do Astra nos trechos que mexem em regra, e o resto do que o Astra escreveu por busca de palavras. Comparado com `MECANICAS-APROVADAS-ASTRA.md`, `CLAS-ORCS-direcao.md` e as specs. A maior parte já estava registrada: ofícios, qualidade, autoria, relíquias, clãs, senhores da guerra, Fúria do Rubro, grande guardião, pasto com gado, fogueira orc, temas das ruínas, portas de 2, 3 e 4 blocos sem união automática. Abaixo, o que **não** estava, ou estava pela metade.

| Data | Regra | Como ele decidiu | Situação |
| --- | --- | --- | --- |
| 20/12 | **Trilhas.** A trilha natural nasce do passo dos aldeões (A) e, com o trânsito de carroças, vira sulcos de roda (B). As pedras assentadas (C) só existem se o jogador construir, são permanentes e não voltam a virar grama. | Ideia dele, por voz. O Astra repetiu a regra e ele seguiu. | **Vale.** Fecha o "em aberto" da E5 em `ARTE-controle.md`. |
| 26/12 | **Mergulho do Rubro**: sobe no lugar, cone de fogo, queda com arremesso, 2 s desorientado e continua no chão. | Ideia dele. | **Vale.** Em integração. |
| 26/12 | **Combate dos aldeões**: a versão do golpe muda com a situação e com a experiência; o veterano esquiva melhor e empurra com o escudo. | "gostei das tuas ideias de variar conforme a situação e a experiência" | **Vale.** O efeito do empurrão entra com a BASE-5. |
| 26/12 | **Formas do druida**: urso alterna mordida e golpe em pé; cervo dá coice em quem está atrás. | Pedido dele. | **Vale** no visual. Dano diferente por ataque: sem decisão. |
| 21/12 | **Sentinela de pedra como chefe menor**, com a mesma dificuldade do chefe orc: esmagar em área, onda de choque que empurra, arremesso de pedra em arqueiros, braços cruzados protegendo o coração. A armadura quebra em fases até expor o coração. | "chefe orc e golem deveriam ter a mesma dificuldade" e "gostei de tudo" sobre a comparação dos dois. | **Vale** ("valem as sete", 26/12). Entra com a sentinela em ficha (BASE-5). Os números das fases (70, 40 e 15% da vida) são de teste. |
| 21/12 | **Poder por tema da ruína**: gelo congela o chão, natureza prende com raízes, realeza ergue escudos dourados. | O Astra propôs. | **Vale** ("valem as sete", 26/12). Entra junto com a sentinela em ficha (BASE-5); substitui a frase de 21/12 de que o tema era só visual. |
| 21/12 | **Barraca** mostra as mercadorias do estoque real; toldo com cor à escolha. | "barraca adorei" | **Vale** ("valem as sete", 26/12). Entra com o lote de arte F. |
| 21/12 | **Estátua em homenagem a um aldeão** da vila, com o cabelo, o ofício e a ferramenta dele. | "as estátuas tão legais, curti a ideia" | **Vale** ("valem as sete", 26/12). O jogador escolhe o aldeão. Entra com o lote de arte F. |
| 21/12 | **Cor dos tecidos**, colchas e estofados escolhida ao fabricar, gastando a tinta das flores. | "também gosto da ideia da cor dos tecidos, colchas, etc" | **Vale** ("valem as sete", 26/12). Fecha a regra que faltava na E37. Entra com o lote de arte C. |
| 22/12 | **Mestres** podem ser contratados de outras vilas. | "gostei", dentro de uma lista de ideias. | **Vale** ("valem as sete", 26/12). Pede uma spec curta com os vizinhos: preço, relação mínima, quem pode vir. |
| 22/12 | **Senhor da guerra lendário não volta** depois de morto; outro orc assume o clã. | "curti", dentro da proposta dos sete pecados. | **Vale** ("valem as sete", 26/12). Entra na spec dos clãs. |

## Clãs orcs: o que ele aprovou na conversa e o registro resumiu demais

O registro é `D:\Projetos\stonehearth\specs\CLAS-ORCS-direcao.md` (fora do Git). Aqui ficam os detalhes das propostas que ele aprovou ("top demais, gostei de tudo", "curti demais, top", "perfeito, adorei", "curti e gostei da ideia dos items") e que não estavam lá. São direção; os números são de teste.

| Assunto | O que foi aprovado |
| --- | --- |
| Quem aparece quando | Acampamento inicial: batedores e saqueadores. Povoado: guerreiros e capturadores. Vila estabelecida: veteranos e especialistas. Vila fortificada: capitães e elite. Cidade próspera: chefes de guerra. Capital regional: senhores da guerra e exércitos. A notoriedade soma população, riqueza, território, força militar e vitórias. |
| Acampamento cresce | Pequeno (tendas, fogueira, um capitão), estabelecido (paliçada, depósito, jaulas, veteranos), fortaleza (torres e chefe de guerra), cidadela (vários capitães e um senhor da guerra). Cresce com o que saqueia; queimar depósito e interceptar carga atrasa. |
| Clãs vivos | Cada clã tem recursos, território, acampamentos e líderes. Eles guerreiam entre si: com um enfraquecido, outro ocupa o território dele e passa a ser a ameaça. O jogador pode aproveitar a guerra dos outros para atacar. |
| Patente e classe | São separadas: um arqueiro pode ser guerreiro ou veterano. A patente dá porte e adorno; a classe dá arma e comportamento. |
| Classes | Lanceiro ataca de trás da linha. Demolidor quebra portas, cercas e estruturas. Arqueiro de longe. Porta-escudo cobre o avanço. Berserker entra em fúria ferido. Feiticeiro rúnico cura e fortalece. Tamborileiro coordena e dá moral. Mestre de feras comanda lobos pelo apito. |
| Ira (Presa Rubra) | Mais rápido e agressivo conforme perde vida; investida quebra estruturas; fica atordoado ao bater em obstáculo resistente. |
| Inveja (Olho da Mata) | Mira os mais fortes da vila e copia um benefício mágico por vez. |
| Soberba (Sol Partido) | Desafia o guerreiro mais forte, fortalece os soldados por perto e deixa os flancos abertos no duelo. |
| Gula (Lobo Branco) | Ataca comida e rebanho; come para recuperar vida e fica vulnerável enquanto come. |
| Luxúria (Lua Oca) | Ilusões tiram gente da formação e fascinam um por um tempo; destruir o foco desfaz. |
| Avareza (Maré Negra) | Escolhe a vila mais rica, tenta fugir com o saque e fica lento com o peso. |
| Preguiça (Pedra Fendida) | Põe máquinas e subordinados para lutar; sem as máquinas, tem de lutar. |
| Senhores | Únicos no mundo, com nome, história e fortaleza próprios. Morto, não volta; outro orc assume o clã. |

Regra de aparência dele, que vale para todo orc: nada que lembre povos indígenas, nada de penacho nem pintura no rosto, e sem armadura pesada.

Ainda sem resposta dele: sortear de 3 a 5 clãs por mundo conforme os biomas, a queda da flâmula do capitão abalar a moral, e barcos da Maré Negra.
