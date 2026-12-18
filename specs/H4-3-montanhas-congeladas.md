# H4-3 · Montanhas congeladas

Depende de BASE-2 (viagem, para a nevasca e a tenda), H1-5 (matilha, para o lobo-das-neves) e H4-2 (uma receita). O posto na montanha usa H2-1. O frio como regra vale no mundo todo e pode ser feito antes do resto.

## Decisão

Quanto preparo vale a montanha. Lá em cima há prata à flor da terra, gelo que conserva comida, cristal glacial e peles grossas; e há frio que derruba quem sobe sem roupa, nevasca que prende um grupo no caminho, e donos do lugar. Subir de leve e voltar logo, ou montar um posto aquecido e ficar.

## Laço

O cartógrafo acha um maciço gelado → um grupo sobe com colete e tenda → o calor de cada um cai conforme a altura, a noite e o tempo → cortam gelo, mineram prata, caçam → a previsão anuncia nevasca: descer agora ou armar a tenda e esperar → em casa, o gelo guarda a comida e a pele vira casaco, e o casaco deixa subir mais alto.

## Estado hoje

- Bioma Frio (`TerrainGenerator`, temperatura < 0,24): grama fria, pinheiros, neve na rocha. Neve em qualquer clima acima da altura 81 (`SnowCap`).
- Não há temperatura. Existe o pensamento `ColdOutside` (−3, nevando e ao relento), o resfriado ao acaso, e o resfriado do cartógrafo que vai ao horto de altitude sem colete.
- Colete acolchoado (`Vest`): 3 lãs, Carpinteiro; hoje é só armadura (+0,75).
- Neve cai só no inverno (`WeatherKind.Snow`).
- Comida estraga (`Spoilage.cs`).
- Lobos, urso, cervo e coelho; nada próprio do frio.

## Parte A · Frio como regra

### O frio de um lugar

Cada ponto do mundo tem um **nível de frio** de 0 a 3, calculado na hora (não é guardado):

| Parte | Soma |
| --- | --- |
| Bioma Frio | +1 |
| Altura 81 ou mais (onde há neve eterna) | +1 |
| Inverno | +1 |
| Noite | +1, só em bioma Frio ou acima de 81 |
| Nevando | +1 fora do bioma Frio (dentro dele, já conta) |
| Nevasca (abaixo) | +1 |
| Sob teto | −1 |
| A até 5 blocos de fogo aceso (fogueira, forno, fornalha, lareira de tenda) | vira 0 |

Limitado a 3. Numa vila de clima temperado isso dá 0 quase sempre, e 1 ao relento no inverno: quem dorme sob teto não sente.

### Roupa

| Roupa | Tira do nível | Como se faz |
| --- | --- | --- |
| Colete acolchoado (existe) | 1 | Como hoje |
| **Casaco de pele** (novo) | 2 | Curtidor, 2 peles grossas e 1 lã |

Cada aldeão usa uma. O casaco não é armadura; quem veste casaco não tem o bônus do colete.

### Calor

Cada aldeão tem **Calor**, de 0 a 100, começando em 100. O que conta é o nível do lugar menos a roupa.

| Nível sentido | Calor por hora de jogo |
| --- | --- |
| 0 | +20 (junto ao fogo, +40) |
| 1 | −4 |
| 2 | −10 |
| 3 | −20 |

| Calor | Efeito |
| --- | --- |
| 50 a 100 | Nenhum |
| 25 a 49 | "Com frio": humor −5, trabalho 10% mais lento |
| 1 a 24 | "Gelando": humor −10, trabalho 30% mais lento, chance de resfriado ×3 |
| 0 | **Hipotermia:** perde 5% de vida por hora; larga tudo e vai ao fogo ou teto mais perto. Com a vida no fim, cai, como ferido. |

- Abaixo de 50, o aldeão que não está sob ordem direta nem em luta prefere tarefa sob teto ou perto de fogo.
- Sai `ColdOutside`: "Com frio" o substitui.
- O resfriado do horto de altitude sai: o horto fica em nível 1 ou 2 e vale a regra geral.
- Animais de rebanho não têm Calor.

