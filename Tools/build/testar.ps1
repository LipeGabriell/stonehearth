# Testes de regressao em copia isolada. Pode rodar com o projeto aberto no editor.
[CmdletBinding()]
param(
    [ValidateSet('construcao','interface','hud','desempenho','h2','arte','nevoa','mundo','medidas','vulcao','rota','eventos','fogueira','fogueira-telas','mascote','mascote-telas','bancada','combate','cena','defeitos','mapa','mapa-telas','animais','animais-telas','carroca','carroca-telas','oficios-telas','cidade-telas','moradores-telas','ficha-telas','construir-telas','colocar-telas','zonas-telas','partida-geo','fichas','inicio-telas','magias','magias-telas','magias-cena','desenho','janelas','tudo')]
    [string]$Grupo = 'construcao',
    # Grupo cena: nome em Tools/cenas (sem .cena), caminho de um .cena, lista separada por virgula, ou 'todas'.
    [string]$Cena = 'todas',
    # Grupo cena: para onde copiar capturas e despejos (padrao: Captures/cenas na worktree deste script).
    [string]$Saida = '',
    # So no h2: de 1 a 4 roda um quarto (de 16 a 22 minutos cada, em vez de 80); as quatro juntas sao o h2 inteiro.
    [ValidateRange(0,5)][int]$Parte = 0,
    # Testes avulsos no lugar dos do grupo: 'CartTests;VillagerTests.Wolf' (o grupo ainda diz o modo).
    [string]$Filtro = '',
    # Nome de produto descartavel: as preferencias (teclas, volumes) ficam fora das de quem joga. O mesmo perfil em
    # duas rodadas confere o que sobrevive a reiniciar. Exemplo: aconchego-teste-atalhos-1.
    [ValidatePattern('^(aconchego-teste-[a-z0-9-]+)?$')][string]$Perfil = '',
    # Apaga o que a vaga ja tinha importado e comeca do zero (uns 14 minutos a mais). Uma rodada por entrega.
    [switch]$Limpa,
    # O codigo C# otimizado, como no jogo montado (o editor o roda sem otimizar): para medir tempo de codigo.
    [switch]$Otimizado,
    [switch]$Listar
)
$ErrorActionPreference = 'Stop'
$Repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Version = (Get-Content -LiteralPath (Join-Path $Repo 'ProjectSettings\ProjectVersion.txt') -TotalCount 1).Split(' ')[1]
$Editor = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$Version\Editor\Unity.exe"
$Cases = switch ($Grupo) {
    'construcao' {
        'ConstructionAndMechanicsTests'
        # Acesso: nada com custo fica sem botão.
        'PlaceCatalogTests'
        'VillagerTests.Access_'
        'VillagerTests.Equip_'
        'VillagerTests.ManualHouse'
        'VillagerTests.StartingGrain'
        'VillagerTests.Villagers_BuildAHouse'
        'VillagerTests.StoppingBuilding'
        'VillagerTests.Windows_Go'
        'VillagerTests.AFinishedHouse'
        'GameSaveTests'
        # A velocidade tem uma fonte só (e ninguém multiplica duas vezes).
        'VelocidadeRegraTests'
    }
    'tudo' { '' }
    # BASE-6: o conferidor, o retrato dos catalogos e o que as fichas de conteudo dizem.
    'fichas' { 'FichasTests'; 'FichasDeConteudoTests'; 'ReceitasTrancadasTests'; 'CatalogosTests'; 'ErrosDeConteudoRegrasTests'; 'ExplorationAndStatsTests' }
    # EXTRA-2: a rodada curta da rota por pontos (o h2 e o desempenho inteiros as incluem).
    'rota' {
        'RouteTests'
        'RoutePerformanceTests'
        'VillagerTests.Assault_'
        'VillagerTests.Patrols'
        'VillagerTests.PatrolRoute'
        'TravelTests'
        'CartHallTests'
    }
    # EXTRA-4: a pintura do mapa, os pinos, chamar de volta (e a luta largada); as telas em mapa-telas.
    'mapa' { 'MapTests'; 'MapPerformanceTests'; 'RecallTests'; 'CityTests.TheTaxCartCalledBack_PutsTheTaxBackInTheCoffer' }
    # EXTRA-8: o estado da carroça, a quebra, o remendo, o conserto e as ordens; as telas em carroca-telas.
    'carroca' { 'CartWearTests'; 'CartTests'; 'CartHallTests' }
    'carroca-telas' { 'CartWearScreenTests' }
    'mapa-telas' { 'MapScreenTests' }
    # Bancada de depuracao: os comandos (ajuda, sem excecao, chave desligada, marca no save).
    'bancada' { 'DebugBenchTests' }
    # O que as cenas mostraram (specs/CENAS-relatorio.md): a rodada curta dos consertos.
    'defeitos' {
        'VillagerTests.Cenas_'
        'VillagerTests.Assault_'
        'VillagerTests.WithoutGuards'
        'VillagerTests.TwoGuards'
        'VillagerTests.AnOrc'
        'CartHallTests'
        'TravelTests'
        'OutpostRaidTests'
        'WorldEventTests'
        'DebugBenchTests'
    }
    # BASE-5: o combate por fichas. A regua (contas antigas, cenas de ouro), as fichas, a conta unica, os golpes.
    'combate' {
        'FichasTests'
        'CombatMathTests'
        'CombateTests'
        'CombateBancadaTests'
        'CorposTests'
        'VillagerTests.Corpos_'
        'VillagerTests.Esquiva_'
        'VillagerTests.Esquadrao_'
        'CombatePerformanceTests'
        # Fase 2: a vila diante das fichas, a caça e o território.
        'VillagerTests.Fichas_'
        'VillagerTests.Caca_'
        'VillagerTests.Territorio_'
        'VillagerTests.Wolf_'
        'VillagerTests.Predators_'
        'FaunaPerformanceTests'
        'LegacyCombatTests'
        'OuroDeCombateTests'
        'LutaDeHojePerformanceTests'
    }
    # Cenas roteirizadas da bancada (Tools/cenas/LEIA-ME.md): capturas e despejos para olhar.
    'cena' { 'SceneScriptRunner' }
    # O começo de uma partida na geração nova, em cada tamanho.
    'partida-geo' { 'GeoStartTests' }
    # H4-6: só o que a lava, o vulcão, o dragão e o Mago tocam (a rodada curta; o h2 inteiro os inclui).
    'vulcao' {
        'PlaceCatalogTests'
        'WaterSimulationTests'
        'SeaTests'
        'LavaTests'
        'LavaColonyTests'
        'DragonTests'
        'VolcanoRoadTests'
        'DragonTerritoryTests'
        'LavaPerformanceTests'
        # H4-6 Fúria Vulcânica (a segunda fase do dragão) e o custo dela por quadro.
        'DragonFuryTests'
        'DragonFuryPerformanceTests'
    }
    # Interface lote 2: a familia Oficios (pranchas oficios-*), as telas e os pedidos feitos por elas.
    'oficios-telas' { 'OficiosTelas'; 'GameDemoCapture.WorkshopRecipeMenu'; 'GameDemoCapture.TradesMenu' }
    # Interface lotes 3 a 5: a Cidade (com Vizinhos e Diario), os Moradores e a ficha do aldeao.
    'cidade-telas' { 'CidadeTelas'; 'GameDemoCapture.StuckPanel'; 'GameDemoCapture.NeighborsMap'; 'ErrosDeConteudoTelas' }
    'moradores-telas' { 'MoradoresTelas'; 'GameDemoCapture.CemMoradores' }
    'ficha-telas' { 'FichaTelas'; 'GameDemoCapture.VillagerSheet'; 'GameDemoCapture.VillagerSheetTabs'; 'GameDemoCapture.PetSheets'; 'GameDemoCapture.Lacunas_' }
    # Interface lotes 6 a 8: Construir, Colocar, e Colher com Zonas (com o mouse).
    'construir-telas' { 'ObrasTelas.Construir'; 'GameDemoCapture.BuildMenu'; 'ZoneMouseTests.DraftHandles' }
    'colocar-telas' { 'ObrasTelas.Colocar'; 'GameDemoCapture.PlaceMenu' }
    'zonas-telas' { 'ObrasTelas.Zonas'; 'GameDemoCapture.ZonesMenu'; 'GameDemoCapture.HarvestMenu'; 'ZoneMouseTests.Fences'; 'ZoneMouseTests.TheMouse' }
    'mascote-telas' { 'GameDemoCapture.PetSheets' }
    # Telas do Artista (28 a 30/12): abertura Atlas, mundos, preparativos, regiao, fundacao, ajustes, pausa, guia e versoes.
    'inicio-telas' {
        'GameDemoCapture.MainMenu_AndChoosingTheSettlers'
        'GameDemoCapture.MapaDeFundacao'
        'GameDemoCapture.ChoosingTheBannerSpot'
        'GameDemoCapture.PausaMarcador'
        'GameDemoCapture.LivrosDeSalvamento'
        'GameDemoCapture.AnotherMap_BeforeTheBanner'
        'GameDemoCapture.WorldGeneration_ShowsTheMapGrowing'
        'BannerStartTests'
    }
    # EXTRA-7: a compra de animais (regras, mascate, carroca, roubo, save) e as fichas deles.
    'animais' { 'CompraDeAnimaisTests'; 'AnimaisNaEstradaTests'; 'AnimaisTests'; 'HerdTests' }
    'animais-telas' { 'AnimaisTelas' }
    # EXTRA-13: as magias do Druida e do Mago (a rodada curta) e a aba Magias.
    'magias' { 'MagiasTests'; 'DragonTests.TheEmber'; 'DragonTests.TheLance'; 'DragonTests.TheDragonTheTreasure'
        'AncientForestTests.WolfForm'; 'AncientForestTests.OwlForm'; 'AncientForestTests.Grow_'; 'AncientForestTests.BelowZero'; 'AncientForestTests.SaveAndLoad'
        'OuroDeCombateTests'; 'DebugBenchTests' }
    'magias-telas' { 'MagiasTelas' }
    # As nove no jogo, para pôr ao lado das prévias, e o custo de seis ao mesmo tempo.
    'magias-cena' { 'MagiasCapture' }
    # EXTRA-3: a rodada curta do mascote (e o que ele toca: o lobo de guarda, a caça).
    'mascote' {
        'PetTests'
        'PetTravelTests'
        'PetPerformanceTests'
        'HerdTests'
        'VillagerTests.Wolf'
        'VillagerTests.HuntNeeds'
        'VillagerTests.Predators_'
    }
    # H4-7: os eventos mundiais (a rodada curta; o h2 inteiro os inclui).
    'eventos' { 'WorldEventTests'; 'WorldEventPerformanceTests'; 'GameSaveTests' }
    # EXTRA-10: a fogueira em níveis, as alianças e o troféu (a rodada curta; o h2 inteiro os inclui).
    'fogueira' { 'VillageFireTests'; 'TownTests'; 'SocietyTests'; 'LivesTests'; 'FrostTests'; 'GovernmentTests.FivePaths'; 'CityTests.WithTwoLinkedCities'
        'VillagerTests.AtNight_IdleVillagers'; 'VillagerTests.Installation_' }
    'fogueira-telas' { 'GameDemoCapture.FireSheetAndLevels' }
    # Arte aprovada: nada atravessa nada, e as capturas do lote integrado (specs/ARTE-controle.md).
    'arte' { 'AnimationClipTests'; 'ArteCapture' }
    # Quanto custa desenhar uma vila pronta, sistema por sistema.
    'desenho' { 'DrawingCostTests' }
    # Quanto custa cada janela aberta numa vila de sessenta pessoas.
    'janelas' { 'WindowCostTests'; 'WindowKeepTests' }
    'medidas' { 'TravelMeasures'; 'CartMeasures'; 'OrcCampReachMeasures'; 'OrcCampFarMeasures' }
    'nevoa' { 'FogCapture' }
    # BASE-4: tamanhos e planta do mundo (lento: 30 sementes de cada tamanho).
    'mundo' {
        'WorldPlanTests'
        # Garantias (22/12): todo objetivo possivel em toda semente, tamanho e relevo.
        'WorldGuaranteesTests'
        # 26/12: vizinhancas proibidas, agua e as pranchas.
        'WorldSenseTests'
        # A geracao nova: rios, vizinhancas, berco, platos, quedas, blocos, semelhanca entre mundos e rotas.
        'GeoWorldTests'
        'GeoRoutesTests'
        # H4-1: a camada profunda gerada.
        'DeepCaveGenerationTests'
        # H4-5: a floresta ancestral gerada.
        'AncientForestGenerationTests'
        'KarstTests'
        # H4-3: o maciço gelado gerado.
        'MassifGenerationTests'
        # H4-6: o vulcão gerado.
        'VolcanoGenerationTests'
        # H4-4: o pântano gerado.
        'SwampGenerationTests'
    }
    'h2' {
        'TownTests'
        # H3-2: vizinhos com moradores e diplomacia.
        'DiplomacyTests'
        'OutpostTests'
        'GameSaveTests'
        'SocietyTests'
        'VillagerTests.IdleVillager_TrainsAtTheDummy'
        'VillagerTests.SwitchingTrade'
        'VillagerTests.AnExperiencedMason'
        'VillagerTests.Deeds_'
        'VillagerTests.TradeTree'
        'VillagerTests.OnlyAnExpertGuard'
        'VillagerTests.GuardSword'
        'VillagerTests.AnArcher'
        'VillagerTests.ArcherCrossbow'
        'VillagerTests.CitizenSort'
        'VillagerTests.AGate'
        'VillagerTests.Designs_'
        'VillagerTests.ABallista'
        'VillagerTests.InPeace'
        'VillagerTests.Wolf'
        'VillagerTests.HuntNeeds'
        'VillagerTests.ACatapult'
        'VillagerTests.WallingIn'
        'VillagerTests.AnArcher_DoesNot'
        'VillagerTests.Banner_'
        'VillagerTests.ACaptor'
        'VillagerTests.ARansom'
        'VillagerTests.ALadder'
        'VillagerTests.Islands'
        'ConstructionAndMechanicsTests'
        'VillagerTests.Villagers_BuildAHouse'
        'VillagerTests.AFence'
        'VillagerTests.WithoutGuards'
        'VillagerTests.TwoGuards'
        'VillagerTests.AnOrc'
        'VillagerTests.ADefensive'
        'VillagerTests.Patrols'
        'VillagerTests.Predators_'
        'VillagerMovementTests'
        'ExplorationAndStatsTests'
        'StreamAnchorTests'
        'DroughtAndIllnessTests'
        'TravelTests'
        'SettlementTests'
        # H3-5: o movimento do estoque, a carga que espera, "acabando" e o save da aba Travando.
        'StockFlowTests'
        'OutpostLifeTests'
        'VillagerTests.Assault_'
        # O que a bancada de cenas mostrou: escada dentro da área da vila, cada um na sua célula, o leitor do mundo.
        'VillagerTests.Cenas_'
        'OrcCampTests'
        # 26/12: a distancia do acampamento no mundo de verdade.
        'OrcCampReachTests'
        'OrcClansTests'
        'OrcCampFarTests'
        'OrcCampWayTests'
        'ThreatTests'
        'VillagerTests.Threats_'
        'OrcCampTierTests'
        'LivesTests'
        'OrcPatrolTests'
        # H2-4: posto atacado, tomado e retomado.
        'OutpostRaidTests'
        # EXTRA-1: rebanho e fauna.
        'HerdTests'
        # H4-1: cavernas profundas (luz, vela, rastejante, sentinela, ruína, save).
        'DeepCaveTests'
        # H2-2: carroça, estrada, rampa, ponte, frente de obra, trilha.
        'CartTests'
        'CartHallTests'
        # H4-2: alquimia (frasco, poções, regras de uso, save).
        'AlchemyTests'
        # H2-6: milícia, engenheiro que monta e expedição em grupo.
        'MilitiaEngineerExpeditionTests'
        # H2-3: emboscada (bando de estrada, encontro, escolta, ajuda, caravana vizinha, save).
        'AmbushTests'
        # H3-1: cidade satélite e capital (carta, prefeito, lotes, ligada, imposto, save).
        'CityTests'
        # H4-3: montanhas congeladas (frio, Calor, nevasca, tenda, gelo, criaturas, save).
        'FrostTests'
        'MassifTests'
        # H4-6: lava (o passo comum com a água), vulcão, dragão e Mago de Fogo.
        'WaterSimulationTests'
        'SeaTests'
        'LavaTests'
        'LavaColonyTests'
        'DragonTests'
        'VolcanoRoadTests'
        'DragonTerritoryTests'
        # H4-6 Fúria Vulcânica: limiar, Ira, queda, ninho, fuga, avisos, magma, rastro, asas, rugido, sopro, save.
        'DragonFuryTests'
        # H4-5: floresta ancestral e o Druida (Favor, guardiões, pacto, rito, formas, poderes, save).
        'AncientForestTests'
        # EXTRA-13: níveis, modos, reserva, fogo perto da vila, preparo e save das magias.
        'MagiasTests'
        # H3-3: postura, caminhos e governo (tributo, feira, treino, decreto, assembleia, contratos, Conselho, reforma, save).
        'GovernmentTests'
        # H4-4: pântano corrompido (lama, passadiço, resina, mancha, marcos, Miasma, podridão, criaturas, bruxa, receitas, save).
        'SwampTests'
        # EXTRA-3: o mascote (adotar, seguir, dormir, brincar, comer, perigo, herança, viagem, o lobo do Caçador, save) e a viagem de verdade.
        'PetTests'
        'PetTravelTests'
        # EXTRA-2: rota por pontos (trechos, ponto inalcançável, linha guardada, volta, corte, mudar na estrada, save).
        'RouteTests'
        # Lote 1 de Ofícios: cinco níveis, qualidade, autoria, pedido Automático ou de um artesão.
        'OficiosTests'
        # H4-7: eventos mundiais (erupção, surto e semente, dragão errante, migração, meteoros, astrolábio, save em cada fase).
        'WorldEventTests'
        # Acesso: toda peça e todo bloco com custo num menu; aço negro, flecha, cinza e madeira ancestral com efeito.
        'PlaceCatalogTests'
        'VillagerTests.Access_'
        'VillagerTests.Equip_'
        # 22/12: nenhuma construcao deixa a vila fora de alcance (muros, fossos, pilar, enterrado, pecas).
        'SiegeTests'
        # EXTRA-10: a fogueira em níveis, as alianças e o troféu da galhada branca.
        'VillageFireTests'
        # BASE-6, seção 6: os erros de conteúdo e as varreduras (pensamentos, itens, lava, roupa, texto usado como regra).
        'ErrosDeConteudoTests'
        'ErrosDeConteudoRegrasTests'
        # BASE-6: o conferidor das fichas e o retrato de todos os catalogos.
        'FichasTests'
        'FichasDeConteudoTests'
        'ReceitasTrancadasTests'
        'CatalogosTests'
        # EXTRA-4: a pintura do mapa, os pinos, quem vê os outros, chamar de volta, largar a luta, save.
        'MapTests'
        'RecallTests'
        # EXTRA-8: a carroça que quebra.
        'CartWearTests'
    }
    # Interface: a rodada curta do HUD B (estandartes, tecido, alertas) e do menu de Ofícios.
    'hud' {
        'GameDemoCapture.HudB'
        'GameDemoCapture.AvisosInteiros'
        'GameDemoCapture.TradesMenu'
    }
    'interface' {
        'GameDemoCapture.BuildMenu'
        'GameDemoCapture.PlaceMenu'
        'GameDemoCapture.NeighborsMap'
        'GameDemoCapture.DefenseMenu'
        'GameDemoCapture.MainMenu_AndChoosingTheSettlers'
        'GameDemoCapture.PausaMarcador'
        'GameDemoCapture.VillagerSheet'
        'GameDemoCapture.VillagerSheetTabs'
        'GameDemoCapture.WildAnimalSheet'
        'GameDemoCapture.PetSheets'
        'GameDemoCapture.PenWindow'
        'GameDemoCapture.OutpostWindows'
        'GameDemoCapture.WeatherCorner'
        'GameDemoCapture.CampSheet'
        'GameDemoCapture.BannerLands'
        'GameDemoCapture.StuckPanel'
        # O que a bancada de cenas mostrou: cartões inteiros, o canto do tempo em dia, a carroça sem rampa.
        'GameDemoCapture.AvisosInteiros'
        # Tetos altos: 100 na lista de Moradores e uma cidade de 40.
        'GameDemoCapture.CemMoradores'
        # Interface lote 1: HUD B e o menu de tecido (pranchas hud e oficios-menu).
        'GameDemoCapture.HudB'
        'GameDemoCapture.TradesMenu'
        # Interface lote 2: a familia Oficios.
        'OficiosTelas'
        'GameDemoCapture.WorkshopRecipeMenu'
        # Interface lotes 3 a 5.
        'CidadeTelas'
        # EXTRA-7: a compra de animais.
        'AnimaisTelas'
        'MoradoresTelas'
        'FichaTelas'
        # Interface lotes 6 a 8.
        'ObrasTelas'
        'ZoneMouseTests'
        'MagiasTelas'
        # 0,5×, 1×, 2×, 3× e a pausa, no jogo de verdade.
        'VelocidadeTests'
        # EXTRA-2: a ficha do caminho (prancha Caminho-B).
        'GameDemoCapture.RouteSheet'
        # F-016: a ruina com o que sobrou, Buscar ou Ignorar.
        'GameDemoCapture.RuinChoiceWindow'
        # EXTRA-10: a ficha da fogueira e os quatro níveis no mundo.
        'GameDemoCapture.FireSheetAndLevels'
        # Lacunas (specs/LACUNAS.md): o Reinado na ficha e o F3 fora do HUD.
        'GameDemoCapture.Lacunas_'
        # BASE-6, seção 6: armazém, estoque da Cidade, ficha de doente, avisos, lampião de cristal.
        'ErrosDeConteudoTelas'
        'ErrosDeConteudoLuzTests'
        # As luzes do fogo e da noite (specs/ILUMINACAO.md).
        'IluminacaoTests'
        # EXTRA-4: o minimapa nas duas escalas, recolhido e com ficha, o mapa grande, a ficha do grupo.
        'MapScreenTests'
        # EXTRA-8: a ficha da carroça gasta, quebrada e no conserto, o pino e o aviso.
        'CartWearScreenTests'
    }
    'desempenho' {
        'GameScenarioTests.TwelveVillagers_StayWithinTheFrameBudget'
        # A base da otimização: 40 aldeões com tudo ao mesmo tempo, e o teto de 100.
        'StressTests.FortyVillagers'
        'StressTests.AHundredVillagers'
        'VillagerMovementTests.EstablishedWalkers_MedianUpdate'
        'VillagerMovementTests.ReachableRoutes_NavFindPathVsNavBatch_Median'
        'StreamLoadTests'
        'LivesPerformanceTests'
        'HerdPerformanceTests'
        # H4-1: o sistema das cavernas por quadro.
        'DeepCavePerformanceTests'
        # H3-1: a capital e duas cidades cheias.
        'CityLoadTests'
        # H4-6: a lava com o lago e o rio ativos.
        'LavaPerformanceTests'
        # H4-4: o quadro do pântano (criaturas) e a mancha posta em dia nas áreas carregadas.
        'SwampPerformanceTests'
        # EXTRA-3: cem mascotes.
        'PetPerformanceTests'
        # EXTRA-2: planejar 8 trechos de 300 blocos não segura o quadro.
        'RoutePerformanceTests'
        # EXTRA-4: pinos e pintura com 100 aldeões e 10 grupos.
        'MapPerformanceTests'
        # H4-7: o segundo dos eventos com a erupção pondo o campo de basalto no chão.
        'WorldEventPerformanceTests'
        # H4-6 Fúria Vulcânica: o ataque furioso com rastro e magma.
        'DragonFuryPerformanceTests'
    }
}
if ($Parte -gt 0) {
    if ($Grupo -ne 'h2') { throw 'A parte so vale para o grupo h2.' }
    # As classes mais demoradas, repartidas pelo tempo medido em 25/12. O que nao estiver nas duas
    # listas do 1, do 2, do 4 e do 5 vai na terceira: um teste novo nunca fica de fora.
    $Um = 'DiplomacyTests','AmbushTests','OrcPatrolTests','SettlementTests'
    $Dois = 'CityTests','OutpostRaidTests','CartTests','MilitiaEngineerExpeditionTests','StreamAnchorTests'
    $Quatro = 'RouteTests','OutpostLifeTests','PetTravelTests'
    # 27/12: a terceira passou de 660 testes e de 7 GB de memoria; estas sao metade do tempo dela.
    $Cinco = 'MapTests','OrcCampTests','OrcCampFarTests','GovernmentTests','StockFlowTests'
    $Falta = @($Um + $Dois + $Quatro + $Cinco | Where-Object { $Cases -notcontains $_ })
    if ($Falta.Count -gt 0) { throw "Fora do h2: $($Falta -join ', ')" }
    $Cases = switch ($Parte) { 1 { $Um } 2 { $Dois } 4 { $Quatro } 5 { $Cinco } 3 { $Cases | Where-Object { $_ -notin $Um -and $_ -notin $Dois -and $_ -notin $Quatro -and $_ -notin $Cinco } } }
}
if ($Filtro) { $Cases = $Filtro.Split(';,') | ForEach-Object { $_.Trim() } | Where-Object { $_ } }
$Tests = $Cases | ForEach-Object { if ($_) { "Hearth.Voxels.Tests.$_" } else { "Hearth.Voxels.Tests" } }
if ($Listar) { $Tests; return }
if (!(Test-Path -LiteralPath $Editor)) { throw "Unity $Version ausente em $Editor" }

