$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('simukit-p16-package-' + [guid]::NewGuid().ToString('N'))
$packageDirectory = Join-Path $temporaryRoot 'packages'
$consumerDirectory = Join-Path $temporaryRoot 'consumer'
New-Item -ItemType Directory -Force $packageDirectory, $consumerDirectory | Out-Null
try {
    dotnet pack (Join-Path $repositoryRoot 'src/Core/SimuKit.Abstractions/SimuKit.Abstractions.csproj') -c Release -o $packageDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Packing SimuKit.Abstractions failed.' }

    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><PackageReference Include="SimuKit.Abstractions" Version="0.1.0-alpha" /></ItemGroup>
</Project>
"@ | Set-Content (Join-Path $consumerDirectory 'ExternalConsumer.csproj')

    @"
ExternalPlugin plugin = new();
ExternalRegistry registry = new();
plugin.Register(registry);
return plugin.Descriptor.Id == "external.consumer" && registry.ExtensionId == "protocol.external" && registry.Factory is not null ? 0 : 1;
"@ | Set-Content (Join-Path $consumerDirectory 'Program.cs')

    @"
using SimuKit.Abstractions.Plugins;

public sealed class ExternalPlugin : ISimulatorPlugin
{
    public PluginDescriptor Descriptor { get; } = new("external.consumer", new Version(1, 0), new Version(1, 0));
    public void Register(IPluginRegistry registry) => registry.Register<IProtocolAdapter>("protocol.external", new ExternalFactory(), new ExtensionDescriptor(typeof(IProtocolAdapter), "protocol.external", "External", new Version(1, 0)));
}
"@ | Set-Content (Join-Path $consumerDirectory 'ExternalPlugin.cs')

    @"
using SimuKit.Abstractions.Plugins;

public sealed class ExternalRegistry : IPluginRegistry
{
    public string? ExtensionId { get; private set; }
    public object? Factory { get; private set; }
    public void Register<TContract>(string id, IExtensionFactory<TContract> factory, ExtensionDescriptor descriptor) where TContract : class
    {
        ExtensionId = id;
        Factory = factory;
    }
}
"@ | Set-Content (Join-Path $consumerDirectory 'ExternalRegistry.cs')

    @"
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

public sealed class ExternalFactory : IProtocolAdapterFactory
{
    public IProtocolAdapter Create(ExtensionContext context, JsonElement settings) => new ExternalAdapter();
}
"@ | Set-Content (Join-Path $consumerDirectory 'ExternalFactory.cs')

    @"
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

public sealed class ExternalAdapter : IProtocolAdapter
{
    public ProtocolDecodeResult Decode(TransportEnvelope frame, ProtocolContext context) => new(ProtocolDecodeStatus.Invalid, null, "COMPILE_CHECK_ONLY");
    public TransportEnvelope Encode(ProtocolMessage message, ProtocolContext context) => new("external", []);
}
"@ | Set-Content (Join-Path $consumerDirectory 'ExternalAdapter.cs')

    dotnet restore (Join-Path $consumerDirectory 'ExternalConsumer.csproj') --source $packageDirectory --source 'https://api.nuget.org/v3/index.json'
    if ($LASTEXITCODE -ne 0) { throw 'Restoring the external package consumer failed.' }
    dotnet build (Join-Path $consumerDirectory 'ExternalConsumer.csproj') -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Building the external package consumer failed.' }
    dotnet run --project (Join-Path $consumerDirectory 'ExternalConsumer.csproj') -c Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Running the external package consumer failed.' }
}
finally {
    if (Test-Path -LiteralPath $temporaryRoot) { Remove-Item -LiteralPath $temporaryRoot -Recurse -Force }
}
