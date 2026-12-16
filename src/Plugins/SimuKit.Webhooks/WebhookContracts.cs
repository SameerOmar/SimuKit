// -----------------------------------------------------------------------
//  <copyright file="WebhookContracts.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Webhooks;

/// <summary>Immutable HTTP message built for a committed simulator notification.</summary>
public sealed record WebhookMessage(Uri Destination, string ContentType, ImmutableArray<byte> Body, ImmutableDictionary<string, string> Headers);

/// <summary>Inputs used to create a provider-shaped webhook body.</summary>
public sealed record WebhookFormatContext(CommittedActionContext Action, JsonElement ActionSettings, JsonElement Configuration, string EventId);

/// <summary>Signing inputs for one delivery attempt.</summary>
public sealed record WebhookSigningContext(string Secret, string? PublicKey, string? PrivateKeyPem, string? WebhookId, DateTimeOffset Timestamp, string EventId);

/// <summary>Creates a provider-shaped notification body and initial HTTP headers.</summary>
public interface IWebhookPayloadFormatter
{
    /// <summary>Formats a committed state transition into an owned HTTP request message.</summary>
    WebhookMessage Format(WebhookFormatContext context);
}

/// <summary>Signs an outbound notification without changing application-wide TLS policy.</summary>
public interface IWebhookSignatureProvider
{
    /// <summary>Signs the exact outbound destination and body for one delivery attempt.</summary>
    WebhookMessage Sign(WebhookMessage message, WebhookSigningContext context);
}
