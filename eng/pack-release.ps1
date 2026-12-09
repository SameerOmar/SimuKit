param(
    [Parameter(Mandatory = $false)]
    [string]$Version = '0.1.0-alpha',
    [switch]$SkipInstaller,
    [switch]$SkipContainer
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts/p21'))
if (-not $artifactRoot.StartsWith($repositoryRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'Release output path is outside the repository artifacts directory.'
}
if (Test-Path -LiteralPath $artifactRoot) { Remove-Item -LiteralPath $artifactRoot -Recurse -Force }
New-Item -ItemType Directory -Path $artifactRoot | Out-Null
$packages = Join-Path $artifactRoot 'packages'
$drop = Join-Path $artifactRoot 'distribution'
$consumerOutput = Join-Path $artifactRoot 'package-consumer'
$tools = Join-Path $artifactRoot 'tools'
New-Item -ItemType Directory -Path $packages, $drop, $consumerOutput, $tools | Out-Null

function Invoke-Checked([string]$Executable, [string[]]$Arguments, [string]$FailureMessage) {
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$FailureMessage (exit code $LASTEXITCODE)." }
}

Push-Location $repositoryRoot
try {
    $projects = @(
        'src/Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj',
        'src/Core/SimuKit.PluginHost/SimuKit.PluginHost.csproj',
        'src/Core/SimuKit.Configuration/SimuKit.Configuration.csproj',
        'src/Core/SimuKit.Engine/SimuKit.Engine.csproj',
        'src/SDK/SimuKit.Testing/SimuKit.Testing.csproj',
        'src/SDK/SimuKit.Testing.Defaults/SimuKit.Testing.Defaults.csproj',
        'src/SDK/SimuKit.Testing.Xunit/SimuKit.Testing.Xunit.csproj',
        'src/Plugins/SimuKit.Behavior.Generic/SimuKit.Behavior.Generic.csproj',
        'src/Plugins/SimuKit.Transport.InMemory/SimuKit.Transport.InMemory.csproj',
        'src/Plugins/SimuKit.Transport.Serial/SimuKit.Transport.Serial.csproj',
        'src/Plugins/SimuKit.VirtualPort.Providers/SimuKit.VirtualPort.Providers.csproj',
        'src/Plugins/SimuKit.Transport.Http/SimuKit.Transport.Http.csproj',
        'src/Plugins/SimuKit.Protocol.Http/SimuKit.Protocol.Http.csproj',
        'src/Plugins/SimuKit.Transport.Network/SimuKit.Transport.Network.csproj',
        'src/Plugins/SimuKit.Reference/SimuKit.Reference.csproj',
        'src/Composition/SimuKit.Defaults/SimuKit.Defaults.csproj',
        'src/Features/SimuKit.Scenarios/SimuKit.Scenarios.csproj',
        'src/Features/SimuKit.Recording/SimuKit.Recording.csproj',
        'src/Apps/SimuKit.Server.Contracts/SimuKit.Server.Contracts.csproj',
        'src/Apps/SimuKit.Server.Client/SimuKit.Server.Client.csproj',
        'src/Apps/SimuKit.Cli/SimuKit.Cli.csproj'
    )

    Invoke-Checked 'dotnet' @('restore', 'SimuKit.sln') 'Solution restore failed'
    Invoke-Checked 'dotnet' @('build', 'SimuKit.sln', '-c', 'Release', '--no-restore', '-m:1', "-p:Version=$Version") 'Release build failed'
    Invoke-Checked 'dotnet' @('tool', 'restore') 'Release tool restore failed'
    $apiLog = Join-Path $artifactRoot 'api-compat.log'
    & pwsh -NoProfile -File 'eng/check-api-compat.ps1' -BaselineRef '13c5459' *> $apiLog
    if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath $apiLog -Tail 80; throw "API compatibility check failed (exit code $LASTEXITCODE)." }

    foreach ($project in $projects) {
        Invoke-Checked 'dotnet' @('pack', $project, '-c', 'Release', '--no-restore', '-o', $packages, "-p:Version=$Version", "-p:PackageVersion=$Version") "Packing $project failed"
    }

    & (Join-Path $PSScriptRoot 'verify-package-graph.ps1') -PackageDirectory $packages -Version $Version
    if ($LASTEXITCODE -ne 0) { throw 'Package graph verification failed.' }

    $consumerProject = 'samples/SimuKit.PackageConsumer/SimuKit.PackageConsumer.csproj'
    $consumerConfig = 'samples/SimuKit.PackageConsumer/NuGet.Config'
    Invoke-Checked 'dotnet' @('restore', $consumerProject, '--force', '--configfile', $consumerConfig, "-p:PackageVersion=$Version") 'Clean package consumer restore failed'
    Invoke-Checked 'dotnet' @('run', '--project', $consumerProject, '-c', 'Release', '--no-restore', "-p:PackageVersion=$Version") 'Clean package consumer execution failed'

    Invoke-Checked 'dotnet' @('tool', 'install', 'SimuKit.Cli.Tool', '--tool-path', $tools, '--add-source', $packages, '--version', $Version, '--ignore-failed-sources') 'Local CLI tool installation failed'
    $simukitCommand = Join-Path $tools 'simukit.exe'
    Invoke-Checked $simukitCommand @('validate', 'profiles/simulator.json') 'Installed local CLI package failed'

    $vulnerabilityReport = Join-Path $artifactRoot 'vulnerability-audit.txt'
    & dotnet list SimuKit.sln package --vulnerable --include-transitive 2>&1 | Set-Content -LiteralPath $vulnerabilityReport -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Dependency vulnerability audit failed (exit code $LASTEXITCODE)." }

    $benchmarkProject = 'benchmarks/SimuKit.ReleaseSmoke/SimuKit.ReleaseSmoke.csproj'
    Invoke-Checked 'dotnet' @('build', $benchmarkProject, '-c', 'Release', '-m:1') 'Release benchmark build failed'
    $benchmarkOutput = & dotnet run --project $benchmarkProject -c Release --no-build 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Release benchmark smoke failed (exit code $LASTEXITCODE)." }
    Set-Content -LiteralPath (Join-Path $artifactRoot 'performance-smoke.jsonl') -Value $benchmarkOutput -Encoding utf8

    $studioPublish = Join-Path $artifactRoot 'publish/studio/win-x64'
    New-Item -ItemType Directory -Path $studioPublish -Force | Out-Null
    Invoke-Checked 'dotnet' @('publish', 'src/Apps/SimuKit.Studio/SimuKit.Studio.csproj', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', $studioPublish, "-p:Version=$Version", '-p:PublishRepositoryUrl=true') 'Studio publish failed'
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'LICENSE') -Destination $studioPublish
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'THIRD-PARTY-NOTICES.md') -Destination $studioPublish

    $portableZip = Join-Path $drop "SimuKit-Studio-win-x64-$Version.zip"
    Compress-Archive -Path (Join-Path $studioPublish '*') -DestinationPath $portableZip -CompressionLevel Optimal

    if (-not $SkipInstaller) {
        $compilerPath = (Get-Command 'makensis.exe' -ErrorAction SilentlyContinue)?.Source
        if (-not $compilerPath) { $compilerPath = Join-Path $env:ProgramFiles 'NSIS/makensis.exe' }
        if (-not (Test-Path -LiteralPath $compilerPath)) { throw 'NSIS 3.x is required to build and verify the Windows installer.' }

        $installerPath = Join-Path $drop "SimuKit-Studio-Setup-$Version.exe"
        Invoke-Checked $compilerPath @("/DAPP_VERSION=$Version", "/DOUTPUT_FILE=$installerPath", 'installer/SimuKitStudio.nsi') 'NSIS compilation failed'

        $testInstall = Join-Path $artifactRoot 'installer-smoke/install'
        if (Test-Path -LiteralPath $testInstall) { Remove-Item -LiteralPath $testInstall -Recurse -Force }
        $installerProcess = Start-Process -FilePath $installerPath -ArgumentList @('/S', "/D=$testInstall") -WindowStyle Hidden -Wait -PassThru
        if ($installerProcess.ExitCode -ne 0) { throw "Silent per-user installer exited with $($installerProcess.ExitCode)." }
        $installedStudio = Join-Path $testInstall 'SimuKit.Studio.exe'
        if (-not (Test-Path -LiteralPath $installedStudio)) { throw 'Installer did not place SimuKit Studio in the selected directory.' }
        $publishedHash = (Get-FileHash -LiteralPath (Join-Path $studioPublish 'SimuKit.Studio.exe') -Algorithm SHA256).Hash
        $installedHash = (Get-FileHash -LiteralPath $installedStudio -Algorithm SHA256).Hash
        if ($publishedHash -ne $installedHash) { throw 'Installed Studio binary does not match the verified publish output.' }
        $uninstaller = Start-Process -FilePath (Join-Path $testInstall 'Uninstall.exe') -ArgumentList '/S' -WindowStyle Hidden -Wait -PassThru
        if ($uninstaller.ExitCode -ne 0 -or (Test-Path -LiteralPath $testInstall)) { throw 'Installer smoke uninstall did not remove its temporary per-user install.' }
        Remove-Item -LiteralPath (Join-Path $env:APPDATA 'Microsoft/Windows/Start Menu/Programs/SimuKit') -Recurse -Force -ErrorAction SilentlyContinue
    }

    if (-not $SkipContainer) {
        if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Docker is required for the container release artifact.' }
        $revision = (& git rev-parse HEAD).Trim()
        $imageTag = "simukit-server:$Version"
        Invoke-Checked 'docker' @('build', '--build-arg', "SIMUKIT_VERSION=$Version", '--build-arg', "SIMUKIT_REVISION=$revision", '--tag', $imageTag, '--file', 'src/Apps/SimuKit.Server/Dockerfile', '.') 'Server image build failed'
        $imageInfo = (& docker image inspect $imageTag | ConvertFrom-Json)[0]
        if ($imageInfo.Config.User -ne 'app') { throw 'Container is not configured to run as the unprivileged app user.' }
        $imageArchive = Join-Path $drop "simukit-server-$Version.tar"
        Invoke-Checked 'docker' @('save', '--output', $imageArchive, $imageTag) 'Server image archive failed'
        Invoke-Checked 'pwsh' @('-NoProfile', '-File', 'eng/test-server-container.ps1', '-Port', '18991') 'Container API smoke failed'
    }

    $revision = (& git rev-parse HEAD).Trim()
    Invoke-Checked 'dotnet' @('tool', 'restore') 'Release tool restore failed'
    Invoke-Checked 'dotnet' @('tool', 'run', 'sbom-tool', '--', 'generate', '-b', $drop, '-bc', $repositoryRoot, '-pn', 'SimuKit', '-pv', $Version, '-ps', 'Excerya', '-nsb', 'https://simukit.dev/sbom') 'SPDX SBOM generation failed'
    Invoke-Checked 'dotnet' @('tool', 'run', 'sbom-tool', '--', 'validate', '-b', $drop, '-o', (Join-Path $artifactRoot 'sbom-validation.json'), '-mi', 'SPDX:2.2') 'SPDX SBOM validation failed'

    $hashes = Get-ChildItem -LiteralPath $drop -File -Recurse | Sort-Object FullName | ForEach-Object {
        $relative = [System.IO.Path]::GetRelativePath($drop, $_.FullName).Replace('\', '/')
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $relative
    }
    Set-Content -LiteralPath (Join-Path $drop 'SHA256SUMS.txt') -Value $hashes -Encoding utf8

    Write-Host "Release artifacts and SPDX SBOM are in $drop (version $Version, source $revision). No artifacts were published or signed."
}
finally { Pop-Location }
