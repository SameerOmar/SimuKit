# Third-party notices

SimuKit's original source is licensed under Apache-2.0; see `LICENSE`.

The repository uses third-party NuGet packages listed in `Directory.Packages.props` and the transitive dependency graph recorded in the release SPDX SBOM. Package publishers' license expressions and notices are authoritative. The release workflow generates an SPDX SBOM for artifacts and retains the generated package license metadata; this summary is not a replacement for those component licenses.

Direct package dependencies currently include:

| Package | Version | License recorded by upstream package metadata |
|---|---:|---|
| JsonSchema.Net | 9.7.1 | MIT source license; its NuGet binary package also includes `OSMFEULA.txt` with a maintenance-fee agreement for certain revenue-generating users. Legal review is required before public distribution. |
| Jint | 4.18.2 | BSD-2-Clause |
| System.IO.Ports | 10.0.15 | MIT |
| xunit | 2.9.3 | Apache-2.0 |
| xunit.runner.visualstudio | 3.1.5 | Apache-2.0 |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| Microsoft.Extensions.Hosting | 10.0.15 | MIT |

Transitive dependencies and platform runtime components must be reviewed in the generated SBOM before distributing an artifact. SerialLoom, socat, and virtual serial drivers are external operator-installed prerequisites and are not included in SimuKit installers or containers.

Release toolchain components are not embedded as dependencies of the framework: Microsoft SBOM Tool is MIT-licensed; NSIS is separately distributed under its documented license terms and only the generated installer is a SimuKit artifact. The installer uses the zlib compression mode. See `docs/10-security-release.md` for the release review gates.
