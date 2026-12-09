// -----------------------------------------------------------------------
//  <copyright file="ProvidersCommand.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Cli;

internal sealed class ProvidersCommand
{
    public async Task<int> ExecuteAsync(CliInvocation invocation)
    {
        List<string> arguments = invocation.Arguments;
        string action = CliArguments.RequirePositional(arguments, "providers action");
        using SimuKit.Defaults.DefaultPluginSet plugins = CliRuntime.CreatePluginSet();
        if (action == "list")
        {
            CliArguments.RequireNoArguments(arguments);
            object[] providers = plugins.Catalog.Describe<IVirtualSerialPortProvider>()
                .Select(provider => (object)new
                {
                    provider.Id,
                    provider.Name,
                    version = provider.Version.ToString(),
                    capabilities = provider.Capabilities,
                    platforms = provider.SupportedPlatforms
                }).ToArray();
            CliOutput.WriteSuccess(invocation, $"{providers.Length} virtual-port providers are registered.", new { providers });
            return 0;
        }

        if (action != "doctor") throw new CliCommandException(4, "CLI_USAGE", "Providers action must be list or doctor.");
        string? providerId = CliArguments.RequireOptionalPositional(arguments);
        CliArguments.RequireNoArguments(arguments);
        ExtensionDescriptor[] descriptors = plugins.Catalog.Describe<IVirtualSerialPortProvider>()
            .Where(provider => providerId is null || StringComparer.Ordinal.Equals(provider.Id, providerId))
            .ToArray();
        if (descriptors.Length == 0)
        {
            throw new CliCommandException(3, "PROVIDER_MISSING", providerId is null ? "No virtual-port provider is registered." : $"Provider '{providerId}' is not registered.");
        }

        List<ProviderCheckResult> results = new();
        foreach (ExtensionDescriptor descriptor in descriptors)
        {
            invocation.CancellationToken.ThrowIfCancellationRequested();
            JsonElement settings = GetProviderSettings(descriptor.Id);
            try
            {
                using JsonDocument settingsDocument = JsonDocument.Parse(settings.GetRawText());
                ExtensionContext context = new(plugins.Catalog, TimeProvider.System, _ => { });
                IVirtualSerialPortProvider provider = plugins.Catalog.Create<IVirtualSerialPortProvider>(descriptor.Id, settingsDocument.RootElement, context);
                ProviderAvailability availability = await provider.CheckAvailabilityAsync(invocation.CancellationToken).ConfigureAwait(false);
                results.Add(new ProviderCheckResult(descriptor.Id, availability.IsAvailable, availability.Reason));
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                results.Add(new ProviderCheckResult(descriptor.Id, false, "Provider settings or local dependency are unavailable."));
            }
        }

        bool allAvailable = results.All(result => result.Available);
        CliOutput.WriteSuccess(invocation, allAvailable ? "Provider checks passed." : "One or more providers are unavailable.", new { providers = results, available = allAvailable });
        return allAvailable ? 0 : 3;
    }

    private static JsonElement GetProviderSettings(string providerId)
    {
        string? executable = providerId switch
        {
            "virtualport.serialloom" => Environment.GetEnvironmentVariable("SIMUKIT_SERIALLOOM_CLI") ?? GetSerialLoomPath(),
            "virtualport.socat" => FindExecutable("socat") ?? GetSocatCandidate(),
            _ => null
        };
        Dictionary<string, object?> settings = new(StringComparer.Ordinal);
        if (executable is not null && providerId is "virtualport.serialloom" or "virtualport.socat")
        {
            settings["executablePath"] = executable;
        }

        return JsonSerializer.SerializeToElement(settings);
    }

    private static string? GetSerialLoomPath()
    {
        if (!OperatingSystem.IsWindows()) return null;
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return string.IsNullOrWhiteSpace(programFiles) ? null : Path.Combine(programFiles, "SerialLoom", "serialloom-cli.exe");
    }

    private static string GetSocatCandidate()
    {
        return OperatingSystem.IsWindows() ? Path.Combine(AppContext.BaseDirectory, "socat.exe") : "/usr/bin/socat";
    }

    private static string? FindExecutable(string name)
    {
        string[] extensions = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT").Split(';')
            : [string.Empty];
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (string extension in extensions)
            {
                string candidate = Path.Combine(directory, name + extension);
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
        }

        return null;
    }
}
