namespace SimuKit.Studio.Extensions;

/// <summary>Stable, platform-neutral identity and routing metadata for a Studio editor contribution.</summary>
/// <param name="Id">Namespaced editor identifier, compared using ordinal semantics.</param>
/// <param name="DisplayName">Localized or user-facing editor name.</param>
/// <param name="DocumentKind">Extensible document kind this editor handles, such as <c>simulator-profile</c>.</param>
/// <param name="Order">Deterministic ordering hint within an editor group.</param>
public sealed record StudioEditorDescriptor(string Id, string DisplayName, string DocumentKind, int Order = 0);
