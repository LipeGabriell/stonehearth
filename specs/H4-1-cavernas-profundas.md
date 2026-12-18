# H4-1 · Cavernas profundas

Depende só do que já existe (`Karst.cs`, `CaveLight.cs`, `CaveDiscovery.cs`, `RegionalDiscovery`). Usa âncoras (BASE-1) para as criaturas existirem só onde há gente ou câmera. A alquimia (H4-2) usa o que sai daqui.

## Decisão

Até onde descer e com quanta luz. O fundo tem o que não existe em cima: cristal, cogumelo luminoso, ruínas com conhecimento. E tem o que só ataca no escuro. Descer pede velas, lamparinas e gente armada; iluminar um salão inteiro é uma obra.

## Laço

Um mineiro acha uma fenda que desce → o jogador manda um grupo com luz → o salão profundo aparece aos poucos, só onde a luz chega → rastejantes rondam a borda do claro → o grupo ilumina, limpa o ninho, minera cristal, colhe cogumelo luminoso → num salão há uma ruína selada: abrir acorda a sentinela e dá um conhecimento novo.

## Estado hoje

- `Karst.cs`: um nível de salões (grade de 144 blocos, 72% de chance, teto de 10 a 28 abaixo do chão), túneis entre vizinhos, claraboia, lago, boca na encosta. Só nos estilos Natural e Highlands.
- `CaveLight.cs`: luz de 0 a 3 pela distância ao céu aberto. Só visual.
- Cogumelo comum em 1 de cada 20 colunas de caverna; cultivo pelo cartógrafo.
- Peças de luz: Lamparina e Poste de luz (1 tora e 1 carvão). Item Vela (de cera), sem uso.
- No subsolo não há criatura nem nada que dependa de luz.

## Parte A · Geração

### A camada profunda

Uma segunda camada de salões, em `Karst.cs`, com grade própria:

| | Salão de hoje | Salão profundo |
| --- | --- | --- |
| Grade | 144 blocos | 216 blocos |
| Chance por célula | 72% | 50% |
| Teto abaixo do chão mais baixo | 10 a 28 | 48 a 72 |
| Raio | 14 a 30 | 24 a 44 |
| Altura da cúpula | 8 + 0,4 × raio | 12 + 0,5 × raio |
| Lago | 55% | 75% |
| Claraboia e boca na encosta | Sim | Nunca |

- Só é gerado onde há pelo menos 12 blocos de rocha entre o chão dele e a rocha-mãe; senão a célula fica sem salão.
- **Fenda:** cada salão profundo é ligado ao salão de cima mais próximo (até 300 blocos) por um túnel que desce em degraus de 2, raio de 2 a 3. Sem salão de cima ao alcance, é ligado a outro salão profundo; sem nenhum, não é gerado. Não existe salão profundo sem caminho a pé.
- Salões profundos vizinhos (até 350 blocos) se ligam por túnel, como os de cima.
- Subir a versão do gerador. Saves antigos não importam.

### O que nasce lá

| Coisa | Onde | Quanto |
| --- | --- | --- |
| **Cristal** (bloco novo) | Em aglomerados de 3 a 7 blocos no chão e nas paredes de salão profundo | 3 a 6 aglomerados por salão |
| **Cogumelo luminoso** (bloco novo) | No chão, a até 4 blocos de água de lago profundo | 6 a 14 por salão com lago |
| Cogumelo comum | Como hoje, também nos profundos | |
| Estalactite (`Dripstone`) | Como hoje | |
| **Ninho** de rastejantes (bloco novo, 2 × 2) | No ponto do salão mais longe da fenda | 1 por salão profundo, em 70% deles |
| **Ruína** | Ver Parte D | Número fixo por mundo (6, 8 ou 10), cada uma num salão diferente: BASE-4 |

O minério continua vindo de `Geology.cs`, sem mudança; ouro e prata já ficam nessa profundidade.

## Parte B · Luz como regra

Hoje a luz é pintura. Passa a existir uma pergunta de jogo: **este ponto está no claro?**

Um ponto está no claro se vale uma destas:

