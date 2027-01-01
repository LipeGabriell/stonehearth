# Arte aprovada: controle da integração

Controle da arte que o Felipe aprovou nas revisões (pacote local `Captures/Arte/Modelos-Astra`, fora do Git, entregue em 22/12) e de como cada peça entra no jogo. Começado em 22/12 a partir de `feat/horizontes-h3` (9fc1cdc).

Fontes: `Captures/Arte/Modelos-Astra/LEIA-ME.md` (o contrato), `modelos.json` (188 VOX), `sprites.json` (76 PNG), `fontes/MODELOS_PARA_REVER.md` (vale a última escolha de cada peça), `fontes/specs/` e as prévias em `Captures/Arte/`.

## Estados

- **já integrado**: o jogo já desenha a peça aprovada. Para os 188 VOX a conferência foi feita por geometria e cor (cada VOX do pacote, normalizado, contra todos os `.vox` de `Assets/Game/Client/Resources/Vox` em 9fc1cdc): **nenhum** coincide, e todos os SHA-256 batem com `modelos.json`.
- **a integrar**: aprovado, ainda não está no jogo.
- **rejeitado**: alternativa descartada; não usar.
- **em aberto**: ainda em avaliação; não promover.
- **depende de outra frente**: aprovado, mas entra junto de uma mecânica ou tela de outra frente (gado, pelagem e zonas de pasto: lote de mecânica de animais; ícones: interface; clãs orcs: direção ainda não implementada; portas 2/3/4: construção).

Contagem (VOX do pacote, antes do Lote A): a integrar 155, depende de outra frente 33 (25 da fauna de criação, 8 partes das portas 2/3/4), já integrado 0, rejeitado 0, em aberto 0. Sprites: 76, todos dependem da interface.

Depois do Lote A (22/12): **integrado 34** (os 3 de `vox/01` e os 31 de `vox/07`), a integrar 121, depende de outra frente 33. Das linhas sem VOX: integrados E1 (estocada) e E2 (suporte com 1 a 4 lanças).

Adendo H4 (22/12, pacotes `H4/`, 40 VOX contados à parte, seção 5): integrados 39 (14 deles são as partes do aldeão que o jogo já tinha), modelo pronto sem uso 1 (o grande guardião B8); rejeitados no pacote: o guardião e o elemental antigos.

## 1. Os 188 VOX do pacote

Tamanho em voxels (1 bloco = 10): largura em x × profundidade em z × altura em y, dos limites de `modelos.json`.

