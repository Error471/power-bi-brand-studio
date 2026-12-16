<#
  Abre un PBIX/PBIP en Power BI Desktop (instancia nueva lanzada por este script),
  espera a que termine la carga y clasifica el resultado mediante UI Automation:
    OPENED  -> la ventana principal muestra el nombre del archivo y no hay diálogos de error
    FAILED  -> aparece el diálogo "No se puede abrir el documento" / "Unable to open document"
    TIMEOUT -> no se alcanza ningún estado en el tiempo indicado
  Después cierra únicamente la instancia lanzada (nunca otras).
#>
param(
  [Parameter(Mandatory)] [string]$Path,
  [int]$TimeoutSec = 240,
  [string]$Screenshot = "",
  [switch]$KeepOpen
)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$A = [System.Windows.Automation.AutomationElement]
$before = @(Get-Process PBIDesktop -ErrorAction SilentlyContinue | ForEach-Object Id)
$alias = Join-Path $env:LOCALAPPDATA "Microsoft\WindowsApps\PBIDesktopStore.exe"
if (-not (Test-Path $alias)) { $alias = "C:\Program Files\Microsoft Power BI Desktop\bin\PBIDesktop.exe" }
Start-Process $alias -ArgumentList "`"$Path`""
$errorNames = @("No se puede abrir el documento", "Unable to open document", "Couldn't open", "No se pudo abrir")
$base = [IO.Path]::GetFileNameWithoutExtension($Path)
$sw = [Diagnostics.Stopwatch]::StartNew(); $state = "TIMEOUT"; $proc = $null
while ($sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
  Start-Sleep 3
  if (-not $proc) { $proc = Get-Process PBIDesktop -ErrorAction SilentlyContinue | Where-Object { $before -notcontains $_.Id } | Select-Object -First 1; if (-not $proc) { continue } }
  $proc.Refresh()
  $cond = New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $proc.Id)
  $wins = $A::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
  $err = $null; $title = ""
  foreach ($w in $wins) {
    if ($w.Current.Name -like "*Power BI Desktop*" -or $w.Current.Name -like "*$base*") { $title = $w.Current.Name }
    foreach ($n in $errorNames) {
      $c = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $n)
      $e = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
      if ($e) { $err = $n }
    }
  }
  if ($err) { $state = "FAILED"; break }
  if ($title -like "*$base*") {
    # Esperar a que desaparezcan indicadores de carga (dar margen al renderizado)
    Start-Sleep 15; $state = "OPENED"; break
  }
}
if ($Screenshot) {
  if ($proc) { $ws = New-Object -ComObject WScript.Shell; $null = $ws.AppActivate($proc.Id); Start-Sleep 2 }
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bmp.Save($Screenshot, [System.Drawing.Imaging.ImageFormat]::Png)
}
"STATE=$state; TITLE=$title; ELAPSED=$([int]$sw.Elapsed.TotalSeconds)s; PID=$($proc.Id)"
if ($proc -and -not $KeepOpen) {
  $ws = New-Object -ComObject WScript.Shell
  for ($i = 0; $i -lt 4 -and -not $proc.HasExited; $i++) {
    $null = $ws.AppActivate($proc.Id); Start-Sleep 1
    if ($state -eq "FAILED") { $ws.SendKeys("{ESC}"); Start-Sleep 2 }
    $proc.CloseMainWindow() | Out-Null; Start-Sleep 6; $proc.Refresh()
  }
  "CLOSED=$($proc.HasExited)"
}
