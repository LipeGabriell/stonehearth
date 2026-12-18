# H3-2 · Vizinhos com moradores e diplomacia

Depende de BASE-1 (carga), BASE-2 (viagem e encontros), H1-1 (acampamento), H2-2 (carroça) e H2-3 (guardas vizinhos como personagens).

## Decisão

Com quem se dar bem e a que preço. Um vizinho amigo compra melhor, hospeda seus viajantes e manda guardas quando você é atacado; em troca pede ajuda, pede coisas e reclama quando você ocupa o que ele considera dele. Ser amigo de um pode custar a amizade de outro.

## Laço

Um enviado vizinho chega ao estandarte com uma proposta ou queixa → o jogador responde na hora ou manda um emissário depois → a relação muda → a relação abre e fecha coisas (preço, tratado, aliança, passagem, ajuda) → os orcs atacam um vizinho e ele pede socorro → o jogador decide se tira lutadores da vila para ir.

## Estado hoje

`Town` (`Towns.cs`): `Population`, `Prosperity`, `Relation` (−1 a 1), dois itens que produz, dois que quer, um pedido por vez (`RequestItem`), `Treaty` (com relação ≥ 0,6). A relação sobe sozinha com o tempo. `TownTrader`: mercadores com nome e amizade, que podem pedir para morar na vila. As casas são construídas no terreno (`TownLots`), vazias. As vilas não se relacionam entre si e nada as ameaça.

Fica tudo isso, menos a relação que sobe sozinha.

## Regras (`DiplomacyRules`)

### Moradores à vista

Decidido em 18/12: o morador vizinho é figurante no que faz, mas é uma pessoa fixa, com nome, rosto e ofício. "O padeiro Fernando, que manda os melhores pães" tem de ser alguém.

**A lista de moradores.** Cada vila guarda uma lista fixa de **moradores conhecidos** (`TownResident`, no lugar de `TownTrader`, que vira um caso dela): 2 por casa, no máximo 12. Cada um tem:

| Campo | De onde vem |
| --- | --- |
| Nome e rosto | Sorteados ao gerar a vila (`RandomName`, `Look`), fixos e salvos |
| Ofício | Sorteado entre os ofícios do jogo, garantindo um artesão para cada item que a vila produz (`Produces1`, `Produces2`) e pelo menos um mercador |
| Casa | Uma das casas da vila |
| Nível | 0 a 3, sorteado; sobe 1 a cada 20 dias, até 3 |
| Amizade | 0 a 1, com o jogador; a regra de `TownTrader.Friendship` |

A `Population` continua sendo o número que vale para as contas; a lista é a parte dela que tem rosto.

**À vista.** Quando a área da vila está carregada e desenhada (câmera perto, ou gente do jogador lá), os moradores conhecidos aparecem como figurantes: andam entre as casas, param junto a uma oficina ou banca que combine com o ofício, entram na casa deles à noite. Não têm fome, sono nem estoque, e somem quando a área descarrega. Usam o modelo de aldeão com o rosto deles, a roupa do ofício e as cores da vila.

- Clicar num morador abre a **ficha curta**: rosto, nome, ofício e nível, o que ele faz, a amizade, e o que já foi comprado dele.
- Não recebem ordem.
- Os guardas (H2-3: 1, mais 1 a cada 40 de população, até 3) também estão na lista, com nome e rosto, e são personagens de verdade, da facção Vizinho.

**O que cada um faz pelo jogador.**

- **Artesão:** o item que a vila produz é dele. Na janela de comércio, cada item à venda mostra o rosto e o nome de quem fez ("Pão · Fernando, padeiro"). A faixa de qualidade do item vem do nível dele. Comprar dele soma amizade com ele (+0,03 por visita em que houve compra); com amizade ≥ 0,6, o preço desse item cai 10% e o mascate traz o dobro dele.
- **Mercador:** é quem vem na carroça, como hoje.
- **Enviado e emissário:** o enviado da vila é um morador da lista (o de maior nível entre os que não são artesãos nem guardas).
- **Pedir para morar na vila:** a regra de hoje do mercador (`AskFrom`, `AskAfterVisits`) vale para qualquer morador conhecido com amizade ≥ 0,6. Se ele vem, chega com o ofício, o nível e o rosto dele, e a vila vizinha perde aquele artesão.

