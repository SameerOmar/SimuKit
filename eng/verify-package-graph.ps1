param(
    [Parameter(Mandatory = $true)]
    [string]$PackageDirectory,
    [Parameter(Mandatory = $false)]
    [string]$Version = '0.1.0-alpha'
)

$ErrorActionPreference = 'Stop'
$packageRoot = (Resolve-Path -LiteralPath $PackageDirectory).Path
$packages = @(Get-ChildItem -LiteralPath $packageRoot -Filter '*.nupkg' -File | Where-Object { $_.Name -notlike '*.symbols.nupkg' })
$symbols = @(Get-ChildItem -LiteralPath $packageRoot -Filter '*.snupkg' -File)
if ($packages.Count -lt 20) { throw "Expected at least 20 framework/tool packages; found $($packages.Count)." }
if ($symbols.Count -ne $packages.Count) { throw "Expected one symbols package per package ($($packages.Count)); found $($symbols.Count)." }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$manifests = @{}
foreach ($package in $packages) {
    $archive = [System.IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $nuspecEntry = $archive.Entries | Where-Object { $_.FullName -like '*.nuspec' } | Select-Object -First 1
        if (-not $nuspecEntry) { throw "Package has no nuspec: $($package.Name)" }
        foreach ($requiredEntry in @('README.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md')) {
            if (-not ($archive.Entries | Where-Object FullName -eq $requiredEntry)) {
                throw "Package $($package.Name) is missing $requiredEntry."
            }
        }

        if (-not ($archive.Entries | Where-Object { $_.FullName -match '\.xml$' -and $_.FullName -ne 'tools/net10.0/any/DotnetToolSettings.xml' })) {
            throw "Package $($package.Name) does not include XML API documentation."
        }

        $reader = [System.IO.StreamReader]::new($nuspecEntry.Open())
        try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $metadata = $manifest.package.metadata
        if ($metadata.version -ne $Version) { throw "Unexpected version '$($metadata.version)' in $($package.Name)." }
        if ($metadata.license.InnerText -ne 'Apache-2.0' -or $metadata.license.type -ne 'expression') { throw "Package $($package.Name) does not declare Apache-2.0." }
        if ($metadata.repository.url -ne 'https://github.com/SameerOmar/SimuKit' -or [string]::IsNullOrWhiteSpace($metadata.repository.commit)) {
            throw "Package $($package.Name) is missing its source repository URL or commit metadata."
        }
        $dependencyIds = @($metadata.SelectNodes(".//*[local-name()='dependency']") | ForEach-Object { $_.id })
        if ($dependencyIds | Where-Object { $_ -match 'Studio|WPF' }) { throw "Framework package $($package.Name) depends on a WPF/Studio package." }
        $manifests[$metadata.id] = $dependencyIds
    }
    finally { $archive.Dispose() }
}

foreach ($package in $packages) {
    $symbolPackage = Join-Path $packageRoot ($package.BaseName + '.snupkg')
    if (-not (Test-Path -LiteralPath $symbolPackage)) { throw "Symbol package is missing for $($package.Name)." }
    $symbolArchive = [System.IO.Compression.ZipFile]::OpenRead($symbolPackage)
    try {
        if (-not ($symbolArchive.Entries | Where-Object { $_.FullName -like '*.pdb' })) {
            throw "Symbol package $([System.IO.Path]::GetFileName($symbolPackage)) contains no PDB files."
        }
    }
    finally { $symbolArchive.Dispose() }
}

if (-not $manifests.ContainsKey('SimuKit.Engine')) { throw 'SimuKit.Engine package is missing.' }
if ($manifests['SimuKit.Engine'] -contains 'SimuKit.Transport.Serial' -or $manifests['SimuKit.Engine'] -contains 'SimuKit.VirtualPort.Providers') {
    throw 'The Engine package must not pull serial transports or providers.'
}
if (-not $manifests.ContainsKey('SimuKit.Testing.Defaults') -or -not ($manifests['SimuKit.Testing.Defaults'] -contains 'SimuKit.Defaults')) {
    throw 'The explicit Testing.Defaults composition package must depend on SimuKit.Defaults.'
}

Write-Host "Verified $($packages.Count) NuGet packages and $($symbols.Count) symbol packages; Engine dependency isolation passed."
