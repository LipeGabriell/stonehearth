# EXTRA-3 · Revisão do animal de estimação

Hoje o mascote é um coelho que aparece por um botão, segue o dono saltando e só dá um pensamento pequeno. A revisão tem de deixá-lo físico e com algum peso, sem virar um sistema grande.

Origem: comentário do Felipe ("inclusive rever a mecânica de pet… bem tosco"), registrado em PENDENCIAS ("Pedido à parte") e em LACUNAS (F-008). **Aprovada em 22/12 e implementada** (ramo `worktree-agent-a5821e41d0d1395c7`, commits "EXTRA-3:").

## Decidido em 22/12

1. **Direção (a) Companheiro.** Mas "ser só coelho é chato e tosco", e outros bichos virão com o Astra: o sistema **não é "o coelho"**. É uma **tabela de espécies** (`PetRules.Species`, uma `PetSpecies` por linha): de que bicho selvagem vem, o que come e a cada quanto, passo e distância do dono, o que dá ao dono (brincar, sono, luto), tentativas e chance de adotar, quem pode adotar, quantos por dono, se foge, se é presa do lobo, se luta, se vai à caça, se come da presa, e a chave da arte. Espécie nova = uma linha nova + a arte; nenhum `if (coelho)` no código.
2. **Quem adota: qualquer adulto** (indo até o bicho com a comida na mão).
3. **O mascote pode morrer** (lobo, urso, javali, orc, dragão, lava). A fome não mata: ele vai embora.
4. **Morto o dono:** passa ao parceiro, senão ao filho mais velho sem mascote, senão espera 3 dias e volta ao mato.
5. **Bichos:** só os que têm arte hoje ficam ligados (coelho, lebre-das-neves e o lobo do Caçador); os outros ficam na tabela, desligados, esperando a arte do Astra (raposa, gato-do-mato).
6. **A política "Mascote" do Caçador sai** (o laço solta ou dá carne). Regra nova: **o lobo como mascote é só do Caçador, até 3 lobos.** É a linha "lobo" da tabela (quem adota = Caçador Experiente, 3 por dono), adotado pelo caminho de domar que já existe (`TaskKind.Tame`, 1 carne na mão, o lobo manso enquanto a carne está perto). O lobo de guarda do pasto (EXTRA-1 D) continua igual: são dois papéis do mesmo bicho domado (`WildAnimal.Pet` 0 = guarda, 3 = mascote do Caçador).
7. **O lobo do Caçador vai junto na caça** ("depois vemos os números"): os lobos-mascote do Caçador o acompanham quando ele sai a caçar (a pé, sem salto), ficam junto dele e voltam com ele; fora da caça são mascotes como os outros. Cada lobo junto dele (a até 8 blocos, até 3) dá **+2 blocos de alcance do arco e −10% no tempo de mira** (VALORES DE TESTE; a ficha do lobo e a do Caçador mostram o bônus). Na presa que revida (lobo selvagem) ele luta pela regra do lobo domado (`GuardWolves.Fight`) e pode se ferir e morrer. Come carne a cada dia, levada pelo Caçador, ou da presa que o Caçador abateu (cada lobo que não comeu tira 1 carne dela).

## O que existe hoje (lido no código em 22/12)

- **Dados** (`Pets.cs`): `Pet` é um componente à parte, com nome, `OwnerId`, posição, rumo e passo. Não tem vida, fome, idade nem sexo. É só coelho: o modelo é `Wildlife.DrawRabbit`, em `ColonyRenderSystem.DrawPets`. O nome sai de uma lista fixa de 10 ("Pipoca", "Algodão"…), escolhida por hash do id do dono, então dois donos podem ter mascotes com o mesmo nome.
- **Como se ganha:**
  - Pelo botão **"Adotar um coelho"** na ficha do aldeão (`GameUI.Ficha.cs`, ~L904). `Pets.Adopt` tira 1 da contagem de coelhos da região (`Fauna.Take`) e cria o coelho **no mesmo instante, ao lado do aldeão**. Ninguém anda, ninguém pega, e não custa nada.
  - Pela política do Caçador **"Mascote"** (Cidade › Regras; `TrapperRules`, `CatchPolicy.Pet`). Quando o laço pega um coelho (`VillagerJobs.DoCheckSnares`), `Pets.GiveCaught` o entrega ao **primeiro aldeão da consulta** que ainda não tem mascote. O coelho nasce no ponto do caçador e corre até o dono. Com todos já servidos, ele volta para a contagem da região.