1. `CaveLight` ali é 1 ou mais (perto do céu aberto).
2. Está dentro do raio de uma fonte de luz, com linha livre até ela (a mesma conta de `Combat.Sees`).

| Fonte | Raio (blocos) | Observação |
| --- | --- | --- |
| Vela na mão | 4 | Ver abaixo |
| Lamparina (peça, existe) | 7 | |
| Poste de luz (peça, existe) | 9 | |
| Fogueira | 9 | |
| Lampião de cristal (peça nova) | 12 | Pede o conhecimento da ruína |
| Aglomerado de cristal | 3 | Some quando minerado |
| Cogumelo luminoso | 2 | |

- A conta é guardada por célula e refeita quando uma fonte entra, sai ou anda; não a cada quadro.
- **Vela na mão:** todo aldeão que entra em caverna (qualquer salão ou túnel sem `CaveLight`) pega 1 vela do estoque antes, se houver. A vela dura 1 dia de jogo aceso; apagada, ele volta para buscar outra quando acabar a tarefa. A receita de hoje fica (1 cera → 2 velas). É o uso que a vela não tinha.
- Sem vela no estoque, ele entra assim mesmo.

**No escuro** (fora do claro, em caverna):

| Efeito | Valor |
| --- | --- |
| Trabalho | 30% mais lento |
| Pensamento "No escuro" | −5 enquanto durar |
| Visão de inimigo | 3 blocos em vez do normal |
| Rastejante | Pode atacar |

O desenho acompanha: o que está fora do claro e fora da vista de um aldeão aparece escuro, como hoje nas partes fundas; cristal e cogumelo luminoso brilham.

## Parte C · Criaturas

Regras comuns:

- Só existem em salão carregado (BASE-1). Com o salão descarregado, cada salão guarda apenas números: quantos rastejantes, se o ninho está de pé, se a sentinela foi acordada ou morta.
- O jogador só as vê quando um aldeão as vê (a regra dos orcs).
- Lutam pelas regras de combate da vila.

### Morcego

Figurante. De dia fica no teto dos salões de cima; ao anoitecer sai em bando pela boca da caverna e volta ao amanhecer. Não ataca, não é atacado. Foge de luz a 5 blocos. Serve de aviso: boca de caverna com morcegos tem salão atrás.

### Rastejante

A criatura que evita a luz.

| | |
| --- | --- |
| Onde vive | Salão profundo com ninho: 2 a 4 por ninho |
| Vida, ataque, defesa | 16, 2, 0,5 |
| Passo | Rápido (4,0), sobe degraus de 2 |
| Luz | Nunca entra no claro. Fica rondando a 2 blocos da borda. |
| Ataque | Ataca qualquer aldeão que esteja no escuro a até 14 blocos. Se o alvo entra no claro, desiste e recua. |
| Quando ferido no claro | Não acontece: arqueiro e fundeiro acertam-no do claro, e ele foge para fora do alcance. |
| Vela | Aldeão com vela está no claro (raio 4), mas a vela **apaga** se ele cai ou luta corpo a corpo por mais de 10 s. |
| Ninho | Repõe 1 rastejante por dia, até o teto. Destruir o ninho (20 s de picareta, no claro ou não) acaba com a reposição. |
| O que deixa | Glândula de rastejante (item novo, ingrediente de H4-2), 1 em cada 2 mortos |
| Sai do salão? | Não. Não sobe a fenda. |

### Peixe cego

Não é criatura desenhada. Pescar em lago de salão profundo dá **Peixe cego** (item novo: comida comum, e ingrediente de H4-2) em vez de peixe.

### Sentinela de pedra

A guardiã da ruína. Ver Parte D.

| | |
| --- | --- |
| Vida, ataque, defesa | 80, 4, 3 |
| Passo | Lento (1,6); não sobe degrau de 2 |
| Luz | Indiferente |
| Comportamento | Dormente, parada junto à arca. Acorda quando a porta da ruína é aberta. Ataca quem estiver dentro do salão e não sai dele. Com o salão vazio por 1 dia, volta a dormir no lugar, com a vida cheia. |
| O que deixa | 6 tijolos de pedra e 1 **Coração de pedra** (item novo; ingrediente de H4-2 e peça do monumento abaixo) |

