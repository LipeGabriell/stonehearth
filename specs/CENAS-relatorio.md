# Cenas da bancada: o que foi visto (22/12)

Este relatório vem de capturas tiradas no jogo de verdade, com as 16 cenas de `Tools/cenas`:

- Mundo médio, semente 12345, relevo Natural, 1600 × 900, rodadas em lote na própria worktree (`Logs/cena-local.sh`).
- As capturas são de duas rodadas. A rodada r2 rodou com as 16 cenas. A rodada r3 veio depois de ajustar a câmera e os lugares, e rodou as 8 primeiras cenas; a 8ª (vizinhos-enviado) a fez parar (ver defeito 1).
- Os arquivos ficam em `Captures/<rodada>/<cena>/`, que o Git ignora.
- Nenhum "Burst error" apareceu em nenhuma rodada.

Os defeitos foram registrados sem conserto, porque são de outros lotes. Os da ferramenta foram consertados e estão listados no fim.

## Defeitos visíveis, do mais grave ao menos

1. **Exceção do jogo ao carregar a vila vizinha 1** (Porto das Redes, em 1861,1148). `TrailSystem.Count` chama `BlockOf` (`Trails.cs:131`, chamado de `:144` e `:113`) e lança `ObjectDisposedException: BufferTypeHandle<VoxelCell> invalidated by a structural change`, repetida a cada quadro. O `VoxelReader` é usado depois de uma mudança estrutural. Fontes: `r3/vizinhos-enviado/erros.txt` e o `Logs/r3.log`. Num teste PlayMode, isso derrubou a rodada inteira.
2. **O troll e os elementais de gelo não aparecem** (`r2/montanhas-nevasca/troll.png`, `nevasca.png`).
   - O despejo põe o troll a 11 blocos da mesa, em (1826,113,1702), e três elementais logo ao lado.
   - O troll ataca os aldeões ("O troll ataca Bento", "pedra do troll"), mas nenhum corpo aparece na tela.
   - Os aldeões também não aparecem. Estão em y=107, 6 abaixo das criaturas.
   - Na nevasca não se vê neve caindo: o maciço fica todo branco e liso.
3. **Orcs longe dos aldeões não aparecem.** É a regra da visão (`Sight`), mas o efeito na tela é um acampamento vazio e um posto "atacado" sem orc nenhum:
   - `r3/ataque-ao-acampamento/acampamento.png` mostra só a gaiola e o totem, com os 5 orcs do despejo junto ao totem;
   - `r3/posto-atacado/posto-orcs-chegando.png` e `posto-atacado.png` mostram só o marco, com os 4 orcs a 2 blocos dele no despejo.

   A bancada ganhou `ver-tudo` para isso. As cenas da rodada r4 o usam.
4. **Os milicianos se amontoam na mesma célula** junto ao suporte de armas (`r2` e `r3/milicia-convocada/milicia-reunida.png`). No despejo, 6 dos 7 estão em (1342..1343, 26, 1291..1293), um dentro do outro. O suporte não aparece por baixo deles. Os 3 orcs que nasceram no morro a leste (y=32) não desceram em 30 s.
5. **O dragão "caído" (Grounded) é desenhado no ar**, de asas abertas, acima do penhasco, e não no chão onde a posição foi posta (`r2/vulcao-lava-e-dragao/dragao-pousado.png`).
6. **O posto e a cidade satélite ficam sem casas e sem moradores**:
   - o diário avisa "A carroça para Pedra Alta não partiu: falta rampa";
   - os moradores ficam na vila;
   - a cidade mostra o marco, 3 aldeões e um cubo verde-transparente, sem a mesa do prefeito montada (`r3/cidade-e-prefeito/cidade.png`, `r3/posto-atacado/posto.png`);
   - o posto foi tomado pelos orcs em menos de 30 s: o estandarte fica preto e o HUD mostra "Pedra Alta (dos orcs)" (`r2/posto-atacado/posto-atacado.png`).
7. **A janela da Cidade mostra a vila principal com a câmera na cidade satélite.** O HUD diz "Pedra Alta" e a janela diz "Pedra Mansa · Vila" (`r2/cidade-e-prefeito/janela-cidade.png`). Na mesma janela, o cartão "Vila fortaleza" sai mais alto que os outros dois e o botão dele fica desalinhado.
8. **A cabana da bruxa é um bloco liso** grande sobre três pernas, sem porta nem janela, e a bruxa não aparece (`r2/pantano-mancha-e-bruxa/cabana-da-bruxa.png`). O resto do pântano está à vista: a mancha roxa, o marco escuro, aranhas, sapos e lagartos atacando os aldeões.
9. **No vulcão e na erupção, as faces de cima do basalto têm duas metades em diagonal**, uma clara e uma escura, em xadrez (`r2/vulcao-lava-e-dragao/vulcao.png`, `r2/evento-erupcao/erupcao.png`). De perto, não se vê lago de lava nem fumaça na cratera.
10. **A ficha de um aldeão doente mostra "Tirar uma peça do tesouro (Ira +30; 15% de acordá-lo)"**, uma ação do dragão fora de contexto (`r2/seca-e-doenca/ficha-doente.png`). Na mesma ficha, o selo "Iniciante" do ofício sai cortado embaixo da caixa.
11. **O texto do F3 (FPS, colunas, âncoras) fica por cima do resumo da vila no HUD** e cobre os números de moedas. A configuração vem ligada (`showFps=1`). Aparece em todas as capturas. É o X-004, agora visto.
12. **Os cartões da esquerda se acumulam** (guia, pedido de morador, clã, diário). O primeiro fica espremido e os botões "Moradores/Dispensar" saem cortados (`r2/seca-e-doenca/seca-vila.png`).
13. **Na seca (secura 100), o chão e a grama continuam verdes.** Só o canto do clima muda: sol e 100 (`r2/seca-e-doenca/seca-vila.png`).
14. **A lista de comerciantes repete um nome**: "Priscila (ainda não veio) · Priscila (ainda não veio)" (`r3/vizinhos-enviado/aba-vizinhos.png`).
15. **A mensagem do Reinado termina em "Ação de governo:"**, sem nada depois (`r2/governo-reinado/cidade-geral.png`). O topo da aba Geral não mostra qual governo foi escolhido.
16. **Pular do dia 1 ao dia 7** (`estacao nome=verao`) travou o jogo por cerca de 24 s antes de voltar (`r2/seca-e-doenca/roteiro.log`, das 14,4 s às 38,7 s).