- **O que faz** (`Pets.Follow`, `PetSystem`):
  - Trota até um ponto 1,7 bloco atrás do dono, a 2,6 blocos/s, em linha reta e sem busca de caminho. Só entra numa célula livre com chão no **mesmo nível**, então não sobe nem desce degrau. Travado e a mais de 12 blocos, ou a mais de 40 blocos do dono, **salta para junto dele**. No relevo Natural, de degraus de 2, isso acontece o tempo todo.
  - Nunca fica a menos de 0,9 do dono.
  - À noite fica atrás do dono deitado. O comentário fala em "ao lado da cama", mas a regra é a mesma do dia.
- **O que dá:** um pensamento só, "Brincou com o mascote", de **+4 por meio dia** (`Thoughts.cs`; humor = 0,5 + Σ/100, então +0,04). Vale quando o dono dorme ou está em lazer a até 3 blocos dele (`VillagerSystem`, ~L440). Não há brincadeira de verdade: nenhuma tarefa nem pose.
- **O que não acontece:** não come, não adoece, não leva golpe, não foge de nada. Lobo, orc, dragão, lava e frio o ignoram. Não entra em `Bonds` nem em família. Quando o dono viaja ou vai a um posto, o mascote salta atrás dele a cada 40 blocos. Ele não conhece o assentamento (BASE-3).
- **Morte do dono:** `Lives.OnDeath` não mexe no mascote. O coelho fica com um `OwnerId` que não existe mais, vai para o estandarte e passa a ser "Mascote da vila" (`GameUI.Pen.cs`) para sempre. Ninguém pode adotá-lo, e outro aldeão que adote ganha um coelho novo. `REVISAO_DE_MECANICAS.md` já apontava o "pet órfão".
- **Interface:** na ficha do aldeão, um chip com o nome e uma dica, ou o botão de adotar. Clicar no coelho abre a ficha de animal do cercado com "Mascote de X". Na Cidade, os três botões do caçador.
- **Save** (`GameSave.cs` `PetDto`): nome, dono, posição e a política do caçador.
- **Teste:** `VillagerTests.APet_FollowsItsOwner_NeverIntoThem_AndCheersThemAtRest` e o teste da política do caçador.

**Ao lado, e que serve de base:**
- **Lobo de guarda** (EXTRA-1 D, `GuardWolves.cs`, `WildFauna.cs`): `WildAnimal` com `Tamed`, `KeeperId`, `Name` e amizade. Tem corpo, vida, recuo ferido e morte. Come 1 carne por dia levada pelo tratador e vai embora depois de 3 dias sem comer. Sem tratador, espera 3 dias. Domá-lo é uma tarefa física (`TaskKind.Tame`, `WolfTraining`).
- **Rebanho** (`Herd.cs`, `Animals.cs`): amizade com o tratador e nome a partir de 0,8. Os pensamentos "Levaram um animal querido" (−5) e "Perdemos um animal querido" (−8, 3 dias) já existem.
- **Coelho selvagem:** é um `WildAnimal` de tipo `Rabbit`, desenhado e andando, e também entra na contagem por região (`Fauna.cs`).
- **Vínculos e família** (H3-4, `Bonds.cs`, `Families.cs`, `Lives.cs`): parceiro, filhos e órfão acolhido.
- **Lazer** (`VillagerJobs.TryLeisure`): fogueira, música, conversa.

O que provavelmente pesou no "tosco" (para conferir com ele): (1) nasce por botão, do nada; (2) salta pelo mapa e não sobe degrau; (3) não faz nada que se veja; (4) é imortal e não precisa de nada; (5) o órfão fica parado no estandarte; (6) o caçador escolhe o dono "pela lista".

## Direções não escolhidas

Ficaram de fora em 22/12: **(b) Animal útil** (cão e gato com uma função cada: o cão avisa e acompanha o Caçador, o gato protege as pilhas de comida; custo G, repetia o lobo de guarda e o vigia) e **(c) Mínimo** (coelho manso da casa, só enfeite com +3 a quem mora nela, sem dono, sem perigo). Da (b) sobrou uma ideia, por decisão dele: o lobo do Caçador que vai junto na caça (decisão 7).