### Nevasca

Tempo novo, `WeatherKind.Blizzard`. Só acontece no inverno, e no fim do outono e começo da primavera no bioma Frio. Dura de meio dia a um dia e meio. A previsão do tempo a anuncia com um dia.

- Só tem efeito onde o frio de base é 1 ou mais (bioma Frio ou acima de 81); no resto do mundo é neve comum.
- Lá: nível de frio +1, vista reduzida (a névoa de tempo fechado), passo ×0,6, carroça não anda.
- Grupo em viagem (BASE-2) pego numa área assim **para** e espera, na tenda se tiver.

### Tenda

Item novo, **Tenda** (Tecelão, 2 panos e 2 toras). Um grupo em viagem a leva (ocupa a mão de um). Armada (20 s) é uma peça de 3 × 3 que serve de teto e, com 1 tora, de fogo por meio dia. Cabem 4. Desarmada, volta a ser item. Pode ser armada pelo jogador em qualquer lugar, como peça.

## Parte B · A montanha congelada

### Geração

- **Maciço gelado:** região (`Regions`) em que 40% ou mais das colunas são de bioma Frio e a altura máxima passa de 81. Mundos Médio e Grande têm pelo menos um, a 35% ou mais do tamanho do mundo a partir do estandarte; se o ruído não der, o gerador sobe um maciço ali. O Pequeno pode não ter.
- **Gelo** (bloco novo): cobre lagos e rios do bioma Frio acima da altura 60, com 2 de espessura; paredões de gelo em encostas voltadas para o norte acima de 81.
- **Cristal glacial** (bloco novo): veios pequenos, de 2 a 4 blocos, em rocha exposta acima de 90. De 2 a 5 veios por maciço.
- **Prata rasa:** dentro de um maciço, a prata aparece a partir de 8 blocos de profundidade (no resto do mundo, de 36).
- **Flor-da-neve** (planta nova): em encosta gelada, de 10 a 20 por maciço.
- **Toca de gelo:** uma caverna rasa por maciço, na neve eterna, casa do urso-gigante.
- **Mesa do troll:** uma laje de pedra por maciço, perto do maior veio de cristal ou da prata mais rica.

### Recursos

| Recurso | Como se tira | Para quê |
| --- | --- | --- |
| **Gelo** | Picareta num bloco de gelo: 1 bloco, 1 item. Derrete em 3 dias fora do bioma Frio, em estoque comum. | Caixa de gelo |
| **Cristal glacial** | Picareta de ferro | Câmara fria; receita de alquimia; H4-6 |
| Prata | Como hoje | Sino de prata (H4-1) e comércio |
| **Pele grossa** | Caça: cabra-montês, lobo-das-neves, urso-gigante | Casaco de pele; tapete |
| **Flor-da-neve** | Colhida; cultivável no horto de altitude | Elixir de calor |

**O que o gelo abre.** Guardar comida sem estragar, que hoje não existe:

- **Caixa de gelo** (peça 1 × 1, Carpinteiro, 3 toras): a comida numa pilha de estoque a até 3 blocos dela não estraga. Gasta 1 gelo a cada 3 dias; sem gelo, não faz nada.
- **Câmara fria** (peça 2 × 2, Pedreiro, 8 tijolos de pedra e 2 cristais glaciais): o mesmo num raio de 5, sem gastar nada.

**Na bancada de alquimia** (H4-2):

| Poção | Insumos → doses | Efeito | Dura |
| --- | --- | --- | --- |
| **Elixir de calor** | 2 flores-da-neve, 1 mel → 2 | Tira 2 do nível de frio, somando com a roupa | 1 dia |

**Tapete de pele** (peça decorativa): Curtidor, 1 pele de urso-gigante. Beleza de móvel fino.

## Parte C · Criaturas