**Perder um morador.** Quando a vila perde população num ataque (abaixo), cada perda tem 50% de chance de ser um morador conhecido, sorteado. O diário diz o nome: "Fernando, o padeiro de [vila], morreu no ataque". O item de um artesão morto some do comércio por 5 dias, até um aprendiz assumir: morador novo, com outro nome e rosto, nível 0 e amizade 0.

### O chefe

Cada vila ganha um **chefe** com nome e um temperamento, sorteados ao gerar o mundo:

| Temperamento | Efeito |
| --- | --- |
| Generoso | Ganhos de relação ×1,25 |
| Orgulhoso | Perdas de relação ×1,5; presente vale em dobro |
| Ganancioso | Presente vale metade; foro e pedidos 25% maiores |
| Cauteloso | Não faz aliança antes de 15 dias de tratado |

O nome e o temperamento aparecem na ficha da vila depois do primeiro contato.

### A relação

Deixa de subir sozinha. Volta devagar para 0: 0,01 por dia. Muda só pelo que acontece:

| Acontecimento | Relação |
| --- | --- |
| Compra ou venda com o mascate deles (uma vez por visita) | +0,02 |
| Pedido atendido (regra de hoje) | como hoje |
| Pedido ignorado (regra de hoje) | −0,08 |
| Presente entregue por carroça | +0,01 por 10 moedas de valor, até +0,15 por entrega |
| Socorro que chegou a tempo num ataque | +0,20 |
| Pedido de socorro ignorado, sendo aliado | −0,15 |
| Pedido de socorro ignorado, sem aliança | −0,03 |
| Caravana deles salva por você (H2-3) | +0,10 |
| Queixa de terra: pagar foro ou dividir | 0 |
| Queixa de terra ignorada | −0,02 por dia enquanto durar |
| Negociar com a vila com quem eles têm rixa | −0,05 por visita |
| Tratado quebrado | −0,30 |

Faixas (a de hoje ganha duas pontas):

| Relação | Estado | O que vale |
| --- | --- | --- |
| Inimigos | Guerra | Sem volta. Ver "Inimigos". |
| Abaixo de −0,5 | Rivais | Sem mascate nem compra de entregas. A patrulha deles manda de volta carroças e grupos seus que entrem na área de interesse. Não pedem nem dão socorro. Pode virar guerra. |
| −0,5 a −0,2 | Desconfiados | Comércio com os preços de hoje para essa faixa. |
| −0,2 a 0,35 | Cordiais | Como hoje. |
| 0,35 a 0,6 | Amigos | Hospedagem para seus viajantes. Avisam quando veem orcs. |
| 0,6 ou mais | Amigos, com tratado possível | Como hoje. |
| 0,8 ou mais, com tratado há 7 dias | Aliança possível | Ver abaixo. |

### Inimigos: guerra sem volta

Decidido em 18/12: rivalidade pode virar guerra, e guerra não tem volta.

**Patrulha rival.** Com a relação abaixo de −0,5, a vila passa a manter uma patrulha: dois dos guardas dela andam pela área de interesse (grupo em viagem, BASE-2) e são eles que mandam de volta carroças e grupos do jogador.

**Como começa.** Só de dois jeitos:

1. **O jogador ataca.** Sendo rivais, aparece a ordem de ataque contra guardas, patrulha e enviado daquela vila. Dada a primeira ordem, o jogo pede confirmação ("Isto é guerra com [vila], e não tem volta"). Confirmada, a vila vira **Inimiga** no mesmo instante.
2. **Ultimato.** Sendo rivais, com uma queixa de terra ignorada há 10 dias, o enviado traz um ultimato: sair em 3 dias. Passado o prazo com o posto ou a zona ainda lá, a vila vira Inimiga.

Fora da rivalidade não existe ordem de ataque contra vizinhos.

**O que muda.**

- A relação trava em −1. Não há mascate, enviado, pedido, queixa, tratado, hospedagem nem presente. Nenhum ato do jogador muda isso.
- As outras vilas conhecidas reagem uma vez: −0,10 se o jogador atacou primeiro; nada se foi por ultimato.
- Os moradores conhecidos dela deixam de ter amizade; os figurantes fogem para dentro de casa quando gente do jogador chega.

**Ataques deles.**

