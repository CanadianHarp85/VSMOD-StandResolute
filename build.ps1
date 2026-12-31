# Builds the standard standalone mod for Vintage Story 1.22.8.
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
dotnet build -c Release -o out
if ($LASTEXITCODE -ne 0) { throw "Stand Resolute compilation failed." }
$version = (Get-Content resources/modinfo.json | ConvertFrom-Json).version
Remove-Item -Recurse -Force pkg -ErrorAction SilentlyContinue
New-Item -ItemType Directory pkg, dist -Force | Out-Null
Copy-Item -Recurse resources/* pkg/
Copy-Item out/StandResolute.$version.dll pkg/
$zip = "dist/StandResolute_m${version}_VS1.23.0-rc.1.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive -Path pkg/* -DestinationPath $zip
Write-Host "Built $zip"