## A proposta (direção a, implementada)

### Corpo e dono

1. O `Pet` de hoje sai. O mascote passa a ser um `WildAnimal` domado (`Tamed`, `KeeperId` = o dono) com `Pet` = a espécie da tabela e `PetName` (o nome). Anda pelo mesmo movimento da fauna (`WildMovementJob`), com caminho (`PatrolStep`, achado por `Nav.FindPath` quando o dono está a mais de 3 blocos) e degrau de 2, e não salta nunca.
2. Cada adulto tem no máximo o "por dono" da espécie (1; o lobo do Caçador, 3; quem tem lobo não tem coelho). Criança não adota, mas brinca com o dos pais (regra 9).
3. O mascote é do **assentamento do dono** (BASE-3) e fica nele. Quando o dono vai a outro assentamento por ordem (mandado a um posto, chamado de volta ou fundador), o mascote anda até onde o dono pegou a estrada e **vai junto**: sai do mundo com ele (`WildAnimal.Aboard`) e volta ao mundo atrás dele quando ele sai da estrada, como o próprio aldeão. Em missão (expedição, ataque, reforço ou retomada de posto, carroça, emissário, socorro), ele **fica em casa**, junto da cama do dono (sem cama, onde estava). Mascote a mais de 96 blocos do dono e sem caminho a pé até ele por 30 s vai sozinho pela estrada e chega no tempo de andar a distância (`RoadUntil`). Na estrada ele não passa fome.

### Adotar (pergunta 2, opção a)

4. Na ficha de um bicho selvagem que tem linha ligada na tabela, o botão **Adotar** escolhe quem pode (sem mascote primeiro, depois o mais perto). Na ficha do aldeão, um botão **Adotar [espécie]** por espécie que ele pode adotar e que está à vista (a até 40 blocos), com o custo ou o motivo do bloqueio.
5. O aldeão pega **1 comida da espécie** no estoque (vegetal: fruta, legume ou grão, a mais barata; o lobo: carne), anda até o bicho e oferece; com a comida perto, o bicho fica manso e não foge (a "isca" do domar). Cada tentativa leva o tempo da espécie com a chance dela (coelho: 10 s, 50%, até 3). A comida só é gasta no acerto. Depois das falhas, o bicho foge, a comida volta ao estoque e a ordem acaba, com o motivo no diário. No acerto, o bicho fica manso, ganha nome e segue o dono. A contagem da região cai em 1 (`Fauna.Take`).
6. O nome sai de uma lista própria de 30, sem repetir enquanto houver nome livre na vila. (Trocar o nome na ficha fica para a ficha inteira.)
7. A política "Mascote" do Caçador sai (pergunta 6, opção a): o laço só solta ou dá carne.

### Viver junto

8. **Segue** o dono a 1,5 bloco dentro do assentamento. Quando o dono trabalha, o mascote espera a até 6 blocos da oficina ou da obra. À noite, deita **ao lado da cama** do dono, na célula livre mais perto.
9. **Brincar:** entra como opção de lazer (`TryLeisure`). O dono, ou um filho dele, vai até o mascote e brinca por 20 s, com uma pose nova. Dá "Brincou com o mascote", **+6 por meio dia** (sobe dos +4 de hoje e deixa de valer só por estar perto).
10. **Dormir junto:** com o mascote deitado a até 2 blocos da cama, o sono do dono recupera 10% mais rápido. É a única ajuda, e é pequena.
11. **Consolo:** com o mascote no mesmo assentamento, "Luto na família" e o pensamento do amigo morto (H3-4) duram 1 dia menos para o dono.

### Cuidar

12. O mascote come **1 comida vegetal a cada 2 dias**. O dono a leva do estoque do assentamento no caminho da própria refeição: é a tarefa de alimentar o lobo de guarda, com outro item. Sem comida no estoque, a ficha mostra "com fome" e o motivo.
13. Depois de 3 dias sem comer, ele **vai embora**: anda até a borda do assentamento, volta a ser coelho selvagem, e o dono ganha "Perdemos um animal querido" (−8, 3 dias).
14. **Perigo**: o mascote tem a vida do bicho de que veio. O que é presa (coelho) é alvo do lobo selvagem como bicho de cercado (vai ao grupo de rebanho do `WildMovementJob`); lobo, urso, javali, orc e dragão a até o golpe deles o ferem, e a lava o queima. Com ameaça a até 12 blocos, o que foge foge para trás do dono (ou para a cama dele). O lobo do Caçador não foge: luta pela regra do lobo domado. Morto, o dono ganha "Perdemos um animal querido" e o diário avisa com o nome.

