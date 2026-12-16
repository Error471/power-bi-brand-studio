<#
.SYNOPSIS  Ejecuta las pruebas automatizadas (unitarias, integración, regresión y seguridad).
.PARAMETER EndToEnd  Incluye además las pruebas extremo a extremo con Power BI Desktop real (abre y guarda copias
                     de trabajo; requiere Power BI Desktop instalado y tarda varios minutos).
.PARAMETER Configuration  Debug (predeterminado) o Release.
.EXAMPLE   .\scripts\test.ps1
.EXAMPLE   .\scripts\test.ps1 -EndToEnd
#>
param([switch]$EndToEnd, [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug', [switch]$NoBuild)
. "$PSScriptRoot\_common.ps1"
$dotnet = Get-Dotnet
Push-Location $Root
try {
    if (-not $NoBuild) { Invoke-Step "Compilando pruebas ($Configuration)" { & $dotnet build tests\BrandStudio.Tests -c $Configuration --nologo -v minimal } }
    $runner = Join-Path $Root "tests\BrandStudio.Tests\bin\$Configuration\net10.0-windows\BrandStudio.Tests.exe"
    if (-not (Test-Path $runner)) { throw "No se encontró el ejecutor de pruebas: $runner" }
    $results = Join-Path $Root "artifacts\test-results"
    New-Item -ItemType Directory -Force $results | Out-Null
    $args = @('-noLogo', '-xml', (Join-Path $results "results-$Configuration.xml"))
    if ($EndToEnd) { $args += @('-explicit', 'on') }
    Invoke-Step ("Ejecutando pruebas" + $(if ($EndToEnd) { " (incluidas E2E con Power BI Desktop)" } else { "" })) { & $runner @args }
    Write-Host "`nPruebas superadas. Resultados: $results" -ForegroundColor Green
} finally { Pop-Location }