Regras comuns: só existem em área carregada (BASE-1), com números guardados por maciço; o jogador só as vê quando um aldeão as vê; lutam pelas regras de combate da vila. Nenhuma tem Calor.

| Criatura | Papel | Vida, ataque, defesa | Comportamento | Deixa |
| --- | --- | --- | --- | --- |
| **Lebre-das-neves** | Presa | Como o coelho | Coelho branco, só no maciço | Como o coelho |
| **Cabra-montês** | Presa | 14, —, 0,5 | Vive nos paredões; sobe degraus de 3, onde aldeão e lobo não sobem. Foge para cima. População por maciço, como cervo. | 2 carnes, 1 pele grossa |
| **Lobo-das-neves** | Predador em matilha | Lobo ×1,3 | As regras de matilha de H1-5, com território no maciço; caça cabra e lebre; faminto, desce ao pasto mais perto, se houver assentamento a até 200 blocos. | 2 carnes, 1 pele grossa |
| **Urso-gigante** | Dono da toca | 120, 5, 1,5 | Um por maciço. Dorme na toca de gelo; ataca quem chega a 12 blocos dela; persegue até 40 blocos e volta. Morto, outro ocupa a toca em 20 dias. | 6 carnes, 1 pele de urso-gigante |
| **Troll da montanha** | Guardião | 150, 4, 2 | Um por maciço, junto à mesa. Ver abaixo. | 8 pedras, 2 cristais glaciais |
| **Elemental de gelo** | Perigo da nevasca | 40, 3, 1 | Ver abaixo. | 1 cristal glacial |

### Troll da montanha

- **Território:** 30 blocos em volta da mesa. Fora dele, não faz nada.
- **Aviso:** quem entra é avisado uma vez (ele se levanta e bate no chão; aviso ao jogador: "O troll não quer visita"). Quem fica mais de 20 s, ou minera ali, é atacado.
- **Luta:** atira pedras a até 12 blocos (dano de catapulta num raio de 1,5) e bate de perto. Sem ser atingido por 10 s, recupera 2% da vida por segundo: precisa ser enfrentado de uma vez, com gente bastante.
- **Não sai** do território e não sobe degrau de 3.
- **Oferenda:** deixar 10 de comida sobre a mesa (ordem "Deixar oferenda", feita por um aldeão que anda até lá). O troll come, e por 5 dias deixa passar e minerar no território. É a saída sem luta.
- Morto, não volta.

### Elemental de gelo

- Só aparece durante nevasca, acima da altura 81: de 1 a 3 por maciço, vagando.
- Ataca quem estiver a até 10 blocos e fora de teto. Cada golpe tira também 25 de Calor.
- Não entra a até 5 blocos de fogo aceso.
- Some quando a nevasca acaba. Morto, deixa um cristal glacial: é a fonte que renasce, e a mais arriscada.

## Posto na montanha

Vale H2-1, sem regra própria. O que muda é o que o lugar pede: fogo, teto, lenha, roupa. Na nevasca a carroça não anda, então o posto precisa de estoque para dois dias.

## Perto e longe

O nível de frio é uma conta por ponto, feita quando se pergunta. O Calor é atualizado uma vez por hora de jogo por aldeão. Em viagem (BASE-2), o Calor do grupo cai pela média do trecho, com a roupa de cada um.

## Save

Calor de cada aldeão; roupa; nevasca em curso e a prevista; tendas armadas; por maciço: populações, urso (vivo, quando volta), troll (vivo, avisado, oferenda até quando), elementais vivos; gelo em estoque e quando derrete; caixas de gelo e o gelo que resta.

## Tela

- **Ficha do aldeão:** barra de Calor ao lado das de fome e sono, com a roupa e o que ela protege.
- **Sobreposição de frio:** como a de luz (H4-1), mostra o nível de frio do terreno à vista, na hora do dia e no tempo de agora.
- **Previsão do tempo:** nevasca, com o dia.
- **Janela de grupo em viagem:** roupa de cada um, tenda, e o aviso se a rota passa por frio maior que a roupa aguenta.
- **Painel de gargalos** (H3-5): "[N] gelando em [lugar]".
- Mockup antes do código para a barra de Calor e a sobreposição.

