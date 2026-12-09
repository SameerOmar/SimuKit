// -----------------------------------------------------------------------
//  <copyright file="CaptureDirection.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Recording;

/// <summary>Direction of bytes crossing a recording proxy.</summary>
public enum CaptureDirection
{
    /// <summary>Bytes forwarded from the proxy client to the configured upstream.</summary>
    ClientToUpstream,
    /// <summary>Bytes forwarded from the configured upstream to the proxy client.</summary>
    UpstreamToClient
}
