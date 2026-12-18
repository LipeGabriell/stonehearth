# H4-7 · Eventos mundiais

A última do Horizonte 4: cada evento usa uma região ou um sistema já especificado. Depende de BASE-2 e BASE-4, e, por evento: erupção, de H4-6; surto de corrupção, de H4-4; dragão errante, de H4-6; migração orc, de H1-1, H1-2, H2-3 e H3-2; meteoros, só da base. Evento cuja dependência não existe fica fora do sorteio.

## Decisão

Como reagir quando o mundo muda sem pedir licença. Cada evento dá aviso com dias de antecedência, muda o terreno ou quem mora nele, e deixa algo depois: um perigo novo, um recurso novo, ou os dois. O jogador escolhe entre se proteger, tirar proveito, ou as duas coisas pela metade.

## Laço

Sinais aparecem no mundo → o jogador é avisado do que vem e de quando → prepara (muro de pedra, canal, estoque, balistas, grupo pronto) → o evento acontece, no mundo, à vista → o que ele deixou fica: campo de basalto, mancha maior, acampamento novo, cratera com minério.

## Estado hoje

Nada parecido. Há seis encontros de uma vez só (`Encounters.cs`) e o clima (`Weather.cs`). Nenhum muda o mundo.

## Regras gerais (`WorldEventRules`)

### Quando

- **Não começam cedo.** O primeiro evento só pode vir depois que a capital é Cidade, ou depois do dia 60, o que vier primeiro.
- **Um por vez.** Entre o fim de um e o começo do aviso do próximo: de 25 a 40 dias (Desafiador: de 18 a 28).
- **Sorteio** entre os eventos possíveis naquele momento, sem repetir o último.
- **Pacífica:** só chuva de meteoros.
- O relógio de eventos não corre com a vila sob ataque nem durante outro evento.

### Três fases

| Fase | Duração | O que é |
| --- | --- | --- |
| **Sinais** | 3 dias (2 na Desafiador) | Coisas visíveis no mundo, um aviso com pausa que diz o que vem e em quantos dias, e uma linha fixa no HUD. |
| **O evento** | Conforme o evento | Acontece no mundo, com as regras dos sistemas que usa. |
| **O que ficou** | Para sempre, ou por um prazo dito | A mudança no terreno, nas criaturas ou nos vizinhos. |

### Astrolábio

Peça nova (2 × 2, a céu aberto): Engenheiro, 3 barras de ferro-do-céu e 4 tijolos de pedra. Só existe depois da primeira chuva de meteoros. Com um na capital:

- os sinais de qualquer evento chegam 2 dias antes;
- a previsão do tempo passa a mostrar 3 dias em vez de 1 (a nevasca e o começo da seca aparecem antes).

## Os eventos

### 1. Erupção

Pede: vulcão (H4-6). Pode acontecer com ou sem dragão.

**Sinais.** A terra treme (a tela balança de leve uma vez por hora de jogo; quem está a até 400 blocos do vulcão tem "A terra tremeu", −3). As fumarolas soltam jato duas vezes mais vezes. Fumaça escura sobe da cratera, visível de longe. O dragão, se vive, ganha 20 de Ira.

**O evento, 2 dias.**

- De 2 a 4 **bocas** se abrem nas encostas, em lados sorteados. Cada uma repõe lava forte por 2 dias. A lava desce pelos vales, pela simulação de H4-6, e chega a 250–400 blocos da base antes de esfriar.
- **Cinza** cai num raio de 700 blocos do vulcão: uma cobertura de cinza sobre o chão e os telhados (bloco de cobertura, como a neve). Sob cinza: a lavoura cresce pela metade por 5 dias; quem está ao relento tem "Cinza no ar" (−3); o céu escurece.
- Elementais de fogo: até 6 vivos em vez de 3, e saem também das bocas novas.
- O dragão, se vive, fica irado (Ira 60 no mínimo) no primeiro dia.

**O que ficou.**

- Campos de **basalto** por onde a lava passou; a floresta no caminho queimou.
- As bocas se fecham e viram **bocas adormecidas**, que o Mago de Fogo pode chamar.
- De 3 a 6 **veios novos** nas encostas refeitas: ferro negro, obsidiana, e 1 ou 2 de **cristal ígneo**. É a única forma de o cristal ígneo voltar a existir.
- A cinza some em 10 dias; canteiro que ficou sob cinza dá a colheita seguinte 25% mais rápido.

**Como o jogador responde.** Tirar gente e rebanho do caminho; muro e canal de pedra para desviar a lava; levar água para barrá-la com obsidiana; o Mago esfria um raio de 4 por vez; colher lavoura antes da cinza.

