// -----------------------------------------------------------------------
//  <copyright file="SwitchingExtensionResolver.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Plugins;

namespace SimuKit.Studio.Core;

/// <summary>Routes extension creation between static defaults and one explicitly trusted plugin catalog.</summary>
public sealed class SwitchingExtensionResolver(IExtensionResolver defaults) : IExtensionResolver
{
    private IExtensionResolver? _trusted;

    /// <summary>Replaces the additional catalog after Studio has stopped its active session.</summary>
    public void SetTrustedResolver(IExtensionResolver? resolver) => Interlocked.Exchange(ref _trusted, resolver);

    /// <inheritdoc />
    public TContract Create<TContract>(string id, System.Text.Json.JsonElement settings, ExtensionContext context) where TContract : class
    {
        if (defaults.Describe<TContract>().Any(descriptor => StringComparer.Ordinal.Equals(descriptor.Id, id)))
            return defaults.Create<TContract>(id, settings, context);
        IExtensionResolver? trusted = Volatile.Read(ref _trusted);
        return trusted is not null
            ? trusted.Create<TContract>(id, settings, context)
            : throw new KeyNotFoundException($"No trusted extension with identifier '{id}' is registered.");
    }

    /// <inheritdoc />
    public IReadOnlyList<ExtensionDescriptor> Describe<TContract>() where TContract : class
    {
        IExtensionResolver? trusted = Volatile.Read(ref _trusted);
        return trusted is null ? defaults.Describe<TContract>() : defaults.Describe<TContract>().Concat(trusted.Describe<TContract>())
            .OrderBy(descriptor => descriptor.Id, StringComparer.Ordinal).ToArray();
    }
}
