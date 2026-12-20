# Prompt para o ChatGPT: refazer o visual da água e do céu

Copie tudo abaixo da linha para o ChatGPT (Codex ou agente com acesso ao repositório).

---

Você vai trabalhar no **Aconchego**, um jogo de vila em voxel no estilo do Stonehearth, feito em Unity 6 (6000.7.0f1) com DOTS/ECS e Burst. Repositório: `D:\Projetos\stonehearth`. Responda sempre em português do Brasil. Código, comentários e commits também em português.

## A tarefa

Refazer **só a aparência** da água (superfície, margem, cachoeira) e do céu (cor ao longo do dia, nuvens, sol, lua, estrelas, raio). Nenhuma regra do jogo muda.

## Regra número um: prévia é captura do jogo, nunca imagem gerada

**Não gere imagens com modelo de imagem, não descreva "como ficaria" e não monte mockup.** A única prévia válida é um PNG que o próprio jogo desenhou. O fluxo é:

1. Mude o shader, o material ou o código.
2. Escreva (uma vez) um teste de captura em `Assets/Game/Voxels/Tests/PlayMode/`, copiando o padrão de `FogCapture.cs`: ele sobe o jogo com `GameBootstrap.AutoStartSeed`, posiciona a câmera, espera alguns quadros e grava a cena com `EncodeToPNG` na pasta da variável de ambiente `HEARTH_CAPTURE_DIR`. Marque com `[Explicit]`.
   - Para a água: capture um rio, um lago, a margem de perto, e uma cachoeira, cada um de dia e ao pôr do sol.
   - Para o céu: capture a mesma vista às 06:00, 12:00, 18:00 e 00:00, com e sem nuvens, e uma com chuva.
3. Acrescente um grupo no `switch ($Grupo)` de `Tools/build/testar.ps1` (por exemplo `'agua' { 'WaterCapture' }` e `'ceu' { 'SkyCapture' }`) e inclua o nome na lista de grupos PlayMode da linha `$Mode = if ($Grupo -in 'interface','arte','nevoa') ...`.
4. Rode `.\Tools\build\testar.ps1 -Grupo agua`. O script copia o projeto para `%TEMP%\Aconchego-<id>`, roda o Unity em lote e deixa os PNG em `%TEMP%\Aconchego-<id>\Capturas`. Ele pode devolver código 1 mesmo passando: vale a linha "N de N testes passaram".
5. Copie os PNG para `Captures\Agua\` ou `Captures\Ceu\` no repositório, **abra os arquivos e olhe** antes de mostrar, e mostre ao Felipe os arquivos reais, lado a lado com o "antes" (capture o antes na primeira rodada, sem mudar nada).

Se você não consegue rodar o Unity no seu ambiente, diga isso com todas as letras e entregue o código e o teste de captura para o Felipe rodar. Não substitua a captura por imagem inventada.

## Onde mexer

Trabalhe num worktree próprio, para não atrapalhar outras sessões:

```
git -C D:\Projetos\stonehearth worktree add D:\Projetos\stonehearth-agua -b feat/agua-e-ceu main
```

Água (visual):
- `Assets/Game/Voxels/Shaders/BlockWater.shader` e `BlockWaterForwardPass.hlsl`
- `Assets/Game/Voxels/Resources/VoxelWater.mat`
- `Assets/Game/Client/WaterFx.cs`, `Assets/Game/Client/WaterFlowMap.cs`
- `Assets/Game/Voxels/WaterFalls.cs`, `Assets/Game/Voxels/WaterMesher.cs`

Céu (visual):
- `Assets/Game/Client/DayNight.cs`, `Clouds.cs`, `Lightning.cs`
- o que eles usarem de material e shader

## Onde não mexer

- **Simulação da água:** `Water.cs`, `WaterSimulationSystem.cs` e tudo que decide onde há água e para onde ela corre.
- **Clima como regra:** `Weather.cs` (chuva, seca, estações).
- **Névoa da borda:** `EdgeFog.cs`, `HearthFog.hlsl`, `CubeGlow.shader`. O shader da água **inclui** `HearthFog.hlsl`; mantenha a chamada, senão a água aparece recortada contra a névoa.
- Interface, terreno, aldeões e qualquer outro sistema.

## O estilo, que é o que mais importa

- **Tudo quadrado.** Nada de curva suave, círculo, gradiente esfumado ou textura fotográfica. Partícula é cubinho. Luz é em blocos.
- **Cor lisa, como o Stonehearth.** Terreno e blocos não têm textura; no máximo um lábio claro na borda e faixas. A água segue isso: 2 ou 3 tons próximos, faixas largas, espuma em blocos na margem e no pé da cachoeira. Sem ruído fino, sem pontinhos.
- **Nuvens em blocos grandes**, 2 ou 3 tons. Sol e lua quadrados. Estrelas como pixels.
- **Fogo e brilho são partícula em cubinho**, não modelo.
- Paleta aconchegante; não use neon nem preto puro.
- Primeiro a aparência, depois a otimização: não gaste tempo otimizando antes de o Felipe aprovar a direção. Mas nada pode custar caro por quadro; se acrescentar um passe, meça.

## Como trabalhar com o Felipe

- Mostre **2 ou 3 direções diferentes** em captura real antes de refinar uma. Ele escolhe.
- Diga o que cada direção muda em uma linha, sem texto de enfeite.
- Commit local por lote testado, **sem push**, com mensagem em português.
- Nada gerenciado em código Burst. Depois de cada rodada, procure "Burst error" no `unity.log` da pasta temporária: um erro de Burst tira o Burst do jogo inteiro sem falhar teste.
- Arquivo `.cs` novo precisa do `.meta` (o Unity gera ao importar; se você não abriu o editor, escreva o `.meta` à mão copiando um vizinho e trocando o GUID).
- Nunca feche um editor Unity aberto que não seja seu. Teste sempre na cópia que o script faz.
- Antes de entregar, rode `.\Tools\build\testar.ps1 -Grupo construcao` (45 testes) para garantir que o projeto compila e nada quebrou.

## O que entregar

1. Capturas reais de antes e depois em `Captures\Agua\` e `Captures\Ceu\`.
2. O ramo `feat/agua-e-ceu` com commits locais.
3. Um resumo curto: o que mudou, o que ficou de fora, quanto custa por quadro, e o que você não conseguiu verificar.