### 2. Surto de corrupção

Pede: pântano (H4-4). Tem duas formas, conforme o coração esteja vivo ou não.

**Com o coração vivo.**

- *Sinais:* a neblina do pântano escurece; a mancha pulsa (a borda avança e recua 2 blocos por dia); fogo-fátuo some; a bruxa manda recado, por um morador da vila vizinha mais perto ou direto se o jogador já a visitou.
- *O evento, 6 dias:* a mancha cresce 4 blocos de raio por dia e **passa do teto**, até 150 blocos além do pântano. Afogados saem da mancha à noite, até 60 blocos além da borda. A água dos rios que nascem ou passam na mancha fica **contaminada rio abaixo** por até 500 blocos: regar com ela mata o canteiro, e não se pesca nela. Marcos de contenção continuam valendo.
- *Parar antes:* cortar uma raiz durante o surto o encerra na hora.
- *O que ficou:* a mancha recua 2 por dia até o teto normal. O que ela converteu fora do pântano volta a ser são, mas as árvores que perderam as folhas ficam secas (madeira morta: cortar dá tora, e não rebrota).

**Com o coração morto.**

- *Sinais:* num lugar do anel do meio (BASE-4), a pelo menos 300 blocos do berço, a grama escurece num círculo de 6 blocos. Pode ser perto de uma vila vizinha.
- *O evento:* nasce uma **semente da corrupção**: um coração pequeno, sem raízes, com mancha de raio 15 que cresce 1 por dia até 60.
- *Acabar com ela:* 60 s de machado no núcleo, com afogados se levantando se houver água por perto. Não precisa de raízes.
- *Se ninguém mexe por 15 dias:* cria três raízes e vira um coração inteiro, com tudo de H4-4, inclusive os ingredientes. É a forma de a corrupção, e o que ela dá, voltarem a um mundo que a perdeu.
- Uma vila vizinha a até 200 blocos da semente pede ajuda (H3-2): acabar com a semente vale +0,20 de relação.

### 3. Dragão errante

Pede: vulcão (H4-6), com ou sem dragão.

**Sinais.** Bandos de aves voam no mesmo rumo por dois dias (figurantes, altos). As presas somem das regiões do caminho. Os vizinhos do caminho mandam recado.

**O evento, 4 dias.** Um segundo dragão entra por uma borda do mundo e o atravessa por um caminho com 3 pousos, um por noite, em pontos altos.

- A até 250 blocos do caminho: caça como o dragão do vulcão (presa selvagem primeiro; depois, rebanho em cercado sem teto de pedra), uma vez por dia.
- Não queima nada, a menos que seja ferido: ferido, dá as 3 passagens de sopro no assentamento ou grupo que o feriu e segue viagem.
- Vida e ataque como os do dragão do vulcão. Com 25% de vida, foge do mundo.
- No pouso, de noite, dorme: é quando pode ser atacado no chão.

**Se o vulcão tem dragão:** os dois se enfrentam no ar sobre o vulcão no terceiro dia (cena à vista; nenhum morre). O errante vai embora no quarto. O do vulcão fica com 50 de Ira por 5 dias.

**Se o vulcão está vazio** (o dragão foi vencido ou fugiu): o errante **fica com o ninho**. Passa a ser o dragão do vulcão, com tesouro novo e menor (15 barras de ouro, 2 joias, 1 relíquia, 2 cristais ígneos, 1 núcleo ígneo), e o território volta a valer: orcs e lobos saem de lá.

**O que ficou.** As presas das regiões do caminho ficam a metade por 10 dias; as matilhas de lá ficam famintas mais cedo (H1-5). Morto, deixa escamas como o outro.

### 4. Migração orc

Pede: H1-1 e H1-2.

**Sinais.** Batedores orcs aparecem em lugares onde nunca andaram; rastros (H1-2) numa borda do mundo; a vila vizinha mais perto daquela borda manda recado.

**O evento.** Um **clã** entra por uma borda: de 12 a 16 guerreiros e 2 carroças de suprimento, viajando juntos (BASE-2), devagar (passo de carroça), por 2 a 4 dias, até um lugar no anel do meio onde vão se instalar.

- Não ataca quem não está no caminho. Grupo ou posto do jogador a até 40 blocos do caminho é atacado de passagem.
- Não entra no território do dragão: contorna.
- **Pode ser interceptado.** É um encontro grande (BASE-2). Vencido, as carroças ficam com a carga: 60 de comida, 20 barras de ferro e o que mais o clã trazia. Disperso (metade morta), o resto foge para a borda e o evento acaba sem acampamento novo.
- **Chegando:** ergue um segundo acampamento, com tudo de H1-1 (Guerreiros, Suprimento, Alerta próprios), começando com os guerreiros que chegaram.

