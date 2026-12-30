# BASE-5 · Combate por fichas

Pedido do Felipe (26/12): "o ideal seria um 'framework' onde dá pra definir as coisas... acredito que fazer tudo hardcoded (habilidades do dragão, do bixo de planta gigante, etc..) fique ruim, não? até visando adicionar novas habilidades/classes ou novos monstros". Ele aprovou o resumo e pediu a especificação.

Lido sobre `feat/horizontes-h3` (`aff4a28e`) e sobre o ramo dos orcs (`worktree-agent-a9d9a0897c968a16b`, `75128bb7`, mais o que está na pasta dele sem commit). Nada foi medido nem rodado para este documento. O que sai do código traz arquivo e função. O que é meta ou número de teste está dito como tal.

**Quando entra:** depois da frente dos orcs, que mexe em `Defense.cs`.

---

## 1. Resumo para o Felipe

Você tem razão sobre o problema. Hoje cada bicho tem a própria conta de dano, escrita dentro do código dele. São mais de dez cópias da mesma conta, e elas já saíram diferentes entre si. O lobo ignora a armadura, a lâmina estelar só vale contra orc e dragão errante, e o miliciano bate no dragão sem tirar vida. A seção 2.4 lista tudo.

A proposta tem três partes:

1. **Uma ficha por lutador.** É um arquivo de texto com vida, ataque, defesa, golpes, fases e o que deixa ao morrer. Vale para monstro, orc, classe da vila, arma e máquina.
2. **Peças prontas.** Um golpe junta uma forma (corpo a corpo, projétil, cone, círculo, linha, área que fica no chão), efeitos (dano, fogo, veneno, empurrão, medo, lentidão, cura, invocar) e regras de uso (aviso, recarga, alcance, situação).
3. **Uma conta só.** Todo golpe do jogo passa pelo mesmo lugar, então armadura, poção e título valem contra todo mundo, a não ser que a ficha diga outra coisa.

O que for único continua em código: a Ira e a rotina do Rubro, o Favor da floresta, o rastejante que foge da luz. A ficha diz como ele luta, e o código dele diz quando e por quê.

### Exemplo 1: o mergulho do Rubro

> **26/12:** o mergulho em linha saiu do jogo. O golpe agora é a **queda** (sobe, cone, baque, 2 s de tela desorientado; `MECANICAS.md` e `DECISOES-ARTE.md`), em três momentos com área própria. A ficha dele segue o jogo, não o exemplo abaixo, que fica como ilustração do formato.

| Peça | Valor de hoje |
| --- | --- |
| Quando pode | Na Fúria, no ar, atacando um lugar, com alguém a até 24 blocos do alvo |
| Aviso | 3 s, com a faixa piscando no chão |
| Forma | Linha de 16 × 3 sobre a pessoa mais perto do alvo |
| Efeito 1 | Tira 25% da vida de quem está ao relento (a armadura de escamas corta pela metade) |
| Efeito 2 | Deixa fogo no chão por 20 s, que tira 10% por segundo de quem pisa |
| Efeito 3 | Queima a madeira da linha |
| Recarga | 25 s |

Para deixar o mergulho mais largo, muda-se um número no arquivo e a luta seguinte já usa o valor novo, sem recompilar.

### Exemplo 2: um monstro novo só com peças que existem

**Javali-rei** (invenção minha, só para mostrar): 160 de vida, ataque 4, defesa 2.

- **Presas:** corpo a corpo, um golpe a cada 1,5 s.
- **Investida:** 1,5 s de aviso, linha de 10 × 2, dano dobrado, empurra 3 blocos. Se bater numa parede, ele fica atordoado por 3 s.
- **Com metade da vida:** chama dois javalis-de-musgo, uma vez, e a investida passa a recarregar mais rápido.
- **Ao morrer:** 8 carnes e 3 peles grossas.

Isso é um arquivo de umas 30 linhas (seção 3.3) e nenhuma linha de código. Faltaria o modelo.

### Como chega ao jogo

São oito fases. Nas sete primeiras a luta fica **igual à de hoje**, provada por testes que comparam o número antigo com o novo. O Rubro e o guardião vão primeiro, depois os outros bichos, e os orcs e a vila por último. A oitava faz a limpeza e corrige as diferenças que você aprovar. Só depois entram o grande guardião, os seis espaços de equipamento, as lendárias e os clãs.

Preciso de cinco respostas suas, na seção 10.3. Nenhuma trava as primeiras sete fases.

---

## 2. Retrato de hoje

### 2.1 A fórmula e as cópias dela

A fórmula base é uma só, em `Combat` (`Defense.cs`):

```
dano por segundo = ataque × 2 / (1 + defesa)                         Combat.Hit
vida que o aldeão perde (de 0 a 1) = isso / (Resistência × 1,2)      Combat.WoundRate
```

O que muda é o que cada sistema põe dentro dela. A parte "aldeão apanha" está escrita em 10 lugares, mais três que tiram uma fração da vida. A parte "aldeão bate" está em outros 10:

| Aldeão apanha | Aldeão bate |
| --- | --- |
| `RaidSystem.UpdateRaiders`, `RaidSystem.HitBystander` | `RaidSystem.UpdateRaiders` |
| `WildFaunaSystem.OnUpdate` | `WildMovementJob` (Burst) e a resposta de quem é mordido, em `OnUpdate` |
| `AncientForestSystem.Hurt` | `AncientForestSystem.TakeHits` |
| `SwampSystem.Hurt` | `SwampSystem.TakeHits` |
| `DeepCaveSystem.Hurt` | `DeepCaveSystem.Creatures` |
| `MassifSystem.Wound` | `TakeBlows` do mesmo sistema |
| `VolcanoLifeSystem.Wound` | `VolcanoLifeSystem.TakeBlows` |
| `DragonSystem.Wound` | `DragonSystem.GroundFight` |
| `DragonSystem.Breath` e `Cone`, `DragonFury.Burn` (fração da vida) | |
| `WanderingDragon.Ground` | `WanderingDragon.Ground` |

Bicho contra bicho e orc contra bicho têm mais quatro contas: `GuardWolves.Fight`, `GuardWolves.OxenFightBack`, `Pets.Think` e `AncientForestSystem.Defend`. As máquinas têm três: `RaidSystem` (contra orc), `DragonSystem.Ballistas` e `WanderingDragon.Ballistas`. O Mago tem duas, em `FireMage.cs`: a lança e o muro.

### 2.2 Gente, armas e máquinas

| Lutador | Ataque | Defesa | Alcance | Observação |
| --- | --- | --- | --- | --- |
| Guarda | 3; espada de ferro 4,5; lâmina estelar 6,5 | 1,5 | 1,7 | Dano contínuo enquanto está perto e enxerga |
| Arqueiro | 2; besta 2,5 | 1 | 7; arco longo 9; besta 9 | +0,5 por bloco de altura até +4; mais em posto de vigia |
| Cavaleiro | 2 | 3 | 1,7 | |
| Miliciano | lança 1,5; funda 1; +0,25 por degrau; +0,5 no Recrutamento | 1 | 2,2 e 5 | |
| Caçador | 1,5 | 1 | 7 | Só contra bicho selvagem, rastejante, sentinela, lagarto e sapo |
| Druida lobo, urso | 4, 5 | 1, 2 | 1,7 | Vida ×1,5 e ×2,5 |
| Mago, lança | 6 de dano direto a cada 1,5 s | 1 | 10 | Ignora a defesa |
| Mago, muro | 30% da vida, uma vez por muro | | linha de 7 | Fere os dois lados; barra os orcs por 30 s |
| Balista | 4 × 4 s = força 16 por virote, que passa pela defesa | | 12 | Contra os dragões vira 4 por segundo, sem defesa |
| Catapulta | 3,5 × 9 s × 0,5 = força 15,75 por pedra, idem | | 4 a 16 | Área de raio 2,5; o pote incendiário queima madeira |

Peças de defesa: elmo +1,5, colete +0,75, colete de escamas +1,25, armadura de escamas de dragão +3. A pele de pedra soma 1,5, a cicatriz 0,25. O óleo soma 1 de ataque contra vivos. O título e a marca somam 0,5 cada um contra orcs. A qualidade multiplica de ×1 a ×1,5.

A dificuldade **não entra na conta do golpe**. Ela muda o tamanho dos bandos, o alerta, os eventos e o perigo das viagens.

### 2.3 Inimigos e criaturas

"Peso / ritmo" é quantos segundos de golpe cada acerto vale e de quanto em quanto tempo ele vem.

| Lutador | Onde | Vida | Ataque | Defesa | Peso / ritmo | Golpes e efeitos | Aviso |
| --- | --- | ---: | ---: | ---: | --- | --- | --- |
| Orc comum, escalador, escavador | `Defense.cs` | 24 | 2 | 1 | contínuo | Foge com 30%; mata caído sem defesa em 5 s | Não |
| Sequestrador | `Defense.cs` | 30 | 1,5 | 1,5 | contínuo | Carrega caído | Não |
| Chefe | `Defense.cs` | 60 | 3 | 2 | contínuo | Toma o estandarte; não foge | Não |
| Soldado vizinho | `WarBands.cs` | 24 | 3 | 1,5; 3 com elmo | contínuo | Não leva cativo | Não |
| Lobo | `WildFauna.cs` | 10 | 1,5 | 0,5 | 1,8 / 2,4 s | Morde e recua | Não |
| Lobo-das-neves | `Massif.cs` | 13 | 1,95 | 0,5 | 1,8 / 2,4 s | Igual ao lobo | Não |
| Urso | `WildFauna.cs` | 24 | 2,5 | 0,5 | contínuo | | Não |
| Urso-gigante | `Massif.cs` | 120 | 5 | 1,5 escrito, 0,5 usado | contínuo | Persegue até 40 | Não |
| Javali-de-musgo | `AncientForest.cs` | 28 | 3 | 1 | contínuo | Ataca a 4 ou quem o feriu | Não |
| Boi | `Herd.cs` | 40 | 3 | 0,5 | contínuo | Só contra lobos | Não |
| Lobo de guarda | `GuardWolves.cs` | 10 | 1,5; +0,5 com nome | 0,5 | contínuo | Recua com 30% | Não |
| Mascote | `Pets.cs` | por espécie | só o lobo | 0,5 | 1 / 1 s | | Não |
| Guardião | `AncientForestSystem.cs` | 100 | 4 | 2 | 1,8 / 2,4 s | Desarma por 5 s em Arisca | Não |
| Lagarto | `SwampCreatures.cs` | 22 | 2,5 | 1 | 2,4 / 2,4 s | Só caça quem está sozinho | Não |
| Sapo gigante | idem | 30 | 2 | 0,5 | 2,4 / 8 s | Língua: puxa, 3 s sem agir | Não |
| Aranha | idem | 26 | 2 | 1 | 2,4 / 2,4 s | Veneno de 1% por segundo, 20 s | Não |
| Afogado | idem | 30 | 2 | 1 | 2,4 / 2,4 s | +10 de Miasma | Não |
| Rastejante | `DeepCaves.cs` | 16 | 2 | 0,5 | 1,8 / 2,4 s | Só no escuro; foge 3 s de tiro | Não |
| Sentinela de pedra | idem | 80 | 4 | 3 | 1,8 / 2,4 s | Dorme e se refaz | Não |
| Troll | `Massif.cs` | 150 | 4 | 2 | 1 / 1 s | Pedra: ataque 3,5, peso 2, raio 1,5, 4 s; cura 2% por segundo após 10 s sem apanhar | Levanta e avisa uma vez |
| Elemental de gelo | idem | 40 | 3 | 1 | 2 / 2 s | −25 de Calor | Não |
| Salamandra | `VolcanoLife.cs` | 18 | 2,5 | 1 | 1 / 1,5 s | Queima 5% por segundo, 4 s | Não |
| Escaravelho | idem | 30 | 1,5 nunca usado | 3; 5 encolhido | não ataca | Encolhe 5 s ao apanhar | Não |
| Elemental de fogo | idem | 50 | 4 | 1 | 1 / 1,5 s | Queima madeira; perde 2% por segundo na chuva | Não |
| Rubro | `Dragon.cs`, `DragonFury.cs` | 600 | 8; cauda 4 | 4 | 1 / 1,5 s | Sopros de 40%; na Fúria, rugido, mergulho, magma, asas | Só na Fúria |
| Dragão errante | `WanderingDragon.cs` | 600 | 8 | 4 | 1,5 / 1,5 s | Três passagens de sopro | Não |

