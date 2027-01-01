# Roda varios grupos do testar.ps1 ao mesmo tempo e junta o resultado. Nenhum teste fica de fora:
# 'interface:2' divide o grupo em duas fatias, e a soma das fatias e sempre o grupo inteiro.
# Exemplo: .\testar-lote.ps1 -Grupos inicio-telas,interface:2,construcao
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]]$Grupos,
    # Quantos Unitys ao mesmo tempo (cada um usa de 2 a 4 GB).
    [ValidateRange(1,4)][int]$Max = 3,
    [switch]$Listar
)
$ErrorActionPreference = 'Stop'
$Testar = Join-Path $PSScriptRoot 'testar.ps1'
$Fila = New-Object System.Collections.Generic.List[object]
foreach ($G in ($Grupos | ForEach-Object { $_.Split(',') } | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
    # 'h2:5' divide em cinco; 'h2:5#4' roda so a quarta das cinco.
    $Nome, $N = $G.Split(':')
    $N, $So = "$N".Split('#')
    $N = if ($N) { [int]$N } else { 1 }
    $Casos = @(& $Testar -Grupo $Nome -Listar | ForEach-Object { $_ -replace '^Hearth\.Voxels\.Tests\.?', '' } | Where-Object { $_ })
    if ($N -le 1 -or $Casos.Count -lt 2) { $Fila.Add([pscustomobject]@{ Nome = $Nome; Grupo = $Nome; Filtro = ''; Casos = $Casos.Count }); continue }
    $N = [Math]::Min($N, $Casos.Count)
    for ($f = 0; $f -lt $N; $f++) {
        if ($So -and [int]$So -ne $f + 1) { continue }
        $Parte = @(for ($i = $f; $i -lt $Casos.Count; $i += $N) { $Casos[$i] })
        $Fila.Add([pscustomobject]@{ Nome = "$Nome $($f + 1)/$N"; Grupo = $Nome; Filtro = ($Parte -join ';'); Casos = $Parte.Count })
    }
}
if ($Listar) { $Fila | Format-Table Nome, Casos, Filtro -Wrap; return }

# Um erro de C# derrubaria todas as rodadas: melhor saber antes de abrir o Unity.
if (Test-Path (Join-Path ([IO.Path]::GetTempPath()) 'aconchego-vagas\vaga-*\pronta.txt')) { & (Join-Path $PSScriptRoot 'compilar.ps1') }

# O desempenho mede tempo: roda sozinho, depois dos outros, para a medida valer.
$Ordem = @($Fila | Where-Object { $_.Grupo -ne 'desempenho' }) + @($Fila | Where-Object { $_.Grupo -eq 'desempenho' })
$Ativos = @{}
$Feitos = New-Object System.Collections.Generic.List[object]
$Proximo = 0
function Livre { (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB }
try {
    while ($Proximo -lt $Ordem.Count -or $Ativos.Count -gt 0) {
        while ($Proximo -lt $Ordem.Count -and $Ativos.Count -lt $Max) {
            $R = $Ordem[$Proximo]
            # Com pouca memoria, espera um terminar em vez de travar o computador.
            # Conta tambem os Unitys de outras rodadas abertas fora deste lote.
            $Outros = @(Get-Process Unity -ErrorAction SilentlyContinue).Count -gt 0
            if (($Ativos.Count -gt 0 -and $R.Grupo -eq 'desempenho') -or ($Outros -and (Livre) -lt 6)) { break }
            $Job = Start-Job -ArgumentList $Testar, $R.Grupo, $R.Filtro -ScriptBlock {
                param($T, $G, $F)
                try { & $T -Grupo $G -Filtro $F *>&1 | ForEach-Object { "$_" }; 'LOTE-OK' } catch { "ERRO: $_" }
            }
            $Ativos[$Job.Id] = @{ Job = $Job; Rodada = $R; Inicio = Get-Date }
            $Proximo++
            Write-Host "Comecou $($R.Nome) ($($R.Casos) casos)"
            Start-Sleep 10 # a memoria deste Unity precisa aparecer na conta do proximo
            if ($R.Grupo -eq 'desempenho') { break }
        }
        if ($Ativos.Count -eq 0) { Start-Sleep 15; continue }
        $null = Wait-Job -Job @($Ativos.Values | ForEach-Object { $_.Job }) -Any -Timeout 15
        foreach ($Id in @($Ativos.Keys)) {
            $A = $Ativos[$Id]
            if ($A.Job.State -eq 'Running' -or $A.Job.State -eq 'NotStarted') { continue }
            $Saida = @(Receive-Job -Job $A.Job)
            Remove-Job -Job $A.Job -Force
            $Ativos.Remove($Id)
            $Ok = $Saida -contains 'LOTE-OK'
            $Conta = @($Saida | Where-Object { $_ -match '^\d+ de \d+ testes passaram' })[-1]
            $Feitos.Add([pscustomobject]@{ Rodada = $A.Rodada.Nome; Ok = $Ok; Testes = $Conta; Minutos = [Math]::Round(((Get-Date) - $A.Inicio).TotalMinutes, 1) })
            Write-Host "== $($A.Rodada.Nome): $(if ($Ok) { 'passou' } else { 'FALHOU' })"
            $Saida | Where-Object { $_ -ne 'LOTE-OK' } | ForEach-Object { Write-Host "   $_" }
        }
    }
} finally {
    $Ativos.Values | ForEach-Object { Stop-Job -Job $_.Job -ErrorAction SilentlyContinue; Remove-Job -Job $_.Job -Force -ErrorAction SilentlyContinue }
}
$Feitos | Format-Table -AutoSize | Out-String | Write-Host
$Ruins = @($Feitos | Where-Object { -not $_.Ok })
if ($Ruins.Count -gt 0) { throw "Falharam: $(($Ruins | ForEach-Object { $_.Rodada }) -join ', ')" }