### O dono que falta (pergunta 4, opção a)

15. Morto ou levado o dono, o mascote passa ao **parceiro**. Sem parceiro, vai ao **filho** mais velho que ainda não tem mascote. Sem nenhum dos dois, fica 3 dias junto da cama vazia e depois vai embora (regra 13, sem pensamento). Dono morto na estrada, com o mascote fora do mundo: o herdeiro que está na mesma viagem o leva; o que está longe o recebe quando ele chega, no tempo de andar até lá; sem herdeiro, ele volta ao mato onde o dono caiu e conta naquela região.
16. Dono levado pelos orcs e resgatado em 3 dias: o mascote espera e volta para ele.
17. **Soltar:** botão na ficha do mascote. O mascote volta a ser selvagem ali e anda para longe da vila, sem pensamento (o dono não o leva até a borda: simplificação).

## Números (`PetRules`, tabela nova; todos de teste)

**A tabela de espécies** (`PetRules.Species`; uma linha por espécie, a linha N é o `PetSpeciesId` N):

| Espécie | Ligada | Vem de | Come | Passo, distância | Brincar, sono, luto | Adotar (s, chance, tentativas) | Quem, por dono | Foge, presa, luta, caça, come da presa | Arte |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| coelho | sim | `Rabbit` normal | vegetal a cada 2 dias | 2,6 b/s, 1,5 | +6, +10%, −1 dia | 10, 0,5, 3 | qualquer adulto, 1 | sim, sim, não, não, não | `rabbit` |
| lebre-das-neves | sim | `Rabbit` `Snow` (maciço) | vegetal a cada 2 dias | 2,8, 1,5 | +6, +10%, −1 | 10, 0,4, 3 | qualquer adulto, 1 | sim, sim, não, não, não | `rabbit` (provisória, como no mato) |
| lobo | sim | `Wolf` (qualquer variante) | carne a cada 1 dia | 3, 2 | +6, +10%, −1 | 6, 1, 1 (o domar) | Caçador Experiente, 3 | não, não, sim, sim, sim | `wolf` |
| raposa | **não** (espera arte e bicho do Astra) | (WildAnimalKind novo) | carne a cada 2 dias | 3, 1,5 | +6, +10%, −1 | 10, 0,35, 3 | qualquer adulto, 1 | sim, sim, não, não, não | `fox` |
| gato-do-mato | **não** (idem) | (WildAnimalKind novo) | carne a cada 2 dias | 2,8, 1,5 | +6, +10%, −1 | 10, 0,3, 3 | qualquer adulto, 1 | sim, sim, não, não, não | `wildcat` |

**Os números comuns:**

| Nome | Valor | O que é |
| --- | --- | --- |
| `WorkWait` | 6 blocos | Dono trabalhando parado: o mascote espera a até 6 dele |
| `PlaySeconds`, `PlayGap` | 20 s, 2 blocos | A brincadeira, sentado a 2 blocos dele |
| `PlayMood` | +6 por 0,5 dia | "Brincou com o mascote" (era +4 só por estar perto) |
| `SleepNear` | 2 blocos | Deitado a até 2 do dono na cama: o bônus de sono da espécie |
| `LeaveAfterDays` | 3 | Dias com fome, ou sem dono (ou com ele preso), até ir embora |
| `FleeReach` | 12 blocos | Ameaça que faz fugir |
| `GiveUpSeconds` | 30 s | O adotante que não alcança o bicho desiste |
| `AdoptSight` | 40 blocos | Até onde se procura o bicho a adotar |
| `BoardReach` | 4 blocos | Junto de onde o dono pegou a estrada: vai na viagem |
| `RoadBeyond`, `ApartSeconds`, `RoadDetour` | 96 blocos, 30 s, ×1,3 | Longe do dono e sem caminho a pé: vai sozinho pela estrada |
| `FarFollow`, `RunFactor`, `FleeFactor` | 4 blocos, ×1,5, ×1,6 | Longe do dono corre; fugindo, mais |
| `Defense` | 0,5 | Defesa do mascote (a do lobo) |
| `HealPerDay` | 15% | Ferida que sara por dia |
| `ThinkEvery` | 1 s | A conta de cada mascote (estado, perigo, caminho) |
| `HuntReachPerWolf` | +2 blocos | Alcance do arco por lobo junto do Caçador (VALOR DE TESTE) |
| `HuntAimCutPerWolf` | −10% | Tempo de mira por lobo (VALOR DE TESTE; mira 0,8 s) |
| `HuntWolvesMost`, `HuntWolfNear` | 3, 8 blocos | Até 3 lobos contam; "junto" é a até 8 |
| `HuntCharge` | 6 blocos | O lobo vai à presa que revida a até 6 dele |
| `Names` | 30 | Nomes na lista |
| Vida | a do bicho de que veio | Sem número novo |
| Perda | `HerdRules.LostAnimalMood` (−8, 3 dias) | Pensamento já existente |