Perigos do lugar, que ficam fora deste trabalho: fumarola (10% por jato), lava, calor, frio, fome, febre e Miasma. Eles continuam em código. Se um dia um golpe precisar deles, a ficha usa o mesmo estado ou efeito.

As lutas resolvidas por sorteio, sem corpo no mundo, também não mudam: a vila vizinha que resiste (`TownRaids.Resist`) e o perigo da missão (`Journeys.cs`).

### 2.4 As diferenças entre as contas

**I** = parece intenção. **E** = parece esquecimento. **B** = defeito. **L** = lacuna que já estava registrada. A classificação é leitura minha do código e do `MECANICAS.md`; quem decide o que muda é o Felipe (seção 10.3).

| # | Diferença | Onde | Tipo |
| --- | --- | --- | --- |
| D1 | Lobo, urso e javali batem como se todo mundo tivesse defesa 1. Elmo, colete, escamas, qualidade, pele de pedra, cicatriz e a defesa do Druida urso não contam. | `WildFaunaSystem.OnUpdate` | E |
| D2 | A lâmina estelar (6,5) só vale contra orcs e contra o errante. Contra Rubro, guardião, troll e o resto, o Guarda bate com 3 ou 4,5. **Corrigida em 26/12**, fora da migração: a lâmina, a espada de aço negro e a flecha de obsidiana valem em toda luta. | Quem usa `Combat.Attack` em vez de `AttackOf` | E |
| D3 | O miliciano não fere Rubro, criaturas do vulcão nem do pântano: entra na conta com ataque 0. Troll, elemental de gelo, rastejante, sentinela e guardião nem o contam. Contra lobo e urso, ele só revida quando é mordido. O alarme ainda o manda lutar contra o troll (`CheckWatch`). | `GroundFight`, `TakeBlows`, `TakeHits` | E |
| D4 | O miliciano que só ficou perto do Rubro ganha a marca Matador de dragão, porque `Dragon.Fought` roda antes do dano. | `DragonSystem.GroundFight` | B |
| D5 | O Druida em forma de lobo ou urso bate 0 no Rubro e no vulcão, e não é contado no maciço, na caverna nem contra bichos. | idem | E |
| D6 | A besta alcança 7 em vez de 9 na floresta, no pântano, na caverna e contra bichos. O arco longo só ganha os 2 blocos contra orcs. Altura e torre também só contam contra orcs. | `Combat.Reach(p)` sem a arma | E |
| D7 | O arqueiro de besta para a 6 blocos do orc, embora acerte a 9. | `TryDefend`, `Chase` | E |
| D8 | Parede não protege em parte das lutas. No maciço, no vulcão, contra os dragões e contra bichos, ninguém confere linha de visão. Os golpes das criaturas na gente nunca conferem, nem o orc que bate num civil. | vários; compare com `Combat.Sees` | E |
| D9 | O botão "Defender-se" promete metade do dano por 10 s. Ele aparece contra troll, elementais, salamandra e Rubro, e não faz nada ali. Na troca de golpes entre lutador e orc também não conta. | `Defense.Exposure` ausente em quatro contas | E |
| D10 | A cicatriz diz "Defesa +0,25" e só vale contra orcs. | `VillagerTraits.DefenseBonus` | E |
| D11 | O +0,5 "contra orcs" vale também contra soldado humano de vila inimiga. | `RaidSystem.UpdateRaiders` | E |
| D12 | O soldado inimigo usa ataque 3 contra lutador e ataque 2 (de orc) contra civil, lobo de guarda, mascote e guardião do pacto. Contra o lobo de guarda e o guardião a defesa dele também é a de orc. | `HitBystander`, `GuardWolves`, `Pets`, `Defend` | E |
| D13 | O veneno de lâmina só age no pântano. A regra dele é "lutadores, no aviso" de ataque orc, e contra orc ele não faz nada. | `SwampSystem.TakeHits` | E |
| D14 | O urso-gigante devia ter defesa 1,5 e usa 0,5. Contra lobo de guarda e boi, o gigante e o lobo-das-neves batem como os comuns. O lobo de guarda ignora o javali. | `WildMovementJob`, `GuardWolves` | E |
| D15 | A mordida do errante ignora a pele de pedra. Ele também não avisa a vítima. | `WanderingDragon.Ground` | E |
| D16 | Quem apanha do troll, do elemental, da salamandra ou do Rubro foge sempre para o leste, porque o aviso recebe a posição da própria vítima no lugar da posição do inimigo. | `Wound` em `Massif.cs`, `VolcanoLife.cs`, `Dragon.cs` | B |
| D17 | A cauda do Rubro devia derrubar por 3 s (`TailDownSeconds`) e nada usa esse número. Num caso raro ela acerta a cada quadro: alguém atrás dele em chão mais alto e ninguém ao alcance da mordida, que é o que reinicia a contagem. | `DragonSystem.GroundFight` | B |
| D18 | O sopro no chão passa por parede e não olha a altura. O sopro no ar, o mergulho e o magma respeitam o abrigo. | `DragonSystem.Cone` | E |
| D19 | O veneno, a queimadura, a fumarola e o muro de chamas param em 5% da vida e não derrubam. Quem fica entre 5% e 10% segue de pé até o próximo golpe. O fogo do dragão derruba em 2%, e os outros golpes, em 10%. | pisos diferentes em cada conta | E |
| D20 | A queimadura da salamandra não vai para o save. O veneno e a língua vão. | `VolcanoSave.cs` | E |
| D21 | A lança do Mago só acerta orc, criatura do vulcão e o Rubro. A lança automática pega o primeiro orc da lista a até 10 blocos, sem ver se há parede no meio nem se é o mais perto. | `FireMages.Lance`, `AutoLance` | E |
| D22 | A qualidade multiplica a defesa inteira, inclusive a do ofício. Um casaco de pele, um traje ou uma máscara épicos dão ×1,35 de defesa, embora o casaco "não seja armadura". O escudo conta como arma. | `GearQuality.Best`, `CraftQualities.IsArmor`, `IsWeapon` | E |
| D23 | Lutador aposentado não bate no troll e bate em todo o resto. | `TakeBlows` em `Massif.cs` | E |
| D24 | Balista contra dragão: 4 por segundo, sem defesa, sem recarga, sem virote e sem o alcance do mestre ou da lente. A queda com 120 de dano foi pensada sobre isso. | `Ballistas` nos dois dragões | I |
| D25 | O corpo grande aumenta o alcance de quem bate: troll +0,6, dragões +2. | `TakeBlows`, `GroundFight`, `Ground` | I |
| D26 | A lança do Mago e os sopros ignoram a defesa. | `FireMage.cs`, `Dragon.cs` | I |
| D27 | O guardião do pacto recebe metade do dano do orc, e só do orc em que bate. Os outros orcs o ignoram. | `AncientForestSystem.Defend` | I |
| D28 | O errante não usa cauda nem sopro no chão, e não deixa crânio nem marca. | `WanderingDragon.cs` | I |
| D29 | O óleo vale contra orc, bicho e criatura viva, e não vale contra pedra, gelo e afogado. | `Alchemy.AttackBonus` | I |
| D30 | As flechas de obsidiana e a espada de aço negro existem como receita e não entram na luta. | LACUNAS M-045 e M-046 | L |

**Tamanho do efeito de D1**, para um Guarda de Resistência 35 com elmo e colete (defesa 3,75): a mordida do lobo tira 6,4% da vida hoje e tiraria 2,7%. Sem peça nenhuma (defesa 1,5), iria de 6,4% para 5,1%. Corrigir deixa lobo e urso mais fracos contra gente equipada, então vem junto com um retoque no ataque deles.

---

## 3. Desenho

### 3.1 As partes

```
fichas em texto (StreamingAssets/Fichas/combate)
        │ carregar e conferir, uma vez ou quando se manda recarregar
        ▼
CombatSheets.Blob (BlobAsset, lido em Burst)
        │
cérebro de cada lutador ──► intenção: quem, de que jeito, o que está liberado
        │
escolher alvo ─► escolher golpe ─► aviso ─► acerto ─► conta única ─► efeitos e estados
        │                                                                   │
   desenho e som leem o golpe em andamento                       quedas, saque, avisos, diário
```

Nomes de tipos em inglês, como no resto do código. Textos e fichas em português. A luta mora em `Assets/Game/Voxels/Combat/`; o carregador, o conferidor, os ids e a recarga, que servem ao jogo inteiro (BASE-6), em `Assets/Game/Voxels/Sheets/`, sem nada de combate dentro. Os dois ficam no assembly `Hearth.Voxels`.

### 3.2 Formato da ficha: JSON

| | ScriptableObject | **JSON (escolhido)** | Tabela em C# |
| --- | --- | --- | --- |
| Editar sem recompilar | Sim, só dentro do editor | Sim, em qualquer editor de texto, com o jogo aberto | Não |
| Editar no jogo gerado | Não | Sim | Não |
| Revisar no git | YAML com GUID, difícil de ler e de juntar | Uma linha por número | Boa |
| Teste automático | Precisa do banco de assets | Lê um arquivo ou um texto dentro do teste | Direto |
| Erro de digitação | O editor protege | Precisa de conferidor | O compilador pega |
| Escrita por outra ferramenta (Astra, agente) | Ruim | Boa | Boa |
| Uso em Burst | Converte para BlobAsset | Converte para BlobAsset | Converte ou usa constantes |

O ponto fraco do JSON é o erro que passa calado. Por isso o carregador é **rígido**: campo desconhecido, campo obrigatório ausente e nome que não existe são erros com arquivo e linha.

- **Biblioteca:** Newtonsoft (`com.unity.nuget.newtonsoft-json`), que já vem instalada em 3.2.2 como dependência de outro pacote. Ela passa a ser dependência direta em `Packages/manifest.json`. O `JsonUtility` usado no save ignora campo desconhecido e não aponta a linha.
- **Lugar:** `Assets/StreamingAssets/Fichas/combate/`, dentro da pasta comum das fichas do jogo (BASE-6, 3.1). No Windows são arquivos comuns, tanto no editor quanto ao lado do `.exe`. O `testar.ps1` copia `Assets` inteiro, então as fichas vão junto para a cópia isolada.
- **Burst:** ao carregar, tudo vira um `BlobAssetReference<CombatBlob>`, como já se faz com os blocos (`BlockRegistry.CreateDefault`). Depois disso, texto nenhum é lido durante a luta.
- **Recarregar:** o comando `fichas recarregar` confere tudo primeiro. Com erro, mantém as fichas em uso e mostra os erros. Sem erro, troca o blob entre dois quadros e libera o antigo.

```
Fichas/combate/
  lutadores/  rubro.json  guardiao.json  lobo.json  orc.json ...   uma ficha ou uma lista por arquivo
  classes/    guarda.json  arqueiro.json  cavaleiro.json  miliciano.json  mago.json ...
  equipamento/ armas.json  protecao.json  maquinas.json
  camadas/        patentes, clãs, elmo
  estados.json    veneno, fogo, medo, atordoado ...
  areas.json      o que fica no chão, e o estado que põe em quem pisa
  lados.json      quem ataca quem
  bancada/        o javali-rei, o boneco de treino: só a bancada os cria
  LEIA-ME.md      cada peça com os campos dela (gerado a partir dos desenhos das fichas)
```

### 3.3 A ficha por dentro

Obrigatórios: `id`, `nome`, `lado`, `vida`, `defesa` e `golpes` (a lista pode ser vazia). O resto tem padrão escrito no `LEIA-ME.md`. Distâncias em blocos, tempos em segundos.

