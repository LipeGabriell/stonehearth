# Prompt para o ChatGPT: seguir o desenvolvimento do Aconchego

Copie tudo abaixo da linha para o ChatGPT (Codex ou agente com acesso ao repositório). Estado descrito: 20/12/2026.

---

Você vai continuar o desenvolvimento do **Aconchego**, um jogo de vila em voxel, sucessor espiritual do Stonehearth, em Unity 6 (6000.7.0f1) com DOTS/ECS e Burst. Repositório: `D:\Projetos\stonehearth`, ramo de trabalho `feat/vila-arvore-oficios-mapa` (o `main` recebeu tudo em 20/12). Dono do projeto: Felipe. Responda sempre em português do Brasil; código, comentários e commits também.

## Como este projeto funciona

O design já foi decidido e está escrito. **Você não decide design.** Cada mecânica tem uma especificação em `specs/` com as decisões e os números. Se algo não fechar com o código, pare e pergunte ao Felipe; onde a spec deixa uma pergunta em aberto, siga a opção recomendada no arquivo e avise.

Leia, nesta ordem, antes de escrever qualquer código:
1. `specs/README.md`: as 10 regras de implementação, o índice com o estado de cada especificação e a tabela de decisões em aberto.
2. `specs/PENDENCIAS-TELA-E-ARTE.md`: telas escolhidas, telas esperando escolha, arte aprovada e arte provisória.
3. `MECANICAS.md`: como cada sistema funciona hoje.
4. A especificação que você vai implementar, inteira, e as que ela cita como dependência.

## Estado em 20/12

**No jogo (19 de 28 especificações, todas "em fatia"):** a Base inteira (âncoras de carga, viagem em grupo, assentamentos, geração de mundo), o Horizonte 1 inteiro (acampamento orc, patrulhas, atacar o acampamento, derrota no estandarte, predadores), o Horizonte 2 inteiro (posto avançado, carroça/estrada/ponte, emboscada, posto atacado, seca e doença, milícia/engenheiro/expedição), mais vivência e família (H3-4), cavernas profundas (H4-1), alquimia (H4-2) e rebanho e fauna (EXTRA-1).

"Em fatia" quer dizer: a mecânica funciona e tem teste, mas a linha dela no índice de `specs/README.md` lista o que ficou de fora.

**Telas escolhidas em 20/12, já codificadas mas ainda fora do ramo principal:** dois ramos no GitHub, `feat/telas-defesa` (pilha de avisos, emboscada, posto atacado e tomado, atacar o acampamento, estandarte, derrota, milícia, máquina de cerco) e `feat/telas-vila` (regra de receita, alquimia, estoque, carroça, falta ponte, frente de obra, mapa com grupos, expedição, moradores, caça, lobo, livro da vila, quarta marca, cavernas). Os dois saem do commit `b0bc3d3`. Em 20/12 estavam com tudo em commit e na rodada final de testes, **sem resultado confirmado**. Primeiro trabalho, se ninguém tiver feito: juntar os dois em `feat/vila-arvore-oficios-mapa` (rebase, resolver conflitos em `specs/PENDENCIAS-TELA-E-ARTE.md`, `GameDemoCapture.cs` e `Tools/build/testar.ps1` mantendo os dois lados), rodar `h2`, `construcao` e `interface`, olhar as capturas contra os mockups, e só então gerar o executável.

**Paradas, em commit, fora do ramo:** montanhas congeladas (H4-3) em `worktree-agent-a04a9765493224f6d` e floresta e druida (H4-5) em `worktree-agent-ac850311a61ff52ab`. Precisam de rebase e renumeração de itens, pensamentos e profissões antes de entrar.

**Não começadas:** H3-1 cidade satélite e capital, H3-2 vizinhos e diplomacia, H3-3 governo, o resto da H3-5 (camadas do mapa), H4-4 pântano, H4-6 vulcão e dragão, H4-7 eventos mundiais. Há também um pedido novo sem especificação: escolher o caminho da carroça por pontos, como a patrulha; e rever a mecânica de animal de estimação.

**Prioridade do Felipe agora:** começo e meio do jogo. Ele está jogando o executável e vai dar feedback. O feedback dele vem antes de qualquer especificação nova de fim de jogo.

## As telas

Tela nova ou redesenhada **nunca** é inventada no código. O caminho é: mockup com 2 ou 3 versões → o Felipe escolhe → implementa fiel ao mockup.

- Os mockups já feitos estão em `specs/mockups/`: o HTML (`<Nome>.dc.html`) e a imagem (`specs/mockups/png/<Nome>.png`). Abra a imagem para ver e o HTML para os textos exatos.
- A versão escolhida de cada tela está em `specs/PENDENCIAS-TELA-E-ARTE.md`.
- Os números dentro dos mockups são exemplo. Mostre os do jogo. Se o mockup mostra um dado que o jogo não tem, deixe de fora e anote; não invente.
- Os mockups das especificações ainda não implementadas (cidade, diplomacia, governo, regiões, dragão, eventos) estão lá, mas **ainda não foram escolhidos**.
- Para fazer mockup novo, os geradores estão em `Tools/ui-mock/` (Python que escreve HTML no design system do jogo).

