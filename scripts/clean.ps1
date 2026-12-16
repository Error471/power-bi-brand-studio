<#
.SYNOPSIS  Elimina artefactos de compilación (bin, obj, artifacts). No toca dist, samples, logos ni assets.
.PARAMETER Dist  Elimina también el contenido de dist.
#>
param([switch]$Dist)
. "$PSScriptRoot\_common.ps1"
$targets = Get-ChildItem -Path (Join-Path $Root 'src'), (Join-Path $Root 'tests') -Directory -Recurse -Include bin, obj -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -notmatch '\\node_modules\\' }
foreach ($t in $targets) { Write-Host "Eliminando $($t.FullName)"; Remove-Item -Recurse -Force $t.FullName }
$art = Join-Path $Root 'artifacts'
if (Test-Path $art) { Write-Host "Eliminando $art"; Remove-Item -Recurse -Force $art }
if ($Dist) {
    $d = Join-Path $Root 'dist'
    Get-ChildItem $d -File -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "Eliminando $($_.FullName)"; Remove-Item -Force $_.FullName }
}
Write-Host "Limpieza completada." -ForegroundColor Green