**Um relógio só para a ficha (decidido em 26/12).** Um segundo escrito numa ficha é um segundo na tela em 1×, para aviso, recarga, estado, passo e golpe: um aviso de 2 s dura 2 s. A pausa e a velocidade (`GameSpeed`) valem sozinhas. Quem escreve ficha não precisa saber do relógio do jogo. No código, `CombatClock` é a única conta: o relógio do jogo (`WorldTime`, que anda dois segundos por segundo na tela em 1×) dividido pelo ritmo do calendário. Ao migrar algo que hoje conta pelo `WorldTime`, o número é dividido por dois na ficha para a luta sair igual (a mordida do lobo, de 2,4 s do relógio, virou `recarga` 1.2). As cenas de ouro rodam nesse ritmo desde então.

O Rubro, com o mergulho completo (os outros golpes abreviados):

```json
{
  "id": "rubro",
  "nome": "Dragão do vulcão",
  "lado": "dragao",
  "natureza": "vivo",
  "cerebro": "rubro",
  "vida": 600,
  "defesa": 4,
  "ataque": 8,
  "corpo": { "raio": 2.0, "passo": 3.0, "voo": 18.0 },
  "golpes": ["rubro.mordida", "rubro.cauda", "rubro.sopro-no-chao", "rubro.passagem"],
  "fases": [
    {
      "id": "furia",
      "gatilho": { "vida_ate": 0.5 },
      "uma_vez": true,
      "aviso": "{nome} entrou em Fúria Vulcânica!",
      "ganha": ["rubro.rugido", "rubro.mergulho", "rubro.magma", "rubro.asas"],
      "troca": { "rubro.sopro-no-chao": "rubro.sopro-no-chao-furia", "rubro.passagem": "rubro.passagem-furia" }
    },
    { "id": "fuga", "gatilho": { "vida_ate": 0.25, "condicao": "rubro.pode-voar" }, "uma_vez": true, "faz": "fugir" }
  ],
  "ao_morrer": { "queda": [ { "item": "DragonScale", "n": 8 }, { "item": "DragonSkull", "n": 1 } ], "gancho": "rubro.vencido" },
  "ao_fugir":  { "queda": [ { "item": "DragonScale", "n": 2 } ], "gancho": "rubro.vencido" },

  "definicoes": [
    {
      "id": "rubro.mergulho",
      "nome": "Mergulho",
      "quando": { "postura": "no-ar", "condicao": "rubro.atacando", "alvo_ate": 24, "medido_de": "alvo-do-cerebro" },
      "aviso": { "segundos": 3.0, "cancela_se": "caiu" },
      "recarga": 25,
      "forma": { "tipo": "linha", "centro": "alvo", "comprimento": 16, "largura": 3, "altura": 3, "folga": 0.5 },
      "acerta": { "quem": "hostis", "abrigo_protege": true },
      "efeitos": [
        { "tipo": "dano", "elemento": "fogo", "fracao": 0.25, "ignora_defesa": true, "cai_em": 0.02 },
        { "tipo": "pensamento", "qual": "DragonFire" },
        { "tipo": "area", "area": "rastro-de-fogo", "segundos": 20, "largura": 1, "teto_de_celulas": 256 },
        { "tipo": "queimar-madeira", "abaixo": 2, "acima": 3 }
      ],
      "desenho": { "animacao": "mergulho", "particula": "fagulhas", "som": "dragao-mergulho" }
    }
  ]
}
```

O javali-rei do resumo:

```json
{
  "id": "javali-rei", "nome": "Javali-rei", "lado": "feras", "natureza": "vivo", "cerebro": "territorio",
  "vida": 160, "ataque": 4, "defesa": 2,
  "corpo": { "raio": 0.8, "passo": 2.6 },
  "territorio": { "raio": 14, "persegue_ate": 30 },
  "golpes": ["javali-rei.presas", "javali-rei.investida"],
  "fases": [
    { "id": "ferido", "gatilho": { "vida_ate": 0.5 }, "uma_vez": true, "usa": "javali-rei.chamado", "recarga_x": 0.6 }
  ],
  "ao_morrer": { "queda": [ { "item": "Meat", "n": 8 }, { "item": "ThickPelt", "n": 3 } ] },
  "definicoes": [
    { "id": "javali-rei.presas", "nome": "Presas", "quando": { "alvo_ate": 1.7 }, "recarga": 1.5,
      "forma": { "tipo": "corpo-a-corpo" }, "efeitos": [ { "tipo": "dano", "peso": 1.5 } ] },
    { "id": "javali-rei.investida", "nome": "Investida", "quando": { "alvo_de": 3, "alvo_ate": 10 },
      "aviso": { "segundos": 1.5 }, "recarga": 12,
      "forma": { "tipo": "linha", "centro": "eu", "comprimento": 10, "largura": 2, "altura": 2 },
      "movimento": { "tipo": "avanca-na-forma", "passo": 9, "ao_bater": { "estado": "atordoado", "segundos": 3 } },
      "efeitos": [ { "tipo": "dano", "peso": 3 }, { "tipo": "empurrar", "blocos": 3 } ] },
    { "id": "javali-rei.chamado", "nome": "Chamado", "aviso": { "segundos": 1 },
      "forma": { "tipo": "eu" }, "efeitos": [ { "tipo": "invocar", "ficha": "javali-de-musgo", "n": 2, "raio": 6, "teto": 2 } ] }
  ]
}
```

O nome do item nas fichas é o do enum `Item`, e o conferidor recusa o que não existe. O javali-rei entra na Fase 1 como **ficha de teste**, só na bancada: é ele que exige as peças `movimento`, `atordoado` e `invocar`, que nenhum monstro de hoje usa. Vai para o mundo só se o Felipe quiser.

**Herança e camadas.** `"base": "lobo"` copia a ficha do lobo e troca só o que estiver escrito. No máximo dois níveis, para se achar de onde veio um número. As **camadas** são pedaços que se somam na hora de criar o lutador: patente, clã, elmo do soldado. Uma camada multiplica ou soma atributos, acrescenta golpes e troca a aparência. Assim, sete clãs, doze classes e sete patentes são 26 fichas curtas, e não 588.

### 3.4 Identificadores

- O **id** é texto minúsculo, sem acento, com hífen: `rubro`, `rubro.mergulho`, `estado.veneno-de-aranha`. O id não muda depois de publicado. O nome que o jogador lê fica em `nome` e pode mudar.
- No blob, cada id vira um índice `ushort`. O índice vale só naquela carga.
- **Save, teste e comando usam sempre o texto do id.** Índice nunca vai para arquivo.
- Cada lutador vivo tem um `FighterId` (número crescente, salvo). As referências entre lutadores e a ordem de desempate usam esse número, porque o `Entity.Index` muda ao carregar.

### 3.5 Componentes

| Componente | Conteúdo |
| --- | --- |
| `Fighter` | `FighterId`, índice da ficha, até três camadas, lado, fase atual |
| `Vitals` | `Health`, `MaxHealth` em pontos. Aldeão não tem: ver 3.6 |
| `CombatBody` | posição, rumo, raio, no chão, no ar ou caído |
| `FighterStats` | atributos já somados (ataque, defesa, passo, alcance, resistências). Refeito só quando algo muda: arma, poção, estado, fase |
| `CombatIntent` | o que o cérebro quer: alvo, ponto, grupos de golpes liberados, dormindo, lutando ou fugindo |
| `Casting` | golpe em preparação: índice, ponto, direção, começo e fim, contador de sorteio |
| `ActiveState` (buffer) | estado, pilhas, até quando, quem pôs |
| `Cooldown` (buffer) | golpe, pronto em |
| `GroundMark` (buffer) | as áreas marcadas de um golpe com mais de um ponto (o magma) |
| `GroundZone` (entidade) | área que fica: células, estado que aplica, até quando, dono |
| `Projectile` (entidade) | golpe, origem, destino, hora de chegar, dono |

Os buffers nascem com o lutador. Pôr e tirar um estado não muda a estrutura da entidade, que é a razão de `DragonDread` morar hoje num buffer da colônia.

**Ligação com o que existe.** `WildAnimal`, `Raider`, `MassifCreature` e os outros continuam, com o que é só deles (toca, saque, território). Saem deles `Health`, `MaxHealth` e as contagens de golpe, que passam para os componentes acima. O Rubro vira uma entidade com corpo; `DragonData` continua na colônia com Ira, rotina, território e tesouro, e aponta para ela.

### 3.6 Uma conta só

`CombatMath.Resolve` é a única função que calcula dano. Funciona em Burst e recebe só números, então o teste a chama sem criar mundo.

**Vida em pontos.** O aldeão guarda a vida de 0 a 1 em `VillagerNeeds.Health`, e o jogo inteiro lê isso (cura, doença, tela, save). Fica assim. A conta trabalha em pontos e converte na saída:

```
pontos do aldeão = Resistência × 1,2 × fator da forma (lobo 1,5; urso 2,5)
```

É a mesma conta de hoje (`WoundRate / HealthFactor`), só que escrita uma vez.

**Ordem das contas**, que é a da luta com orcs, a mais completa de hoje:

| Passo | Ataque | Defesa |
| --- | --- | --- |
| 1. Base | arma, forma do Druida ou ficha | classe mais peças, ou ficha |
| 2. Degrau e decreto | + milícia, + Recrutamento | |
| 3. Qualidade | × fator da arma na mão, + flecha de obsidiana | × fator da proteção |
| 4. Título e marca | + título e marca, pelo tipo do alvo | + cicatriz |
| 5. Poção | + óleo, se o alvo é vivo | + pele de pedra |
| 6. Estados e fase | + e depois × dos estados e da fase | idem |
| 7. Dificuldade | × 1 em todas, como hoje | |

```
dano = ataque × 2 / (1 + defesa)          ou   fração × vida máxima, quando a ficha usa "fracao"
dano = dano × peso do golpe × "Defender-se" (0,5) × resistência ao elemento
```

O `peso` é em segundos de golpe, como já é hoje no lobo (1,8) e no pântano (2,4). Golpe `continuo` usa o tempo do quadro como peso. As resistências são multiplicadores por elemento (`fisico`, `fogo`, `gelo`, `veneno`); a armadura de escamas é `fogo: 0.5`.

**Queda.** O golpe comum para em 10% e derruba. O golpe por fração vai a 0 e derruba em 2%. Isso vira o campo `cai_em`, com 0,1 de padrão, para manter D19 igual até a decisão.

**O bloco `herdado`.** Cada diferença da tabela 2.4 vira um campo explícito na ficha, para a luta ficar igual sem esconder a esquisitice:

```json
"herdado": { "defesa_do_alvo": 1, "milicia": "de-fora", "druida": "de-fora", "ignora_defender_se": true }
```

Os campos da fase 1 são os da conta: `defesa_do_alvo`, `defesa_do_civil`, `ataque_contra_civil`, `ignora_defender_se`, `sem_cicatriz`, `sem_pele_de_pedra`, `sem_forma`, `milicia` e `druida` (`conta`, `bate-zero`, `de-fora`), `sem_aposentado`, `cacador_sem_oleo`, `conta_como_orc`, `defesa_usada`, `ataque_contra_animais` e `defesa_contra_animais`. Os que não mudam a conta (parede, alcance da besta, origem do aviso) entram com a primeira ficha migrada que os usa. O bloco de cada lutador de hoje já está escrito e provado em `Tests/Legado/FichasDeAntes.cs`: ao migrar, ele passa de lá para a ficha.

A Fase 7 apaga esses campos um a um. Enquanto existir algum, o conferidor lista quantos faltam. Ficha nova não pode usar o bloco.

### 3.7 Lados e quem ataca quem

`lados.json` tem uma tabela com três respostas: `ataca`, `revida` e `ignora`. Lados: `vila`, `vizinhos`, `inimigos` (vila em guerra), `orcs`, `feras`, `presas`, `floresta`, `pantano`, `pedra`, `gelo`, `lava`, `dragao`.