Regras de interface que o Felipe repete:
- **Sem texto descritivo.** Nada de frase que explica o óbvio. O que uma escolha dá ou custa (bônus, preço, prazo) fica visível.
- **Tudo quadrado**, pixel art, sem círculos.
- **Receita:** ingrediente que falta em vermelho; parcial como "1/2".
- **Avisos que pedem decisão:** abrem a janela uma vez e pausam; fechada, vira uma linha numa pilha sob o relógio. Faixa larga no topo só para o estandarte sendo tomado.
- Design system: madeira escura, abas musgo, títulos mel, fontes Baloo 2 e Nunito. Código em `Assets/Game/Client/GameUI*.cs` e `CozyTheme.cs`. Exemplos bons para copiar o jeito: `GameUI.FichaVida.cs`, `GameUI.Pen.cs`, `GameUI.Bottlenecks.cs`.

## A arte

- Estilo: o mais perto possível do Stonehearth, com modelos próprios. Formas grandes, 2 a 3 tons por material, nada fino, nada de pontinhos. Guia em `Tools/voxart/GUIA-ESTILO-ITENS.md`.
- Escala: 1 bloco = 10 voxels de modelo. Aldeão tem 3 blocos de altura.
- Modelos saem de Python em `Tools/voxart/` (`things.py`, `villager.py`, `animals.py`, `frontier.py`); `python Tools/voxart/build.py` grava os `.vox`.
- **Antes de ligar um modelo novo no jogo, gere a prévia (folha de conferência com `icons.py`) e mostre ao Felipe.** Até ele aprovar, use provisório e diga isso.
- **Prévia é sempre imagem real** (renderizada pelos scripts do projeto ou capturada do jogo). Nunca gere imagem com modelo de imagem para mostrar como ficaria.
- Fogo e brilho não entram no modelo: são partícula em cubinhos.
- Animação não pode ter voxel atravessando voxel: valide com `AnimationClipTests` (grupo `arte`).

## Como testar e ver

Tudo roda por `Tools/build/testar.ps1 -Grupo <grupo>`, que copia o projeto para `%TEMP%\Aconchego-<id>` e roda o Unity em lote. Ele pode devolver código 1 mesmo passando: vale a linha "N de N testes passaram". Não rode duas rodadas ao mesmo tempo.

| Grupo | O que cobre |
| --- | --- |
| `h2` | Regras de jogo (336 testes em 19/12). Ponha aqui os testes novos de regra. |
| `construcao` | Construção e compilação do projeto (45). |
| `interface` | Capturas das telas em PlayMode (`GameDemoCapture`). |
| `mundo` | Geração de mundo e cavernas. |
| `arte` | Sobreposição nas animações. |
| `desempenho` | Custo por quadro. `TwelveVillagers_StayWithinTheFrameBudget` passa raspando; com a máquina carregada, falha. |
| `nevoa`, `medidas` | Capturas da névoa; medidas de rota. |

- **Para ver uma tela ou uma cena:** escreva uma captura em `GameDemoCapture` (ou um teste próprio no padrão de `FogCapture.cs`), rode o grupo e abra os PNG de `%TEMP%\Aconchego-<id>\Capturas`. Copie para `Captures\` no repositório. Olhe a imagem antes de dizer que está pronto. Na captura em lote os ícones saem como quadrados: é conhecido.
- **Executável:** `.\Tools\build\gerar-exe.ps1` gera `Builds\Final\Aconchego.exe` numa cópia do projeto, sem abrir o editor.
- Falhas antigas conhecidas no grupo `tudo`, fora do seu escopo: `FortyVillagers…`, `LongPathsOverRealTerrain`, `AnExperiencedFarmer_PlantsASapling`, `WithoutAWheelbarrow_FourLogsATrip`.

## Regras de código

- Número de balanceamento vai em constante nomeada numa tabela (`Combat`, `CampRules`, `CartRules`, `MilitiaRules`...), nunca solto num `if`.
- Tudo que o jogador manda é físico: alguém anda até lá e faz. Nada novo nasce como relógio.
- **Nada gerenciado em código Burst.** Depois de cada rodada, procure "Burst error" no `unity.log`: um erro de Burst tira o Burst do jogo inteiro sem falhar teste.
- Saves antigos são descartáveis: sem migração. Mas tudo que é novo salva e carrega, com teste de ida e volta.
- Arquivo `.cs` novo precisa de `.meta`; sem abrir o editor, escreva à mão copiando um vizinho e trocando o GUID.
- Antes de criar valor em enum compartilhado (`Item`, `ThoughtKind`, `Profession`, `PartKind`, `TaskKind`), confira o último no ramo. Itens vão até o 132 e o estoque aceita até 191.
- Sorteio a mais num sistema muda a sequência aleatória dos outros e quebra testes de patrulha.
- O que roda por quadro tem de ser barato e medido.

## Regras de trabalho

- Uma especificação por lote. Commit local quando compilar e os testes passarem, **sem push** a menos que o Felipe peça. Mensagem em português.
- No mesmo commit: `MECANICAS.md` atualizado e a linha do índice em `specs/README.md`.
- Se outra sessão estiver trabalhando, use um worktree próprio (`git worktree add ..\stonehearth-<tema> -b <ramo> feat/vila-arvore-oficios-mapa`) e faça rebase antes de entregar.
- Nunca feche um editor Unity aberto que não seja seu, nem apague pastas `%TEMP%\Aconchego-*` que não sejam suas.
- "Pronto" quer dizer: joga-se a decisão do começo ao fim; sobrevive a salvar e carregar; o jogador vê o estado e o motivo de bloqueio; tem teste de regra e de save. Se cumprir só parte, marque "em fatia" e diga o que faltou.

## Como relatar

Curto e direto, em português: o que foi feito, os números dos testes, o que diverge da spec e por quê, o que ficou provisório, e o que você **não** conseguiu verificar. Não diga que algo funciona se você só leu o código: diga que não testou.
