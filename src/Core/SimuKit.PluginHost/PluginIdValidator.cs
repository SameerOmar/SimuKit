// -----------------------------------------------------------------------
//  <copyright file="PluginIdValidator.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace SimuKit.PluginHost;

internal static partial class PluginIdValidator
{
    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex CanonicalIdPattern();

    public static void Validate(string id, string? file = null)
    {
        if (string.IsNullOrWhiteSpace(id) || !CanonicalIdPattern().IsMatch(id))
        {
            throw new PluginHostException("PLUGIN_ID_INVALID", "Plugin and extension IDs must use lowercase ASCII letters, digits, dot, underscore, or hyphen and begin with a letter or digit.", file: file);
        }
    }
}
