# EXTRA-13 · As 20 magias do Druida e do Mago de Fogo

O Felipe aprovou em 27/12 o visual das 20 magias, a progressão por nível e os três modos de uso (`DECISOES-ARTE.md`, "27/12/2026"). Os números e as condições das duas especiais foram fechados pelo Claude e estão em `PARA-O-FELIPE.md` para ele rever. **Nada disto está implementado.**

Muda H4-5 e H4-6: hoje o Druida e o Mago têm todos os poderes desde o rito, e só um uso automático cada. O rito, o Favor, o "calado", o altar, o limite de um por floresta e por altar, e o que refaz Vigor e Brasa continuam iguais.

## 1. Regras gerais

1. **Nível.** Vale a experiência do ofício (`TradeLevels`: 0, 200, 600, 1 500 e 3 500). Quem termina o rito é Aprendiz.
2. **Experiência.** Cada magia que cumpre o efeito dá experiência igual ao custo dela. Magia sem efeito (alvo saiu, golpe errou) dá um quarto. A forma de bicho dá 5 por hora de luta ou de viagem. Todos ganham o mesmo por luta que qualquer lutador ganha.
3. **Energia.** Druida gasta Vigor e Mago gasta Brasa, de 0 a 100, como hoje.
4. **Conjurar.** A magia tem preparo, efeito e recuperação. Quem cai, fica atordoado ou sem agir durante o preparo perde a magia e metade do custo.
5. **Três modos por magia**, na ficha: **Automático**, **Sob comando** e **Desativado**. Desativada, a magia também não aceita ordem.
6. **Modo inicial.** Automático: Bola de fogo, Lança de fogo, Raízes, Pele de carvalho, Égide de cinzas, Passo de brasa e Fazer crescer. As outras começam Sob comando.
7. **Reserva.** No automático ninguém gasta abaixo da reserva, que começa em 30 e muda na ficha. Com um aliado a menos de 30% de vida por perto, a reserva deixa de valer para Pele de carvalho, Égide e Voo da fênix.
8. **Fogo perto da vila.** No automático, nenhuma magia de fogo sai se a área dela, com 2 blocos de folga, toca bloco ou peça de madeira da vila. Por ordem, sai, e o alvo mostra em vermelho o que vai queimar.
9. **Fogo amigo.** Só o Muro de chamas e a Chamada da lava ferem os dois lados. As outras não ferem aliado.
10. **Aviso.** Toda área que fere marca o chão durante o preparo, e os inimigos podem esquivar conforme a patente (BASE-5, 3.15).
11. **Forma de bicho.** Dentro dela o Druida não conjura. No automático ele escolhe entre a forma e a magia: dois inimigos ou mais juntos, magia; um só, a forma liberada mais forte.
12. **Nenhuma vila invencível.** Barreira de magia é temporária, tem vida, e pode ser contornada ou quebrada. Barreiras do mesmo tipo não se somam.

## 2. Druida

| Nível | Magia | Vigor | Preparo | Alcance | Recarga | O que faz |
| ---: | --- | ---: | ---: | ---: | ---: | --- |
| 1 | Fazer crescer | 15 | 3 s | 6 | nenhuma | Como hoje: 9 canteiros avançam um estágio, ou uma muda vira árvore. |
| 1 | Acalmar fera | 20 | 2 s | 6 | nenhuma | Como hoje: o bicho larga o ataque e vai embora por 60 s; um lobo é domado. |
| 1 | Forma de lobo | 20 | 1 s | | nenhuma | Como hoje. |
| 2 | Raízes aprisionadoras | 20 | 1,5 s | 12 | 15 s | Círculo de raio 2: quem está dentro fica preso 4 s e leva dano de peso 0,5. Bicho grande e chefe ficam lentos no lugar de presos. |
| 2 | Forma de cervo | 15 | 1 s | | nenhuma | Como hoje. |
| 3 | Revoada | 25 | 2 s | 14 | 25 s | Pássaros cercam um alvo por 6 s: ele erra o alvo, anda a 60% e leva dano de peso 0,2 por segundo. |
| 3 | Espinheiros | 30 | 2 s | 10 | 40 s | Barreira de 7 blocos por 25 s, com a vida de uma parede de madeira. Fere quem encosta e queima em dobro. |
| 3 | Forma de coruja | 15 | 1 s | | nenhuma | Como hoje. |
| 4 | Pele de carvalho | 25 | 1,5 s | 8 | 30 s | Um aliado ganha defesa +2 e deixa de ser empurrado por 30 s. Não soma com a poção Pele de pedra. |
| 4 | Curar a terra | 30 | 5 s | | nenhuma | Como hoje: raio 6 são por 5 dias; na floresta ancestral, +5 de Favor. |
| 4 | Forma de urso | 25 | 1 s | | nenhuma | Como hoje. |
| 5 | Chamado da alcateia | 40 | 3 s | 8 | 1 dia | Três lobos espirituais lutam por 45 s. Não são domáveis, não contam no rebanho e somem ao cair. |
| 5 | Tempestade | 50 | 4 s | 18 | 2 dias | Nuvem de raio 8 por 12 s: um raio a cada 1,5 s marca o chão e cai, com dano de peso 1,5. Apaga fogo na área. |
| Especial | Despertar da floresta | 80 | 6 s | 10 | 10 dias | Uma árvore adulta se levanta e luta por 90 s. Depois ela volta a ser árvore onde parou; se cair, vira toras. |

