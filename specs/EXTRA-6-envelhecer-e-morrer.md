# EXTRA-6 · Envelhecer e morrer

O Felipe pediu em 22/12 envelhecer e morrer. Hoje a criança cresce em 10 dias e o adulto fica igual para sempre. A vila passa a ter gerações: quem sabe mais envelhece, ensina, e um dia faz falta. O ritmo muda no meio e no fim da partida, então há **duas intensidades**, escolhidas no novo jogo. **Aprovada em 22/12; nada disto está implementado.**

Muda uma decisão do README: H3-4 "Aldeão envelhece e morre de velhice? Não".

## Decidido em 22/12

1. O jogo começa na intensidade **Leve**.
2. O seletor é o da EXTRA-5: **"Rigor da vida: Leve / Dura"**.
3. A morte de velhice é anunciada 3 dias antes.
4. Quem morre deixa corpo, e o corpo é enterrado no cemitério.
5. **O jogador define com que idade a vila se aposenta**, ou "nunca", com exceção por aldeão na ficha.
6. Mestre ensina aprendiz a 1,5×; mestre velho, a 2×.

## O que existe hoje (lido no código em 22/12)

- **Tempo**: 1 dia = 24 min a 1×; estação de 6 dias; ano de 24 dias (9,6 h a 1×).
- **Crescer** (`Families.cs`): `Child.AgeDays` soma 1 por dia e, com 10 (`GrowUpDays`), o componente sai. **O adulto não tem idade nenhuma.** `Families.Day` roda uma vez por dia sobre todos: é onde a idade cabe.
- **Família** (H3-4, `Lives.cs`, `Bonds.cs`): um par novo por dia no máximo, entre amigos felizes; 3 dias felizes dão um filho, até 2 por casal (`MostChildren`). O filho herda aparência, linhagem, personalidade e a média dos atributos, e começa com 25% da experiência do pai ou da mãe no mesmo ofício, mesmo depois de mortos (`Lives.OnTookTrade`, pelo livro).
- **Morrer** (`Defense.Die`): larga a carga no chão, libera a cama (`BedOwner`), desfaz o par, tira do cargo de prefeito, e a entidade some. **Não há corpo.** `Lives.OnDeath`: entrada no **livro da vila** (`VillageRecord`: nome, sobrenome, pais, rosto, ofício, títulos, marcas, experiência, dia e causa), "Luto na família" (−15, 5 dias) e a marca Enlutado para parceiro, pais e filhos, "Perdi um amigo" (−10, 5 dias). A vila inteira fica "De luto" (−12, 3 dias).
- **Aposentar** (`Villager.Retired`, `Retirement.CanRetire`): botão na ficha, só para especialista (Experiente ou acima, no ramo dos cinco níveis); fica no lazer, e cada um dá +5% de trabalho a quem segue no ofício, até +30%. Dá para voltar atrás.
- **Ensinar**: a marca Mestre dá 25% de chance de +1 de experiência a quem trabalha a até 8 blocos no mesmo ofício; o treino no boneco rende o dobro perto de alguém experiente. `MECANICAS-APROVADAS-ASTRA.md` §1 aprova "um mestre pode ensinar um aprendiz enquanto trabalham juntos", sem número. A **autoria** da peça sobrevive ao artesão (ramo dos ofícios).
- **Sucessão**: morto o prefeito da vila, o jogador nomeia outro; o de cidade é trocado em 1 dia pelo adulto de maior Mente (H3-1); no Reinado assume o filho adulto mais velho, senão "Tempos incertos" (`Government.Heir`, H3-3).
- **Reposição**: imigrante a cada 1,5 dia com humor e comida, até 20 na vila e 12 por cidade (`ImmigrationCheck.MostPeople`, `CityRules`).
- **Re-embarque**: até 3 veteranos vão para o próximo jogo.

## A proposta

### Idade

1. Todo aldeão tem **idade** em dias, somada em `Families.Day`. Três fases: **Criança** (10 dias, como hoje), **Adulto**, **Velho**.
2. A ficha mostra a fase e a idade em anos, por uma escala de exibição: a criança vai de 6 a 18 em 10 dias; o adulto ganha **1 ano de vida a cada 3 dias de jogo** (Leve) ou 1,5 (Dura). Fica velho aos 58 e morre entre 71 e 85. O ano de vida é só a medida da idade; o ano do calendário continua com 24 dias.
3. Fundadores e imigrantes chegam com idade sorteada entre 18 e 38 anos, espalhada: dois fundadores nunca ficam velhos no mesmo dia. Veterano de re-embarque volta a essa faixa.

