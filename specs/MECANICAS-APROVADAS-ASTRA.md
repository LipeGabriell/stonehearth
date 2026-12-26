# Aconchego — decisões de mecânica das revisões com Felipe

Registro de direção, não relatório de implementação. Conferir a main atual antes de alterar sistemas. Os arquivos de arte citados ficam na raiz D:/Projetos/stonehearth, inclusive prévias locais fora do Git. Usar em conjunto com MODELOS_PARA_REVER.md, specs/CLAS-ORCS-direcao.md e REFERENCIAS_TELAS_PARA_ASTRA.md. As escolhas mais recentes abaixo substituem as versões antigas de Ofícios e Zonas.

## 1. Ofícios e fabricação — aprovado

- Cinco níveis para todos os ofícios, inclusive militares. Aprendiz, Praticante, Experiente, Especialista e Mestre. Cada nível traz benefícios próprios. Manter a experiência por ofício ao trocar. Revisar requisitos das promoções, receitas e testes que dependiam de três níveis. Preservar desbloqueios e progresso dos saves existentes.
- Um mestre pode ensinar um aprendiz enquanto trabalham juntos. O aprendiz progride mais rápido. Preservar a possibilidade de preparar sucessores. Não foi definido multiplicador nem regra de perda de conhecimento.
- Separar material da qualidade. Uma espada de ferro pode ser épica. A qualidade depende de quem efetivamente produziu a peça. Guardar autoria e nível de fabricação da peça, inclusive depois da morte do artesão. Prever assinatura do mestre em peças épicas. Lendárias vêm do mundo e não entram no sorteio de fabricação.
- Cada pedido aceita Automático ou um artesão específico. Automático usa um profissional disponível e apto. A escolha manual reserva o pedido para o escolhido. Exibir chances por artesão, materiais faltantes em vermelho e quantidades parciais como 1/2. Não substituir silenciosamente o escolhido. Definir como tratar indisponibilidade permanente.
- Efeitos por ofício sugeridos para detalhar — ferreiro, carpinteiro, tecelão e curtidor melhoram respectivos equipamentos, alquimista melhora poções e cozinheiro melhora refeições. Preservar as regras existentes de móveis até conciliar obra-prima e o título Artesão dedicado.

### Números para testar, sem balanceamento final

| Nível | XP acumulado | Comum | Incomum | Rara | Épica |
|---|---:|---:|---:|---:|---:|
| Aprendiz | 0 | 95% | 5% | 0% | 0% |
| Praticante | 200 | 80% | 18% | 2% | 0% |
| Experiente | 600 | 60% | 30% | 9% | 1% |
| Especialista | 1500 | 40% | 35% | 22% | 3% |
| Mestre | 3500 | 20% | 40% | 32% | 8% |

Calibrar pela frequência de ações. Atributos de espadas, modificadores, restrições por material e receitas por nível nas pranchas são exemplos. Não transformar uma porcentagem ilustrativa em regra definitiva.

## 2. Equipamentos e interface — fluxo aprovado

- Arma, mão livre, cabeça, corpo, acessório e ferramenta. Ficha com equipamentos ao redor do aldeão, lista compatível embaixo, comparação à direita com autoria, material, qualidade, ganhos e perdas. Selecionar só mostra a prévia. Equipar confirma. Uma lendária por aldeão. Preservar identidade de cada item na troca, no estoque e no save.
- Barra B com estandartes e ícones pixel art. Ofícios abre um estandarte único com profissões de produção. Mostrar contagem, apagar indisponíveis. Ao escolher, abrir só aquela oficina. Receitas à esquerda, pedido no centro e fila à direita. Troca de profissão na árvore dentro da ficha. Cidade e Moradores aprovados com painel lateral 4B do prefeito, trabalhos individuais e coletivos, doentes e famílias.
- Referências em Captures/Arte — barra-B.png, menu-pano.png, equip-ab-B.png, equip-ab-D.png, hud-oficios-1.png a hud-oficios-4.png, oficios-2.png e oficios-3.png, vila-ui-0.png a vila-ui-8.png exceto vila-ui-3.png. A aprovação visual não define novas regras para os dados simulados.

## 3. Animais e construção — decisões

- Zonas volta a incluir Pasto e Galinheiro. Pasto escolhe Ovelhas ou Gado (vacas, bois e bezerros), com ícone e capacidade atualizados pela seleção. Usar as regras de capacidade de HerdRules. Preservar as demais espécies já suportadas pelos Horizontes. Cercas e portões em Colocar, Shift para retângulo. Manter as opções de Zonas abrindo para cima. Referências menus-perto-8.png, menus-perto-10.png e menus-perto-9.png.
- Variações de pelagem de gado aleatórias para fundadores. Bezerro herda dos pais, metade de chance para cada um se diferentes. Verificar o que já existe e preservar a pelagem ao crescer e recarregar.
- Manter construção livre das pontes. Personalização de tecidos aprovada, tear mostra a cor do produto. Fogueira orc apagada e sem fumaça de dia. Itens de ruína seguem os três temas somente quando encontrados, sem tematizar peças fabricadas na vila. Preservar a exclusão do santuário e checar dependências de progressão antes de alterar marcos. Pavimentação manual da trilha ainda em estudo.

## 4. Direção aprovada para detalhar, sem fechar regras por conta própria

- Clãs, patentes, classes, progressão por notoriedade, equivalência de dificuldade entre chefe orc e golem, sete senhores e recompensas únicas estão em [Clãs orcs](CLAS-ORCS-direcao.md). Usar a revisão posterior de feiticeiro rúnico e mestre de feras. As sete peças lendárias dos senhores são distintas das cinco relíquias das ruínas.
- As peças lendárias têm um único destino por vez. Guardadas não dão benefício. Podem ser equipadas ou instaladas conforme a peça, ou expostas. Detalhar persistência, recuperação, compatibilidade, efeitos e bônus coletivo antes de fechar esse lote.
- As novas pranchas de Defesa, Vizinhos e Diário ainda estão em revisão. Não integrar propostas visuais pendentes.

## Verificação sugerida

Conferir saves antigos, troca de ofício, progressão militar e civil, produção concorrente, autoria ao transferir e recarregar, ausência de duplicação de itens e preservação dos filtros por oficina. Atualizar MECANICAS.md conforme o que efetivamente entrar no jogo.