**O que ficou.**

- **Dois acampamentos** no mundo (o limite passa de um para dois). Cada um manda patrulhas, bandos de estrada e ataques por conta própria. O ataque à vila do jogador vem do que tiver mais Alerta; os dois não atacam juntos.
- O novo ataca as vilas vizinhas ao alcance dele (H3-2).
- Com dois acampamentos, destruir um não faz outro bando se instalar (a regra de 12 a 18 dias de H1-3 só vale com zero acampamentos).
- As vilas ao alcance do novo acampamento, com relação cordial ou melhor, propõem **pacto de defesa**: é a aliança de H3-2, oferecida com relação 0,5 em vez de 0,8, enquanto o acampamento existir.

### 5. Chuva de meteoros

Não pede nada.

**Sinais.** Estrelas cadentes no céu por três noites, mais a cada noite.

**O evento, uma noite.** De 3 a 6 meteoros caem (Pequeno 3, Médio 4 ou 5, Grande 5 ou 6), espalhados pelo mundo, nunca a menos de 80 blocos de um assentamento do jogador ou de uma vila. O risco é visto no céu da direção da queda, de qualquer lugar.

Cada queda:

- abre uma **cratera** de raio 4 a 6 e fundura 3, e queima a madeira num raio de 4 (pela regra de H4-6);
- deixa no fundo um nódulo de **ferro-do-céu** (bloco novo, de 6 a 12 blocos) e, em 1 de cada 2 crateras, um **estilhaço estelar**;
- aparece no mapa como "queda vista", com a região e não o ponto: é preciso ir achar.

**A corrida.** Os outros também viram.

- O acampamento orc mais perto manda um bando de 3 à cratera mais próxima dele em 2 dias; chegando primeiro, leva o minério (Suprimento +20) e a cratera fica vazia.
- A vila vizinha mais perto de cada cratera manda um grupo (mercador e guardas) em 3 dias; chegando primeiro, leva o que houver e ganha prosperidade.
- Cratera dentro da área de interesse de uma vila: minerar lá gera queixa de terra (H3-2).
- Se o jogador chega com o outro lá: com orcs, é encontro; com vizinhos, o jogador escolhe na hora entre ceder (relação +0,05), dividir (metade para cada, sem efeito) ou tomar (relação −0,20).

**O que ficou.** As crateras ficam no terreno. O ferro-do-céu não renasce; só outra chuva traz mais.

**O que o ferro-do-céu abre.**

| Coisa | Como | Para quê |
| --- | --- | --- |
| Barra de ferro-do-céu | Ferreiro, fornalha, 2 minérios e 1 carvão | — |
| **Astrolábio** | Acima | Aviso mais cedo e previsão de 3 dias |
| **Lâmina estelar** | Ferreiro, 3 barras | Espada do Guarda: ataque 6,5 (a de aço negro, 5,5). Não se gasta. |
| **Estilhaço estelar** | Achado | Vale por um núcleo ígneo no catalisador do Mago de Fogo (H4-6): é o caminho para o Mago sem enfrentar o dragão. Ou vende por 300 moedas. |

## Perto e longe

O relógio de eventos e as fases são números do mundo. O que anda (clã, dragão errante, bandos e grupos da corrida) usa BASE-2: grupos em viagem, sem terreno carregado, que viram encontro perto de gente do jogador. A lava da erupção só é simulada em área carregada; nas colunas não carregadas o resultado é aplicado ao carregar, por uma conta simples (lava desce pelo vale mais fundo a partir da boca, até a distância do evento), para o campo de basalto estar lá quando o jogador chegar. Cinza e mancha são raios, aplicados ao carregar.

## Save

Relógio de eventos, último evento, evento em curso e a fase, com tudo que ele tem: bocas abertas e até quando, raio de cinza e prazo; estado do surto e a semente da corrupção (lugar, raio, dias); o dragão errante (caminho, pouso, vida) e se ficou com o ninho; o clã em viagem (gente, carroças, caminho) e o segundo acampamento; crateras (lugar, o que resta, quem está a caminho). Astrolábio é uma peça.

## Tela (mockup antes do código)

