using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Studio.Extensions;

namespace SimuKit.Studio.Hosting;

/// <summary>Host-created JSON editing session with validation, revision checks, and safe draft recovery.</summary>
public sealed class StudioEditorDocumentSession : IStudioEditorDocumentSession
{
    private const int MaximumJsonBytes = 4 * 1024 * 1024;
    private readonly object _gate = new();
    private readonly IStudioEditorDocumentHost _host;
    private readonly CancellationTokenSource _lifetime = new();
    private JsonNode _original;
    private JsonNode _draft;
    private bool _closed;
    private bool _committing;

    /// <summary>Creates an isolated document copy from a validated JSON object snapshot.</summary>
    public StudioEditorDocumentSession(string documentId, long baseRevision, JsonElement source, IStudioEditorDocumentHost host)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        ArgumentNullException.ThrowIfNull(host);
        if (baseRevision < 0) throw new ArgumentOutOfRangeException(nameof(baseRevision));
        if (source.ValueKind != JsonValueKind.Object) throw new ArgumentException("Editor documents must have a JSON object root.", nameof(source));

        DocumentId = documentId;
        BaseRevision = baseRevision;
        _host = host;
        _original = JsonNode.Parse(source.GetRawText())!;
        _draft = _original.DeepClone();
    }

    /// <inheritdoc />
    public string DocumentId { get; }

    /// <inheritdoc />
    public long BaseRevision { get; }

    /// <inheritdoc />
    public JsonElement Draft
    {
        get
        {
            lock (_gate)
            {
                EnsureOpen();
                return ToElement(_draft);
            }
        }
    }

    /// <inheritdoc />
    public bool IsDirty
    {
        get
        {
            lock (_gate)
            {
                EnsureOpen();
                return !JsonNode.DeepEquals(_original, _draft);
            }
        }
    }

    /// <inheritdoc />
    public bool TrySetDraft(string json, out string? error)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumJsonBytes)
        {
            error = "Editor JSON cannot exceed 4 MiB.";
            return false;
        }

        JsonNode? replacement;
        try { replacement = JsonNode.Parse(json); }
        catch (JsonException exception)
        {
            error = exception.Message;
            return false;
        }

        if (replacement is not JsonObject)
        {
            error = "Editor documents must have a JSON object root.";
            return false;
        }

        lock (_gate)
        {
            EnsureEditable();
            _draft = replacement;
        }
        error = null;
        return true;
    }

    /// <inheritdoc />
    public bool TrySetProperty(string propertyName, JsonElement value, out string? error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        if (!propertyName.StartsWith("/", StringComparison.Ordinal))
        {
            error = "Property paths must be JSON Pointers beginning with '/'.";
            return false;
        }

        string[] segments = propertyName[1..].Split('/').Select(UnescapePointerSegment).ToArray();
        if (segments.Length == 0 || segments.Any(segment => segment.Length == 0))
        {
            error = "Property path must identify a non-empty JSON object property.";
            return false;
        }

        JsonNode replacement;
        try { replacement = JsonNode.Parse(value.GetRawText()) ?? JsonValue.Create((string?)null)!; }
        catch (JsonException exception)
        {
            error = exception.Message;
            return false;
        }

        lock (_gate)
        {
            EnsureEditable();
            JsonObject root = (JsonObject)_draft.DeepClone();
            if (!TrySetAtPointer(root, segments, 0, replacement, propertyName, out error)) return false;
            if (System.Text.Encoding.UTF8.GetByteCount(root.ToJsonString()) > MaximumJsonBytes)
            {
                error = "Editor JSON cannot exceed 4 MiB.";
                return false;
            }
            _draft = root;
        }

        error = null;
        return true;
    }

    private static bool TrySetAtPointer(JsonNode current, string[] segments, int segmentIndex, JsonNode replacement,
        string pointer, out string? error)
    {
        string segment = segments[segmentIndex];
        bool isLeaf = segmentIndex == segments.Length - 1;
        if (current is JsonObject objectNode)
        {
            if (isLeaf)
            {
                objectNode[segment] = replacement;
                error = null;
                return true;
            }

            JsonNode? child = objectNode[segment];
            if (child is null && !objectNode.ContainsKey(segment))
            {
                child = new JsonObject();
                objectNode[segment] = child;
            }
            if (child is null)
            {
                error = $"Property path '{pointer}' does not resolve through JSON objects or arrays.";
                return false;
            }
            if (!TrySetAtPointer(child, segments, segmentIndex + 1, replacement, pointer, out error)) return false;
            error = null;
            return true;
        }

        if (current is JsonArray arrayNode && TryParseArrayIndex(segment, out int arrayIndex) && arrayIndex < arrayNode.Count)
        {
            if (isLeaf)
            {
                arrayNode[arrayIndex] = replacement;
                error = null;
                return true;
            }
            JsonNode? child = arrayNode[arrayIndex];
            if (child is null)
            {
                error = $"Property path '{pointer}' does not resolve through an existing array item.";
                return false;
            }
            if (!TrySetAtPointer(child, segments, segmentIndex + 1, replacement, pointer, out error)) return false;
            error = null;
            return true;
        }

        error = current is JsonArray
            ? $"Property path '{pointer}' contains an invalid or out-of-range array index '{segment}'."
            : $"Property path '{pointer}' does not resolve through JSON objects or arrays.";
        return false;
    }

    private static bool TryParseArrayIndex(string segment, out int index) =>
        int.TryParse(segment, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out index) &&
        index >= 0 && StringComparer.Ordinal.Equals(index.ToString(System.Globalization.CultureInfo.InvariantCulture), segment);

    /// <inheritdoc />
    public async ValueTask<StudioEditorValidationResult> ValidateAsync(CancellationToken cancellationToken = default)
    {
        JsonElement snapshot;
        lock (_gate)
        {
            EnsureOpen();
            snapshot = ToElement(_draft);
        }
        using CancellationTokenSource linked = CreateLinked(cancellationToken);
        return await _host.ValidateAsync(DocumentId, snapshot, linked.Token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<StudioEditorCommitResult> CommitAsync(CancellationToken cancellationToken = default)
    {
        JsonElement snapshot;
        lock (_gate)
        {
            EnsureEditable();
            _committing = true;
            snapshot = ToElement(_draft);
        }

        using CancellationTokenSource linked = CreateLinked(cancellationToken);
        try
        {
            StudioEditorValidationResult validation = await _host.ValidateAsync(DocumentId, snapshot, linked.Token).ConfigureAwait(false);
            if (!validation.IsValid) return StudioEditorCommitResult.Invalid;

            StudioEditorCommitResult result = await _host.CommitAsync(DocumentId, BaseRevision, snapshot, linked.Token).ConfigureAwait(false);
            if (result == StudioEditorCommitResult.Committed)
            {
                lock (_gate) _closed = true;
            }
            return result;
        }
        finally
        {
            lock (_gate) _committing = false;
        }
    }

    /// <inheritdoc />
    public void Discard()
    {
        bool cancel;
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            cancel = true;
        }
        if (cancel) _lifetime.Cancel();
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Discard();
        _lifetime.Dispose();
        return ValueTask.CompletedTask;
    }

    private CancellationTokenSource CreateLinked(CancellationToken caller) =>
        CancellationTokenSource.CreateLinkedTokenSource(caller, _lifetime.Token);

    private static JsonElement ToElement(JsonNode node)
    {
        using JsonDocument document = JsonDocument.Parse(node.ToJsonString());
        return document.RootElement.Clone();
    }

    private static string UnescapePointerSegment(string segment) => segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);

    private void EnsureOpen()
    {
        if (_closed) throw new ObjectDisposedException(nameof(StudioEditorDocumentSession));
    }

    private void EnsureEditable()
    {
        EnsureOpen();
        if (_committing) throw new InvalidOperationException("The editor document cannot be changed while the host is committing it.");
    }
}
