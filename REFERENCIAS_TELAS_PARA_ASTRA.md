# Telas do Aconchego: o que o Felipe decidiu, por tela e por data

Montado em 22/12/2026 a partir de três fontes: os comentários do artefato de telas (lidos ao vivo), as notas de escolha guardadas pelo Claude, e as mensagens do Felipe nas conversas com o Claude de 11 a 22/12. Onde uma decisão dita em conversa muda o que a prancha mostra, vale a conversa.

Legenda: **confirmado** = ele escolheu ou aprovou. **com mudança** = aprovou pedindo alteração. **aberto** = sem decisão.

## 0. Ofícios, produção e troca de profissão: definição nova (substitui "Ofícios A" de 13/12)

Ditada pelo Felipe ao Astra e registrada aqui em 22/12/2026. **Confirmado.** As telas ainda não estão implementadas no jogo.

**Caminho até a tela**
1. Barra inferior → **Ofícios** (ícone: serrote).
2. Abre a **lista dos ofícios de produção**. Os indisponíveis aparecem **apagados**.
3. **Selecionar um ofício abre somente a oficina dele** (não abre todos juntos).

**Tela da oficina, tudo junto numa tela só** — aprovada: `D:\Projetos\stonehearth\Captures\Arte\oficios-0.png`
- **Esquerda:** as receitas, em ícones.
- **Centro:** a receita escolhida e o pedido.
- **Direita:** a fila.

**Por pedido,** o jogador escolhe quem faz: modo **Automático** ou um **artesão específico**. Aprovado.

**Troca de profissão:** pela **árvore de ofícios na ficha do aldeão** — aprovadas: `D:\Projetos\stonehearth\Captures\Arte\oficios-2.png` e `D:\Projetos\stonehearth\Captures\Arte\oficios-3.png`.

**Continuam valendo junto com isto**
- Regra de receita (20/12): ingrediente que falta em vermelho; parcial como "1/2"; vale para toda receita.
- "Todo móvel precisa de carpinteiro. Não vai ter nível sem carpinteiro." (18/12)
- Dependência entre ofícios e qualidade do item pelo nível de quem faz (12/12).
- Ícone do menu Ofícios: a serra do carpinteiro (13/12).

**Histórico, só para contexto (não seguir):** em 13/12 ele tinha escolhido "Ofícios A (abas Receitas e Pedidos, grade e cartão)" no artefato, pranchas `Oficios-A/B/C`. Está substituído pelo que está acima.

## 1. Regras gerais (valem para toda tela)

| Regra | Quando | Fonte |
| --- | --- | --- |
| Interface o mais perto possível do Stonehearth, com arte própria; se precisar, um design system. "100% o Stonehearth mais as coisas minhas" | 11 e 12/12 | conversa |
| Tudo quadrado, pixel art, sem círculos; partículas em cubinhos | 12/12 | conversa |
| Telas novas ou refeitas: primeiro mockup com versões para ele escolher, não direto no código | 13/12 | conversa |
| Telas estavam "poluídas: muito texto solto e nenhuma divisão clara entre um tópico e outro"; quer hierarquia, seções, ícone no lugar de rótulo longo | 12/12 | conversa |
| Sem texto descritivo. "Não curto isso de ser descritivo, pode remover" (sobre um quadro explicativo). Traço e atributo só com o nome; explicação no tooltip. O que uma escolha dá ou custa fica visível | 13 e 20/12 | conversa e comentário |
| Receita: mostrar os ingredientes "bem fácil"; em vermelho o que falta, "1/2" quando parcial; "vale pra tudo que for receita" | 20/12 13:36 | comentário em `Alquimia-B` |
| Avisos: "já tem várias dessas faixas usadas em vários contextos, pode confundir". Solução aprovada: uma pilha só sob o relógio; cada linha reabre a janela | 20/12 | comentários em `Emboscada-A`, `Emboscada-B`, `Avisos-A` |
| Sem scroll grande em ficha; usar a tela e grade em vez de lista comprida (dito sobre "quem vai fundar a vila" e sobre a ficha) | 13/12 | conversa |
| Balão de marcação no mundo como no Stonehearth (árvore marcada para corte, minério marcado); sem balão em objetos | 13/12 | conversa |

## 2. Escolhas por tela

### De 13/12 (página do artefato com o mesmo nome; pranchas `<Tela>-A/B/C`)