| # | Peça | Lote / pasta | Escolha aprovada | Onde entra no jogo · tamanho (x×z×y) | Estado |
| --- | --- | --- | --- | --- | --- |
| 1 | Lança da milícia (`lanca-B.vox`) | Lote 1 · vox/01 | B (lâmina larga) + estocada | villager/tool_spear (`villager.tool("spear")`), items/militiaspear, furniture/weaponrack_spear · 4×2×41 voxels | **integrado** (Lote A, 22/12) |
| 2 | Suporte de armas (`suporte-B.vox`) | Lote 1 · vox/01 | B (ferro e madeira), vazio até 4 armas | furniture/weaponrack (`things.weaponrack`) + lanças por arma guardada · 27×9×22 voxels | **integrado** (Lote A, 22/12) |
| 3 | Poço (`poco-A-madeira.vox`) | Lote 1 · vox/01 | 07A, formato da v2, telhado de madeira; 2×2 no estudo | furniture/well (`things.well`) · 20×18×30 voxels | **integrado** (Lote A, 22/12) |
| 4 | Vaca (`vaca-malhada.vox`) | Fauna · vox/fauna | malhada | animals/cattle (hoje ovelha ×1,6) · 21×39×23 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 5 | Boi (`boi-malhada.vox`) | Fauna · vox/fauna | malhada | animals/cattle (macho) · 29×47×30 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 6 | Bezerro (`bezerro-malhada.vox`) | Fauna · vox/fauna | malhada | animals/cattle filhote (herança 50/50) · 17×28×16 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 7 | Vaca (`vaca-castanha.vox`) | Fauna · vox/fauna | castanha | animals/cattle (hoje ovelha ×1,6) · 21×39×23 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 8 | Boi (`boi-castanha.vox`) | Fauna · vox/fauna | castanha | animals/cattle (macho) · 33×47×29 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 9 | Bezerro (`bezerro-castanha.vox`) | Fauna · vox/fauna | castanha | animals/cattle filhote (herança 50/50) · 17×28×16 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 10 | Vaca (`vaca-serra.vox`) | Fauna · vox/fauna | serra | animals/cattle (hoje ovelha ×1,6) · 21×39×23 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 11 | Boi (`boi-serra.vox`) | Fauna · vox/fauna | serra | animals/cattle (macho) · 37×47×28 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 12 | Bezerro (`bezerro-serra.vox`) | Fauna · vox/fauna | serra | animals/cattle filhote (herança 50/50) · 17×28×16 voxels | depende de outra frente (mecânica de animais: gado, pelagem e herança) |
| 13 | Galinha (`galinha-a.vox`) | Fauna · vox/fauna | A | animals/chicken · 9×14×12 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 14 | Ovelha (`ovelha-a.vox`) | Fauna · vox/fauna | A | animals/sheep · 17×22×14 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 15 | Galo (`galo-a.vox`) | Fauna · vox/fauna | A | animals/chicken (macho) · 9×19×15 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 16 | Pinto (`pinto-a.vox`) | Fauna · vox/fauna | A | animals/chicken filhote · 7×10×8 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 17 | Carneiro (`carneiro-a.vox`) | Fauna · vox/fauna | A | animals/sheep (macho) · 19×25×16 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 18 | Cordeiro (`cordeiro-a.vox`) | Fauna · vox/fauna | A | animals/sheep filhote · 13×17×10 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 19 | Galinha (`galinha-b.vox`) | Fauna · vox/fauna | B | animals/chicken · 9×14×12 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 20 | Ovelha (`ovelha-b.vox`) | Fauna · vox/fauna | B | animals/sheep · 17×22×14 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 21 | Galo (`galo-b.vox`) | Fauna · vox/fauna | B | animals/chicken (macho) · 9×17×15 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 22 | Pinto (`pinto-b.vox`) | Fauna · vox/fauna | B | animals/chicken filhote · 7×10×9 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 23 | Galinha (`galinha-c.vox`) | Fauna · vox/fauna | C | animals/chicken · 9×14×12 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 24 | Ovelha (`ovelha-c.vox`) | Fauna · vox/fauna | C | animals/sheep · 17×23×15 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 25 | Galo (`galo-c.vox`) | Fauna · vox/fauna | C | animals/chicken (macho) · 9×19×15 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 26 | Pinto (`pinto-c.vox`) | Fauna · vox/fauna | C | animals/chicken filhote · 7×10×8 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 27 | Carneiro (`carneiro-c.vox`) | Fauna · vox/fauna | C | animals/sheep (macho) · 21×25×16 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 28 | Cordeiro (`cordeiro-c.vox`) | Fauna · vox/fauna | C | animals/sheep filhote · 13×17×11 voxels | depende de outra frente (mecânica de animais: pelagem sorteada, macho e filhote) |
| 29 | Trigo (broto) (`wheat-C-0.vox`) | Lote 7 · vox/07 | C | props/wheat_sprout (`lavoura.crop`) · 10×10×16 voxels | **integrado** (Lote A, 22/12) |
| 30 | Trigo (jovem) (`wheat-C-1.vox`) | Lote 7 · vox/07 | C | props/wheat_young (`lavoura.crop`) · 10×10×19 voxels | **integrado** (Lote A, 22/12) |
| 31 | Trigo (desenvolvida) (`wheat-C-2.vox`) | Lote 7 · vox/07 | C | props/wheat_grown (`lavoura.crop`) · 10×10×27 voxels | **integrado** (Lote A, 22/12) |
| 32 | Trigo (para colher) (`wheat-C-3.vox`) | Lote 7 · vox/07 | C | props/wheat_ripe (`lavoura.crop`) · 10×10×30 voxels | **integrado** (Lote A, 22/12) |
| 33 | Milho (broto) (`corn-B-0.vox`) | Lote 7 · vox/07 | B | props/corn_sprout (`lavoura.crop`) · 10×10×17 voxels | **integrado** (Lote A, 22/12) |
| 34 | Milho (jovem) (`corn-B-1.vox`) | Lote 7 · vox/07 | B | props/corn_young (`lavoura.crop`) · 10×10×25 voxels | **integrado** (Lote A, 22/12) |
| 35 | Milho (desenvolvida) (`corn-B-2.vox`) | Lote 7 · vox/07 | B | props/corn_grown (`lavoura.crop`) · 10×10×37 voxels | **integrado** (Lote A, 22/12) |
| 36 | Milho (para colher) (`corn-B-3.vox`) | Lote 7 · vox/07 | B | props/corn_ripe (`lavoura.crop`) · 10×10×41 voxels | **integrado** (Lote A, 22/12) |
| 37 | Cenoura (broto) (`carrot-A-0.vox`) | Lote 7 · vox/07 | A | props/carrot_sprout (`lavoura.crop`) · 10×10×17 voxels | **integrado** (Lote A, 22/12) |
| 38 | Cenoura (jovem) (`carrot-A-1.vox`) | Lote 7 · vox/07 | A | props/carrot_young (`lavoura.crop`) · 11×10×19 voxels | **integrado** (Lote A, 22/12) |
| 39 | Cenoura (desenvolvida) (`carrot-A-2.vox`) | Lote 7 · vox/07 | A | props/carrot_grown (`lavoura.crop`) · 11×10×21 voxels | **integrado** (Lote A, 22/12) |
| 40 | Cenoura (para colher) (`carrot-A-3.vox`) | Lote 7 · vox/07 | A | props/carrot_ripe (`lavoura.crop`) · 11×10×22 voxels | **integrado** (Lote A, 22/12) |
| 41 | Nabo (broto) (`turnip-A-0.vox`) | Lote 7 · vox/07 | A | props/turnip_sprout (`lavoura.crop`) · 10×10×17 voxels | **integrado** (Lote A, 22/12) |
| 42 | Nabo (jovem) (`turnip-A-1.vox`) | Lote 7 · vox/07 | A | props/turnip_young (`lavoura.crop`) · 11×10×20 voxels | **integrado** (Lote A, 22/12) |
| 43 | Nabo (desenvolvida) (`turnip-A-2.vox`) | Lote 7 · vox/07 | A | props/turnip_grown (`lavoura.crop`) · 11×10×21 voxels | **integrado** (Lote A, 22/12) |
| 44 | Nabo (para colher) (`turnip-A-3.vox`) | Lote 7 · vox/07 | A | props/turnip_ripe (`lavoura.crop`) · 11×10×22 voxels | **integrado** (Lote A, 22/12) |
| 45 | Abóbora (broto) (`pumpkin-C-0.vox`) | Lote 7 · vox/07 | C | props/pumpkin_sprout (`lavoura.crop`) · 10×10×17 voxels | **integrado** (Lote A, 22/12) |
| 46 | Abóbora (jovem) (`pumpkin-C-1.vox`) | Lote 7 · vox/07 | C | props/pumpkin_young (`lavoura.crop`) · 11×10×15 voxels | **integrado** (Lote A, 22/12) |
| 47 | Abóbora (desenvolvida) (`pumpkin-C-2.vox`) | Lote 7 · vox/07 | C | props/pumpkin_grown (`lavoura.crop`) · 11×10×18 voxels | **integrado** (Lote A, 22/12) |
| 48 | Abóbora (para colher) (`pumpkin-C-3.vox`) | Lote 7 · vox/07 | C | props/pumpkin_ripe (`lavoura.crop`) · 11×10×20 voxels | **integrado** (Lote A, 22/12) |
| 49 | Linho (broto) (`flax-C-0.vox`) | Lote 7 · vox/07 | C | props/flax_sprout (`lavoura.crop`) · 10×10×17 voxels | **integrado** (Lote A, 22/12) |
| 50 | Linho (jovem) (`flax-C-1.vox`) | Lote 7 · vox/07 | C | props/flax_young (`lavoura.crop`) · 10×10×19 voxels | **integrado** (Lote A, 22/12) |
| 51 | Linho (desenvolvida) (`flax-C-2.vox`) | Lote 7 · vox/07 | C | props/flax_grown (`lavoura.crop`) · 10×10×27 voxels | **integrado** (Lote A, 22/12) |
| 52 | Linho (para colher) (`flax-C-3.vox`) | Lote 7 · vox/07 | C | props/flax_ripe (`lavoura.crop`) · 10×10×29 voxels | **integrado** (Lote A, 22/12) |
| 53 | Flor de tinta (broto) (`dyeflower-A-0.vox`) | Lote 7 · vox/07 | A | props/dyeflower_sprout (`lavoura.crop`) · 10×10×17 voxels | **integrado** (Lote A, 22/12) |
| 54 | Flor de tinta (jovem) (`dyeflower-A-1.vox`) | Lote 7 · vox/07 | A | props/dyeflower_young (`lavoura.crop`) · 10×10×19 voxels | **integrado** (Lote A, 22/12) |
| 55 | Flor de tinta (desenvolvida) (`dyeflower-A-2.vox`) | Lote 7 · vox/07 | A | props/dyeflower_grown (`lavoura.crop`) · 10×10×25 voxels | **integrado** (Lote A, 22/12) |
| 56 | Flor de tinta (para colher) (`dyeflower-A-3.vox`) | Lote 7 · vox/07 | A | props/dyeflower_ripe (`lavoura.crop`) · 10×10×28 voxels | **integrado** (Lote A, 22/12) |
| 57 | Terra lavrada (`terra-A-0.vox`) | Lote 7 · vox/07 | A, seca | props/furrow_dry (`lavoura.furrow`) · 10×10×13 voxels | **integrado** (Lote A, 22/12) |
| 58 | Terra lavrada (`terra-A-1.vox`) | Lote 7 · vox/07 | A, normal | props/furrow (`lavoura.furrow`) · 10×10×13 voxels | **integrado** (Lote A, 22/12) |
| 59 | Terra lavrada (`terra-A-2.vox`) | Lote 7 · vox/07 | A, regada | props/furrow_wet (`lavoura.furrow`) · 10×10×13 voxels | **integrado** (Lote A, 22/12) |
| 60 | Bancada do carpinteiro (`bancada.vox`) | Lote 10 · vox/10 | B | furniture/workbench (`PartKind.Workbench`) · 20×10×23 voxels | a integrar |
| 61 | Bancada do aprendiz (`aprendiz.vox`) | Lote 10 · vox/10 | B | furniture/apprenticebench · 10×10×19 voxels | a integrar |
| 62 | Bancada do artesão de pedra (`pedreiro.vox`) | Lote 10 · vox/10 | A | furniture/masonbench · 20×10×23 voxels | a integrar |
| 63 | Tear (`tear.vox`) | Lote 10 · vox/10 | C (tecido na cor do produto) | furniture/loom + tecido por produção · 21×18×31 voxels | a integrar |
| 64 | Bigorna (`bigorna.vox`) | Lote 10 · vox/10 | C | furniture/anvil · 15×11×15 voxels | a integrar |
| 65 | Forja (`forja.vox`) | Lote 10 · vox/10 | B | furniture/forge (3×3) · 27×22×41 voxels | a integrar |
| 66 | Moinho (mó) (`mo.vox`) | Lote 10 · vox/10 | A, mó aberta, só a manivela lateral | machines/millstone, millstone_runner, mill_crown + mó lateral (`preview_mo_lateral.py`) · 28×26×28 voxels | a integrar |
| 67 | Forno (`forno.vox`) | Lote 10 · vox/10 | A | furniture/oven + oven_fire · 20×20×27 voxels | a integrar |
| 68 | Forno de oleiro (`forno-oleiro.vox`) | Lote 10 · vox/10 | B | furniture/kiln · 20×22×30 voxels | a integrar |
| 69 | Fundição (`fundicao.vox`) | Lote 10 · vox/10 | B | furniture/smelter (hoje usa o kiln) · 20×27×32 voxels | a integrar |
| 70 | Cama rústica (`cama-rustica-b.vox`) | Lote 11 · vox/11 | B | furniture/bed_1 · 29×19×12 voxels | a integrar |
| 71 | Cama comum (`cama-a.vox`) | Lote 11 · vox/11 | A | furniture/bed (+ bed_pillow, bed_blanket, bed_cross) · 29×19×16 voxels | a integrar |
| 72 | Cama fina (`cama-fina-b.vox`) | Lote 11 · vox/11 | B | furniture/bed_3 · 30×19×29 voxels | a integrar |
| 73 | Cadeira rústica (`cadeira-rustica-c.vox`) | Lote 11 · vox/11 | C (2ª rodada) | furniture/chair_0 · 10×10×16 voxels | a integrar |
| 74 | Cadeira comum (`cadeira-b.vox`) | Lote 11 · vox/11 | B | furniture/chair · 10×10×20 voxels | a integrar |
| 75 | Cadeira fina (`cadeira-fina-a.vox`) | Lote 11 · vox/11 | A | furniture/chair_fine · 10×10×21 voxels | a integrar |
| 76 | Mesa rústica (`mesa-rustica-b.vox`) | Lote 11 · vox/11 | B | furniture/table_1 · 20×20×10 voxels | a integrar |
| 77 | Mesa comum (`mesa-a.vox`) | Lote 11 · vox/11 | A | furniture/table · 20×20×10 voxels | a integrar |
| 78 | Mesa fina (`mesa-fina-c.vox`) | Lote 11 · vox/11 | C | furniture/table_3 · 21×21×11 voxels | a integrar |
| 79 | Mesa lateral rústica (`lateral-rustica-b.vox`) | Lote 11 · vox/11 | B (2ª rodada) | furniture/small_table_1 · 10×10×11 voxels | a integrar |
| 80 | Mesa lateral comum (`lateral-c.vox`) | Lote 11 · vox/11 | C (2ª rodada) | furniture/small_table_2 · 10×10×12 voxels | a integrar |
| 81 | Mesa lateral fina (`lateral-fina-c.vox`) | Lote 11 · vox/11 | C (2ª rodada) | furniture/small_table_3 · 10×11×14 voxels | a integrar |
| 82 | Baú (`bau-a.vox`) | Lote 11 · vox/11 | A | furniture/chest + chest_lid (tampa móvel) + chest_whole · 10×10×11 voxels | a integrar |
| 83 | Caixote (`caixote-A.vox`) | Lote 11 · vox/11 | A da 3ª rodada (ripas e alças) | furniture/crate · 10×10×11 voxels | a integrar |
| 84 | Cofre (`cofre-B.vox`) | Lote 11 · vox/11 | B da 3ª rodada (caixa de moedas), decoração; moedas pelo tesouro | furniture/strongbox + strongbox_lid + coins · 10×11×11 voxels | a integrar |
| 85 | Lampião de ferro azulado (`lampiao-ferro.vox`) | Lote 11 · vox/11 | 02, encaixes corrigidos | furniture/lamp · 9×9×17 voxels | a integrar |
| 86 | Tapete (`tapete-A.vox`) | Lote 11 · vox/11 | A (Losango de lã) | furniture/rug (hoje 16 juntas; os aprovados são de um bloco) · 10×10×1 voxels | a integrar |
| 87 | Vaso de flores (`vaso-A.vox`) | Lote 11 · vox/11 | A (Margaridas) | furniture/flowerpot (variante) · 11×9×16 voxels | a integrar |
| 88 | Folha de porta "Tábuas" (`folha-0-A.vox`) | Lote 12 · vox/12 | A | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 89 | Folha de porta "Almofada" (`folha-1-A.vox`) | Lote 12 · vox/12 | A | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 90 | Folha de porta "Nó" (`folha-2-A.vox`) | Lote 12 · vox/12 | A | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 91 | Folha de porta "Losango" (`folha-3-A.vox`) | Lote 12 · vox/12 | A | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 92 | Folha de porta "Arco" (`folha-4-A.vox`) | Lote 12 · vox/12 | A | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 93 | Folha de porta "Reforçada" (`folha-5-A.vox`) | Lote 12 · vox/12 | A | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 94 | Batente simples (`batente-0-A.vox`) | Lote 12 · vox/12 | A | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×15×40 voxels | a integrar |
| 95 | Batente talhado (`batente-1-A.vox`) | Lote 12 · vox/12 | A | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×15×40 voxels | a integrar |
| 96 | Batente de pedra (`batente-2-A.vox`) | Lote 12 · vox/12 | A | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×15×40 voxels | a integrar |
| 97 | Batente trabalhado (`batente-3-A.vox`) | Lote 12 · vox/12 | A | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×17×40 voxels | a integrar |
| 98 | Janela 1x1 em cruz (fechada) (`janela-1x1-cruz-A-fechada.vox`) | Lote 12 · vox/12 | A | furniture/window_small · 16×11×15 voxels | a integrar |
| 99 | Janela 2x2 em cruz (fechada) (`janela-2x2-cruz-A-fechada.vox`) | Lote 12 · vox/12 | A | furniture/styled_window / window_frame + window_shutter · 31×16×27 voxels | a integrar |
| 100 | Janela 1x1 em cruz (aberta) (`janela-1x1-cruz-A-aberta.vox`) | Lote 12 · vox/12 | A | furniture/window_small (folhas abertas) · 16×14×15 voxels | a integrar |
| 101 | Janela 2x2 em cruz (aberta) (`janela-2x2-cruz-A-aberta.vox`) | Lote 12 · vox/12 | A | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 31×23×27 voxels | a integrar |
| 102 | Janela 1x1 de treliça (fechada) (`janela-1x1-trelica-A-fechada.vox`) | Lote 12 · vox/12 | A | furniture/window_small · 16×11×15 voxels | a integrar |
| 103 | Janela 2x2 de treliça (fechada) (`janela-2x2-trelica-A-fechada.vox`) | Lote 12 · vox/12 | A | furniture/styled_window / window_frame + window_shutter · 31×16×27 voxels | a integrar |
| 104 | Janela 1x1 de treliça (aberta) (`janela-1x1-trelica-A-aberta.vox`) | Lote 12 · vox/12 | A | furniture/window_small (folhas abertas) · 16×14×15 voxels | a integrar |
| 105 | Janela 2x2 de treliça (aberta) (`janela-2x2-trelica-A-aberta.vox`) | Lote 12 · vox/12 | A | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 31×23×27 voxels | a integrar |
| 106 | Janela 1x1 de pedra (fechada) (`janela-1x1-pedra-A-fechada.vox`) | Lote 12 · vox/12 | A | furniture/window_small · 16×11×15 voxels | a integrar |
| 107 | Janela 2x2 de pedra (fechada) (`janela-2x2-pedra-A-fechada.vox`) | Lote 12 · vox/12 | A | furniture/styled_window / window_frame + window_shutter · 31×16×27 voxels | a integrar |
| 108 | Janela 1x1 de pedra (aberta) (`janela-1x1-pedra-A-aberta.vox`) | Lote 12 · vox/12 | A | furniture/window_small (folhas abertas) · 16×14×15 voxels | a integrar |
| 109 | Janela 2x2 de pedra (aberta) (`janela-2x2-pedra-A-aberta.vox`) | Lote 12 · vox/12 | A | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 31×23×27 voxels | a integrar |
| 110 | Portão (`portao-A.vox`) | Lote 12 · vox/12 | A (Pasto) | furniture/gate · 48×7×15 voxels | a integrar |
| 111 | Cerca (`cerca-A.vox`) | Lote 12 · vox/12 | A (Madeira cruzada) | props/fence_* (estilos e juntas) · 48×4×15 voxels | a integrar |
| 112 | Estátua (`estatua-A.vox`) | Lote 13 · vox/13 | A | furniture/statue · 22×21×44 voxels | a integrar |
| 113 | Barraca de venda (`barraca-A.vox`) | Lote 13 · vox/13 | A | furniture/stall (3×3) + stall_shelf · 30×29×37 voxels | a integrar |
| 114 | Vaso pintado (boca centralizada, 2ª rodada) (`vaso-A.vox`) | Lote 13 · vox/13 | A | furniture/vase_big (`PartKind.Vase`) · 10×10×15 voxels | a integrar |
| 115 | Poste de luz (`poste-A.vox`) | Lote 13 · vox/13 | A | furniture/lamppost / lamppost_2 · 9×9×51 voxels | a integrar |
| 116 | Estandarte de tecido (`estandarte-A.vox`) | Lote 13 · vox/13 | A | furniture/clothbanner (+ pole, cloth) · 22×8×33 voxels | a integrar |
| 117 | Tapete (`tapete-B.vox`) | Lote 11 · vox/11 | B (Faixas e franjas) | furniture/rug (variante) · 10×10×1 voxels | a integrar |
| 118 | Vaso de flores (`vaso-B.vox`) | Lote 11 · vox/11 | B (Tulipas) | furniture/flowerpot (variante) · 9×9×17 voxels | a integrar |
| 119 | Folha de porta "Tábuas" (`folha-0-B.vox`) | Lote 12 · vox/12 | B | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 120 | Folha de porta "Almofada" (`folha-1-B.vox`) | Lote 12 · vox/12 | B | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 121 | Folha de porta "Nó" (`folha-2-B.vox`) | Lote 12 · vox/12 | B | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 122 | Folha de porta "Losango" (`folha-3-B.vox`) | Lote 12 · vox/12 | B | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 123 | Folha de porta "Arco" (`folha-4-B.vox`) | Lote 12 · vox/12 | B | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 124 | Folha de porta "Reforçada" (`folha-5-B.vox`) | Lote 12 · vox/12 | B | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 125 | Batente simples (`batente-0-B.vox`) | Lote 12 · vox/12 | B | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×16×40 voxels | a integrar |
| 126 | Batente talhado (`batente-1-B.vox`) | Lote 12 · vox/12 | B | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×16×40 voxels | a integrar |
| 127 | Batente de pedra (`batente-2-B.vox`) | Lote 12 · vox/12 | B | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×16×40 voxels | a integrar |
| 128 | Batente trabalhado (`batente-3-B.vox`) | Lote 12 · vox/12 | B | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 33×18×41 voxels | a integrar |
| 129 | Janela 1x1 em cruz (fechada) (`janela-1x1-cruz-B-fechada.vox`) | Lote 12 · vox/12 | B | furniture/window_small · 16×13×17 voxels | a integrar |
| 130 | Janela 2x2 em cruz (fechada) (`janela-2x2-cruz-B-fechada.vox`) | Lote 12 · vox/12 | B | furniture/styled_window / window_frame + window_shutter · 31×21×30 voxels | a integrar |
| 131 | Janela 1x1 em cruz (aberta) (`janela-1x1-cruz-B-aberta.vox`) | Lote 12 · vox/12 | B | furniture/window_small (folhas abertas) · 16×14×17 voxels | a integrar |
| 132 | Janela 2x2 em cruz (aberta) (`janela-2x2-cruz-B-aberta.vox`) | Lote 12 · vox/12 | B | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 31×23×30 voxels | a integrar |
| 133 | Janela 1x1 de treliça (fechada) (`janela-1x1-trelica-B-fechada.vox`) | Lote 12 · vox/12 | B | furniture/window_small · 16×11×16 voxels | a integrar |
| 134 | Janela 2x2 de treliça (fechada) (`janela-2x2-trelica-B-fechada.vox`) | Lote 12 · vox/12 | B | furniture/styled_window / window_frame + window_shutter · 32×16×28 voxels | a integrar |
| 135 | Janela 1x1 de treliça (aberta) (`janela-1x1-trelica-B-aberta.vox`) | Lote 12 · vox/12 | B | furniture/window_small (folhas abertas) · 16×14×16 voxels | a integrar |
| 136 | Janela 2x2 de treliça (aberta) (`janela-2x2-trelica-B-aberta.vox`) | Lote 12 · vox/12 | B | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 32×23×28 voxels | a integrar |
| 137 | Janela 1x1 de pedra (fechada) (`janela-1x1-pedra-B-fechada.vox`) | Lote 12 · vox/12 | B | furniture/window_small · 16×13×17 voxels | a integrar |
| 138 | Janela 2x2 de pedra (fechada) (`janela-2x2-pedra-B-fechada.vox`) | Lote 12 · vox/12 | B | furniture/styled_window / window_frame + window_shutter · 31×21×30 voxels | a integrar |
| 139 | Janela 1x1 de pedra (aberta) (`janela-1x1-pedra-B-aberta.vox`) | Lote 12 · vox/12 | B | furniture/window_small (folhas abertas) · 16×14×17 voxels | a integrar |
| 140 | Janela 2x2 de pedra (aberta) (`janela-2x2-pedra-B-aberta.vox`) | Lote 12 · vox/12 | B | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 31×23×30 voxels | a integrar |
| 141 | Portão (`portao-B.vox`) | Lote 12 · vox/12 | B (Jardim) | furniture/gate · 48×8×17 voxels | a integrar |
| 142 | Cerca (`cerca-B.vox`) | Lote 12 · vox/12 | B (Cerca viva) | props/fence_* (estilos e juntas) · 48×7×15 voxels | a integrar |
| 143 | Estátua (`estatua-B.vox`) | Lote 13 · vox/13 | B | furniture/statue · 20×20×42 voxels | a integrar |
| 144 | Barraca de venda (`barraca-B.vox`) | Lote 13 · vox/13 | B | furniture/stall (3×3) + stall_shelf · 30×30×37 voxels | a integrar |
| 145 | Vaso pintado (boca centralizada, 2ª rodada) (`vaso-B.vox`) | Lote 13 · vox/13 | B | furniture/vase_big (`PartKind.Vase`) · 10×10×17 voxels | a integrar |
| 146 | Poste de luz (`poste-B.vox`) | Lote 13 · vox/13 | B | furniture/lamppost / lamppost_2 · 18×9×38 voxels | a integrar |
| 147 | Estandarte de tecido (`estandarte-B.vox`) | Lote 13 · vox/13 | B | furniture/clothbanner (+ pole, cloth) · 22×8×33 voxels | a integrar |
| 148 | Tapete (`tapete-C.vox`) | Lote 11 · vox/11 | C (Flor de oito pontas) | furniture/rug (variante) · 10×10×1 voxels | a integrar |
| 149 | Vaso de flores (`vaso-C.vox`) | Lote 11 · vox/11 | C (Flores pendentes) | furniture/flowerpot (variante) · 11×10×15 voxels | a integrar |
| 150 | Folha de porta "Tábuas" (`folha-0-C.vox`) | Lote 12 · vox/12 | C | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 151 | Folha de porta "Almofada" (`folha-1-C.vox`) | Lote 12 · vox/12 | C | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 152 | Folha de porta "Nó" (`folha-2-C.vox`) | Lote 12 · vox/12 | C | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 153 | Folha de porta "Losango" (`folha-3-C.vox`) | Lote 12 · vox/12 | C | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 154 | Folha de porta "Arco" (`folha-4-C.vox`) | Lote 12 · vox/12 | C | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 155 | Folha de porta "Reforçada" (`folha-5-C.vox`) | Lote 12 · vox/12 | C | furniture/door_leaf_* (folhas por estilo, `_styled_doors`) · 26×8×36 voxels | a integrar |
| 156 | Batente simples (`batente-0-C.vox`) | Lote 12 · vox/12 | C | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×15×40 voxels | a integrar |
| 157 | Batente talhado (`batente-1-C.vox`) | Lote 12 · vox/12 | C | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×16×40 voxels | a integrar |
| 158 | Batente de pedra (`batente-2-C.vox`) | Lote 12 · vox/12 | C | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×17×40 voxels | a integrar |
| 159 | Batente trabalhado (`batente-3-C.vox`) | Lote 12 · vox/12 | C | furniture/door_jamb_*, door_beam_*, door_head_* (contorno por estilo) · 32×17×42 voxels | a integrar |
| 160 | Janela 1x1 em cruz (fechada) (`janela-1x1-cruz-C-fechada.vox`) | Lote 12 · vox/12 | C | furniture/window_small · 16×11×16 voxels | a integrar |
| 161 | Janela 2x2 em cruz (fechada) (`janela-2x2-cruz-C-fechada.vox`) | Lote 12 · vox/12 | C | furniture/styled_window / window_frame + window_shutter · 32×16×28 voxels | a integrar |
| 162 | Janela 1x1 em cruz (aberta) (`janela-1x1-cruz-C-aberta.vox`) | Lote 12 · vox/12 | C | furniture/window_small (folhas abertas) · 16×14×16 voxels | a integrar |
| 163 | Janela 2x2 em cruz (aberta) (`janela-2x2-cruz-C-aberta.vox`) | Lote 12 · vox/12 | C | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 32×23×28 voxels | a integrar |
| 164 | Janela 1x1 de treliça (fechada) (`janela-1x1-trelica-C-fechada.vox`) | Lote 12 · vox/12 | C | furniture/window_small · 16×11×15 voxels | a integrar |
| 165 | Janela 2x2 de treliça (fechada) (`janela-2x2-trelica-C-fechada.vox`) | Lote 12 · vox/12 | C | furniture/styled_window / window_frame + window_shutter · 31×16×27 voxels | a integrar |
| 166 | Janela 1x1 de treliça (aberta) (`janela-1x1-trelica-C-aberta.vox`) | Lote 12 · vox/12 | C | furniture/window_small (folhas abertas) · 16×14×15 voxels | a integrar |
| 167 | Janela 2x2 de treliça (aberta) (`janela-2x2-trelica-C-aberta.vox`) | Lote 12 · vox/12 | C | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 31×23×27 voxels | a integrar |
| 168 | Janela 1x1 de pedra (fechada) (`janela-1x1-pedra-C-fechada.vox`) | Lote 12 · vox/12 | C | furniture/window_small · 16×11×15 voxels | a integrar |
| 169 | Janela 2x2 de pedra (fechada) (`janela-2x2-pedra-C-fechada.vox`) | Lote 12 · vox/12 | C | furniture/styled_window / window_frame + window_shutter · 31×16×27 voxels | a integrar |
| 170 | Janela 1x1 de pedra (aberta) (`janela-1x1-pedra-C-aberta.vox`) | Lote 12 · vox/12 | C | furniture/window_small (folhas abertas) · 16×14×15 voxels | a integrar |
| 171 | Janela 2x2 de pedra (aberta) (`janela-2x2-pedra-C-aberta.vox`) | Lote 12 · vox/12 | C | furniture/styled_window / window_frame + window_shutter (folhas abertas) · 31×23×27 voxels | a integrar |
| 172 | Portão (`portao-C.vox`) | Lote 12 · vox/12 | C (Paliçada) | furniture/gate · 48×8×23 voxels | a integrar |
| 173 | Cerca (`cerca-C.vox`) | Lote 12 · vox/12 | C (Mureta de pedra) | props/fence_* (estilos e juntas) · 50×7×15 voxels | a integrar |
| 174 | Estátua (`estatua-C.vox`) | Lote 13 · vox/13 | C | furniture/statue · 25×20×48 voxels | a integrar |
| 175 | Barraca de venda (`barraca-C.vox`) | Lote 13 · vox/13 | C | furniture/stall (3×3) + stall_shelf · 30×29×37 voxels | a integrar |
| 176 | Vaso pintado (boca centralizada, 2ª rodada) (`vaso-C.vox`) | Lote 13 · vox/13 | C | furniture/vase_big (`PartKind.Vase`) · 12×10×19 voxels | a integrar |
| 177 | Poste de luz (`poste-C.vox`) | Lote 13 · vox/13 | C | furniture/lamppost / lamppost_2 · 29×9×38 voxels | a integrar |
| 178 | Estandarte de tecido (`estandarte-C.vox`) | Lote 13 · vox/13 | C | furniture/clothbanner (+ pole, cloth) · 22×8×33 voxels | a integrar |
| 179 | Porta 2x4 (parte0) (`porta-2x4-parte0.vox`) | Lote 12 · vox/12 | aprovada em 2×4 (uma folha), 3×4 e 4×4 (duas folhas) | furniture/door_* por tamanho · 21×13×40 voxels | depende de outra frente (construção: escolher 2×4, 3×4 ou 4×4 no menu e tirar a união automática) |
| 180 | Porta 2x4 (parte1) (`porta-2x4-parte1.vox`) | Lote 12 · vox/12 | aprovada em 2×4 (uma folha), 3×4 e 4×4 (duas folhas) | furniture/door_* por tamanho · 14×7×36 voxels | depende de outra frente (construção: escolher 2×4, 3×4 ou 4×4 no menu e tirar a união automática) |
| 181 | Porta 3x4 (parte0) (`porta-3x4-parte0.vox`) | Lote 12 · vox/12 | aprovada em 2×4 (uma folha), 3×4 e 4×4 (duas folhas) | furniture/door_* por tamanho · 31×13×40 voxels | depende de outra frente (construção: escolher 2×4, 3×4 ou 4×4 no menu e tirar a união automática) |
| 182 | Porta 3x4 (parte1) (`porta-3x4-parte1.vox`) | Lote 12 · vox/12 | aprovada em 2×4 (uma folha), 3×4 e 4×4 (duas folhas) | furniture/door_* por tamanho · 12×7×36 voxels | depende de outra frente (construção: escolher 2×4, 3×4 ou 4×4 no menu e tirar a união automática) |
| 183 | Porta 3x4 (parte2) (`porta-3x4-parte2.vox`) | Lote 12 · vox/12 | aprovada em 2×4 (uma folha), 3×4 e 4×4 (duas folhas) | furniture/door_* por tamanho · 12×7×36 voxels | depende de outra frente (construção: escolher 2×4, 3×4 ou 4×4 no menu e tirar a união automática) |
| 184 | Porta 4x4 (parte0) (`porta-4x4-parte0.vox`) | Lote 12 · vox/12 | aprovada em 2×4 (uma folha), 3×4 e 4×4 (duas folhas) | furniture/door_* por tamanho · 41×13×40 voxels | depende de outra frente (construção: escolher 2×4, 3×4 ou 4×4 no menu e tirar a união automática) |
| 185 | Porta 4x4 (parte1) (`porta-4x4-parte1.vox`) | Lote 12 · vox/12 | aprovada em 2×4 (uma folha), 3×4 e 4×4 (duas folhas) | furniture/door_* por tamanho · 17×7×36 voxels | depende de outra frente (construção: escolher 2×4, 3×4 ou 4×4 no menu e tirar a união automática) |
| 186 | Porta 4x4 (parte2) (`porta-4x4-parte2.vox`) | Lote 12 · vox/12 | aprovada em 2×4 (uma folha), 3×4 e 4×4 (duas folhas) | furniture/door_* por tamanho · 17×7×36 voxels | depende de outra frente (construção: escolher 2×4, 3×4 ou 4×4 no menu e tirar a união automática) |
| 187 | Colmeia (`colmeia-B.vox`) | Lote 13 · vox/13 | B | furniture/beehive · 20×13×25 voxels | a integrar |
| 188 | Troféu do chefe orc (`trofeu-C.vox`) | Lote 13 · vox/13 | C (chifre de guerra, 2ª rodada) | furniture/trophystand · 15×10×25 voxels | a integrar |