A tabela de partida repete o jogo de hoje: criaturas ignoram orcs e umas às outras, com as exceções do lobo de guarda, do mascote, do boi e do guardião do pacto. Ela serve para provar que a migração ficou igual. As brigas entre criaturas (3.14) entram logo depois da fase de cada grupo.

O que muda durante a partida continua sendo regra em código, por cima da tabela: guerra declarada, Favor da floresta, pacto, clã de passagem. São funções registradas por nome. A lista de `Defense.AwayFromTheVillage` (quem não conta como ataque à vila) também fica em código, porque responde a outra pergunta.

### 3.8 Alvo e linha de visão

- **Candidatos:** o índice espacial (3.13) entrega quem está no raio. Fora ficam os caídos, cativos, em viagem, em missão e mercadores, com a mesma regra para todos.
- **Critério, por ficha:** `mais-perto` (padrão), `quem-me-feriu`, `mais-perto-do-ponto`, `mais-forte`, `mais-ferido`, `do-cerebro`. Filtros: `sozinho_ate`, `fora_de_teto`, `no_escuro`. Empate: menor `FighterId`.
- **Vila:** o aldeão continua decidindo quem defender em `TryDefend` (postura, ronda, orc com cativo primeiro). O resultado entra em `CombatIntent`.
- **Visão:** uma função só, `Combat.Sees`, em Burst, com `VoxelReader.JobView`. Conferida ao escolher o alvo e no instante do golpe. Cada golpe diz `abrigo_protege` (teto) e `parede_protege`.
- **Alcance:** sempre `alcance do golpe + raio do corpo do alvo` (D25 vira `corpo.raio`), mais o bônus de altura e de torre para quem atira.

### 3.9 Golpes: formas, regras e aviso

| Forma | Campos | Usa hoje |
| --- | --- | --- |
| `eu` | | casca, chamado |
| `corpo-a-corpo` | alcance | quase todos |
| `projetil` | velocidade (0: chega na hora), raio na chegada, por cima do muro | virote, pedra da catapulta, pedra do troll (hoje chega na hora) |
| `cone` | comprimento, abertura, altura | sopro no chão |
| `circulo` | raio, altura, quantos, espalhar | rugido, asas, magma |
| `linha` | comprimento, largura, altura | mergulho, passagem de sopro, muro |

`movimento` é opcional: quem golpeia avança pela forma enquanto o golpe dura, pelas regras de andar do jogo, e `ao_bater` diz o que acontece se um bloco o parar.

A **área no chão** é um efeito que qualquer forma pode deixar (`GroundZone`): rastro de fogo, muro de chamas, raízes.

**Quando:** `alvo_de`, `alvo_ate`, `medido_de`, `postura`, `fase`, `vida_ate`, `alvos_no_raio`, `sem_apanhar_ha` e `condicao`. A `condicao` chama uma função em código pelo nome (`rubro.atacando`, `floresta.hostil`). O conferidor recusa nome que não está registrado.

**Vida de um golpe:** pronto, preparando (`aviso`), acerto, recarga. A recarga conta do acerto, como na Fúria. O golpe é cancelado se quem o prepara cai, morre, fica atordoado ou deixa a postura pedida. O alvo e a área são fixados **no começo** do aviso, para quem sair dela escapar. Aviso zero é permitido e o conferidor aponta quando o dano passa de 30% da vida de um aldeão médio.

**Escolha:** entre os prontos, `prioridade` maior primeiro. Empate vai para sorteio pelo hash do contador (`Rolls`), como em `DragonFury.Roll`. Nunca pelo gerador de um sistema, para o mesmo save dar a mesma luta.

### 3.10 Efeitos e estados

| Efeito | Observação |
| --- | --- |
| `dano` | por `peso` ou por `fracao`; elemento; `ignora_defesa`; `cai_em` |
| `estado` | aplica um estado por tantos segundos |
| `empurrar`, `puxar` | anda passo a passo pelas regras do jogo, como `DragonFury.Shove`; para em parede, não sobe. A língua do sapo hoje põe a pessoa direto ao lado dele, sem andar: `puxar` com `"direto": true` |
| `curar` | pontos ou fração |
| `invocar` | ficha, quantos, raio, teto de vivos por dono |
| `area` | deixa uma `GroundZone` |
| `queimar-madeira` | usa o fogo que já existe (`Lava.Request`, `Fire.Burn`) |
| `calor`, `miasma`, `pensamento` | só mexem no que o jogo já tem |
| `desarmar` | larga a tarefa, 5 s, sem ferir |

| Estado | O que faz | Soma | Hoje |
| --- | --- | --- | --- |
| `veneno-de-aranha` | 1% por segundo, 20 s, para em 5% | renova | `SpiderPoison` |
| `queimadura` | 5% por segundo, 4 s, para em 5% | renova | `SalamanderBurn` |
| `veneno-de-lamina` | 1 ponto por segundo enquanto apanha | renova | `SwampSystem.TakeHits` |
| `medo` | larga a luta, recua até 18 blocos, não bate em quem o assustou; metade com Coragem 60 | fica o mais longo | `DragonDread` |
| `sem-agir` | 3 s parado | renova | `Tongued` |
| `desarmado` | 5 s sem agir | renova | `Disarmed` |
| `atordoado` | não anda nem bate | renova | `Raider.StunnedUntil` |
| `encolhido` | defesa +2 | renova | `CurledUntil` |
| `lento`, `preso`, `sangramento` | passo ×; não anda; dano por segundo que soma até 3 pilhas e para com atadura | conforme a ficha | novos, só depois da Fase 7 |

Três modos de soma: `renova` (fica o prazo mais distante), `soma` (pilhas com teto) e `mais-forte`. Fogo apaga na água e na chuva só se a ficha do estado disser. **Imunidade** é uma lista na ficha do lutador (`"imune": ["veneno", "sangramento", "medo"]`), e as naturezas (`pedra`, `gelo`, `morto`) já trazem as delas.

Poções continuam em `Alchemy`, com a regra de um efeito por vez. A conta só lê o bônus.

### 3.11 Fases, cérebro, morte e saque

**Fase** é gatilho mais mudanças. Gatilhos: `vida_ate`, `tempo_de_luta`, `condicao`. Mudanças: ganha, perde ou troca golpes, multiplica atributo ou recarga, usa um golpe na hora, foge. A fase não volta atrás, a não ser com `"volta": true`.

**Cérebro** é o código que decide para onde ir, quando dormir, quem irrita. Há quatro genéricos: `avancar`, `territorio`, `guarda-lugar` e `presa`. Os únicos ficam registrados por nome: `rubro`, `errante`, `guardiao`, `rastejante`, `sapo`, `sentinela`, `orc`, `aldeao`.

| O cérebro pode | O cérebro não pode |
| --- | --- |
| Escrever `CombatIntent`, mover o corpo, dormir e acordar | Calcular dano ou mexer na vida |
| Registrar condições e ganchos pelo nome | Aplicar estado ou contar recarga |
| Ouvir eventos ("apanhei de fulano", "golpe saiu") | Procurar alvo varrendo todas as entidades |

Exemplo: `DragonSystem` fica com Ira, voo, tesouro, ninho e passagens. Quando ataca, põe o alvo do assalto na intenção e libera o grupo `no-ar`. Escolher entre rugido e mergulho, contar 3 s e tirar 25% sai dele.

**Morte.** O fim da conta gera um evento, lido na thread principal: aldeão chama `Defense.KnockDown`; os outros largam a `queda` da ficha, chamam o `gancho` (Favor, populações, `OrcCamps.Fallen`, marcas) e somem. A queda aceita `chance` ou `um_em`, sorteado pelo hash do lugar como hoje. Quem deu o último golpe e quem feriu nos últimos 60 s vão no evento, para título e marca.

### 3.12 Ordem dentro do quadro

1. Cérebros e `VillagerSystem` (movimento e intenção).
2. Índice espacial.
3. Estados e áreas no chão que já existiam.
4. Alvo e visão.
5. Golpes contínuos da vila sobre as criaturas.
6. Golpes das criaturas, avisos que terminam, projéteis que chegam.
7. Efeitos, quedas e mortes.
8. Troca de fase e escolha do próximo golpe.

Os passos 5 a 8 copiam a ordem do Rubro de hoje: primeiro ele apanha, depois morde, depois os especiais. Os acertos de um quadro são aplicados por ordem de alvo, depois de origem, depois de golpe, sempre por `FighterId`. O resultado não depende de quantas threads rodaram.

### 3.13 Índice espacial

Uma grade única em células de 12 blocos, como a da fauna (`FaunaContact.Cell`), com posição, raio, lado e `FighterId` de cada lutador. Refeita uma vez por quadro num job. Substitui a grade da fauna, as listas `_people` de cinco sistemas e a `s_people` da Fúria, `_standing`, `s_foes` e os laços de `GuardWolves`.

**O espaço de cada corpo (27/12).** Ninguém fica dentro de ninguém: vale para orc, fera, guarda, milícia e lutador de ficha.

- **Tamanho:** `corpo` na ficha do lutador (`raio`, `frente` para quem anda em quatro patas, `lado` para quem anda em pé) e `tamanhos.json` para quem ainda não tem ficha: aldeão, orc, chefe, sequestrador, Druida em forma. O corpo é um traço com espessura: o bicho é comprido, a pessoa é mais larga que funda, com a cabeça e as mãos na conta.
- **Lugar:** quem vai bater toma um lado do inimigo (`CombatSeats`), encosta de frente e acompanha se ele anda. Sem lado livre, espera na volta de fora. Perto do inimigo ninguém usa a busca de caminho.
- **Separação:** depois que todos andaram, `BodySpaceSystem` tira quem entrou no espaço de outro. Quem anda cede a quem está parado, e quem bate quase não sai do lugar. É daí que sai a fila na porta. Dois que se cruzam num corredor sem espaço dos lados passam um pelo outro depois de 1 segundo; é a única hora em que dois corpos se atravessam.
- **Alcance:** conta até o ponto mais perto do corpo. De frente é a distância de sempre; de lado alcança o ombro, e no bicho, o focinho.
- **Fica de fora:** o civil que não luta continua passando pelos seus como antes, o mascote e as criaturas das regiões que ainda não são ficha.

### 3.14 As criaturas brigam entre si

Decisão do Felipe (26/12). Uma quarta resposta entra na tabela de lados: `caca` (persegue para comer, só com fome), ao lado de `ataca`, `revida` e `ignora`.

| Quem | Faz o quê com quem |
| --- | --- |
| Matilha com fome | caça cervo, coelho, lebre e cabra: cerca, corre, morde, e come ali; também rebanho e mascote, como hoje |
| Lobo sem fome | ignora a presa; evita urso e gente armada |
| Urso | ataca lobo e orc que chegam perto da toca; caça peixe e cervo ferido |
| Javali, boi, cervo macho | fogem ou revidam quando acuados |
| Presa | foge em bando, para o mato ou para a água rasa; filhote fica perto da mãe |
| Orcs | atacam lobo, urso e criatura que ataca o bando; o domador é exceção; caçam para comer no acampamento |
| Criaturas de região (pântano, vulcão, gelo, caverna) | atacam quem invade o território, inclusive orc e fera; não se atacam entre si na mesma região |
| Guardião e floresta | atacam orc e fera corrompida que entram; com Favor alto, protegem o cervo |
| Rubro | ataca qualquer coisa grande no território dele; afugenta o resto |

Regras para o mundo continuar em pé:

1. **A caça que se vê é a mesma da conta.** Hoje a matilha come 1 presa por dia do território só no número (`Fauna.Take`). Com a matilha e a presa desenhadas, a caçada acontece de verdade e desconta a mesma presa. Longe da vista, vale o número. Nunca as duas coisas.
2. **População não acaba:** predador sem fome não caça; a presa tem piso por região; matilha que falha emagrece e muda de território.
3. **Sobra no chão:** a carcaça fica um tempo, dá carne e pele a quem chegar antes, e atrai outros bichos. Ninguém ganha estoque sem buscar.
4. **O jogador não é trapaceado:** briga entre criaturas não dá título, marca nem meta à vila, e o aviso só aparece quando importa (rebanho, mascote, bando desviado).
5. **Orcs desviados:** um bando pode perder gente para um urso ou para o pântano, mas isso não pode anular os ataques. Teste: com a mesma semente, pelo menos 85% dos bandos ainda chegam.
6. **Desempenho:** luta só entre criaturas fora da vista usa o ritmo de 1 vez por segundo (seção 6).
7. **Difícil de assistir não é regra:** sem sangue nem morte demorada; a presa cai e a matilha come em volta, no tom do jogo.

Entra em três lotes, logo depois das fases 5 (feras e presas), 4 (regiões) e 6 (orcs). O primeiro é a caçada do lobo ao cervo.

**Como ficou (fase 2, lote 3, 26/12).** `Colony/Hunts.cs`; os números estão em `Fichas/combate/lutadores/feras.json` (`caca`, `territorio.feras`) e `presas.json` (`presa`), e as regras gerais em `HuntRules`.

- **Quando:** de manhã (5h às 9h30) e no fim da tarde (15h30 às 20h30), uma refeição por dia por matilha, até 3 perseguições. Escolhe presa a até 90 blocos da toca e a mais de 12 de qualquer pessoa. Sem presa com corpo, vale a conta da virada do dia, como antes; a presa que se viu cair é a refeição do dia, e a conta não tira outra.
- **Como:** trota até 20 blocos, espreita a 1,9 por segundo, dispara a 8, e o primeiro vai nela enquanto os outros cortam a frente e fecham os lados. Presa e lobo têm arrancada e fôlego: quem é visto de longe perde a presa, e cerca de uma presa em cada quatro é atenta o bastante para fugir antes do bote. Desiste em 18 s e descansa 45. A presa corre em bando, desvia do que está na frente e fica mais lenta ferida.
- **Comer:** a presa caída fica deitada enquanto a matilha come em volta (12 s). Do cervo sobram 1 de carne e o couro no chão; do coelho, nada.
- **Piso e teto:** nenhuma espécie desce de 2 por região, nem na conta do dia, e uma região não perde mais de 2 presas por dia para as caçadas que se veem.
- **Território:** o urso enfrenta lobo e orc que chegam a 8 blocos dele, dentro do território da toca. O orc para e revida, e os que estão a até 7 blocos ajudam. Lobo de outra toca é posto para fora a 14 blocos. Orc morto por fera não dá título, troféu nem favor à vila.
- **Decisão devagar:** começar caçada, uma vez por segundo; escolher quem enfrentar, três vezes por segundo.
- **Ainda não:** urso caçando peixe ou cervo ferido, a carcaça atraindo outros bichos, presa indo para o mato ou a água, filhote com a mãe, as criaturas das regiões, os orcs caçando para comer, e o save no meio de uma caçada (ela recomeça).

### 3.15 Ataques em área e a esquiva

Pedido do Felipe (26/12): "ter ataques em área no jogo (seja os bixos 'lendários', seja de máquinas, seja de classes) do qual os aldeões tenham que esquivar durante a luta", e que a reação "fique melhor conforme eles sejam mais experientes, mostrando que guerreiros mais antigos ficam mais fortes e recompensando também".

Hoje as áreas são marcadas no chão (Fúria), mas ninguém sai delas sozinho.

**Esquivar é movimento, não sorte.** Não há chance de errar o golpe (seção 4). Quem saiu da área a tempo não é atingido; quem não saiu, é. O que melhora com a experiência é perceber antes, escolher melhor e correr mais.

| Nível no ofício de luta | Percebe em | Arrancada | Para onde vai | Volta a lutar em |
| --- | --- | --- | --- | --- |
| Aprendiz | 1,5 s | passo normal | reto para longe do centro, mesmo que seja pior | 1,5 s |
| Praticante | 1,2 s | +10% | a borda mais perto | 1,2 s |
| Experiente | 0,9 s | +20% | a borda mais perto que não caia em outra área | 0,8 s |
| Especialista | 0,6 s | +30% | a borda que o deixa ao alcance do inimigo | 0,4 s |
| Mestre | 0,4 s | +40% | igual, e avisa: aliados a até 6 blocos percebem 0,3 s antes | na hora |

Números de teste. O atributo Velocidade e os traços somam por cima; ferido, doente ou exausto reage mais tarde. Civil reage como Aprendiz e corre para longe da luta. Sem sorteio: a mesma cena dá o mesmo resultado.

- **Custo:** quem esquiva para de bater. O veterano perde menos tempo, e é aí que ele rende mais.
- **Ordem do jogador vale mais:** quem recebeu ordem de ficar não sai, e a ficha dele avisa.
- **Sem saída** (parede, multidão, beira): quem tem escudo se protege e leva metade; os outros se abaixam e levam o golpe.
- **Não empilhar:** a saída é reservada, para dez pessoas não correrem para a mesma célula.
- **Inimigos também esquivam:** orc comum mal reage; veterano, chefe e senhor reagem como a patente. Bicho grande não esquiva.
- **Fogo amigo:** área do próprio lado não fere aliado, salvo a que a ficha disser (o muro de chamas do Mago já fere os dois lados).

**De quem vêm as áreas:** criaturas grandes (Rubro, grande guardião, troll, elementais), máquinas (a pedra da catapulta marca onde vai cair, dos dois lados) e classes (Mago hoje; Cavaleiro com investida e Druida com raízes são ideias para quando os equipamentos entrarem). Área forte sempre tem aviso, de pelo menos 1,5 s.

**Como o veterano aparece no jogo:** a ficha mostra "Reflexo" com o tempo e quanto falta para melhorar; escapar de um golpe forte por pouco dá experiência; quem sobrevive a uma luta com chefe ganha marca. O boneco de treino leva só até Praticante, como hoje: reflexo de verdade se aprende lutando.

**Desempenho:** a pergunta "estou numa área marcada, e por onde saio?" usa a mesma grade do índice (3.13) e só roda para quem está a até 12 blocos de um aviso ativo.

**Testes:** com a mesma marca de 2,5 blocos e aviso de 2 s, o Mestre sai sempre, o Experiente quase sempre e o Aprendiz só se estiver perto da borda; vinte pessoas saem sem se empilhar; ninguém sai de uma área para dentro de outra a partir de Experiente; ordem de ficar é respeitada; salvar no meio do aviso e carregar dá o mesmo resultado.

**Quando entra:** a base (fase 1) já nasce sabendo responder "onde é perigoso e por onde se sai". Os aldeões passam a usar logo depois da fase 2, com o Rubro nas fichas, porque é a luta que mais marca o chão. É 1 lote.

**Como ficou (27/12).** `CombatDodge.cs` (a conta, em Burst), `VillagerDodge.cs` (a vila) e `DragonDanger.cs` (as marcas do Rubro de hoje, só leitura; sai quando ele virar ficha).

- A tabela vale como está. Especialista também avisa, não só o Mestre (é o "Cuidado!" de 3.16).
- Do Experiente em diante, ninguém anda de fora para dentro de uma área marcada, em nenhuma tarefa. Especialista e Mestre continuam batendo da borda se alcançam.
- Ordem de ficar: a de andar que o jogador deu, e a ronda que guarda um ponto. Quem corre por medo não conta como ordem.
- Escapar com menos de 0,6 s de sobra dá 2 de experiência a quem luta por ofício. A marca por sobreviver a um chefe ainda não existe.
- O escudo vale metade só contra os golpes das fichas; o fogo do Rubro ainda não olha o "Defender-se".
- As três poses entram por `DodgePoses.Apply`, no cliente; o gesto e o começo dele já vêm em `VillagerBody.Dodge` e `DodgeAt`.
- Orcs e feras ainda não esquivam. O rugido e as asas do Rubro não entram: não ferem.

### 3.16 Papéis na luta: o equipamento e o estado decidem

Pedido do Felipe (26/12): a decisão "tem que levar a conta qual equipamento do aldeão.. alcance, armadura, vida atual dele"; "um poderia ter função de tank e ir pra cima do bixo por ter mais vida, por exemplo, enquanto o curandeiro fica de longe sempre".

O papel sai dos atributos já somados (`FighterStats`: vida, defesa, alcance, dano, passo, cura), e não do nome do ofício. Trocar de arma ou de armadura pode trocar o papel.

| Papel | Quem costuma ser | Onde fica | O que faz |
| --- | --- | --- | --- |
| **Linha de frente** | muita vida e defesa: Cavaleiro, Guarda de elmo e escudo, Druida urso | colado no inimigo, entre ele e os outros | chama a atenção, segura o inimigo, vira o bicho para longe do grupo |
| **Ataque** | bom dano de perto e pouca defesa: Guarda de espada, miliciano de lança, Druida lobo | dos lados e atrás do inimigo | espera a linha de frente chegar, evita a boca e a cauda |
| **À distância** | alcance de 5 ou mais: Arqueiro, Caçador, funda, Mago | no limite do alcance, em lugar alto se houver, atrás da linha | recua se o inimigo chega; não atira com aliado na frente se a ficha do golpe fere aliado |
| **Apoio** | Curandeiro, bardo, quem leva atadura | fora do alcance do inimigo e das áreas, com caminho livre até os feridos | nunca vai para cima; busca caído, trata, leva embora |

**A vida atual muda a decisão:**

| Vida | Linha de frente | Ataque e distância | Apoio |
| --- | --- | --- | --- |
| acima de 60% | segura | luta | trata |
| 30% a 60% | segura, mais defensivo; pede troca | recua um passo entre golpes | trata, começando pelo mais ferido |
| abaixo de 30% | troca com outro da frente, se houver; senão recua | sai da luta e vai até o apoio | sai da luta |

Coragem desloca esses limites, como já faz hoje no recuo. Encurralado ou defendendo alguém caído, ninguém foge.

**Quem o inimigo ataca** passa a considerar uma nota de ameaça: quem está mais perto, quem deu mais dano nos últimos 5 s, e a linha de frente, que soma um bônus. Um monstro esperto (chefe, senhor da guerra, Rubro) pode ter na ficha um critério diferente, como ir atrás do apoio ou do mais ferido; o jogador vê isso no aviso dele.

**Em grupo:** contra um inimigo só, cabem de 1 a 3 na frente, conforme o tamanho dele, e o resto se espalha em volta. Contra vários, cada um da frente segura um. Sem ninguém resistente, o de mais vida assume. Sozinho, cada um luta como der e recua antes.

**Experiência** (tabela de 3.15): o Aprendiz às vezes chega antes da linha de frente ou fica no caminho do arqueiro; de Experiente em diante, respeita o lugar; o Mestre da frente troca com o ferido na hora certa.

**Eles se chamam, e dá para ver.** O Felipe gostou de "eles se comunicarem e trocarem de posições dependendo da situação". Cada chamado é um balão curto com ícone, no estilo dos que já existem, e vale de verdade: só reage quem está a até 8 blocos e não está caído.

| Chamado | Quem dá | O que acontece |
| --- | --- | --- |
| "Troca!" | a frente com menos de 60% da vida | o mais resistente disponível chega primeiro, e só então o ferido sai |
| "Cuidado!" | quem percebeu a área primeiro, a partir de Especialista | os outros percebem antes (3.15) |
| "Aqui!" | quem está sendo atacado sem ajuda | o atacante mais perto muda de alvo |
| "Ferido!" | quem está ao lado de um caído | o apoio vai até lá, e um da frente cobre o caminho |
| "Recuar!" | o de maior nível, quando mais da metade está ferida | todos voltam juntos, com a frente por último |

O Aprendiz quase não chama e demora a responder; o Mestre chama na hora certa. No máximo dois balões por vez no mesmo grupo, para não poluir. O jogador pode desligar os balões, não os chamados. Orcs usam os mesmos, com o tambor no lugar do grito quando há tamborileiro.