## O que o jogador vê e faz

Componentes do guia, sem tela nova:

- **Ficha do mascote:** a ficha contextual de animal, no padrão `Lobo-A` (escolhido em 20/12) e na família "Mundo, animais e oficinas". Mostra nome (editável), dono com rosto clicável, estado em uma palavra (segue, espera, dorme, brinca, com fome, fugindo), dias até comer, a barra de vida e o botão Soltar.
- **Ficha do aldeão** (Vida, junto da família, padrão `ficha-vida`): o rosto do mascote, clicável. O efeito (+6 ao brincar, +10% de sono) aparece no tooltip do pensamento e do sono, como os outros.
- **Adotar:** botão na ficha do coelho selvagem e na do aldeão. Mostra o custo ("1 legume") ou o motivo de bloqueio ("já tem mascote", "sem comida vegetal", "nenhum coelho à vista").
- **Diário:** adotou, foi embora, morreu, mudou de dono.
- **Gargalos** (H3-5): "[nome] com fome", junto de "[lobo] com fome" de EXTRA-1.
- A aba Regras da Cidade perde o botão "Mascote" do Caçador.

## Casos de borda

- **Coelho inalcançável** (outro lado do rio, em cima de paredão): a ordem não começa, com "sem caminho até o coelho". Coelho que foge para longe no meio da ordem: o aldeão desiste depois de 30 s sem alcançá-lo, e a comida volta ao estoque.
- **Coelho em área não carregada:** não se adota. Só o coelho desenhado tem ficha.
- **Dono atacado no meio:** dono em luta deixa o mascote fugir (regra 14). Dono caído: o mascote fica a 1,5 bloco dele, e foge se houver ameaça.
- **Dono em viagem ou em posto:** pela regra 3. Mascote de quem está em missão não come pelo dono: quem o alimenta é o parceiro, se houver; senão a conta de 3 dias corre. A ficha mostra "dono fora · 2 dias".
- **Ordem cancelada:** cancelar a adoção devolve a comida ao estoque e o coelho continua selvagem.
- **Save no meio:** salva com a adoção em qualquer tentativa (a comida vai na mão), o mascote fugindo, a espera de 3 dias sem dono e a viagem de mudança. Ao carregar, tudo continua do mesmo ponto.
- **Lava, frio, nevasca** (H4-6, H4-3): a lava queima o mascote como queima qualquer bicho. O frio não pesa nele.
- **Druida** (H4-5): "Acalmar fera" não age sobre mascote, que não é fera.
- **Cem aldeões** (meta de otimização): até 100 mascotes no movimento da fauna, que é Burst. A espera, a brincadeira e a comida são contas por mascote a cada segundo, não a cada quadro.

## Save

Por mascote: o `WildAnimal` inteiro vai na lista da fauna (posição, vida, `KeeperId`, `FedDay`, `KeeperlessDays`), com os campos novos `Pet` (a espécie), `PetName`, `PetState`, `AdoptBy` e `AdoptTry` (a adoção em andamento e a tentativa, no bicho), `PlayBy` e `Aboard` (na estrada com o dono). Por aldeão, nada novo: a comida na mão já vai no save, e a tarefa refaz-se ao carregar (a tentativa continua da que estava). Sai o `PetDto`; a política do caçador perde o valor "Mascote" (`CatchPolicy` = Soltar, Carne). Saves antigos são descartáveis (README, regra 5).

