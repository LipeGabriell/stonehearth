# H1-5 · Predadores com ecologia

Independente das outras quatro.

## Decisão

Quanto caçar perto de casa, onde pôr o pasto, e se vale acabar com a matilha.

## Laço

A matilha come as presas do território dela → se o jogador caça demais ali, ela fica faminta, uiva e vem ao pasto → o jogador cerca e guarda o rebanho, deixa de caçar ali, ou vai à toca e acaba com a matilha, o que dá um intervalo de paz.

## Estado hoje

`WildFauna.cs`: cervos e coelhos têm população por região (`Fauna.cs`), com teto. Lobos e urso ficam fora disso: há sempre até 2 lobos e 1 urso no mundo, repostos em segundos a 65–110 blocos do estandarte (linhas 392–425). Lobo ataca rebanho sem proteção depois de 10 s no cercado (`AtPen`); cerca e portão barram animal selvagem. Lobo domado pelo pastor existe e não muda aqui.

## Regras (`FaunaRules`, tabela nova)

### Matilha e toca

| | Valor |
| --- | --- |
| Matilhas por mundo | Pequeno 1, Médio 2, Grande 3 |
| Toca | Um ponto em mata, a 60 blocos ou mais do estandarte e 50 ou mais de outra toca e do acampamento orc. Marcada no terreno (uma cova com ossos). |
| Tamanho | Começa com 3 lobos, teto 5 |
| Território | 45 blocos em volta da toca |
| Crescimento | +1 lobo a cada 3 dias, se houver 4 ou mais presas no território |
| Fome | A matilha come 1 presa por dia das regiões do território (`Fauna.Take`). Um dia sem conseguir: fica faminta. Comeu: deixa de estar. Animal de rebanho morto pela matilha conta como a refeição do dia: deixa de estar faminta e os dias sem comer zeram. |

Os lobos que o jogador vê são a matilha: nascem da toca, andam juntos pelo território, voltam à toca à noite se não estiverem famintos. Lobo morto sai da conta. Sai a reposição automática.

### Matilha faminta

- Em toda noite faminta, uma vez por noite: uivo (som, se houver livre no pacote; e uma linha no log com a direção).
- Sai do território atrás de um alvo a até 90 blocos da toca, nesta ordem: (a) o animal de rebanho fora de cercado fechado mais perto; (b) senão, o morador sozinho (ninguém da vila a até 8 blocos) mais perto, a mais de 20 blocos do estandarte; (c) senão, nada: fica no território. Cercado fechado não é alvo: os lobos nem vão até ele.
- Ataca o rebanho fora de cercado fechado (regra de hoje) e o morador sozinho.
- Rastros (a mesma marca de H1-2) perto do pasto visitado, na manhã seguinte.
- Volta ao território ao amanhecer.

### Acabar com a matilha

Matilha com zero lobos: a toca fica vazia. Outra matilha ocupa uma toca (a mesma ou outro ponto válido) depois de 10 a 15 dias, com 3 lobos.

### Urso

| | Valor |
| --- | --- |
| Ursos por mundo | Pequeno e Médio 1, Grande 2 |
| Toca | Em serra ou na mata mais fechada, a 80 blocos ou mais do estandarte |
| Território | 30 blocos; nunca sai dele |
| Comportamento | Ataca quem chega a 5 blocos (regra de hoje); não vai atrás de rebanho |
| Morto | Outro urso ocupa a toca depois de 15 a 20 dias |

### Cervos que migram

A cada 3 dias, cada região com mais da metade do teto de cervos manda 1 ou 2 para uma região vizinha que tenha menos. Região zerada pela caça só se recupera por migração. O nascimento dentro da região continua como hoje, mas só com 2 ou mais animais.

## Perto e longe

A conta da matilha (lobos, fome, dias) roda sempre. Os lobos em si só existem como entidade com a área da toca ou do alvo carregada; fora disso, a matilha come e cresce só no número. Ataque de matilha faminta a rebanho em área não carregada não acontece (o rebanho só existe carregado).

## Save

Por toca: posição, espécie, quantos, faminta ou não, dias sem comer, hora do próximo crescimento, hora em que uma nova matilha ou urso chega. Lobos e ursos soltos continuam salvos como hoje, agora com a toca a que pertencem.

## Tela

Sem tela nova. A ficha de animal selvagem que já existe mostra, para lobo, "matilha de N" e "faminta" quando for o caso. A toca descoberta por um aldeão ganha marcador no mapa.

## Bordas

- Toca cai em coluna não carregada: escolhida pelo gerador de terreno sem precisar de voxel carregado; a marca no chão é posta quando a área carrega.
- Jogador constrói em cima da toca: a matilha muda para o ponto válido mais perto na próxima noite.
- Lobo domado pelo pastor sai da conta da matilha.
- Matilha faminta sem rebanho nem morador ao alcance: fica no território; a cada 3 noites famintas seguidas assim, perde 1 lobo, até sobrarem 2 (nunca menos).
- Patrulha orc caça no mesmo território: disputa as mesmas presas (H1-2 usa `Fauna.Take`).

## Arte

Toca de lobo (cova com ossos), toca de urso. Provisório: blocos de pedra e terra.

## Aceite

1. Matar todos os lobos de uma matilha deixa o mundo sem lobos daquela toca por pelo menos 10 dias.
2. Com as presas do território zeradas, a matilha fica faminta no dia seguinte e posta o uivo; com presas, não.
3. Matilha faminta mata animal de rebanho em cercado aberto e não entra em cercado fechado.
4. O urso não sai de 30 blocos da toca.
5. Região zerada de cervos recebe cervos de vizinha cheia em até 6 dias.
6. Ida e volta no save: matilha faminta fora do território, toca vazia esperando matilha nova.

Roteiro manual: caçar todos os cervos e coelhos perto da toca, ouvir o uivo à noite, achar rastros no pasto, fechar a cerca, e depois ir à toca com três guardas.

## Fora

Natureza selvagem como número de região (desmate reduzindo presas), cotas de caça por espécie, laços como objeto físico, lobo de guarda com fome e ferida. Ficam para a especificação de fauna do horizonte seguinte.