## Parte D · Ruínas e conhecimento

### A ruína

Uma sala de 9 × 9 por 5 de altura, de tijolo de pedra escuro (`StoneBrickDark`), encostada na parede do salão, com:

- uma **porta de pedra** (peça nova, 2 de altura) selada: abrir leva 30 s de picareta e não pode ser desfeito;
- a **sentinela**, dormente;
- uma **arca antiga** com 1 relíquia e 1 **tábua** de conhecimento.

### Conhecimento achado

Cada tábua, levada ao estoque da vila, libera para sempre uma coisa que não se obtém de outro jeito. A ordem é fixa: a primeira ruína aberta dá a primeira, e assim por diante; passada a lista, a arca só tem relíquia.

| # | Tábua | Libera |
| --- | --- | --- |
| 1 | Do lampião | **Lampião de cristal:** peça de luz, raio 12. Pedreiro, 1 cristal, 2 pedras. |
| 2 | Do alambique | A **bancada de alquimia** e o ofício de Alquimista (H4-2). |
| 3 | Da lente | **Lente de cristal:** peça que se monta numa balista (Engenheiro, 2 cristais, 1 barra de ferro): alcance +25%. É óptica, não magia. |
| 4 | Do mapa | Todos os salões profundos e ruínas da região da vila e das 8 vizinhas aparecem no mapa. |
| 5 | Do sino | **Sino de prata:** peça (Ferreiro, 4 barras de prata, 2 toras). Tocado pelo vigia no aviso de ataque, acorda e convoca todos na hora; a milícia chega armada 30% mais rápido. Dá uso à prata. |
| 6 | Da coroa | **Ourivesaria:** o Ferreiro faz joias de ouro (2 barras de ouro → 1 joia; vale 60 moedas; presente em dobro para vizinhos, H3-2). Dá uso ao ouro. |

Barra de prata e de ouro: fundição como a do ferro, se ainda não existir.

### Relíquias

Item **Relíquia** (5 aparências sorteadas, mesmo item). Três destinos:

- vender: 120 moedas;
- dar a um vizinho: vale 200 em presente;
- expor num **pedestal** (peça nova, Pedreiro, 4 tijolos de pedra): cada relíquia exposta soma 30 pontos ao rank da vila e dá o pensamento "Vi uma relíquia" (+3) a quem passa, uma vez por dia.

### Cristal

- Só se minera com **picareta de ferro**. Com outra, o motivo aparece no bloco. É o "minério que pede ferramenta melhor".
- 1 bloco dá 1 **Cristal** (item).
- Usos aqui: lampião e lente. Outros: H4-2 e os magos (H4-5, H4-6).
- Não renasce.

### Cogumelo luminoso

- Colhido como o comum. Dá 1 **Cogumelo luminoso** (item): não é comida; é ingrediente (H4-2).
- **Cultivo:** pela regra do cultivo de cogumelo de hoje, com duas condições a mais: no escuro natural (sem `CaveLight`) e a até 4 blocos de água. Luz de vela e de lampião não atrapalham. Cresce em 1,5 dia.

## Descoberta e mapa

- `CaveDiscovery` passa a distinguir salão comum, salão profundo e ruína, com avisos próprios.
- No mapa (H3-5), camada de recursos: bocas de caverna, salões achados, fendas, ninhos de pé, ruínas abertas e fechadas. Só o que foi visto.

## Save

Por salão profundo: descoberto; rastejantes vivos; ninho de pé; ruína aberta; sentinela (dormente, acordada, morta, vida). Tábuas já achadas. Relíquias expostas. Vela de cada aldeão (acesa e quanto resta). Cristal e cogumelo minerados são edições de voxel, salvas como qualquer outra.

## Tela

- Aviso de fenda achada, de salão profundo, de ruína; "Algo se move no escuro" na primeira vez que um rastejante é visto.
- Ficha do aldeão: vela (quanto resta) e o estado "No escuro".
- Uma sobreposição de luz, ligada por botão junto às camadas de corte de altura: mostra o claro e o escuro do nível visível, para planejar onde pôr lamparina.
- Janela de conhecimento achado, com o que libera.
- Mockup antes do código para a sobreposição de luz e a janela de conhecimento.

