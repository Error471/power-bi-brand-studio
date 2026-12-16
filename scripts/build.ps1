<#
.SYNOPSIS  Restaura dependencias y compila la solución.
.EXAMPLE   .\scripts\build.ps1 -Configuration Release
#>
param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug')
. "$PSScriptRoot\_common.ps1"
$dotnet = Get-Dotnet
Push-Location $Root
try {
    Invoke-Step "Restaurando dependencias" { & $dotnet restore PowerBIBrandStudio.sln --nologo }
    Invoke-Step "Compilando ($Configuration)" { & $dotnet build PowerBIBrandStudio.sln -c $Configuration --no-restore --nologo -v minimal }
    Write-Host "`nCompilación correcta." -ForegroundColor Green
} finally { Pop-Location }