**Grupo experiente luta visivelmente melhor.** Pedido do Felipe: "quero que realmente um grupo de lutadores experientes sejam visivelmente mais coordenados e eficientes". É critério de aceite, não consequência esperada. A diferença vem do comportamento, e não de um bônus escondido de dano.

| O que se vê | Grupo novato | Grupo veterano |
| --- | --- | --- |
| Chegada | cada um no seu tempo, em fila | juntam-se antes, a frente chega 1 a 2 s na frente |
| Posição | amontoados, no caminho dos arqueiros | cercam o inimigo, com espaço entre eles e a linha de tiro livre |
| Alvo | cada um no mais perto | concentram no mesmo e trocam juntos quando ele cai |
| Área marcada | uns saem tarde, outros se atrapalham | abrem o círculo e fecham de novo assim que ela passa |
| Ferido | sai sozinho e deixa um buraco | troca com cobertura, sem o inimigo virar |
| Depois de um golpe forte | alguns largam a luta | voltam à posição em 1 s |

**Esquadrão.** O tamanho de referência é **10 guerreiros** (Felipe: "penso que os grupos vão ser de 10 guerreiros em média"), de 4 a 15. É um grupo com nome, montado pelo jogador na Defesa ou sugerido pelo jogo com papéis equilibrados. Uma vila grande tem dois ou três.

| 10 guerreiros | Quantos | Fazem |
| --- | --- | --- |
| Linha de frente | 2 a 3 | um ou dois seguram, o terceiro é a troca pronta |
| Ataque | 3 a 4 | cercam pelos lados e por trás |
| À distância | 3 | em dois pontos, para não perderem o ângulo juntos |
| Apoio | 1 | atrás, com caminho livre |
| Líder | o de maior nível | dá os chamados do grupo inteiro; se cai, o seguinte assume em poucos segundos |

**Entrosamento é do esquadrão**, um número só de 0 a 100, que sobe a cada luta terminada por ele, conforme quem estava lá. Cada pessoa tem a sua parte: quem entra novo começa baixo e puxa a média um pouco para baixo até pegar o ritmo; quem morre ou sai leva a dele. Assim, trocar um de dez quase não se sente, e trocar metade se sente bastante. Some devagar com meses sem lutar. Amigos e parentes no mesmo esquadrão sobem mais rápido. Ele melhora só a coordenação (resposta aos chamados, troca, foco no mesmo alvo, abrir e fechar), nunca o dano. A tela de Defesa mostra: "Lanças do Vale: 10 guerreiros, entrosamento bom, 7 vitórias juntos."

**Dois esquadrões na mesma luta** dividem os alvos entre si e não se misturam. Contra um inimigo só e grande, um luta e o outro cobre os lados ou fica de reserva para a troca.

**Vila pequena:** com menos de 4 lutadores não há esquadrão, e os chamados valem do mesmo jeito entre quem estiver perto.

**Aceite, com o MESMO equipamento e os mesmos atributos, só mudando nível e entrosamento** (20 sementes, esquadrão de 10 contra troll, contra Rubro no chão e contra bando de 14 orcs; e um caso com 5):

1. Os veteranos vencem em até 75% do tempo dos novatos e com no máximo metade da vida perdida.
2. Sofrem menos da metade dos golpes em área.
3. Ficam pelo menos 80% do tempo na posição do papel; os novatos, menos de 55%.
4. Quem assiste a duas capturas em vídeo sem legenda sabe dizer qual é o grupo veterano. O Felipe é quem julga.

Os números são de teste. Um grupo misto fica no meio, e um Mestre entre Aprendizes melhora a linha 1 em pelo menos 10%.

**O jogador manda:** a ficha mostra o papel com o motivo ("Linha de frente: 60 de vida, defesa 4,5") e deixa fixar outro. A postura e as ordens diretas valem mais que o papel.

**Inimigos usam o mesmo sistema:** porta-escudo na frente, arqueiro atrás, xamã como apoio.

**Desempenho:** o papel só é refeito quando arma, armadura, estado ou faixa de vida mudam. A posição sai do campo local da seção 6.

**Testes:** Cavaleiro, dois Guardas, dois Arqueiros e um Curandeiro contra um troll: a frente recebe pelo menos 60% dos golpes, os arqueiros ficam a mais de 4 blocos dele e o Curandeiro nunca entra no alcance; tirar a armadura do Cavaleiro passa a frente para outro; o ferido abaixo de 30% sai e volta depois de tratado; o papel fixado pelo jogador é respeitado e vai no save.

**Quando entra:** junto com a esquiva (3.15), depois da fase 2 contra o Rubro, e vale contra orcs a partir da fase 6. São 2 lotes no total com a esquiva.

---

**Como ficou (27/12).** `CombatTactics.cs` (papel, alvo, lugar, troca e chamados, num job só, todo quadro), `VillagerBattle.cs` (a vila cumpre), `Squads.cs` (esquadrões e save) e `GameUI.Squads.cs` (a tela).

- **Coordenação de cada um:** 65% do nível e 35% do entrosamento do esquadrão. Abaixo de 0,3, a pessoa luta por conta própria; daí em diante, respeita o papel. O dano é sempre o mesmo.
- **Papel:** curandeiro é apoio; alcance de 5 ou mais é à distância; defesa 3 ou mais, ou muita vida, é linha de frente. Na luta, os mais resistentes do grupo tomam a frente mesmo abaixo disso.
- **Contra vários:** cada um da frente segura um, e o resto cai em cima do mesmo alvo. **Contra um grande:** de um a três na frente, os outros pelos lados.
- **Ferido:** a frente pede troca com 60% da vida, cobre-se com o escudo enquanto ela não chega, e sai quando o substituto encosta. Abaixo de 30% sai da luta e vai até o apoio, que devolve 6% da vida por segundo até 70%, só a quem está ao lado dele e fora da luta.
- **Chamados:** os cinco, em balão com desenho e palavra. No máximo dois por vez no grupo. Desligar os balões nas opções não desliga os chamados.
- **Entrosamento:** começa em 10, sobe cerca de 9 por vitória (menos perto de 100; mais entre amigos), e cai meio ponto por dia depois de 24 dias sem lutar.
- **Tela:** na faixa de Defesa, "Montar esquadrões" reparte quem está livre em grupos de uns dez; cada um abre para pôr e tirar gente. A ficha do aldeão mostra o papel com o motivo e deixa fixar outro.
- **Ainda não:** dois esquadrões repartindo alvos entre si, orcs com papéis e chamados, e o bardo ou quem leva atadura como apoio.

## 4. O que não entra

- **Linguagem de programação dentro da ficha.** Sem fórmula, sem `se/senão`, sem variável. Precisou de lógica, é uma `condicao` ou um gancho em código.
- **Editor visual de fichas.** Texto, conferidor e bancada bastam.
- **Árvore de comportamento em dados.** O cérebro é código.
- **Ciclo de vida das criaturas.** Quantas nascem, onde moram e quando voltam continua em cada sistema.
- **Construções e cerco.** Abrir muralha, escada e passagem são do ramo dos orcs (`Siege.cs`). A ficha do orc só guarda a força dele nisso.
- **Perigos do lugar e doença.** Lava, frio, calor, fome, febre, Miasma.
- **Sorte no golpe.** Sem acerto crítico, esquiva ou chance de errar. O jogo não tem e ninguém pediu.
- **Combos, vigor e reação no tempo certo.** O jogador comanda a vila e não controla o golpe.
- **Lutas sem corpo no mundo.** Continuam por sorteio.
- **Peça nova "porque pode servir".** Uma forma, efeito, estado ou condição só entra com a primeira ficha que a usa.

---

## 5. Desenho e som ligados à ficha

Hoje `DragonFuryRenderSystem` tem um `switch` com cada especial. Ele vira um desenhista que lê `Casting`, `GroundMark`, `GroundZone` e `Projectile` de qualquer lutador.

- **Aviso no chão:** sai da `forma`, sem desenho por golpe. Círculo, faixa e cone em cubinhos (`Ring`, `Strip` e `Cone`, que já existem). Pisca mais rápido perto do fim, como hoje. A área desenhada é a mesma que a conta usa, e um teste confere isso.
- **Partículas:** nome de uma lista fechada ligada ao `CubeFx`: `fogo`, `brasas`, `fumaca`, `fagulhas`, `aura`, mais `gelo`, `folhas`, `pedra` e `veneno` quando uma ficha pedir. Tudo em cubinhos, e fogo nunca faz parte do modelo.
- **Animação por nome:** `preparar`, `golpe`, `andar`, `dormir`, `cair`, ou um nome próprio (`mergulho`). Cada modelo registra as que tem. Sem a animação, usa `golpe` e o conferidor avisa. Animação nova passa em `AnimationClipTests`.
- **Som:** nome em `Resources/Sounds`, nos momentos `preparar`, `acertar` e `morrer`. Som que falta é aviso, não erro.
- **Limite de tela:** até 48 chamas e 12 avisos completos ao mesmo tempo, os mais perto da câmera. Os outros viram contorno simples.
- **Janela do aviso no jogo:** o desenho usa o relógio do jogo, então pausa e velocidade valem para ele.

As telas que mostram números (ficha do aldeão, Defesa) leem da base pelo id e deixam de repetir constantes.

---

## 6. Desempenho

**Meta de projeto, a medir no jogo gerado:** 100 aldeões e 40 inimigos, todos lutando e à vista, preset Alto.

| Medida | Meta |
| --- | --- |
| Combate na thread principal, média | até 0,5 ms por quadro |
| Combate na thread principal, p99 | até 1,5 ms |
| Tempo somado nos jobs | até 2 ms |
| Sem inimigo no mundo | até 0,05 ms |
| Memória alocada por quadro durante a luta | 0 |
| Mudança de estrutura por golpe | 0 (só ao nascer, morrer, criar área ou projétil) |

Cabe na fatia de 1,0 ms que `OTIMIZACAO-analise.md` reserva para "resto da simulação".

**Hoje**, pelo código: `RaidSystem.UpdateRaiders` cria um `VoxelReader` por orc por quadro e uma lista nova por quadro, compara cada lutador com cada orc e traça a visão de todos os pares que estão no alcance. Cada sistema de criatura varre todos os aldeões.

- **Em Burst, em paralelo:** índice, estados, alvo e visão, formas. A soma dos acertos é um job só, em sequência, por causa da ordem.
- **Na thread principal:** só eventos raros (queda, morte, saque, diário, fogo na madeira).
- **Agendar cedo, recolher tarde:** o combate começa depois dos cérebros e é esperado só antes do passo 7, em vez de `Schedule().Complete()` na mesma linha.
- **Burst sem nada gerenciado.** Um erro desses tira o Burst do jogo inteiro no editor. Procurar "Burst error" nos logs faz parte do aceite.

**Ritmo por distância.** O Felipe aceita que o que não se vê responda com 1 ou 2 segundos de atraso, desde que não seja sempre. A regra:

| Situação | Alvo e escolha de golpe | Dano, estados e avisos |
| --- | --- | --- |
| À vista (na tela ou a até 40 blocos do foco da câmera), chefe, ou luta com aldeão dentro | 5 vezes por segundo, e na hora quando o alvo cai, some ou ele apanha | todo quadro |
| Fora da vista, só entre criaturas, ou contra lobo de guarda, mascote e boi | uma vez por segundo, em rodízio | uma vez por segundo, com o tempo acumulado |

O resultado médio é o mesmo; só o instante varia até 1 s. Luta com aldeão nunca desce de ritmo, então a regra de que cidade e posto valem por inteiro continua. Isto abre uma exceção pequena ao que `OTIMIZACAO-analise.md` diz na seção 4 (não simular menos quem está fora da tela), pedida pelo Felipe depois daquele texto. Os testes de regra rodam sem câmera e usam sempre o ritmo cheio.

**Prioridade de quem luta.** Decisão do Felipe (26/12): quem está lutando "não pode esperar nadinha pra tomar decisões" e tem prioridade no processamento.