# O log, o resultado e as capturas de cada rodada ficam numa pasta so dela. O projeto roda numa VAGA:
# uma copia que guarda o que o Unity ja importou e compilou (Library). Antes cada rodada importava
# tudo do zero, uns 14 minutos, metade do tempo de teste do dia (medido em 26/12). Assets, Packages e
# ProjectSettings ficam iguais aos desta pasta a cada rodada, entao nada de outro ramo sobra.
$Copy = Join-Path ([IO.Path]::GetTempPath()) ("Aconchego-" + [guid]::NewGuid().ToString('N'))
New-Item -Path $Copy -ItemType Directory | Out-Null
Write-Host "Projeto, log e resultados em $Copy"
$Vagas = Join-Path ([IO.Path]::GetTempPath()) 'aconchego-vagas'
function Tranca([string]$Dir) {
    New-Item -Path $Dir -ItemType Directory -Force | Out-Null
    try { $t = [IO.File]::Open((Join-Path $Dir 'vaga.lock'), 'OpenOrCreate', 'ReadWrite', 'None') } catch { return $null }
    # O script pode ter morrido e deixado o Unity dele aberto: a vaga continua ocupada.
    if (Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.CommandLine -like "*$Dir\projeto*" }) { $t.Dispose(); return $null }
    return $t
}
function Vaga {
    $todas = 1..6 | ForEach-Object { Join-Path $Vagas "vaga-$_" }
    # Primeiro as que ja tem tudo importado; depois as vazias.
    $ordem = @($todas | Where-Object { Test-Path (Join-Path $_ 'pronta.txt') }) + @($todas | Where-Object { -not (Test-Path (Join-Path $_ 'pronta.txt')) })
    foreach ($d in $ordem) { $t = Tranca $d; if ($t) { return @{ Dir = $d; Tranca = $t } } }
    return $null
}
$Vaga = Vaga
while (-not $Vaga) { Start-Sleep 10; $Vaga = Vaga }
$Projeto = Join-Path $Vaga.Dir 'projeto'
$Pronta = Join-Path $Vaga.Dir 'pronta.txt'
New-Item -Path $Projeto -ItemType Directory -Force | Out-Null
function Zerar { foreach ($d in 'Library') { $p = Join-Path $Projeto $d; if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force -Confirm:$false } }; Remove-Item -LiteralPath $Pronta -Force -Confirm:$false -ErrorAction SilentlyContinue }
if ($Limpa -or -not (Test-Path -LiteralPath $Pronta)) { Zerar }
if (-not $Limpa -and -not (Test-Path -LiteralPath $Pronta)) {
    # Vaga nova: copia a Library de outra vaga pronta e parada, se houver.
    foreach ($n in 1..6) {
        $Outra = Join-Path $Vagas "vaga-$n"
        if ($Outra -eq $Vaga.Dir -or -not (Test-Path (Join-Path $Outra 'pronta.txt'))) { continue }
        $T2 = Tranca $Outra
        if (-not $T2) { continue }
        try {
            robocopy (Join-Path $Outra 'projeto\Library') (Join-Path $Projeto 'Library') /E /MT:16 /XF *-lock /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -lt 8) { Copy-Item (Join-Path $Outra 'pronta.txt') $Pronta } else { Zerar }
        } finally { $T2.Dispose() }
        break
    }
}
$Morna = Test-Path -LiteralPath $Pronta
Write-Host "$(Split-Path -Leaf $Vaga.Dir), $(if ($Morna) { 'ja importada' } else { 'do zero' })"
# Sobras de uma rodada anterior que uma copia nova nao teria.
foreach ($d in 'Temp','obj','Logs','UserSettings','Assets\_Recovery') { $p = Join-Path $Projeto $d; if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force -Confirm:$false } }
foreach ($Folder in 'Assets','Packages','ProjectSettings') {
    robocopy (Join-Path $Repo $Folder) (Join-Path $Projeto $Folder) /MIR /XJ /MT:8 /NFL /NDL /NJH /NJS /NP /XD _Recovery | Out-Null
    if ($LASTEXITCODE -ge 8) { $Vaga.Tranca.Dispose(); throw "Erro ao copiar $Folder" }
}
$PriorPerfil = $env:HEARTH_TEST_PREFS_PRODUCT
if ($Perfil) {
    # So na copia da vaga: a proxima rodada a deixa igual ao projeto outra vez.
    $Cfg = Join-Path $Projeto 'ProjectSettings\ProjectSettings.asset'
    $Txt = [IO.File]::ReadAllText($Cfg)
    $Novo = [regex]::Replace($Txt, '(?m)^  productName: [^\r\n]*', "  productName: $Perfil")
    if ($Novo -eq $Txt) { $Vaga.Tranca.Dispose(); throw 'productName nao encontrado em ProjectSettings' }
    [IO.File]::WriteAllText($Cfg, $Novo)
}
$Mode = if ($Grupo -in 'interface','hud','arte','nevoa','fogueira-telas','mascote-telas','mapa-telas','animais-telas','carroca-telas','oficios-telas','cidade-telas','moradores-telas','ficha-telas','construir-telas','colocar-telas','zonas-telas','partida-geo','inicio-telas','magias-telas','magias-cena','desenho','janelas','cena') { 'PlayMode' } else { 'EditMode' }
$PriorScene = $env:HEARTH_SCENE
if ($Grupo -eq 'cena') {
    # Os roteiros vao junto na copia (ela so leva Assets, Packages e ProjectSettings).
    $SceneDir = Join-Path $Repo 'Tools\cenas'
    $Files = if ($Cena -eq 'todas') { Get-ChildItem -LiteralPath $SceneDir -Filter '*.cena' | Sort-Object Name | ForEach-Object { $_.FullName } }
        else { $Cena.Split(',') | ForEach-Object { $n = $_.Trim(); if (Test-Path -LiteralPath $n) { (Resolve-Path -LiteralPath $n).Path } else { Join-Path $SceneDir (($n -replace '\.cena$','') + '.cena') } } }
    $Copied = @()
    New-Item -Path (Join-Path $Copy 'Cenas') -ItemType Directory | Out-Null
    foreach ($F in $Files) {
        if (!(Test-Path -LiteralPath $F)) { throw "Roteiro ausente: $F" }
        $To = Join-Path (Join-Path $Copy 'Cenas') (Split-Path -Leaf $F)
        Copy-Item -LiteralPath $F -Destination $To
        $Copied += $To
    }
    $env:HEARTH_SCENE = $Copied -join ';'
    Write-Host "Cenas: $($Copied.Count)"
}
$Video = if ($Mode -eq 'PlayMode') { '-force-d3d11' } else { '-nographics' }
$Result = Join-Path $Copy 'resultado.xml'
$Log = Join-Path $Copy 'unity.log'
$PriorCapture = $env:HEARTH_CAPTURE_DIR
$PriorSaves = $env:HEARTH_TEST_SAVE_ROOT
try {
    # Os salvamentos da rodada ficam na pasta dela (a pasta nasce no jogo): nunca nas vilas de quem joga.
    $env:HEARTH_TEST_SAVE_ROOT = Join-Path $Copy 'Salvos'
    $env:HEARTH_TEST_PREFS_PRODUCT = $Perfil
    $env:HEARTH_CAPTURE_DIR = Join-Path $Copy 'Capturas'
    New-Item -Path $env:HEARTH_CAPTURE_DIR -ItemType Directory | Out-Null
    $Options = @('-batchmode', $Video, '-projectPath', ('"{0}"' -f $Projeto), '-runTests', '-testPlatform', $Mode,
        '-testFilter', ($Tests -join ';'), '-testResults', ('"{0}"' -f $Result), '-logFile', ('"{0}"' -f $Log))
    if ($Otimizado) { $Options += '-releaseCodeOptimization' }
    # Sem -Wait: ele espera a arvore inteira de processos, e o cliente de licenca do Unity e
    # compartilhado entre instancias. Com outra rodada aberta, o script ficava preso ate ela acabar.
    # Vigia: o Unity as vezes trava ao abrir (log parado e processador sem uso) e segura uma vaga da
    # fila. Parado por 12 minutos nos dois, esta rodada (so ela) e encerrada e tentada mais uma vez.
    foreach ($Tentativa in 1, 2) {
        $Process = Start-Process -FilePath $Editor -ArgumentList $Options -WindowStyle Hidden -PassThru
        $null = $Process.Handle
        $Travou = $false; $Visto = Get-Date; $Cpu = 0.0; $Tamanho = 0
        while (-not $Process.WaitForExit(30000)) {
            $Process.Refresh()
            $Agora = $Process.TotalProcessorTime.TotalSeconds
            $Log1 = if (Test-Path -LiteralPath $Log) { (Get-Item -LiteralPath $Log).Length } else { 0 }
            if ($Agora -gt $Cpu + 1.0 -or $Log1 -ne $Tamanho) { $Visto = Get-Date; $Cpu = $Agora; $Tamanho = $Log1 }
            elseif (((Get-Date) - $Visto).TotalMinutes -ge 12) { $Travou = $true; Stop-Process -Id $Process.Id -Force -Confirm:$false; $Process.WaitForExit(); break }
        }
        if ($Travou) { Write-Host "O Unity travou sem usar o processador (tentativa $Tentativa)."; continue }
        # Sem resultado numa vaga ja importada, e sem erro de C#: pode ser a Library. Mais uma vez, do zero.
        if (-not (Test-Path -LiteralPath $Result) -and $Morna -and $Tentativa -eq 1 -and -not (Select-String -LiteralPath $Log -Pattern 'error CS' -SimpleMatch -Quiet)) {
            Write-Host 'Sem resultado na vaga ja importada: repetindo do zero.'
            Copy-Item -LiteralPath $Log -Destination (Join-Path $Copy 'unity-1.log') -ErrorAction SilentlyContinue
            Zerar; $Morna = $false; continue
        }
        break
    }
} finally {
    $env:HEARTH_CAPTURE_DIR = $PriorCapture
    $env:HEARTH_TEST_SAVE_ROOT = $PriorSaves
    $env:HEARTH_TEST_PREFS_PRODUCT = $PriorPerfil
    $env:HEARTH_SCENE = $PriorScene
    if ($Grupo -eq 'cena') {
        # As capturas e os despejos saem da copia (que pode ser apagada) para uma pasta duravel.
        $Durable = if ($Saida) { $Saida } else { Join-Path $Repo 'Captures\cenas' }
        New-Item -Path $Durable -ItemType Directory -Force | Out-Null
        robocopy (Join-Path $Copy 'Capturas') $Durable /E /NFL /NDL /NJH /NJS /NP | Out-Null
        Copy-Item -LiteralPath $Log -Destination (Join-Path $Durable 'unity.log') -ErrorAction SilentlyContinue
        Write-Host "Capturas e despejos em $Durable"
    }
    # So a vaga que chegou a rodar os testes serve de base para as proximas.
    if (Test-Path -LiteralPath $Result) { Get-Date -Format s | Out-File -LiteralPath $Pronta -Encoding ascii }
    $Vaga.Tranca.Dispose()
}
if (!(Test-Path -LiteralPath $Result)) { throw "O Unity nao concluiu os testes. Consulte $Log" }
[xml]$Report = Get-Content -LiteralPath $Result -Raw
$Report.SelectNodes('//test-case[@result="Failed"]') | ForEach-Object { Write-Host $_.name $_.failure.message.InnerText }
$Run = $Report.'test-run'
Write-Host "$($Run.passed) de $($Run.total) testes passaram"
# Um erro de Burst nao falha teste nenhum, mas tira o Burst do jogo inteiro no editor.
$Burst = @(Select-String -LiteralPath $Log -Pattern 'Burst error' -SimpleMatch)
if ($Burst.Count -gt 0) { $Burst | Select-Object -First 3 | ForEach-Object { Write-Host $_.Line.Substring(0, [Math]::Min(220, $_.Line.Length)) }; throw "Erros de Burst: $($Burst.Count). Verifique $Log" }
if ($Grupo -eq 'desempenho') { $Report.SelectNodes('//test-case/output') | ForEach-Object { $_.InnerText } }
if ($Process.ExitCode -ne 0 -or [int]$Run.total -eq 0 -or $Run.passed -ne $Run.total) { throw "Verifique $Log" }
# O robocopy devolve 1 quando copia algo; sem isto, uma rodada que passou parece falha para quem chamou.
$global:LASTEXITCODE = 0
