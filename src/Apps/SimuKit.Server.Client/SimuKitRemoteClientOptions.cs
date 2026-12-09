// -----------------------------------------------------------------------
//  <copyright file="SimuKitRemoteClientOptions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Client;

/// <summary>Connection and authentication settings for the remote server client.</summary>
public sealed record SimuKitRemoteClientOptions(Uri BaseAddress, string BearerToken)
{
    /// <summary>Validates an absolute HTTP(S) endpoint and a non-empty bearer token.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(BaseAddress);
        if (!BaseAddress.IsAbsoluteUri || BaseAddress.Scheme is not ("http" or "https"))
        {
            throw new ArgumentException("Server base address must be an absolute HTTP or HTTPS URI.", nameof(BaseAddress));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(BearerToken);
    }
}