### O velho

4. Trabalha a ×0,8 e anda a ×0,85. Não é convocado na milícia, não vai em expedição, ataque, escolta nem frente de obra; o lutador de ofício velho só defende o assentamento onde mora.
5. **Regra da vila "Aposentar aos N anos"**, na Cidade › Regras: N de 50 a 80, de 5 em 5, ou **Nunca**. Começa em 65. Vale para todos os assentamentos.
   - Na virada do dia, quem chegou a N termina a tarefa, devolve arma e ferramenta e se aposenta (o `Retired` de hoje), de qualquer ofício ou nível. O diário avisa. O bônus de +5% continua só para quem tem o nível de hoje.
   - Mudar N mostra antes de confirmar quantos se aposentam já ("65 → 60: aposenta 2"). Subir N não chama ninguém de volta.
   - **Exceção na ficha**, um seletor de três: Seguir a regra (padrão), Nunca, Aposentado. "Aposentado" antes da idade pede o nível de hoje, como o botão que ele substitui; tirar alguém de Aposentado o põe em Nunca.
   - Espera para se aposentar: quem está em viagem (até voltar), convocado (até ser dispensado), e o prefeito ou governante (enquanto está no cargo).
   - Quem fica no ofício depois dos 58 trabalha com os números da regra 4.
6. **Ensinar**: Aprendiz ou Praticante trabalhando a até 8 blocos de um Especialista ou Mestre do mesmo ofício ganha experiência ×1,5; com mestre velho, ×2. O aposentado desse nível vai à oficina 2 horas por dia e ensina sentado, sem produzir. Vale o melhor mestre por perto; não soma. A marca Mestre continua como está.

### A morte de velhice

7. O dia da morte sai de um hash do mundo e do número do aldeão, dentro da faixa da tabela. Não é um dado rolado todo dia: carregar o save não muda a data.
8. **Últimos dias**: 3 dias antes a pessoa fica de cama e o diário avisa. Parceiro, filhos e amigos do mesmo assentamento vão vê-la uma vez, no lazer (30 s): "Pude me despedir" (+5, 3 dias). Morre de manhã, na cama; a causa no livro é "velhice", com a idade.
9. **Ninguém morre de velhice na estrada**: a data espera a volta para casa.
10. **Luto mais leve**: por velhice, "Partiu em paz" no lugar do luto comum: família −8 por 3 dias, amigos −5 por 2, o resto da vila nada. A marca Enlutado e a espera do viúvo continuam. Morte violenta, de fome ou de doença mantém os números de hoje.
11. Aviso **com pausa** só quando quem entra nos últimos dias é prefeito, governante ou o único do ofício; os outros vão ao diário.

### Corpo e cemitério

12. Quem morre em área carregada, de qualquer causa, deixa o **corpo** (deitado, coberto por um pano). Um carregador livre o leva, como o grupo do ataque leva um caído, a uma cova livre do cemitério do assentamento, cava (20 s) e enterra.
13. **Cemitério**: zona nova em Zonas, até 12 × 12; cada cova ocupa 1 × 3 com a lápide. Enterrado o corpo, um marco de madeira sai na hora e uma **lápide** (artesão de pedra, 2 pedras) entra na fila sozinha. Clicar na lápide abre a página do morto no livro.
14. **Enterro**: família e amigos do assentamento vão até a cova e ficam 30 s; o luto deles encurta 1 dia.
15. Sem cemitério, o corpo é enterrado na borda do assentamento, com o marco de madeira e sem enterro. Sem castigo.
16. Na estrada, o grupo carrega o corpo até em casa (passo ×0,8). Sem ninguém de pé, quem foi levado pelos orcs ou queimado na lava não tem corpo; a lápide pode ser posta mesmo assim.

### Herança

17. **Casa**: a cama do morto passa ao filho adulto do assentamento que não tem cama própria; sem ele, fica livre. O parceiro fica na casa, e o nome dela não muda.
18. **Peças**: arma, armadura e ferramenta notáveis ficam junto do corpo; o filho adulto do mesmo ofício vai buscá-las ("Herdei de [nome]", +4 por 5 dias). Sem ele, vão ao estoque. A autoria não muda.
19. **Mascote**: a regra 15 da EXTRA-3 (parceiro, filho, ou volta ao mato).
20. **Ofício**: a regra de hoje, 25% da experiência do pai ou da mãe.
21. **Governo**: as regras de hoje. Governante velho sem filho adulto no Reinado aparece no painel do governo como "sem herdeiro".

