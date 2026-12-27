# Para quando você voltar

Tudo aqui espera você ou o chat de arte. Nada disto para o resto do trabalho: onde faltava resposta, o jogo segue com o valor da coluna "Enquanto isso". Atualizado em 27/12/2026, 9h15.

## 1. Decisões rápidas

| # | Pergunta | O que eu recomendo | Enquanto isso |
|---|---|---|---|
| 1 | No Reinado, o governante pode deixar o cargo em vida? Quem assume? | Pode. O herdeiro assume na hora; sem herdeiro, você nomeia e a vila passa pelos "Tempos incertos". | O botão fica apagado, com o motivo. |
| 2 | A câmera pode se afastar até entrar na neblina? | Não. O limite fica na distância que o jogo desenha. | Sem limite novo. |
| 3 | Voo da fênix: a cura vale para quem está na faixa do rasante, ou para quem está onde ela se desfaz? O chat de arte mostra o vídeo. | Onde ela se desfaz, em um círculo que você escolhe. | Essa magia ainda não entra no código. |
| 4 | O decreto Racionamento quase não poupa pão, porque uma refeição de pão já enche a pessoa. Ele deve gastar menos do estoque? | Sim: 1 em cada 4 refeições não gasta nada. | A mesma comida enche mais, e o que passa se perde. |
| 5 | Na feira dá para revender o mesmo lote com lucro quantas vezes quiser no dia. Põe um limite? | Sim: 3 lotes por mascate em cada feira. | Sem limite. |
| 6 | A geração nova vira o padrão? | Só depois de você andar por alguns mundos dela. Os mapas e os números vêm para cá quando a parte atual terminar. | O padrão continua o de hoje. |

## 2. Para ver e ouvir

Os itens de 1 a 5 você pode responder direto no chat de arte.

| # | O que é | Onde está |
|---|---|---|
| 1 | **Voo da Fênix completo.** Aprova? A pergunta da cura está na seção 1. | `voo-da-fenix.mp4` e `voo-da-fenix-jogo.mp4`, em `D:\Projetos\stonehearth\Captures\Arte` |
| 2 | **Acalmar fera, o bicho indo embora.** Prévia curta, porque essa pose não existia. | `Modelos-Astra\Lote-3\magias\acalmar-fera-vai-embora.mp4`, na mesma pasta |
| 3 | **Fim das magias:** seis finais. Pode responder um por um. | `fim-das-magias.mp4`, na mesma pasta |
| 4 | **Carvalho que ganha vida:** A, B ou C? O chat de arte recomenda a A, a mais forte desperta. A B é a que mais parece árvore quando está parada. | `carvalho-desperto-opcoes.png`, na mesma pasta |
| 5 | Erupção de magma do Rubro, segunda versão. Você ainda não comentou. | `rubro-v2-3.mp4`, já enviado |
| 6 | Teste de som: quais músicas e efeitos você gostou. O acabamento de som começa por aqui. | `D:\Projetos\stonehearth-som\ouvir\ouvir.html` |
| 7 | Lareira da praça, chama da capital e troféu da galhada. São modelos meus, provisórios. | No jogo |

## 3. Para fazer no chat de arte

O pedido pronto está em `PROMPT_ASTRA_LOTE_3.md`. O mais importante, em ordem:

1. **Cinco ícones de balão do combate:** Troca, Cuidado, Aqui, Ferido e Recuar.
2. **As sete peças lendárias:** o desenho de cada uma, para você aprovar.
3. **62 ícones de itens** que hoje usam um emprestado. A lista está em `specs/LACUNAS.md`, linha I-038.
4. **Guardião menor da floresta**, porque as versões anteriores foram recusadas.
5. **Vida da vila:** barril e cantil, aldeão velho, lápide, carroça quebrada e gaiola de galinha.
6. **Pântano, montanhas congeladas e vulcão:** as criaturas e peças que ainda são cubos.

## 4. O que decidi por você

Escolhas de regra que fiz para não parar. Se discordar de alguma, é só dizer o número.

**1. Contratar mestres de outras vilas** (`specs/EXTRA-12-contratar-mestres.md`):
- O contrato dura 15 dias e custa 150 moedas o Especialista ou 300 o Mestre.
- Quem trabalha perto do Mestre aprende três vezes mais rápido.
- No fim você renova, convida para ficar ou deixa ir.
- O "mestre visitante" de 120 moedas sai do jogo, porque o contrato ocupa o lugar dele.

**2. As 20 magias do Druida e do Mago** (`specs/EXTRA-13-magias-do-druida-e-do-mago.md`). Você aprovou o visual, os níveis e os três modos. Eu fechei o resto:
- Usar magia dá experiência, então o Druida e o Mago sobem de nível usando os poderes.
- Quem termina o rito começa só com as magias do nível 1. Hoje ele já sai com todos os poderes.
- No automático, o Mago nunca solta fogo perto da madeira da vila. Por ordem sua, solta.
- O Despertar da floresta pede Mestre, Favor 80 e uma conversa com o espírito. Acalmar o dragão pede Mestre e ter visto o Rubro no ninho.
- Em Acalmar fera, só o lobo que vai ser domado chega perto e senta, como na prévia. Os outros bichos param, abaixam a cabeça e vão embora.
- Custos, danos e tempos de recarga são números de teste.

**3. Cômodo e Sobrado voltaram ao menu Construir.** Tinham saído em 17/12, mas estão na prancha de telas que você aprovou em 22/12. Se quiser só parede, piso e telhado soltos, eu tiro de novo.

**4. Clãs orcs, etapas 1 e 2** (`specs/EXTRA-11-clas-orcs.md`):
- O bando do clã que migra ficou menor: no máximo 6 orcs, ou 9 no Desafiador. Antes podiam vir até 14 de uma vez.
- O acampamento fica a uns 170 blocos, mas a patrulha ronda a partir de um ponto a 74 blocos do estandarte, para o começo do jogo continuar perigoso.
- O prazo para resgatar um cativo ganha 2 horas a cada 100 blocos de distância, e o do estandarte ganha 1 dia a cada 300.
- Nos 3 mundos em que não dá para chegar andando, o seu grupo chega com escada, gastando de 4 a 10 toras. Por isso os 150 blocos ficam, e tirei essa pergunta da lista.

**5. Queda do Rubro, os números** (as animações são as que você aprovou):
- O cone de fogo alcança 8 blocos e o baque pega um círculo de raio 4. Os dois aparecem marcados no chão antes.
- Quem o fogo já feriu não leva também o dano do baque.
- Com a queda nova, a luta ficou mais fácil: na cena de teste morre 1 dos 7 aldeões, e antes morriam 4. Se quiser o dragão mais perigoso, eu aumento o dano.
