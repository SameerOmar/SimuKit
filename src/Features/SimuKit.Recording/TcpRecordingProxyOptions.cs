// -----------------------------------------------------------------------
//  <copyright file="TcpRecordingProxyOptions.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------
using System.Net;

namespace SimuKit.Recording;

/// <summary>Explicit endpoint and resource configuration for a TCP recording proxy.</summary>
public sealed record TcpRecordingProxyOptions(IPAddress ListenAddress, int ListenPort, IPEndPoint Upstream, bool AllowRemoteUpstream = false, int MaximumConnections = 32, int BufferSize = 16_384)
{
    /// <summary>Validates loopback defaults and resource bounds.</summary>
    public void Validate()
    {
        if (ListenAddress is null || !IPAddress.IsLoopback(ListenAddress)) throw new ArgumentException("Proxy listener must use a loopback address.", nameof(ListenAddress));
        if (ListenPort is < 0 or > 65535) throw new ArgumentOutOfRangeException(nameof(ListenPort));
        if (Upstream is null) throw new ArgumentNullException(nameof(Upstream));
        if (!AllowRemoteUpstream && !IPAddress.IsLoopback(Upstream.Address)) throw new ArgumentException("Remote upstream requires explicit opt-in.", nameof(Upstream));
        if (MaximumConnections is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(MaximumConnections));
        if (BufferSize is < 256 or > 1_048_576) throw new ArgumentOutOfRangeException(nameof(BufferSize));
    }
}
