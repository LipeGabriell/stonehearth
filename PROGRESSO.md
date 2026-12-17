# Acompanhamento do Aconchego

## No projeto Unity · depois do último executável

- [x] `b802498` · Pausar mantém o progresso e protege a obra ao descartar plantas. A ficha mostra estoque e custo quando falta material. 35 testes passaram em EditMode.
- [x] `1ebf1de` · Setas ao lado do retrato percorrem os moradores em ordem alfabética. Avançar e voltar passaram em PlayMode. Captura conferida em 1600 × 900.
- [x] Cora chega a partir das 9h do primeiro dia com 6 toras ou 8 pães. No segundo dia, a partir das 9h, pede 3 toras do estoque por 12 moedas. Dá para recusar sem penalidade.

## Disponível para testar

**Windows · 17/12/2026** — [Aconchego.exe](Builds/TesteConstrucao/Aconchego.exe) na máquina local. Perfil Final, 113 MB, código do commit `188c607`. Mantenha os arquivos vizinhos ao executável. A build não está no Git. A inicialização em segundo plano permaneceu ativa por 18 segundos sem exceção no log. Falta uma partida manual completa.


**1d29720** · 59 testes em EditMode passaram na cópia isolada do projeto.

- [x] Piso, paredes e cobertura conectados no mesmo projeto. Quinas compartilhadas contam uma vez.
- [x] Construtor busca material, anda até o alvo e trabalha dentro do alcance. Sem ele a obra espera.
- [x] Mirar no alto das paredes planejadas. Clique para cobrir o retângulo ou arraste para definir outra área.
- [x] Fichas, caça, orcs, fauna, estoque, primeiros lotes Burst, postos e progressão regional integrados.

**188c607** · 80 testes de EditMode passaram. Na interface, seis cenários foram capturados em PlayMode. Depois de corrigir sobreposições, os três cenários repetidos também passaram. A cópia de testes fica separada do editor de trabalho.

- [x] Menu de construção sem avisos cobrindo os botões. Conferido em captura de 1600 × 900.
- [x] Reconhecer o cômodo desenhado à mão e preservar portas e janelas no save.
- [x] Guiar o começo da partida com atalhos opcionais e premiar a primeira colheita real.

## Evidências locais

- [Menu de construção](Captures/H1/build-menu.png)
- [Ficha sem caçador](Captures/H1/game-deer.png) e [com caçador](Captures/H1/game-hunt.png)
- [Modelos articulados](Captures/H1/animals-assembled.png)
- [Mapa da vila](Captures/H1/neighbors-map-contact.png)

## Em validação

- [x] Gerar executável em uma pasta separada e verificar inicialização.
- [ ] Investigar o aviso do Unity sobre alocações persistentes ao encerrar o editor de testes.

## Como repetir a verificação

Abra o PowerShell na pasta do jogo. Cada rodada usa uma cópia nova em Temp. O script imprime a pasta onde ficam log, relatório XML e capturas. As cópias podem ocupar bastante espaço por causa da Library do Unity.

```powershell
.\Tools\build\testar.ps1 -Grupo construcao
.\Tools\build\testar.ps1 -Grupo interface
.\Tools\build\testar.ps1 -Grupo desempenho
```

Use `-Listar` para conferir os filtros sem abrir o Unity. A rodada de 80 testes incluiu cenários extras de caça, cidades, regiões, postos, agricultura e sociedade.

## Próximas etapas

1. Jogar os dois primeiros dias até a primeira casa. Conferir se o jogador entende quando faltam materiais, acesso ou mão de obra. Testar uma casa irregular, duas casas geminadas, expansão de uma obra concluída e controles em telas menores.
2. Revisar as demais telas, começando pelos avisos e ações desabilitadas. Medir construção, busca de materiais e rotas simultâneas na cidade grande.
3. Completar o ciclo de caravanas e os eventos territoriais. Revisar governo e gargalos de produção antes de ampliar as regiões fantásticas.

## Escopo dos horizontes

| Horizonte | Já integrado | Pendente |
| --- | --- | --- |
| 1 | Caça, peles, predadores, patrulhas, acampamento, estandarte, ferramentas de ferro | Mais rotas em lote, rotinas de acampamento e testes de equilíbrio |
| 2 | Postos, entregas, relevo para carroças, vizinhos, seca e doença no rebanho | Caravanas com escoltas e emboscadas, domesticação, revisão completa dos ofícios |
| 3 | Linhagens, méritos, governo e Centro Regional | Gestão de gargalos e visualização política completa |
| 4 | Exploração de cavernas, cultivo e encosta gelada | Floresta, pântano, ruínas, vulcão, dragão e eventos mundiais |

Ver [como jogar](COMO-JOGAR.md), [revisão das decisões](DIRECAO_DE_ALINHAMENTO.md) e [medições do Unity](AUDITORIA_DOTS.md).
