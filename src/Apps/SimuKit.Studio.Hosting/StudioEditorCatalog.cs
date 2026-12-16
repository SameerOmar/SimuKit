using SimuKit.Studio.Extensions;

namespace SimuKit.Studio.Hosting;

/// <summary>Deterministic registry of statically trusted Studio editor contributions.</summary>
public sealed class StudioEditorCatalog
{
    private readonly IReadOnlyDictionary<string, IStudioEditorContribution> _byId;

    /// <summary>Validates identities, rejects duplicate editor IDs, and stores contributions in stable order.</summary>
    public StudioEditorCatalog(IEnumerable<IStudioEditorContribution> contributions)
    {
        ArgumentNullException.ThrowIfNull(contributions);
        IStudioEditorContribution[] materialized = contributions.ToArray();
        if (materialized.Any(item => item is null)) throw new InvalidDataException("Editor contributions cannot be null.");
        IStudioEditorContribution[] ordered = materialized
            .OrderBy(item => item.Descriptor.Order)
            .ThenBy(item => item.Descriptor.Id, StringComparer.Ordinal)
            .ToArray();

        Dictionary<string, IStudioEditorContribution> byId = new(StringComparer.Ordinal);
        foreach (IStudioEditorContribution contribution in ordered)
        {
            ArgumentNullException.ThrowIfNull(contribution);
            StudioEditorDescriptor descriptor = contribution.Descriptor ?? throw new InvalidDataException("Editor contribution descriptor is required.");
            Validate(descriptor);
            if (!byId.TryAdd(descriptor.Id, contribution))
                throw new InvalidDataException($"A Studio editor with ID '{descriptor.Id}' is already registered.");
        }

        _byId = byId;
        Contributions = Array.AsReadOnly(ordered);
    }

    /// <summary>Gets all registered contributions in deterministic display order.</summary>
    public IReadOnlyList<IStudioEditorContribution> Contributions { get; }

    /// <summary>Finds a contribution using ordinal ID comparison.</summary>
    public bool TryResolve(string id, out IStudioEditorContribution? contribution) => _byId.TryGetValue(id, out contribution);

    /// <summary>Resolves contributions for a document kind in deterministic display order.</summary>
    public IReadOnlyList<IStudioEditorContribution> ForDocumentKind(string documentKind) =>
        Contributions.Where(item => StringComparer.Ordinal.Equals(item.Descriptor.DocumentKind, documentKind)).ToArray();

    private static void Validate(StudioEditorDescriptor descriptor)
    {
        if (string.IsNullOrWhiteSpace(descriptor.Id) || descriptor.Id.Length > 128 ||
            descriptor.Id.Any(character => !(character is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-')))
            throw new InvalidDataException("Editor IDs must use lowercase ASCII letters, digits, dots, underscores, or hyphens and be at most 128 characters.");
        if (string.IsNullOrWhiteSpace(descriptor.DisplayName)) throw new InvalidDataException($"Editor '{descriptor.Id}' must declare a display name.");
        if (string.IsNullOrWhiteSpace(descriptor.DocumentKind)) throw new InvalidDataException($"Editor '{descriptor.Id}' must declare a document kind.");
    }
}