- **Aviso de sinais**, com pausa: o nome do evento, em quantos dias, e onde.
- **Linha de evento no HUD:** fase e contagem; clique abre a ficha.
- **Ficha do evento:** o que está acontecendo, o que já mudou, e o que o jogador pode fazer, sem frase de enfeite.
- **Mapa** (H3-5): caminho previsto do clã e do dragão errante depois de vistos; raio de cinza; bocas; mancha em surto; regiões de queda.
- **Painel de gargalos:** "Lava a N blocos de [lugar]", "Cinza sobre a lavoura por N dias", "A mancha chega a [lugar] em N dias".

## Bordas

- Evento sorteado cuja região o jogador nunca descobriu: acontece do mesmo jeito; os sinais visíveis de longe (fumaça, aves, estrelas) e o recado dos vizinhos valem como aviso, mas o aviso com pausa só diz o que os moradores viram.
- Erupção com um posto na encosta: o posto recebe o aviso; a lava segue a simulação, sem poupar ninguém.
- Clã em viagem e dragão errante no mesmo lugar: não acontece (um evento por vez).
- Clã migrando com dois acampamentos já no mundo: o evento não é sorteado.
- Semente da corrupção dentro da floresta ancestral: o Favor cai 2 por dia enquanto ela viver, e acabar com ela dá +30.
- Meteoro que cairia em água: cai, e a cratera vira lagoa; o minério fica no fundo.
- Salvar durante qualquer fase: retoma no mesmo ponto, com os mesmos sorteios.
- Jogo em dificuldade Pacífica: a corrida aos meteoros acontece só com vizinhos, sem orcs.

## Arte

Erupção: coluna de fumaça em blocos, vista de longe; bocas; cobertura de cinza; céu escurecido; tremor de tela. Surto: mancha que pulsa; madeira morta; semente da corrupção (coração pequeno). Dragão errante: o modelo do dragão com outra cor; bandos de aves; a luta no ar (uma animação dos dois em círculo, com sopros). Migração: carroça orc de suprimento; orcs em coluna. Meteoros: risco no céu em cubinhos, clarão, cratera, bloco de ferro-do-céu (escuro, com pontos claros), estilhaço. Peças: astrolábio. Item: lâmina estelar. Prévia em imagem antes.

## Aceite

1. Nenhum evento começa antes de a capital ser Cidade ou do dia 60; nunca há dois ao mesmo tempo; o intervalo fica entre 25 e 40 dias.
2. Todo evento passa por sinais (3 dias), evento e o que ficou; o aviso diz o quê e quando. Com astrolábio, os sinais vêm 2 dias antes.
3. Erupção: de 2 a 4 bocas; a lava desce pelo vale e esfria entre 250 e 400 blocos; madeira no caminho queima e pedra não; cinza num raio de 700 corta o crescimento pela metade por 5 dias; depois há de 3 a 6 veios novos, com cristal ígneo.
4. Uma área que estava descarregada durante a erupção, ao ser carregada, já tem o campo de basalto.
5. Surto com coração vivo: a mancha passa do teto, afogados saem até 60 blocos, e a água rio abaixo mata um canteiro regado com ela; cortar uma raiz encerra o surto.
6. Surto com coração morto: nasce a semente; cortada em 60 s, some; deixada 15 dias, vira coração com três raízes.
7. Dragão errante com o ninho vazio: fica com o ninho, e as patrulhas orcs saem do território.
8. Dragão errante com o ninho ocupado: vai embora no quarto dia e o do vulcão fica com 50 de Ira.
9. Migração: o clã viaja de 2 a 4 dias; interceptado e disperso, não há acampamento novo e as carroças ficam com a carga; não interceptado, há dois acampamentos, e nunca três.
10. Meteoros: caem de 3 a 6, nenhum a menos de 80 blocos de um assentamento; cada cratera tem ferro-do-céu; um bando orc chega à mais próxima em 2 dias se ninguém for.
11. O estilhaço estelar serve no lugar do núcleo ígneo no catalisador.
12. Na Pacífica só há chuva de meteoros.
13. Ida e volta no save, no meio de cada um dos cinco eventos e em cada fase.

Roteiro manual (30 min, com o painel de desenvolvedor forçando o evento): erupção com um posto na encosta, desviando a lava com um canal de pedra; chuva de meteoros, correndo contra um bando orc a uma cratera; migração, interceptando o clã com guardas, milícia e duas balistas levadas pelo Engenheiro.

## Fora

Eventos encadeados em história com fim, fim do mundo ou derrota por evento, terremoto que derruba construção, enchente e tsunami, praga de gafanhotos, eclipse, inverno sem fim, mais de dois acampamentos orcs, dois dragões instalados, eventos pedidos pelo jogador (ritual para chamar meteoro), calendário fixo de eventos.