## Bordas

- Aldeão sem roupa mandado ao maciço por ordem direta: vai; o cursor da ordem mostra "frio 2, sem roupa".
- Hipotermia sem fogo nem teto ao alcance: ele anda na direção do assentamento mais perto.
- Gelo cortado de um lago: a água aparece por baixo; no inverno o gelo se refaz em 5 dias, no bioma Frio.
- Gelo guardado dentro do bioma Frio: não derrete.
- Tenda armada sem lenha: é só teto.
- Fogo apagado pela chuva ou falta de lenha: deixa de contar.
- Lava (H4-6) conta como fogo aceso para o frio.
- Lutador de colete que troca pelo casaco: perde o bônus de armadura; a ficha mostra a troca.
- Mundo Pequeno sem maciço: gelo, cristal glacial e pele grossa só por comércio (as vilas vizinhas de clima frio os produzem).

## Arte

Blocos: gelo (translúcido em blocos), cristal glacial (azul, distinto do cristal de caverna), neve funda. Planta: flor-da-neve. Peças: tenda (armada e enrolada), caixa de gelo, câmara fria, tapete de pele, mesa do troll. Roupa: casaco de pele no aldeão. Criaturas: lebre e lobo (recolor), cabra-montês (andar, pastar, escalar, fugir), urso-gigante (o urso em escala maior e pelo claro, com dormir e levantar), troll (sentado, avisar, andar, atirar pedra, golpe, comer, cair), elemental de gelo (blocos de gelo que flutuam; vagar, golpe, desfazer-se). Efeitos: nevasca em cubinhos, respiração visível com Calor baixo. Prévia em imagem antes; sem sobreposição nas animações.

## Aceite

1. Vila temperada no verão: frio 0 em todo lugar. No inverno, à noite e ao relento: 1; sob teto: 0.
2. No maciço, acima de 81, numa noite de inverno com nevasca: 3 (limitado).
3. Aldeão sem roupa em nível 2 perde 10 de Calor por hora; com colete, 4; com casaco, ganha 20.
4. A 0 de Calor ele larga a tarefa, procura fogo ou teto e perde vida; junto ao fogo, recupera 40 por hora.
5. Na nevasca a carroça não anda no bioma Frio, e um grupo em viagem para e arma a tenda se tiver.
6. A previsão anuncia a nevasca com um dia.
7. Em 30 sementes de mundo Médio há pelo menos um maciço gelado, com gelo, 2 a 5 veios de cristal glacial, uma toca e uma mesa.
8. Comida ao lado de uma caixa de gelo com gelo não estraga; sem gelo, estraga. O gelo acaba a cada 3 dias.
9. A câmara fria conserva sem gastar nada.
10. A cabra sobe um degrau de 3 que um lobo e um aldeão não sobem.
11. O troll avisa antes de atacar; não sai dos 30 blocos; sem apanhar por 10 s, recupera vida; com a oferenda, deixa minerar por 5 dias.
12. Elementais só existem durante a nevasca, não chegam a 5 blocos de um fogo, e somem quando ela acaba.
13. O elixir de calor soma com a roupa.
14. Ida e volta no save: aldeão com Calor baixo; nevasca no meio; tenda armada; troll com oferenda valendo; gelo a um dia de derreter.

Roteiro manual (20 min): subir ao maciço com três aldeões de colete e uma tenda; ver o Calor cair à noite; cortar gelo; levar a oferenda ao troll e minerar cristal glacial; esperar uma nevasca na tenda e ver um elemental rondar o fogo; voltar e montar a caixa de gelo.

## Fora

Calor do rebanho e das plantações, geada que mata lavoura, lareira dentro de casa como peça obrigatória, lenha consumida por casa todo dia, roupa que se gasta, trenó e raquete de neve, avalanche, dragão de gelo, troll que desce à vila, domar cabra-montês (vai com a especificação de rebanho).
