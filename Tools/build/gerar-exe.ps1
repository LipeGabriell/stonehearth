# Gera o .exe do Aconchego sem abrir o editor.
#   .\Tools\build\gerar-exe.ps1            build final  -> Builds\Final\Aconchego.exe
#   .\Tools\build\gerar-exe.ps1 -Perfil dev build de desenvolvimento -> Builds\Dev\Aconchego.exe
# A build roda numa copia do projeto (..\stonehearth-build), entao funciona com o editor aberto.
# Ela sai numa pasta a parte e so depois vai para Builds\: com o jogo aberto, a copia final espera
# (o exe novo fica pronto e e copiado na proxima vez). Mantem o atalho na area de trabalho.
param([ValidateSet('final', 'dev')][string]$Perfil = 'final')
$ErrorActionPreference = 'Stop'

$Repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Copy = Join-Path (Split-Path -Parent $Repo) 'stonehearth-build'
$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe'
$Method = if ($Perfil -eq 'final') { 'BuildFinalFromCommandLine' } else { 'BuildDevFromCommandLine' }
$Folder = if ($Perfil -eq 'final') { 'Final' } else { 'Dev' }
$Staging = Join-Path $Copy "Builds\Staging-$Folder"
$Target = Join-Path $Repo "Builds\$Folder"
$Log = Join-Path $Copy "build-$Perfil.log"

function Sync-Folder($from, $to) {
    robocopy $from $to /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy falhou ($LASTEXITCODE): $from -> $to" }
}

# Uma Unity ja aberta na copia (outra build): esperar por ela.
if (Test-Path (Join-Path $Copy 'Temp\UnityLockfile')) {
    try { [IO.File]::Open((Join-Path $Copy 'Temp\UnityLockfile'), 'Open', 'ReadWrite', 'None').Close() }
    catch { throw 'Ja tem uma build rodando na copia do projeto.' }
}

$start = Get-Date
New-Item -ItemType Directory -Force $Copy | Out-Null
foreach ($d in 'Assets', 'Packages', 'ProjectSettings') { Sync-Folder (Join-Path $Repo $d) (Join-Path $Copy $d) }

& $Unity -batchmode -quit -projectPath $Copy -executeMethod "Hearth.Voxels.EditorTools.BuildMenu.$Method" `
    -aconchegoOut $Staging -logFile $Log | Out-Null
$code = $LASTEXITCODE
$burst = Select-String -Path $Log -Pattern 'Burst error' -SimpleMatch | Select-Object -First 3
$built = Select-String -Path $Log -Pattern '[Build]' -SimpleMatch | Select-Object -Last 1
if ($code -ne 0 -or -not (Test-Path (Join-Path $Staging 'Aconchego.exe'))) {
    Select-String -Path $Log -Pattern 'error CS', '[Build]' -SimpleMatch | Select-Object -First 8 | ForEach-Object { $_.Line }
    throw "A build falhou (codigo $code). Log: $Log"
}

$running = Get-Process -Name 'Aconchego' -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($Target, [StringComparison]::OrdinalIgnoreCase) }
if ($running) {
    Write-Output "Build pronta, mas o jogo esta aberto: feche e rode de novo para copiar (ou abra $Staging\Aconchego.exe)."
} else {
    Sync-Folder $Staging $Target
}

# O atalho na area de trabalho, sempre para o exe dessa pasta.
$desktop = [Environment]::GetFolderPath('Desktop')
$name = if ($Perfil -eq 'final') { 'Aconchego.lnk' } else { 'Aconchego (desenvolvimento).lnk' }
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut((Join-Path $desktop $name))
$link.TargetPath = Join-Path $Target 'Aconchego.exe'
$link.WorkingDirectory = $Target
$link.IconLocation = (Join-Path $Target 'Aconchego.exe') + ',0'
$link.Save()

$mins = [math]::Round(((Get-Date) - $start).TotalMinutes, 1)
Write-Output "OK em $mins min: $($built.Line)"
Write-Output "Exe: $(Join-Path $Target 'Aconchego.exe')"
if ($burst) { Write-Output 'ATENCAO, erros de Burst (o jogo roda sem Burst):'; $burst | ForEach-Object { $_.Line } }
