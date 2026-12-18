# EXTRA-1 · Rebanho e fauna

Fecha o que ficou anotado em 18/12: vacas e bois, macho e fêmea com cria, o boi de tração que H2-2 deixou de fora, e o lobo de guarda que luta e pode morrer (pendência do Horizonte 2). Pedido do Felipe: sem complicar demais.

Depende de BASE-3 (o cercado é de um assentamento), H1-5 (matilha e presas por região), H2-2 (carroça) e H2-5 (doença de rebanho tratada em pessoa). A cabra usa H4-3 e fica desligada até lá.

## Decisão

Que rebanho ter e como mantê-lo. Hoje um cercado enche sozinho e basta dar grão. Passa a importar ter casal, ter pasto, e escolher o que cada animal vai ser: a vaca que dá leite, o boi que puxa carroça e arado, o lobo que guarda o pasto e pode morrer fazendo isso. Na caça, poupar as fêmeas rende menos carne hoje e mais presa amanhã.

## Estado hoje

- `Animals.cs`: galinha e ovelha (`AnimalKind`). Cercado (`Pen`) com cocho de grão; teto de 1 galinha por 4 células e 1 ovelha por 8. Com ração, nasce uma cria a cada 3 dias até o teto, de qualquer bicho. Ninguém morre de fome: sem ração, só param de dar. Galinha alimentada dá 1 ovo por dia; ovelha dá lã. Amizade com o tratador (0 a 1) aumenta o rendimento. O excedente é vendido, abatido ou solto. O primeiro cercado de cada tipo ganha dois animais de um vizinho.
- `WildFauna.cs`: cervo, coelho, lobo, urso. O lobo domado (`Tamed`) segue uma rota de patrulha e deixa de ser alvo; não luta, não come, não morre (conferido em 18/12).
- `Fauna.cs`: contagem de presas por região.
- Não há sexo, filhote, pasto, gado nem animal de trabalho.

## Parte A · Macho e fêmea no cercado

### A regra

Todo animal de rebanho tem **sexo**, sorteado meio a meio ao nascer. Três regras, e só elas:

1. **Cria só nasce com casal.** O cercado precisa de pelo menos um macho e uma fêmea adultos e alimentados. Cada fêmea alimentada dá uma cria a cada N dias (tabela), enquanto houver vaga.
2. **Um macho basta para até 6 fêmeas.** Machos a mais não fazem diferença.
3. **O que só a fêmea dá:** ovo e leite. Lã, carne e couro vêm dos dois.

Sai a regra de hoje de "uma cria a cada 3 dias por cercado".

| Animal | Macho / fêmea | Cria a cada | Vira adulto em | Dá |
| --- | --- | --- | --- | --- |
| Galinha | Galo / galinha | 4 dias por galinha, só com **choco** ligado no cercado (com choco ligado, metade dos ovos vira pinto em vez de ir ao estoque) | 3 dias | Ovo: 1 por galinha por dia |
| Ovelha | Carneiro / ovelha | 6 dias | 5 dias | Lã, dos dois |
| Gado (novo) | Boi / vaca | 10 dias | 8 dias | Leite: 1 por vaca por dia. O boi trabalha (Parte C). |
| Cabra (nova, H4-3) | Bode / cabra | 6 dias | 5 dias | Leite: 1 a cada 2 dias por cabra. Pasta em terreno pobre (abaixo). |

- **Filhote:** modelo menor; não dá nada; conta na lotação como meio animal.
- **Primeiros animais:** o vizinho passa a dar **um casal**. O mesmo vale para o primeiro cercado de gado, se houver uma vila de pastores conhecida; senão, compra-se.
- **Comprar:** vilas de pastores e de lavradores vendem animais vivos (um por visita do mascate, que o traz amarrado à carroça). O jogador escolhe o sexo. Preço: galinha 15, ovelha 40, gado 120 moedas.

### Excedente

A política do cercado (`SurplusPolicy`: vender, abater, soltar) ganha uma linha: **manter N machos** (padrão: 1 a cada 6 fêmeas, arredondando para cima). Passando do teto, saem primeiro os machos além de N; depois as fêmeas mais novas. Animal com nome (abaixo) nunca sai por política.

### Nome

Animal com amizade 0,8 ou mais com o tratador ganha um **nome** (lista própria) e aparece com ele no cercado. Abater ou vender um animal com nome dá ao tratador "Levaram [nome]" (−5, 3 dias). Morto por lobo, orc ou dragão: "Perdemos [nome]" (−8, 3 dias).

