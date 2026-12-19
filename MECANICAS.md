# Mecânicas implementadas

Levantamento feito a partir do código (`Assets/Game`). Valores de tempo: 1 dia = 1440 s de jogo (24 min reais a 1×); 4 estações de 6 dias.

## 1. Mundo

### Geração (`Voxels/TerrainGenerator.cs`, versão 21)
- Determinística: cada voxel depende só de semente, versão e coordenadas.
- Dois relevos: **Patamares** (platôs planos de 12/13 voxels separados por paredões) e **Natural** (teste; patamares 80–96% planos, degraus de 2).
- Montanhas sobem para o interior: rocha nua a partir de y=56, neve a partir de y=81.
- Biomas por temperatura/umidade: frio, deserto (arenito, cactos) e temperado. Argila nas margens.
- Mar em y=-13; uma borda do mundo é a costa (sorteada pela semente).
- Rios nascem com 48 células de drenagem; largura cresce com o fluxo; leito 2 voxels abaixo das margens (vau atravessável a pé); cascatas nos paredões; erosão do mapa em 20 iterações.
- Lagos em terreno plano (raio 5–15); cavernas em grade (`Karst.cs`, 72% por célula, 45% com claraboia, túneis entre elas, lagos no piso); bocas de caverna e vales em paredões.
- Minérios (`Geology.cs`): carvão, cobre, ferro, ouro, estanho e prata em veios 2×2×2, por faixa de profundidade e riqueza regional.
- Regiões de 64×64 voxels com nota 0–5 de caça e minério, bioma, % de terra e rocha (`Regions.cs`).
- Tamanhos (`WorldSize.cs`): Pequeno (96 colunas, 1 536 blocos de lado, 3 vilas vizinhas), Médio (144, 2 304, 5), Grande (192, 3 072, 7). Qualquer outra largura é **mundo de teste**: sem planta, gerador como antes da versão 21 (e o número de vilas e matilhas que a largura tinha: 24 colunas 1, 44 colunas 3, as outras 2).
- **Planta do mundo** (`WorldPlan.cs`, `WorldPlanRules`), feita da semente antes do relevo, só nos três tamanhos: **berço** (raio 260/320/380, centro a até 10% do lado a partir do meio), **pântano**, **maciço gelado**, **floresta ancestral** e **vulcão** (com território do dragão), um em cada setor de 90° em volta do berço (giro e ordem sorteados; separação 450/620/800 entre eles), e as vilas vizinhas em dois anéis (2/3/4 perto, 1/2/3 longe; 350+ blocos entre vilas; nenhuma dentro de lugar especial nem do território do dragão). Lugar que não cabe (costa, borda) é puxado para dentro ao longo do raio ou troca de setor.
- A planta empurra os campos, inteira dentro do raio e sumindo até 1,5 raio (cúbica); onde dois se sobrepõem vale o centro mais perto. Relevo antes da erosão: berço e floresta em morros baixos em volta da própria altura (sem paredão), pântano achatado 1–4 acima do mar (a cada passada da erosão a saída de água dele é aberta até o mar pelo caminho de transbordo, para o enchimento das bacias não o erguer; daí sai um vale com rio), maciço erguido em cordilheira (70 + até 55). No mundo com planta o declive mínimo por célula rio abaixo é 0,002 (no de teste, 0,01). Clima: berço 0,5/0,55 (nunca frio nem deserto dentro dele), pântano umidade +0,5, maciço temperatura −0,5, floresta 0,5 e +0,3, vulcão +0,2 e −0,3. O cone do vulcão e os biomas e blocos novos ficam para o Horizonte 4.
- Depois da erosão a planta é conferida (70% de cada lugar em terra; rio a até 200 do centro do berço; caminho por terra do berço à borda de cada lugar; maciço acima de 81; 60% do pântano abaixo de 4 acima do mar) e, se falha, refeita com subsemente (semente, tentativa) até 8 vezes; falhando as 8, fica a que falhou menos.
- Cada região de 64 blocos sabe a que lugar da planta pertence (`Regions.PlaceOf`). O estandarte só pode ser fincado dentro do berço ("Fora do berço da vila."); a busca automática de lugar começa no centro do berço.

### Carga de áreas (`Colony/StreamAnchors.cs`)
- Quem decide o que fica carregado é o jogo, por **âncoras**, não a câmera. Cada âncora mantém um quadrado de colunas (16×16 blocos) em volta de um centro: câmera (raio da vista: 4, 6, 9 ou 12; margem de +3 antes de descarregar), estandarte 4, cada aldeão presente 2 (não vale para quem está fora em jornada, cativo nem em viagem), acampamento orc 2 (enquanto não for limpo), posto avançado 3 (no máximo 3 por mundo), encontro 1. Tabela em `StreamRules`.
- A cada quadro carrega o que falta da união (câmera: 3 colunas por quadro em anéis; as demais: 1 coluna por quadro no total, a mais perto do centro primeiro) e descarrega o que nenhuma âncora quer mais. Duas âncoras na mesma coluna: fica enquanto houver uma. Âncora fora do mundo é ignorada; a de dono que sumiu é tirada.
- Câmera, estandarte, aldeões e acampamento são repostos pelo próprio sistema a cada quadro; posto e encontro são postos e tirados por quem os possui. Âncoras não vão no save: refazem-se ao carregar.
- **Só de dados:** coluna carregada fora do alcance da câmera (raio + 3) não tem malha. É simulada por inteiro (caminho, obra, água, edição); a malha só é feita quando a câmera chega e é liberada quando ela sai. Editar terreno ali muda os dados sem pedir malha.
- Com F3 (FPS) ligado: colunas carregadas, desenhadas e só de dados, e as âncoras por tipo.
- **Névoa na borda** (`Client/EdgeFog.cs`, `Shaders/HearthFog.hlsl`): medida na horizontal a partir do ponto do chão que a câmera olha, não do olho. Nenhuma até 70% do raio de desenho (raio da vista × 16 blocos: 64, 96, 144 ou 192), cresce em linha reta e fecha em 100%; além, nada do mundo se vê. Vale para tudo que é desenhado no mundo (terreno, água, árvores, móveis, aldeões, bichos, partículas, nuvens, chuva, vento, raio, marcas de zona e de planta, contorno do que está sob o mouse); a interface não leva névoa. A cor é a do horizonte do céu. Chão de névoa: abaixo do horizonte o céu é a cor da névoa, lisa, como um plano de névoa sem fim sob o olho; cobre o que não é desenhado: além do raio, além da borda do mundo e coluna que ainda carrega. Girar a câmera não move a névoa. Tabela em `FogRules`.
- Dia de neblina: a névoa do Unity (só ligada nesses dias) fecha pela distância ao olho, de 25 a 130 blocos; vale a mais fechada das duas.