## O que funciona à vista

- **Defesa** (`r3/defesa-ataque-a-vila`): os 6 orcs chegam em dois grupos, de capacete escuro (`orcs-chegando.png`). Eles lutam junto ao estandarte (`combate.png`). Em cerca de 70 s não sobra orc. Os guardas saem com 38–40% de vida, e ninguém cai.
- **Pântano**: a mancha, o marco e as criaturas aparecem, e as criaturas atacam.
- **Lava e salamandra** aparecem na encosta.
- **Vizinhos**: a aba mostra as 5 vilas, e a vila vizinha tem casas e moradores de chapéu roxo.
- **Eventos**: os avisos e os alertas dos eventos aparecem (erupção: "2 bocas abertas"; meteoros: "esta noite").

## Tabela das cenas

| Cena | Rodou | Capturas | O que se vê |
|---|---|---|---|
| defesa-ataque-a-vila | sim (r3) | 4 | Combate visível e vencido (ver acima) |
| milicia-convocada | sim (r3) | 2 | Milícia amontoada (defeito 4); orcs do morro não descem |
| ataque-ao-acampamento | sim (r3) | 3 | Gaiola e totem sem orcs (defeito 3); o assalto foi recusado por um "não luta" da bancada, já corrigido |
| emboscada-na-estrada | sim (r3) | 2 | O trecho fica a 6 blocos do acampamento; 2 orcs no trecho; a carroça não saiu em 30 s (o condutor foi buscar pão) |
| posto-atacado | sim (r3) | 3 | Só o marco; orcs invisíveis; posto tomado (defeitos 3 e 6) |
| seca-e-doenca | sim (r2) | 2 | Chão verde na seca (13); ficha com febre (10, 12) |
| cidade-e-prefeito | sim (r3) | 2 | Cidade sem casas e sem mesa (6); a janela mostra a vila principal (7) |
| vizinhos-enviado | sim (r3) | 3 | A aba Vizinhos funciona; exceção do TrailSystem (1) |
| governo-reinado | sim (r2) | 2 | Mensagem cortada (15) |
| montanhas-nevasca | sim (r2) | 3 | Troll e elementais invisíveis; sem neve caindo (2) |
| pantano-mancha-e-bruxa | sim (r2) | 2 | Mancha e criaturas visíveis; cabana lisa (8) |
| floresta-druida-formas | sim (r2) | 2 | A câmera ficou dentro do tronco ancestral (ferramenta, ajustado na r4) |
| vulcao-lava-e-dragao | sim (r2) | 3 | Lava e salamandra; dragão "caído" no ar (5); xadrez no basalto (9) |
| caverna-profunda | sim (r2) | 2 | O salão 1 é alagado: corte com fundo azul e blocos soltos; nenhuma criatura à vista (a r4 usa `caverna-seca1`) |
| evento-meteoros | sim (r2) | 2 | Avisos aparecem; a câmera foi a uma cratera ainda não caída e não carregada (ferramenta, ajustado) |
| evento-erupcao | sim (r2) | 3 | Aviso e cartão de perigo aparecem; a erupção não se vê de perto (9) |

## Consertos na ferramenta, feitos durante as rodadas

- O aviso de perigo pausava o jogo e as capturas saíam congeladas. Agora o corredor tira o cartão e segue, e anota o aviso no log. Com `pausa-de-perigo sim`, a pausa fica, como para o jogador.
- Um erro do jogo no log derrubava a rodada. Agora vai para o `erros.txt` da cena.
- `janela` passou a usar o estandarte da barra. `janela vizinhos` abria a Cidade.
- Lugar novo `livre=sim`: os postos caíam dentro da mata.
- Lugares novos `ultimo` e `caverna-secaN`. `meteoroN` agora é uma cratera já caída.
- `quem=lutadores`. O assalto pegava quem não luta.
- O trecho da emboscada fica perto do acampamento, e `enviar carroca vila=acampamento` manda a carroça por ele.
- `ver-tudo`.