## Parte B · Pasto

Ovelha, gado e cabra passam a comer **pasto** antes de grão.

- Cada célula de grama dentro do cercado é pasto. Um adulto come o pasto de 1 célula por dia; a célula fica **rapada** (bloco de terra com relva curta) e volta a ser grama em 5 dias, se o cercado estiver vazio ou folgado naquele ponto.
- Animal que não acha pasto come grão do cocho, como hoje (ovelha 1, gado 2 por dia).
- Sem pasto e sem grão: vale a regra de hoje. Não dá nada, não cria, não morre.
- **Lotação por pasto:** um cercado só de grama sustenta sem grão 1 ovelha ou cabra a cada 6 células, e 1 cabeça de gado a cada 12. Acima disso o pasto acaba e entra o grão.
- **Cabra** pasta também em grama fria, relva morta não, e em arbusto.
- **Rodízio:** dois cercados com um portão entre eles; ordem nova do pastor, "Mudar o rebanho", leva os animais de um ao outro, andando. O pasto vazio se refaz.
- Galinha continua só no grão.
- Neve e cinza (H4-7) cobrem o pasto: enquanto durarem, só grão.

A ficha do cercado mostra o pasto em dias: grama que resta ÷ consumo diário.

## Parte C · Gado

### Cercado de gado

Teto de 1 cabeça por 12 células. Lado mínimo de 4.

### Vaca

- 1 **leite** por dia, tirado pelo pastor (10 s por vaca). Item novo: é comida, e estraga em 2 dias fora de caixa de gelo (H4-3).
- **Queijo:** Cozinheiro, 3 leites → 1 queijo. Comida que não estraga. É a forma de guardar leite.
- Abatida: 4 carnes e 2 couros.

### Boi

O macho adulto de gado. Além de fazer casal, trabalha. Um boi tem um **uso** por vez, escolhido na ficha dele: no cercado, na carroça ou no arado.

**Na carroça (fecha a pendência de H2-2).**

| | Carroça puxada pelo condutor | Carroça com boi |
| --- | --- | --- |
| Carga | 24 pilhas (32 com arreio) | 40 pilhas (48 com arreio) |
| Passo | O de H2-2 | 90% do de H2-2 |
| Sobe | Como H2-2 | Como H2-2 |
| Comida do boi | — | Pasta nas paradas, se houver grama; senão 2 grãos por dia de viagem, levados na carga |

- O boi é atrelado por um pastor ou pelo condutor (10 s) e fica com aquela carroça até ser solto.
- Em emboscada (H2-3), o boi não luta. Orcs que vencem levam o boi junto com a carga: vale 30 de Suprimento.
- O dragão (H4-6) pode levar o boi de uma carroça parada no território dele, como leva animal de cercado.
- Boi sem comida por 2 dias de viagem: a carroça anda na metade do passo.

**No arado.**

- **Arado:** item novo; Carpinteiro, 3 toras e 1 barra de ferro.
- Um Lavrador com boi e arado prepara a terra (`TaskKind.Till`) 3 vezes mais rápido. O boi anda com ele pelo canteiro.
- O boi no arado volta ao cercado à noite.

### Ataques

Lobos atacam gado em pasto desprotegido como atacam ovelha (H1-5), mas o boi adulto **revida**: ataque 3, vida 40. Uma matilha de dois não leva um boi; leva um bezerro.

## Parte D · Lobo de guarda

Fecha a pendência do Horizonte 2: o lobo domado passa a ser um animal de verdade.

- **Domar:** como hoje (`WolfTraining`: Pastor ou Caçador de nível 2). O lobo domado fica ligado a quem o domou, que é o tratador dele.
- **Posto:** um cercado, ou um ponto com rota de patrulha (a de hoje). Fica a até 20 blocos do posto.
- **Luta:** ataca lobo selvagem, urso e orc a até 16 blocos do posto, e qualquer um que ataque o tratador a até 16 blocos dele. Vida, ataque e defesa de lobo.
- **Pode morrer.** Ferido abaixo de 30%, recua para junto do tratador ou do posto. Recupera 15% de vida por dia. O tratador o trata como a um ferido (atadura, 10 s) para dobrar isso.
- **Come:** 1 carne por dia, levada pelo tratador. 3 dias sem comer, vai embora e volta a ser selvagem.
- **Amizade** com o tratador, pela regra dos animais de cercado. Com 0,8 ganha nome; com nome, luta com ataque +0,5.
- **Limite:** 2 lobos por tratador.
- **Casal:** um lobo e uma loba domados no mesmo posto dão um filhote a cada 15 dias, até o limite do tratador; o filhote já nasce domado e vira adulto em 8 dias.
- Tratador morto ou que muda de ofício: o lobo fica 3 dias no posto esperando outro Pastor ou Caçador de nível 2 assumir; senão, vai embora.
- **Em viagem:** o lobo acompanha o tratador num grupo de viagem (BASE-2), se o jogador marcar. Conta como um lutador no encontro.
- Sai a regra de hoje pela qual o lobo domado não é alvo de ninguém: orcs e lobos selvagens o atacam.

