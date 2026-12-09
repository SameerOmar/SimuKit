param(
    [Parameter(Mandatory = $false)]
    [string]$BaselineRef = '13c5459'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$baselineRoot = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts/p21/api-baseline'))
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts/p21'))
if (-not $baselineRoot.StartsWith($artifactRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'API baseline worktree must be inside artifacts/p21.'
}
if (Test-Path -LiteralPath $baselineRoot) { throw "API baseline worktree path already exists: $baselineRoot" }
if (-not (Test-Path -LiteralPath $artifactRoot)) { New-Item -ItemType Directory -Path $artifactRoot | Out-Null }

$assemblies = @(
    'SimuKit.Abstractions', 'SimuKit.PluginHost', 'SimuKit.Configuration', 'SimuKit.Engine',
    'SimuKit.Testing', 'SimuKit.Testing.Defaults', 'SimuKit.Testing.Xunit',
    'SimuKit.Behavior.Generic', 'SimuKit.Transport.InMemory', 'SimuKit.Transport.Serial',
    'SimuKit.VirtualPort.Providers', 'SimuKit.Transport.Http', 'SimuKit.Protocol.Http',
    'SimuKit.Transport.Network', 'SimuKit.Reference', 'SimuKit.Defaults', 'SimuKit.Scenarios',
    'SimuKit.Recording', 'SimuKit.Server.Contracts', 'SimuKit.Server.Client'
)
$projectDirectories = @{
    'SimuKit.Abstractions' = 'src/Core/SimuKit.Abstractions'
    'SimuKit.PluginHost' = 'src/Core/SimuKit.PluginHost'
    'SimuKit.Configuration' = 'src/Core/SimuKit.Configuration'
    'SimuKit.Engine' = 'src/Core/SimuKit.Engine'
    'SimuKit.Testing' = 'src/SDK/SimuKit.Testing'
    'SimuKit.Testing.Defaults' = 'src/SDK/SimuKit.Testing.Defaults'
    'SimuKit.Testing.Xunit' = 'src/SDK/SimuKit.Testing.Xunit'
    'SimuKit.Behavior.Generic' = 'src/Plugins/SimuKit.Behavior.Generic'
    'SimuKit.Transport.InMemory' = 'src/Plugins/SimuKit.Transport.InMemory'
    'SimuKit.Transport.Serial' = 'src/Plugins/SimuKit.Transport.Serial'
    'SimuKit.VirtualPort.Providers' = 'src/Plugins/SimuKit.VirtualPort.Providers'
    'SimuKit.Transport.Http' = 'src/Plugins/SimuKit.Transport.Http'
    'SimuKit.Protocol.Http' = 'src/Plugins/SimuKit.Protocol.Http'
    'SimuKit.Transport.Network' = 'src/Plugins/SimuKit.Transport.Network'
    'SimuKit.Reference' = 'src/Plugins/SimuKit.Reference'
    'SimuKit.Defaults' = 'src/Composition/SimuKit.Defaults'
    'SimuKit.Scenarios' = 'src/Features/SimuKit.Scenarios'
    'SimuKit.Recording' = 'src/Features/SimuKit.Recording'
    'SimuKit.Server.Contracts' = 'src/Apps/SimuKit.Server.Contracts'
    'SimuKit.Server.Client' = 'src/Apps/SimuKit.Server.Client'
}

function Invoke-Checked([string]$Executable, [string[]]$Arguments, [string]$FailureMessage) {
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$FailureMessage (exit code $LASTEXITCODE)." }
}

function Get-NuGetReferenceDirectories([string]$ProjectAssetsPath) {
    $assets = Get-Content -LiteralPath $ProjectAssetsPath -Raw | ConvertFrom-Json
    $packageRoots = @($assets.packageFolders.PSObject.Properties.Name)
    $directories = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($framework in $assets.targets.PSObject.Properties) {
        foreach ($package in $framework.Value.PSObject.Properties) {
            if (-not $assets.libraries.PSObject.Properties[$package.Name] -or $assets.libraries.PSObject.Properties[$package.Name].Value.type -ne 'package') { continue }
            $libraryPath = $assets.libraries.PSObject.Properties[$package.Name].Value.path
            foreach ($assetGroupName in @('compile', 'runtime')) {
                $assetGroup = $package.Value.$assetGroupName
                if (-not $assetGroup) { continue }
                foreach ($asset in $assetGroup.PSObject.Properties.Name) {
                    if ($asset -eq '_._') { continue }
                    foreach ($packageRoot in $packageRoots) {
                        $assetDirectory = Join-Path $packageRoot (Join-Path $libraryPath (Split-Path $asset -Parent))
                        if (Test-Path -LiteralPath $assetDirectory) { [void]$directories.Add($assetDirectory) }
                    }
                }
            }
        }
    }
    return @($directories)
}

Push-Location $repositoryRoot
try {
    Invoke-Checked 'git' @('worktree', 'add', '--detach', $baselineRoot, $BaselineRef) 'Could not create the P20 API baseline worktree'
    Invoke-Checked 'dotnet' @('build', (Join-Path $baselineRoot 'SimuKit.sln'), '-c', 'Release', '-m:1') 'P20 API baseline build failed'

    $runtimeReference = Get-ChildItem (Join-Path $env:ProgramFiles 'dotnet/packs/Microsoft.NETCore.App.Ref') -Directory | Where-Object { ([version]$_.Name).Major -eq 10 } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    $aspnetReference = Get-ChildItem (Join-Path $env:ProgramFiles 'dotnet/packs/Microsoft.AspNetCore.App.Ref') -Directory | Where-Object { ([version]$_.Name).Major -eq 10 } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (-not $runtimeReference -or -not $aspnetReference) { throw 'The .NET 10 reference packs are required for API compatibility validation.' }
    $currentReferenceDirectories = @((Join-Path $runtimeReference.FullName 'ref/net10.0'), (Join-Path $aspnetReference.FullName 'ref/net10.0'))
    $baselineReferenceDirectories = @((Join-Path $runtimeReference.FullName 'ref/net10.0'), (Join-Path $aspnetReference.FullName 'ref/net10.0'))
    foreach ($assembly in $assemblies) {
        $currentReferenceDirectories += Get-NuGetReferenceDirectories (Join-Path $repositoryRoot "$($projectDirectories[$assembly])/obj/project.assets.json")
        $baselineReferenceDirectories += Get-NuGetReferenceDirectories (Join-Path $baselineRoot "$($projectDirectories[$assembly])/obj/project.assets.json")
    }

    foreach ($assembly in $assemblies) {
        $current = Get-Item (Join-Path $repositoryRoot "$($projectDirectories[$assembly])/bin/Release/net10.0/$assembly.dll") -ErrorAction SilentlyContinue
        $baseline = Get-Item (Join-Path $baselineRoot "$($projectDirectories[$assembly])/bin/Release/net10.0/$assembly.dll") -ErrorAction SilentlyContinue
        if (-not $current -or -not $baseline) { throw "API assembly not found for compatibility check: $assembly" }
        $currentReferenceDirectories += $current.Directory.FullName
        $baselineReferenceDirectories += $baseline.Directory.FullName
    }

    $currentReferences = ($currentReferenceDirectories | Sort-Object -Unique) -join ','
    $baselineReferences = ($baselineReferenceDirectories | Sort-Object -Unique) -join ','
    foreach ($assembly in $assemblies) {
        $current = Get-Item (Join-Path $repositoryRoot "$($projectDirectories[$assembly])/bin/Release/net10.0/$assembly.dll")
        $baseline = Get-Item (Join-Path $baselineRoot "$($projectDirectories[$assembly])/bin/Release/net10.0/$assembly.dll")
        Invoke-Checked 'dotnet' @('tool', 'run', 'apicompat', '--', '--left', $current.FullName, '--right', $baseline.FullName, '--left-assembly-references', $currentReferences, '--right-assembly-references', $baselineReferences, '--verbosity', 'Low') "API compatibility failed for $assembly"
    }

    Write-Host "API compatibility passed for $($assemblies.Count) public library assemblies against $BaselineRef."
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $baselineRoot) {
        & git worktree remove --force $baselineRoot | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Could not remove the temporary API baseline worktree.' }
    }
}
