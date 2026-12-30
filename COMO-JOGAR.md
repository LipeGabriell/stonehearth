# Aconchego (nome provisório)

## Primeira casa, peça por peça

1. Aperte **B** e deixe **Projeto** ativo. Em **Paredes e blocos**, escolha **Piso** e arraste um retângulo de pelo menos 5 × 5 blocos.
2. Em **Parede**, clique nas quatro quinas e volte à primeira. O botão direito encerra o traçado.
3. Em **Aberturas**, marque **Porta** no meio de uma parede. Para uma janela, deixe espaço entre a abertura e a quina.
4. Em **Cômodos**, com **Telhado**, clique no alto de uma parede para cobrir o retângulo ou arraste entre quinas para ajustar a área.
5. Confira os materiais e clique em **Construir**. Os moradores precisam de material no estoque, acesso ao local e permissão de construir. Clique na planta para ver o andamento ou um bloqueio.

Para uma casa inteira de uma vez, use **Cômodo** ou **Sobrado** e arraste no chão. Junto do mouse aparecem o custo e, quando não dá, o motivo.

O modo **Direto** libera o trabalho ao confirmar cada parte. Para revisar uma casa inteira antes de gastar material, prefira **Projeto**.

Selecione a planta para arrastar as setas. Solte para encaixar no bloco, aperte **Esc** para cancelar ou **Ctrl+Z** para desfazer o último movimento. As setas douradas giram a casa. Use **V** para tirar o telhado de vista e distribuir os móveis antes de confirmar.

## Oficinas e prioridades

- Em **Colocar**, instale a bancada de carpinteiro do estoque inicial. Se a vila perdeu a bancada, um carpinteiro monta outra com uma tora.
- Escolha o móvel e indique seu lugar. Se faltar a peça, a vila abre um pedido para a oficina. Em uma planta, os pedidos entram na fila ao confirmar a obra.
- Use **Colher → Priorizar** e arraste sobre as pilhas no chão. Para uma obra, instalação ou socorro, selecione o alvo e clique em **Priorizar**. O morador precisa ter a permissão e os materiais necessários.

## Caça

Selecione um cervo ou coelho. **Abater** fica visível mesmo sem caçador. Designe um morador para o ofício e permita o trabalho dele para liberar a ordem. A pele precisa passar pelo curtidor.

Selecione um lobo e escolha **Domesticar**. Um caçador ou pastor especialista busca uma porção de carne. Com mais compaixão, ele leva menos tempo para ganhar a confiança do animal. O lobo passa a vigiar o pasto mais próximo ou o local de domesticação se ainda não houver pastos.

Quando um morador sofrer um ataque, o aviso pausa a partida. **Defender-se** reduz pela metade o dano por 10 segundos. Moradores com pouca coragem tentam fugir.

## Quando a vila crescer

- **Cidade → Mapa** mostra as regiões conhecidas; aproxime com a roda do mouse para ver o terreno já visto. Os botões de cima ligam e desligam território, vizinhos, ameaças e gente. Envie o cartógrafo para explorar, clique nos povoados ou procure uma entrada de caverna no Diário de exploração.
- Em **Cidade → Geral**, funde um posto em uma região mapeada. Reserve 12 toras, um carrinho de mão e comida. Designe moradores e acompanhe o retorno da carga.
- Quem está na estrada aparece no mapa e no minimapa, com as horas que faltam. Clique no pino para ver o grupo, **Seguir** com a câmera ou **Chamar de volta**. Antes de confirmar, a ficha mostra o que se perde e quanto demora cada caminho; no meio de uma luta, você escolhe entre voltar quando ela acabar ou voltar agora, com quem e o que fica para trás.
- A carroça se gasta com o caminho: pouco na estrada, muito no mato e nas subidas. Clique nela para ver o estado e quanto a próxima viagem gasta. O **Engenheiro** conserta a que está parada na vila; sem estado para a viagem, ela não parte, a menos que você escolha **Mandar assim mesmo**. Se quebrar na estrada, a ficha dela oferece mandar o conserto, buscar a carga com outra carroça ou largá-la.
- Bandos de orcs e caravanas só aparecem no mapa quando alguém da vila os vê, e somem 2 horas depois.
- Para desbloquear o **Centro Regional**, mantenha duas cidades satélites conectadas e seguras, alcance a pontuação indicada e leve a fogueira da vila ao nível 4, a Chama da capital.
- Pasto e galinheiro nascem vazios. Os animais vêm das vilas vizinhas: lavradores vendem galinhas, e pastores, ovelhas e gado. Conhecida a vila, abra **Cidade > Vizinhos** e escolha **Comprar**. Com o mascate na sua vila, dá para encomendar; com uma carroça livre, dá para buscar. Cada animal pode vir macho ou fêmea, e é preciso ter os dois para criar.
- A seca de verão desacelera os campos sem água. Mantenha um canal abastecido. Se o rebanho adoecer, confira o alimento no cercado e o tratamento disponível na ficha.
- Cada acampamento orc é de um clã, com nome e cor. A faixa de **Defesa** diz de quem é o ataque e de que lado ele vem. O primeiro acampamento fica a uns 170 blocos da vila, mas a patrulha dele ronda bem mais perto.
- Quanto mais gente, riqueza, postos, lutadores e vitórias a vila tem, mais notória ela fica. A barra em **Defesa** mostra a fase: cada uma traz bandos maiores e papéis novos, sempre uma por vez. Depois de um ataque à vila há pelo menos dois dias de descanso.
- Acampamento orc deixado em paz cresce: ganha gente, paliçada e saques maiores. Queimar o depósito duas vezes em dez dias, ou deixá-lo quase sem guerreiros, faz com que encolha.
- Se o chefe orc ocupar o estandarte por 12 segundos, a vila cai. Em **Defesa**, a ordem **Expulsar orcs** leva os combatentes disponíveis para fora da vila por meio dia.