### Viagem sem terreno (`Colony/Travel.cs`)
- Quem vai de uma área viva a outra (estandarte, acampamento orc, posto, encontro) viaja em **grupo** por uma rota a pé calculada sem carregar o caminho: o planejador da carroça com perfil a pé (sobe e desce 2, água até 1 de fundo, sem guincho nem balsa), sobre o terreno gerado mais as edições. Sem rota, o grupo não parte ("sem caminho"). Rota de até 1 024 células.
- **Partir**: os membros andam até a última célula da rota dentro da área de onde saem; ali entram na estrada, saem do terreno e perdem a âncora de aldeão. O grupo só anda com todos na estrada, na velocidade do mais lento (aldeão 3 blocos/s, orc 3,2); cada um fica um bloco atrás do outro. **Chegar**: na primeira célula dentro da área do destino todos aparecem ali e seguem andando até o ponto. Mesma área viva na ida e na volta: caminhada comum, sem grupo.
- **Na estrada** fome e sono correm; vida não se recupera; nada de trabalho, conversa nem humor de cômodo. O grupo decide junto: dorme no chão quando a média de energia cai abaixo da linha de sono ou mais da metade está abaixo da sua, e acorda como na cama (cheio, ou de dia acima de 65%, pela média); come quando a média de fome cai abaixo da linha de comer, juntando o lanche e a comida que cada um leva, um pedaço por vez ao mais faminto até cada um encher ou acabar (parada de 4 s). Números em `TravelRules`.
- **Paredões**: sem rota com subidas de 2, a rota pode cruzar um paredão (até 32 blocos) por uma **escada** que o grupo constrói: escolhe sempre a rota sem escada nova; entre as com escada, a de menos blocos, com desvio de no máximo 3 vezes a distância. A escada fica no pé do paredão, do chão até a altura de cima (uma escada de verdade, `Ladder`, que fica no mundo e qualquer um usa; em área descarregada vira edição guardada). Custo: 1 tora a cada 4 blocos de escada (arredondado para cima, por escada), 4 s por bloco divididos entre os de pé. As toras saem do estoque ao partir, na mão de quem não leva nada (5 por pessoa); falta madeira: não parte ("faltam 3 toras para a escada"). No ponto, toras caídas ou pilha de estoque a até 4 blocos são usadas antes. A madeira acaba no caminho (ou a rota refeita pede mais): o grupo para, avisa e volta depois de meio dia. Escada que já existe não custa nada. A busca a pé expande até 600 000 células (medido em 19/12: com 60 000 só 5 de 32 linhas de 300 blocos achavam rota; com 600 000, todas, em 0,1 a 1 s no relevo Natural). Rota a pé em **dois níveis**: até 384 blocos em linha reta, uma busca; mais longe, uma rota grossa nas células de 8 blocos do mapa geral (altura do chão amostrada, água funda barrada, desnível de mais de 4 entre células pesado como paredão) refinada em trechos de cerca de 256 blocos, cada um com a sua busca (sem escada primeiro, depois com escada, até 3 vezes o trecho): a rota não tem mais limite de comprimento. A busca corre em segundo plano: o grupo fica **planejando o caminho** até ela voltar; "sem caminho" e "faltam N toras" chegam então, no diário, e o grupo se desfaz. Caminho cortado é replanejado do mesmo jeito ("procurando outro caminho"). Os orcs usam os mesmos dois níveis, escalando. Orcs não constroem; vizinhos constroem sem custo.
- **Área viva no caminho**: o grupo sai da estrada ao entrar nela, atravessa andando e volta à estrada ao sair.
- **Encontro**: grupos inimigos (vila ou vizinho contra orcs) a 10 blocos ou menos na estrada param num ponto de chão firme a até 8 blocos do meio (sem chão: passam); ali nasce uma âncora de encontro (raio 1), todos aparecem e lutam pelas regras normais (o orc vai ao inimigo mais perto; quem não luta espera com o grupo; não vira ataque à vila). Sem inimigo de pé a 20 blocos por 10 s, quem sobrou volta à estrada onde parou (o caído vai carregado; quem foi levado sai do grupo) e a âncora some.
- **Caminho cortado**: edição sobre a rota à frente que a torne intransitável faz o grupo replanejar do último da fila; sem alternativa ele para e avisa, tenta de novo a cada edição por perto e, depois de meio dia parado, volta pela mesma rota.
- Desenhado na rota só onde a câmera desenha o chão; orc em viagem, só se visto. O aldeão em viagem enxerga. Na ficha: "Em viagem" com o estado ("em viagem para X (40%)", dormindo, comendo, caminho cortado, em encontro).
- Save: rota, progresso, estado, membros e lugares, encontro e sua âncora; carregar retoma do mesmo ponto.
- **Grupos orcs** (o bando e quem volta ao acampamento): **regra provisória** até a decisão sobre o alcance a pé no relevo Natural: planejam com um perfil que escala paredão de qualquer altura onde o degrau de 2 não serve, e cada bloco subido além do degrau custa o tempo de 3 blocos andados (`CampRules.ClimbWalkPerBlock`); sem rota nem assim (água funda), ficam onde estão e tentam de novo, com aviso no log de desenvolvimento. Entram na estrada onde estão, seguem nela por cima de outras áreas vivas, e saem a 36 blocos do estandarte (o bando) ou a 4 do totem (quem volta).

### Assentamentos (`Colony/Settlements.cs`, BASE-3)
- Cada **assentamento** (`Settlement`: centro, raio, tipo) tem área e estoque próprios. A vila é um assentamento, na entidade da colônia, centrado no estandarte, raio 4 colunas (o da âncora do estandarte). Um posto é outro (`Settlements.Found`), raio 3, com âncora de posto (máximo 3). Fora da área de todo posto, tudo é da vila.
- O aldeão pertence a um assentamento (`Home`; sem ele, a vila). Em viagem não pertence a nenhum até chegar. Pilhas, itens no chão, obras e escavações (pelo primeiro bloco), móveis, oficinas, camas, cercados, lavouras, marcações de corte e coleta, plantio de muda, janelas, postos de vigia e a barraca são do assentamento em cuja área estão, pela posição.
- O aldeão só procura o que é do seu assentamento: tarefa, material, comida, cama, enfermaria, oficina, quem tratar ou socorrer, com quem conversar. Passeia e, perdido, volta ao centro do seu (a fogueira e a música são da vila). Sem comida no seu estoque fica com fome lá; não busca na vila.
- **Estoque por assentamento** (`Settlements.Stock`): cada um soma as pilhas da sua área (sem pilha, guarda a última conta). A barra de estoque do topo mostra o do assentamento que a câmera olha (fora de todos, a vila), com o nome do lugar no título. `Colony.Stock` é o da vila.
- Obra e máquina sem aldeão gastam do estoque do assentamento onde estão; a prévia de custo de uma planta compara com o estoque do lugar da planta.
- **Pedidos de produção** são de um assentamento (sem indicação, da vila): só moradores dele os pegam, só estações dele contam e os insumos vêm do estoque dele; pedidos automáticos de insumo e de material de obra ficam no assentamento que precisa.
- O que sai do estoque sem ninguém carregar (custos pagos na hora, pedágio, encontros, chá e bandagem pagos na hora, posto mineiro antigo) sai das pilhas da vila. Moedas são da colônia.
- Save: os assentamentos (centro, raio, estoque), a casa de cada aldeão e o assentamento de cada pedido. O resto se refaz pela posição.

### Flora
- Árvores de voxel real (carvalho, pinheiro, bétula, macieira, laranjeira, cacto), em povoamentos de uma espécie, tamanhos pequeno/médio/grande/ancião, 95 modelos de voxel-art.
- Arbustos de frutinhas, cogumelos, e cobertura de chão sem bloco (tufos, flores, brotos, juncos, samambaias, vitórias-régias) que some se o chão for construído, cavado ou arado.
- Frutas (`FruitSystem.cs`): ciclo diário vazio → flor 12% → verde 50% → madura 50% → cai 25%.
- Mudas (`Saplings.cs`): derrubar dá 50% de muda; cresce em 2/5/10 dias (inverno não conta); pinheiro no frio.

