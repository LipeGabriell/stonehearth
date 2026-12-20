# H1-3 · Atacar o acampamento

Depende de H1-1 e de BASE-2. Substitui "Expulsar orcs" e a expedição de resgate por relógio.

## Decisão

Quando ir, com quem, e o que fazer lá: queimar o depósito, soltar os cativos ou derrubar o totem. E quando recuar.

## Laço

O jogador vê o acampamento fraco (poucas tendas, patrulha fora, bando longe) → manda lutadores, que andam até lá → lutam com as mesmas regras da vila → escolhem um objetivo → voltam andando, com cativos e saque, ou recuam feridos.

## Estado hoje

`SendParty` (`Defense.cs:548`) marca os lutadores como ausentes (`Away`) por meio dia; `ReturnFromRescue` (`Defense.cs:601`) soma a força do grupo contra `CampStrength`. Vencer com `ClearCamp` marca `Cleared` e desliga ataques, patrulhas e emboscadas para sempre.

## Regras

### Mandar

Na ficha do acampamento: **Atacar**. Abre a escolha de quem vai (lista dos que lutam, com vida e arma; todos marcados por padrão) e do objetivo. Não pode enquanto houver invasor na vila.

Os escolhidos largam o que fazem, juntam-se no estandarte e andam em grupo até a abertura da paliçada. Fome e sono correm normalmente; quem está com fome ou sono abaixo de 25% não pode ser escolhido, e o motivo aparece ao lado do nome.

### Lutar

Mesmas regras de combate da vila (um alvo por combatente, linha de visão, altura). Defendem o acampamento: os guerreiros que estiverem lá e o chefe. Patrulha e batedor fora voltam correndo quando a luta começa (chegam depois).

### Objetivos

O grupo luta até não haver orc a 6 blocos do objetivo, e então um lutador trabalha nele. Trabalho interrompido se ele for atacado; recomeça de onde parou.

| Objetivo | Trabalho | Efeito |
| --- | --- | --- |
| Soltar cativos | 5 s na jaula | Os cativos saem e andam para casa junto do grupo. |
| Recuperar o saque | Cada lutador livre pega 1 pilha do depósito | Levam para a vila. O Suprimento cai 10 por pilha. |
| Queimar o depósito | 10 s | Suprimento −50. O saque que estiver dentro queima junto. |
| Derrubar o totem | 30 s; só com o chefe morto ou fora | O acampamento acaba (abaixo). |
| Retomar o estandarte (só se ele estiver lá, H1-4) | 5 s; pode com o chefe vivo | Quem pega o carrega para casa; se cair, o estandarte fica no chão. |

O objetivo pode ser trocado a qualquer momento na ficha, e há **Recuar**.

### Recuar

Por ordem do jogador, ou sozinho quando metade do grupo estiver caída ou abaixo do limite de recuo de cada um (o de hoje, que depende da Coragem, `VillagerJobs.cs:777`). Os orcs perseguem por 20 blocos. Quem ficou caído no acampamento e não foi carregado vira cativo na jaula. Um lutador de pé carrega um caído.

### Acampamento destruído

- Os orcs que sobraram fogem para a borda do mapa e somem. Bando e patrulha que estavam fora, também.
- O saque que restava no depósito fica no chão para ser buscado. Os cativos saem.
- As estruturas ficam como ruína (não são removidas); o totem cai.
- Depois de 12 a 18 dias, outro bando se instala em outro ponto (mesma regra de escolha do lugar, a pelo menos 40 blocos do anterior), com 3 guerreiros, Suprimento 40, Alerta 20, e um chefe novo. A região fica sem ameaça orc nesse intervalo.

Sai: `Away.Rescue`, `Away.ClearCamp`, `CampStrength`, `ClearanceStrength`, `OrcCamp.Cleared` como estado permanente, e os botões "Expulsar orcs" e "Resgatar".

## Perto e longe

O grupo vai e volta como grupo em viagem (BASE-2). A luta acontece na área viva do acampamento (âncora de BASE-1). Cativos soltos e quem carrega saque ou um caído viajam no mesmo grupo.

## Save

Quem está no grupo, objetivo atual, progresso do trabalho em cada estrutura, estado de cada um (indo, lutando, trabalhando, carregando, recuando), quem carrega quem e o quê. Depois da destruição: ruína, saque no chão, e a hora em que o novo bando chega.

## Tela

Ficha do acampamento (mockup de H1-1) ganha: botão Atacar; com grupo fora, a lista do grupo com vida, o objetivo com barra de progresso, e os botões de trocar objetivo e Recuar. Motivos de bloqueio visíveis: "invasores na vila", "ninguém em condição de lutar", "totem: o chefe está no acampamento".

Avisos no log: grupo chegou, objetivo cumprido, alguém caiu, recuo, acampamento destruído, e "outro bando de orcs foi visto na região" quando o novo chega.

## Bordas

- Sem caminho até o acampamento: o botão Atacar fica bloqueado com "sem caminho".
- Bando orc volta da vila durante o ataque: entra na luta pelo lado de fora.
- Vila é atacada enquanto o grupo está fora: aviso normal; o jogador decide recuar ou não.
- Todos do grupo caem: todos viram cativos. Vale o prazo de resgate normal.
- Salvar no meio da luta: carrega com cada um onde estava e o progresso do objetivo.
- Cativo solto morre no caminho de volta: é um morador morto como qualquer outro.

## Arte

Depósito em chamas e queimado, totem caído, jaula aberta, aldeão carregando outro. Provisório: fogo em cubos que o jogo já tem e as estruturas de H1-1 sem a peça.

## Aceite

1. Três guardas contra um acampamento com 2 guerreiros presentes soltam os cativos, que chegam à vila andando.
2. O totem não pode ser derrubado com o chefe vivo no acampamento; pode com ele morto.
3. Queimar o depósito tira 50 de Suprimento e destrói o saque dentro; recuperar tira 10 por pilha e a pilha chega ao estoque da vila.
4. Grupo fraco recua sozinho; quem fica caído aparece na jaula.
5. Destruído o acampamento, não há bando nem patrulha por pelo menos 12 dias, e depois existe um acampamento novo em outro lugar.
6. Ida e volta no save: no caminho, na luta, trabalhando no totem, recuando, e no intervalo sem acampamento.

Roteiro manual: defender um ataque matando três, esperar a patrulha sair de manhã, atacar com quatro lutadores, soltar um cativo, tentar o totem com o chefe vivo (bloqueado), matar o chefe, derrubar o totem, buscar o saque.

## Fora

Cerco com máquinas contra o acampamento, aliados vizinhos no ataque, negociar com os orcs além do pedágio.
