# Bancada de depuração e cenas roteirizadas

A bancada monta uma situação no jogo com comandos curtos: cria bichos, orcs e aldeões, mexe no tempo e no clima, força eventos. Ela não muda regra nenhuma, só chama as APIs que o jogo e os testes já usam. Este manual serve para:

- os agentes, que rodam cenas em lote e olham as capturas;
- o Felipe, que provoca situações enquanto joga.

Os arquivos de código:

- Comandos: `Assets/Game/Voxels/Colony/Debug/`. O registro e as condições estão em `DebugBench.cs`, os parâmetros e lugares em `BenchCall.cs`, e há um arquivo por família.
- Console: `Assets/Game/Client/GameUI.Bench.cs`.
- Corredor de cenas: `Assets/Game/Voxels/Tests/PlayMode/SceneScriptRunner.cs`.
- Roteiros: `Tools/cenas/*.cena`.

## Como ligar

A chave é `DebugBench.Enabled`. Ela vem **desligada**, e desligada nenhum comando roda, o F10 não responde e nada é desenhado. Há três jeitos de ligar:

- **No jogo:** Configurações → Imagem → **Bancada de testes**. A escolha fica salva nas preferências.
- **Pela linha de comando:** abra o executável com `-bancada`.
- **Nos testes:** `DebugBench.Enabled = true`. O corredor de cenas já faz isso.

Com a bancada ligada, **F10** abre o console. Nele:

- Tab completa o nome do comando ou do parâmetro;
- ↑↓ percorre o histórico;
- Enter roda o comando;
- `ajuda <comando>` mostra os parâmetros de um comando.

O "aqui" é o ponto sob o cursor no momento em que o console abriu. Para trocar o "aqui", aperte F10 com o cursor noutro lugar. A paleta de botões roda os comandos mais usados sobre esse ponto.

Todo comando que muda o mundo deixa nele a marca **mundo de testes**. A marca vai no save (`benchWorld` em colony.json, `test` em meta.json) e aparece como uma etiqueta na tela de mundos. Os comandos de leitura, `camera`, `corte` e `ver-tudo` não marcam. Usar qualquer botão do painel F9 marca do mesmo jeito.

## Formato de um comando

`nome [posicional] chave=valor ...`. O nome tem uma ou duas palavras, como `orcs atacar` ou `enviar carroca`. Os valores não levam acento: `estacao nome=inverno`. Aspas juntam espaços.

**Posições** (`em=`, `olhar=`):

- `aqui`, `vila`;
- `x,z` (os pés ficam no chão daquela coluna) ou `x,y,z`;
- `vulcao` (na encosta), `cratera`, `ninho`;
- `pantano`, `coracao`, `cabana`;
- `floresta`, `espirito`;
- `macico`, `mesa` (a mesa do troll), `toca`;
- `cavernaN`, `caverna-secaN` (o N-ésimo salão sem lago), `entradaN`;
- `vizinhaN` (1 = a mais perto), `acampamento`, `postoN`;
- `evento` (onde está o evento mundial), `bocaN` (a N-ésima boca da erupção na encosta), `meteoroN` (a N-ésima cratera já caída);
- `ultimo`: o último lugar que um comando marcou (orcs, posto, cidade, peça, trecho da emboscada, dragão...);
- `rumoN-PP`: PP% do caminho em linha reta da vila até a vizinha N;
- o mais perto do aqui: `orc`, `troll`, `elemental-gelo`, `rastejante`, `sentinela`, `guardiao`, `dragao`, `druida`, `carroca`, `mesa-prefeito`;
- `berco`, `plano-perto`, `plano-longe`.

Para deslocar a posição, use `de=norte|sul|leste|oeste|nordeste... dist=40`. Com `livre=sim [lado=9]`, a bancada procura perto um chão aberto e plano, sem árvore. Ela só enxerga o que está carregado, então rode `carregar` antes.

**Aldeões** (`quem=`): `todos`, `adultos`, `lutadores` (guardas, arqueiros, cavaleiros), `sel` (o escolhido na tela), `N` (o N-ésimo pelo Id; `-1` é o último criado), um nome ou o começo dele, ou `perto` (o mais perto do aqui). Com `n=`, o comando pega só os primeiros N.

**Itens** (`item=`): o nome do enum (`Bread`, `Log`, `IronBar`) ou o nome do jogo sem acento e com hífen (`pao`, `tora`).