## 2. Aprovados sem VOX isolado (movimentos, variações e o que MODELOS_PARA_REVER cita)

| # | Peça ou movimento | Lote | Escolha aprovada | Onde entra no jogo | Estado |
| --- | --- | --- | --- | --- | --- |
| E1 | Estocada da lança | 1 | `lote1-milicia.png` (`preview_lote1.militia(k, True)`) | `VillagerModel` (golpe da lança da milícia) | **integrado** (Lote A, 22/12) |
| E2 | Suporte com 1 a 4 armas | 1 | `lote1-milicia.png` | `ObjectArtRenderSystem` (lanças em pé por arma guardada) | **integrado** (Lote A, 22/12) |
| E3 | Pasto rapado (relva) | 1 | 04 A/B/C da v2 | bloco ou cobertura do cercado | depende de outra frente (zonas de pasto) |
| E4 | Trilha pisada | 1 | 08 A/B (naturais) | bloco de caminho | a integrar |
| E5 | Trilha por construção | 1 | 08 C | caminho pavimentado | a integrar: C só por construção do jogador, permanente; A pelo passo e B pelas carroças nascem sozinhas (decisão de 20/12, `DECISOES-ARTE.md`) |
| E6 | Ponte (tabuleiro e estaca) | 1 | construção livre por blocos, sem laterais obrigatórias | blocos de ponte | em aberto |
| E7 | Orc com o cesto do saque (item e quantidade à vista) | 2 | 01A | orc carregando | a integrar |
| E8 | Batedor orc sem armadura | 2 | A/B/C da revisão (`orcs-saque-batedor.png`) | batedor | a integrar |
| E9 | Rastros (sola de bota) | 2 | 03B | rastros no chão | a integrar |
| E10 | Posto tomado (caveira com chifres) | 2 | 09B | poste dos orcs | a integrar |
| E11 | Ruínas queimadas: depósito, totem, tendas, jaula, fogueira | 2 | 04 a 08, fogueira revisada (`acampamento-queimado.png`, `fogueira-orc.gif`) | acampamento destruído; fogo só à noite, em partícula | a integrar |
| E12 | Guardas e mercadores das vilas vizinhas | 2 | 10 A a G, um par por vila (`vilas-sete.png`) | vizinhos | a integrar |
| E13 | Batedores anteriores | 2 | — | — | rejeitado |
| E14 | Rastejante (andar, rondar, atacar, fugir, morrer) | 3 | 01 A/B/C como variações | criatura das cavernas | a integrar |
| E15 | Sentinela de pedra (dormente, levantar, andar, golpe, desabar) | 3 | 02 por tema de ruína | criatura das ruínas | a integrar |
| E16 | Morcego | 3 | 03 A/B/C | criatura nova | a integrar |
| E17 | Cristal, cogumelo luminoso, ninho, tijolo antigo com musgo | 3 | 04 a 07 A/B/C como variações | blocos e peças da gruta | a integrar |
| E18 | Porta de pedra e arca antiga | 3 | 08 e 09 por tema (A gelo, B natureza, C realeza) | ruínas | a integrar |
| E19 | Lampião de cristal | 3/4 | 10, modelo único da vila, sem tema | furniture/crystallamp (hoje usa o poste) | a integrar |
| E20 | Relíquias | 4 | máscara solar, ave de jade, ânfora celeste, coroa de rubi, lua de marfim | itens e pedestal | a integrar |
| E21 | Bancada de alquimia | 4 | 05 B | furniture/alchemybench (hoje a do carpinteiro) | a integrar |
| E22 | Frasco vazio e cheio, sete fórmulas | 4 | 07 C, 08 C | itens de alquimia | a integrar |
| E23 | Gesto de beber e efeitos das cinco fórmulas | 4 | 09 C, `lote4-efeitos.gif` | `VillagerModel` | a integrar |
| E24 | Pedestal, sino de prata, lente na balista, vela na mão, almofariz (pedra cinza, pilão de madeira) | 4 | `lote4-vila.png` | peças e itens | a integrar |
| E25 | Arado (item e peça), boi na lavoura, canga | 5 | `lote5-objetos.png`, `lote5-campo.gif` | lavoura e carroça | depende de outra frente (gado) |
| E26 | Poses do gado | 5 | `lote5-campo.gif` | gado | depende de outra frente (gado) |
| E27 | Avisos "falta rampa" e "falta ponte" | 5 | `lote5-objetos.png` | `CartBarrier` (hoje estaca com placa) | a integrar |
| E28 | Resgate (aldeão carregando um caído) e estandarte carregado, caído, fincado, mastro vazio | 5 | `lote5-estrada.gif`, `lote5-objetos.png` | `VillagerModel`, estandarte | a integrar |
| E29 | Orcs por função: chefe (escala 1,46), saqueador, escalador, escavador, capturador | 5 | `lote5-orcs.png`, sem armadura | orcs | a integrar |
| E30 | Lanceiro, demolidor, arqueiro e porta-escudo orcs | 5 | arte aprovada | orcs | depende de outra frente (mecânica das quatro classes em aberto) |
| E31 | Ícones do lote 6 (49) e do lote 9 (27) | 6, 9 | estilo A nos itens, C nas marcas e títulos | `Resources/uiicons`, `Cozy.ItemIcon` | depende de outra frente (interface; lista S1–S76 abaixo) |
| E32 | Carvalho A/B/C, pinheiro A2 (B2 no frio), bétula A/B (C no outono), macieira A/C, laranjeira A/B/C, cacto A/B/C | 8 | portes médios; pequenos e grandes em A; carvalho antigo como quarto porte | `flora.py`, `trees.py` | a integrar |
| E33 | Mudas, arbustos, grama, brotos, samambaias, flores, cogumelos, vegetação aquática | 8 | todas as variações | `flora.py` | a integrar |
| E34 | Mó lateral do moinho | 10 | `lote10-mo-lateral.gif` (`preview_mo_lateral.py`): mó aberta, só a manivela lateral | machines/millstone | a integrar |
| E35 | Tecido do tear pela produção | 10 | `lote10-tecidos.png` (o verde-petróleo é só exemplo) | furniture/loom | a integrar |
| E36 | Animações de uso das dez oficinas | 10 | `lote10-uso-1.gif` a `-5.gif` (`preview_oficinas_uso.py`) | `VillagerModel` + peças | a integrar |
| E37 | Tecidos, colchas e estofados personalizados | 11 | ideia aprovada, cores ilustrativas | móveis | a integrar: cor escolhida ao fabricar, gasta tinta das flores (26/12, `DECISOES-ARTE.md`) |
| E38 | Caixotes e cofres da 2ª rodada; lampião A de `lote11-v2-luz.png` | 11 | — | — | rejeitado (o lampião A só como referência) |
| E39 | Porta de 5 × 4 | 12 | — | — | rejeitado |
| E40 | Chafariz: cascata em taças (C) e jatos em arco (A) com o pássaro de bronze (B) no centro | 13 | 5 × 5 e 7 × 7 (`lote13-agua-v2-*.gif`, `lote13-centros.png`) | furniture/fountain (7 × 7 hoje) | a integrar (o 5 × 5 pede ocupação nova: decisão) |
| E41 | Chafarizes da 1ª e 2ª rodadas, 3 × 3, centro anterior | 13 | — | — | rejeitado |
| E42 | Fonte de parede (B) | 13 | uma, três e cinco bicas | — | em aberto |
| E43 | Fogueira da vila | 13 | A, pedras baixas (2ª rodada); fogo em partícula | furniture/fire_stone (nível 2 da EXTRA-10) | **integrado** (EXTRA-10, 25/12) |
| E44 | Santuário | 13 | remover do jogo | `PartKind` 26, reservado | **removido** (EXTRA-10, 25/12) |
| E45 | Troféus A/B da 1ª rodada | 13 | — | — | rejeitado |
| E46 | Cervo de outono C (110 %), urso macho C (124 %), filhote de guarda C (110 %, medalhão) | 14 | `lote14-portes.png` | fauna | **integrado** (lote G, 27/12) |
| E47 | Carroças estacionadas inclinadas (vila e mercadores) e mochila de couro com manta | 14 | A/A e B (`lote14-apoios.png`, `lote14-trouxas.png`) | carroças, viagem | a integrar |
| E48 | Movimentos: triturar, destilar, conferir o frasco; ronda, bote, fuga e queda do rastejante; despertar, golpe e desabamento da sentinela; pairar, mergulhar e repousar do morcego | 14 | `preview_movimentos14.py` | com as peças dos lotes 3 e 4 | a integrar |
| E49 | Javali | 14 | — | — | rejeitado (fora do escopo) |
| E50 | Cervos v3 A/B/C (corças e filhotes), coelho adulto e passada, lobos A/C, ursos A/B/C com filhotes (meia-lua do urso-negro), lobo ártico A | fauna | `coelho-normal.gif`, `artico-v2.png` | `animals.py` | **integrado** (lote G, 27/12) |
| E51 | Nove peixes da v1, filhotes de coelho A/B/C da v3, lobo de guarda (medalhão → coleira → peitoral) | fauna | `peixes-v1.png`, `coelhinhos-v3.png`, `lobo-guarda-opcoes.png` | `animals.py` | **integrado** (lote G, 27/12) |
| E52 | Carneiro e cordeiro B | fauna | — | — | rejeitado |
| E53 | Clãs, patentes do Presa Rubra, berserker A, tamborileiro C, feiticeiro rúnico A, mestre de feras v5 B, senhores da guerra | orcs | `clas-orcs-v1/v2.png`, `orcs-patentes.png`, `orcs-classes-*.png`, `orcs-feiticeiro.png`, `orcs-mestre-feras-v5.png`, `orcs-sete-*.png` | orcs | depende de outra frente (clãs: direção não implementada) |
| E54 | Porta-escudos (heráldica), recompensas, relíquias equipadas e instaladas | orcs | — | — | em aberto |
| E55 | Domador A/B/C, xamã A, mestre de feras v4 e B1/B2/B3 | orcs | — | — | rejeitado |
| E56 | Totem, tendas, depósito (três enchimentos), jaula aberta e fechada, fogueira (fogo em partícula à noite), tocas de lobo e de urso, marco do posto de pé e caído | fronteira | "Já aprovados e ligados" | `frontier.py` | já integrado |
| E57 | Carroça A da vila e C dos mercadores, com carga e pose do condutor a pé | fronteira | "Já aprovados e ligados" | `things.cart_models` | já integrado |

