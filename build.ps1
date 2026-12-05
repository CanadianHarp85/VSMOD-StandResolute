# Builds the mod and packages it as dist/StandResolute_<version>.zip
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
dotnet build -c Release -o out
$version = (Get-Content resources/modinfo.json | ConvertFrom-Json).version
Remove-Item -Recurse -Force pkg -ErrorAction SilentlyContinue
New-Item -ItemType Directory pkg, dist -Force | Out-Null
Copy-Item -Recurse resources/* pkg/
Copy-Item out/StandResolute.dll pkg/
$zip = "dist/StandResolute_$version.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive -Path pkg/* -DestinationPath $zip
Write-Host "Built $zip"
