param(
    [string]$Version = "0.1.0",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root "publish\$Runtime"

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }

dotnet publish (Join-Path $root "src\MemoDesk.App\MemoDesk.App.csproj") `
    --configuration Release `
    --runtime $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:Version=$Version `
    -p:IncludeSourceRevisionInInformationalVersion=false `
    -o $publishDir

dotnet publish (Join-Path $root "src\MemoDesk.Launcher\MemoDesk.Launcher.csproj") `
    --configuration Release `
    --runtime $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:Version=$Version `
    -p:IncludeSourceRevisionInInformationalVersion=false `
    -o $publishDir

Write-Host "Publicado em $publishDir"