## 3. Sprites (76 PNG): só inventário

São da frente de interface (coordenar com ela; não entram nos lotes de modelos).

| # | Arquivo | Nome | Tamanho | Estado |
| --- | --- | --- | --- | --- |
| S1 | `sprites/06/01.png` | Leite | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S2 | `sprites/06/02.png` | Queijo | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S3 | `sprites/06/03.png` | Carroça | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S4 | `sprites/06/04.png` | Arreio | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S5 | `sprites/06/05.png` | Cristal | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S6 | `sprites/06/06.png` | Cogumelo luminoso | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S7 | `sprites/06/07.png` | Glândula | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S8 | `sprites/06/08.png` | Peixe cego | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S9 | `sprites/06/09.png` | Coração de pedra | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S10 | `sprites/06/10.png` | Relíquia | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S11 | `sprites/06/11.png` | Tábua | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S12 | `sprites/06/12.png` | Lampião | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S13 | `sprites/06/13.png` | Pedestal | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S14 | `sprites/06/14.png` | Lente | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S15 | `sprites/06/15.png` | Barra de prata | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S16 | `sprites/06/16.png` | Barra de ouro | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S17 | `sprites/06/17.png` | Sino de prata | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S18 | `sprites/06/18.png` | Joia | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S19 | `sprites/06/19.png` | Almofariz | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S20 | `sprites/06/20.png` | Frasco vazio | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S21 | `sprites/06/21.png` | Bancada | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S22 | `sprites/06/22.png` | Cura | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S23 | `sprites/06/23.png` | Febre | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S24 | `sprites/06/24.png` | Visão | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S25 | `sprites/06/25.png` | Óleo | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S26 | `sprites/06/26.png` | Vigor | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S27 | `sprites/06/27.png` | Pele de pedra | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S28 | `sprites/06/28.png` | Adubo | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S29 | `sprites/06/29.png` | Febre | 48×48 | integrado em 26/12 (`Sprites/marcas`), sem uso na tela |
| S30 | `sprites/06/30.png` | Em viagem | 48×48 | integrado em 26/12 (`Sprites/marcas`), sem uso na tela |
| S31 | `sprites/06/31.png` | Veterano | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S32 | `sprites/06/32.png` | Cicatriz | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S33 | `sprites/06/33.png` | Liberto | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S34 | `sprites/06/34.png` | Enlutado | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S35 | `sprites/06/35.png` | Curado | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S36 | `sprites/06/36.png` | Calejado de fome | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S37 | `sprites/06/37.png` | Mestre | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S38 | `sprites/06/38.png` | Viajado | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S39 | `sprites/06/39.png` | Pai ou mãe de família | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S40 | `sprites/06/40.png` | Fundador | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S41 | `sprites/06/41.png` | Lenhador de mão cheia | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S42 | `sprites/06/42.png` | Toupeira da vila | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S43 | `sprites/06/43.png` | Mãos de construtor | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S44 | `sprites/06/44.png` | Artesão dedicado | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S45 | `sprites/06/45.png` | Mão verde | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S46 | `sprites/06/46.png` | Catador de frutinhas | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S47 | `sprites/06/47.png` | Pescador de histórias | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S48 | `sprites/06/48.png` | Terror dos orcs | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S49 | `sprites/06/49.png` | Anjo da guarda | 48×48 | integrado em 26/12 (`Sprites/marcas`) |
| S50 | `sprites/09/01.png` | Espada de madeira | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S51 | `sprites/09/02.png` | Arado | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S52 | `sprites/09/03.png` | Lança da milícia | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S53 | `sprites/09/04.png` | Suporte de armas | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S54 | `sprites/09/05.png` | Pele | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S55 | `sprites/09/06.png` | Couro | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S56 | `sprites/09/07.png` | Faca de curtume | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S57 | `sprites/09/08.png` | Besta | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S58 | `sprites/09/09.png` | Esquadro | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S59 | `sprites/09/10.png` | Cofre | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S60 | `sprites/09/11.png` | Banca de mercado | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S61 | `sprites/09/12.png` | Boneco de treino | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S62 | `sprites/09/13.png` | Bancada de aprendiz | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S63 | `sprites/09/14.png` | Poste de luz | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S64 | `sprites/09/15.png` | Tear | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S65 | `sprites/09/16.png` | Bancada de pedreiro | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S66 | `sprites/09/17.png` | Tapete | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S67 | `sprites/09/18.png` | Vaso | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S68 | `sprites/09/19.png` | Luminária | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S69 | `sprites/09/20.png` | Bandeira de tecido | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S70 | `sprites/09/21.png` | Forno | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S71 | `sprites/09/22.png` | Moinho | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S72 | `sprites/09/23.png` | Forja | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S73 | `sprites/09/24.png` | Bigorna | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S74 | `sprites/09/25.png` | Forno de cerâmica | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S75 | `sprites/09/26.png` | Fundição | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |
| S76 | `sprites/09/27.png` | Bancada de trabalho | 120×120 | integrado em 26/12 (`Sprites/itemicons`) |

