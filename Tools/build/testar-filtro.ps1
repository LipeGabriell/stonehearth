# Testes de regressao em copia isolada. Pode rodar com o projeto aberto no editor.
[CmdletBinding()]
param(
    [string]$Filtro,
    [string]$Grupo = 'construcao',
    [switch]$Listar
)
$ErrorActionPreference = 'Stop'
$Repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Version = (Get-Content -LiteralPath (Join-Path $Repo 'ProjectSettings\ProjectVersion.txt') -TotalCount 1).Split(' ')[1]
$Editor = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$Version\Editor\Unity.exe"
$Cases = $Filtro -split ';'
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
$Mode = if ($Grupo -in 'interface','arte','nevoa') { 'PlayMode' } else { 'EditMode' }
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
    $Process = Start-Process -FilePath $Editor -ArgumentList $Options -WindowStyle Hidden -PassThru
    $null = $Process.Handle
    $Process.WaitForExit()
} finally {
    $env:HEARTH_CAPTURE_DIR = $PriorCapture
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