- A cada 6 a 10 dias, um **bando de guerra** parte da vila contra o assentamento do jogador mais perto dela: 2 soldados, mais 1 a cada 20 de população, até 6. São personagens da facção Vizinho, agora hostil, com força de guarda (ataque 3, defesa 1,5, e elmo com prosperidade ≥ 0,6).
- Viajam (BASE-2), podem ser vistos por vigia e dão o mesmo aviso de ataque dos orcs, com o nome da vila.
- Na vila do jogador: lutam com quem luta, forçam portas e portões pelas regras de hoje, e cada soldado de mãos livres pega 1 pilha do estoque e vai embora.
- **Tomam o estandarte** (decidido em 18/12), pelas regras de H1-4, sem mudança: a mesma barra de 30 s que um defensor interrompe; na Desafiador, estandarte tomado é derrota na hora; na Normal, ele é levado para a vila inimiga e o jogador tem 10 dias para buscá-lo lá, com um grupo de ataque. O bando só vai ao estandarte com 4 soldados ou mais; com menos, só saqueia.
- Não levam cativos; quem cai sangra pela regra comum.
- Soldado morto é −1 de população deles e não é reposto antes de 5 dias. Vila sem soldado não manda bando.
- Na dificuldade Pacífica não há ultimato nem bando de guerra; a ordem de ataque também não aparece.

**Acabar com a guerra.** Só destruindo a vila: o jogador manda um grupo de ataque (como em H1-3). Com todos os soldados e guardas dela caídos e a porta da casa do chefe quebrada, a vila é **arrasada para sempre** (um estandarte do jogador guardado lá é recuperado nesse momento): fica a ruína, os figurantes somem, e os bandos param. O que havia no depósito dela fica no chão em pilhas (20 unidades de cada item que ela produzia), para buscar de carroça. As outras vilas dão mais −0,10.

Orcs continuam atacando a vila inimiga pelas regras abaixo; uma vila inimiga arrasada pelos orcs volta em 15 dias, ainda inimiga.

### Enviado e emissário

Toda conversa é levada por alguém.

- **Enviado vizinho:** um personagem da facção Vizinho que viaja da vila dele até o estandarte (BASE-2), como o mascate. Ao chegar, abre a janela da proposta, com pausa. Espera a resposta por 6 horas de jogo e vai embora; sem resposta, vale "ignorado".
- **Emissário do jogador:** na ficha da vila vizinha, o jogador escolhe a proposta e quem leva. O emissário viaja até lá e volta; a resposta vale quando ele chega lá. Emissário com Compaixão ≥ 60 soma +0,05 à relação ao chegar, uma vez por vila a cada 5 dias.
- Enviado ou emissário atacado no caminho: encontro normal. Enviado morto em terra sua, a até 100 blocos de um assentamento seu: −0,10.

O que o jogador propõe por emissário: tratado, aliança, pagar foro, dividir, romper tratado. Presente vai por carroça (uma entrega marcada como presente, sem pagamento).

### Aliança

Com relação ≥ 0,8 e tratado há 7 dias. Vale enquanto o tratado valer.

- **Eles ajudam:** quando o jogador recebe aviso de ataque a um assentamento a até 400 blocos da vila aliada, ela manda seus guardas menos um (no mínimo 1) em viagem. Lutam ao chegar e voltam depois. Guarda morto é −1 de população e −0,05 de relação.
- **Você ajuda:** pedido de socorro ignorado pesa −0,15 em vez de −0,03.
- **Hospedagem completa:** além de dormir e comer, seus feridos são tratados lá (um tratamento de curandeiro por dia).
- Uma aliança por vez na dificuldade Desafiador; sem limite nas outras.

### Hospedagem

Grupo do jogador em viagem (BASE-2) que passa a até 30 blocos de uma vila amiga (≥ 0,35) e precisa comer ou dormir pela regra do grupo, faz isso lá: não gasta provisão e o sono rende como em cama. Custa 1 moeda por pessoa por parada; sem moedas, vale a regra comum da estrada.

### Ataque de orcs a um vizinho

