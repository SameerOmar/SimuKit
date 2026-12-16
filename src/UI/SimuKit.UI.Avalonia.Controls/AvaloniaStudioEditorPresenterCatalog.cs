using SimuKit.Studio.Avalonia.Contracts;
using SimuKit.Studio.Extensions;

namespace SimuKit.UI.Avalonia.Controls;

/// <summary>Pairs Avalonia presenters with trusted editor contributions using stable IDs.</summary>
public sealed class AvaloniaStudioEditorPresenterCatalog
{
    private readonly IReadOnlyDictionary<string, IAvaloniaStudioEditorPresenter> _presenters;
    private readonly IReadOnlyDictionary<string, IStudioEditorContribution> _contributions;
    private readonly IReadOnlySet<string> _editorIds;

    /// <summary>Rejects duplicate and orphan presenters and stores known views using ordinal IDs.</summary>
    public AvaloniaStudioEditorPresenterCatalog(
        IEnumerable<IStudioEditorContribution> contributions,
        IEnumerable<IAvaloniaStudioEditorPresenter> presenters)
    {
        ArgumentNullException.ThrowIfNull(contributions);
        ArgumentNullException.ThrowIfNull(presenters);
        IStudioEditorContribution[] materialized = contributions.ToArray();
        if (materialized.Any(item => item is null)) throw new InvalidDataException("Editor contributions cannot be null.");
        Dictionary<string, IStudioEditorContribution> indexedContributions = new(StringComparer.Ordinal);
        foreach (IStudioEditorContribution contribution in materialized)
        {
            if (contribution.Descriptor is null || string.IsNullOrWhiteSpace(contribution.Descriptor.Id) ||
                !indexedContributions.TryAdd(contribution.Descriptor.Id, contribution))
                throw new InvalidDataException("Editor contributions must have unique, non-empty IDs.");
            if (contribution is IStudioEditorSchemaContribution schema && string.IsNullOrWhiteSpace(schema.DocumentSchemaJson))
                throw new InvalidDataException($"Editor '{contribution.Descriptor.Id}' declares an empty document schema.");
        }
        HashSet<string> editorIds = indexedContributions.Keys.ToHashSet(StringComparer.Ordinal);
        Dictionary<string, IAvaloniaStudioEditorPresenter> indexed = new(StringComparer.Ordinal);
        foreach (IAvaloniaStudioEditorPresenter presenter in presenters)
        {
            if (string.IsNullOrWhiteSpace(presenter.EditorId)) throw new InvalidDataException("Avalonia presenter ID is required.");
            if (!editorIds.Contains(presenter.EditorId)) throw new InvalidDataException($"Presenter '{presenter.EditorId}' has no platform-neutral editor contribution.");
            if (!indexed.TryAdd(presenter.EditorId, presenter)) throw new InvalidDataException($"Multiple Avalonia presenters target editor '{presenter.EditorId}'.");
        }
        _presenters = indexed;
        _contributions = indexedContributions;
        _editorIds = editorIds;
    }

    /// <summary>Resolves the Avalonia view adapter, or returns false for JSON fallback editors.</summary>
    public bool TryResolve(string editorId, out IAvaloniaStudioEditorPresenter? presenter) => _presenters.TryGetValue(editorId, out presenter);

    /// <summary>Creates a registered graphical view, or the advanced JSON fallback for a known editor without a presenter.</summary>
    public global::Avalonia.Controls.Control CreateView(string editorId, IStudioEditorDocumentSession document)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(editorId);
        ArgumentNullException.ThrowIfNull(document);
        if (!_editorIds.Contains(editorId)) throw new KeyNotFoundException($"Studio editor '{editorId}' is not registered.");
        if (_presenters.TryGetValue(editorId, out IAvaloniaStudioEditorPresenter? presenter))
            return presenter.CreateView(document) ?? throw new InvalidDataException($"Presenter '{editorId}' returned no view.");
        string? schema = ContributionsById(editorId) is IStudioEditorSchemaContribution schemaContribution
            ? schemaContribution.DocumentSchemaJson
            : null;
        return new AvaloniaJsonFallbackEditorView(document, schema);
    }

    private IStudioEditorContribution? ContributionsById(string editorId) => _contributions.TryGetValue(editorId, out IStudioEditorContribution? contribution) ? contribution : null;
}
