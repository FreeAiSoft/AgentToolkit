# Builds the shared toolkit projects, then packs the two combined packages into the
# local feed (a folder of .nupkg files). The base package version comes from <Version> in
# Directory.Build.props. For local builds, if the feed already contains that exact version,
# the package version is auto-incremented with a fourth component:
#   1.25.0 -> 1.25.0.1 -> 1.25.0.2 -> ...
# Usage:  .\pack.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$feed = Join-Path $root 'feed'
New-Item -ItemType Directory -Force -Path $feed | Out-Null

# Base package version declared in Directory.Build.props.
$propsPath = Join-Path $root 'Directory.Build.props'
[xml]$propsXml = Get-Content $propsPath -Raw
$baseVersion = $propsXml.Project.PropertyGroup.Version

function Test-FeedVersion {
    param([string]$Version)
    foreach ($id in @('AgentToolkit', 'AgentToolkit.Wpf')) {
        if (Test-Path (Join-Path $feed "$id.$Version.nupkg")) { return $true }
    }
    return $false
}

# Local-only version bump: if the feed already has the base version, use the next free
# fourth component (1.25.0.1, 1.25.0.2, ...). Directory.Build.props is left untouched.
$packageVersion = $baseVersion
$suffix = 0
while (Test-FeedVersion $packageVersion) {
    $suffix++
    $packageVersion = "$baseVersion.$suffix"
}
if ($packageVersion -ne $baseVersion) {
    Write-Host "Feed already contains $baseVersion; local package version is $packageVersion."
}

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
dotnet pack $toolkit -c Release -o $feed --nologo -p:PackageVersion=$packageVersion
if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed for AgentToolkit" }

Write-Host "Packing AgentToolkit.Wpf ..."
$toolkitWpf = Join-Path $root 'AgentToolkit.Wpf\AgentToolkit.Wpf.csproj'
dotnet pack $toolkitWpf -c Release -o $feed --nologo -p:PackageVersion=$packageVersion
if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed for AgentToolkit.Wpf" }

Write-Host "Packages published to $feed"