- O acampamento (H1-1), com Guerreiros ≥ 6 e uma vila vizinha a até 250 blocos, manda um bando de 3 a 5 contra ela a cada 8 a 12 dias. Não gasta o ataque que iria ao jogador; é outro bando, e conta nos Guerreiros que estão fora.
- A vila manda um enviado pedir socorro se a relação é ≥ 0 e ela viu o bando a tempo (sempre que tem 2 guardas ou mais): aviso com pausa, "[Vila] pede socorro: orcs chegam em N horas".
- **Com gente do jogador lá** (socorro que chegou, ou a câmera perto): a área carrega e a luta é de verdade, guardas e socorro contra o bando, pelas regras de combate da vila.
- **Sem ninguém lá:** resolvido por conta, porque é longe e fora de vista. Chance de a vila resistir = 30% + 15% por guarda. Resistiu: 1 ou 2 orcs mortos (baixam Guerreiros). Perdeu: população −2, prosperidade −0,2, sem mascate por 2 dias, e o saque vira Suprimento no acampamento (+20).
- Vila com população abaixo de 6 depois de um ataque fica **arrasada**: casas de pé, sem moradores, sem comércio, por 15 dias; depois volta com população 8 e relação 0.

### Terra em disputa

Cada vila tem uma **área de interesse**: a região dela e as 8 vizinhas (`Regions`). Aparece no mapa depois do primeiro contato.

- Posto fundado (H2-1) ou zona de corte ou de mina marcada dentro dela gera uma **queixa**: o enviado vem em até 2 dias.
- Respostas:

| Resposta | Custo | Efeito |
| --- | --- | --- |
| Pagar foro | 5 moedas por dia (6 com chefe ganancioso), tiradas do tesouro | Queixa encerrada enquanto pagar. |
| Dividir | A cada 3 dias, a caravana deles vem buscar 1 em cada 4 pilhas do que saiu dali | Queixa encerrada; relação +0,02 por coleta feita. |
| Ignorar | Nada | −0,02 por dia. Ao virar rivais, os guardas deles passam a mandar de volta a carroça do posto. |
| Sair | Abandonar o posto ou apagar a zona | Queixa encerrada. |

- Com aliança não há queixa de terra.
- Faltou moeda para o foro: vale "ignorar" naquele dia.

### Rixa entre vizinhos

Com 2 vilas conhecidas ou mais, a cada 20 a 30 dias uma dupla entra em **rixa** por 10 dias (aviso no diário, com o motivo sorteado de uma lista curta: pasto, dívida, casamento desfeito).

- Durante a rixa, negociar com uma (mascate ou entrega) custa −0,05 com a outra, por visita.
- O jogador pode **mediar**: mandar um emissário a cada uma, com um presente de 30 moedas de valor ou mais para cada. Feito isso com as duas, a rixa acaba e as duas dão +0,10.
- Sem mediação, acaba sozinha no prazo.
- Duas vilas aliadas do jogador não entram em rixa.

## Perto e longe

- Vila vizinha fora de vista: só os números (`Town`), atualizados uma vez por dia como hoje.
- À vista: casas (como hoje) e os moradores conhecidos. Não entram no teto de aldeões; o limite é 12 por vila (guardas incluídos), desenhados só nas vilas carregadas. Fora de vista são só linhas da lista.
- Ataque a vizinho: de verdade se a área está carregada, por conta se não está.

## Save

Chefe e temperamento; a lista de moradores conhecidos (nome, rosto, ofício, casa, nível, amizade, compras); relação; estado de inimiga, ultimato e prazo; patrulha rival e bando de guerra em viagem; soldados mortos e quando voltam; vila arrasada para sempre; aliança; queixa em aberto e a resposta dada; foro em dia; coletas da divisão; rixa (quem, até quando, mediações feitas); enviado e emissário em viagem com a proposta que levam; bando a caminho de uma vila; vila arrasada e até quando. A posição dos figurantes não é salva; quem eles são, sim.

## Tela (mockup antes do código)

- **Ficha da vila vizinha** (existe; é redesenho): chefe e temperamento, barra de relação com as faixas e o que cada uma abre, tratado e aliança, queixa em aberto, rixa, e as propostas que o jogador pode mandar com "quem leva".
- **Janela da proposta** trazida por enviado: o pedido, as respostas, e o que cada uma custa e dá.
- **Mapa:** área de interesse de cada vila e o estado da relação pela cor (entra no mapa de H3-5).
- **Avisos:** enviado chegando; pedido de socorro (pausa); queixa; rixa; aliança rompida.

## Bordas