### Reposição

22. Filhos por casal passam de 2 para **3**. Quem é velho não tem mais filhos. Imigrantes como hoje.

## Números (`AgeRules`, tabela nova; todos de teste)

| Nome | Leve (padrão) | Dura | O que é |
| --- | --- | --- | --- |
| `ChildDays` | 10 | 10 | Criança (o `GrowUpDays` de hoje) |
| `OldAt` | 120 dias de adulto (5 anos do jogo) | 60 (2,5 anos) | Fica velho |
| `DieFrom`, `DieTo` | 160 a 200 | 80 a 100 | Faixa do dia da morte |
| `ArriveMost` | 60 | 30 | Idade adulta máxima de quem chega |
| `DaysPerYear` | 3 | 1,5 | Dias de jogo por ano de vida |
| Primeiro velho, no mais cedo | dia 60 (24 h a 1×) | dia 30 (12 h) | |
| Primeira morte, no mais cedo | dia 100 (40 h) | dia 50 (20 h) | |
| Mortes numa vila de 20, em regime | 1 a cada 9 dias | 1 a cada 4 ou 5 dias | Uma por estação e meia; uma por estação ou mais |
| `OldWork`, `OldPace` | ×0,8, ×0,85 | igual | |
| `TeachReach`, `Teach`, `TeachOld` | 8 blocos, ×1,5, ×2 | igual | |
| `TeachHours` | 2 h por dia | igual | Aposentado ensinando |
| `LastDays` | 3 | 3 | De cama antes de morrer, com aviso |
| `RetireFrom`, `RetireTo`, `RetireStep` | 50, 80, 5 | igual | Faixa permitida da regra da vila, em anos |
| `RetireDefault` | 65 | 65 | Onde a regra começa; "Nunca" também se escolhe |
| Aposentar aos 50 / 65 / 80, em dias de adulto | 96 / 141 / 186 | 48 / 71 / 93 | (N − 18) × `DaysPerYear` |
| `PeaceFamily`, `PeaceFriend` | −8 por 3 dias, −5 por 2 | igual | Luto de velhice |
| `MostChildren` | 3 | 3 | Hoje 2 |
| `DigSeconds`, `FuneralSeconds` | 20 s, 30 s | igual | |
| `HeadstoneStone` | 2 pedras | igual | |

**O que cada uma faz ao ritmo.** Leve: early e mid game (até o dia 60) sem velho nenhum. Os fundadores vivem os eventos mundiais (dia 60 em diante) e morrem depois de ter filhos adultos e aprendizes formados. Dura: a partida toda é de sucessão; o primeiro especialista envelhece quando a vila mal o formou, e uma vila infeliz, sem filhos nem imigrantes, encolhe. A Leve é o padrão. Numa vila de 20, a 1×, ela dá uma morte de velhice a cada 3 ou 4 horas de jogo no fim da partida, que é história; a Dura vira rotina de enterro.

## O que o jogador vê e faz

- **Ficha** (`ficha-vida`): idade e fase; "últimos dias" na faixa de estado; o seletor de aposentadoria (Seguir a regra: 65 / Nunca / Aposentado) no lugar do botão Aposentar; quem ensina quem, na linha do ofício ("aprende com Brita ×2").
- **Cidade › Regras**: "Aposentar aos", com o seletor e quantos se aposentam já e na próxima estação.
- **Moradores** (`moradores-lista`): a idade na linha e o filtro Velhos.
- **Travando** (H3-5): "[Nome] é o único ferreiro e está velho", "Corpo sem enterro em [lugar]".
- **Zonas**: Cemitério, com o ícone no submenu. **Livro da vila** (`diario-livro`): idade, causa e o botão que leva à lápide.
- Componentes do guia, sem tela nova.

## Casos de borda

