# Horizonte 3 · prometido × entregue

Conferido no código em 18/12. "Prometido" vem de `DIRECAO_DE_ALINHAMENTO.md` (seção 4.4 e seção 5, Horizonte 3). Nada aqui foi visto em jogo; o estado é o que o código e os testes de regra mostram.

Objetivo do horizonte: dar profundidade social de médio e longo prazo e clareza de gestão em escala regional.

Vieram do Horizonte 2 para cá (decidido em 18/12): vizinhos com moradores e diplomacia além do comércio.

## Entregue

| Prometido | Onde está | Observação |
| --- | --- | --- |
| Rank por marcos até Centro Regional | `TownRank.cs` | Acampamento, Aldeia, Vila, Cidade, Centro Regional (0 / 220 / 650 / 1600 / 2800 pontos). Do nível 2 em diante exige santuário; o Centro Regional exige 2 cidades satélites. O nível nunca cai. |
| Postura da vila | `TownStance` (`TownRank.cs`) | Pacífica, Mercante, Fortaleza. Escolha única a partir da Aldeia; todos os efeitos são lidos em comércio e ataques. |
| Linha de governo | `TownGovernment.cs`, `GameUI.Government.cs` | Reinado, República, Federação Comercial, Conselho de Fronteira. Escolha única, no Centro Regional. Cada uma tem um efeito, e todos são lidos. |
| Caminhos da vila | `TownPath` | Aconchego, Ofício, Comércio: uma escolha por título novo, até 3. Efeitos lidos. Não estava no texto do horizonte. |
| Traços em 3 camadas | `VillagerTraits.cs`, `VillagerComponents.cs` | Personalidade (12, uma por aldeão), linhagem (4, uma) e méritos (5, acumulam). Todos mudam ritmo de trabalho, fome, cura ou passo. Salvos e testados. |
| Linhagem herdada | `Families.cs` | Casal se forma com humor ≥ 0,75; até 2 filhos; o filho herda a linhagem. Personalidade é sorteada; méritos e atributos não passam. |
| Mérito por feitos | `Deeds.cs` | Construiu ≥ 80, fabricou ≥ 25, colheu ≥ 20, explorou, resgatou: viram mérito permanente com bônus. |
| Motivo de ociosidade | `IdleReason`, em `GameUI.Citizens.cs`, ficha e balões | Sem trabalho, sem comida, sem ferramenta, estoque cheio, sem caminho, perdido. |
| Gargalo de produção | Aba de pedidos (`GameUI.Hud.cs`), filtro "Parados" | Cada pedido parado diz o motivo (falta ofício, estação ou insumo). Obra parada também. |

## Parcial

| Prometido | O que existe | O que falta |
| --- | --- | --- |
| Postos evoluem para cidades satélites | `Outposts.Charter`: botão, com 3 na equipe, 3 entregas, 16 recursos entregues, 16 toras e 12 pedras | Montado sobre o posto antigo, que H2-1 substitui por vila de verdade. Virar satélite só sobe a equipe de 4 para 6 e troca o ícone; a produção não muda. Sem teste do `Charter`. |
| Líder ou prefeito local | `Outpost.Mayor`: um aldeão da equipe, nomeável | Não tem nenhum efeito; é um rótulo "Prefeitura". O prefeito da vila principal (`Mayors`) tem efeito pequeno: +5 de humor e imigração um pouco mais fácil. |
| Capital ligada às satélites | O Centro Regional exige 2 satélites | "Capital" não existe como conceito. Fora esse requisito, o desenvolvimento das satélites não pesa em nada: a pontuação só conta as pessoas que moram lá. |
| Governo alinhado às ambições | Texto de ambição e marca de "alinhado" na tela | `Ambition` e `Aligns` não têm efeito. Cada governo é um multiplicador só; não muda o que o jogador pode fazer. |
| Mérito e vivência por expedições, resgates e eventos | 5 méritos por contagem de feitos | Pensamentos e eventos (ataque vencido, cativeiro, doença, perda de familiar) não deixam marca permanente. Os 9 títulos de feitos são só nome. |
| Família e linhagem | Casal, filhos, linhagem de 4 tipos | Sem sobrenome nem árvore: o jogador não vê a família como família. Personalidade e atributos dos pais não influenciam o filho. |
| Gargalo de estoque | "Estoque cheio" aparece aldeão por aldeão | Sem visão da vila: o que está cheio, o que está acabando, o que entra e sai por dia. |
| Gargalo de transporte | Estado da carroça por posto e da caravana | Sem visão do que espera para ser carregado, de quanto tempo espera, nem de quantos braços carregam. |
| Mapa tático e político | Aba de mapa: grade de regiões, vila, povos conhecidos, postos e cidades | Não mostra acampamento orc, rotas, território, relação com cada povo nem onde há ameaça. |

## Não entregue

| Prometido | Estado |
| --- | --- |
| Vizinhos com moradores (vindo de H2) | Casas vazias; população é um número. |
| Diplomacia além do comércio (vindo de H2) | Sem aliança, rivalidade, disputa por recurso nem patrulha rival. As vilas não interagem entre si. |
| Simulação híbrida da cidade satélite | Nada: a satélite é o posto antigo com outro nome. |

## Como ler esta lista

O Horizonte 3 é o mais adiantado dos três em quantidade: rank, postura, governo e traços existem, têm efeito e têm teste. O que falta se concentra em três pontos:

1. **Cidade satélite e capital** existem sobre uma base que vai ser trocada (BASE-3 e H2-1). Precisam ser refeitas em cima da vila de verdade.
2. **As escolhas de governo e postura são multiplicadores.** Funcionam, mas nenhuma abre uma decisão nova.
3. **A tela de gestão** cobre produção e ociosidade; estoque, transporte e mapa ficaram no mínimo.

## Especificações que fecham o horizonte

Em ordem de dependência:

1. **Cidade satélite e capital.** Como um posto (H2-1) vira cidade, o que o prefeito decide sozinho, e o que a capital ganha com cada cidade. Depende de BASE-3 e H2-1.
2. **Vizinhos com moradores e diplomacia.** Gente nas casas vizinhas, relação que abre e fecha coisas (aliança, rivalidade, ajuda em ataque, disputa por recurso). Depende de BASE-1, BASE-2 e H2-3.
3. **Governo que muda o jogo.** Rever postura, caminho e governo: cada linha abre uma decisão própria em vez de um multiplicador.
4. **Vivência e família.** Marcas permanentes vindas de eventos; sobrenome e árvore; herança dos pais.
5. **Telas de gestão.** Estoque e transporte da vila; mapa com ameaças, rotas e relações. Vai por último porque mostra tudo o que os outros criam.