## 4. Divisão em lotes (na ordem em que o jogador vê as coisas)

Cada lote é independente dos outros (gerador próprio, sem mexer em regra de jogo) e é validado em Unity com capturas de repouso e uso.

| Lote | O quê | Peças | Observação |
| --- | --- | --- | --- |
| **A** | Lavoura (terra A em três umidades, sete culturas × quatro fases), lança da milícia com a estocada, suporte de armas com as lanças guardadas, poço | 34 VOX + 2 movimentos/estados (E1, E2) | Ocupação do poço (2 × 2) e do suporte (2,7 blocos) contra 1 bloco: dúvida para o Felipe |
| **B** | Vegetação: árvores nos portes, mudas e plantas menores, trilha pisada A/B | 0 VOX (E32, E33, E4) | Geradores `preview_lote8.py`, `preview_portes8.py`, `preview_pinheiro_v2.py`; árvores aparecem no primeiro minuto |
| **C** | Móveis da casa: camas, cadeiras, mesas, mesas laterais, baú, caixote, cofre, lampião, tapetes, vasos de flores | 22 VOX | Tapetes que se juntam e as partes móveis (tampas do baú e do cofre) |
| **D** | Oficinas em repouso e em uso, mó lateral, tecido do tear pela produção | 10 VOX + E34, E35, E36 | Conferir a ocupação da fundição (27 de fundo) e do tear (21 de largura) |
| **E** | Construção: folhas, batentes, janelas 1 × 1 e 2 × 2 abertas e fechadas, portão e cerca | 72 VOX | Portas 2/3/4 ficam para a frente de construção (8 VOX) |
| **F** | Praça e vila: estátuas, barracas, vasos pintados, postes, estandartes, colmeia, troféu, chafarizes (a fogueira A e a retirada do santuário já entraram, na EXTRA-10) | 17 VOX + E40 | Chafariz 5 × 5 pede decisão de ocupação |
| **G** | Fauna selvagem: cervos, coelhos, lobos, ursos, ártico, peixes, filhotes, lobo de guarda, portes do lote 14 | 0 VOX (E46, E50, E51) | **Integrado** em 27/12 (seção 7) |
| **H** | Orcs e defesa: saque, batedores, rastros, posto tomado, ruínas queimadas, orcs por função, vizinhos, resgate e estandarte, avisos da carroça, carroças estacionadas e mochila | 0 VOX (E7–E12, E27–E29, E47) | — |
| **I** | Cavernas e alquimia: criaturas com os movimentos do lote 14, gruta, ruínas, relíquias, bancada, frascos, gesto de beber, lampião de cristal e peças do lote 4 | 0 VOX (E14–E24, E48) | — |
| depende | Fauna de criação (25 VOX), arado/boi/canga/poses do gado, pasto rapado; portas 2/3/4 (8 VOX); ícones (76 PNG); clãs orcs | 33 VOX + 76 PNG | Com as frentes de mecânica de animais, construção, interface e orcs |