### Exploração e luz
- Corte de vista por camada (`[`, `]`, `\`; Shift = andar inteiro de 6 voxels). Subsolo só aparece onde um aldeão enxergou (7 passos); o resto é rocha escura.
- Escuridão em cavernas por nível 0–3 (`CaveLight.cs`). Trabalho no escuro à noite sem luz ou lanterna rende ×0,6; lampião, poste e lareira da vila iluminam raio 6.
- Aviso "Caverna descoberta!" uma vez por câmara.

### Água (`WaterSimulationSystem.cs`)
- Autômato celular, 64 unidades por voxel, 8 passos/s; cai primeiro, depois reparte com vizinhos laterais. Sem correnteza em canal plano.
- Cada cabeça de rio é uma fonte (4 unidades/passo). Toda fonte (rio e represa) corre a `1 − 0,7×(Secura − 40)/60` da vazão, entre 100% e 30%; água parada não evapora.
- **Represas** (`RiverDams.cs`): fechar o canal de margem a margem cria uma fonte a montante e a água sobe até a crista; cavar a represa desfaz.
- Queda d'água alimenta rodas d'água. Não há persistência da água movida além do que `WaterKeep.cs` registra.

### Clima e ambiente
- Estações: primavera, verão, outono, inverno; noite começa às 21h/22h/20h/19h conforme a estação. Crescimento: inverno 0, outono 0,8.
- Clima: limpo, chuva, tempestade (30% dos dias molhados), neve (inverno), neblina, vento forte; previsão dos próximos dias. Crescimento das plantas ×1,5 na chuva, ×0,7 após 3+ dias secos.
- **Seca** (`Weather.cs`, `WeatherRules`): Secura do mundo (0–100, começa em 20). Ao fim de cada dia: sem chuva +8 (verão +12), chuva −35, tempestade −45, neve −10. Seca de 60 até cair abaixo de 40; não há mais seca de calendário. Na seca: lavoura sem água viva ao lado nem rega do dia cresce ×0,4; fontes mais fracas (roda d'água rende menos); coelhos e cervos não nascem. Aviso com pausa no começo da seca; a dica da previsão mostra a Secura dos próximos 3 dias e o dia previsto da seca.
- **Poço** (6 pedras + 1 tora, 1 bloco; quem ergue é o artesão de pedra): fonte de rega à mão em qualquer lugar; balde em 6 s, 12 s na seca; não alimenta canal nem roda. Modelo provisório: o baú de pedra.
- Vento com direção da semente e rajadas; move árvores, plantas e moinhos.
- Tempestade manda quem está ao ar livre se abrigar. Chuva sem teto pode dar resfriado.
- Visuais: sol/lua, nuvens com sombra, chuva/neve em GPU, raios com trovão sintetizado, fogueira, vaga-lumes, fumaça de chaminé, coelhos e cervos ambientais.

## 2. Construção

### Plantas e cômodos (`Construction/`)
- Cômodo arrastado de 5 a 31 de lado; chalé padrão com piso de pedra, paredes de tábua (altura 5–8) e telhado de duas águas.
- **Sobrado**: só se o lado maior ≥ altura + 3 (escada no fundo).
- Material **por parede** (frente/direita/fundos/esquerda): madeira, tijolo de pedra, pedra escura, arenito, tijolo de barro, enxaimel, sapê. Lados abertos (varanda).
- Telhado: duas águas, quatro águas, plano ou nenhum; telhas ou sapê; telhado avulso sobre paredes existentes.
- Porta (3×4) e janela (2×2) em planta ou em casa pronta; cômodos encostados ganham um vão de porta (3 de largura) na parede compartilhada.
- Parede em linha (e desmontagem), piso, escadaria, escada de mão, blocos avulsos (Ctrl+Z desfaz, Enter encomenda), estrada.
- Modo **Projeto** (rascunho + "Construir (N)") ou **Direto**; plantas salvas em JSON, giráveis e reaproveitáveis; redimensionar e mover cômodo em planta.
- Validação: recusa vazio, fora da área carregada e voxels flutuantes (mostrados em vermelho); estimativa de custo com o que falta no estoque.

### Obra
- Etapas: fundação e piso → paredes → mecanismos → telhado.
- Voxel só entra com apoio e material no estoque; aldeão precisa alcançar. Sem alcance, **andaime** (até 24 voxels, 1 tora, montado e desmontado sozinho).
- Motivos de espera visíveis: sem apoio, falta material, falta tora, fora de alcance, árvore no caminho.
- Custo: 1 recurso = 4 blocos; desmontar devolve 1 a cada 4; rocha natural escavada dá 1 pedra a cada 12 blocos. Tábuas e telhas custam tora; pedra, tijolo e estrada custam pedra.
- Janela e porta entram fechadas ao fim da obra; aldeões abrem e fecham janelas e a porta abre sozinha.

### Cômodos e beleza (`Rooms.cs`)
- Cômodo = inundação até 600 células. Nota = pontos dos objetos (+1 se metade do piso é tábua/tijolo) × 10 ÷ células de piso → 1 a 3 estrelas.
- Beleza por objeto: cama, mesa, janela 1; cadeira, baú, barraca 0,5; tapete, vaso, lâmpada 1,5; lareira, santuário, troféu 2; fonte 3; estátua 4; qualidade soma.
- Modelos de móvel (`PartStyles`, escolhidos em Construir › Modelo): cama, mesa, mesinha e cadeira saem em tosco, comum e fino. Todos pedem a peça do carpinteiro. Tosco: só a peça, metade da beleza. Comum: a peça e 1 tora. Fino: a peça e 1 tecido, o dobro da beleza.
- Porta: batente (simples, talhada, pedra, trabalhada) e folha (tábuas, almofada, nó, losango, arco, reforçada) escolhidos em separado. A folha reforçada pede 1 barra de ferro depois da obra e aguenta o dobro do tempo contra arrombamento (24 s); as outras são só desenho.

### Zonas
- **Estoque** (até 12×12), **Campo** (até 14×14, culturas), **Pasto** e **Galinheiro** (lado 2–16, cercados; o cercado fechado também vira pasto de gado, lado 4+), **Estrada** (até 40×40, anda-se mais rápido), **Piso**, **Ervas** (até 48×48).
- Zonas se excluem, se juntam com vizinhas do mesmo nível e seguem o chão; trocar a cultura perde o que crescia.
- Estoque: 20 itens por célula, prioridade 1–5 (carregadores movem de baixa para alta), filtro por categoria ou item, sai o mais antigo primeiro. Baú 16/slot, caixa 12/slot, cofre guarda moedas. Pilhas desenhadas em pirâmide, monte ou camadas cruzadas.

### Engenharia (`Mechanics/`)
- Rede abstrata de portas que se encaram: eixos (8 orientações), eixo vertical, caixas de engrenagem (lados configuráveis, lado fechado não encaixa em nada), manivela (2), roda d'água (capacidade 12, rendimento 0,7), moinhos de vento (5×5→10, 7×7→18, 9×9→28, 13×13→45).
- Moinho de vento: potência = vento × alinhamento do eixo × exposição (altura) × abrigo (linhas de até 24 blocos).
- Cada máquina da rede recebe suprimento ÷ demanda (máx. 1); sem energia trabalha manual, com energia cheia até 3× (moinho de pedra: 10 → 30 farinhas/min).
- **Corrente** de ferro entre rodinhas paralelas, até 8 blocos, nada sólido no caminho.
- Poste de lâmpada aceso das 21h às 6h.

## 3. Aldeões

### Atributos
- Mente, Corpo, Espírito: 1 + 7 pontos sorteados, máx. 6 cada.
- Oito derivados (10 × principal + bônus 1–9): diligência, curiosidade (mente); músculo, resistência (corpo); coragem, força de vontade, compaixão (espírito); velocidade = 77 + 3×corpo + 0–5.
- Velocidade de tarefa: cortar/minerar/carregar `0,825 + 0,005×músculo`; construir/arar/plantar/colher `0,85 + 0,05×corpo`; fabricar `0,85 + 0,05×mente`.
- 12 traços de personalidade (diligente, forte, dorminhoco, alegre, ágil, mão-verde, solitário, madrugador, comilão, amante da natureza, artista, tímido), comida e móvel favoritos, comida detestada.

### Necessidades e vida
- Comida cai 1,1/dia, energia 0,9/dia, sono recupera 3,2/dia. Refeições às 7–8h, 12–13h e 19–20h; lanche se a obra está a 40+ células do estoque.
- Vida cai 0,6/dia com fome ou exaustão e regenera 0,5/dia; abaixo de 0,35 o aldeão fica fraco (trabalho ×0,6). Ninguém morre de fome.
- **Doença** (`Health.cs`, `IllnessRules`). Resfriado (chuva sem teto, 0,03/h): 2 dias, trabalho ×0,85, passo ×0,9; chá cura na hora; enfermaria cura ×2. Passa a quem está a até 3 blocos sob teto (5%/h); quem está deitado em cama de enfermaria não passa. Resfriado que acaba sem chá e sem nenhuma noite em cama: 25% de virar febre.
- Febre: não trabalha, fica de cama (enfermaria, senão a própria, senão o chão); come se houver comida a até 10 blocos; senão, com fome, o curandeiro (ou qualquer morador livre) leva 1 comida do estoque até a cama (3 s); não regenera vida. Passa como o resfriado, a 2%/h. O curandeiro leva 1 chá e trata ao lado da cama (10 s, uma vez por dia); 3 tratamentos curam, 2 em cama de enfermaria. Sem curandeiro (ou com ele de febre), qualquer morador trata, em 30 s, valendo meio. Cada dia sem tratamento: −10% de vida; a 0, morre. Com todos de febre, o que tem mais vida levanta uma vez por dia, faz uma coisa (trata quem tem menos vida; sem chá, come) e volta para a cama. Aviso com pausa no primeiro caso.
- Imunidade: 6 dias depois do resfriado, 10 depois da febre. Chá entra sozinho na fila (até 2 no estoque) enquanto houver doente ou cercado doente. Mascates e viajantes não pegam nem passam.

### Humor
- `0,5 + Σ pensamentos/100`, entre 0,2 e 1; faixas Triste, Desanimado, Contente, Alegre, Radiante.
- 49 pensamentos (os de H3-4 em Vivência, amizade e família): fome, cansaço, comida boa, dormir em cama/quarto bonito, comer à mesa, conversa, fogueira, música, bicho de estimação, cardápio variado, prefeito, família, praça bonita, festival (+0,15), luto (−0,12 por 3 dias), frio, resfriado.
- Velocidade de trabalho: `(0,8 + 0,4×humor) × traço × atributo × fraco × prato × aposentados × escuro × resfriado`.
- Prato de ensopado +10% de trabalho; torta de maçã +10% de passo; repetir refeição desconta apelo.

### Vivência, amizade e família (`Marks.cs`, `Bonds.cs`, `Lives.cs`, `VillageRecord.cs`, `Families.cs`; H3-4, em fatia)
- **Títulos valem** (`TitleRules`): Lenhador corta ×1,15; Toupeira cava ×1,15; Mãos de construtor constrói ×1,15 (multiplica com o mérito); Artesão dedicado +1 faixa de qualidade; Mão verde 10% de chance de +1 na colheita; Catador colhe arbusto ×2; Pescador ×1,2; Terror dos orcs ataque +0,5 contra orcs; Anjo da guarda trata febre e levanta caído ×1,25. O bônus vale a partir do feito que completa o limiar (bits em `Villager.Titles`).
- **Marcas** (`VillagerMark`, até 3; cada uma só uma vez): Veterano (3 ataques vencidos em que lutou: Coragem +10, lutadores a 6 blocos +5); Cicatriz (caiu e foi levantado: Defesa +0,25, Coragem −15 só na luta seguinte); Liberto (resgatado do acampamento ou pago o resgate: ataque +0,5 contra orcs, −5 de humor enquanto houver aviso de ataque); Enlutado (perdeu parceiro, pai, mãe ou filho: pensamentos ruins ×0,8, sem par por 10 dias); Curado (sarou de febre: imune a febre, resfriado dura metade); Mestre (chegou a especialista: quem trabalha a até 8 blocos no mesmo ofício tem 25% de chance de +1 XP); Viajado (3 expedições: grupo em viagem ×1,1); Pai ou mãe de família (2 filhos crescidos: +5 com um filho no mesmo assentamento). Calejado de fome, Fundador e as 5 viagens de emissário só têm a função (dependem de H2-1, H3-1, H3-2). Com 3 marcas, a nova não entra e o diário avisa (`Marks.Replace` pronto para a janela de escolha). Coragem do recuo: `Lives.FightCourage`.
- **Laços** (`Bond`, até 6, o mesmo dos dois lados; `BondRules`): uma vez por hora de jogo, quem está acordado soma com quem está a até 6 blocos no mesmo assentamento (+1; +2 trabalhando na mesma oficina ou obra, ou na mesma roda de lazer) e com o mesmo grupo em viagem (+2), por uma grade de células de 6 blocos. Lutaram no mesmo ataque a 6 blocos +10 (uma vez por ataque); levantou o outro, ou curou a febre dele, +20; resgatou do acampamento +30. Sem nada num dia, −1. Lista cheia: o novo entra só no lugar do mais fraco abaixo de 5. Criança só com crianças e com os pais. Mercador, viajante e artesão emprestado não formam laço.
- **Amigos**: laço ≥ 40 entre os 3 mais altos, dos dois lados (máximo 3). Amigo no mesmo assentamento +3 (até +6); separados por ordem do jogador (`Lives.MoveByOrder`) −4 por 5 dias aos dois; lutando a 6 blocos de um amigo, Coragem +5; amigo caído à vista (16 blocos, linha livre) é levantado antes de tudo (se não estiver lutando e houver como tratar); amigo morto ou levado −10 por 5 dias; amigo resgatado +8 por 3 dias.
- **Família**: todo adulto que chega (fundador, imigrante) ganha sobrenome de uma lista de 40, sem repetir enquanto houver livre. Uma vez por dia forma-se no máximo um par: os dois solteiros felizes (humor ≥ 0,75), amigos, do mesmo assentamento, de laço mais alto, se ≥ 60 (empate: o laço mais antigo); parentes até primos nunca. 3 dias felizes juntos geram filho (máx. 2 por casal); criança não trabalha e cresce em 10 dias. O filho herda: aparência misturada; linhagem como antes, forte (12%) se os dois pais têm a mesma; personalidade 25% de um pai, 25% do outro, 50% sorteada; Mente, Corpo e Espírito na média dos pais ±1 (nunca a mais de 1 da média, entre 1 e 6); sobrenome do pai ou mãe de quem veio a linhagem; registro dos dois pais. Ao tomar o ofício de um pai começando do zero, começa com 25% da experiência dele (do livro, se morreu).
- **Viver junto**: parceiro e filhos menores no mesmo assentamento +5; separados por ordem do jogador −8 enquanto durar (aos dois lados). Mandar um adulto a outro assentamento leva os filhos menores se o parceiro também foi ou não existe. Morte: parceiro, pais e filhos ganham "Luto na família" (−15, 5 dias) e a marca Enlutado; viúvo só forma par depois de 10 dias. Órfão é acolhido pelo casal mais feliz do assentamento (+5 por 5 dias), mantendo o sobrenome. Casa de casal sem nome dado: "Casa dos [Sobrenome]" (os dois, se diferentes).
- **Livro da vila** (`RecordEntry` na colônia): nome, sobrenome, pais, rosto, ofício, títulos, marcas, experiência por ofício, dia e causa de cada morto ("levado pelos orcs" para quem morre cativo). Tudo isso vai e volta no save.
- Ficha: sobrenome no nome, linhas de títulos e marcas com o efeito, nomes dos amigos (provisório até o mockup da ficha redesenhada).

### Pets
- Um coelho de estimação por aldeão, segue o dono, dorme ao lado da cama.

### Caminhos
- A* com Burst, corpo de 3 células, sobe até 2 voxels (escada/andaime para mais), diagonais, até 9000 expansões.
- Pisos rápidos: estrada, tijolo, tábua ×0,7; areia e campo ×1,2.
- Mapa de ilhas por subchunk responde "sem caminho" antes de buscar; aldeão perdido volta ao estandarte.

### Decisão (`VillagerJobs.cs`)
Ordem: (febre: comer perto ou cama) → comer → guardar carga → defender → dormir → abrigar → ajudar caído → tratar febre → chá → criança/aposentado → lanche → ofício e ferramenta → lanterna → fabricar → cortar → minerar → tarefas do ofício → construir → colher → carregar → reabastecer → barraca → treinar → lazer → vagar.

### Ofícios (18, além do trabalhador)
- Raiz: **Trabalhador** (corta, minera, constrói, carrega).
- Direto do trabalhador: carpinteiro, artesão de pedra (exige bancada), fazendeiro, caçador, guarda, curandeiro, tecelão, ferreiro, pescador, bardo, fundeiro.
- Avançados: cozinheiro ← fazendeiro **ou** pescador (experiente); pastor, cartógrafo, curtidor ← caçador (experiente); arqueiro ← guarda (experiente); engenheiro de cerco ← carpinteiro (experiente); cavaleiro ← guarda (especialista).
- Fundidos em 18/12: o **besteiro** virou a besta do arqueiro especialista (ataque 2,5, alcance 9; o arco volta ao estoque); o **oleiro** virou as receitas de cerâmica do artesão de pedra experiente no forno de olaria; o **apicultor** virou o fazendeiro experiente, que colhe mel e cera ×1,5 quando a vila tem um fumigador no estoque.
- Cada ofício exige a ferramenta no estoque; trocar começa do zero mas guarda a experiência de cada ofício.
- Experiência: 0–199 iniciante, 200–599 experiente, 600+ especialista. +1 por ação (+1 extra por curiosidade; ×2 com mestre visitante). Construir não dá XP.
- **Treino**: ocioso com XP abaixo de 599 vai ao boneco de treino ou banco de aprendiz (60 s por ponto, dobra com um especialista do ofício trabalhando a 8 blocos). Treinar não leva a especialista.
- **Aposentadoria**: só especialista; cada aposentado dá +5% de trabalho aos ativos do ofício, até +30%.
- Atividades:
  - Fazendeiro: arar → plantar → colher (trigo 1,25 dia, cenoura/nabo 1, milho 1,75, abóbora 2,5, linho/flor de tinta 1,5; estação favorita ×1,5; inverno só colhe), mel, ração das galinhas, plantar árvores.
  - Pastor: alimenta e trata o lobo de guarda, trata cercado doente, muda o rebanho de pasto, ordenha, tosa (2 lã) e alimenta ovelhas e gado (só o grão que o pasto não dá). Caçador: armadilhas a cada 60 s (50% de pegar; soltar, adotar ou carne).
  - Pescador: peixe a cada 20–40 s, até 6 por ponto por dia.
  - Curandeiro: ervas (3 por moita de frutinhas) e cura caídos em 2 s (outros levam 5 s; atadura permite a qualquer um); trata febre ao lado da cama e cercado doente, com chá.
  - Bardo: toca 30 s na fogueira, pausa de 90 s; ouvintes a 8 blocos ganham humor e passo.
  - Cartógrafo: expedições. Engenheiro de cerco: balistas e catapultas.
- Qualidade de móveis por nível: iniciante 5% fina; experiente 5% excelente/25% fina; especialista 3% obra-prima/15% excelente/40% fina (valor ×1,5/×2/×3).

## 4. Economia e produção

- **Receitas** (`Production.cs`): ofício, estação, 1–2 insumos, tempo, nível mínimo. Pão = 2 farinhas → 4 em 10 s; farinha = 3 grãos em 12 s; ensopado e torta de maçã com insumos próprios.
- **Fila** de até 7 pedidos por aldeão; modos fazer N, repetir e manter estoque; urgentes passam à frente; insumos reservados; pedidos automáticos para insumos faltantes (pão → farinha → trigo); pausar e reordenar.
- **Ferraria**: forja + bigorna a até 6 blocos (aquece 30%, molda 55%, tempera 15%); fundição: 2 minérios + 1 tora → 1 barra; bronze = cobre + estanho. Espada exige ferreiro nível 2.
- **Estrago** por dia: leite 0,5 (baú, potes e ratos não mudam); peixe/carne 0,34; frutinhas 0,25; maçã/laranja/ovo 0,2; pão 0,04; grão, farinha e queijo não estragam. Baú/caixa ×0,25; potes reduzem; ratos ×1,2.
- **Criação** (`Animals.cs`, `Herd.cs`, `HerdRules`, EXTRA-1): pasto de ovelhas (1 por 8 células), galinheiro (1 galinha por 4) e pasto de gado (1 cabeça por 12, lado mínimo 4). Todo animal tem sexo (meio a meio ao nascer). Cria só com casal: cada fêmea alimentada, coberta por um macho adulto alimentado (1 macho para até 6 fêmeas), dá uma cria a cada 4 dias (galinha, só com **choco** ligado), 6 (ovelha) ou 10 (vaca), enquanto houver vaga; filhote conta meio animal, não dá nada e cresce em 3, 5 ou 8 dias. Ovo e leite só da fêmea; lã dos dois. Com choco e galo, metade dos ovos fica para chocar. O primeiro cercado de cada tipo ganha um casal do vizinho (gado: só com vila de pastores conhecida; comprar do mascate ainda não existe). Excedente (acima do teto ou de 40 animais no assentamento) vende (6/18/54 moedas), abate (carne; gado 4 carnes e 2 couros) ou solta; saem primeiro os machos além dos "N mantidos" (padrão 1 a cada 6 fêmeas), depois as fêmeas mais novas; animal com nome nunca sai. Amizade com o tratador; com 0,8 o animal ganha nome; nomeado morto dá "Perdemos um animal querido" (−8, 3 dias).
- **Pasto** (EXTRA-1 B): ovelha e gado comem a grama do cercado antes do grão: 1 célula por dia (gado 2), que fica rapada (terra, provisório) e volta a ser grama em 5 dias. Sem grama, grão do cocho (ovelha 1, gado 2). Uma conta por cercado por dia. Galinha só come grão. "Mudar o rebanho": o pastor vai ao portão entre dois cercados vizinhos do mesmo tipo e os animais passam; sem portão a ordem fica parada com o motivo.
- **Gado** (EXTRA-1 C): a vaca dá 1 leite por dia, tirado pelo pastor (10 s); o leite estraga em 2 dias, com baú ou sem; o cozinheiro faz 1 queijo com 3 leites (não estraga). O boi tem um uso: cercado, arado ou carroça (desligada até a carroça com condutor, H2-2). No arado: o carpinteiro faz o arado (3 toras e 1 barra de ferro); o lavrador leva o arado ao boi (10 s) e ara 3 vezes mais rápido com o boi andando ao lado; à noite o boi volta ao cercado e o arado fica no chão para o estoque. Boi adulto revida lobos (ataque 3, vida 40): dois lobos não o levam; bezerro e vaca são levados como ovelha.
- **Doença de rebanho**: cercado de 2+ animais sem ração ou acima do teto adoece (sem ovos, lã nem crias); passa a outro cercado a até 6 blocos (20% por dia). O curandeiro ou o pastor leva 1 chá até o cercado (20 s): sara na manhã seguinte. Sem chá, a partir do 4º dia morre 1 animal por dia, até tratar ou até 2 manhãs seguidas alimentado e dentro do teto. Aviso com pausa no 2º dia. Não há mais botão de tratar.
- **Colmeias**: `min(2, flores/6)` favos por dia (flores em raio 8), até 3 favos; cada favo = 1 mel + 1 cera.
- **Fauna selvagem**: coelhos e cervos por região, com a conta de fêmeas (começa em metade). Nascem 0,15 por fêmea por dia (número escolhido na implementação), com 1 macho para cada 8 fêmeas; com menos machos, menos crias; nada na seca; cervo só nasce onde restam 2 ou mais. O sexo de cada bicho desenhado é sorteado pela parte de fêmeas da região. **Poupar fêmeas** (na zona de caça): o caçador e as armadilhas só levam machos; a zona mostra machos e fêmeas da região e "só fêmeas por aqui". Na primavera a ursa anda com filhote e ataca quem chega a 20 blocos (urso: 5). A cada 3 dias, região com mais da metade do teto de cervos manda 1 ou 2 para a vizinha (lados) com menos; região zerada só se recupera assim.
- **Predadores** (`Predators.cs`, `FaunaRules`): tocas escolhidas pelo gerador no começo do mundo. Matilhas: 1/2/3 por tamanho de mundo, em mata a 60+ blocos do estandarte e 50+ de outra toca e do acampamento orc; começam com 3 lobos, teto 5, +1 a cada 3 dias se o território (45 blocos) tiver 4+ presas. A matilha come 1 presa por dia do território (`Fauna.Take`); sem comer, fica faminta; de noite uiva (uma linha no log com a direção, uma vez por noite) e sai, até 90 da toca, atrás do rebanho fora de cercado fechado mais perto ou, sem ele, de morador sozinho (ninguém a 8 blocos) a mais de 20 blocos do estandarte; cercado fechado não é alvo. Animal de rebanho morto conta como a refeição do dia. Sem alvo, fica no território e, a cada 3 noites famintas assim, perde 1 lobo, até sobrarem 2. Volta ao território de dia. Alimentada, descansa na toca à noite. Lobo morto ou domado sai da conta; toca vazia recebe matilha nova de 3 em 10 a 15 dias. Ursos: 1 (2 no mundo grande), em mata fechada ou serra a 80+ blocos, nunca saem de 30 blocos da toca; morto, outro em 15 a 20 dias. Lobos e ursos só ganham corpo com a área da toca (ou, de noite, do alvo) carregada; a conta roda sempre. Toca construída por cima muda para o ponto válido mais perto à noite. Toca achada por aldeão (22 blocos) vira marcador no mapa (L/U); a ficha do lobo mostra "Matilha de N" e "faminta".
- **Lobo de guarda** (`GuardWolves.cs`, EXTRA-1 D): domado por pastor ou caçador de nível 2, que vira o tratador (até 2 lobos). Fica a até 20 blocos do posto (o cercado mais perto ou a rota de patrulha); ataca lobo, urso e orc a até 16 blocos do posto e quem atacar o tratador; luta com vida, ataque e defesa de lobo (+0,5 de ataque com nome); abaixo de 30% de vida recua ao tratador ou ao posto; pode morrer. Recupera 15% de vida por dia (o dobro no dia seguinte a uma atadura do tratador, 10 s). Come 1 carne por dia levada pelo tratador; 3 dias sem comer, ou 3 dias sem tratador, vai embora selvagem. Casal no mesmo posto: filhote a cada 15 dias se o tratador tiver vaga (cresce em 8 dias).
- **Gastos**: festival (80 moedas + comida, +0,15 de humor), mestre visitante (120), encomenda rara, monumentos (estátua 150, fonte 100).
- **Feitos** (`Deeds.cs`): 9 contadores (derrubou, minerou, construiu, fabricou, colheu, coletou, pescou, venceu, tratou) dão títulos, cada um com bônus (ver Aldeões, Vivência).

## 5. Cidade, comércio e diplomacia

### Cidades vizinhas
- As casas de uma vila vizinha são erguidas quando a área carrega, mesmo sem ninguém tê-la encontrado: basta levar a câmera até lá. Comércio, pedidos e crescimento só depois de uma expedição encontrá-la.
- Num mundo com planta, cada vila fica no seu lugar da planta e o tipo sai do terreno em volta (`TownKinds.cs`): **mineiros** (rocha ou serra: pedra e picareta; querem pão e tora), **lavradores** (rio em planície: grão e farinha; tora e mesa), **lenhadores** (mata fechada: tora e cadeira; pedra e pão), **pescadores** (mar a até 200 blocos: peixe e peixe assado; grão e machado, provisório), **pastores** (colinas com pasto: lã e pano; grão e machado, provisório). Tipo repetido só quando o terreno não permite outro. Os tipos de clima (frio, brejo, mata antiga) estão declarados e desligados até seus itens existirem. Nome sorteado da semente numa lista de 26, sem repetir. Vilas de perto começam com 30–70 pessoas e até 6 casas; as de longe com 50–110 e até 8.
- Mundo de teste: Pedravale (produz pedra e picareta; quer pão e tora), Ribeirão do Sol (grão e farinha; quer tora e mesa), Bosque Alto (tora e cadeira; quer pedra e pão), em volta do estandarte. Só aparecem depois de uma expedição chegar perto.
- Relação de −1 a 1 (começa 0,1, sobe 0,01/dia). Humor: desconfiados, cordiais, amigos.
- Pedidos: 60% de chance por dia, 6–16 unidades, prazo de 2 dias, recompensa `valor×qtd×1,6+10`; atender dá +0,15 de relação; ignorar custa −0,08.
- **Mercadores**: visita a cada 2,2 → 0,9 dia conforme a relação; entram a pé; 2º mercador após 3 visitas; cada item negociado soma amizade; com amizade ≥ 0,6 e 3 visitas o mercador pede para morar.
- Preços: cotação diária com histórico de 30 dias, pressão por oferta/demanda das cidades (0,5×–2× o valor base); cidade que produz o item vende mais barato, que quer paga mais.
- **Tratado de comércio** (relação ≥ 0,6): preços 10% melhores, visitas +25%; exige atender 1 pedido por semana.
- **Viajantes**: chance diária `min(0,85; 0,25 + 0,04×beleza)`; dormem em cama livre; compram até 3 itens na barraca (margem 0–200%, padrão 15%); deixam presente com 50% de chance.
- **Barraca de mercado**: balcão sempre à frente, outros lados abertos ou com prateleira; vendedor negocia o preço.
- **Imigrantes**: a cada 1,5 dia, se humor médio ≥ 0,55 e comida ≥ 2× moradores; máx. 20 moradores; jogador aceita ou recusa em 0,5 dia.

### Rank da vila (`TownRank.cs`)
- Pontos: 20 por morador, 40 por casa, 1 por 10 de valor em estoque, 15 por meta, 60 × humor médio, 60 por monumento.
- Acampamento 0 → **Aldeia** 220 → **Vila** 650 → **Cidade** 1600; recompensas 50/150/400 moedas. Aldeia exige lareira da vila; Vila e Cidade exigem santuário.
- A cada rank, um **caminho**: Aconchego (moral maior, festas pela metade), Ofício (peças finas mais frequentes, cofre rende 2%/dia), Comércio (mercadores ×0,7, viajantes +0,15).
- **Postura** (uma vez, irreversível): pacífica, mercante ou fortaleza — ver `COMO-JOGAR.md` para os efeitos.
- **Metas** (11, pagam moedas): madeira e plantio, primeira casa, primeira colheita, cama, pão, amizade, seis moradores, roda d'água, lenda da vila, ninguém fica para trás, praça.
- **Expedições** (`Journeys.cs`): só o cartógrafo; 2 dias fora; revela região (faixa 3×3) e traz minérios/ervas/mudas; cidades vizinhas passam a conhecidas e o primeiro mercador chega em meio dia.
- **Re-embarque** (rank Cidade): leva até 3 veteranos e 10 itens para o próximo jogo novo.
- **Encontros** únicos: vizinho em apuros, Clã das Lebres (carpinteira emprestada), mascate, pedido especial.
- **Tutorial** de 4 passos e 6 guias disparados por gatilhos.

## 6. Defesa e combate (`Defense.cs`, `SiegeEngines.cs`)

Reescrito em 18/12. Nada desta seção foi visto em jogo ainda; os números são ponto de partida.

- Dificuldade: Pacífica (sem ataques), Normal, Desafiadora. Postura: defensiva, agressiva ou recuar; ponto de reunião; alerta (quem não luta se abriga); até 6 postos de vigia; rondas por pontos e turnos.
- **Acampamento orc** (`OrcCamps.cs`, `CampRules`): um por mundo, a até 74 blocos do estandarte, com uma patrulha e um batedor. É um lugar com três números: **guerreiros** (começa com 4; +1 a cada 2 dias se o suprimento estiver em 50 ou mais, até 8, cada novo custa 10 de suprimento; −1 por orc morto, em qualquer lugar), **suprimento** 0–100 (começa 60; +10 por pilha roubada que chega ao depósito; +6 por caça que a patrulha traz; −20 quando um bando sai) e **alerta** 0–100 (começa 40; +15 por dia, +20 na Desafiadora, dividido pelo espaçamento da postura da vila; o que a patrulha e o batedor trazem (abaixo); +8 por orc morto; −50 quando um bando sai; −30 pelo pedágio). O chefe é à parte: morto, um guerreiro assume 6 dias depois (guerreiros −1).
- **No chão** (blocos provisórios de tora e pedra, até haver arte): totem no centro (o ponto livre mais perto do lugar, até 12 blocos), fogueira, depósito (0, 1 ou 2 pilhas: suprimento abaixo de 30, até 70, de 70 para cima), jaula, uma tenda para cada 2 guerreiros (até 4; some e volta com o número) e meio anel de estacas a 8 blocos no lado da vila com abertura de 3. Os orcs que não estão no bando vivem lá: de dia entre as tendas, à noite em volta da fogueira; não contam como ataque à vila.
- **O bando sai do acampamento**: com alerta 75 ou mais, 3 guerreiros ou mais e suprimento 20 ou mais, reúnem-se junto ao totem os guerreiros mais perto dele (tamanho `1 + bandos/2`, teto 6 (9 na Desafiadora), limitado a guerreiros − 2; o primeiro é de 1 orc), o chefe a cada terceiro bando. Os papéis são os de sempre (comum, escalador, sequestrador, escavador). A vila é avisada na reunião ("Os orcs estão se reunindo", com quantos e em quantas horas chegam); a reunião dura o aviso (6 h, mais com vigia). Depois saem em viagem até a vila ("O bando saiu do acampamento"): alerta −50, suprimento −20. Perto da vila saem da estrada e atacam como sempre ("Orcs à vista!"). Sem rota até a vila, não se reúne (tenta de novo em 6 h). Só um bando por vez.
- **Patrulha** (`OrcPatrols.cs`, `PatrolRules`): 2 guerreiros do acampamento (contam nos guerreiros enquanto estão fora; só sai com 4 ou mais), ao amanhecer e ao meio-dia, nunca à noite (ao anoitecer volta, e à noite todos estão na fogueira). Sorteia de 4 a 6 pontos alcançáveis a pé a até 40 blocos do acampamento (de 10 para fora; metade no lado da vila; só no chão carregado, que a âncora do acampamento mantém a 32–47 blocos; ponto que não alcança em 60 s fica para trás), percorre-os em ordem parando 20 s em cada um e volta. Vê a até 14 blocos com linha de visão. Lutadores em número igual ou maior que a patrulha: recua para o acampamento (+5 de alerta). Morador sozinho (ninguém a 6 blocos) que não luta: persegue até 30 blocos de onde começou e bate; desiste se ficar 20 s sem caminho (porta fechada: não arromba); +5 de alerta, uma vez por saída. Obra, posto (estrada, quando houver: H2-2) a até 40 blocos do acampamento ainda não vista: vai até ela, olha 15 s (+10 de alerta, uma vez por obra) e, se houver uma pilha com coisa a até 10 blocos dela sem lutador a 6 blocos, o orc mais perto pega o que carrega dela e leva para casa (+10 de suprimento, fica no depósito). Uma vez por dia, cervo ou coelho no território (ou animal de rebanho fora do cercado): um orc abate (1 a menos na região), leva a carne para casa (+6 de suprimento) e o outro segue a ronda sozinho. **Tudo só conta quando um orc da patrulha chega ao acampamento**; morta no caminho, não soma nada (só o +8 de cada morto). Orc da patrulha morto não é reposto: nenhuma patrulha sai antes de 1 dia. Fora do acampamento a patrulha leva uma âncora de encontro (raio 1) consigo. Acampamento limpo com a patrulha ou o batedor fora: fogem para a borda do mapa.
- **Batedor**: com alerta de 25 a 74, uma vez por dia, de dia e sem bando reunido, um guerreiro sai sozinho em viagem até 20 blocos do estandarte, olha 30 s e volta em viagem: +15 de alerta ao chegar, se olhou. Foge de lutador a menos de 10 blocos (volta sem nada). Não conta como ataque à vila; os lutadores perto o atacam como a uma patrulha.
- **Sinais**: fumaça em cubos sobre a fogueira, visível onde o chão estiver carregado sem depender de aldeão, mais alta com suprimento farto (provisória). Rastros: a patrulha, o batedor e o bando deixam uma marca a cada 6 blocos (andando ou na estrada), que dura 1 dia, não é salva e só se vê onde um aldeão vê. O primeiro aldeão que vê um rastro no dia (a até 22 blocos) põe no log "Rastros de orc" com a direção a partir do estandarte; clicar leva a câmera. Tambores: não há som livre; fica o aviso da reunião. A faixa do acampamento diz "patrulha fora" ou "todos no acampamento".
- **Volta**: quem foge ou termina o saque anda de volta pela estrada até o totem e entra no acampamento: o que carrega vira suprimento (+10 por pilha) e fica no depósito item por item; o morador que carrega vai para a jaula, e o prazo de resgate (1,5 dia) conta da chegada. Orc morto (na vila ou no caminho) larga ali o que carregava. O bando acaba quando ninguém dele está fora.
- Na Defesa, a faixa do perigo mostra o acampamento: guerreiros (o número exato só se um morador o viu, a até 22 blocos, no último dia; senão "cerca de N"), suprimento (escasso, justo, farto) e alerta (calmo abaixo de 50, atento, reunindo a partir de 75). A ficha própria do acampamento espera mockup.
- Em Defesa, "Expulsar orcs" manda os lutadores em viagem e, na chegada, ainda é uma soma de força que encerra a ameaça (a refazer em H1-3).
- **Visão**: orcs, lobos selvagens e ursos só aparecem a até 22 blocos de um aldeão. Vigia em posto vê 2,5 blocos a mais por bloco de altura, até +30.
- **Alvo e linha de visão**: cada combatente ataca um inimigo por vez, o mais próximo que alcança e enxerga. Parede, chão e teto bloqueiam golpes e flechas. O orc revida só no combatente mais próximo em corpo a corpo. Arco e funda ganham 0,5 de alcance por bloco de altura sobre o alvo, até +4.
- **Números**: dano/s = `ataque×2 / (1+defesa)`. Ataque: guarda 3 (4,5 com espada de ferro), arqueiro 2 (2,5 com besta), cavaleiro 2, fundeiro 1,5. Alcance: corpo a corpo 1,7, arco 7, besta 9, funda 5. Defesa: cavaleiro 3, guarda 1,5, demais 1; capacete +1,5, colete +0,75. Orcs (vida/ataque/defesa): comum 24/2/1, captor 30/1,5/1,5, chefe 60/3/2. Um guarda médio derruba um orc comum em 8 s e aguenta cerca de 26 s contra ele. Abaixo de 30% de vida o orc foge (o chefe não).
- **Porta e portão** barram invasores e animais selvagens (o lobo domesticado passa). Sem outro caminho, o invasor arromba: 20 s o portão, 12 s a porta.
- **Muralha**: sem caminho e sem porta, qualquer invasor derruba a parede à frente, abrindo a altura do corpo. Madeira 48 s, terra 32 s, pedra 144 s; o escavador leva um quarto disso. O escalador põe escada e, se ainda não passar, derruba. O chefe também, então cercar o estandarte só compra tempo.
- **Quebrado até o conserto**: porta e portão arrombados, e camas, mesas e cadeiras que os orcs encontram, viram montagem pendente que pede 1 tora. Ninguém conserta enquanto houver invasor. Cama quebrada não serve para dormir.
- **Máquinas de cerco**: só atiram com a equipe ao lado. O virote (30 blocos por segundo) e a pedra (13) voam, e o dano acontece na chegada: a pedra pega quem estiver na área naquele instante, o virote o invasor mais perto do ponto mirado, até 1,2 bloco. Balista: 1 pessoa, um virote a cada 4 s no inimigo mais próximo com linha de visão, alcance 12. Catapulta: 2 pessoas (uma carrega, uma atira), uma pedra a cada 9 s na área marcada pelo jogador (alcance de 4 a 16, raio 2,5, por cima do muro). Qualquer aldeão opera; a equipe é escolhida na ficha da máquina e vai até ela em ataque ou alerta. Músculo de quem carrega muda a recarga (de −25% a +35%). O manejo é aprendido a cada tiro e treinando na máquina em tempo de paz (1 ponto por minuto), guardado como a experiência de um ofício: cada nível dá recarga 15% mais rápida. Experiência de arqueiro dá +1 de alcance por nível na balista. Com um engenheiro a até 8 blocos, aprende-se em dobro; o engenheiro sem trabalho vai até uma máquina com gente e ensina.
- **Derrota**: o chefe a 1,5 bloco do estandarte por 12 s sem levar dano encerra a partida.
- **Aldeão caído** (vida ≤ 0,1): sangra por 0,5 dia; curandeiro ou atadura recupera; sem tratamento morre (luto na vila).
- **Cativos**: levados ao acampamento, mortos após 1,5 dia. Resgate por 90 moedas ou expedição de lutadores, que vai e volta a pé como grupo em viagem; ao chegar à borda do acampamento a força do grupo é comparada à do acampamento e os cativos soltos voltam com ele (a luta no acampamento é de H1-3). O acampamento some no caminho: o grupo volta. Pedágio de 60 moedas, só enquanto o bando se reúne: ele se desfaz e volta às tendas (alerta −30, nenhum suprimento gasto).
- Armadilha atordoa 10 s. Chefe derrotado derruba um troféu. Orc derrubado morre (não volta ao acampamento).

## 7. Início, salvamento e configurações

- **Novo mundo**: semente, tamanho, dificuldade, origem (Vale +20% agricultura, Montanha +20% mineração e pedra extra, Costa +60 moedas e comércio melhor), kit (Equilibrado, Fartura, Oficina, Bolsa de moedas), 4 moradores entre candidatos sorteados com aparência editável.
- Mapa do mundo pintado em espiral com 9 regiões descritas; escolha do local do estandarte em chão firme; "Rerolar mapa" mantém os moradores.
- **Save**: 4 mundos, cada um com pasta, miniatura e metadados; autosave diário alternando duas pastas; salvar manual por nome; "Continuar" abre o mais recente. Não salva caminhos, tarefas atuais, mercadores de passagem nem água em movimento (só a diferença registrada pelo `WaterKeep`).
- **Configurações**: qualidade, resolução, sombras, bordas suaves, partículas, plantas balançando, vento, nuvens, distância de vista, FPS máximo, VSync, volume, brilho.
- **Teclas remapeáveis** (32 ações; trocar uma tecla em uso troca as duas): I Cidade, C Moradores, B Construir, P Colocar, Z Zonas, K Ofícios, T Vizinhos, J Diário, G Seguir, H Cortar, M Escavar, O Estoque, F Campo, L Escada, U Defesa, 1–5 velocidade (pausa, 0,5×, 1×, 2×, 3×), `[` `]` `\` camadas, N nomes, V vista das casas, R girar, WASD e Q/E câmera.
- Fixas: Esc, setas, PageUp/PageDown, Home, Ctrl+roda, F3 (FPS), F9 (painel de desenvolvedor), Ctrl+Z, Enter, Shift, Alt.

## 8. Interface

- Barra de comandos, quadro do aldeão, janelas de Moradores (lista e matriz de trabalhos), Ficha, Ofícios (receitas e pedidos), Cidade (geral, estoque, metas, diário, vizinhos, mapa), árvore de ofícios arrastável com zoom, janelas de obra, casa, estoque, barraca, caixa de engrenagem, pasto e campo.
- Marcas de tarefa sobre árvores, arbustos e escavações; balões de fala em pixel art, pensamentos e humor; voz sintetizada por aldeão; busto em pixel art gerado dos voxels do corpo.
- Câmera orbital (inclinação 2–88°, distância 6–200) que segue aldeões e respeita o corte de camada.

## 9. Mudanças em validação

- Piso, segmentos de parede e teto conectados compartilham um projeto. O aldeão busca materiais e precisa alcançar o alvo. Uma unidade de madeira ou pedra rende quatro blocos.
- Ferro acelera corte e mineração em 30%. Na ficha de coelho ou cervo, **Abater** aguarda um caçador disponível. A caça fornece carne e pele para o curtidor. Pastores e guardas protegem o rebanho.
- O mapa mostra postos, cidades satélites e vizinhos. A carroça aceita desnível de até um bloco. O Centro Regional pede duas cidades ligadas e seguras.
- Sob seca, a irrigação protege a produção. Em cavernas e montanhas, o cartógrafo procura locais de cultivo.
- Limitações de persistência incluem caminhos completos, tarefas do turno e mercadores de passagem. A simulação de vizinhos ainda usa economia agregada.