## Bordas

- Mineiro cava e fura o teto de um salão profundo: vira uma entrada a mais; a luz do céu não chega (não há claraboia); os rastejantes continuam sem sair.
- Salão profundo inundado por obra do jogador: rastejante não nada; ninho submerso para de repor.
- Jogador ilumina o salão inteiro: os rastejantes ficam presos nos túneis escuros que restarem; sem nenhum ponto escuro ao alcance, ficam parados no ninho e podem ser mortos à distância.
- Aldeão sozinho no escuro e a vela acaba: tenta voltar ao claro mais perto antes de qualquer tarefa.
- Posto fundado dentro de um salão: permitido; vale tudo de H2-1.
- Porta de ruína aberta sem lutadores por perto: a sentinela acorda do mesmo jeito; o aviso de confirmação diz "Algo guarda este lugar".
- Tábua perdida (quem a carregava morreu): fica no chão e pode ser buscada.
- Mundo sem profundidade para a segunda camada em parte nenhuma (estilo Patamares): o horizonte inteiro de cavernas fica fora; anotar no relato quais estilos têm salão profundo.

## Arte

Blocos: cristal (3 tons, facetado em blocos, brilha), cogumelo luminoso, ninho, tijolo antigo com musgo. Peças: porta de pedra (selada e aberta), arca antiga, pedestal com relíquia (5 relíquias), lampião de cristal, lente na balista, sino de prata. Criaturas: morcego (voo e pendurado), rastejante (andar, rondar, atacar, fugir, morrer), sentinela de pedra (dormente, levantar, andar, golpe, desabar). Na mão: vela. Tudo com prévia em imagem antes, e sem sobreposição nas animações (`AnimationClipTests`).

## Aceite

1. Em 50 sementes do estilo Natural: todo salão profundo tem caminho a pé até um salão de cima ou até outro profundo ligado; nenhum tem claraboia; o teto fica entre 48 e 72 abaixo do chão.
2. Todo salão profundo tem de 3 a 6 aglomerados de cristal; os com lago têm cogumelo luminoso só a até 4 blocos da água.
3. Um ponto a 6 blocos de uma lamparina com linha livre está no claro; atrás de uma parede, não.
4. Aldeão que entra numa caverna pega uma vela se houver; sem vela, entra e trabalha 30% mais devagar.
5. Rastejante ataca um aldeão no escuro e para na borda do claro quando ele entra numa área de lamparina; nunca pisa no claro em 10 minutos de teste.
6. Vela apaga depois de 10 s de luta corpo a corpo.
7. Ninho destruído: a contagem de rastejantes do salão não sobe mais.
8. Picareta comum não minera cristal, e o bloco diz o motivo; a de ferro minera.
9. Abrir a porta da ruína acorda a sentinela; ela não sai do salão; morta, deixa o coração de pedra.
10. A primeira tábua levada ao estoque libera o lampião de cristal; a segunda, a bancada de alquimia; da sétima ruína em diante só há relíquia.
11. Relíquia no pedestal soma 30 pontos ao rank.
12. Com o salão descarregado e recarregado, o número de rastejantes, o ninho e a sentinela são os mesmos.
13. Custo: a conta de luz, com 40 fontes num salão, não passa de 0,3 ms no quadro em que é refeita.
14. Ida e volta no save: salão com ninho e 3 rastejantes; ruína aberta com sentinela ferida; aldeão com vela pela metade; duas tábuas achadas.

Roteiro manual (20 min): seguir os morcegos até uma boca, descer com dois guardas e um mineiro levando velas, ver os rastejantes pararem na borda do claro, pôr lamparinas até o ninho, destruí-lo, minerar cristal, abrir a ruína, vencer a sentinela e trazer a tábua.

## Fora

Terceira camada, cavernas antigas como bioma à parte, rastejantes que sobem à superfície, criaturas domáveis do subsolo, elevador ou trilho de mina, desabamento, gás, lava (H4-6), magia (H4-5 e H4-6), poções (H4-2).