| Tela | Decisão | Mudança dita em conversa |
| --- | --- | --- |
| Ficha do aldeão | **B2, "Tudo à vista, revista"** (`FichaB2`) | Depois virou **Ficha C** em 19/12 (abaixo) |
| Zonas | **A** (faixa de zonas, opções da escolhida) | **Abre para cima, em cascata a partir da barra**: clicou em Campo, as culturas aparecem acima, não embaixo. Cerca, pasto e galinheiro **não são zona**: cerca é objeto que se coloca (com Shift para fazer retângulo); a zona fica dentro do cercado |
| Construir | **B** (abas na lateral, lista e cartão de pergaminho) | |
| Colocar | **A** (categorias ao lado, cartões com custo). A C também agradou | |
| Colher | Versão limpa | Sem a moldura verde nos ícones |
| Ofícios | ~~A (abas Receitas e Pedidos, grade e cartão)~~ **substituída em 22/12** | Vale a seção 0: barra → Ofícios (serrote) → lista dos ofícios de produção, indisponíveis apagados → o escolhido abre só a oficina dele; tela única com receitas em ícones à esquerda, receita e pedido no centro, fila à direita (`Captures/Arte/oficios-0.png`); por pedido, Automático ou artesão específico; troca de profissão pela árvore na ficha (`oficios-2.png`, `oficios-3.png`) |
| Defesa | **A** (faixa de ordens, perigo embaixo) | Catapulta: clicar nela, "escolher alvo", marcar uma área no chão (18/12) |
| Vizinhos | **A** | Quer também **um mapa como a C** (cidades na direção em que ficam). Ideia de jogo: começar sem conhecer nenhuma cidade; o contato vem com o crescimento |
| Diário | **C** (um cartão por dia, com resumo). "Adorei." | |
| Moradores | **A** (abas Lista e Trabalhos, matriz editável). "Exatamente o que eu queria." | |

### De 19/12

| Tela | Decisão |
| --- | --- |
| Ficha com vida, família e doença | **C**: duas abas, "Agora" (a B2 com a faixa de doença) e "Vida" (traços, marcas, árvore da família, amigos, o que viveu) |
| Postos avançados | **B** (três cartões em cima, ficha do escolhido embaixo) |
| Fundar posto | **A** (uma janela: grupo e carga lado a lado) |
| Tempo e seca | **C** (canto discreto sob o relógio). "curti mto". A faixa de aviso no topo ficou sem confirmação |
| Acampamento orc | **A** (ficha ao lado do acampamento) |
| Onde fica a vila | **A** (terras da vila com contorno; fora, escurecido). Texto no jogo: "terras da vila", não "berço" |
| O que está travando | **B** (aba da Cidade, por lugar) |
| Cercado | **A** (janela com cada animal à vista) |

### De 20/12, mecânicas que já estão no jogo

| Tela | Decisão | Observação dele |
| --- | --- | --- |
| Atacar o acampamento | **A** (uma janela: quem vai e o objetivo) | |
| Grupo fora | **A** (ficha ao lado do acampamento) | |
| Estandarte sendo tomado | **B** (medidor sobre o estandarte, atalho sob o relógio) | |
| Estandarte com os orcs | **A** (contador sob o relógio) | |
| Derrota | **A** (janela com os números da vila e os saves) | |
| Posto atacado | Gostou de **A e de B** e do posto tomado | Vale a regra dos avisos: janela (B) + linha na pilha |
| Emboscada | **B** (janela que pausa) | "precisaria ter um lugar pra abrir isso de novo, bem visível, sem poluir" → pilha de avisos |
| Avisos | **A** (pilha sob o relógio). "gostei" | Sem o quadro explicativo |
| Falta ponte; Frente de obra | Aprovadas ("show") | |
| Caminho da carroça por pontos | Aprovada ("curti") | Ideia dele: pôr pontos como na patrulha; mostrar "precisa construir ponte" ou "caminho obstruído" e onde. Mecânica nova, sem especificação |
| Carroça | **A e B juntas** (ficha ao clicar + aba Transporte) | Confirmado em conversa ("pode seguir") |
| Expedição | **B** (no próprio mapa) | Confirmado em conversa; as duas tinham levado "show" |
| Mapa com grupos e trecho conhecido | Aprovado ("show") | |
| Milícia | **B** (janela por pessoa, a marca é uma chave) | |
| Máquina de cerco | Montagem e pronta: aprovadas | |
| Alquimia | **B** (um cartão por poção) | Origem da regra de receita |
| Luz das cavernas; porta da ruína | Aprovadas | Na porta: "n entendi tbm mas é isso" |
| Zona de caça; lobo de guarda | Aprovadas | "rever a mecânica de pet… aquele 'pegar coelho de estimação' tava bem tosco" |
| Moradores: doentes; por família | Aprovadas ("mto top") | |
| Quarta marca; livro da vila; aba Estoque | Aprovadas | |

### De 20/12 (13:58 a 14:03), mecânicas de H3 e H4

