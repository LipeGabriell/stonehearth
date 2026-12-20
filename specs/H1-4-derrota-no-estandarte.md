# H1-4 · Derrota no estandarte

A captura disputável não depende de nada. A recuperação do estandarte depende de H1-1 e H1-3.

## Decisão

Onde postar gente quando o chefe vem, e, perdido o estandarte, quando e como ir buscá-lo.

## Laço

O chefe sai do acampamento (aviso) → chega ao estandarte e a captura sobe enquanto ninguém o contesta → tomado, ele o carrega para o acampamento → a vila fica 10 dias sem estandarte, pior a cada dia → o jogador o retoma (H1-3) ou a vila cai.

## Estado hoje

`TakeBanner` (`Defense.cs`, perto de 1395): o chefe fica 12 s (`Combat.BannerHoldSeconds`) junto ao estandarte; ao completar, `ColonyDefeat` é posto na colônia, o tempo para e a partida acaba. `ColonyDefeat` não é salvo.

## Regras (`Combat`)

### Captura disputável

Medidor de 0 a 30 s, guardado na colônia (não no chefe).

| Situação a até 4 blocos do estandarte | Medidor |
| --- | --- |
| Chefe a até 2 blocos e nenhum defensor de pé | +1 por segundo |
| Chefe e pelo menos um defensor de pé | Parado |
| Só defensores, ou ninguém | −2 por segundo |

Defensor é qualquer um que luta (ofício de combate ou civil com Coragem ≥ 50). O chefe levar dano não zera nada. Se o chefe morre, o medidor passa a descer.

Muro em volta do estandarte continua só comprando tempo (o chefe derruba, como já faz).

### Avisos

Cada um pausa o jogo uma vez e oferece ir até o local:

1. "O chefe saiu do acampamento" (junto do aviso do bando, H1-1).
2. "O chefe entrou na vila" (a 30 blocos do estandarte).
3. "O estandarte está sendo tomado" (medidor passa de 0).

Sem pausa, só no log: medidor em 50% e em 80%.

### Estandarte tomado

A consequência depende da dificuldade (`DefenseRules.Difficulty`), decidido em 18/12:

- **Desafiador:** medidor cheio é derrota na hora, como hoje (`ColonyDefeat`, tela de fim, salva). Nada do resto desta seção nem de "Vila sem estandarte" se aplica.
- **Normal:** o chefe arranca o estandarte e o carrega, andando, para o acampamento. O jogo não acaba.

No Normal:


- Matar o chefe no caminho derruba o estandarte no chão. Um morador o leva de volta e o ergue (10 s no lugar original). Tudo volta ao normal.
- Se o chefe chega ao acampamento, o estandarte fica fincado ao lado do totem. Para tirá-lo: objetivo **Retomar o estandarte** em H1-3 (5 s de trabalho, pode com o chefe vivo); quem pega o carrega para casa.

### Vila sem estandarte

Enquanto o estandarte estiver fora do lugar:

| Efeito | Valor |
| --- | --- |
| Humor de todos | Pensamento "Perdemos o estandarte", −15, enquanto durar |
| Imigrantes e viajantes | Não chegam |
| Título da vila (`TownRank`) | Não sobe |
| Orcs | O Alerta do acampamento não desce abaixo de 50 |
| Prazo | 10 dias a partir da chegada do estandarte ao acampamento |

Aviso no log a cada dia ("faltam N dias"), com pausa quando faltam 3 e quando falta 1.

### Derrota definitiva

No Normal, passados os 10 dias sem o estandarte de volta (no Desafiador, no instante em que o medidor enche): `ColonyDefeat`, tela de fim, tempo parado. A derrota é salva; carregar o save mostra a tela de fim. O jogador pode carregar um save anterior.

Se o acampamento for destruído (H1-3) com o estandarte lá, ele cai no chão e pode ser levado para casa; o prazo para.

## Save

Medidor, onde o estandarte está (no lugar, carregado por quem, no chão em que célula, no acampamento), prazo, derrota.

## Tela

- Barra do medidor no alto da tela enquanto for maior que 0, com o estandarte como ícone. Sem texto explicativo.
- Sem estandarte: contador de dias no mesmo lugar, e um marcador no mapa e no mundo onde o estandarte está.
- Tela de fim: o que há hoje, mais o botão de carregar save.

É tela nova: mockup antes.

## Bordas

- Chefe morto com o medidor em 29: desce a partir daí.
- Dois chefes nunca existem ao mesmo tempo (H1-1).
- Estandarte no chão em lugar inalcançável (caiu na água, num buraco): depois de 1 dia sem ninguém conseguir pegar, volta sozinho ao lugar original, com aviso.
- Salvar com o chefe carregando o estandarte: carrega e ele continua andando.
- Jogador move o lugar do estandarte enquanto ele está fora: não pode; o botão mostra o motivo.

## Arte

Chefe carregando o estandarte, estandarte caído, estandarte fincado no acampamento, mastro vazio na vila. Provisório: o modelo do estandarte de hoje girado.

## Aceite

1. Com um guarda de pé a 4 blocos, o medidor não sobe; sem ninguém, enche em 30 s; só com defensores, desce.
2. Chefe ferido não zera o medidor.
3. No Normal, medidor cheio não encerra a partida: o chefe anda com o estandarte. No Desafiador, encerra na hora, e a derrota continua lá depois de salvar e carregar.
4. Chefe morto no caminho: um morador repõe o estandarte e os efeitos somem.
5. Estandarte no acampamento: imigrante não chega, pensamento presente em todos; retomado, somem.
6. Dez dias depois, `ColonyDefeat` existe, e continua existindo depois de salvar e carregar.
7. Ida e volta no save em cada posição do estandarte.

Roteiro manual: deixar o chefe chegar com a vila vazia, ver a barra encher, perseguir e matar o chefe no caminho, repor o estandarte; numa segunda vez, deixá-lo chegar ao acampamento e ir buscar.

## Fora

Destruir o estandarte, rendição, tributo aos orcs além do pedágio, outro reino tomando o estandarte.
