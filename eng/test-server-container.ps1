param(
    [Parameter(Mandatory = $false)]
    [ValidateRange(1024, 65535)]
    [int]$Port = 18089
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$imageName = 'simukit-server-p18-smoke:local'
$containerName = 'simukit-server-p18-' + [Guid]::NewGuid().ToString('N')
$certificatePath = Join-Path ([System.IO.Path]::GetTempPath()) ($containerName + '.pfx')
$certificatePassword = [Guid]::NewGuid().ToString('N') + 'aA1!'
$apiKey = [Guid]::NewGuid().ToString('N')

try {
    & dotnet dev-certs https --export-path $certificatePath --password $certificatePassword | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not export the temporary localhost certificate for the container smoke test.' }

    & docker build --tag $imageName --file (Join-Path $repoRoot 'src/Apps/SimuKit.Server/Dockerfile') $repoRoot
    if ($LASTEXITCODE -ne 0) { throw 'Docker image build failed.' }

    $mount = 'type=bind,source=' + $certificatePath + ',target=/certs/server.pfx,readonly'
    & docker run --detach --rm --name $containerName --publish ('127.0.0.1:' + $Port + ':8080') `
        --env ('SIMUKIT_API_KEY=' + $apiKey) `
        --env 'SIMUKIT_BIND_ADDRESS=0.0.0.0' `
        --env 'SIMUKIT_ALLOW_REMOTE_BIND=true' `
        --env ('SIMUKIT_ADVERTISED_ADDRESS=https://127.0.0.1:' + $Port) `
        --env 'SIMUKIT_TLS_CERTIFICATE=/certs/server.pfx' `
        --env ('SIMUKIT_TLS_CERTIFICATE_PASSWORD=' + $certificatePassword) `
        --mount $mount $imageName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Container did not start.' }

    $baseAddress = 'https://127.0.0.1:' + $Port
    $ready = $false
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        & curl.exe --silent --show-error --insecure --fail ($baseAddress + '/health') 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
        Start-Sleep -Milliseconds 500
    }
    if (-not $ready) { throw 'Container health endpoint did not become ready.' }

    $authorizationHeader = 'Authorization: Bearer ' + $apiKey
    $contentTypeHeader = 'Content-Type: application/json'
    $pluginJson = & curl.exe --silent --show-error --insecure --fail --header $authorizationHeader ($baseAddress + '/api/v1/plugins')
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($pluginJson)) { throw 'Authenticated plugin endpoint failed.' }
    $sessionJson = & curl.exe --silent --show-error --insecure --fail --header $authorizationHeader --header $contentTypeHeader `
        --data-binary '{"workspaceId":"demo"}' ($baseAddress + '/api/v1/sessions')
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($sessionJson)) { throw 'Authenticated session creation failed.' }
    $session = $sessionJson | ConvertFrom-Json
    if (-not $session.session.id -or -not $session.session.simulators) { throw 'Container returned an incomplete ready session.' }
    Write-Output 'container API smoke passed'
}
finally {
    & docker stop $containerName 2>$null | Out-Null
    & docker image rm $imageName 2>$null | Out-Null
    if (Test-Path -LiteralPath $certificatePath) { Remove-Item -LiteralPath $certificatePath -Force }
}