## Comandos

Há 88 comandos em 8 famílias. A ajuda completa sai de `ajuda`.

**tempo** (9):

- `pausar`
- `velocidade x=1`: de 0 a 16, pela fonte única do jogo (`GameSpeed`). 3× é 3× de verdade.
- `pular [horas=N] [dias=N]`: as regras diárias contam uma vez por pulo.
- `hora h=12`: a hora do dia de hoje. Se ela já passou, o relógio volta; para seguir em frente, use `manha` ou `pular`.
- `noite`: 22h.
- `manha`: 8h do dia seguinte.
- `estacao nome=inverno`
- `dia n=N`
- `clima tipo=limpo|chuva|tempestade|neve|neblina|vento|seca|nevasca [horas=24]`

**vila** (20):

- `vila [aldeoes=12] [comida=200] [tora=] [pedra=]`: completa até N aldeões, enche o estoque e as necessidades.
- `aldeoes n= [oficio=] [nivel=0..4] [em=vila]`
- `esquadrao [nivel=4] [entrosamento=90] [em=vila] [frente=leste]`: dez guerreiros com o mesmo equipamento, já num esquadrão. Só o nível e o entrosamento mudam.
- `bando [n=14] [em=aqui]`: orcs em fileiras, cada um no seu lugar, já atrás da vila.
- `placar [zerar=nao]`: a conta da luta desde a última vez que se zerou (tempo, vida perdida, caídos, trocas, golpes em área desviados, tiros com aliado na linha).
- `dar item= [n=20] [qualidade=comum|fina|excelente|obra-prima]`: põe nas pilhas da vila. O que não couber vai para uma pilha nova junto do estandarte.
- `tirar item= [n=]`
- `encher [quem=todos]`
- `adoecer [quem=1] [tipo=resfriado|febre]`
- `curar [quem=todos]`: também levanta quem está caído.
- `ferir [quem=1]`: derruba.
- `matar [quem=1]`
- `crianca [quem=1] [idade=0]`
- `idoso [quem=1]`: o jogo não tem idoso, então o aldeão é aposentado.
- `xp [quem=1] n=200`
- `milicia [acao=chamar|dispensar] [lancas=4] [n=]`: põe um suporte com lanças, marca os adultos e convoca.
- `posto [em=aqui] [moradores=2]`
- `cidade [em=aqui] [moradores=4]`: um posto com carta de cidade, a mesa e o prefeito.
- `por tipo=<PartKind> [em=aqui] [rot=0] [forcar=nao]`: uma peça pronta, sem obra. Exemplos de tipo: Workbench, Bed, Forge, Well, Ballista.
- `comodo [em=aqui] [largura=6] [fundo=5]`: paredes, telhado e porta prontos.

**criaturas** (10):

- `cacada [presa=veado] [lobos=3] [em=aqui] [longe=16] [vindos=oeste]`: uma presa no ponto e uma matilha já atrás dela, vinda daquele lado. `camera olhar=caca seguir=sim` acompanha.
- `criar tipo= [n=1] [em=aqui] [vida=] [corrompido=nao]`; bicho selvagem aceita ainda `[sexo=femea] [pelagem=a|b|c] [cria=sim]` (a ursa com filhote; corça e coelha têm cria na primavera) e `[domado=sim amizade=0.9 cresce=3]` (o lobo de guarda, com o equipamento da amizade; `cresce`: filhote). Os tipos:
  - selvagens: veado, cabra-montes, lobo, lobo-das-neves, urso, urso-gigante, coelho, lebre-das-neves, cervo-branco, javali;
  - de criação: galinha, ovelha, vaca, cabra (num cercado novo);
  - orcs: orc, escalador, cavador, chefe, sequestrador;
  - do maciço: troll, elemental-gelo (só dura com nevasca);
  - das cavernas: rastejante e sentinela. Entram pela contagem do salão mais perto e ganham corpo com o salão carregado;
  - do vulcão: escaravelho, salamandra, elemental-fogo;
  - da floresta: guardiao (entra na lista da floresta), espirito (aparece onde a floresta o põe);
  - do pântano: lagarto, sapo, aranha, afogado.
