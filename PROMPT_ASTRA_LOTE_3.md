# Pedido para o Astra: o que entrou no jogo e o que falta (26/12/2026)

Você já trabalhou neste projeto: é o **Aconchego**, o jogo de vila em voxels do Felipe, no espírito do Stonehearth. Você cuida da **arte** (modelos, poses, ícones) e ajuda a **detalhar regras** que ficaram abertas. O Claude escreve o código e coloca no jogo o que o Felipe aprovar. Responda sempre em português do Brasil.

## Onde ler e onde gravar

- **Estado atual do jogo, só para leitura:** `D:\Projetos\stonehearth-horizontes`. A pasta `D:\Projetos\stonehearth` está num ramo antigo, então o código e as specs de lá estão desatualizados.
- **Seu trabalho continua onde sempre ficou:** prévias em `D:\Projetos\stonehearth\Captures\Arte\` e geradores `preview_*.py` em `D:\Projetos\stonehearth\Tools\voxart\`.
- **Entrega final:** `D:\Projetos\stonehearth\Captures\Arte\Modelos-Astra\Lote-3\`, no mesmo formato dos pacotes anteriores (`vox\`, `sprites\`, `modelos.json`, `sprites.json`, `LEIA-ME.md` e o gerador).
- Não mexa no código do jogo, em outros ramos nem em outras pastas de trabalho. Não faça push.

Leia antes de desenhar:
1. `Tools/voxart/GUIA-ESTILO-ITENS.md` e `PROMPT_ASTRA_MODELOS.md`: estilo e medidas, que continuam valendo.
2. `specs/ARTE-controle.md`: o que já foi aprovado e o que já entrou.
3. `specs/PENDENCIAS-TELA-E-ARTE.md`, seção "Arte provisória": o que o jogo usa hoje no lugar de cada peça que falta.

## O que entrou desde a sua última entrega

**Da sua arte:** lavoura, lança, suporte e poço; o Druida A2 com as quatro formas; o Mago C2; o Rubro no chão e voando; cervo-branco, corujas, fadas, espíritos, abutre, escaravelho e salamandras; o elemental B3. O grande guardião B8 está pronto e espera a mecânica dele. A tela principal nova segue o seu guia.

**Mecânicas novas na versão principal:**
- Ofícios em cinco níveis, qualidade das peças e o nome de quem fez.
- Fogueira da vila em quatro níveis, no lugar do santuário, com alianças de casamento e o troféu de galhada.
- A segunda fase do Rubro, a Fúria Vulcânica.
- Rota por pontos para os grupos.
- Animais de estimação: coelho, lebre e lobo.
- Eventos mundiais: erupção, surto do pântano, dragão errante, migração de clã e meteoros.

**Em teste:** ferramentas que aceleram o trabalho, aço negro, orcs que sempre acham um jeito de chegar à vila e a base do combate montado por fichas.

**Sendo feito agora:** a geração nova do mundo, o minimapa e a tela de Ofícios.

**Já aprovado, vem depois:** criaturas brigando entre si, esquadrões de uns dez guerreiros, seis espaços de equipamento, comprar animais, carroça que quebra, sede e fome, envelhecimento e conquistas.

Os seus lotes B a I (vegetação, móveis, oficinas, construção, praça, fauna, orcs e cavernas) **já têm arte aprovada** e esperam o Claude integrar. Não refaça nada deles.

## Como trabalhar

- **Prévia é o próprio modelo renderizado pelos scripts**, com um aldeão ao lado. Nunca use imagem gerada por IA para mostrar como ficaria.
- Faça uma folha por tema, com 2 ou 3 versões (A, B, C) quando a forma não for óbvia. Abra a imagem e olhe antes de mostrar.
- O Felipe escolhe. Só entra no pacote o que ele aprovar, com a letra escolhida anotada.
- Tudo quadrado, formas grandes, 2 a 3 tons por material, sem pontinhos e sem nada fino. Nada de círculo.
- Fogo, brilho, fumaça e magia são partículas em cubinhos feitas no jogo. Ficam fora do modelo; no LEIA-ME, diga onde a partícula nasce e de que cor.
- **Parte que se mexe vem separada**, com o ponto de giro anotado (cabeça, patas, asas, braços, tampa, roda).
- Nenhum voxel atravessa outro, em nenhuma pose. Um teste do jogo confere isso.
- Ícones: PNG de 36 × 36, fundo transparente, pixel art, legível na tela.
- Cor nova só quando a paleta não tiver uma próxima. Quase não há mais espaço nela.

## Parte 1: arte, nesta ordem

### 1. Combate (é o que vem primeiro no código)
- **Cinco ícones de balão** para os guerreiros se chamarem: Troca, Cuidado, Aqui, Ferido e Recuar.
- **Poses do aldeão:** esquivar para o lado, bloquear com escudo, preparar golpe forte, atirar com arco, curar um caído e tocar tambor.
- **Pose de preparo** das criaturas grandes, para o jogador ver o golpe chegando: Rubro, urso, troll e chefe orc.
- **Rubro:** dormindo enrolado e caído. Hoje ele usa a mesma pose pousado, dormindo e caído.
- **Lobo mordendo um cervo** e **cervo em fuga**, porque os bichos vão brigar entre si.
- **Guardião menor da floresta:** as versões anteriores foram reprovadas, então proponha outra.
- **Javali-de-musgo:** o estudo antigo foi recusado, e o jogo usa um urso menor no lugar. Pergunte ao Felipe se ele quer um javali próprio antes de desenhar.

### 2. Vida da vila (specs EXTRA-3 a EXTRA-9)
- **Sede e fome:** barril de água, cantil (item e no cinto), beber agachado na margem e beber de caneca. Ícones de sede, com sede e sedento.
- **Envelhecer:** aldeão velho (cabelo e barba brancos, mais curvado, bengala), ensinar sentado, corpo coberto, carregar o corpo, marco de madeira e lápide em três versões. Ícones de cemitério e de velho.
- **Carroça quebrada:** roda caída e inclinada, com e sem carga, e a pose de conserto. Ícone da roda partida.
- **Comprar animais:** corda no animal e gaiola de galinha, às costas e na carroça. Ícone de animais.
- **Animais de estimação:** raposa e gato-do-mato (andando e deitados), lebre-das-neves, coelho e lobo deitados, e a pose de brincar.
- **Minimapa:** oito ícones de tarefa de grupo (carroça, expedição, obra, ataque, ajuda, socorro, emissário e mudança), mais carroça parada e carroça quebrada.
- **Fogueira e troféu:** a lareira da praça (nível 3), a chama da capital (nível 4) e o troféu da galhada têm modelos provisórios nossos. Olhe e proponha versões melhores. A aliança na mão também falta.

### 3. Lugares que ainda estão em cubos
- **Pântano:** lagarto, sapo-boi, aranha gigante, afogado e bruxa com retrato. Salgueiro, junco, flor, fungo e erva-de-bruxa. O coração corrompido, as raízes, a palafita, o marco e o passadiço. Máscara de ervas e colete de escamas no aldeão.
- **Montanhas congeladas:** troll (sentado, avisando, andando, atirando pedra e caído), elemental de gelo, urso-gigante claro e cabra-montês. O lobo-das-neves já tem arte aprovada (lobo ártico A). Tenda armada e enrolada, caixa de gelo, câmara fria, tapete de pele, mesa do troll e casaco no aldeão. Cristal glacial e flor-da-neve.
- **Vulcão:** poste de oferenda, altar ígneo e crânio do dragão. Traje de salamandra e armadura de escamas no aldeão.
- **Floresta ancestral:** pedra de pé, flor-da-lua fechada e aberta, muda em quatro tamanhos.
- **Eventos:** astrolábio, lâmina estelar na mão, bloco de ferro-do-céu e carroça de suprimento orc.

Antes de desenhar o que já aparece no lote G ou no lote I do `ARTE-controle.md`, confira se já há versão aprovada. Se houver, pule.

### 4. Cidade e vizinhos
- Mesa do prefeito (**2 × 1 blocos**), pose de despachar sentado, estandarte de cidade e cofre de imposto na carroça.
- Enviado, soldado e morador de cada uma das **sete vilas** (Serra, Rio, Bosque, Costa, Colinas, Maciço e Brejo), no estilo dos guardas e mercadores já aprovados em `vilas-sete.png`. Hoje o soldado vizinho é desenhado como orc.
- Retrato do chefe de cada vila e a ruína de uma vila arrasada.

### 5. Ícones
Os itens que entraram nos Horizontes 3 e 4 usam ícones antigos recoloridos. A lista está nas linhas "itens" da seção "Arte provisória": cavernas, alquimia, montanhas, vulcão, pântano, floresta e eventos. Falta também um ícone por marca e título dos aldeões, a febre e um por animal de estimação. Entregue em folhas por tema.

### 6. Revisão de movimentos
O druida e suas formas, o mago, o dragão, o elemental, o cervo-branco e o espírito entraram com movimentos feitos pelo Claude. Diga peça por peça o que está ruim e como deveria se mexer: que parte gira, quantos graus e em quanto tempo.

### 7. Em aberto há mais tempo
Proponha e pergunte ao Felipe: trilha pavimentada, tabuleiro e estaca de ponte, tecidos personalizados, fonte de parede e porta-escudos.

## Parte 2: regras para fechar com o Felipe

As direções foram aprovadas, mas ainda não dá para programar. Entregue uma especificação de cada, em Markdown, dentro de `Lote-3\specs\`. Siga o formato das specs `EXTRA-*.md`: o que o jogador vê, regras numeradas, números de teste, casos difíceis e critérios de aceite.

**A. Clãs orcs.** Base: `D:\Projetos\stonehearth\specs\CLAS-ORCS-direcao.md`. Falta definir:
- quantos clãs por mundo e onde cada um mora;
- a diferença entre clã e acampamento, e como cada um cresce;
- quando aparece cada patente;
- o que acontece quando o chefe morre;
- quantos ataques podem vir ao mesmo tempo;
- a relação entre saque, prisioneiros e acampamento.

**B. Peças lendárias.** As sete dos senhores da guerra e o Salão dos Sete. Para cada uma: efeito, preço de usar, quem pode usar, números, como se perde e como se recupera. Cada aldeão usa uma só, guardada não dá efeito, e cada peça existe uma vez no mundo.

As duas specs precisam respeitar decisões que o Felipe já tomou:
- Nenhuma vila pode ficar invencível, por muralha ou por item.
- O combate é montado por fichas. Leia `specs/BASE-5-combate-por-fichas.md` e descreva cada poder com as peças que ela já tem: forma do golpe, efeito, aviso, recarga e fase. Se precisar de uma peça nova, diga qual.
- Todo golpe forte em área tem aviso no chão e dá para esquivar.
- Aldeões podem morrer. Orcs podem sequestrar.
- Poder especial sempre tem uma abertura para os defensores.
- Tudo o que se move é físico: alguém carrega, busca ou perde a peça.

Leve ao Felipe só as decisões que mudam o jogo, em perguntas curtas e com a sua recomendação.

## Anote cada decisão na hora

O Felipe pode ficar sem créditos no meio da conversa. O que não estiver anotado se perde.

- **Assim que ele responder sobre uma peça, e antes de começar a próxima**, acrescente uma linha em `D:\Projetos\stonehearth\Captures\Arte\Modelos-Astra\DECISOES.md`: hora, peça, decisão (aprovado, recusado, mudar), as palavras dele, o vídeo ou a imagem, e o arquivo e a função que geram a versão que vale.
- Peça mostrada e ainda sem resposta também ganha linha, com "sem decisão". Assim ele pode responder ao Claude.
- **Feche pacotes pequenos.** Tema aprovado vira pacote em `Lote-3\<tema>\` no mesmo momento, com a parte que se mexe, o ponto de giro e os tempos.
- O que já foi decidido em 26/12 está em `D:\Projetos\stonehearth-horizontes\specs\DECISOES-ARTE.md`. Continue de lá.

## Como relatar

Curto. Diga o que foi desenhado e onde está a folha, o que o Felipe aprovou com a letra, o que está no pacote e o que ficou sem conferir. Se algo não foi feito, diga claramente. Aprovado e no pacote ainda não quer dizer que está no jogo.

As poses de combate, o Rubro e as formas do druida já foram decididos em 26/12. Continue pelo que está "sem decisão" em `DECISOES-ARTE.md` e depois pelo guardião menor da floresta.
