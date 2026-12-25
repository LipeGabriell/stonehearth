# EXTRA-3 · Revisão do animal de estimação

Hoje o mascote é um coelho que aparece por um botão, segue o dono saltando e só dá um pensamento pequeno. A revisão tem de deixá-lo físico e com algum peso, sem virar um sistema grande.

Origem: comentário do Felipe ("inclusive rever a mecânica de pet… bem tosco"), registrado em PENDENCIAS ("Pedido à parte") e em LACUNAS (F-008). Ele não disse o que achou tosco, então a spec propõe **três direções** e recomenda uma, sem escolher por ele. **Spec para ler e aprovar: nada disto está implementado.**

## Para o Felipe decidir

A spec detalha a primeira opção de cada pergunta.

1. **Que direção?** (a) **Companheiro**: um vínculo de um aldeão, com humor, uma pequena ajuda, cuidado e luto. (b) **Animal útil**: cão e gato com uma função cada. (c) **Mínimo**: só enfeite da casa, sem mágica e sem salto.
2. **Quem adota?** (a) Qualquer adulto, indo até um coelho selvagem com comida na mão. (b) Só o Caçador, como domar o lobo.
3. **O mascote pode morrer?** (a) Sim, se um lobo, urso, orc, o dragão ou a lava o pegar. Fome não mata: ele vai embora. (b) Não: assustado, ele foge e volta no dia seguinte.
4. **Morto o dono, com quem o mascote fica?** (a) Com o parceiro; senão, com um filho; senão, ele espera 3 dias e volta ao mato. (b) Volta ao mato na hora.
5. **Bichos:** (a) só o coelho agora (o modelo já existe), com outros depois e com a arte aprovada por você. (b) Coelho e mais um já nesta spec (gato ou raposa), com arte nova.
6. **A política "Mascote" do Caçador (soltar, mascote, carne) sai?** (a) Sai: o coelho do laço é solto ou vira carne. (b) Fica, mas o caçador leva o coelho a pé até quem você escolher.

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

## As três direções

| | (a) Companheiro, recomendada | (b) Animal útil | (c) Mínimo |
| --- | --- | --- | --- |
| Em uma linha | Vínculo de um aldeão: se adota indo até o bicho, se cuida, brinca, consola, pode se perder | Cão e gato da casa, cada um com uma função | Coelho manso da casa, só enfeite com um pensamento |
| Como vem | Um adulto vai até um coelho selvagem com 1 comida e o leva para casa | Filhote comprado ao mascate de vila de pastores ou lavradores, levado a pé até a casa | Um coelho selvagem que acha comida perto de uma casa com horta passa a morar ali sozinho |
| O que dá | Brincar no lazer (+6, meio dia); dormir com ele ao lado (+10% de sono); consolo no luto | Cão: acorda e avisa a 24 blocos de orc ou lobo e acompanha o Caçador (+20% de caça). Gato: −50% de estrago nas pilhas de comida a até 8 blocos | +3 a quem mora na casa enquanto ele está nela |
| Cuidado | 1 comida vegetal a cada 2 dias, levada pelo dono; sem comer 3 dias, vai embora | Cão: 1 carne por dia. Gato: caça sozinho | Nenhum |
| Risco | Pode morrer (pergunta 3); "Perdemos um animal querido" | Cão pode morrer lutando ou avisando | Foge do perigo, não morre |
| Corpo | Reaproveita o `WildAnimal` domado do lobo de guarda: caminho, degrau de 2, vida | O mesmo, com dois bichos novos | O mesmo `WildAnimal`, sem dono pessoa |
| Custo | **M** | **G**: dois animais, arte nova, IA de aviso e de caça, e conflito com o lobo de guarda, `Spoilage`, Caçador | **P** |
| O que conserta | 1 a 6 | 1, 2, 3, 6; o 5 em parte (o cão é da casa) | 1, 2, 5, 6. Deixa o 3 e o 4 de propósito |
| Contra | Mais uma necessidade a cuidar, embora pequena | Repete o lobo de guarda e o vigia; EXTRA-1 deixou cão e gato de celeiro de fora | Continua "só enfeite"; talvez seja o que ele achou tosco |

