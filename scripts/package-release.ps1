param(
    [switch]$Deploy,
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $dotnet = if (Test-Path ".sdk\dotnet.exe") { (Resolve-Path ".sdk\dotnet.exe").Path } else { "dotnet" }
    if (Test-Path ".dotnet") { $env:DOTNET_CLI_HOME = (Resolve-Path ".dotnet").Path }
    if (Test-Path ".nuget\packages") { $env:NUGET_PACKAGES = (Resolve-Path ".nuget\packages").Path }

    & $dotnet test SpireAdvisor.slnx -c Release --no-restore -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE)" }

    & $dotnet build mod/SpireAdvisor.Mod.csproj -c Release --no-restore "-p:GameDir=$GameDir"
    if ($LASTEXITCODE -ne 0) { throw "Mod build failed ($LASTEXITCODE)" }

    $meta = Get-Content "mod/SpireAdvisor.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $version = $meta.version
    $outDir = Join-Path $root "mod\bin\Release\net9.0"
    $dll = Join-Path $outDir "SpireAdvisor.dll"
    $json = Join-Path $outDir "SpireAdvisor.json"

    $dist = Join-Path $root "dist"
    $stage = Join-Path $dist "SpireAdvisor"
    if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Copy-Item -Path $dll, $json -Destination $stage -Force

    $zip = Join-Path $dist "SpireAdvisor-$version.zip"
    if (Test-Path $zip) { Remove-Item -Force $zip }
    Compress-Archive -Path $stage -DestinationPath $zip -Force
    Remove-Item -Recurse -Force $stage
    Write-Output "PACKAGED=$zip"

    if ($Deploy) {
        $running = Get-Process | Where-Object { $_.ProcessName -match 'Slay|sts2' }
        if ($running) { throw "Game is running ($($running.ProcessName -join ', ')); close it before deploying." }
        $mods = Join-Path $GameDir "mods\SpireAdvisor"
        if (-not (Test-Path $mods)) { New-Item -ItemType Directory -Path $mods -Force | Out-Null }
        Copy-Item -Path $dll, $json -Destination $mods -Force
        $ok = (Get-FileHash $dll).Hash -eq (Get-FileHash (Join-Path $mods "SpireAdvisor.dll")).Hash
        Write-Output "DEPLOYED=$mods HASH_MATCH=$ok"
    }
}
finally {
    Pop-Location
}