Uma vila voxel tranquila: aldeões com profissões constroem, plantam, cozinham e negociam com cidades vizinhas.

## Como abrir

1. Abra o projeto no Unity 6.7 (6000.7.0f1).
2. Abra a cena `Assets/Scenes/Game.unity` e aperte **Play**.
3. No menu, escolha a semente do mundo e clique em **Começar uma vila**. A tela mostra o que cada kit e origem trazem (itens e moedas). Depois escolha 4 dos 6 moradores sorteados.
4. Com o mapa pintado, aparece o **mapa do mundo** dividido em 9 regiões, com a região onde a câmera vai começar e o que ela tem (água, serras, terras altas…). Clique no mapa para começar em outra região e depois em **Ir para esta região** para escolher o lugar do acampamento.

A cena `SampleScene` continua sendo o sandbox técnico (F6 casa, F7 roda d'água, F8 itens).

## A tela

A interface segue o jeito dos jogos de colônia no estilo do Stonehearth: o mundo ocupa a tela e as janelas só abrem quando você pede.

- **Embaixo, no meio:** a barra de comandos — Cidade, Moradores, Construir, Colocar, Colher, Zonas, Ofícios, Vizinhos e Diário. Os de ferramenta abrem uma fileira de opções logo acima.
- **Embaixo, à esquerda:** o quadro do aldeão selecionado (busto, vida, ofício, o que está fazendo), com **Ficha** e **Seguir**.
- **Embaixo, à direita:** o minimapa, com o que a vila já viu. A roda do mouse sobre ele troca a escala, um clique leva a câmera até lá e dois abrem o mapa grande. **X** recolhe e abre.
- **Em cima, à direita:** o relógio com a barra do dia (clique para o menu) e os números da vila.
- **Em cima, à esquerda:** avisos que somem sozinhos (clique para abrir o diário) e o pedido de quem quer morar na vila.
- **Seleção:** passar o mouse sobre um aldeão, um móvel, uma oficina ou um estoque desenha uma borda branca (dá para clicar).
- **Janelas:** Moradores (tabela com ofício e progresso de nível, vida/fome/sono, mente/corpo/espírito, o que está fazendo, ânimo e botão **Ofício** para trocar; também os trabalhos gerais), Ficha (atributos, necessidades, trocar de ofício), Ofícios (receitas em ícones, ingredientes que você tem, fazer agora / manter no estoque / repetir, e a aba de pedidos) e Cidade (geral, estoque, metas, diário, vizinhos).

## Controles

| Ação | Tecla |
| --- | --- |
| Mover a câmera | WASD ou setas (Shift mais rápido) |
| Girar e inclinar | segurar o botão direito (ou o do meio) e arrastar; Q / E também giram |
| Aproximar | roda do mouse |
| Selecionar aldeão | clique nele, ou no rosto dele na janela Moradores |
| Cancelar ferramenta / fechar janela | clique com o botão direito (sem arrastar) ou Esc |
| Cidade, Moradores, Ofícios, Vizinhos, Diário | I, C, K, T, J |
| Recolher e abrir o minimapa | X |
| Construir, Colocar, Zonas (abrem as opções) | B, P, Z |
| Cortar árvores, Escavar, Estoque, Campo, Escada | H, M, O, F, L |
| Velocidade: pausa, 1×, 2×, 4× | 1, 2, 3, 4 |
| Ver o subterrâneo | [ e ] (ou Page Down / Page Up, ou Ctrl + roda), uma camada por vez; \ ou Home voltam à superfície |
| Girar objeto ao colocar | R |
| Pausa, salvar, ajuda | Esc (sem nada aberto nem selecionado) ou clique no relógio |

## O que existe

- **Mundo:** terreno em patamares e paredões, rios até o mar, erosão, cavernas, vales, árvores e arbustos de frutinhas; água com simulação por voxels.
- **Aldeões:** andam por caminho (sobem até 2 voxels; escadas e andaimes para mais), comem do estoque (mesa e cadeira dão ânimo), dormem (cama dá ânimo), têm ânimo, pensamentos, traços de personalidade e experiência por profissão (iniciante, experiente, especialista). Cada um nasce com três atributos principais de 1 a 6 — mente, corpo e espírito, somando 13 — e oito atributos derivados, cada um 10 × o principal + um bônus sorteado de 1 a 9: diligência (descansa mais depressa) e curiosidade (experiência extra) vêm da mente; músculo (cortar, minerar, carregar), velocidade (77 + 3 × corpo + 0 a 5; andar) e resistência (pontos de vida) vêm do corpo; coragem, força de vontade (recupera vida) e compaixão vêm do espírito. Construir e plantar usam o corpo, fabricar usa a mente. A vida cai com fome ou exaustão (ninguém morre; fraco, só fica lento). A ficha mostra o busto, os atributos e para que ofício a pessoa leva jeito. A fila de produção aceita mais de sete tarefas.
- **Guarda** — O carpinteiro faz a espada de madeira necessária para assumir o ofício. Com uma espada de ferro disponível, feita pelo ferreiro, o guarda troca de arma e devolve a de madeira. Ao sair do ofício, devolve a arma equipada.
- **Bancadas** — Escolha uso livre ou reserve a bancada para um aldeão. A reserva vale para os próximos trabalhos.
- **Profissões:** lenhador (machado), minerador (picareta), fazendeiro (enxada), carpinteiro (serrote), cozinheiro (concha); trabalhadores fazem o resto.
- **Árvore de ofícios** (igual à do Stonehearth, reino Ascendancy): o Trabalhador é a raiz e qualquer um corta, minera, constrói e carrega. Direto do trabalhador: carpinteiro, artesão de pedra (faz tijolos na bancada), fazendeiro, caçador, guarda, curandeiro, tecelão e ferreiro. Avançados: cozinheiro ← fazendeiro **ou** pescador experiente, pastor ← caçador experiente, arqueiro ← guarda experiente, cavaleiro ← guarda especialista, oleiro ← artesão de pedra especialista. Os nossos que o Stonehearth não tem: pescador (do trabalhador), cartógrafo e curtidor (← caçador experiente), besteiro (← arqueiro experiente), engenheiro de cerco (← carpinteiro experiente), apicultor (← fazendeiro experiente), bardo (do trabalhador, com alaúde do carpinteiro: toca na fogueira e quem ouve fica mais alegre e anda mais rápido) e fundeiro (do trabalhador, com funda do tecelão: luta à distância, alcance menor que o do arco). O curandeiro também é herborista: com poucas ervas no estoque, vai colher nas moitas e acha o triplo. Cada ofício pede a sua ferramenta no estoque. Trocar de ofício começa do zero; voltar a um que já fez recupera a experiência (e não pede requisito de novo). Na árvore, arraste para mover e use a roda do mouse para o zoom; o caminho até o ofício escolhido fica aceso, tracejado no que ainda falta.
- **Trabalho físico:** tudo é carregado de verdade, entre estoque, obra e oficina. Ferramentas: estoque, campo, cortar, colher, escavar, casa (3 tamanhos), escada, oficinas (bancada, forno, moinho), móveis (cama, mesa, cadeira) e engenharia (roda d'água, eixos, caixas de engrenagem, manivela).
- **Construção:** planta, depois etapas (fundação, paredes, telhado), depois andaimes montados e desmontados sozinhos.
- **Custos (medida do Stonehearth):** não há tábuas: a tora vai direto para receitas e obras. Cada tora ou pedra rende 4 blocos de obra, e desmontar devolve 1 a cada 4 blocos. Quase tudo custa de 1 a 3 recursos (bancada do artesão de pedra: 1 pedra; enxada: 2 toras; arco: 3 toras e 1 linho). O artesão de pedra faz a concha do cozinheiro, o martelo do ferreiro, a espátula do oleiro e a faca e laços do caçador; barras de metal levam 2 minérios e 1 tora. Comida: 3 trigos fazem 1 farinha e 2 farinhas fazem um pão cortado em 4 porções (5 com frutinhas ou ovo).
- **Pedra:** minerar rocha dá 1 pedra a cada 12 blocos (minério, argila e tronco saem inteiros). Pedras soltas pelo chão (mais comuns em terreno rochoso) dão 1 pedra cada ao serem escavadas.
- **Produção:** pedidos de fazer, repetir ou manter estoque, com motivo de bloqueio visível e pedidos automáticos para insumos que faltam (pão → farinha → trigo).
- **Máquinas:** a roda d'água gera força com a água que cai; eixos e engrenagens levam a força ao moinho, que trabalham até 3× mais rápido. Clique numa caixa de engrenagem (com a seleção normal) para escolher por quais lados ela aceita eixos: um lado fechado fica tapado com madeira e não encaixa em nada, nem numa caixa vizinha, então duas caixas lado a lado não se afetam.
- **Cidades vizinhas:** Pedravale e Ribeirão do Sol. Comerciantes vêm a pé, há compra e venda pelo estoque, pedidos das cidades e relação que melhora com o comércio. Imigrantes pedem para morar na vila.
- **Metas e marcos:** a trilha de títulos (Acampamento → Aldeia → Vila → Cidade) mostra pontos, o nível da fogueira que o título pede, recompensa e o que cada título abre; metas opcionais pagam moedas.
- **Fogueira da vila:** clique nela para ver o nível e pedir o próximo (Fogueira, Fogueira de pedra, Lareira da praça, Chama da capital). Os aldeões levam o material e trabalham no lugar, com o fogo aceso.
- **Alianças:** com joias de ouro no estoque, quem é casado busca uma e a dá ao par. O casal fica mais contente, e a aliança passa aos filhos.
- **Troféu da galhada branca:** em Colocar › Enfeites, clique numa parede para pendurar.
- **Postura da vila** (ao virar Aldeia, escolha definitiva em Cidade › Geral): **pacífica** (amizade +50% e ataques mais espaçados; vende 5% mais barato), **mercante** (compra 10% mais barato, vende 10% mais caro, mais mercadores; pedido ignorado pesa o dobro) ou **fortaleza** (vencer o chefe orc ou um resgate deixa todas as cidades mais amigas; mais ataques e menos mercadores).
- **Ambiente:** ciclo de dia e noite, fogueira, vaga-lumes, fumaça nas chaminés, coelhos e cervos, sons.
- **Salvar:** a vila é salva sozinha a cada dia; pelo menu também. O menu inicial continua a vila salva.

## Limites conhecidos

- **Água:** a que se moveu não é salva (volta ao estado gerado). Não há correnteza, e só a roda de cima funciona.
- **Peças mecânicas e móveis:** não são voxels; a água os atravessa.
- **Comerciantes:** os de passagem não são salvos; o próximo chega no horário normal.
- **Animais:** só de ambiente (sem caça ou criação ainda).
- **Shader dos brilhos (fogueira e vaga-lumes):** para um build, inclua `Universal Render Pipeline/Unlit` nos shaders sempre incluídos.

## Créditos

- Sprites da interface e sons: [Kenney](https://kenney.nl), licença CC0 (UI Pack Adventure, Board Game Icons, Generic Items, Interface Sounds, RPG Audio, Impact Sounds). Recoloridos para a paleta do jogo. Licenças em `Assets/Game/Client/Resources/Sprites` e `.../Sounds`.

## Testes

Unity: Window → General → Test Runner. São 98 testes no modo de edição (mundo, água, construção, máquinas, aldeões, profissões, comida, comércio, save, desempenho com 12 aldeões) e testes no modo de jogo. As capturas (`*Capture`) só rodam quando escolhidas.
