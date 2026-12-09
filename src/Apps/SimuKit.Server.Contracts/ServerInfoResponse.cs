// -----------------------------------------------------------------------
//  <copyright file="ServerInfoResponse.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server.Contracts;

/// <summary>Management endpoint bind and advertised addresses, kept distinct for container and proxy deployments.</summary>
public sealed record ServerInfoResponse(string ApiVersion, string BindAddress, string AdvertisedAddress, bool TlsEnabled);
