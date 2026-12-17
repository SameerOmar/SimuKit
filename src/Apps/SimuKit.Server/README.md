# SimuKit Server

`SimuKit.Server` hosts an authenticated, versioned management API over the existing SimuKit session APIs. It is a composition root; it does not alter Engine, plugin, or transport contracts. Simulation simulator endpoints stay on their selected transports and are not proxied through the control plane.

## Local loopback run

```powershell
$env:SIMUKIT_API_KEY = 'replace-with-a-local-secret'
dotnet run --project src/Apps/SimuKit.Server/SimuKit.Server.csproj -c Release
```

The built-in `demo` workspace is an HTTP-only sample under `profiles/server-demo.json`. `GET http://127.0.0.1:8080/health` is public. All `/api/v1` endpoints require `Authorization: Bearer <key>`.

## Configuration

- `SIMUKIT_PROFILE_ROOT` sets the trusted workspace/profile root. Defaults to the published `profiles` directory.
- `SIMUKIT_WORKSPACE_CATALOG` is a JSON object from safe IDs to relative workspace paths, for example `{"demo":"server-demo.json"}`. Requests can select only these IDs; path strings never come from requests.
- `SIMUKIT_API_KEY` plus optional `SIMUKIT_API_OWNER` configures one identity. `SIMUKIT_API_KEYS` configures multiple identities as a JSON array such as `[{"ownerId":"team-a","token":"secret-a"},{"ownerId":"team-b","token":"secret-b"}]`.
- `SIMUKIT_BIND_ADDRESS` accepts an IP literal and defaults to `127.0.0.1`; `SIMUKIT_PORT` defaults to `8080`.
- Non-loopback binding requires `SIMUKIT_ALLOW_REMOTE_BIND=true`, `SIMUKIT_TLS_CERTIFICATE`, and `SIMUKIT_ADVERTISED_ADDRESS` using HTTPS. Mount certificate material from a secret store; do not place passwords or tokens in source control.
- `SIMUKIT_TLS_CERTIFICATE_PASSWORD` supplies an optional certificate password. `GET /api/v1/info` reports bind and advertised management addresses separately.

Session limits and TTLs are finite defaults on `SimuKitServerOptions`. Embed the application and supply a validated options object to set server-specific quotas. Session IDs are scoped to the API owner. Cross-owner access returns 404. Deletion is idempotent; absolute lifetime and idle expiration both release the session and its resources.

## Docker

Build from the repository root with `docker build -f src/Apps/SimuKit.Server/Dockerfile -t simukit-server .`. Remote container binding needs a mounted TLS certificate and explicit bearer key. `eng/test-server-container.ps1` creates a temporary local development certificate, builds the image, checks authenticated health/plugin/session operations over HTTPS, and removes its container, image, and temporary certificate.

The sample simulated HTTP endpoint is bound independently inside the container. Publish the relevant simulator port and configure its transport for the target network when remote clients need to reach it. The server does not install drivers or expose OS serial simulators implicitly.
