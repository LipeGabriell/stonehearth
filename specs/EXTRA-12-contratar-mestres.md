# EXTRA-12 · Contratar mestres de outras vilas

O Felipe aprovou a direção em 22/12 e confirmou em 26/12 ("valem as sete"). Os números e as regras abaixo foram fechados pelo Claude e estão em `PARA-O-FELIPE.md` para ele rever. **Nada disto está implementado.**

## O que existe hoje (lido em 27/12)

- Cada vila vizinha tem até 12 moradores conhecidos (`TownResident`), com nome, rosto, ofício, amizade e nível de 0 a 3. O nível 3 chega aqui com 1 500 de experiência (Especialista). **Nenhum vizinho é Mestre.**
- **Vir morar de graça:** com amizade 0,6 e 3 visitas, um morador pode pedir para morar na vila (`Towns.cs`).
- **Mestre visitante:** um gasto de 120 moedas, sem pessoa conhecida.

## Regras

1. **Quem é Mestre.** Cada vila com prosperidade 0,6 ou mais tem no máximo um Mestre: o artesão de nível 3 há 20 dias passa ao nível 4 (3 500 de experiência). Guardas e mercadores não contam.
2. **Quem dá para contratar.** Um artesão de nível 3 ou 4, de vila com relação 0,35 ou mais (amigos), sem guerra nem rixa com você. Um contratado por vila e no máximo dois ao mesmo tempo.
3. **Contrato de 15 dias.** Preço na assinatura: 150 moedas o Especialista, 300 o Mestre. Descontos: 10% com tratado e 10% com amizade de 0,6 ou mais. Chefe ganancioso cobra 25% a mais.
4. **Como se contrata.** Pela ficha do morador ou pela ficha da vila, com um emissário que leva as moedas. O contrato vale quando ele chega lá. Se o emissário é atacado e cai, as moedas ficam no chão, como qualquer carga.
5. **A viagem.** O contratado vem a pé com o emissário, como grupo em viagem. Aparece no mapa e pode sofrer emboscada. Os 15 dias contam da chegada.
6. **Na vila.** Vive como morador: dorme, come, trabalha no ofício dele e pode receber pedido reservado. Precisa de cama livre; sem ela, o botão fica apagado com "sem cama livre". Não luta, não viaja, não troca de ofício, não casa e não conta para o rank.
7. **Ensina.** Quem é do mesmo ofício e trabalha a até 8 blocos dele aprende em dobro com o Especialista (regra de hoje) e em triplo com o Mestre. As peças que ele faz levam o nome dele.
8. **A vila dele sente falta.** O item que ele produz some do comércio de lá até ele voltar. A ficha avisa antes de contratar.
9. **No fim.** Um dia antes, um aviso com três respostas: **Renovar** (mais 15 dias, mesmo preço), **Convidar para ficar** (amizade de 0,8 ou mais, o dobro do preço do contrato) ou **Deixar ir**. Sem resposta, ele vai embora a pé.
10. **Amizade.** Cada contrato cumprido dá +0,15 com ele e +0,05 com a vila.
11. **Se ele morre ou é sequestrado.** Morte: −0,20 de relação com a vila. Sequestro: valem as regras de resgate; sem resgate, conta como morte. Se faltar comida ou cama por 2 dias seguidos, ele vai embora mais cedo, sem devolver as moedas.
12. **Relação que cai abaixo de 0,35** durante o contrato: ele termina o prazo, sem renovação. Guerra: vai embora na hora.
13. **O mestre visitante de 120 moedas sai do jogo.** O contrato ocupa o lugar dele. Vir morar de graça continua para moradores de nível 0 a 2.

## Tela

Sem tela nova. Na lista de moradores da vila vizinha, quem pode ser contratado mostra ofício, nível, preço e o que a vila dele perde. Na ficha do aldeão, a linha "Contratado, faltam N dias". Segue o guia de interface.

## Save

Contrato: vila, morador, chegada, fim e preço. O contratado é um aldeão comum com a marca do contrato, então o resto já é salvo.

## Aceite

1. Contratar gasta as moedas só quando o emissário chega, e o contratado aparece andando na estrada.
2. O aprendiz perto do Mestre ganha o triplo de experiência; longe, o normal.
3. O item dele some do comércio da vila de origem e volta com ele.
4. As três respostas do fim funcionam, e a falta de resposta também.
5. Morte, sequestro, guerra e falta de cama seguem as regras 11 e 12.
6. Salvar e carregar em cada etapa (ida, trabalho, volta) não muda nada.
7. Nenhum ofício, luta, viagem ou casamento aceita o contratado.

## Ordem e dependências

Um lote de regra e um de tela. Entra depois da EXTRA-7, que mexe na mesma janela do vizinho, e de "vila vizinha como lado próprio" (F-022).