## 5. O que entrou

### Lote A (22/12)

Peça a peça, pelo gerador (portado do pacote para `Tools/voxart`, gravado por `python Tools/voxart/build.py`; `python Tools/voxart/confere_astra.py . <pacote> lavoura` confere geometria e cores contra os VOX aprovados: todas iguais).

| Peça | Gerador no jogo | Modelos | O que muda no jogo |
| --- | --- | --- | --- |
| Lança B | `villager.spear_study`, `villager.tool("spear")`, `things.militiaspear_item` | `villager/tool_spear`, `items/militiaspear` (novos) | Na mão do miliciano com lança (antes a espada do guarda), apontando +z, a haste 2 × 2 na mão (x 0..1, y 0..1), a lâmina em x −1..2, pé 9 atrás e ponta 31 à frente. O golpe é a **estocada** (`VillagerModel`, constantes `Thrust*`): as duas mãos na haste, 12° para o meio, recua e sai reta à frente; o tronco inclina −3° a 6°. No chão e na pilha, deitada e reduzida a 1/5 (`ItemArt`), porque tem 41 voxels |
| Suporte B | `things.weaponrack`, `things.weaponrack_spear`, `RACK_SPEARS` | `furniture/weaponrack`, `furniture/weaponrack_spear` (novos) | O suporte vazio no lugar do boneco de treino; uma lança em pé por lança guardada (até 4), nos encaixes do estudo (`ObjectArtRenderSystem.RackSpears`). Desde 22/12 (F-004) as fundas aparecem penduradas nos encaixes de fora primeiro (provisório) |
| Poço 07A de madeira | `things.well` (o `well(0)` do estudo com a cobertura de madeira de `preview_poco_madeira`) | `furniture/well` (novo; o caminho que o jogo já procurava) | No lugar do baú de pedra. O poço de pedra antigo (`frontier/well`) fica gerado e sem uso |
| Lavoura | `lavoura.py` (`study_bed` é o `preview_lote7.bed` só com a terra A e as variantes aprovadas) | `props/furrow` (mesmo caminho e `.meta`), `props/furrow_dry`, `props/furrow_wet` (novos), `props/<cultura>_<fase>` (os 28 de antes, mesmos caminhos e `.meta`) | O monte da terra A em três umidades (seca quando pede água, escura com `WaterDays` > 0, como a aba da lavoura conta); a planta já traz a altura do monte (o `FurrowHeight` saiu) e gira só meia volta (o monte corre ao longo de x). O bloco Farmland nos tons da terra A (topo 643822, lados 784E34) |

Paleta: 20 cores novas no fim de `FIXED` (`CROP_*`, índices 152–171); as outras cores do estudo foram para a vizinha da paleta a menos de 18 em RGB (tabela `lavoura.HEX`). Os `.vox` novos ganharam `.meta` no formato dos outros (o `testar.ps1` apaga a cópia de teste, então os GUIDs foram gerados aqui; o Unity os aceita como estão).

Verificação: folhas `Tools/voxart/conferencia_astra.py` (peça ao lado do aldeão) comparadas com `lote1-vila.png`, `lote1-milicia.png`, `poco-a-madeira.png` e `lote7-aprovados.png`; capturas do jogo pelo teste `ArteCapture.LoteA` (grupo arte): lavoura nas quatro fases, terra nas três umidades, suportes de 0 a 4 lanças, poço com aldeão, lanças no chão, estocada. `AnimationClipTests` tem agora um miliciano em estocada.