- **Save no meio**: idade, últimos dias, quem já se despediu, a regra da vila e a exceção de cada um, corpo no chão ou sendo carregado, cova meio cavada, lápide na fila, aula em andamento. O dia da morte vem do hash.
- **Regra em 50** (antes de ficar velho): vale; a vila perde braços cedo, e o seletor mostra quantos.
- **Único do ofício** chega a N: aposenta-se do mesmo jeito; o Travando avisa 1 estação antes ("[Nome], único ferreiro, aposenta em 6 dias"), a tempo de pôr a exceção.
- **Regra em 75 ou 80**: parte morre antes de se aposentar.
- **Posto**: o morador velho fica e morre lá; o corpo é enterrado lá. Morto o último, o posto é abandonado, como hoje, com aviso 3 dias antes.
- **Cidade com prefeito**: troca em 1 dia, pela regra de H3-1; os últimos dias contam como "de cama" e ele não despacha.
- **Criança cujos pais morrem velhos**: a regra do órfão de hoje.
- **Ataque durante o enterro**: todos largam; o corpo fica onde estava.
- **Cemitério atacado ou apagado**: orcs não mexem nele. Apagar a zona pede confirmação e guarda as lápides como peças.
- **Druida e Mago de Fogo**: envelhecem; a sucessão é a de H4-5 e H4-6. A bruxa, os chefes vizinhos e os moradores vizinhos não envelhecem; quem se muda para a vila ganha idade ao chegar.
- **Dificuldade**: não muda a idade. Pacífico com velhice vale.

## O que NÃO entra

- Velhice de animais e de mascotes, doença da idade, invalidez, asilo, testamento, disputa de herança, fantasma, túmulo saqueado, culto aos mortos com bônus.
- Gravidez e bebê (a criança continua chegando já criança), envelhecer moradores vizinhos, mudar os 10 dias da infância.
- Perda de conhecimento da vila quando o último mestre morre: receitas e desbloqueios ficam.

## Critérios de aceite

1. Fundador que chega com 60 dias de adulto fica velho no dia 60 da partida (Leve) e morre entre os dias 100 e 140.
2. O dia da morte é o mesmo depois de salvar e carregar, e muda com a semente.
3. Em 200 fundadores sorteados, a idade fica entre 18 e 38 e não há dois velhos no mesmo dia na mesma vila de até 8 fundadores.
4. O velho trabalha a ×0,8, anda a ×0,85 e não aparece como candidato a expedição, escolta, ataque, frente de obra nem milícia.
5. Aprendiz a 8 blocos de um Mestre ganha 1,5× de experiência; com o Mestre velho, 2×; com dois, vale um.
6. Três dias antes da morte o velho fica de cama; parceiro e filhos do lugar o visitam e ganham "Pude me despedir".
7. Morte de velhice não dá "De luto" à vila e dá −8 por 3 dias à família; morte por orc mantém os números de hoje.
8. Velho em viagem cuja data chega na estrada só morre depois de voltar.
9. O corpo é levado ao cemitério, enterrado, e a lápide de 2 pedras sai da fila do artesão; clicar nela abre o livro.
10. Sem cemitério, o corpo é enterrado na borda, sem pensamento ruim.
11. A cama vai para o filho adulto sem cama; a espada notável vai para o filho do mesmo ofício, com a autoria.
12. No Reinado, morto o governante velho, assume o filho adulto; sem filho, "Tempos incertos".
13. Casal tem até 3 filhos; velho não tem filho.
14. Ida e volta no save em cada estado: últimos dias, corpo carregado, cova meio cavada, aula.
15. Simular 240 dias com 12 fundadores felizes (Leve) termina com 12 moradores ou mais.
16. Regra em 65 (Leve): quem completa 141 dias de adulto se aposenta na virada do dia; com exceção Nunca, não; em viagem, só ao voltar; prefeito, só ao deixar o cargo.
17. Baixar a regra de 65 para 60 mostra quantos se aposentam e aposenta exatamente esses; em "Nunca", ninguém se aposenta pela idade.
18. Com 100 aldeões, a idade só custa na virada do dia; o ensino usa a grade de vizinhança que `Bonds` já monta por hora.

Roteiro manual (15 min, com o painel F9 para adiantar a idade): ver um velho ensinar na oficina; baixar a regra da vila e pôr uma exceção; ver os últimos dias e as visitas; marcar o cemitério, seguir o enterro e abrir a lápide; ver a cama passar ao filho.

## Dependências e ordem

- H3-4, H3-1, H3-3: no jogo. Cinco níveis e autoria (ramo dos ofícios): antes desta. EXTRA-3 (mascote herdado) e EXTRA-5 (o seletor, o corpo de quem morre de fome) conversam com ela.
- Ordem sugerida entre as cinco: **a última**. Só pesa do dia 60 em diante, e o equilíbrio dela depende de fome e sede já ajustadas.
- Arte (aprovar antes): aldeão velho (cabelo e barba brancos, mais curvado, bengala), pose de ensinar sentado, corpo coberto, carregar o corpo, lápide em 3 variações, marco de madeira, ícones de Cemitério e de Velho. Provisório: cabelo branco pela cor do aldeão de hoje, o caído com um pano, a pedra de pé da floresta em tamanho menor.

## Custo

**G**.