| Tela | Decisão | Observação dele |
| --- | --- | --- |
| `Governo-A` | **confirmado** ("top") | |
| `Caminhos-A` | **com mudança** ("top"), e dúvida de design | "talvez não ter vários… algo mais pesado na escolha, se escolher um bloquear outro… talvez mais opções? ou mais gamechanger? não sei" |
| `Vizinho-B` | **com mudança** ("esse") | Ao clicar em "mandar tratado", **escolher quem vai, em ordem dos melhores para os piores** |
| `Proposta-A`, `Guerra-A` | **confirmado** | |
| `Ficha-Calor-A`, `Frio-A`, `Bruxa-A`, `Raiz-A`, `Espirito-A` | **confirmado** | |
| `Druida-A`, `Mago-A`, `Dragao-A`, `Mapa-Ameacas-A` | **confirmado** | |
| `Evento-A` | **com mudança** | Gosta da linha na pilha de avisos. Reprovou os nomes: "nomes péssimos" nas fases (sinais / a queda / o que fica) e "nome ruim" em "Já mudou", "Vai acontecer", "Dá para fazer" |

### Abertos, sem nenhuma decisão
`Carta-A`, `Cidade-A`, `Cidade-B`, `Lote-A`, `Capital-A`; a faixa de aviso da seca no topo.

## 3. Decisões de tela que só existem em conversa (não há prancha)

- **Menu inicial** (13/12): Continuar (último save) → Jogar (4 slots lado a lado; vazio tem um "+" no meio; cheio abre clicando na imagem ou num "jogar") → Configurações (qualidade, som). Novo mundo: dificuldade e background, depois a tela de escolher as pessoas, em telas separadas. A capa do slot é um print da última vez que salvou, sem interface.
- **Quem vai fundar a vila** (13/12): sem scroll; usar a tela inteira, em grade.
- **Semente** (13/12): tem de dar para digitar.
- **Escolha do lugar** (11/12): entra como câmera livre com a bandeira na mão; painel da região com Fauna e Minérios de 0 a 5; animais e minérios não aparecem antes de fincar.
- **Armazenamentos** (13/12): clicar em baú, cofre ou área de estoque e ver o que tem dentro.
- **Seleção em grupo** (12/12): selecionar vários aldeões, uma telinha do grupo, mandar ir a um lugar, e grupos fixos.
- **Wiki de receitas** (12/12): árvore visual por item, com os naturais à parte e os itens em básico, médio e avançado.
- **Ícones** (13/12): Defesa é escudo (versão A); Ofícios é a serra do carpinteiro; humor muda de cara conforme o valor; Colher A; Colocar B, com a cadeira em outro ângulo; comida é o pernil; "Pedidos" como uma casa em contorno de planta. Aprovados: sol, lua, nuvem, chuva, tempestade, raio, presente, mapa, bússola, camadas, pincel, planta, muda, árvore, vela, coroa, porta, janela, bloco, cerca, trigo, esperando, vida, metas, fogueira, torre. Reprovados ou a refazer: neve, dado (pode ser de frente), folha, gota, parede, telhado, estrada, forno, barraca, cofre, combate, coelho, galinha, ovelha, madeira, mão, cortar árvores, escavar. O ícone de aldeão segue o aldeão do jogo, com a cabeça menor e os braços mais junto do corpo.

## 4. Onde está cada referência

- Artefato com as pranchas e os comentários: https://claude.ai/artifact/GAPfxJ5KCts1w4gU1vXnLD
- Pranchas de 19 e 20/12: `D:\Projetos\stonehearth\specs\mockups\<Nome>.dc.html` e `...\specs\mockups\png\<Nome>.png`
- Pranchas de 13/12 (Zonas, Construir, Colocar, Colher, Ofícios, Defesa, Vizinhos, Diário, Moradores, Ficha), fora do repo: `C:\Users\felip\AppData\Local\Temp\claude\s\873264352988\scratchpad\ui-mock\root\project\` (HTML) e `...\ui-mock\prev\` (PNG). Pasta temporária: copiar antes de depender dela.
- Geradores: `...\scratchpad\ui-mock\lib.py`, `s1_zonas.py` a `s20_h4.py`, `gen.py` (ficha); no repo só `D:\Projetos\stonehearth\Tools\ui-mock\s14` a `s20`.
- Design system: https://claude.ai/artifact/NXo4Y3wA8VyVGvVD3F9s95 e `D:\Projetos\stonehearth\Assets\Game\Client\CozyTheme.cs`
- Wiki de receitas: https://claude.ai/artifact/QNhZGb6h4zCXUzPgaYiAvN e `D:\Projetos\stonehearth\reports\receitas\`
- Capturas do jogo: `D:\Projetos\stonehearth\Captures\` (`Ficha`, `Posto`, `Rebanho`, `Telas`, `Acampamento`, `Defesa`, `H1`, `H2`, `ui-review`)
- Notas de escolha do Claude: `C:\Users\felip\.claude-conta2\projects\D--Projetos-stonehearth\memory\ui-versions-chosen.md`
- Índice de pendências: `D:\Projetos\stonehearth\specs\PENDENCIAS-TELA-E-ARTE.md`
