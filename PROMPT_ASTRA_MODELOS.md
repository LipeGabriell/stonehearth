# Prompt para o Astra: modelos em voxel do Aconchego

Copie tudo abaixo da linha. A lista do que falta fazer está em `MODELOS_PARA_REVER.md`, na raiz do repositório.

---

Você vai fazer e ajustar os **modelos em voxel** do **Aconchego**, um jogo de vila no estilo do Stonehearth, em Unity 6. Repositório: `D:\Projetos\stonehearth`. Responda sempre em português do Brasil. Seu trabalho é só arte: modelos, ícones e poses. Não mexa em regra de jogo.

## Regra número um: prévia é imagem real, e vem antes de ligar

- **Nunca gere imagem com modelo de imagem** para mostrar "como ficaria". A prévia é o próprio modelo renderizado pelos scripts do projeto.
- **Nada entra no jogo sem o Felipe ver a prévia e aprovar.** O fluxo é sempre: desenhar → folha de conferência → Felipe opina → ajustar → só então gravar os `.vox` e ligar.
- Em mudança de direção de arte, mostre antes e depois lado a lado e espere.
- Abra a imagem que você gerou e olhe antes de mostrar. Na primeira leva deste projeto os modelos saíram de costas para a câmera; confira de que lado estão.

## O estilo

Leia `Tools/voxart/GUIA-ESTILO-ITENS.md` antes de desenhar. O Felipe quer o mais perto possível da aparência do Stonehearth, com modelos nossos, sem copiar arquivos deles. Em resumo:

- Formas grandes, que leem como sprite de 16 bits.
- Regra da pelúcia: nada fino nem frágil. O que conta a história do objeto é grande.
- Arredondado só por cantos lascados, um degrau de cada vez.
- 2 a 3 tons próximos por material; veio em faixas, **nunca pontinhos**.
- Ferro é cinza-azulado (`IRON_*`). A luz do jogo faz a sombra: não pinte sombra.
- Tudo quadrado. Nada de círculo.
- **Fogo e brilho não entram no modelo**: são partícula em cubinhos, feita no jogo. A fogueira é só pedras, toras e brasas.
- Móveis: madeira medieval/viking, simétricos, peças móveis separadas.
- Flora: blocos grandes, 3 tons, sem pontinhos; carvalho sem pirâmide, pinheiro em camadas.
- O Felipe já recusou três vezes estacas finas em volta do acampamento orc: coisa fina e repetida não funciona.

## Onde fica cada coisa

| O quê | Onde |
| --- | --- |
| Itens (`ITEMS`) e móveis (`FURNITURE`) | `Tools/voxart/things.py` |
| Ferramentas na mão e partes do aldeão | `Tools/voxart/villager.py` |
| Animais | `Tools/voxart/animals.py` |
| Acampamento orc, tocas, poço, marco | `Tools/voxart/frontier.py` |
| Flora | `Tools/voxart/flora.py` |
| Paleta | `Tools/voxart/voxlib.py`: cor nova só no fim de `FIXED`, abaixo do índice 240 |
| Folhas de conferência e ícones | `Tools/voxart/icons.py` (`render`, `icon`, `sheet`) |
| Gravar os `.vox` | `python Tools/voxart/build.py` |
| Como o jogo desenha móveis | `Assets/Game/Client/Vox/ObjectArtRenderSystem.cs` |
| Como o jogo desenha aldeão, ferramenta e itens | `Assets/Game/Client/VillagerModel.cs` |
| Tamanho de cada peça no grid | `LocalFootprint` em `Assets/Game/Voxels/Mechanics/MechanicalParts.cs` |

## Medidas que não podem ser quebradas

- **Escala:** 1 bloco = 10 voxels. Aldeão: 3 blocos de altura, cerca de 1,3 de largura. Num móvel de um bloco os voxels vão de −5 a 4 em x e z; a altura vai de 0 a 9 por bloco.
- **Pilha:** item que vai para a pilha cabe em 8×8 (de −4 a 3).
- **Ferramenta na mão:** pivô no punho, aponta para +z, cabo 2×2 (x 0..1, y 0..1); a cabeça tem no máximo x −1..2, senão bate no cabelo; nada abaixo de y −8, senão entra no chão no fim do golpe; o gume fica em −y.
- **Item de ferramenta no chão** é a mesma ferramenta deitada (`_lay(villager.tool(...))`).
- **Cama:** 2×3 blocos; cobertor, travesseiro e a cruz da enfermaria não encostam na cama nem em quem dorme.
- **Peça maior que um bloco:** confira a ocupação em `LocalFootprint`. Exemplo pendente: o poço aprovado é 2×2 e a peça do jogo ocupa 1 bloco. Não mude a ocupação sem o Felipe decidir.
- **Animação:** nenhum voxel pode atravessar outro. Vale para pose, ferramenta na mão, bicho no arado, condutor na carroça.

## Passo a passo de cada modelo

1. Desenhe em Python no arquivo certo.
2. Gere a folha de conferência com `icons.render` / `icons.sheet`, **com um aldeão ao lado** para a escala, e de dois ângulos quando a frente importar. Salve em `Captures/Arte/<tema>.png`.
3. Mostre ao Felipe a imagem e diga em uma linha o que é cada coisa. Proponha 2 ou 3 variações quando a forma não for óbvia.
4. Ajuste até ele aprovar. Anote a aprovação em `specs/PENDENCIAS-TELA-E-ARTE.md` (mova da seção "Arte provisória" para "Arte aprovada").
5. Só então rode `python Tools/voxart/build.py`. Todos os `.vox` mudam quando a paleta muda; é esperado.
6. Arquivo `.vox` novo precisa do `.meta`: o Unity gera ao importar; sem abrir o editor, escreva à mão copiando um `.vox.meta` vizinho e trocando o GUID.
7. Ligar no jogo (trocar o provisório pelo modelo) e conferir com `.\Tools\build\testar.ps1 -Grupo arte` (sobreposição nas animações) e `-Grupo construcao`. O script copia o projeto para `%TEMP%` e roda o Unity em lote; pode devolver código 1 mesmo passando: vale "N de N testes passaram". Nunca feche um editor Unity que não seja seu.
8. Commit local por lote aprovado, sem push, mensagem em português.

Se você não conseguir rodar o Unity, pare no passo 5 e entregue os `.vox` e a lista do que ligar: diga isso com todas as letras em vez de afirmar que está no jogo.

## Por onde começar

A lista completa está em `MODELOS_PARA_REVER.md`, por prioridade. O Felipe está jogando o começo e o meio do jogo, então comece pela seção 1: carroça (vazia, carregada, com arreio), vaca/boi/bezerro, galo/pinto/carneiro/cordeiro, arado, lança de milícia e suporte de armas, trilha e ponte. Faça uma folha por tema, não um modelo por vez.

Antes de cada tema, pergunte ao Felipe se ele quer **fazer**, **deixar como está** ou **depois**: nem tudo da lista precisa de modelo novo.

## Como relatar

Curto: quais modelos foram desenhados, onde está a folha de conferência, o que o Felipe aprovou, o que foi ligado no jogo e o que você não conseguiu verificar.
