<#
.SYNOPSIS  Genera el ejecutable portable dist\PowerBIBrandStudio.exe.
.DESCRIPTION
  1. Restaura dependencias.            6. Incorpora metadatos de versión (Directory.Build.props).
  2. Compila en Release.               7. Incorpora los recursos (tema, icono, imágenes) como recursos WPF.
  3. Ejecuta las pruebas.              8. Valida el ejecutable (metadatos, icono y autodiagnóstico --self-test).
  4. Publica autocontenido, un solo    9. Calcula el hash SHA-256.
     archivo, win-x64, sin trimming.  10. Copia el resultado a dist\ con documentación y checksum.
  5. Incorpora el icono (ApplicationIcon).
  No se aplica trimming (incompatible con WPF y reflexión) ni empaquetadores u ofuscadores.
  El ejecutable no está firmado digitalmente: véase README.md («Distribución»).
.PARAMETER SkipTests  Omite las pruebas (no recomendado).
.PARAMETER Version    Versión a incorporar (por defecto la de Directory.Build.props).
#>
param([switch]$SkipTests, [string]$Version)
. "$PSScriptRoot\_common.ps1"
$dotnet = Get-Dotnet
$publishDir = Join-Path $Root 'artifacts\publish'
$dist = Join-Path $Root 'dist'
$exeName = 'PowerBIBrandStudio.exe'
$versionArgs = @()
if ($Version) { $versionArgs = @("-p:Version=$Version", "-p:AssemblyVersion=$Version.0", "-p:FileVersion=$Version.0", "-p:InformationalVersion=$Version") }

Push-Location $Root
try {
    Invoke-Step "1/10 Restaurando dependencias" { & $dotnet restore PowerBIBrandStudio.sln --nologo }
    Invoke-Step "2/10 Compilando en Release" { & $dotnet build PowerBIBrandStudio.sln -c Release --no-restore --nologo -v minimal @versionArgs }
    if ($SkipTests) { Write-Warning "3/10 Pruebas omitidas por petición (-SkipTests)." }
    else { Invoke-Step "3/10 Ejecutando pruebas" { & "$PSScriptRoot\test.ps1" -Configuration Release -NoBuild } }

    if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
    Invoke-Step "4-7/10 Publicando ejecutable autocontenido (win-x64, archivo único, icono, versión y recursos)" {
        & $dotnet publish src\BrandStudio.App\BrandStudio.App.csproj -c Release -r win-x64 --self-contained true --nologo -v minimal `
            -o $publishDir `
            -p:PublishSingleFile=true `
            -p:IncludeNativeLibrariesForSelfExtract=true `
            -p:EnableCompressionInSingleFile=true `
            -p:PublishTrimmed=false `
            -p:PublishReadyToRun=false `
            -p:DebugType=none -p:DebugSymbols=false `
            -p:SatelliteResourceLanguages=es%3Ben `
            @versionArgs
    }
    $exe = Join-Path $publishDir $exeName
    if (-not (Test-Path $exe)) { throw "No se generó $exe" }
    $extra = Get-ChildItem $publishDir -File | Where-Object { $_.Name -ne $exeName }
    if ($extra) { throw "La publicación contiene archivos adicionales (debe ser un único EXE): $($extra.Name -join ', ')" }

    Write-Host "`n==> 8/10 Validando el ejecutable" -ForegroundColor Cyan
    $info = (Get-Item $exe).VersionInfo
    if ($info.ProductName -ne 'Power BI Brand Studio') { throw "Metadatos de producto incorrectos: '$($info.ProductName)'" }
    if (-not $info.FileVersion) { throw "El ejecutable no tiene versión de archivo." }
    Add-Type -AssemblyName System.Drawing
    $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($exe)
    if (-not $icon) { throw "El ejecutable no tiene icono incrustado." }
    $fs = [IO.File]::OpenRead($exe); $hdr = New-Object byte[] 4096; [void]$fs.Read($hdr, 0, $hdr.Length); $fs.Dispose()
    $machine = [BitConverter]::ToUInt16($hdr, [BitConverter]::ToInt32($hdr, 0x3C) + 4)
    if ($machine -ne 0x8664) { throw ("Arquitectura inesperada: 0x{0:X4}" -f $machine) }
    $selfTest = Join-Path $env:TEMP ("pbibs-selftest-" + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.json')
    $p = Start-Process $exe -ArgumentList @('--self-test', "`"$selfTest`"") -PassThru -Wait -WindowStyle Hidden
    if (-not (Test-Path $selfTest)) { throw "El autodiagnóstico no generó resultados (código $($p.ExitCode))." }
    $st = Get-Content $selfTest -Raw -Encoding UTF8 | ConvertFrom-Json
    Remove-Item $selfTest -Force
    foreach ($r in $st.results) { Write-Host ("   [{0}] {1}: {2}" -f $(if ($r.ok) { 'OK' } else { 'ERROR' }), $r.name, $r.detail) }
    if (-not $st.ok -or $p.ExitCode -ne 0) { throw "El autodiagnóstico del ejecutable ha fallado." }
    Write-Host ("   Producto: {0} {1} · x64 · icono incrustado" -f $info.ProductName, $info.ProductVersion)

    Write-Host "`n==> 9/10 Calculando SHA-256" -ForegroundColor Cyan
    $hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "   $hash"

    Write-Host "`n==> 10/10 Copiando a dist" -ForegroundColor Cyan
    New-Item -ItemType Directory -Force $dist | Out-Null
    Copy-Item $exe (Join-Path $dist $exeName) -Force
    "$hash *$exeName" | Set-Content (Join-Path $dist "$exeName.sha256") -Encoding ascii
    $docs = Join-Path $dist 'docs'
    New-Item -ItemType Directory -Force $docs | Out-Null
    foreach ($f in 'README.md', 'CHANGELOG.md', 'LICENSE') { Copy-Item (Join-Path $Root $f) $docs -Force }
    foreach ($f in 'USER_GUIDE.md', 'COMPATIBILITY.md') { Copy-Item (Join-Path $Root "docs\$f") $docs -Force }
    $img = Join-Path $docs 'images'
    if (Test-Path $img) { Remove-Item -Recurse -Force $img }
    Copy-Item (Join-Path $Root 'docs\images') $img -Recurse -Force
    $size = (Get-Item (Join-Path $dist $exeName)).Length
    Write-Host ("`nListo: {0} ({1:N1} MB)`nSHA-256: {2}" -f (Join-Path $dist $exeName), ($size / 1MB), $hash) -ForegroundColor Green
} finally { Pop-Location }
