# Veröffentlicht Rekorder, Test-App und Probe mit eigener .NET-Laufzeit und baut daraus das MSI.
# Benötigt Windows und das .NET-10-SDK. Ergebnis: artifacts/msi/
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path $PSScriptRoot -Parent
$app = Join-Path $root 'artifacts/app'
$msi = Join-Path $root 'artifacts/msi'

function Invoke-Dotnet {
    dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) ist fehlgeschlagen." }
}

foreach ($folder in $app, $msi) {
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
}

foreach ($project in 'Recorder', 'TestApp', 'Probe') {
    Invoke-Dotnet publish "$root/src/ReleaseScout.$project" -c Release -r win-x64 --self-contained true -o $app
}

Invoke-Dotnet build "$root/installer/ReleaseScoutArena.wixproj" -c Release -o $msi "-p:AppDir=$app"
Get-ChildItem $msi -Recurse -Filter *.msi | Select-Object FullName, Length