- `orcs atacar [n=6] [em=vila de=norte dist=45]`: um grupo misto (chefe, sequestrador e escalador conforme o tamanho).
- `notoriedade [n=45]`
- `orcs acampamento [em=aqui]`
- `orcs patrulha`
- `orcs estrada [em=] [alerta=60]`: sem `em=`, o trecho é o ponto da linha até uma vizinha que passa mais perto do acampamento.
- `orcs posto [n=4] [posto=1]`
- `orcs vizinha [vila=1] [n=4]`
- `dragao [estado=voando|pousado|dormindo|acordado|atacando|derrubado] [vida=] [ira=] [em=] [giro=] [segundos=] [especial=rugido|queda|sopro|asas|magma]`: `especial=` o põe na Fúria e só deixa sair aquele golpe; sem ele, volta o sorteio. A queda pede `estado=atacando` e alguém ao relento a até 24 do lugar.
- `remover [raio=20] [em=aqui] [tipo=todos|orcs|bichos]`: zera a vida, e o jogo conta a morte normalmente.

**mundo** (9):

- `camera [olhar=vila] [distancia=] [giro=] [inclinacao=] [seguir=nao] [altura=chao]`: `seguir=sim` acompanha uma criatura (dragao, troll, orc, druida, carroca...); `altura=chao` deixa a câmera assentar sozinha no chão, como para o jogador.
- `corte [em=aqui] [acima=4] [desligar=nao]`: corta a vista acima de um nível, para ver cavernas.
- `ver-tudo [sim|nao]`: desenha orcs e predadores mesmo fora da vista dos aldeões. Só muda a tela; sem isso, um acampamento ou um posto longe de todos aparece vazio.
- `revelar [em=aqui] [raio=7]`: as vizinhas ficam conhecidas, os salões profundos achados, e o subterrâneo em volta do ponto visto (o ninho do dragão pede `raio=40`).
- `carregar [em=aqui] [raio=7] [camadas=1]`
- `bloco tipo= [em=] [n=1]`: `ar` tira o bloco. Para os tipos, vale um nome de BlockIds ou pedra, terra, grama...
- `agua [em=] [n=64]`
- `lava [em=] [n=64]`
- `fogo [em=] [raio=2]`

**sistemas** (24):

- Atalhos de orcs: `ataque` (= orcs atacar), `emboscada` (= orcs estrada), `posto-atacado` (= orcs posto).
- `seca [horas=72]`
- `doenca [n=3] [tipo=]`
- `evento tipo=erupcao|surto|dragao-errante|migracao|meteoros [fase=sinais|evento|depois|fim]`: `evento` e `depois` adiantam o relógio até a hora marcada pelos sinais.
- `favor n=` (-100..100)
- `mancha raio=`
- `relacao [vila=1] valor=` (-1..1)
- `guerra [vila=1]`
- `paz [vila=1]`: só tira a marca de inimiga, porque o jogo não tem paz.
- `nivel n=0..4`
- `governo tipo=reinado|republica|federacao|conselho`: sobe a vila a Cidade, se precisar.
- `postura tipo=pacifica|mercante|fortaleza`
- `caminho tipo=aconchego|oficio|comercio|bastiao|expansao`
- `mago [quem=] [poder=muro|lanca|esfriar|chamar] [em=]`: o Mago de Fogo, com a Brasa cheia; `poder=` lança na hora.
- `druida [quem=] [forma=humano|lobo|urso|cervo|coruja]`
- `pose nome= [quem=1]`: repete uma pose no aldeão, sem regra nenhuma junto; `nome=nenhuma` para. Formas do Druida: `morder`, `patas`, `chifrada`, `coice`, `garras`. De gente: `espada-diagonal|lateral|estocada`, `escudo-frente|alto|empurrao`, `esquiva-passo|salto|baixa`, `forte-cima|varredura|ascendente`, `arco-direto|alto|inclinado`, `socorro-atadura|pocao|ervas`, `tambor-alternado|duplo|rapido`.
- `estrada [vila=1|acampamento] [para=posto1] [passando=ultimo]`: a estrada de carroça pronta, com rampa em cada desnível. Sem ela, num relevo com paredões a carroça não parte (é regra do jogo). Espere uns segundos antes de mandar a carroça.
- `enviar carroca [vila=1|acampamento] [para=posto1]`: `vila=acampamento` escolhe a vizinha cuja linha passa mais perto do acampamento orc; `para=` manda a um lugar.
- `enviar enviado [vila=1] [proposta=tratado|alianca|aluguel|partilha|romper|mediar|contrato] [quem=]`
- `enviar expedicao [quem=] [de=norte]`: precisa de um cartógrafo.
- `enviar caravana [vila=1]`
- `enviar assalto [objetivo=cativos|saque|deposito|totem|estandarte] [quem=lutadores] [n=6]`