**Despertar da floresta** pede Mestre, Favor 80 e uma conversa com o espírito depois disso. A árvore usa a ficha do guardião com metade da vida. Árvore ancestral pode ser despertada, e perder uma custa 15 de Favor.

## 3. Mago de Fogo

| Nível | Magia | Brasa | Preparo | Alcance | Recarga | O que faz |
| ---: | --- | ---: | ---: | ---: | ---: | --- |
| 1 | Bola de fogo | 8 | 1,2 s | 10 | 3 s | Explode em raio 1,5, com dano de peso 1 e queimadura de 4 s. |
| 2 | Lança de fogo | 15 | 2 s | 14 | 8 s | Atravessa em linha de 14 blocos, com dano de peso 1,5 e metade da defesa ignorada. |
| 2 | Passo de brasa | 12 | 0,3 s | 8 | 20 s | O Mago some e reaparece em chão livre a até 8 blocos, sem atravessar parede fechada nem mudar de nível em mais de 2. |
| 3 | Muro de chamas | 30 | 2,5 s | 10 | 30 s | Como hoje: 7 blocos por 30 s; quem passa perde 30% da vida. |
| 3 | Égide de cinzas | 20 | 1 s | 8 | 25 s | Protege o Mago ou um aliado: segura 3 projéteis ou dura 15 s. Pedra de máquina de cerco gasta as três cargas de uma vez. |
| 4 | Esfriar a lava | 25 | 4 s | 10 | nenhuma | Como hoje: raio 4 vira basalto. |
| 4 | Coração da forja | 30 | 4 s | 4 | 1 dia | Uma forja ou fornalha trabalha 30% mais rápido e gasta metade do combustível por 4 horas. |
| 5 | Chamar a lava | 25 | 5 s | 10 | nenhuma | Como hoje: a boca adormecida repõe por 1 dia. |
| 5 | Voo da fênix | 60 | 4 s | 24 | 3 dias | Linha de 24 × 4: dano de peso 2 e queimadura nos inimigos; aliados na faixa recuperam 30% da vida em 6 s. |
| Especial | Acalmar o dragão | 50 | 8 s | | 5 dias | Como hoje, no ninho: Ira −20 com o Rubro dormindo ou calmo. |

**Acalmar o dragão** pede Mestre e ter visto o Rubro no ninho uma vez. **Coração da forja** não muda a qualidade da peça, só o tempo e o combustível. **Queimadura e fogo** seguem a regra de hoje: madeira queima, pedra e metal não.

**Voo da fênix, em aberto:** a prévia do chat de arte difere da tabela em duas coisas. A fênix tem 10 blocos de envergadura, voa uns 18 em linha e queima uma faixa de 8 × 2, que dá para esticar até 24 sem mudar a coreografia. E ela cura onde se desfaz, depois do rasante, em aliados fora da faixa. O Felipe decide ao ver o vídeo. Recomendação: curar onde ela se desfaz, em um círculo de raio 4 que o jogador escolhe, porque quem precisa de cura raramente está na linha dos inimigos. Tempos da prévia: 2,1 s até ela nascer, 4,3 s até o mergulho, impacto aos 5,0 s.

A Lança de hoje (8 de Brasa, 6 de dano, um alvo) vira a Bola de fogo do nível 1. O uso automático de hoje passa para ela.

## 4. Na luta

