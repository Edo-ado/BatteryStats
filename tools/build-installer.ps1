# Genera el instalador de BatteryStats con Velopack.
#
# Requisitos: SDK de .NET 9 y la herramienta vpk en la MISMA versión que el paquete Velopack de la app:
#   dotnet tool install -g vpk --version 1.2.161
#
# Uso (desde la raíz del repositorio):
#   powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1
#
# Resultado en artifacts\installer\:
#   BatteryStats-win-Setup.exe   instalador de un clic (sin administrador; %LocalAppData%\BatteryStats)
#   BatteryStats-win-Portable.zip  versión portable
#   *.nupkg / RELEASES / releases.win.json  paquetes para futuras actualizaciones
param(
    [string] $Version = "",
    [string] $Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not $Version) {
    $Version = ([xml](Get-Content "Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}
if (-not $Version) { throw "No se encontró <Version> en Directory.Build.props." }

$publish = Join-Path $root "artifacts\publish\$Runtime"
$installer = Join-Path $root "artifacts\installer"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

Write-Host "Publicando BatteryStats $Version ($Runtime, .NET incluido y recortado)…"
# TrimMode=partial: solo se recortan las librerías marcadas como seguras (runtime, WinRT, Avalonia); el código
# propio y HidSharp (TrimmerRootAssembly) se conservan enteros. Verificado en docs/04-recursos.md.
dotnet publish src/BatteryStats.App -c Release -r $Runtime --self-contained true `
    -p:PublishTrimmed=true -p:TrimMode=partial -p:DebugType=none -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falló." }

Write-Host "Empaquetando con Velopack…"
vpk pack `
    --packId BatteryStats `
    --packVersion $Version `
    --packDir $publish `
    --mainExe BatteryStats.App.exe `
    --packTitle "BatteryStats" `
    --packAuthors "BatteryStats" `
    --icon "src\BatteryStats.App\Assets\BatteryStats.ico" `
    --shortcuts StartMenuRoot `
    --runtime $Runtime `
    --outputDir $installer
if ($LASTEXITCODE -ne 0) { throw "vpk pack falló." }

Write-Host "`nListo:"
Get-ChildItem $installer -File | ForEach-Object { "  {0,-40} {1,8:N1} MB" -f $_.Name, ($_.Length / 1MB) }
