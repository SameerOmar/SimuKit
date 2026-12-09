# Release readiness

SimuKit is a prerelease. P21 provides repeatable artifact construction and local verification; it does not publish packages, sign binaries, establish support guarantees, or replace legal review.

## Build and verify

On Windows with .NET SDK 10, PowerShell 7, Docker Desktop (for the server image), and NSIS 3.13 (for the setup executable):

```powershell
dotnet tool restore
pwsh -NoProfile -File eng/pack-release.ps1 -Version 0.1.0-alpha
```

The script restores and builds the solution, compares public library APIs to the P20 baseline, packs libraries and the CLI tool with symbols, inspects the package graph, restores/runs a package-only consumer against a local feed, installs/runs the packaged CLI, audits dependency advisories, runs the in-memory/loopback HTTP smoke benchmark, publishes portable Windows Studio, builds and smoke-tests the unprivileged server image, creates/validates SPDX 2.2 SBOM data, and emits SHA-256 hashes under `artifacts/p21/distribution`.

For environments without NSIS or Docker, `-SkipInstaller` and `-SkipContainer` allow the independent artifacts to be checked. Such an invocation is partial evidence and cannot satisfy the full release artifact gate. Artifacts are disposable local outputs and are excluded from source control.

## Evidence and platform matrix

| Platform | Evidence available | Release claim |
|---|---|---|
| Windows x64 | Full Release build/test; WPF startup smoke; optional SerialLoom/socat/provider tests; P21 portable publish, installer and Docker validations when the tools are available | Windows x64 development and portable Studio artifacts; serial compatibility is provider-specific |
| Linux x64 | Headless CI build/tests; Docker server image is Linux-based | Headless engine and container path; no WPF |
| macOS | Headless CI build/tests | Headless engine only; no WPF or virtual serial provider support claim |

The matrix records CI/test scope, not a long-term support policy. Hardware, third-party providers, interactive accessibility, signing and other target architectures need separate evidence.

## Human release gate

Before any public publication, a maintainer must inspect the generated package contents and SBOM, review the vulnerability report and third-party terms, approve the version and notes, perform trademark/name review, obtain any required signing credentials, and explicitly authorize publication. In particular, `JsonSchema.Net` NuGet binaries include an `OSMFEULA.txt` maintenance-fee agreement in addition to the MIT source license; distribution counsel/maintainer review is required for the intended use. No CI workflow in this repository publishes packages or images.

## P21 baseline notes

- Public package API is compared to commit `13c5459`, the recorded P20 baseline. Intentional contract breaks require a new baseline decision and migration documentation.
- Package release version defaults to `0.1.0-alpha`; APIs and schemas remain prerelease and may change.
- The generated Docker tar is an archive of a local image, not a registry publication.
- Benchmarks are smoke measurements without a controlled runner, repeated samples, statistical analysis, or hardware/protocol qualification. They are not performance guarantees.
- Installer artifacts are unsigned and install per-user. Signing and interactive/accessibility acceptance remain outside this automated gate.
