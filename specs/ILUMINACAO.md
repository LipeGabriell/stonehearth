# Iluminação da noite e do fogo

Pedido do Felipe em 27/12: "deixar a iluminação igual à dos previews [...] adorei ela!!!!", "tanto do chão quanto da escuridão e das coisas, principalmente do fogo emitindo luz". A receita, com os números da prévia, está em `Captures/Arte/fenix-magia/ILUMINACAO.md`, e o alvo é `Captures/Arte/voo-da-fenix.mp4`. O dia não muda.

## Onde está cada coisa

| O quê | Arquivo |
| --- | --- |
| A conta da luz (noite, lua, fogo, sombra do fogo, compressão dos claros) | `Assets/Game/Voxels/Shaders/HearthNight.hlsl` |
| Quem junta o dia do URP com a noite, no terreno, nos modelos e na água | `Assets/Game/Voxels/Shaders/HearthShade.hlsl` |
| Ambiente, lua, céu, névoa e brilho por hora e clima | `Assets/Game/Client/DayNight.cs` |
| As luzes do fogo: escolha, teto, sombra, sem piscar | `Assets/Game/Client/FireLights.cs` |
| As cores da noite do chão, das construções e das folhas | `Assets/Game/Voxels/NightPalette.cs` |
| Estrelas, lua quadrada e as três serras | `Assets/Game/Client/Resources/Sky/Sky.shader` |

## Como funciona

- **A conta é a da prévia.** Ela soma as luzes em sRGB, sem correção de gama. O jogo é linear, então o shader faz a soma no espaço da tela e devolve a cor já descontando a curva Neutral do fim do quadro (`HearthFromDisplay`). Por isso os números da receita entram como estão.
- **Quanto é noite** (`DayNight.NightAt`): 0 até as 19:30, 1 das 21:30 às 5:00, 0 de novo às 7:00. Fora desse intervalo e longe do fogo o shader devolve exatamente a cor de antes.
- **Sol e lua** são a mesma luz direcional. Ela se apaga antes da troca (20:24 e 5:42) e acende depois, para a sombra não pular de lado. De noite a sombra dela usa uma cascata só: com quatro, as copas e os barrancos altos saíam nas cascatas de perto com faixas a mais e pedaços a menos, cortados em arco. O mesmo defeito aparece de dia, fraco, e não foi mexido.
- **Cores frias**: `NightPalette` calcula, da paleta do dia, uma segunda paleta (grama `3d5446`, estrada `5a4a4b`, terra `40343d`, copas com a tinta 0,80 0,93 0,98). Só o shader da noite a lê; a do dia não foi tocada. Estação e seca passam para ela.
- **O fogo**: queda `(1 - d²/r²)²`, nada além do raio, 26/255 somados à cor da superfície, em quadradinhos de um voxel.
- **Sombra do fogo**: não usa os mapas de sombra do URP. O raio anda pelos blocos em volta da câmera (um bit por bloco, textura de 128 KB, relida só onde o mundo mudou) e testa a caixa dos até 14 modelos mais perto de cada luz.
- **Brilho**: um Volume com peso igual a quanto é noite (limiar 0,59, que é 150/255). No preset Baixo a noite não tem brilho. A interface é desenhada depois e não entra nele.

## Acender um fogo novo

Quem desenha a chama chama uma destas a cada quadro, junto do `CubeFx`:

```csharp
FireLights.Add(id, onde, FireLights.Ember, 1.8f, 9f);     // uma chama; o id é sempre o mesmo para ela
FireLights.Patch(tipo, onde, FireLights.Blaze, 1.1f, 6f); // chão em chamas: os focos a até 4 blocos viram uma luz só
FireLights.Magic(id, onde, FireLights.Phoenix, 1.5f, 11.8f); // magia: no máximo 4 por quadro, as mais fortes, com sombra
FireLights.Dim(0.66f);                                    // a magia grande escurece o ambiente enquanto dura
```

A força 1 é a de um lampião e a 2 a de uma fogueira grande. O raio é em blocos (a prévia mede em voxels, 10 por bloco). Não crie `Light`: nenhum shader do mundo precisa dele, e o custo dele é por quadro.

Tetos: 24 luzes acesas (12 no preset Baixo), 4 de magia, 4 com sombra. Sombras em Configurações: desligadas 0, perto 1, média 2, longe 4. O brilho do jogador multiplica o ambiente, a lua e o fogo.

## Conferir

`Tools/cenas/iluminacao-noite.cena` e `Tools/cenas/iluminacao-lugares.cena` têm as câmeras da prova visual. `medir` grava o custo em `medidas.txt`. As cenas são capturadas num alvo HDR, como a tela do jogo; num alvo de 8 bits o URP corta os claros antes da curva do fim, e o fogo sai mais apagado do que é (`GameDemoCapture` e `MagiasCapture` também são em HDR desde 01/01; as telas de `TelasBase` ainda não). Somadas, as luzes num ponto passam de 1,9 comprimidas a um quarto, com a cor guardada: uma parede ao lado da fogueira da capital fica dourada, não amarela chapada.

## Custo (27/12, preset Alto, 14 aldeões e seis luzes na tela, RTX 4060)

| | Antes | Depois |
| --- | --- | --- |
| Placa, por quadro de noite em 1080p (só os pixels) | 0,51 ms | 0,53 a 0,56 ms |
| Da câmera ao último pixel, 1600 × 900 (p10) | 9,2 a 10,7 ms | 8,7 a 10,3 ms |
| Processador: `FireLights`, por quadro | não havia | 0,065 ms (de dia, 0,005) |

Medido com outras rodadas abertas na máquina, por isso o p10 e não a mediana. Uma vila de 100 aldeões não foi medida à noite.

## Falta

- Ver o sopro novo do Rubro aceso numa captura: as duas luzes dele estão ligadas no desenho do sopro (`DragonFuryRenderSystem.Blow`), mas na cena de conferência ele não chegou a soprar.
- Ver a lua quadrada: nenhuma câmera de jogo olha alto o bastante, e a captura feita para isso saiu com gente na frente.