- Enviado chega durante um ataque à vila do jogador: espera fora do alcance até acabar; o prazo de 6 horas conta dali.
- Socorro chega depois de a luta acabar: vale como ignorado pela metade (−0,01 sem aliança, −0,07 com), e os lutadores voltam.
- Relação cai abaixo de 0,6 com tratado: o tratado segue a regra de hoje (`CheckTreaty`); a aliança cai junto com ele.
- Vila rival e o caminho da carroça passa pela área dela: a rota é recusada com o motivo; a carroça que já estava lá dentro volta.
- Vila arrasada: enviados, mascates, queixas e rixas dela param; o foro para.
- Acampamento destruído (H1-3): nenhum ataque a vizinho até o novo bando se instalar.
- Emissário morre no caminho: a proposta não vale, e o jogador é avisado.
- O jogador tenta atacar um guarda de vila que não é rival: não é possível; a ordem não aparece.
- Lutador do jogador é atacado por um bando de guerra em viagem: encontro normal.
- Morador conhecido que se mudou para a vila do jogador e a vila dele vira inimiga: fica, com o pensamento "Minha terra virou inimiga" por 5 dias.
- Guerra com as três vilas: os bandos de cada uma seguem o próprio relógio; no máximo um bando de guerra em viagem por vila.

## Arte

Enviado (roupa própria, com um bastão ou faixa), chefe (retrato na ficha), moradores com a roupa do ofício nas cores da vila, soldado vizinho (guarda com as cores da vila), ruína de vila. Provisório: aldeão do jogador recolorido, com a roupa de ofício que já existe.

## Aceite

1. Com a câmera perto de uma vila de 4 casas, aparecem os 8 moradores conhecidos; afastando e voltando, são os mesmos nomes, rostos e ofícios, e a população não muda.
1a. Cada item que a vila vende mostra o artesão que o fez; comprando dele em 3 visitas, a amizade com ele sobe, e com 0,6 o preço daquele item cai 10%.
1b. Com a rolagem forçada, um ataque mata o artesão: o diário diz o nome, o item some por 5 dias e volta com outro morador de nível 0.
1c. Sem rivalidade, não existe ordem de ataque contra um guarda vizinho. Sendo rivais, a ordem pede confirmação e a vila vira inimiga; nenhum presente muda a relação depois.
1d. Vila inimiga manda um bando de guerra em até 10 dias; os soldados levam pilhas do estoque; com 4 ou mais, tomam o estandarte pelas regras de H1-4, e ele vai para a vila deles.
1e. Ultimato: 10 dias de queixa ignorada sendo rivais trazem o ultimato; saindo no prazo, não há guerra.
1f. Com os soldados caídos e a porta do chefe quebrada, a vila fica arrasada para sempre e os bandos param.
2. Passados 10 dias sem nenhum ato, a relação não subiu (e, se era positiva, desceu 0,10).
3. Presente de 100 moedas de valor entregue por carroça: +0,10; com chefe orgulhoso, +0,20.
4. Posto fundado na área de interesse: o enviado chega em até 2 dias com a queixa; pagando foro, o tesouro perde 5 por dia e a relação não cai; ignorando, cai 0,02 por dia.
5. Abaixo de −0,5, a carroça do jogador é mandada de volta na borda da área de interesse e o mascate não vem.
6. Aliança: com aviso de ataque à vila do jogador, os guardas aliados chegam em viagem e lutam.
7. Ataque a vizinho sem ninguém do jogador lá: com a rolagem forçada para derrota, população −2 e Suprimento do acampamento +20.
8. Ataque a vizinho com socorro que chega a tempo: a luta acontece com orcs e guardas reais, e a relação sobe 0,20.
9. Rixa: negociar com uma custa 0,05 com a outra; mediando as duas, a rixa acaba.
10. Ida e volta no save: lista de moradores com amizade; vila inimiga com bando a caminho; ultimato correndo; enviado no caminho; queixa em aberto com foro; rixa; bando a caminho de uma vila; vila arrasada.

Roteiro manual (20 min): levar a câmera a uma vila vizinha e ver gente nas ruas; mandar um presente; fundar um posto na área dela e responder ao enviado; esperar um pedido de socorro, mandar três guardas e assistir à luta lá.

## Fora

Paz depois da guerra, conquista ou anexação de vila (a vila inimiga só pode ser arrasada), vizinhos levando cativos, guerra de uma vila vizinha contra outra, casamento entre vilas, espionagem, vizinhos que fundam postos, vizinhos atacando uns aos outros, moradores vizinhos com necessidades e trabalho simulado, visitar a vila vizinha para usar as oficinas dela, embaixada como construção, mais de uma queixa por vila ao mesmo tempo.
