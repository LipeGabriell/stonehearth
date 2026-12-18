# Horizonte 4 · prometido × entregue

Conferido no código em 18/12. "Prometido" vem de `DIRECAO_DE_ALINHAMENTO.md` (seção 4.5 e seção 5, Horizonte 4) e do detalhe em `DIRECAO_DE_FANTASIA_E_REGIOES.md`. Nada aqui foi visto em jogo; o estado é o que o código e os testes de regra mostram.

Objetivo do horizonte: expandir o teto de descoberta sem quebrar a base mecânica.

Regras que os documentos já fixam e que valem para toda especificação daqui:

- **Sem tecnomagia.** Máquina e produção continuam sendo engenharia mecânica. A magia fica nas habilidades de aldeões raros.
- **Magia rara e ligada à região.** Um mago vem de explorar um lugar difícil e de construir algo específico; não é ofício de bancada.
- **Toda região especial dá uma possibilidade nova de jogo**, não só recursos novos.
- **O jogo continua sendo de vila.** O mago precisa de casa, o alquimista de bancada, o dragão ameaça caravana e rebanho.
- **Evento mundial muda o mundo**, não é só aviso.

## Entregue

| Prometido | Onde está | Observação |
| --- | --- | --- |
| Base subterrânea: salões, túneis e lagos | `Karst.cs` | Um salão por célula de 144 blocos (72% de chance), ligado ao vizinho por túnel; teto de 10 a 28 abaixo do chão; claraboia em 45%; lago em 55%; toda caverna tenta abrir uma boca numa encosta. Testado. |
| Luz de caverna | `CaveLight.cs` | Só visual: escurece a 3 blocos do céu aberto. |
| Cogumelo comestível em caverna | `TerrainGenerator.MushroomColumn`, item `Mushroom` | 1 em cada 20 colunas de caverna. É comida. |
| Cultivo de cogumelo no escuro | `RegionalDiscovery` | O cartógrafo explora a caverna descoberta e planta: 2 cogumelos, 0,75 dia, chão seco com teto, até 4 cultivos; inundado, para. |
| Minério por profundidade | `Geology.cs` | Carvão, cobre e estanho rasos; ferro perto de 20; prata de 36 a 80; ouro de 50 para baixo. |
| Descoberta de caverna | `CaveDiscovery.cs` | Aviso na primeira vez que um aldeão vê um salão; vira um lugar que o cartógrafo pode explorar. Sem recompensa material. |
| Horto de altitude | `RegionalDiscovery.Highlands` | Em encosta fria: 2 ervas, 1,25 dia, dá arbusto de frutas; sem colete, o cartógrafo pega resfriado. É o único uso de frio como risco. |

## Parcial

| Prometido | O que existe | O que falta |
| --- | --- | --- |
| Cavernas profundas e antigas, em camadas | Um nível só de salões | Não há camada profunda nem antiga. O que muda com a profundidade é só o minério. |
| Alquimia | Chá de ervas (cura resfriado), atadura, e uma "infusão" de 2 cogumelos que dá chá | Sem alquimista, sem bancada, sem poção. Nenhuma receita de oficina usa cogumelo. |
| Minérios que pedem ferramenta melhor | Ferramenta de ferro é mais rápida | Nenhum minério exige ferramenta; prata e ouro não têm uso (pendência antiga). |
| Montanhas congeladas | Bioma Frio (grama fria, pinheiro, neve na rocha) e neve acima da altura 81 | É só aparência. Não há temperatura: só o pensamento de frio na neve e o resfriado. Sem recurso, criatura nem risco próprios. |
| Regiões com identidade | Três biomas: Temperado, Deserto, Frio; nota de fauna e minério por região | A nota de fauna é sorteio, não contagem. Nenhuma região tem mistério, perigo ou recompensa só dela. |
| Monumentos e projetos coletivos | Estátua e fonte (pontos de rank e pensamento bom), santuário (exigido para subir de nível) | Nenhum projeto de várias etapas. |

## Não entregue

| Prometido | Estado |
| --- | --- |
| Cristais | Não existem, nem como bloco nem como item. |
| Ruínas, relíquias e conhecimento achado | Nada. |
| Criaturas que reagem à luz | Nada: no subsolo não há criatura nenhuma. |
| Floresta ancestral | Não existe. Floresta densa é só variação de densidade de árvore. |
| Pântano corrompido | Não existe. |
| Vulcão e lava | Não existem. |
| Dragão territorial | Nada. As criaturas do jogo são cervo, coelho, lobo, urso, rebanho e orcs. |
| Magia: Mago de Fogo, Druida | Nada. Todos os ofícios são mundanos. |
| Eventos mundiais: erupção, corrupção, migração de dragões e de orcs, meteoros | Nada. Há seis encontros de uma vez só e o clima. |

## Como ler esta lista

Ao contrário do Horizonte 3, aqui quase tudo é novo. O que existe é a base para a primeira região: salões, túneis, lagos, luz de caverna, cogumelo e o cultivo dele. Por isso os próprios documentos mandam começar pelas cavernas.

Três coisas pesam mais que as outras, e convém decidir antes de especificar:

1. **Criatura nova é o item mais caro.** Cada uma pede modelo, animações sem sobreposição, comportamento e combate. O horizonte promete mais de uma dúzia. A recomendação é uma criatura por região, e o dragão.
2. **Região nova mexe no gerador de mundo.** Saves são descartáveis, então isso é permitido, mas cada bioma novo é terreno, flora, cor e teste de geração.
3. **Lava é um fluido novo.** O jogo tem simulação de água; lava que escorre e queima é outro sistema. Dá para ter vulcão com lava parada, que só fere quem encosta.

## Especificações que fecham o horizonte

Na ordem que os documentos pedem, com o que cada uma introduz:

1. **Cavernas profundas.** Segunda camada de salões, cristais (luz), cogumelo luminoso, uma criatura que foge da luz, ruínas com conhecimento achado. Depende só do que já existe.
2. **Alquimia.** Alquimista, bancada, e poucas poções com efeito claro. Usa os ingredientes das cavernas e dá destino a ervas e cogumelos. Vai junto ou logo depois de 1.
3. **Montanhas congeladas.** Frio como mecânica (roupa, abrigo, tempestade que isola), recursos e uma criatura. Aproveita o bioma Frio e a neve que já existem.
4. **Pântano corrompido.** Água que adoece, ingredientes de alquimia, a corrupção como coisa que se espalha e pode ser detida. Depende de 2 e de H2-5 (doença).
5. **Floresta ancestral e o Druida.** Árvores gigantes, espíritos com quem se negocia ou se briga, e o primeiro mago. Depende de H3-2 pela forma de negociar.
6. **Vulcão, dragão e o Mago de Fogo.** O topo do jogo: lava, recursos ígneos, o dragão como dono de um território, e o segundo mago.
7. **Eventos mundiais.** Erupção, corrupção, migração e meteoros. Por último, porque cada um usa uma região acima.
