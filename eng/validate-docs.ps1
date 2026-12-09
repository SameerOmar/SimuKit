$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

$markdownFiles = @(
    'README.md',
    'README.md',
    'docs/getting-started.md',
    'docs/api-reference.md',
    'docs/schema-reference.md',
    'docs/plugin-guide.md',
    'docs/providers.md',
    'docs/contributing.md',
    'docs/10-security-release.md',
    'docs/release-readiness.md',
    'docs/releases/0.1.0-alpha.md',
    'samples/SimuKit.Quickstart.Http/README.md',
    'samples/SimuKit.Quickstart.InMemory/README.md'
)

foreach ($relativeFile in $markdownFiles) {
    $markdownPath = Join-Path $repositoryRoot $relativeFile
    if (-not (Test-Path -LiteralPath $markdownPath -PathType Leaf)) {
        throw "Documentation file is missing: $relativeFile"
    }

    $markdown = Get-Content -LiteralPath $markdownPath -Raw
    foreach ($match in [regex]::Matches($markdown, '\]\(([^)]+)\)')) {
        $target = $match.Groups[1].Value.Trim().Split('#')[0]
        if ([string]::IsNullOrWhiteSpace($target) -or $target -match '^[a-zA-Z][a-zA-Z0-9+.-]*:' -or $target.StartsWith('#')) {
            continue
        }

        $target = [Uri]::UnescapeDataString($target)
        $targetPath = Join-Path (Split-Path -Parent $markdownPath) $target
        if (-not (Test-Path -LiteralPath $targetPath)) {
            throw "Broken local link in $relativeFile`: $target"
        }
    }
}

foreach ($jsonPath in (Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'schemas') -Filter '*.json' -File -Recurse)) {
    Get-Content -LiteralPath $jsonPath.FullName -Raw | ConvertFrom-Json | Out-Null
}

foreach ($jsonPath in (Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'profiles') -Filter '*.json' -File -Recurse)) {
    Get-Content -LiteralPath $jsonPath.FullName -Raw | ConvertFrom-Json | Out-Null
}

Write-Host "Documentation links and JSON fixtures validated ($($markdownFiles.Count) Markdown files)."
