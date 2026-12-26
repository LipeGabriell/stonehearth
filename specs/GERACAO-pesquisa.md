# Geração do mundo: resumo da pesquisa (26/12)

Pergunta: como gerar um mundo finito, geograficamente coerente e bom de jogar, com erosão por água, vento, gelo e gravidade, num PC comum. Foram lidas 24 fontes; as 25 afirmações conferidas tratam quase só de erosão e rios. Clima, biomas, vento, gelo, vulcão, patamares e jogabilidade não tiveram fonte conferida: o que está aqui sobre eles é proposta de projeto.

## O que ficou de pé

- **Desenhar o soerguimento, não o relevo.** Diz-se onde a terra sobe e a erosão fluvial cria vales e rios. Manchas de valor quase constante com borda deformada dão vales mais naturais que rampas lisas. ([Schott e outros, 2023](https://aparis69.github.io/public_html/projects/schott2023_Uplift.html); [Cordonnier e outros, 2016](https://www.cs.purdue.edu/homes/bbenes/papers/Cordonier16CGF.pdf))
- **Corte pela área drenada, implícito.** Aceita passos grandes; montanhas prontas por volta de 50 iterações; convém ir da grade grossa à fina. ([Cordonnier 2016](https://www.cs.purdue.edu/homes/bbenes/papers/Cordonier16CGF.pdf); [Jain e outros, 2024](https://people.cs.uct.ac.za/~Jgain/wp-content/papercite-data/pdf/jain2024.pdf))
- **As bacias se resolvem dentro do laço.** Sem isso, num terreno de teste cerca de 80% da vazão não chegou à saída. ([Jain e outros, "unificado", 2024](https://www.cs.purdue.edu/homes/bbenes/papers/Arymaan24ToG.pdf)) O método usado é o Priority-Flood, com desempate por ordem de chegada para repetir igual. ([Barnes e outros, 2014](https://arxiv.org/pdf/1511.04463))
- **Só o corte não basta.** Ele não faz planície, delta nem encosta; é preciso somar deposição e talude. Um mundo de 1,5 a 3 km fica abaixo da escala em que o método foi validado: trata-se o mundo como uma região maior em miniatura. ([Cordonnier 2016](https://www.cs.purdue.edu/homes/bbenes/papers/Cordonier16CGF.pdf); [Jain "unificado", 2024](https://www.cs.purdue.edu/homes/bbenes/papers/Arymaan24ToG.pdf); [Tzathas e outros, 2024](https://diglib.eg.org/handle/10.1111/cgf15033))
- **Águas rasas em grade (tubos virtuais)** servem para acabamento local, não para organizar a drenagem do mundo. ([Št'ava e outros, 2008](https://www.cs.purdue.edu/homes/bbenes/papers/Stava08SCA.pdf); [Salamin e Szénási, 2024](https://szfi.nik.uni-obuda.hu/storage/app/media/szakirany-publikaciok/salamin_szenasi.pdf))
- **Rios primeiro, relevo depois** garante o escoamento, mas perde em naturalidade: plano B. ([Génevaux e outros, 2013](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf); [Red Blob Games](https://redblobgames.com/x/1723-procedural-river-growing))
- **Chuva numa varredura só na direção do vento** (evapora no mar, chove ao subir a serra, seca atrás), como no mapgen4. ([texto](https://www.redblobgames.com/maps/mapgen4), [código](https://raw.githubusercontent.com/redblobgames/mapgen4/main/map.ts))
- **Lugares obrigatórios** vêm do plano, e o ponto exato é o melhor candidato do mapa pronto; sortear às cegas falha às vezes. ([mapas de estratégia, 2010](https://www.um.edu.mt/library/oar/bitstream/123456789/81279/1/Towards_multiobjective_procedural_map_generation_2010.pdf); [The Riftbreaker](https://www.gamedeveloper.com/design/systematic-chaos-procedural-map-generation-in-the-riftbreaker); [mod do Valheim](https://thunderstore.io/c/valheim/p/NickPappas/Location_Placement_Accelerator/))

Outras lidas: [WorldEngine](https://github.com/esampson/worldengine) (não tem sombra de chuva de fato), [serpenteio em erosão por partículas](https://nickmcd.me/2023/12/12/meandering-rivers-in-particle-based-hydraulic-erosion-simulations/), [Schott 2024](https://aparis69.github.io/public_html/projects/schott2024_Erosion.html), [Veloren](https://veloren.net/devblog-43).

## O que a pesquisa não respondeu

Como fazer patamares sem criar poças falsas, que distância entre frio e deserto parece natural num mundo de 1,5 km, e como outros jogos medem a qualidade de um mundo.