**Decisões abertas para o Felipe**

- ~~Ocupação do poço~~: decidido em 22/12 (F-003): a peça ocupa 2 × 2 (3 de altura) e o modelo fica no meio dos quatro blocos (`ObjectArtRenderSystem.WellShift`); está no `AnimationClipTests` com quem tira água ao lado.
- ~~Ocupação do suporte~~: decidido em 22/12 (F-003): a peça ocupa 3 × 1 × 2; acima dos 2 de altura (o topo do cavalete, 2,2, e as lanças, até 4,5) é só desenho, e a colocação pede 5 blocos livres acima do chão (`PartCatalog.RackHeadroom`, `PlaceError.LowCeiling`: sob um teto de 3 as lanças atravessariam). Está no `AnimationClipTests`, com quem pega a arma ao lado.
- ~~Fundas no suporte~~: decidido em 22/12 (F-004): penduradas, até 4, ocupando lugar de arma como as lanças (até 4 armas no total). Provisório a rever: o modelo do item reduzido a 60% e pendurado na travessa de cima, entre dois ganchos, nos encaixes de fora primeiro (`ObjectArtRenderSystem.SlingAt`; PENDENCIAS).
- A lança tem 4,1 blocos: na estocada a ponta vai a 4 blocos do corpo.

### Adendo H4 (22/12): Druida A2, Mago de fogo C2, Rubro, fauna, elemental B3, grande guardião B8 e as formas do Druida

Pacotes locais (fora do Git): `Captures/Arte/Modelos-Astra/H4/` (18 VOX), `H4/Fauna/` (15), `H4/Elemental-B3/` (1), `H4/Guardiao-B8/` (1) e `H4/Druida-Bosque-A/` (5). Todas as peças vêm pelo gerador, portado para `Tools/voxart/h4.py` (e `estudos_fauna.py`, os estudos de cervo, lobo e urso copiados de `animals.py` do pacote): cada caixa leva o nome do pedaço a que pertence, e as partes móveis saem dali. `python Tools/voxart/confere_h4.py <pacote H4>` confere as funções contra os 40 VOX: **todas iguais** em geometria e cor.

Paleta: 67 cores novas no fim de `FIXED` (`H4_<hex>`, índices 172 a 238; 240 a 246 seguem do editor de referências). As outras cores do estudo foram para a vizinha da paleta a até 9 em cada canal (as mais usadas ficam exatas). Escalas do pacote (1,55 do Rubro; 1,32 dos espíritos e do guardião) só no desenho do jogo, uma vez (`DragonArt.Scale`, `ForestRenderSystem.SpiritScale`, `ForestRenderSystem.GreatGuardianScale`); os `.vox` ficam na escala do estudo. `.vox` novos com `.meta` de GUID novo, no formato dos outros.

| # | Peça (VOX do pacote) | Escolha | Onde entra no jogo | Estado |
| --- | --- | --- | --- | --- |
| H1–H7 | Druida, partes 0 a 6 (`druida-A2-parte0..6.vox`) | A2 | o aldeão de hoje (torso, cabeça, cabelo, botas, mãos): já são as peças do jogo | já integrado (as partes do aldeão) |
| H8 | Druida, parte 7: o traje (`druida-A2-parte7.vox`) | A2, galhada e folhas | `villager/torso_druid[_beard][_tail][_seat]` (o manto no lugar do torso), `villager/crown_druid` (galhada e coroa de folhas, na cabeça), `villager/tool_druidstaff` (cajado) | **integrado** |
| H9–H15 | Mago, partes 0 a 6 | C2 | as peças do aldeão de hoje | já integrado (as partes do aldeão) |
| H16 | Mago, parte 7: o traje (`mago-C2-parte7.vox`) | C2: sem coroa, ombreiras menores | `villager/torso_firemage[_beard][_tail][_seat]`, `villager/tool_firestaff` | **integrado** |
| H17 | Rubro em terra (`rubro-terra.vox`) | Rubro, +55 % | saiu em 26/12: em terra ele usa o corpo único de `rigs/dragon`, com as asas V4 recolhidas (seção Animações) | **substituído** |
| H18 | Rubro de asas abertas (`rubro-asas.vox`) | Rubro, +55 % | `rigs/dragon` (o corpo, com juntas) e as asas V4 em malha (`DragonWings`), em todos os estados | **integrado** |
| F1–F3 | Fadas A, B, C (`fadas-A/B/C.vox`) | as três | o grupo da prévia separado: `fauna/fairy_a/b/c` (uma fada cada); as duas fadas de cada flor-da-lua, na volta de antes | **integrado** |
| F4–F6 | Corujas A, B, C | as três | `fauna/owl_a/b/c`, no alto das árvores ancestrais (variante pela árvore) | **integrado** |
| F7 | Cervo-branco C | C | `fauna/whitedeer` + quatro canelas (o passo do cervo); pescoço parado | **integrado** |
| F8–F10 | Espíritos A (cervo), B (urso), C (lobo) | os três, 1,32 | `fauna/spirit_deer/bear/wolf`: o espírito da floresta é o bicho próprio dela (`AncientForests.SpiritKindOf`) | **integrado** |
| F11 | Abutre B | B | `fauna/vulture` + asas (batendo ±15° como antes), circulando sobre a encosta | **integrado** |
| F12 | Escaravelho C | C | `fauna/beetle` (enrolado: 0,8 do tamanho, como o cubo de antes encolhia) | **integrado** |
| F13–F15 | Salamandras A, B, C | as três | `fauna/salamander_a/b/c` (variante pela casa de cada uma) | **integrado** |
| — | Guardião (A/B/C da fauna) e elemental antigo | — | — | rejeitado (o guardião menor segue provisório, a arte dele em revisão) |
| E-H4 | Dragão errante dos eventos (H4-7) | o mesmo Rubro | a segunda tinta de `rigs/dragon` e das asas V4: o mesmo corpo, poses e escala, em azul-cinza (cada cor do Rubro trocada por ferro e ardósia da paleta) | **integrado** |
| G1 | Elemental de fogo B3 (`elemental-B3.vox`) | B3 (magma) | `fauna/elemental` + cabeça, ombros e punhos (pivôs nas juntas); labaredas, coluna da base e fagulhas viram partículas de cubinhos (`CubeFx.Fire`), com as chamas girando de antes | **integrado** |
| G2 | Grande guardião B8 (`guardiao-B8.vox`) | B8, casca espessa, 1,32 | `fauna/guardian` + cabeça, braços e pernas; `ForestRenderSystem.DrawGreatGuardian` monta | **modelo pronto, aguardando a mecânica do grande guardião** (o jogo tem só os guardiões menores, 3 a 5 por floresta, que seguem provisórios) |
| D1 | Druida, forma de lobo (`lobo-A.vox`) | Bosque A | `rigs/druid_wolf` (corpo com juntas) | **integrado** |
| D2 | Druida, forma de urso (`urso-A.vox`) | Bosque A | `rigs/druid_bear` (corpo com juntas) | **integrado** |
| D3 | Druida, forma de cervo (`cervo-A.vox`) | Bosque A | `rigs/druid_deer` (corpo com juntas) | **integrado** |
| D4–D5 | Druida, coruja pousada e de asas abertas (`coruja-pousada-A.vox`, `coruja-asas-A.vox`) | Bosque A: a mesma forma em duas poses | `rigs/druid_owl` (pousada) e `rigs/druid_owl_flying` (asas abertas, três ossos cada) | **integrado** |

Medidas finais (blocos de 10 voxels; largura × comprimento × altura): Rubro em terra 7,9 × 17,5 × 8,4 e de asas abertas 21,9 (envergadura) × 17,5 × 8,4; espíritos (1,32) cervo 4,5 × 5,5 × 5,5, urso 4,5 × 6,5 × 4,4, lobo 4,5 × 6,1 × 4,4; elemental 4,8 × 1,7 × 3,4 de pedra (5,2 com as labaredas, que agora são partícula; o provisório tinha 2,6 de chamas); grande guardião (1,32) 11,7 × 10,8 × 8,6; cervo-branco 2,3 × 4,0 × 4,2; coruja 1,5 × 1,3 × 2,0; fada 1,0 × 0,5 × 0,9; abutre 1,9 × 3,6 × 2,6; escaravelho 2,4 × 2,7 × 1,7; salamandra 2,3 × 4,3 × 1,3; formas do Druida: lobo 1,6 × 4,6 × 2,5, urso 2,6 × 4,9 × 3,0, cervo 2,5 × 4,0 × 4,2, coruja pousada 1,5 × 1,4 × 2,1 e de asas abertas 5,3 × 2,2 × 1,9.

**Como o traje entra no aldeão.** O estudo põe o traje sobre o aldeão parado, com mãos e cabeça dentro dele. No jogo o tronco do traje vira o torso do ofício e perde só o que fica onde o corpo passa (regras em `h4.torso_traje`): abaixo do torso (as botas), mangas e ombreiras até a altura 7 do torso (as mãos passam embaixo), o que sobressai na frente abaixo da altura 4 (as botas de quem senta no chão), a pedra do broche além de z 8 (as mãos na janela), um cilindro em volta do pescoço (o giro da cabeça e do cabelo) e, com barba, o peito (a barba cobre broche e gola); com rabo de cavalo, uma fenda nas costas; na cadeira, sem a capa que passaria pelo encosto (variantes `_seat`). As mãos dos dois ficam 2 voxels mais para fora (`VillagerModel.RobeHands`) nos mesmos movimentos; o cabelo comprido vai preso em rabo de cavalo; o manto sai na cama. O cajado usa o golpe da lança (estocada): o golpe de cima passaria a ponta do cajado pela galhada. Conferido por simulação das poses do `VillagerModel` (0 voxels um dentro do outro em todas as poses, magros e na porta) e pelo `AnimationClipTests` (Druida e Mago em quatro cabelos, com e sem barba, trabalhando, parados, carregando e sentado).

**Decisões abertas para o Felipe (adendo H4)**