- **Faixas da fila de decisões e caminhos:** 1) em luta, fugindo, socorrendo ou dentro de área marcada; 2) ordem direta do jogador; 3) a caminho da luta (convocado, ronda); 4) o resto da vila. A faixa 1 não passa pelo limite por quadro: é atendida no mesmo quadro ou no seguinte. As outras dividem o que sobra.
- **Se faltar tempo no quadro, quem cede é a faixa 4:** a escolha de tarefa da vila atrasa enquanto há luta à vista.
- **Andar em luta não usa a busca de caminho longa.** Perto do inimigo (até uns 16 blocos) o lutador anda por passo direto e por um campo de distâncias local, feito uma vez por alvo e usado por todos que vão até ele. A busca completa fica para quem está longe ou sem linha até o alvo, e o caminho antigo vale enquanto a nova chega.
- **Sem caminho até o alvo:** troca de alvo no mesmo instante, em vez de parar e tentar de novo.
- **Reação por evento:** apanhar, ver o alvo cair, entrar em área marcada ou perder a arma acorda a decisão na hora, sem esperar a próxima vez. O "percebe em" da esquiva (3.15) é regra de jogo do nível da pessoa, e nunca atraso de processamento.
- **Meta:** decisão de quem luta em até 2 quadros em 99% dos casos, com 100 aldeões, 40 inimigos e a vila trabalhando ao mesmo tempo. O teste de carga mede isso.

---

## 7. Save, bancada e conferidor

### 7.1 Save

`CombatSave`, uma lista por lutador vivo: id da ficha e das camadas, `FighterId`, vida, fase, estados com quanto falta, recargas, golpe em preparação com lugar e quanto falta, marcas. Mais as áreas no chão. Quem o sistema dono guarda como número (salão descarregado, guardião fora da área) continua com ele, inclusive a vida.

- Tudo por texto do id. Ficha que sumiu ao carregar: a criatura não volta e o log diz qual foi.
- **Projétil no ar não é salvo**, como hoje com o virote.
- Sem compatibilidade com save antigo: a versão do save sobe e os mundos velhos são descartáveis.

### 7.2 Bancada

Entram na bancada que já existe (`DebugBench`, console no F10), numa família nova, `combate`:

| Comando | O que faz |
| --- | --- |
| `fichas` `[filtro=]` | lista as fichas carregadas |
| `ficha id=rubro` | mostra a ficha final, com a herança resolvida e de onde veio cada número |
| `fichas recarregar` | confere e troca as fichas com o jogo aberto |
| `fichas conferir` | roda o conferidor |
| `criar ficha=javali-rei [n=1] [camadas=] [em=]` | cria qualquer ficha (os nomes atuais de `criar tipo=` continuam) |
| `golpe id=rubro.mergulho [quem=] [em=]` | faz o lutador usar aquele golpe agora, com o aviso |
| `golpes livres sim` | sem recarga nem condição |
| `fase quem= id=furia` | força a fase |
| `estado id=veneno-de-aranha em= [seg=]` | aplica um estado |
| `duelo a=guarda b=lobo [n=20]` | luta sem desenho e diz quem ganha, em quanto tempo, com que vida |
| `perigo` `[mostrar sim]` | as áreas marcadas agora, quem está dentro, quando cai, a saída reservada de cada um; `mostrar` as desenha |
| `conta de=lobo em=aldeao` | mostra a conta aberta, passo por passo da tabela 3.6 |

Uma cena nova em `Tools/cenas`: `combate-fichas.cena`, com captura de cada forma de aviso.

### 7.3 Conferidor

Uma função só (`SheetCheck.Run`), usada no carregamento, no comando e no teste `FichasTests` do `testar.ps1` (grupo novo `combate`). Diz arquivo, linha, id e o que esperava.

| Erro (a ficha não carrega) | Aviso (carrega e lista) |
| --- | --- |
| Campo desconhecido ou obrigatório ausente | Vida fora de 1 a 2 000; ataque acima de 20; defesa acima de 10 |
| Id repetido, com maiúscula ou acento | Golpe por fração que tira mais de 60% |
| Referência que não existe: golpe, estado, ficha, item, lado, cérebro, condição, gancho | Golpe forte sem aviso |
| Herança em círculo ou com mais de dois níveis | Golpe que ninguém usa |
| Número negativo, `NaN`, tempo ou alcance zero onde não pode | Alcance maior que 40 ou menor que o raio do corpo |
| Invocação que chama a si mesma, ou sem teto | Modelo, animação ou som que falta |
| Bloco `herdado` em ficha nova | Quantos campos `herdado` ainda existem |

Se as fichas do jogo falharem ao abrir, o jogo para no menu com a lista de erros. Começar sem combate estragaria a partida em silêncio.

---

## 8. Migração

Um **lote** é um commit testado e jogável. Regra geral: em cada fase, o código antigo e o novo não ficam os dois ligados para o mesmo lutador.

**A ponte.** Enquanto um lutador não migrou, um adaptador pequeno por tipo (`Raider`, `WildAnimal`, `VolcanoCreature` e os outros) o põe no índice com posição e raio, e recebe dano e empurrão calculados pelo código novo. É o que permite às asas do Rubro empurrar orcs já na Fase 2, e ao guardião do pacto bater em orc na Fase 3. Cada adaptador some na fase do seu tipo, e nenhum sobra ao fim da Fase 6.

### 8.1 Como provar que ficou igual

1. **Tabela de golpes.** Antes de mexer, copiar as contas antigas, uma a uma, para `Tests/Legado/LegacyCombat.cs`, só como aritmética. O teste cruza todo atacante com todo alvo e todas as combinações de peça, qualidade, poção, marca, forma e "Defender-se" e compara com `CombatMath.Resolve`. Diferença relativa máxima: 0,00001.
2. **Cenas fixas.** Rodar o jogo antigo com relógio fixo (30 passos por segundo, e 4 para as lutas longas) e gravar em `Tests/Ouro/*.json` cada golpe, queda, morte, especial (começo, lugar, fim) e a vida final. O jogo novo tem de repetir: mesmos eventos, na mesma ordem, com diferença de até 1 passo no tempo e 0,5% na vida.
3. **Os testes de hoje** de cada criatura passam sem mudar o que eles afirmam. Muda só como leem a vida.

| Cena | O que cobre |
| --- | --- |
| C1 Rubro caído, 6 guardas, 2 arqueiros | mordida, cauda, cone, dano contínuo, fuga em 25% |
| C2 Rubro atacando a vila, com balista | passagens, 120 de dano, queda |
| C3 Rubro em Fúria, mesma semente | sequência dos especiais, rastro, medo, asas |
| C4 Rubro preso no ninho | morte, 8 escamas e crânio |
| C5 Errante ferido e no pouso | três passagens, mordida |
| C6 Guardião em Hostil, Arisca e no pacto | golpe, desarme, luta com orc |
| C7 a C10 Uma de cada região | vulcão, maciço, pântano, caverna |
| C11 Matilha, urso, javali, lobo de guarda, boi | fauna |
| C12 Bando misto contra guardas, milícia, civil e balista | orcs, máquinas, soldado inimigo |
| C13 Mago: lança e muro | dano direto |

As esquisitices de 2.4 entram nas cenas de propósito, para o bloco `herdado` ser provado também.

### 8.2 As fases

| Fase | O que entra | O que se joga ao fim | O que se apaga | Tamanho |
| --- | --- | --- | --- | --- |
| **0. Ouro** | `LegacyCombat`, as 13 cenas gravadas, medida de tempo da luta de hoje | Igual | Nada | 1 lote |
| **1. Base** | Carregador, conferidor, blob, `CombatMath`, índice, golpes, estados, aviso genérico, bancada. Um boneco de treino só da bancada (`criar ficha=boneco`) | Igual; pela bancada, qualquer forma e efeito contra o boneco | Nada | 4 lotes |
| **2. Rubro e errante** | Fichas `rubro` e `errante`, entidade com corpo, cérebros, classes e armas da vila como ficha | As duas lutas iguais, com números editáveis | `DragonFuryRules`; `DragonSystem.GroundFight`, `Wound`, `Cone` e a parte de dano de `Breath`; `DragonFury.Choose`, `Resolve`, `DiveStrike`, `Explode`, `Intimidate`, `WingBlast`; `DragonDread`, `DragonFireTrail`, `DragonMagmaMark`; `WanderingDragon.Ground`; o `switch` de `DragonFuryRenderSystem` | 3 lotes |
| **3. Guardião** | Ficha `guardiao`, desarme, guardião do pacto | Floresta igual | `AncientForestSystem.TakeHits` e `Hurt`, o dano de `Defend`, `Disarmed` | 1 lote |
| **4. Criaturas dos lugares** | Vulcão e maciço num lote; pântano e cavernas em outro | Regiões iguais | `Wound`/`TakeBlows` de `Massif.cs` e `VolcanoLife.cs`; `Hurt`/`TakeHits` do pântano; `Hurt` e o dano de `Creatures` da caverna; `SpiderPoison`, `SalamanderBurn`, `Tongued`; as constantes de vida, ataque e defesa | 2 lotes |
| **5. Fauna** (feita antes da 2, em 26/12: predadores e presas; faltam mascote e as fichas do lobo de guarda e do boi) | Lobo, urso, javali e variantes, lobo de guarda, mascote, boi. O movimento segue em `WildMovementJob` | Bichos iguais | O dano dentro de `WildMovementJob`, o trecho de ferimento de `WildFaunaSystem`, `GuardWolves.Fight`, `OxenFightBack`, `s_foes`, a grade própria da fauna | 2 lotes |
| **6. Orcs, vila, máquinas e Mago** | Orcs e soldados como ficha e camadas; balista e catapulta como projétil; lança e muro | Ataque à vila, posto, estrada e acampamento iguais | O dano de `UpdateRaiders`, `HitBystander`, `_aim`, `_engineHit`, `_better`; `War.RaiderAttack` e `RaiderDefense`; `Combat.Attack`, `Defense`, `Raider*`, `Engine*`; `Ballistas` dos dragões; `FireMages.Lance` e `HurtCrossers` | 3 lotes |
| **7. Faxina e correções** | As diferenças que o Felipe aprovar, um commit por grupo, cada um com a tabela antes e depois | A luta com as correções | O bloco `herdado`, `LegacyCombat`, as cenas de ouro (regravadas uma vez e mantidas como guarda) | 2 lotes |

São **8 fases, 18 lotes**, mais 3 lotes das brigas entre criaturas (3.14) e 2 da esquiva e dos papéis na luta (3.15 e 3.16). Depois delas vêm as mecânicas novas, cada uma com a própria especificação: grande guardião, seis espaços, lendárias e clãs. O grande guardião pode entrar logo depois da Fase 3 se o Felipe quiser vê-lo antes, porque não depende das fases 4 a 7.

**Junto com a frente dos orcs.** O ramo muda o cerco, a rota e o lugar do acampamento. Do combate, só mexe em volta da conta. O `Raider.Siege` e o `Siege.cs` dele não são tocados aqui. A Fase 6 só começa com aquele ramo integrado.

---

## 9. O que vem depois, em fichas de exemplo

Os números desta seção são pontos de partida para teste. As direções vêm de `MECANICAS-APROVADAS-ASTRA.md` e `CLAS-ORCS-direcao.md`, que na data deste documento têm a versão completa só na pasta principal do projeto (seção 10.2, risco 8).

### 9.1 O grande guardião ancestral

Aprovado: um por floresta, junto à árvore-mãe, 600 de vida, terremoto em área, raízes que imobilizam, casca regenerativa, segunda fase Fúria Ancestral, e aliado contra o dragão. A dificuldade em Hostil deve ficar perto da do Rubro.

