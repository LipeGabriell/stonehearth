# Decisões tomadas com o Astra (arte, animação e regras)

Uma linha por decisão do Felipe, com a hora, o que vale e onde está a fonte. O que não está aqui não foi decidido. Quando uma decisão muda, a linha antiga fica e a nova diz "substitui".

As prévias ficam em `D:\Projetos\stonehearth\Captures\Arte\` e os geradores em `D:\Projetos\stonehearth\Tools\voxart\` (fora do Git, só leitura).

## 26/12/2026, com o Astra

Fonte: conversa do Felipe com o Astra, lida com a autorização dele.

| Hora | Peça | Decisão | Fonte | Estado no jogo |
| --- | --- | --- | --- | --- |
| 13:20 | Combate dos aldeões: espada, escudo, esquiva, golpe forte, arco, socorro, tambor | **Aprovadas as três versões (A, B, C) das sete ações**, variando pela situação e pela experiência. A lança fica como está. | `Modelos-Astra/Lote-3/`, `preview_combate3.py` | a integrar |
| 13:34 | Rubro, rugido | **Aprovado** (v2) | `rubro-v2-1.mp4`, `preview_rubro_furia2.py` | a integrar |
| 13:34 | Rubro, sopro no chão | **Aprovado** (v2) | `rubro-v2-2.mp4`, `preview_rubro_furia2.py` | a integrar |
| 13:34 | Rubro, mergulho em círculo (v2 e v3) | **Recusado**. Substituído pela queda, abaixo. | | não usar |
| 13:44 | Rubro, asas | **Aprovadas as asas V4**: ombro, cotovelo, pulso, cinco dedos e membrana que dobra. Valem para todos os movimentos dele. | `preview_rubro_asa4.py`, `Rubro-V4.mp4` | a integrar |
| 13:47, 14:03, 14:17 | Rubro, mergulho | **Aprovada a queda**: sobe no mesmo lugar, sopra um cone de fogo nos inimigos, despenca com todo o peso, arremessa quem está embaixo e **fica no chão, 2 segundos desorientado**. Não volta a voar em seguida. | `rubro-queda.mp4`, `preview_queda.py` | a integrar, com mudança de regra |
| 14:20, 14:27 | Rubro, golpe de asas | **Aprovado com as duas pisadas**, a segunda junto com a batida. Sem sair do chão. Substitui as versões A e B e a sem pisadas. | `rubro-asas-pisadas.mp4`, `preview_asas_pisadas.py` | a integrar |
| | Rubro, erupção de magma | **Sem decisão**: ele não comentou a v2. | `rubro-v2-3.mp4` | esperar |
| | Rubro, números novos do mergulho (dano, recarga, alcance) | **Sem decisão**: eram proposta do Astra para a versão recusada. | | manter os de hoje |
| 14:41 | Druida, repouso das quatro formas | **Aprovado** (v1, mantido na v2) | `druida-repouso-v2.mp4` | a integrar |
| 14:41 | Druida, coruja: voo e mergulho com as garras | **Aprovados** | `preview_druida_bosque_v2.py` | a integrar |
| 14:45 | Druida, transformação, passos e ataques | **Aprovada a v2**: os voxels do druida se reorganizam até virar o bicho; patas com apoio no chão; ninguém avança e recua sozinho no ataque. Lobo morde. Urso morde e também fica de pé e bate com as patas. Cervo dá chifrada e, em quem está atrás, coice. | `druida-bosque-v2.mp4`, `preview_druida_bosque_v2.py` | a integrar |
| 14:47 | Druida humano e Mago, direção | **Aprovada a direção**: repouso, caminhada, ataque e uma animação própria para cada poder. | texto da conversa | |
| | Druida humano e Mago, animações prontas | **Sem decisão**: os créditos acabaram antes de ele ver. | `magia-bosque-brasa.mp4`, `preview_magia_bosque_brasa.py` | esperar |

Continua de fora: javali próprio (decisão anterior dele).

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