## O que NÃO entra

- Bicho sem arte hoje (raposa, gato-do-mato: linhas desligadas na tabela). Arte nova só com o Astra e a aprovação dele.
- Mascote com função de trabalho (vigia, estoque): é a direção (b). A exceção decidida: o lobo do Caçador vai junto na caça.
- Cria de mascote, idade, velhice, doença do mascote e mascote em viagem de missão.
- Mascote da vila sem dono, como a direção (c).
- Mais de um mascote por aldeão (fora os até 3 lobos do Caçador), troca de mascote entre aldeões por ordem e mascote de criança (a criança herda, não adota).
- Trocar o nome do mascote na ficha, o aviso de fome nos Gargalos e o rosto do mascote na ficha (ficam para a ficha inteira, outro lote).

## Critérios de aceite

1. O botão de adotar não cria coelho: o aldeão pega 1 comida vegetal no estoque, anda até o coelho, e só no acerto existe mascote. A contagem da região cai em 1.
2. Com 3 falhas, o coelho foge, não há mascote e a comida volta ao estoque.
3. O mascote segue o dono por um degrau de 2 e por 60 blocos de relevo Natural sem nenhum salto de posição maior que um passo num quadro.
4. À noite, o mascote deita a até 2 blocos da cama do dono, e o sono do dono recupera 10% mais rápido do que sem ele.
5. Um aldeão em lazer com mascote brinca 20 s e ganha +6 por meio dia. Estar só perto não dá pensamento.
6. Sem comida vegetal por 3 dias, o mascote vai embora, volta a ser selvagem, e o dono ganha −8 por 3 dias.
7. Um lobo selvagem a 12 blocos faz o mascote fugir. Atacado, ele perde vida e pode morrer, e o dono ganha "Perdemos um animal querido".
8. Morto o dono, o mascote passa ao parceiro. Sem parceiro, ao filho mais velho sem mascote. Sem os dois, vai embora em 3 dias. Nunca fica "Mascote da vila".
9. O dono que vai a um posto por ordem leva o mascote no grupo de viagem. O dono em expedição o deixa em casa.
10. A política do Caçador não tem mais "Mascote", e o laço nunca cria mascote.
11. Dois mascotes na vila nunca têm o mesmo nome enquanto houver nome livre.
12. Ida e volta no save: adoção na segunda tentativa; mascote fugindo; mascote sem dono no segundo dia; mascote na mudança para um posto.
13. Com 100 aldeões e 100 mascotes, o mascote custa menos de 0,3 ms por quadro em média.
14. (decisão 7) Os lobos do Caçador seguem-no à caça e voltam com ele; cada lobo junto soma o bônus, até 3; sem lobo, a caça é a de antes; o lobo na caça se fere e pode morrer; salvo no meio da caçada, os lobos voltam no estado em que estavam.

Roteiro manual (10 min): achar um coelho, mandar adotar e ver o aldeão buscar a comida e ir até ele. Acompanhar o dono pela encosta, vê-lo brincar no lazer e ver o mascote deitar ao lado da cama. Deixar acabar a comida vegetal e ver o aviso de fome.

## Dependências

- EXTRA-1 D (corpo e regras do lobo de guarda: `WildAnimal` domado, comida levada, espera sem tratador): no jogo.
- H3-4 (parceiro, filhos, luto) e BASE-3 (assentamento do dono): no jogo.
- BASE-2 (a mudança): no jogo. O mascote não entra no grupo de viagem (`Travel*` é de outro ramo): sai do mundo com o dono quando ele entra na estrada e volta atrás dele (`WildAnimal.Aboard`). O campo `Follows` de EXTRA-1 continua sem uso.
- Arte, a aprovar antes: pose de brincar (aldeão agachado e coelho pulando, sem atravessar), coelho deitado ao lado da cama e o ícone do mascote na ficha (pixel art, quadrado). Até lá, o coelho e as poses de hoje, como provisórios.
- Telas: `Lobo-A` e `ficha-vida` como modelo. Sem rodada nova.