## Parte E · Fauna selvagem com macho e fêmea

Sem simular cada bicho. Muda a conta por região (`Fauna.cs`) e a aparência.

### A conta

Cada região guarda, por espécie de presa (cervo, coelho, e as de H4: lebre-das-neves, cabra-montês, javali-de-musgo, escaravelho), o **total** e a **parte de fêmeas** (começa em metade).

- **Nascimentos por dia** são proporcionais ao número de fêmeas, desde que haja ao menos 1 macho para cada 8 fêmeas; abaixo disso, caem na mesma proporção.
- O teto por região e as pausas (seca, H2-5; dragão errante, H4-7) não mudam.

### Poupar fêmeas

Na zona de caça e na ficha do Caçador, a opção **Poupar fêmeas** (desligada de início).

| | Desligada | Ligada |
| --- | --- | --- |
| O que o caçador abate | Qualquer adulto | Só machos |
| Carne por dia | A de hoje | Menos: só metade dos bichos serve de alvo, e ele anda mais para achar |
| A população | Cai como hoje | A parte de fêmeas sobe, e os nascimentos com ela |

Com poucos machos (menos de 1 para 8 fêmeas), o caçador não acha alvo e a ficha da zona diz "só fêmeas por aqui".

Lobos e predadores abatem qualquer um.

### À vista

- **Cervo:** o macho tem galhada; a fêmea, não. No outono o macho é maior.
- **Coelho, lebre:** iguais; a fêmea anda com 1 ou 2 filhotes na primavera.
- **Javali:** o macho tem presas grandes.
- **Urso:** na primavera, a ursa anda com 1 filhote (figurante, não é alvo). **Ursa com filhote** ataca quem chega a 20 blocos, em vez de 12. Matar a ursa deixa o filhote, que some em 2 dias.
- **Lobo:** a matilha de H1-5 tem um casal à frente; a aparência não muda.

O sexo de cada bicho desenhado é sorteado ao aparecer, pela parte de fêmeas da região. Não é guardado bicho por bicho.

## Perto e longe

O cercado é de um assentamento (BASE-3) e é simulado onde há âncora. Pasto: uma conta por cercado por dia, que escolhe as células rapadas, e não um caminho por animal. A fauna continua sendo número por região fora de vista.

**Teto:** 40 animais de rebanho por assentamento. Passando disso, a política de excedente age mesmo com vaga no cercado, e a ficha diz por quê.

## Save

Por animal: sexo, idade (filhote ou adulto, e dias), nome, uso (boi), a carroça a que está atrelado. Por cercado: choco ligado, machos a manter, células rapadas e quando voltam. Lobo de guarda: vida, fome, tratador, posto, amizade, nome. Por região e espécie: total e parte de fêmeas. Opção de poupar fêmeas por zona de caça.

## Tela (mockup antes do código)

- **Ficha do cercado** (redesenho de `GameUI.Pen.cs`): machos, fêmeas e filhotes com ícone; se há casal; pasto em dias; cocho; o que o cercado dá por dia; política de excedente com "manter N machos"; choco, no galinheiro.
- **Ficha do boi:** uso (cercado, carroça, arado) e a quem está ligado.
- **Ficha do lobo de guarda:** vida, fome, tratador, posto, amizade.
- **Ficha da carroça** (H2-2): linha "boi".
- **Zona de caça:** poupar fêmeas, e machos e fêmeas estimados na região.
- **Painel de gargalos** (H3-5): "[Cercado] sem casal", "Pasto de [cercado] acaba em N dias", "[Nome do lobo] com fome".

## Bordas

