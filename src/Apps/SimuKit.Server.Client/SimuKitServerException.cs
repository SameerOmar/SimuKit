// -----------------------------------------------------------------------
//  <copyright file="SimuKitServerException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net;

namespace SimuKit.Server.Client;

/// <summary>Sanitized server response failure with HTTP and stable diagnostic codes.</summary>
public sealed class SimuKitServerException : HttpRequestException
{
    /// <summary>Creates a client exception from a structured API error response.</summary>
    public SimuKitServerException(HttpStatusCode statusCode, string code, string message)
        : base(message, null, statusCode)
    {
        Code = code;
    }

    /// <summary>Server's stable error code.</summary>
    public string Code { get; }
}
