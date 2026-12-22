# Veröffentlicht den Intranet-Dienst mit eigener .NET-Laufzeit für Windows Server.
# Ergebnis: artifacts/intranet/. Einrichtung: docs/betrieb.md
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$target = Join-Path $root 'artifacts/intranet'

if (Test-Path $target) { Remove-Item $target -Recurse -Force }
dotnet publish "$root/src/ReleaseScout.Intranet" -c Release -r win-x64 --self-contained true -o $target
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish ist fehlgeschlagen.' }
Remove-Item (Join-Path $target 'appsettings.Development.json')
Copy-Item "$root/profiles" $target -Recurse