Recomendação: **(a)**. Conserta tudo da lista, usa o corpo do lobo de guarda e a família de H3-4, e não cria função que concorra com o vigia, o lobo ou o Caçador. A (c) é a saída barata, se o incômodo for só a mágica e o salto. A (b) só vale se ele quiser que o mascote "sirva para algo".

## A proposta (direção a)

### Corpo e dono

1. O `Pet` de hoje sai. O mascote passa a ser um `WildAnimal` de tipo `Rabbit` com `Tamed`, `KeeperId` (o dono) e `Name`, marcado como mascote (`Companion`). Anda pelo mesmo movimento da fauna, com caminho e degrau de 2, e não salta nunca.
2. Cada adulto tem no máximo 1 mascote. Criança não adota, mas brinca com o dos pais (regra 9).
3. O mascote é do **assentamento do dono** (BASE-3) e fica nele. Quando o dono vai a outro assentamento por ordem (`Lives.MoveByOrder`), o mascote vai junto no grupo de viagem, como membro (BASE-2 já aceita qualquer entidade que ande). Em missão (expedição, ataque, carroça, emissário), ele **fica em casa**, junto da cama do dono.

### Adotar (pergunta 2, opção a)

4. Na ficha de um coelho selvagem, o botão **Adotar** lista os adultos livres do assentamento mais perto, com os sem mascote primeiro. Na ficha do aldeão, o botão vira **Adotar um coelho**, que escolhe o coelho visto mais perto.
5. O aldeão pega **1 comida vegetal** no estoque (fruta, legume ou grão: a mais barata que houver), anda até o coelho e oferece. São 10 s por tentativa, com 50% de chance, até 3 tentativas (`PetRules`). A comida só é gasta no acerto. Depois de 3 falhas, o coelho foge, a comida volta ao estoque e a ordem acaba, com o motivo. No acerto, o coelho fica manso, ganha nome e segue o dono até em casa. A contagem da região cai em 1 (`Fauna.Take`).
6. O nome sai de uma lista própria de 30, sem repetir enquanto houver nome livre na vila. O jogador pode trocá-lo na ficha.
7. A política "Mascote" do Caçador sai (pergunta 6, opção a): o laço só solta ou dá carne.

### Viver junto

8. **Segue** o dono a 1,5 bloco dentro do assentamento. Quando o dono trabalha, o mascote espera a até 6 blocos da oficina ou da obra. À noite, deita **ao lado da cama** do dono, na célula livre mais perto.
9. **Brincar:** entra como opção de lazer (`TryLeisure`). O dono, ou um filho dele, vai até o mascote e brinca por 20 s, com uma pose nova. Dá "Brincou com o mascote", **+6 por meio dia** (sobe dos +4 de hoje e deixa de valer só por estar perto).
10. **Dormir junto:** com o mascote deitado a até 2 blocos da cama, o sono do dono recupera 10% mais rápido. É a única ajuda, e é pequena.
11. **Consolo:** com o mascote no mesmo assentamento, "Luto na família" e o pensamento do amigo morto (H3-4) duram 1 dia menos para o dono.

### Cuidar

12. O mascote come **1 comida vegetal a cada 2 dias**. O dono a leva do estoque do assentamento no caminho da própria refeição: é a tarefa de alimentar o lobo de guarda, com outro item. Sem comida no estoque, a ficha mostra "com fome" e o motivo.
13. Depois de 3 dias sem comer, ele **vai embora**: anda até a borda do assentamento, volta a ser coelho selvagem, e o dono ganha "Perdemos um animal querido" (−8, 3 dias).
14. **Perigo** (pergunta 3, opção a): o mascote tem vida de coelho e é alvo como animal de cercado para lobo, urso, orc e dragão, e se queima na lava. Com ameaça a até 12 blocos, ele foge para a casa do dono ou para trás dele. Morto, o dono ganha "Perdemos um animal querido" e o diário avisa com o nome.