- A escolha usa a prioridade e as condições das fichas (BASE-5, 3.9): Raízes com 2 inimigos ou mais no círculo; Revoada em arqueiro ou feiticeiro; Pele de carvalho e Égide em aliado abaixo de 50% com inimigo em cima; Passo de brasa com 2 inimigos a até 2 blocos ou dentro de área marcada; Fênix com 4 inimigos ou mais na linha.
- Num esquadrão, os dois ficam na linha de trás e seguem o alvo do líder. Raízes e Muro só saem se não prendem nem cortam o avanço do próprio grupo.
- Vale também em viagem, no acampamento orc e contra criaturas. Isso fecha a D-026 para o Druida.
- Ajustes que a base de combate precisa: estados `preso` e `lento`, barreira temporária com vida, escudo com cargas, invocado com prazo e teleporte curto. Entram no primeiro lote que os usa.

## 5. Tela

Na ficha do aldeão, uma aba **Magias** só para os dois ofícios, pelo guia de interface. Cada linha: ícone, nome, custo, recarga que falta e o botão do modo. As que faltam aparecem apagadas com o nível que as libera. Em cima, a energia, a reserva e a experiência. Com o aldeão selecionado, as liberadas viram botões de ordem com alvo, e a área aparece no chão antes do clique. As frases seguem a regra de não explicar o óbvio.

## 6. Visual

Fonte: `rituais-todos.mp4`, `brasas-novas.mp4` e `fenix-BA.mp4`, com o pacote `Lote-3/magias` que o chat de arte vai fechar.

- Partículas pelo Particle System da Unity, em cubos, com tempo próprio. As marcações de alcance ficam no `CubeFx`.
- Um só lugar guarda os efeitos: cada magia reaproveita sistemas já criados, sem criar nem destruir objeto a cada uso.
- Teto de teste: 6 magias visíveis ao mesmo tempo, 4 000 partículas e até 1 ms por quadro na máquina do Felipe. Acima disso, as mais longe da câmera perdem primeiro as camadas extras.
- Luz: no máximo 4 luzes de magia com alcance curto. A distorção de calor das prévias da Bola, do Muro e do Chamar a lava fica de fora por enquanto, pela regra do Felipe de 27/12 (prévia igual ao jogo) e pelo custo.
- Acalmar fera: a prévia mostra o bicho chegar perto e sentar. No jogo, o lobo que vai ser domado faz isso; os outros param, abaixam a cabeça e vão embora, como manda a regra.
- O pacote das nove magias que já existem está em `Lote-3/magias` (json por magia, `sistemas.json` e `Ritual.cs.txt`). Vale a tabela de poses e a noite nova, não a luz ambiente dos vídeos antigos.
- Corpo na pose de 30 quadros por segundo entra com a normalização geral, depois.

## 7. Save

Por aldeão: modo de cada magia, reserva, recargas e se a especial foi liberada. No mundo: barreiras, égides, lobos, árvore desperta, nuvem e forja encantada, com o prazo de cada um. Salvar no meio do preparo cancela a magia e devolve o custo.

## 8. Lotes

| Lote | O que entra | Depende de |
| ---: | --- | --- |
| 1 | Níveis, experiência, três modos, reserva, aba Magias, com os poderes de hoje | Telas novas da ficha (prontas) |
| 2 | Bola, Lança, Muro e Passo de brasa em fichas | Mago em ficha (BASE-5, fase 6) |
| 3 | Raízes, Revoada, Espinheiros e Pele de carvalho | Lote 2 |
| 4 | Égide, Coração da forja e Voo da fênix | Lote 2 |
| 5 | Alcateia, Tempestade e as duas especiais | Lote 3; guardião em ficha (BASE-5, fase 3) |
| 6 | O visual aprovado das 20, com medida de custo | Pacote `Lote-3/magias` |

O visual das nove magias que já existem entra logo depois do lote 1.

## 9. Aceite

1. Quem termina o rito só tem as magias do nível 1, e cada nível libera exatamente as da tabela.
2. Os três modos valem para cada magia, e a reserva segura o automático.
3. No automático, nenhum fogo sai com madeira da vila na área.
4. Raízes prendem orc comum por 4 s e só deixam lento o chefe e o bicho grande.
5. Orcs quebram ou contornam os Espinheiros, e um ataque não fica parado para sempre diante deles.
6. O Passo de brasa nunca põe o Mago dentro de bloco, na lava, na água funda ou atrás de parede fechada.
7. A Égide segura exatamente 3 projéteis.
8. A fênix fere só inimigos e cura só aliados.
9. A árvore desperta volta a ser árvore, salva e carrega no meio do prazo.
10. O Coração da forja não muda a qualidade da peça.
11. A mesma luta com o mesmo save dá o mesmo resultado.
12. Com 6 magias na tela e 100 aldeões, o custo fica no teto da seção 6.

## 10. Fora

Classe secreta que junta os dois ofícios e outras escolas de magia: ideia do Felipe guardada para depois.
