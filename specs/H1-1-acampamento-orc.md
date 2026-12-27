# H1-1 · Acampamento orc como lugar

## Decisão

Quando conter e quando atacar. O jogador passa a ver de onde vem a ameaça, quanta gente ela tem e o que a faz crescer ou minguar.

## Laço

O acampamento junta guerreiros e suprimento → reúne um bando, que sai dele andando e é visto no caminho → o que morre na vila não volta para lá, e o que é roubado vai para lá → defender bem deixa o acampamento fraco e abre a janela para atacá-lo (H1-3).

## Estado hoje

- `OrcCamp` (`Defense.cs:30`) fica na entidade da colônia: posição, próximo ataque por calendário, contador de ataques. Um por mundo, a até 74 blocos do estandarte (desde 26/12, a uns 170 no mundo de verdade: `OrcCampReach.cs`) (`Schedule`, `Defense.cs:727`).
- No terreno é uma pedra e 8 postes de tora (`MaintainCampAndPatrols`, `Defense.cs:870`).
- Os atacantes nascem a 10–36 blocos do estandarte (`SpawnRaid`, `Defense.cs:822`). Quem foge some na borda.
- Cativos ficam numa lista com prazo; o saque some.

## Regras

O acampamento continua único e continua na entidade da colônia. Ganha três números e estruturas físicas.

### Números (`CampRules`, tabela nova)

| Número | Começa | Sobe | Cai |
| --- | --- | --- | --- |
| Guerreiros | 4 | +1 a cada 2 dias se Suprimento ≥ 50, até 8. Cada novo custa 10 de Suprimento. | −1 por orc morto, em qualquer lugar. |
| Suprimento (0–100) | 60 | +6 por caça trazida (H1-2). +10 por pilha roubada que chega ao acampamento. | −20 quando um bando sai. −50 se o depósito é queimado (H1-3). |
| Alerta (0–100) | 40 | +15 por dia (Desafiador: +20), dividido por `TownStances.RaidSpacing`. +5 patrulha vê morador. +10 obra, estrada ou posto a até 40 blocos do acampamento, uma vez por obra. +8 por orc morto. | −50 quando um bando sai. −30 por pedágio pago. |

O chefe é um orc à parte, não conta nos guerreiros. Se morrer, um guerreiro vira chefe depois de 6 dias (Guerreiros −1).

### Estruturas

Entidades próprias (`CampStructure { Kind, Cell, Health }`), que ocupam célula, são desenhadas com modelo e podem ser alvo em H1-3. Postas uma vez, quando a área carrega, em volta do centro:

| Estrutura | Quantas | Função |
| --- | --- | --- |
| Totem | 1, no centro | Derrubá-lo destrói o acampamento (H1-3). |
| Fogueira | 1 | Onde os orcs ficam à noite. Fumaça visível de longe. |
| Tenda | 1 para cada 2 guerreiros (2 a 4) | Mostra o tamanho do bando: tenda some quando o número cai, aparece quando sobe. |
| Depósito | 1 | Guarda o Suprimento e o saque. Mostra pilhas conforme o Suprimento (vazio, meio, cheio). |
| Jaula | 1 | Onde os cativos ficam de fato. |

Os orcs que não estão em patrulha nem em bando ficam no acampamento: de dia espalhados entre as tendas, à noite em volta da fogueira.

### O bando sai do acampamento

1. Com Alerta ≥ 75, Guerreiros ≥ 3 e Suprimento ≥ 20, o acampamento reúne um bando. Tamanho: o de hoje (`Combat.Strength`), limitado a Guerreiros − 2 (dois ficam de guarda). O chefe vai a cada terceiro ataque, como hoje, se estiver vivo.
2. Reunião: os escolhidos ficam junto ao totem pelo tempo de aviso de hoje (`Combat.WarningHours`, 6 h, mais com vigia). O aviso ao jogador (`RaidWarning`) nasce aqui, com o mesmo texto.
3. Partida: saem do acampamento em grupo de viagem (BASE-2) até a vila; dentro da área viva da vila andam pelo caminho normal de invasor (`Barred`). Alerta −50, Suprimento −20.
4. Na vila, tudo como hoje (portão, arrombar, saquear, sequestrar, tomar o estandarte).
5. Volta: quem foge ou termina o saque anda de volta até o acampamento e entra nele. O que carrega vira Suprimento (+10 por pilha) e fica guardado como saque no depósito, item por item. Cativo vai para a jaula; o prazo de resgate de hoje continua valendo a partir da chegada.
6. Orc morto no caminho ou na vila: Guerreiros −1. O que carregava cai no chão.

