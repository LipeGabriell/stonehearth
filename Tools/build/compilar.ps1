# Compila os C# do jogo e dos testes sem abrir o Unity, com o compilador dele: mostra os erros em segundos.
# Nao substitui os testes: nao roda Burst, importacao de arte nem o jogo. So le as vagas do testar.ps1.
# Exemplo: .\compilar.ps1
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$Repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Version = (Get-Content -LiteralPath (Join-Path $Repo 'ProjectSettings\ProjectVersion.txt') -TotalCount 1).Split(' ')[1]
$Sdk = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$Version\Editor\Data\DotNetSdk"
$Dotnet = Join-Path $Sdk 'dotnet.exe'
$Csc = Get-ChildItem -Path (Join-Path $Sdk 'sdk') -Directory | ForEach-Object { Join-Path $_.FullName 'Roslyn\bincore\csc.dll' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
# As referencias (pacotes, modulos do Unity, geradores) vem de uma vaga que ja compilou.
$Vagas = Join-Path ([IO.Path]::GetTempPath()) 'aconchego-vagas'
$Base = Get-ChildItem -Path "$Vagas\vaga-*\projeto\Library\Bee\artifacts\*.dag\Hearth.Voxels.PlayModeTests.rsp" -ErrorAction SilentlyContinue |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.DirectoryName 'Hearth.Voxels.Tests.rsp') } | Sort-Object LastWriteTime | Select-Object -Last 1
if (-not $Base) { throw 'Nenhuma vaga compilada. Rode o testar.ps1 uma vez.' }
$Dag = $Base.DirectoryName
$Projeto = (Get-Item -LiteralPath $Dag).Parent.Parent.Parent.Parent.FullName
$DagRel = $Dag.Substring($Projeto.Length + 1).Replace('\', '/')
$Saida = Join-Path ([IO.Path]::GetTempPath()) ('aconchego-compilar-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $Saida -ItemType Directory | Out-Null
# Cada .cs e do .asmdef mais proximo acima dele.
$Asm = @{}
Get-ChildItem -Path (Join-Path $Repo 'Assets\Game') -Recurse -Filter '*.asmdef' | ForEach-Object { $Asm[$_.DirectoryName] = (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).name }
$Fontes = @{}
Get-ChildItem -Path (Join-Path $Repo 'Assets\Game') -Recurse -Filter '*.cs' | ForEach-Object {
    $d = $_.DirectoryName
    while ($d -and -not $Asm.ContainsKey($d)) { $d = Split-Path -Parent $d }
    if ($d) { if (-not $Fontes.ContainsKey($Asm[$d])) { $Fontes[$Asm[$d]] = New-Object System.Collections.Generic.List[string] }; $Fontes[$Asm[$d]].Add($_.FullName.Replace('\', '/')) }
}
function Comeca([string]$Nome) {
    $Rsp = Join-Path $Dag "$Nome.rsp"
    if (-not (Test-Path -LiteralPath $Rsp) -or -not $Fontes.ContainsKey($Nome)) { return $null }
    $Linhas = Get-Content -LiteralPath $Rsp -Encoding UTF8 | Where-Object { $_ -notmatch '^"?[^-/].*\.cs"?$' } | ForEach-Object {
        # O que este script ja compilou vale no lugar do que a vaga tinha.
        if ($_ -match '/(Hearth\.[\w.]+?)\.ref\.dll"?$' -and $_ -like '-r*' -and (Test-Path -LiteralPath (Join-Path $Saida "$($Matches[1]).ref.dll"))) { '-r:"{0}"' -f (Join-Path $Saida "$($Matches[1]).ref.dll") }
        elseif ($_ -like '-out:*') { '-out:"{0}"' -f (Join-Path $Saida "$Nome.dll") }
        elseif ($_ -like '-refout:*') { '-refout:"{0}"' -f (Join-Path $Saida "$Nome.ref.dll") }
        else { $_ }
    }
    $Novo = Join-Path $Saida "$Nome.rsp"
    [IO.File]::WriteAllLines($Novo, [string[]](@($Linhas) + @($Fontes[$Nome] | ForEach-Object { '"{0}"' -f $_ })))
    $p = Start-Process -FilePath $Dotnet -ArgumentList ('exec "{0}" /noconfig @"{1}"' -f $Csc, $Novo) -WorkingDirectory $Projeto -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $Saida "$Nome.txt") -RedirectStandardError (Join-Path $Saida "$Nome.err")
    $null = $p.Handle
    return @{ Nome = $Nome; P = $p }
}
$Ruim = $false
$Relogio = [Diagnostics.Stopwatch]::StartNew()
try {
    # Em ordem de dependencia; os de um mesmo passo compilam juntos.
    foreach ($Passo in @('Hearth.Voxels'), @('Hearth.Client', 'Hearth.Voxels.DebugTools', 'Hearth.Voxels.Editor'), @('Hearth.Voxels.Tests', 'Hearth.Client.Editor'), @('Hearth.Voxels.PlayModeTests')) {
        foreach ($c in @($Passo | ForEach-Object { Comeca $_ } | Where-Object { $_ })) {
            $c.P.WaitForExit()
            $Texto = @(Get-Content -LiteralPath (Join-Path $Saida "$($c.Nome).txt") -Encoding UTF8) + @(Get-Content -LiteralPath (Join-Path $Saida "$($c.Nome).err"))
            $Erros = @($Texto | Where-Object { $_ -match 'error ' } | Sort-Object -Unique)
            if ($c.P.ExitCode -ne 0) {
                $Ruim = $true
                Write-Host "$($c.Nome): $($Erros.Count) erros"
                if ($Erros.Count -eq 0) { $Erros = $Texto | Select-Object -First 10 }
                $Erros | Select-Object -First 60 | ForEach-Object { Write-Host "  $($_.Replace($Repo.Replace('\', '/') + '/', '').Replace($Repo + '\', ''))" }
            } else { Write-Host "$($c.Nome): ok" }
        }
        if ($Ruim) { break }
    }
} finally { Remove-Item -LiteralPath $Saida -Recurse -Force -Confirm:$false -ErrorAction SilentlyContinue }
Write-Host ('{0:n0} s' -f $Relogio.Elapsed.TotalSeconds)
$global:LASTEXITCODE = 0
if ($Ruim) { throw 'Nao compila.' }