```json
{
  "id": "grande-guardiao", "base": "guardiao", "nome": "Grande guardião", "cerebro": "grande-guardiao",
  "vida": 600, "ataque": 6, "defesa": 3, "corpo": { "raio": 1.8, "passo": 1.2 },
  "resistencias": { "fogo": 1.5 }, "imune": ["veneno", "sangramento", "medo"],
  "regenera": { "sem_apanhar_ha": 8, "fracao_por_segundo": 0.015, "para_com": ["fogo"] },
  "golpes": ["guardiao.pancada", "guardiao.desarmar", "grande-guardiao.terremoto", "grande-guardiao.raizes"],
  "fases": [ { "id": "furia-ancestral", "gatilho": { "vida_ate": 0.5 }, "uma_vez": true,
    "aviso": "O grande guardião entrou em Fúria Ancestral!", "recarga_x": 0.6, "usa": "grande-guardiao.terremoto" } ],
  "definicoes": [
    { "id": "grande-guardiao.terremoto", "nome": "Terremoto", "quando": { "alvos_no_raio": { "n": 2, "raio": 8 } },
      "aviso": { "segundos": 2.5 }, "recarga": 18, "forma": { "tipo": "circulo", "centro": "eu", "raio": 8, "altura": 3 },
      "efeitos": [ { "tipo": "dano", "peso": 2.5 }, { "tipo": "empurrar", "blocos": 2 }, { "tipo": "estado", "estado": "lento", "segundos": 4 } ] },
    { "id": "grande-guardiao.raizes", "nome": "Raízes", "quando": { "alvo_ate": 14 },
      "aviso": { "segundos": 2 }, "recarga": 15, "forma": { "tipo": "circulo", "centro": "alvos", "quantos": 3, "raio": 1.5, "altura": 3 },
      "efeitos": [ { "tipo": "estado", "estado": "preso", "segundos": 4 }, { "tipo": "dano", "peso": 1 } ] }
  ]
}
```

- Peças novas: os estados `lento` e `preso`, e `para_com` na regeneração. `regenera` já serve ao troll.
- Em código (cérebro): dormir junto à árvore-mãe, acordar pelo Favor, em Arisca só liberar o desarme, e o chamado como aliado. Como aliado é a mesma ficha com o lado trocado para `vila`, então ele e o Rubro se enfrentam sem conta nova.
- "Perto do Rubro" vira teste: com o mesmo grupo, o tempo até vencer e o número de caídos ficam a até 25% dos do Rubro no chão, em Fúria.
- Custo, Favor e recarga do chamado seguem sem decisão (LACUNAS F-015).

### 9.2 Os seis espaços de equipamento

Arma, mão livre, cabeça, corpo, acessório e ferramenta. Cada item é uma linha:

```json
[
  { "id": "espada-de-ferro", "item": "Sword", "espaco": "arma", "classes": ["guarda"], "ataque": 4.5, "alcance": 1.7 },
  { "id": "lamina-estelar", "item": "StarBlade", "espaco": "arma", "classes": ["guarda"], "ataque": 6.5, "alcance": 1.7 },
  { "id": "besta", "item": "Crossbow", "espaco": "arma", "classes": ["arqueiro"], "ataque": 2.5, "alcance": 9, "atira": true },
  { "id": "elmo", "item": "Helmet", "espaco": "cabeca", "defesa": 1.5 },
  { "id": "armadura-de-escamas", "item": "ScaleArmor", "espaco": "corpo", "defesa": 3, "resistencias": { "fogo": 0.5 } }
]
```

Os campos `Helmet`, `Vest`, `Scales`, `StarBlade`, `Longbow` de `Equipment` e o `Villager.IronSword` viram seis referências a peças com autor e qualidade. Flecha de obsidiana e espada de aço negro (D30) passam a ser duas linhas. Com peça por espaço, a qualidade pode multiplicar **só o que a peça dá**, o que resolve D22 e muda números: vai com tabela de antes e depois.

### 9.3 As lendárias

Uma por aldeão, um destino por vez. O que é efeito de luta vira ficha, com três peças novas: o **gatilho** (`ao_ser_ferido`, `ao_matar`, `ao_acertar`, `vida_ate`), a **aura** e o efeito `fome`:

```json
{ "id": "machado-da-furia", "espaco": "arma", "lendaria": true, "ataque": 6, "alcance": 1.7,
  "gatilhos": [ { "quando": { "vida_ate": 0.5 }, "estado": "furia-do-machado" } ] }
{ "id": "cutelo-insaciavel", "espaco": "arma", "lendaria": true, "ataque": 5.5, "alcance": 1.7,
  "gatilhos": [ { "quando": "ao_matar", "efeitos": [ { "tipo": "curar", "fracao": 0.15 }, { "tipo": "fome", "valor": 0.1 } ] } ] }
{ "id": "coroa-do-conquistador", "espaco": "cabeca", "lendaria": true,
  "aura": { "raio": 10, "quem": "aliados", "estado": "inspirado" }, "ao_cair": "abalar-tropa" }
```

Olho do Reflexo (copia habilidade) e Cetro do Fascínio (encanta inimigo) pedem código próprio. Cofre da Cobiça e Coração Mecânico não são de luta.

### 9.4 Clãs orcs

O orc nasce como base mais camadas: **classe**, **clã** e **patente**.

```json
{ "id": "classe.berserker", "vida_x": 1.2, "ataque_x": 1.25, "golpes": ["orc.machadada", "berserker.furia"] }
{ "id": "cla.presa-rubra", "lado": "orcs", "cor": "vermelho", "emblema": "presas", "ataque_x": 1.1 }
{ "id": "patente.veterano", "vida_x": 1.4, "defesa": 0.5, "porte": 1.15 }
```

- **Xamã:** cura e fortalecimento são `circulo` sobre `aliados` com `curar` e `estado`.
- **Tamborileiro:** `aura` de coordenação. **Domador:** `invocar` com teto, usando a ficha do lobo.
- **Lanceiro, arqueiro, demolidor, porta-escudo:** alcance, `projetil`, força de cerco e defesa.
- **Senhor da Ira:** investida em linha com `ao_bater: atordoado` só contra pedra, a mesma peça do javali-rei.
- **Guerra entre clãs:** cada clã é um sublado, e a tabela de lados diz quem ataca quem.
- **Em código:** Inveja (copia benefício), Luxúria (ilusão e foco), Avareza (peso do saque), Gula (consumir provisões).

### 9.5 Vilas inimigas

```json
{ "id": "soldado", "nome": "Soldado", "lado": "inimigos", "cerebro": "orc", "vida": 24, "ataque": 3, "defesa": 1.5, "golpes": ["soldado.espada"] }
{ "id": "camada.elmo", "defesa": 1.5 }
```

A vila com prosperidade 0,6 ou mais põe a camada `elmo`, como hoje. As sete temáticas entram como camadas de aparência e, se o Felipe quiser, com um golpe próprio cada.

---

## 10. Aceite, riscos e decisões

### 10.1 Critérios de aceite

1. `FichasTests` carrega todas as fichas sem erro. Trocar um nome por um que não existe, apagar um campo obrigatório ou escrever um campo desconhecido falha com arquivo, linha e id.
2. A tabela de golpes compara `CombatMath.Resolve` com cada conta antiga, com diferença relativa de até 0,00001, incluindo as esquisitices de `herdado`.
3. As 13 cenas repetem os eventos do jogo antigo, na mesma ordem, com até 1 passo de diferença no tempo e 0,5% na vida final.
4. Mudar a largura do mergulho no arquivo e rodar `fichas recarregar` muda a faixa desenhada e quem é atingido no mergulho seguinte, sem recompilar. Funciona também no jogo gerado.
5. `fichas recarregar` com uma ficha quebrada mantém a luta em curso e mostra o erro.
6. O javali-rei funciona só com o arquivo dele: avança, empurra, fica atordoado na parede, chama dois javalis uma vez com metade da vida e larga o saque.
7. Todo golpe com aviso só faz efeito no fim dele. Quem sai da área antes não é ferido. A área desenhada é a mesma da conta.
8. Salvar no meio de um aviso, com estados, recargas, área no chão e fase ligada, e carregar: tudo continua do mesmo ponto.
9. A mesma cena com a mesma semente dá o mesmo resultado em três rodadas, com 1 e com 8 threads.
10. `criar ficha=` cria todas as fichas da lista e `golpe id=` usa todos os golpes, sem exceção no log.
11. Com 100 aldeões e 40 inimigos lutando à vista, no jogo gerado, os números da tabela da seção 6 são atingidos ou o relatório diz qual faltou e por quanto. Zero alocação por quadro.
12. Um aldeão visível reage no quadro seguinte a apanhar. Uma luta entre criaturas fora da vista termina com o mesmo vencedor que à vista em pelo menos 95 de 100 duelos com sementes diferentes.
13. Nenhum "Burst error" no log de nenhuma fase.
14. Ao fim da Fase 6, buscar `Combat.WoundRate` e `Combat.Hit` no código do jogo só acha `CombatMath`. Só ele escreve vida por causa de golpe.
15. Ao fim da Fase 7, o conferidor mostra 0 campos `herdado`, ou só os que o Felipe mandou manter, já com nome próprio.
16. Os testes de dragão, Fúria, floresta, pântano, caverna, maciço, fauna, mascote, acampamento, posto, emboscada e milícia passam com as mesmas afirmações de antes.

### 10.2 Riscos

| # | Risco | O que fazer |
| --- | --- | --- |
| 1 | "Igual" falhar por ordem de golpes no mesmo quadro, sobretudo na Fúria, que sorteia por contador | Gravar o ouro antes, copiar a ordem de 3.12, manter o mesmo hash e os mesmos sais |
| 2 | Conflito com a frente dos orcs em `Defense.cs` | Só começar a Fase 6 com ela integrada; fases 0 a 5 mal tocam no arquivo |
| 3 | Virar um sistema que prevê tudo | Seção 4; peça só entra com a ficha que a usa |
| 4 | A Fase 1 ser grande e não mostrar nada | A bancada com o boneco de treino já permite ver cada peça |
| 5 | Erro de digitação chegar ao jogador | Conferidor no teste e ao abrir o jogo |
| 6 | Código gerenciado escapar para o Burst | Blob só com números; critério 13 |
| 7 | Jogador editar as fichas do jogo gerado | Aceitar: é um jogo de um jogador só. O save guarda se as fichas eram as originais, para entender um relato de erro |
| 8 | Direção aprovada fora do git: `CLAS-ORCS-direcao.md` e o trecho do grande guardião em `MECANICAS-APROVADAS-ASTRA.md` não estão em nenhum ramo local | Pôr os dois no git antes das mecânicas novas |

### 10.3 Decisões do Felipe

**Respondidas em 26/12:** 1, 2, 3 e 5 como recomendado. A 4 mudou: **as criaturas brigam entre si**. Palavras dele: "eu quero que sim, elas briguem.. quero ver um lobo mordendo o cervo e tudo mais". O desenho está na seção 3.14.

| # | Pergunta | Recomendado (o que o arquivo assume) |
| --- | --- | --- |
| 1 | As diferenças marcadas E e B em 2.4 devem ser corrigidas? | Sim, na Fase 7, em grupos (a D22 espera os seis espaços) e com a tabela de antes e depois. Vantagem para o jogador: armadura, lâmina estelar, veneno e milícia passam a valer contra tudo. Lobo e urso ganham um pouco de ataque para não ficarem fáceis demais. |
| 2 | Depois da migração, guarda e orc continuam perdendo vida aos poucos enquanto estão perto, ou passam a trocar golpes marcados, com animação e som a cada acerto? | Golpes marcados, com o mesmo dano médio. A luta fica mais legível. Só depois da Fase 7. |
| 3 | O errante continua mais simples que o Rubro (sem cauda, sem sopro no chão, sem crânio)? | Continua. É visita de 4 dias, e a ficha permite mudar depois. |
| 4 | Feras, orcs e criaturas devem brigar entre si? | **Sim (decisão dele, contra a recomendação).** Ver 3.14. |
| 5 | A dificuldade Desafiadora deve deixar os golpes inimigos mais fortes? | Não. Continua mudando quantos vêm e com que frequência, que o jogador enxerga melhor. |
