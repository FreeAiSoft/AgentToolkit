# Builds the shared toolkit projects, then packs the two combined packages into the
# local feed (a folder of .nupkg files). The package version comes from <Version> in
# Directory.Build.props; there is no feed-derived auto-increment.
# Usage:  .\pack.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$feed = Join-Path $root 'feed'
New-Item -ItemType Directory -Force -Path $feed | Out-Null

$projects = @(
    'Agent.Mvvm\Agent.Mvvm.csproj'
    'Agent.Core\Agent.Core.csproj'
    'Agent.Models\Agent.Models.csproj'
    'Agent.Toolkit.Wpf\Agent.Toolkit.Wpf.csproj'
)

foreach ($p in $projects) {
    $csproj = Join-Path $root $p
    Write-Host "Building $csproj ..."
    dotnet build $csproj -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed for $p" }
}

Write-Host "Packing AgentToolkit ..."
$toolkit = Join-Path $root 'AgentToolkit\AgentToolkit.csproj'
dotnet pack $toolkit -c Release -o $feed --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed for AgentToolkit" }

Write-Host "Packing AgentToolkit.Wpf ..."
$toolkitWpf = Join-Path $root 'AgentToolkit.Wpf\AgentToolkit.Wpf.csproj'
dotnet pack $toolkitWpf -c Release -o $feed --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed for AgentToolkit.Wpf" }

Write-Host "Packages published to $feed"