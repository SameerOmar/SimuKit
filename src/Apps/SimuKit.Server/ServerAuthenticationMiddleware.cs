// -----------------------------------------------------------------------
//  <copyright file="ServerAuthenticationMiddleware.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace SimuKit.Server;

internal sealed class ServerAuthenticationMiddleware(RequestDelegate next, SimuKitServerOptions options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        if (!context.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        string? token = context.Request.Headers.Authorization.ToString();
        if (token is null || !token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            throw new ServerApiException(StatusCodes.Status401Unauthorized, "AUTH_REQUIRED", "A valid bearer token is required.");

        string suppliedToken = token[7..].Trim();
        byte[] suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(suppliedToken));
        foreach (ServerApiKey key in options.ApiKeys)
        {
            byte[] expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(key.Token));
            if (CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash))
            {
                ServerIdentity.SetOwnerId(context, key.OwnerId);
                await next(context).ConfigureAwait(false);
                return;
            }
        }

        throw new ServerApiException(StatusCodes.Status401Unauthorized, "AUTH_INVALID", "A valid bearer token is required.");
    }
}