**combate** (11), para as fichas de combate (`Assets/StreamingAssets/Fichas/combate/`, BASE-5):

- `fichas [filtro=]`: lista as carregadas.
- `fichas conferir`: erros e avisos com arquivo, linha e id, sem trocar nada.
- `fichas recarregar`: confere e troca com o jogo aberto. Com erro, ficam as que estavam.
- `ficha id=javali-rei`: a ficha final, com a herança resolvida e a linha de onde veio cada valor.
- `criar ficha=javali-rei [n=1] [camadas=patente.veterano-de-teste] [em=]`: qualquer lutador de ficha (é o mesmo `criar` das criaturas).
- `golpe id=javali-rei.investida [quem=perto] [em=]`: ele usa o golpe agora, com o aviso. Qualquer lutador de ficha pode usar qualquer golpe.
- `golpes livres [sim|nao]`: sem recarga nem distância.
- `fase id=ferido [quem=]`
- `estado id=veneno-de-aranha [em=perto] [seg=]`: em um lutador de ficha ou num aldeão (`estado` sozinho continua sendo o resumo da vila).
- `duelo a=guarda b=javali-de-treino [na=10] [nb=14] [n=20]`: luta sem desenho, num mundo à parte. Vale ficha, ou guarda, arqueiro e cavaleiro num dos lados.
- `conta de=javali-rei em=1 [golpe=]`: a conta aberta, passo por passo.
- `perigo`: as áreas marcadas agora e a saída de quem está dentro. `perigo mostrar sim` as desenha em cubos verdes.

O boneco de treino (`criar ficha=boneco`) não anda nem ataca, e traz um golpe de cada forma: `boneco.soco`, `boneco.flecha`, `boneco.pedra`, `boneco.cone`, `boneco.circulo`, `boneco.chuva` e `boneco.linha`.

**leitura** (6), nenhum marca o mundo:

- `estado`
- `estoque`
- `aldeao [quem=todos]`
- `criaturas [em=vila] [raio=80]`
- `eventos`
- `despejar [arquivo=estado.txt]`: escreve tudo, mais as viagens e as últimas 20 mensagens do diário, num arquivo na pasta de saída.

**ajuda** (1): `ajuda [comando]`.

## Roteiro (.cena)

Um comando por linha. Linhas em branco e linhas que começam com `#` são ignoradas. Além dos comandos da bancada, o corredor entende estas linhas:

- `mundo [semente=12345] [tamanho=pequeno|medio|grande] [relevo=natural|patamares|platos]`: abre o jogo, com o estandarte onde a busca automática põe. Vem na primeira linha. Sem ela, o corredor usa 12345, médio e natural.
- `esperar 5s`: tempo real.
- `esperar 120q`: quadros.
- `esperar horas=2 [max=120s]`: horas do jogo. Prefira esta quando a cena muda a velocidade: ela chega ao mesmo ponto em qualquer uma. A 3×, uma hora do jogo leva de 9 a 11 s.
- `esperar carregar`: até os pedaços pedidos chegarem.
- `esperar ate=<condição> [max=60s]`. As condições:
  - `combate`, `orcs`, `sem-orcs`, `caido`;
  - `cacada-persegue`, `cacada-come`, `sem-cacada`, `fera-e-orc` (uma fera e um orc se enfrentando);
  - `fim-da-luta`: houve luta, e há 1,5 s não há inimigo por perto;
  - `noite`, `dia`;
  - `evento`, `evento-depois`;
  - `dragao-voando`, `nevasca`, `seca`, `chuva`;
  - `acampamento` (de pé), `assalto` (o ataque ao acampamento chegou e luta), `encontro` (luta na estrada), `sem-rampa` (uma carroça não achou passagem), `caminho-aberto` (nenhuma carroça barrada), `meteoros` (há cratera).
