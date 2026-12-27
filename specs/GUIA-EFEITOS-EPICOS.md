# Guia: deixar os efeitos do jogo no padrão das magias aprovadas

Para quem desenha os efeitos (GPT ou Claude). Pedido do Felipe em 27/12: "falta ser mais épico, mais UAU", e ele sente isso no jogo inteiro. Ordem dele: primeiro o resto do lote 3, depois isto.

## 1. O padrão que ele aprovou

Assista antes de desenhar. Tudo em `D:\Projetos\stonehearth\Captures\Arte`.

| Vídeo | O que copiar dele |
| --- | --- |
| `voo-da-fenix.mp4`, `voo-da-fenix-jogo.mp4` | A luz. "mto gostoso de ver esses tons de cor.. tanto do chão quanto da escuridão e das coisas, principalmente do fogo emitindo luz" |
| `rituais-todos.mp4`, `brasas-novas.mp4` | As camadas, o impacto e a reação do alvo |
| `fim-das-magias.mp4` | Como cada efeito acaba |
| `rubro-queda.mp4` | O peso de uma criatura grande |

Recusado, não repetir: partícula solta acompanhando um gesto (`magia-*.mp4`, `ps-*.mp4`), efeito "simples", "duro" ou "bobo", brilho verde para tudo que é natureza.

## 2. A luz

A receita com números é `fenix-magia\ILUMINACAO.md`. O essencial:

- Todo fogo, magma e magia é uma **fonte de luz**: pinta o chão, as árvores e as pessoas em volta, e a cor some com a distância.
- Fogo entre `ff6a1e` e `ffb050`. Cura e bênção `ffd067`. Gelo, corrupção, raio e poção têm cor própria, nunca a do fogo.
- Os cubos do efeito brilham por si (cor × 1,3 a 1,9). O brilho em volta é curto, e o amarelo não estoura em branco.
- No efeito mais forte, a luz do mundo cai um pouco (66% a 82%) para ele mandar na cena.
- **Mostre de noite e de dia.** O dia do jogo continua claro, então de dia o efeito precisa funcionar pela forma, pela fumaça e pelo movimento.

## 3. As seis partes de um efeito

Todo efeito grande tem estas partes, nesta ordem. Os tempos são os das magias aprovadas.

1. **Sinal** (0,3 a 1,5 s): algo muda antes. Brasas correm para um ponto, o chão racha, o ar junta poeira.
2. **Ação**: o corpo se move com peso, e o efeito nasce de um lugar certo dele (boca, mão, cajado, pata).
3. **Impacto** (um instante): um clarão curto, uma onda de cubos que cresce e afina, pedaços do chão que saltam, câmera que treme de leve.
4. **Reação**: quem levou é empurrado, cai, se cobre ou pega fogo. Grama deita, folha voa, água respinga.
5. **Marca**: chão em brasa, gelo, cinza, rachadura, poça. Dura alguns segundos.
6. **Fim** (0,7 a 2,8 s): esfria, racha, seca ou se desfaz em ordem. Nunca some de uma vez.

Use pelo menos três camadas de tamanhos diferentes: formas grandes que leem de longe, cubos médios em movimento e poucas faíscas pequenas.

## 4. Três tamanhos, para o jogo não virar só clarão

| Tamanho | Quando | Partes | Luzes | Partículas |
| --- | --- | --- | ---: | ---: |
| **Grande** | Chefe, dragão, evento, magia de nível 4 ou mais | As seis | até 4 | até 1 500 |
| **Médio** | Golpe forte, magia comum, incêndio, poção | Sinal, impacto, reação e fim | 1 ou 2 | até 300 |
| **Pequeno** | Golpe comum, trabalho, fogueira, lampião | Impacto ou movimento contínuo | 0 ou 1 | até 40 |

A vila chega a 100 aldeões. Um golpe comum acontece o tempo todo, então ele melhora pela forma e pelo peso, não pela quantidade.

**Teto da tela inteira:** 4 luzes de magia e 4 000 partículas ao mesmo tempo.

## 5. O que falta refazer

Em ordem. O que já foi aprovado não entra: as 20 magias, o rugido, o sopro, a queda e o golpe de asas do Rubro.

**Grandes**
1. **Rubro, magma da Fúria.** O `rubro-v2-3.mp4` ainda não teve resposta e é anterior a este padrão. Refaça: o chão incha e racha em três lugares, o magma sobe em coluna, espirra e escorre, e a marca esfria até virar pedra.
2. **Erupção do vulcão.** Hoje quase não aparece: coluna de fumaça vista de longe, bocas que abrem, bombas de lava, cinza no chão e nos telhados, céu escurecido.
3. **Meteoros.** Rastro, clarão na queda, onda no chão, cratera fumegando com brilho do ferro-do-céu.
4. **Dragão errante cruzando o céu**, e a luta no ar com o Rubro.
5. **Troll:** pedrada e avisos. **Sentinela de pedra:** esmagar, onda de choque, armadura quebrando até o coração. Poder por tema: gelo no chão, raízes, escudos dourados.
6. **Grande guardião:** terremoto, raízes e Fúria Ancestral.
7. **Surto do pântano e morte do coração corrompido:** a mancha que pulsa, a neblina, o coração que se abre e a terra que volta.
8. **Chefe orc e senhores da guerra:** entrada em cena, golpe forte e queda.

**Médios**
9. **Combate:** golpe forte, bloqueio no escudo, flecha que acerta, esquiva com poeira, queda e socorro.
10. **Balista, catapulta e pote incendiário:** disparo, voo e impacto.
11. **Alquimia:** beber e jogar cada poção, com cor e forma próprias, e o alquimista na bancada.
12. **Incêndio:** casa, lavoura e floresta queimando, e como apaga.
13. **Elementais de fogo e de gelo:** nascer, golpear e se desfazer. **Nevasca, raio de tempestade e vento.**
14. **Transformação do druida:** já aprovada em `ps-formas.mp4`. Só confira a luz.
15. **Momentos da vila:** subir de título, melhorar a fogueira, casamento, festa, peça épica pronta.

**Pequenos**
16. **Trabalho:** picareta, machado, árvore que cai, forja, fornalha, moinho e obra que termina.
17. **Ambiente:** fogueira nos quatro níveis, lampião, chaminé, vaga-lumes, cachoeira, lava parada e cristais.

## 6. Como mostrar e entregar

- Um tema por vez. Primeiro o efeito atual do jogo, depois o novo, na mesma câmera.
- Duas câmeras: apresentação e **distância de jogo**. Se não ler na distância de jogo, não está pronto.
- Vídeo de noite e de dia, com um aldeão na cena para a escala.
- A prévia só vale se o jogo reproduz igual. Sem raios de luz em leque, sem distorção de calor, sem círculo liso: tudo em cubos.
- Poses a 30 por segundo e partículas pelo tempo decorrido.
- A resposta do Felipe vai para `Modelos-Astra\DECISOES.md` na hora, com a hora do relógio do PC.
- Aprovado vira pacote em `Modelos-Astra\Lote-3\efeitos\`, no formato de `Lote-3\magias\LEIA-ME.md`: json com os tempos, os emissores, as luzes, a reação e a marca, os `.vox` com ponto de giro e o trecho de vídeo.
- Não mude regra do jogo. Área que fere continua marcada no chão antes do golpe, e o efeito não pode esconder essa marca nem quem está lutando.