- Cercado só de fêmeas ou só de machos: não cria; a ficha diz "sem casal".
- O único macho morre: nada nasce até vir outro (comprado, ou filhote que cresce).
- Galinheiro com choco ligado e sem galo: os ovos vão todos ao estoque.
- Boi atrelado e a carroça fica sem condutor: o boi fica com ela; pasta ali se houver grama.
- Boi na carroça é levado por orcs: pode ser recuperado no acampamento (H1-3), vivo, se o resgate vier em 2 dias; depois disso virou Suprimento.
- Mudar o rebanho com o portão entre os cercados fechado ou quebrado: os animais não passam; a ordem fica parada com o motivo.
- Lobo de guarda e lobo selvagem acalmado pelo Druida (H4-5): o acalmado pode ser domado na hora e passa a valer tudo desta parte.
- Posto avançado com cercado: vale tudo; o rebanho é do posto.
- Cabra antes de H4-3 existir: o tipo de cercado não aparece.
- Cercado em doença (H2-5): doente não cria e não dá leite nem ovo.

## Arte

Gado: vaca, boi (maior, com chifres), bezerro; pastando, andando, deitado, sendo ordenhada, atrelado à carroça, puxando o arado. Galo (crista grande), pinto. Carneiro (chifre enrolado), cordeiro. Cabra, bode e cabrito (H4-3). Carroça com boi e canga. Arado. Itens: leite, queijo. Terreno: relva rapada. Fauna: cervo macho com galhada e fêmea sem; filhotes de coelho; javali macho; filhote de urso. Lobo de guarda: coleira de couro para distinguir do selvagem; filhote. Prévia em imagem antes; sem sobreposição nas animações (boi na canga e no arado são os casos difíceis).

## Aceite

1. Cercado só com ovelhas fêmeas não tem cria em 20 dias; com um carneiro, cada ovelha alimentada dá uma cria a cada 6 dias até o teto.
2. Um macho com 6 fêmeas dá o mesmo número de crias que dois machos com 6 fêmeas.
3. Em 200 nascimentos com semente fixa, machos e fêmeas ficam perto de metade cada.
4. Galo não dá ovo; com choco ligado, metade dos ovos vira pinto.
5. Filhote não dá nada e vira adulto no prazo da tabela.
6. Política "manter 1 macho": com o cercado cheio, o segundo macho sai antes de qualquer fêmea; animal com nome não sai.
7. Num cercado de 48 células de grama, 8 ovelhas vivem 10 dias sem gastar grão; 12 passam a gastar.
8. Célula rapada volta a ser grama em 5 dias com o cercado vazio.
9. Vaca dá 1 leite por dia; o leite estraga em 2 dias; 3 leites viram 1 queijo que não estraga.
10. Carroça com boi leva 40 pilhas e anda a 90% do passo; sem pasto na parada, gasta 2 grãos por dia.
11. Lavrador com boi e arado prepara um canteiro em um terço do tempo.
12. Um boi adulto atacado por dois lobos não é levado; um bezerro é.
13. Lobo de guarda ataca um lobo selvagem que entra a 16 blocos do cercado, perde vida, recua abaixo de 30% e pode morrer.
14. Lobo de guarda sem carne por 3 dias vai embora.
15. Com "poupar fêmeas" ligado por 20 dias, a região tem mais presas do que com ele desligado, na mesma pressão de caça; e o caçador nunca abate fêmea.
16. Ursa com filhote, na primavera, ataca a 20 blocos.
17. Com 40 animais num assentamento, a simulação do rebanho fica abaixo de 0,3 ms por quadro em média.
18. Ida e volta no save: cercado com casal, filhotes e pasto meio rapado; boi atrelado em viagem; lobo de guarda ferido e com fome; região com parte de fêmeas 0,7.

Roteiro manual (20 min): abrir um pasto e receber o casal; ver nascer o primeiro cordeiro; comprar uma vaca e um boi, fazer queijo, atrelar o boi à carroça e ver a carga subir; domar um lobo, pô-lo no pasto e assistir a uma matilha ser recebida; ligar "poupar fêmeas" e ver só cervos de galhada caírem.

## Fora

Idade e morte por velhice, genética e raças, doença além da de H2-5, sede dos animais, cavalo e montaria, porco, cão, gato de celeiro, abelha com rainha, marcar gado, roubo de gado por vizinho, touro bravo, animal de carga sem carroça (mula com alforje), gestação visível, castração, fome que mata o rebanho.