- `capturar nome.png [ui=nao]`: a cena com a interface, 1600 × 900.
- `filmar <nome> [segundos=20] [quadros=30] [ate=condição]`: um JPG por quadro, na pasta `<nome>`, no relógio do jogo. O vídeo sai liso mesmo que o PC demore em cada quadro. Só os balões aparecem por cima. Para juntar: `ffmpeg -framerate 30 -i <nome>/%05d.jpg -c:v libx264 -pix_fmt yuv420p -crf 20 <nome>.mp4`.
- `medir nome [quadros=240] [grande=5120x2880]`: o custo do quadro na câmera de agora, no `medidas.txt` da cena: o processador (câmera e marcadores do jogo) e a placa de vídeo, desenhando a mesma vista num alvo grande. Pause antes (`pausar`), para a simulação não entrar na conta.
- `janela <id> [aba=Nome]` / `janela fechar`: o mesmo que clicar no estandarte da barra. Os ids são cidade, moradores, construir, colocar, colher, zonas, oficios, defesa, vizinhos, diario. `aba=` abre a aba da janela da Cidade (Geral, Travando, Estoque, Metas, Diário, Vizinhos, Mapa).
- `ficha [quem=]`: a ficha de um aldeão.
- `console [linha]`: abre o console do F10 e roda a linha nele. `console` de novo fecha.
- `tela-mundos`: a tela de mundos com um mundo limpo e um de testes, de mentira.
- `clicar <nome>`: aperta o primeiro botão da tela cujo nome começa assim (por exemplo, `alerta-botao-carroca`, no alerta da carroça sem rampa).
- `painel-f9 <botão>`: aperta um botão do painel F9 pelo texto (por exemplo, `12h`).
- `pausa-de-perigo sim`: deixa o aviso de perigo pausar o jogo, como para o jogador. Sem isso, o corredor anota o aviso no log, tira o cartão e segue na velocidade do roteiro.

Sobre a câmera:

- Nas cenas, ela fica na altura do lugar pedido. No jogo (e com `altura=chao`), assenta no chão de verdade.
- As nuvens começam em y 122. Com a câmera olhando um cume, as que ficam entre ela e o chão somem.
- O clima é sorteado quando o tempo pula. Se a cena precisa de céu limpo, ponha `clima tipo=limpo`.

O "aqui" de cada linha é onde a câmera olha naquele momento. Um comando recusado não para a cena: a recusa fica anotada no log. Um erro do próprio jogo no log também não para a cena: ele vai para o `erros.txt` dela.

## Rodar uma cena

```
Tools\build\testar.ps1 -Grupo cena -Cena defesa-ataque-a-vila
Tools\build\testar.ps1 -Grupo cena -Cena todas
Tools\build\testar.ps1 -Grupo cena -Cena "C:\algum\lugar\minha.cena,posto-atacado" -Saida D:\capturas
```

O valor de `-Cena` pode ser um nome de `Tools/cenas` (sem `.cena`), um caminho, uma lista separada por vírgulas ou `todas`. Cada cena abre um jogo novo, e a sessão do Unity é uma só para todas: junte as cenas numa rodada. Cada cena leva de 15 s a 3,5 min, mais a importação da cópia.

Com outras rodadas do Unity abertas na máquina, passe pela fila (`fila.ps1`), se ela estiver em uso.

As saídas ficam em `Captures/cenas/<cena>/` na worktree de onde o script foi chamado, ou na pasta dada em `-Saida`. A pasta `Captures` é ignorada pelo Git. Em cada cena:

- os PNG;
- os despejos;
- `roteiro.log`: cada linha, o resultado e o tempo;
- `erros.txt`: os erros e as exceções do log durante a cena.

Na raiz de `Captures/cenas/` ficam `cenas-resumo.txt` e o `unity.log`. Procure "Burst error" nesse log.

Os testes da bancada rodam com `Tools\build\testar.ps1 -Grupo bancada` (EditMode, `DebugBenchTests`). Eles conferem três coisas: todo comando tem ajuda e roda sem exceção num mundo de teste; com a chave desligada nada executa; e a marca de mundo de testes vai para o save e para a lista de mundos.

## Acrescentar um comando

Na família certa, chame `DebugBench.Register(família, nome, uso, ajuda, c => ...)`. Use as APIs do jogo e não escreva regra nova. Um parâmetro ruim deve virar `throw new BenchError("...")`, para chegar a quem chamou como texto e não como exceção. Ponha também uma linha de exemplo em `DebugBenchTests.Samples`.