### O dono que falta (pergunta 4, opção a)

15. Morto ou levado o dono, o mascote passa ao **parceiro**. Sem parceiro, vai ao **filho** mais velho que ainda não tem mascote. Sem nenhum dos dois, fica 3 dias junto da cama vazia e depois vai embora (regra 13, sem pensamento).
16. Dono levado pelos orcs e resgatado em 3 dias: o mascote espera e volta para ele.
17. **Soltar:** botão na ficha do mascote. O dono o leva até a borda do assentamento, e o mascote volta a ser selvagem, sem pensamento.

## Números (`PetRules`, tabela nova; todos de teste)

| Nome | Valor | O que é |
| --- | --- | --- |
| `PerAdult` | 1 | Mascotes por adulto |
| `AdoptTrySeconds` | 10 | Duração de cada tentativa de adotar |
| `AdoptChance` | 0,5 | Chance de cada tentativa |
| `AdoptTries` | 3 | Tentativas antes de o coelho fugir |
| `FollowGap` | 1,5 blocos | Distância em que ele segue o dono |
| `WorkWait` | 6 blocos | Distância da oficina ou da obra em que ele espera |
| `PlaySeconds` | 20 | Duração da brincadeira |
| `PlayMood` | +6 por 0,5 dia | Pensamento "Brincou com o mascote" (hoje +4) |
| `SleepNear`, `SleepBonus` | 2 blocos, +10% | Sono com o mascote ao lado da cama |
| `MourningCut` | 1 dia | Encurtamento do luto e do amigo morto |
| `EatEveryDays` | 2 | Intervalo entre as refeições do mascote |
| `LeaveAfterDays` | 3 | Dias sem comer, ou sem dono, até ir embora |
| `FleeReach` | 12 blocos | Distância da ameaça que o faz fugir |
| `Health` | vida do coelho de `FaunaRules` | Sem número novo |
| `LostMood` | `HerdRules.LostAnimalMood` (−8, 3 dias) | Pensamento já existente |
| `Names` | 30 | Nomes na lista |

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

Por mascote: o que o `WildAnimal` domado já salva (posição, vida, nome, `KeeperId`), mais a marca de mascote, os dias sem comer, os dias sem dono e o estado. Por aldeão, nada novo: a tarefa de adotar vai como tarefa. Sai o `PetDto` e a política do caçador sai do DTO. Saves antigos são descartáveis (README, regra 5).

## O que NÃO entra

- Cão, gato e qualquer bicho além do coelho nesta spec (pergunta 5). Arte nova só depois da aprovação dele.
- Mascote com função de trabalho (caça, vigia, estoque): é a direção (b).
- Cria de mascote, idade, velhice, doença do mascote e mascote em viagem de missão.
- Mascote da vila sem dono, como a direção (c).
- Mais de um mascote por aldeão, troca de mascote entre aldeões por ordem e mascote de criança.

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

Roteiro manual (10 min): achar um coelho, mandar adotar e ver o aldeão buscar a comida e ir até ele. Acompanhar o dono pela encosta, vê-lo brincar no lazer e ver o mascote deitar ao lado da cama. Deixar acabar a comida vegetal e ver o aviso de fome.

## Dependências

- EXTRA-1 D (corpo e regras do lobo de guarda: `WildAnimal` domado, comida levada, espera sem tratador): no jogo.
- H3-4 (parceiro, filhos, luto) e BASE-3 (assentamento do dono): no jogo.
- BASE-2 (o mascote como membro do grupo na mudança): no jogo. O campo `Follows` de EXTRA-1 não está ligado, e ligar o mascote na mudança é a mesma obra.
- Arte, a aprovar antes: pose de brincar (aldeão agachado e coelho pulando, sem atravessar), coelho deitado ao lado da cama e o ícone do mascote na ficha (pixel art, quadrado). Até lá, o coelho e as poses de hoje, como provisórios.
- Telas: `Lobo-A` e `ficha-vida` como modelo. Sem rodada nova.
