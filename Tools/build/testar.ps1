# Testes de regressao em copia isolada. Pode rodar com o projeto aberto no editor.
[CmdletBinding()]
param(
    [ValidateSet('construcao','interface','hud','desempenho','h2','arte','nevoa','mundo','medidas','vulcao','rota','eventos','fogueira','fogueira-telas','mascote','mascote-telas','bancada','combate','cena','defeitos','tudo')]
    [string]$Grupo = 'construcao',
    # Grupo cena: nome em Tools/cenas (sem .cena), caminho de um .cena, lista separada por virgula, ou 'todas'.
    [string]$Cena = 'todas',
    # Grupo cena: para onde copiar capturas e despejos (padrao: Captures/cenas na worktree deste script).
    [string]$Saida = '',
    # So no h2: 1, 2 ou 3 roda um terco (uns 26 minutos cada, em vez de 80); as tres juntas sao o h2 inteiro.
    [ValidateRange(0,3)][int]$Parte = 0,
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
        'CombatePerformanceTests'
        'LegacyCombatTests'
        'OuroDeCombateTests'
        'LutaDeHojePerformanceTests'
    }
    # Cenas roteirizadas da bancada (Tools/cenas/LEIA-ME.md): capturas e despejos para olhar.
    'cena' { 'SceneScriptRunner' }
    # H4-6: só o que a lava, o vulcão, o dragão e o Mago tocam (a rodada curta; o h2 inteiro os inclui).
    'vulcao' {
        'PlaceCatalogTests'
        'WaterSimulationTests'
        'SeaTests'
        'LavaTests'
        'LavaColonyTests'
        'DragonTests'
        'DragonTerritoryTests'
        'LavaPerformanceTests'
        # H4-6 Fúria Vulcânica (a segunda fase do dragão) e o custo dela por quadro.
        'DragonFuryTests'
        'DragonFuryPerformanceTests'
    }
    'mascote-telas' { 'GameDemoCapture.PetSheets' }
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
    'medidas' { 'TravelMeasures'; 'CartMeasures' }
    'nevoa' { 'FogCapture' }
    # BASE-4: tamanhos e planta do mundo (lento: 30 sementes de cada tamanho).
    'mundo' {
        'WorldPlanTests'
        # Garantias (22/12): todo objetivo possivel em toda semente, tamanho e relevo.
        'WorldGuaranteesTests'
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
        'OutpostLifeTests'
        'VillagerTests.Assault_'
        # O que a bancada de cenas mostrou: escada dentro da área da vila, cada um na sua célula, o leitor do mundo.
        'VillagerTests.Cenas_'
        'OrcCampTests'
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
        'DragonTerritoryTests'
        # H4-6 Fúria Vulcânica: limiar, Ira, queda, ninho, fuga, avisos, magma, rastro, asas, rugido, sopro, save.
        'DragonFuryTests'
        # H4-5: floresta ancestral e o Druida (Favor, guardiões, pacto, rito, formas, poderes, save).
        'AncientForestTests'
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
        # 22/12: nenhuma construcao deixa a vila fora de alcance (muros, fossos, pilar, enterrado, pecas).
        'SiegeTests'
        # EXTRA-10: a fogueira em níveis, as alianças e o troféu da galhada branca.
        'VillageFireTests'
        # BASE-6, seção 6: os erros de conteúdo e as varreduras (pensamentos, itens, lava, roupa, texto usado como regra).
        'ErrosDeConteudoTests'
        'ErrosDeConteudoRegrasTests'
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
        # H4-7: o segundo dos eventos com a erupção pondo o campo de basalto no chão.
        'WorldEventPerformanceTests'
        # H4-6 Fúria Vulcânica: o ataque furioso com rastro e magma.
        'DragonFuryPerformanceTests'
    }
}
if ($Parte -gt 0) {
    if ($Grupo -ne 'h2') { throw 'A parte so vale para o grupo h2.' }
    # As classes mais demoradas, repartidas pelo tempo medido em 25/12. O que nao estiver nas duas
    # primeiras listas vai na terceira: um teste novo nunca fica de fora.
    $Um = 'DiplomacyTests','AmbushTests','OrcPatrolTests','SettlementTests'
    $Dois = 'CityTests','OutpostRaidTests','CartTests','MilitiaEngineerExpeditionTests','StreamAnchorTests'
    $Falta = @($Um + $Dois | Where-Object { $Cases -notcontains $_ })
    if ($Falta.Count -gt 0) { throw "Fora do h2: $($Falta -join ', ')" }
    $Cases = switch ($Parte) { 1 { $Um } 2 { $Dois } 3 { $Cases | Where-Object { $_ -notin $Um -and $_ -notin $Dois } } }
}
$Tests = $Cases | ForEach-Object { if ($_) { "Hearth.Voxels.Tests.$_" } else { "Hearth.Voxels.Tests" } }
if ($Listar) { $Tests; return }
if (!(Test-Path -LiteralPath $Editor)) { throw "Unity $Version ausente em $Editor" }

# Uma pasta nova por rodada evita misturar arquivos de outra branch ou tocar no editor.
$Copy = Join-Path ([IO.Path]::GetTempPath()) ("Aconchego-" + [guid]::NewGuid().ToString('N'))
New-Item -Path $Copy -ItemType Directory | Out-Null
Write-Host "Projeto, log e resultados em $Copy"
foreach ($Folder in 'Assets','Packages','ProjectSettings') {
    robocopy (Join-Path $Repo $Folder) (Join-Path $Copy $Folder) /E /XJ /NFL /NDL /NJH /NJS /NP /XD _Recovery | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Erro ao copiar $Folder" }
}
$Mode = if ($Grupo -in 'interface','hud','arte','nevoa','fogueira-telas','mascote-telas','cena') { 'PlayMode' } else { 'EditMode' }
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
try {
    $env:HEARTH_CAPTURE_DIR = Join-Path $Copy 'Capturas'
    New-Item -Path $env:HEARTH_CAPTURE_DIR -ItemType Directory | Out-Null
    $Options = @('-batchmode', $Video, '-projectPath', ('"{0}"' -f $Copy), '-runTests', '-testPlatform', $Mode,
        '-testFilter', ($Tests -join ';'), '-testResults', ('"{0}"' -f $Result), '-logFile', ('"{0}"' -f $Log))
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
        if (-not $Travou) { break }
        Write-Host "O Unity travou sem usar o processador (tentativa $Tentativa)."
    }
} finally {
    $env:HEARTH_CAPTURE_DIR = $PriorCapture
    $env:HEARTH_SCENE = $PriorScene
    if ($Grupo -eq 'cena') {
        # As capturas e os despejos saem da copia (que pode ser apagada) para uma pasta duravel.
        $Durable = if ($Saida) { $Saida } else { Join-Path $Repo 'Captures\cenas' }
        New-Item -Path $Durable -ItemType Directory -Force | Out-Null
        robocopy (Join-Path $Copy 'Capturas') $Durable /E /NFL /NDL /NJH /NJS /NP | Out-Null
        Copy-Item -LiteralPath $Log -Destination (Join-Path $Durable 'unity.log') -ErrorAction SilentlyContinue
        Write-Host "Capturas e despejos em $Durable"
    }
    # A copia do projeto pesa cerca de 1 GB por rodada e ja encheu o disco: ficam so o log, o resultado e as capturas.
    foreach ($Heavy in 'Library','Assets','Packages','ProjectSettings','Temp','obj','Logs','UserSettings') {
        $Path = Join-Path $Copy $Heavy
        if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Recurse -Force -Confirm:$false -ErrorAction SilentlyContinue }
    }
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