- Manto do Druida e do Mago: a barra subiu 2 voxels (as botas), as mangas perderam as fileiras de baixo, as mãos foram 2 voxels para fora; com barba, saem o broche e a gola. Está bom assim?
- Cajado: só aparece trabalhando (como as ferramentas), em estocada; segurar o cajado em pé parado seria pose nova.
- Porta: ao passar por uma porta (a mesma regra que já recolhe as mãos de todo aldeão, `ByADoor`), o manto vira a variante `_door`, só até |x| 5 (4 na altura dos polegares), a galhada vai até |x| 9 e as mãos voltam para junto do corpo: o Druida e o Mago ocupam a largura do aldeão comum (torso com os ombros ±5, mãos a 8, cabelo e chapéu até ±9). Saem 709 voxels do manto do Druida (de 2056), 521 do do Mago (de 1838) e 273 da galhada (de 506; até 10,5 do eixo, porque a cabeça vira), só enquanto passam.
- Rubro: o clique na ficha do dragão continua a 6 blocos do ponto dele (a regra), e o corpo novo vai 9,6 blocos atrás e 7,8 à frente; o sopro no chão (10 blocos) sai da boca nova. O ninho (raio 30) cabe o dragão; colisão com paredes não existe (ele não tem ocupação na grade).
- Animações a rever: espírito girando devagar no lugar (como antes), cervo-branco sem pastar, coruja pousada no alto das árvores sem bater asas, escaravelho enrolado pela escala, o golpe do elemental é o punho direito indo 6 voxels à frente e voltando no meio segundo depois de cada pancada, formas do Druida sem a transição.

## 6. Animações aprovadas em 26/12 (Rubro, Druida e combate)

Decisões em `DECISOES-ARTE.md`. Fontes, fora do Git e só para leitura: `Tools/voxart/preview_rubro_furia2.py`, `preview_rubro_asa4.py`, `preview_queda.py`, `preview_asas_pisadas.py`, `preview_druida_bosque_v2.py` e `preview_combate3.py`, na pasta principal do projeto, e os vídeos de `Captures/Arte/`. As curvas foram portadas do código das prévias, com os números de lá.

**Corpos de juntas macias.** As prévias giram pedaços rígidos do modelo, e um pedaço rígido que gira entra no vizinho. No jogo, o Rubro e as formas do Druida são uma malha só (`Tools/voxart/rigs.py` → `Resources/Vox/rigs/*.bytes`): cada voxel tem até quatro ossos com pesos, que passam de um pedaço ao outro ao longo de alguns voxels. Na junta os voxels se apertam ou se esticam, e nenhum entra no outro. Só a boca é cortada de verdade. `Client/Vox/Rig.cs` refaz os cantos em Burst quando a pose muda; na pausa, nada é refeito.

**Asas V4.** Malha procedural (`Client/DragonWings.cs`): ombro, cotovelo, pulso, cinco dedos de três ossos e seis panos de 8 × 12 faces, a esquerda espelhando a direita. São as cores do estudo na paleta do jogo; nenhuma cor nova.

| Animação | Fonte | No jogo | Diferente da prévia |
| --- | --- | --- | --- |
| Rubro: repouso, rugido, sopro | `preview_rubro_furia2.py` | `DragonPose` (Idle, Sleep, Roar, Breath) | as asas são as V4 recolhidas (a prévia era de antes delas); dormindo, o mesmo repouso a 40% do ritmo |
| Rubro e errante: voo | `preview_rubro_asa4.py` | `DragonPose` (Fly) | o ombro sobe 3 voxels e a membrana se prende no dorso, e não dentro do flanco, para não entrar no corpo |
| Rubro: queda | `preview_queda.py` | `DragonPose` (Dive) e a regra em `DragonFury` | o pescoço dobra 18° no choque, e não 21°; a subida leva o tempo de aviso do jogo |
| Rubro: golpe de asas | `preview_asas_pisadas.py` | `DragonPose` (WingBeat) | a cauda não acompanha o peito para dentro do chão; na decolagem, emenda na subida da V4 |
| Druida: transformação | `preview_druida_bosque_v2.py` | `BeastMorph` | parte da cara e da roupa do aldeão; a volta é a mesma ao contrário |
| Druida: repouso, passos, golpes | `preview_druida_bosque_v2.py` | `BeastPose`, `BeastArt` | os passos contam a distância andada de verdade; o cervo abaixa o pescoço 42°, e não 50°; a pata do urso de pé e o casco do coice acompanham a canela; a asa da coruja encolhe ao fechar |
| Combate: as 21 poses e os acessórios | `preview_combate3.py` (Lote 3) | `CombatPose`, `CombatArt`, `Tools/voxart/combate.py` (`villager/combat_*`) | as mãos passam por fora da barba e do cabelo; tombado, o torso e a cabeça sobem um pouco; a mão gira com o que segura |

**Escolha das poses de combate** (`CombatArt`, só visual, refeita no fim de cada volta): espada em estocada quando não há lado livre, corte que varre com dois ou mais inimigos a até 3 blocos, senão alterna (o Aprendiz só faz o diagonal); de cada quatro voltas uma é de guarda, e de cada três a partir de Oficial; escudo alto contra flecha no ar ou alvo alto (chefe orc, criaturas do maciço); empurrão só de Especialista em diante; arco alto acima de 5,5 blocos, inclinado e mais rápido abaixo de 3,5; socorro com o frasco (poção, tônico), a atadura (do estoque) ou as ervas (Curandeiro e Druida, que não gastam nada, e o chá). A lança e a funda ficam como estavam.

**Custo do Rubro**: 14.638 faces no corpo e 2.180 nas duas asas, refeitas em 0,76 ms por quadro no editor (média de 769 poses, com outras rodadas no mesmo PC; `Dragon_EveryMove_DoesNotClip` escreve a medida no log).

**Folhas para comparar**: `AnimacoesCapture` (PlayMode, explícito) desenha cada movimento no jogo com a câmera e os segundos da prévia. **Provas**: `AnimationClipTests.Dragon_EveryMove_DoesNotClip`, `DruidForms_EveryMove_DoesNotClip` (inclui a pata apoiada que não desliza) e `CombatPoses_DoNotClip`. **Cenas**: `dragao-queda-e-asas`, `druida-animacoes`, `combate-poses`.

## 7. Lote G, fauna selvagem (27/12)

Peças E46, E50 e E51, sem VOX no pacote: os modelos saem dos geradores do Astra (`animals.py`, `preview_arctic.py`, `preview_kits.py`, `preview_guard_wolf.py`, `preview_portes14.py`, `preview_rabbit_stride.py`, `preview_fish.py`), portados em `Tools/voxart/fauna.py` e `estudos_fauna.py`. Conferidos célula por célula contra os originais: mesma forma e mesma cor. Nenhuma cor nova na paleta.

**Um corpo por bicho.** Cada modelo é uma malha com juntas macias (`Resources/Vox/rigs/*.bytes`), como as formas do Druida, com os mesmos ossos; as medidas de cada porte estão em `BeastFrame` (`BeastPose.cs`) e em `fauna.Medidas`. Quem dobra a malha é a placa de vídeo (`Client/Vox/SkinnedBody.cs`): o processador só põe os ossos no lugar. Onde duas pelagens têm a mesma forma, uma malha guarda as duas tintas.

| Bicho | Fonte | No jogo | Quem usa |
| --- | --- | --- | --- |
| Cervo A/B/C, corça e cria | `forest_deer` | `stag_a/b/c`, `doe_ab`, `doe_c`, `fawn_ab`, `fawn_c` | pelagem pelo lugar: canela no temperado (mel em um a cada três), mel no deserto, castanho no frio; macho com galhada, e a 110 % no outono |
| Coelho A/B/C e filhotes | `preview_rabbit_stride`, `preview_kits` | `rabbit_ab`, `rabbit_c`, `rabbit_kit_a/b/c` | pelagem pelo lugar; a lebre-das-neves é a B (Nuvem) |
| Lobo A (cinza) e C (castanho), filhotes | `wolf_study` | `wolf`, `wolf_pup` | pela toca, um terço castanhos |
| Lobo ártico A (Neve) e filhote | `preview_arctic` | `wolf_snow`, `wolf_snow_pup` | lobo-das-neves |
| Lobo de guarda: medalhão, coleira reforçada, peitoral | `preview_guard_wolf` | `wolf_guard_1/2/3`, `wolf_snow_guard_1/2/3` | pela amizade com o tratador: do começo, de 0,4 e de 0,8 (quando ganha nome) |
| Filhote de guarda C, 110 % | `preview_portes14` | `wolf_pup_guard`, `wolf_snow_pup_guard` | filhote do lobo de guarda |
| Urso A (pardo), B (preto, meia-lua), C (polar) e filhotes | `bear_study` | `bear_a/b/c`, `bear_cub_ab`, `bear_cub_c` | A e B pela toca; o macho a 124 %; o C, a 124 %, é o urso-gigante |
| Nove peixes | `preview_fish` | `fauna/fish_0` a `fish_8` | pequenos em qualquer água; médios e grandes conforme o rio ou o lago |

**Movimentos** (`BeastPose`, `HopPose`, `WildArt`): o passo é o das formas do Druida, aprovado em 26/12, com a pata apoiada parada no lugar; o coelho faz a passada revisada do Astra. O galope, a cabeça baixa (pastar, farejar, comer) e o coelho que se ergue sentado são novos, feitos sobre os mesmos ossos: **o Felipe ainda não viu**. A mordida é a da forma do Druida, no instante em que a regra morde. O corpo comprido se inclina com o terreno.

**O ponto do bicho e o corpo.** Os modelos novos são mais compridos que os de antes, e as distâncias da luta e da caça estão nas fichas ("frente"). Nenhum número de regra mudou: o focinho do lobo e do urso fica onde a ficha diz, e o resto do corpo vai para trás; na presa, a garupa.

**Só se vê** (não conta nem é alvo): a cria da corça (metade delas) e da coelha (um ou dois) na primavera, e a da ursa com cria.

**Sem arte aprovada**: a cabra-montês usa a corça clara (B); o javali-de-musgo segue com o urso de antes, menor (o javali próprio foi recusado). O cervo-branco é o do adendo H4.

**Provas**: `AnimationClipTests.WildFauna_EveryBody_DoesNotClip` e a caçada em `H4Creatures_DoNotClipWhileMoving`. **Folhas**: `AnimacoesCapture.Fauna`. **Cena**: `fauna-selvagem`.