Sai: o calendário (`NextRaid`, `Combat.DaysBetween`, `Provoked`) e o nascimento perto do estandarte (`SpawnRaid` com raio de 10 a 36 blocos).

## Perto e longe

Usa BASE-1 e BASE-2 (implementar antes).

- O acampamento tem uma âncora de carga de raio 2 (BASE-1): fica vivo e só é desenhado com a câmera perto.
- O bando vai à vila e volta como grupo em viagem (BASE-2), sem carregar o terreno do caminho. Aparece andando ao entrar na área viva da vila e some ao sair dela.
- No caminho pode cruzar um grupo da vila ou uma carroça e virar encontro (BASE-2).
- Sem rota a pé do acampamento à vila: o planejador de BASE-2 é tentado com o perfil de invasor, que pode abrir passagem (`BreakIn`) em até 6 blocos de terra ou madeira. Se ainda assim não houver rota, o acampamento não reúne bando e isso é registrado no log de desenvolvimento; no mapa padrão isso não deve acontecer, e se acontecer a especificação fica "em fatia".

## Save

Guerreiros, Suprimento, Alerta, chefe vivo e quando o próximo assume, vida e posição de cada estrutura, saque guardado (item e quantidade), cativos na jaula, e o bando em qualquer fase (reunindo, indo, na vila, voltando), com o que cada orc carrega.

## Tela

Clicar no acampamento (ou em qualquer estrutura dele) abre a ficha. Mockup antes, em 2 ou 3 versões. Conteúdo:

- Guerreiros: número exato só se um aldeão viu o acampamento no último dia (`Sight`); senão, "cerca de N", o último número visto.
- Suprimento em três faixas (escasso < 30, justo, farto ≥ 70) e Alerta em três (calmo < 50, atento, reunindo ≥ 75).
- Cativos na jaula, pelo nome.
- Botões de H1-3 e o pedágio de hoje.

Avisos no log: "Os orcs estão se reunindo" (início da reunião), "O bando saiu do acampamento", e os de hoje na chegada.

## Bordas

- Jogador constrói em cima do acampamento antes de ele aparecer: o centro procura o ponto livre mais perto (até 12 blocos), como hoje.
- Todos os guerreiros mortos e chefe vivo: o chefe fica no acampamento, não ataca, e os guerreiros voltam a subir pela regra normal.
- Salvar com o bando no caminho: carrega e continua andando de onde estava.
- Pedágio pago com o bando já reunido: o bando se desfaz e volta às tendas; Suprimento não é gasto.

## Arte

Decidido pelo Felipe em 19/12, vendo os modelos: **o acampamento não tem borda**. Sai a paliçada de estacas; totem, fogueira, tendas, depósito e jaula bastam para dizer onde ele é. A fogueira não leva chama no modelo: o fogo é das partículas em voxel, à noite.

Modelos do totem, tenda, fogueira com fumaça em cubos, depósito em três enchimentos, jaula (aberta e fechada). Provisório: blocos de tora e pedra.

## Aceite

Testes de regra:

1. Sem o jogador fazer nada, o primeiro bando se reúne entre o dia 2 e o dia 4 e sai do acampamento (posição inicial dos orcs a menos de 6 blocos do totem).
2. Matar 2 orcs do bando na vila deixa Guerreiros 2 abaixo; o bando seguinte é menor ou demora mais.
3. Pilha roubada chega ao depósito e soma 10 de Suprimento; orc morto no caminho deixa a pilha no chão e o Suprimento não muda.
4. Cativo levado aparece na jaula, na posição dela.
5. Com Suprimento < 20 ou Guerreiros < 3, nenhum bando se reúne mesmo com Alerta 100.
6. Ida e volta no save em cada fase do bando.
7. Com a câmera na vila, nenhuma coluna entre o acampamento e a vila é carregada enquanto o bando viaja.

Roteiro manual (10 min): achar o acampamento com um aldeão, contar tendas, esperar o aviso, ver o bando sair e atravessar o mapa, defender matando dois, seguir os que fogem até o acampamento e conferir a tenda a menos.

## Fora

Níveis de base (fortificação, fortaleza), mais de um acampamento, estruturas de cerco dos orcs, orcs comendo e dormindo como necessidade.
