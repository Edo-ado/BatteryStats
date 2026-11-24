# Captura el tráfico USB mientras el software de SADES consulta el teclado, para descubrir el comando de batería.
# Requiere USBPcap (se pide elevación de administrador). La captura incluye TODO lo que pasa por USB
# (también lo que se escribe en los teclados): no escribas nada privado mientras corre.
#
# Uso:  powershell -ExecutionPolicy Bypass -File tools\capture-sades.ps1 -SadesExe "<ruta al .exe>" [-Seconds 40]
param(
    [Parameter(Mandatory)] [string] $SadesExe,
    [int] $Seconds = 40,
    [string] $ExeArgs = "",
    [string] $OutDir = ""
)

$ErrorActionPreference = "Stop"
# En Windows PowerShell 5.1 $PSScriptRoot aún está vacío al evaluar los valores por defecto de param().
if (-not $OutDir) { $OutDir = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "..\captures" }
$OutDir = [IO.Path]::GetFullPath($OutDir)

# Auto-elevación: USBPcap necesita permisos de administrador para abrir los concentradores USB.
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -SadesExe `"$SadesExe`" -ExeArgs `"$ExeArgs`" -Seconds $Seconds -OutDir `"$OutDir`""
    Start-Process powershell -Verb RunAs -ArgumentList $argList -Wait
    exit
}

$usbpcap = "C:\Program Files\USBPcap\USBPcapCMD.exe"
if (-not (Test-Path $usbpcap)) { throw "No se encontró USBPcapCMD.exe. ¿Está instalado USBPcap?" }

New-Item -ItemType Directory -Force $OutDir | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"

# Un proceso de captura por concentrador raíz (los que no existan terminan solos).
$captures = @()
foreach ($i in 1..8) {
    $file = Join-Path $OutDir "sades-$stamp-hub$i.pcap"
    $p = Start-Process $usbpcap -ArgumentList "-d \\.\USBPcap$i -o `"$file`" -A --inject-descriptors" -WindowStyle Hidden -PassThru
    $captures += [pscustomobject]@{ Hub = $i; Process = $p; File = $file }
}
Start-Sleep -Seconds 3
$active = $captures | Where-Object { -not $_.Process.HasExited }
Write-Host "Capturando en concentradores: $($active.Hub -join ', ')"
if (-not $active) { throw "Ningún concentrador USBPcap disponible. ¿Se reinició el PC tras instalar USBPcap?" }

Write-Host "Abriendo el software de SADES ($Seconds s)… Anota el % de batería que muestre."
$startArgs = @{ FilePath = $SadesExe; WorkingDirectory = (Split-Path $SadesExe); PassThru = $true }
if ($ExeArgs) { $startArgs.ArgumentList = $ExeArgs }
$sades = Start-Process @startArgs
Start-Sleep -Seconds $Seconds

Write-Host "Deteniendo…"
if (-not $sades.HasExited) { $sades.CloseMainWindow() | Out-Null; Start-Sleep 2; if (-not $sades.HasExited) { $sades.Kill() } }
foreach ($c in $active) { if (-not $c.Process.HasExited) { $c.Process.Kill() } }
Start-Sleep -Seconds 1

# Borrar capturas vacías (concentradores sin tráfico relevante).
foreach ($c in $captures) { if ((Test-Path $c.File) -and (Get-Item $c.File).Length -lt 100) { Remove-Item $c.File } }
Write-Host "Listo. Capturas en: $OutDir"
Get-ChildItem $OutDir -Filter "sades-$stamp-*" | Select-Object Name, Length | Format-Table -AutoSize
