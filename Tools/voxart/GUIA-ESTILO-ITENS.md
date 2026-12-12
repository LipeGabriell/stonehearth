# Guia de estilo dos itens

Como fazer itens, móveis e ferramentas em voxel com a cara do Stonehearth. Estudado no guia oficial de modelagem do Stonehearth (SHModelingGuide.pdf, do guia de modding) e nos ícones da wiki do Stonehearth (Fandom). Seguimos os princípios, mas cada modelo é desenhado por nós.

## 1. Densidade de sprite 16-bit
- A peça pronta tem que ler como um sprite de RPG de 16 bits: poucos voxels e formas grandes.
- Tamanhos de referência (1 bloco = 10 voxels):
  - recurso ou comida no chão: até 8 de largura (cabe 4 por célula da pilha);
  - ferramenta: uns 16 de comprimento;
  - móvel: o tamanho do seu bloco.
- Mais voxels não é mais bonito: o que não muda a silhueta é pintado, não esculpido.

## 2. Regra da pelúcia
- Simples, atarracado e fofo. Nada fino e frágil.
- Cabo de 2×2 e lâmina com 2 de espessura.
- Nada de peça que sai do corpo presa por uma face só.

## 3. Hierarquia da silhueta
- O que conta a história é grande.
  - Ferramenta: cabeça maior que o cabo.
  - Baú: a tampa abaulada e as cintas mandam; o corpo é só apoio.
  - Machado: a lâmina abre em cunha até o gume.
- Uma fileira de voxels a mais muda muito a silhueta. Só acrescente onde ela precisa.

## 4. Arredondado sugerido
- Não existe círculo. Comece com um bloco e lasque os cantos uma vez (um degrau).
- Abóbadas (tampa, pão) sobem em degraus de um voxel para dentro.
- Mais que um ou dois degraus vira farelo.

## 5. Cor por material
- Use 2 ou 3 tons próximos por material:
  - a base;
  - um tom mais claro em faixas e bordas de cima (desgaste);
  - um mais escuro no pé.
  - Quem faz a sombra é a luz do jogo, não a pintura.
- **Madeira:** tábuas e veio em faixas largas (2 a 3 voxels) de dois tons, nunca em pontinhos. O cabo tem uma faixa mais clara ao longo do comprimento. O corte é claro, com anéis quadrados.
- **Metal:** cinza-azulado (`IRON_*`), nunca cinza neutro puro. O gume ou aresta é o tom mais claro.
- **Paleta:** poeirenta e natural. Cor forte só no ponto de foco (cinta de couro avermelhada, empunhadura do arco). Preto quase nunca.
- **A maior parte do modelo é uma cor sólida.** Detalhe pintado é pouco e de valor próximo.

## 6. Ferramenta na mão (`villager.tool`)
- O pivô fica no punho e a ferramenta aponta para +z. O cabo de 2×2 passa pela luva.
- A cabeça fica em +y. No fim do golpe o tronco inclina 12° e a ferramenta aponta para a frente e para baixo, então o que estiver em −y desce até o chão.
- A cabeça tem no máximo 4 voxels em x, de −1 a 2, para passar ao lado do cabelo no golpe. A enxada vai de 0 a 4, para fora da aba do chapéu do fazendeiro.
- Rode `python Tools/voxart/swing_check.py`: ele simula o golpe inteiro e mostra o ponto mais baixo de cada ferramenta, que precisa ficar acima de 0,5.
- No chão, o item é a mesma ferramenta deitada de lado. No ícone ela fica de pé, com a cabeça virada para a esquerda.

## 7. Ícones (`icons.py`)
- Ferramentas e armas ficam de pé: cabo para baixo, cabeça para cima, um pouco inclinadas (uns 18°).
- O resto aparece na vista 3/4 de sempre, de frente e da direita, um pouco de cima.
- A luz vem do alto à esquerda.
- Há um contorno escuro e translúcido, o fundo é transparente e a imagem é quadrada.

## 8. Conferir
- `python Tools/voxart/build.py` grava os `.vox`.
- `python Tools/voxart/icons.py PASTA` gera os ícones.
- AnimationClipTests (ClipProbe) confere que nada atravessa nada nas poses e nos itens na mão.

## 9. O aldeão (`villager.py`)
- **Proporções de hearthling:** cerca de 2,8 blocos com o cabelo. A cabeça com cabelo é perto da metade da altura, e as mãos são grandes, na altura do quadril. O corpo e os pés são pequenos, sem braços nem pernas.
- **Cabeça:** 13 voxels de largura (o rosto), 11 de altura e 12 de profundidade, com as arestas lascadas uma vez. Os olhos são grandes e ficam baixos no rosto.
- **Cabelo:** volume de 2 voxels nas laterais e topo em domo de degraus. A franja é de mechas grossas de tamanhos diferentes. O topo é um tom mais claro e as pontas das mechas um tom mais escuro.
- **Roupa em camadas na silhueta:**
  - a barra da túnica é 1 voxel mais larga que a calça curta;
  - o cinto e a fivela saltam para fora;
  - a gola e as ombreiras são mais claras e salientes;
  - avental, jardineira e colete vão por cima.
- **Equipamento por encaixe (`VillagerModel.Gear`):**
  - **Cabeça:** elmo no lugar do chapéu, e o cabelo não aparece.
  - **Corpo:** o colete é um tronco próprio.
  - **Mão principal:** ferramenta ou arma.
  - **Mão secundária:** escudo, com `tool_` no nome, porque a mão segura.
  - **Costas:** aljava.
  - **Pés.**
  - **Duas mãos:** o arco tem pose de mira própria.
- Cada peça nova tem que passar no AnimationClipTests. O cenário do teste já tem guarda, cavaleiro de elmo e colete, e arqueiro.
