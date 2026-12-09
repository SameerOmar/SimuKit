// -----------------------------------------------------------------------
//  <copyright file="PluginManifest.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.PluginHost;

internal sealed record PluginManifest(
    string Id,
    Version Version,
    Version MinimumContractVersion,
    Version? MaximumContractVersion,
    string EntryAssembly,
    string EntryType,
    ImmutableArray<string> SupportedPlatforms)
{
    private const long MaximumManifestBytes = 1024 * 1024;

    public bool Matches(PluginDescriptor descriptor)
    {
        return StringComparer.Ordinal.Equals(Id, descriptor.Id) &&
        Version.Equals(descriptor.Version) &&
        MinimumContractVersion.Equals(descriptor.MinimumContractVersion) &&
        Equals(MaximumContractVersion, descriptor.MaximumContractVersion);
    }

    public bool SupportsCurrentPlatform()
    {
        if (SupportedPlatforms.IsDefaultOrEmpty || SupportedPlatforms.Contains("any", StringComparer.Ordinal))
        {
            return true;
        }

        string current = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsLinux() ? "linux"
            : OperatingSystem.IsMacOS() ? "osx"
            : "unknown";
        return SupportedPlatforms.Contains(current, StringComparer.Ordinal);
    }

    public static async ValueTask<PluginManifest> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length > MaximumManifestBytes)
            {
                throw Invalid("Plugin manifest exceeds the 1 MiB size limit.", path);
            }

            using JsonDocument document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw Invalid("Manifest root must be a JSON object.", path);
            }

            HashSet<string> propertyNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in root.EnumerateObject())
            {
                if (!propertyNames.Add(property.Name))
                {
                    throw Invalid($"Manifest contains duplicate field '{property.Name}'.", path);
                }
            }

            string id = RequiredString(root, "id", path);
            Version version = RequiredVersion(root, "version", path);
            Version minimum = RequiredVersion(root, "minimumContractVersion", path);
            Version? maximum = OptionalVersion(root, "maximumContractVersion", path);
            string entryAssembly = RequiredString(root, "entryAssembly", path);
            string entryType = RequiredString(root, "entryType", path);
            ImmutableArray<string> platforms = root.TryGetProperty("supportedPlatforms", out JsonElement platformValue)
                ? ReadStringArray(platformValue, "supportedPlatforms", path)
                : ImmutableArray<string>.Empty;
            if (maximum is not null && maximum < minimum)
            {
                throw Invalid("maximumContractVersion must not be lower than minimumContractVersion.", path);
            }

            return new PluginManifest(id, version, minimum, maximum, entryAssembly, entryType, platforms);
        }
        catch (PluginHostException)
        {
            throw;
        }
        catch (JsonException exception)
        {
            throw new PluginHostException("PLUGIN_MANIFEST_INVALID", "Plugin manifest is not valid JSON.", file: path, innerException: exception);
        }
        catch (IOException exception)
        {
            throw new PluginHostException("PLUGIN_MANIFEST_READ_FAILED", "Plugin manifest could not be read.", file: path, innerException: exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new PluginHostException("PLUGIN_MANIFEST_READ_FAILED", "Plugin manifest could not be read.", file: path, innerException: exception);
        }
    }

    private static string RequiredString(JsonElement root, string property, string path)
    {
        if (!root.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw Invalid($"Manifest field '{property}' is required and must be a non-empty string.", path);
        }

        return value.GetString()!;
    }

    private static Version RequiredVersion(JsonElement root, string property, string path)
    {
        string value = RequiredString(root, property, path);
        return Version.TryParse(value, out Version? version) ? version : throw Invalid($"Manifest field '{property}' must be a numeric version.", path);
    }

    private static Version? OptionalVersion(JsonElement root, string property, string path)
    {
        if (!root.TryGetProperty(property, out JsonElement element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return element.ValueKind == JsonValueKind.String && Version.TryParse(element.GetString(), out Version? version)
            ? version
            : throw Invalid($"Manifest field '{property}' must be a numeric version when specified.", path);
    }

    private static ImmutableArray<string> ReadStringArray(JsonElement element, string property, string path)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw Invalid($"Manifest field '{property}' must be an array of strings.", path);
        }

        ImmutableArray<string>.Builder values = ImmutableArray.CreateBuilder<string>();
        foreach (JsonElement value in element.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            {
                throw Invalid($"Manifest field '{property}' must contain only non-empty strings.", path);
            }

            values.Add(value.GetString()!);
        }

        return values.ToImmutable();
    }

    private static PluginHostException Invalid(string message, string path)
    {
        return new("PLUGIN_MANIFEST_INVALID", message, file: path);
    }
}
