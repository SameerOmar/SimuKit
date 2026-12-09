# Package consumer smoke

This intentionally uses `PackageReference` entries and no project references. From the repository root, first run `pwsh -NoProfile -File eng/pack-release.ps1 -SkipInstaller -SkipContainer` to pack the local prerelease packages. Then run:

```powershell
dotnet restore samples/SimuKit.PackageConsumer/SimuKit.PackageConsumer.csproj --force --configfile samples/SimuKit.PackageConsumer/NuGet.Config
dotnet run --project samples/SimuKit.PackageConsumer/SimuKit.PackageConsumer.csproj -c Release --no-restore
```

The package-only app loads the copied HTTP profile, starts a loopback payment simulator, sends one fictitious payment request, and prints its reply. Its local package source is `artifacts/p21/packages`; third-party dependencies restore from NuGet.org.
