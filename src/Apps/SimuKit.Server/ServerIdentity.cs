// -----------------------------------------------------------------------
//  <copyright file="ServerIdentity.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace SimuKit.Server;

internal static class ServerIdentity
{
    private const string OwnerItemKey = "SimuKit.OwnerId";

    public static string GetOwnerId(HttpContext context)
    {
        return context.Items.TryGetValue(OwnerItemKey, out object? ownerId) && ownerId is string value
            ? value
            : throw new ServerApiException(StatusCodes.Status401Unauthorized, "AUTH_REQUIRED", "A valid bearer token is required.");
    }

    public static void SetOwnerId(HttpContext context, string ownerId)
    {
        context.Items[OwnerItemKey] = ownerId;
    }
}
