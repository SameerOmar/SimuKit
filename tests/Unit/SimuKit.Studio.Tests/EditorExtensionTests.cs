using System.Text.Json;
using SimuKit.Studio.Contracts;
using SimuKit.Studio.Extensions;
using SimuKit.Studio.Hosting;
using SimuKit.UI.Avalonia.Controls;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Tests stable editor discovery and isolated document lifecycle behavior.</summary>
public sealed class EditorExtensionTests
{
    /// <summary>Verifies ordering and ordinal identifier lookup.</summary>
    [Fact]
    public void CatalogOrdersContributionsDeterministicallyAndUsesOrdinalIds()
    {
        StudioEditorCatalog catalog = new(
        [
            new TestContribution(new StudioEditorDescriptor("studio.editor.zeta", "Zeta", "simulator-profile", 2)),
            new TestContribution(new StudioEditorDescriptor("studio.editor.alpha", "Alpha", "simulator-profile", 1))
        ]);

        Assert.Equal(["studio.editor.alpha", "studio.editor.zeta"], catalog.Contributions.Select(item => item.Descriptor.Id));
        Assert.False(catalog.TryResolve("STUDIO.EDITOR.ALPHA", out _));
        Assert.Equal(2, catalog.ForDocumentKind("simulator-profile").Count);
    }

    /// <summary>Verifies duplicate and malformed identifiers are rejected.</summary>
    [Fact]
    public void CatalogRejectsDuplicateAndInvalidContributionIds()
    {
        Assert.Throws<InvalidDataException>(() => new StudioEditorCatalog(
        [
            new TestContribution(new StudioEditorDescriptor("studio.editor.serial", "Serial", "simulator-profile")),
            new TestContribution(new StudioEditorDescriptor("studio.editor.serial", "Duplicate", "simulator-profile"))
        ]));

        Assert.Throws<InvalidDataException>(() => new StudioEditorCatalog(
        [new TestContribution(new StudioEditorDescriptor("Studio.Editor.Serial", "Serial", "simulator-profile"))]));
    }

    /// <summary>Verifies JSON Pointer edits retain unknown fields and invalid JSON does not replace a valid draft.</summary>
    [Fact]
    public void JsonPropertyEditPreservesUnknownPropertiesAndInvalidJsonKeepsLastDraft()
    {
        FakeDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("""{"transport":{"plugin":"transport.serial","settings":{"baudRate":9600,"futureSetting":{"keep":true}}},"futureRoot":17}""");
        StudioEditorDocumentSession session = new("profile:serial", 12, source.RootElement, host);

        using JsonDocument newValue = JsonDocument.Parse("19200");
        Assert.True(session.TrySetProperty("/transport/settings/baudRate", newValue.RootElement, out string? error));
        Assert.Null(error);
        string lastValid = session.Draft.GetRawText();
        Assert.False(session.TrySetDraft("{ invalid", out error));
        Assert.NotNull(error);
        Assert.Equal(lastValid, session.Draft.GetRawText());
        Assert.Equal(17, session.Draft.GetProperty("futureRoot").GetInt32());
        Assert.True(session.Draft.GetProperty("transport").GetProperty("settings").GetProperty("futureSetting").GetProperty("keep").GetBoolean());
    }

    /// <summary>Verifies JSON Pointer edits create missing object parents for schema-driven nested fields.</summary>
    [Fact]
    public void JsonPropertyEditCreatesMissingObjectParentsAndRejectsScalarParents()
    {
        FakeDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("{}");
        StudioEditorDocumentSession session = new("profile:nested", 13, source.RootElement, host);
        using JsonDocument nestedValue = JsonDocument.Parse("25");
        Assert.True(session.TrySetProperty("/transport/settings/timeout", nestedValue.RootElement, out string? error));
        Assert.Null(error);
        Assert.Equal(25, session.Draft.GetProperty("transport").GetProperty("settings").GetProperty("timeout").GetInt32());

        using JsonDocument scalar = JsonDocument.Parse("7");
        Assert.True(session.TrySetProperty("/scalar", scalar.RootElement, out error));
        using JsonDocument replacement = JsonDocument.Parse("1");
        Assert.False(session.TrySetProperty("/scalar/child", replacement.RootElement, out error));
        Assert.NotNull(error);
        Assert.Equal(7, session.Draft.GetProperty("scalar").GetInt32());
    }

    /// <summary>Verifies JSON Pointer updates can address existing array items without creating or shifting elements.</summary>
    [Fact]
    public void JsonPropertyEditUpdatesExistingArrayItemsAndRejectsInvalidIndices()
    {
        FakeDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("""{"rules":[{"name":"first","enabled":true},{"name":"second"}],"future":9}""");
        StudioEditorDocumentSession session = new("profile:array", 14, source.RootElement, host);
        using JsonDocument replacement = JsonDocument.Parse("\"updated\"");

        Assert.True(session.TrySetProperty("/rules/1/name", replacement.RootElement, out string? error));
        Assert.Null(error);
        Assert.Equal("updated", session.Draft.GetProperty("rules")[1].GetProperty("name").GetString());
        Assert.Equal("first", session.Draft.GetProperty("rules")[0].GetProperty("name").GetString());
        Assert.Equal(9, session.Draft.GetProperty("future").GetInt32());

        Assert.False(session.TrySetProperty("/rules/2/name", replacement.RootElement, out error));
        Assert.Contains("out-of-range", error, StringComparison.Ordinal);
        Assert.False(session.TrySetProperty("/rules/01/name", replacement.RootElement, out error));
        Assert.Contains("invalid", error, StringComparison.Ordinal);
        Assert.Equal("updated", session.Draft.GetProperty("rules")[1].GetProperty("name").GetString());
    }

    /// <summary>Verifies invalid documents cannot commit and valid commits use the original revision.</summary>
    [Fact]
    public async Task InvalidDraftDoesNotReachHostCommitAndValidDraftCommitsAgainstBaseRevision()
    {
        FakeDocumentHost host = new() { Validation = new StudioEditorValidationResult(["invalid profile"]), CommitResult = StudioEditorCommitResult.Committed };
        using JsonDocument source = JsonDocument.Parse("""{"id":"serial-one"}""");
        StudioEditorDocumentSession session = new("profile:serial-one", 31, source.RootElement, host);
        await using (session.ConfigureAwait(false))
        {
            Assert.Equal(StudioEditorCommitResult.Invalid, await session.CommitAsync().ConfigureAwait(true));
            Assert.Equal(0, host.CommitCount);

            host.Validation = new StudioEditorValidationResult([]);
            Assert.Equal(StudioEditorCommitResult.Committed, await session.CommitAsync().ConfigureAwait(true));
            Assert.Equal(1, host.CommitCount);
            Assert.Equal(31, host.LastExpectedRevision);
            Assert.Equal("serial-one", host.LastCommitted!.Value.GetProperty("id").GetString());
            Assert.Throws<ObjectDisposedException>(() => _ = session.Draft);
        }
    }

    /// <summary>Verifies disposing an editor session cancels host validation already in progress.</summary>
    [Fact]
    public async Task DiscardCancelsInFlightValidation()
    {
        BlockingDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("{}");
        StudioEditorDocumentSession session = new("profile:serial-one", 1, source.RootElement, host);
        Task<StudioEditorValidationResult> validation = session.ValidateAsync().AsTask();
        await host.ValidationStarted.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        session.Discard();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => validation).ConfigureAwait(true);
    }

    /// <summary>Verifies an in-flight host commit prevents concurrent edits or duplicate commits.</summary>
    [Fact]
    public async Task CommitSerializesDocumentLifecycle()
    {
        BlockingDocumentHost host = new();
        using JsonDocument source = JsonDocument.Parse("{}");
        StudioEditorDocumentSession session = new("profile:serial-one", 1, source.RootElement, host);
        Task<StudioEditorCommitResult> firstCommit = session.CommitAsync().AsTask();
        await host.ValidationStarted.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

        Assert.Throws<InvalidOperationException>(() => session.TrySetDraft("{\"edited\":true}", out _));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.CommitAsync().AsTask()).ConfigureAwait(true);
        host.ReleaseValidation.TrySetResult();

        Assert.Equal(StudioEditorCommitResult.Committed, await firstCommit.ConfigureAwait(true));
    }

    /// <summary>Verifies JSON fallback and rejection of presenters without matching contributions.</summary>
    [Fact]
    public async Task AvaloniaPresenterCatalogCreatesJsonFallbackAndRejectsOrphanViews()
    {
        IStudioEditorContribution[] contributions = [new TestContribution(new StudioEditorDescriptor("studio.editor.serial", "Serial", "simulator-profile"))];
        AvaloniaStudioEditorPresenterCatalog catalog = new(contributions, []);

        Assert.False(catalog.TryResolve("studio.editor.serial", out _));
        using JsonDocument source = JsonDocument.Parse("{}");
        StudioEditorDocumentSession session = new("profile:serial", 1, source.RootElement, new FakeDocumentHost());
        await using (session.ConfigureAwait(false))
        {
            Assert.IsType<AvaloniaJsonFallbackEditorView>(catalog.CreateView("studio.editor.serial", session));
            Assert.Throws<KeyNotFoundException>(() => catalog.CreateView("studio.editor.missing", session));
        }
        Assert.Throws<InvalidDataException>(() => new AvaloniaStudioEditorPresenterCatalog(contributions, [new TestPresenter("studio.editor.unknown")]));
    }

    private sealed class TestContribution(StudioEditorDescriptor descriptor) : IStudioEditorContribution
    {
        public StudioEditorDescriptor Descriptor { get; } = descriptor;
    }

    private sealed class TestPresenter(string editorId) : IAvaloniaStudioEditorPresenter
    {
        public string EditorId { get; } = editorId;
        public global::Avalonia.Controls.Control CreateView(IStudioEditorDocumentSession document) => new global::Avalonia.Controls.Control();
    }

    private sealed class FakeDocumentHost : IStudioEditorDocumentHost
    {
        public StudioEditorValidationResult Validation { get; set; } = new([]);
        public StudioEditorCommitResult CommitResult { get; set; } = StudioEditorCommitResult.Committed;
        public int CommitCount { get; private set; }
        public long LastExpectedRevision { get; private set; }
        public JsonElement? LastCommitted { get; private set; }

        public ValueTask<StudioEditorValidationResult> ValidateAsync(string documentId, JsonElement draft, CancellationToken cancellationToken) => ValueTask.FromResult(Validation);

        public ValueTask<StudioEditorCommitResult> CommitAsync(string documentId, long expectedRevision, JsonElement draft, CancellationToken cancellationToken)
        {
            CommitCount++;
            LastExpectedRevision = expectedRevision;
            LastCommitted = draft.Clone();
            return ValueTask.FromResult(CommitResult);
        }
    }

    private sealed class BlockingDocumentHost : IStudioEditorDocumentHost
    {
        public TaskCompletionSource ValidationStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseValidation { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<StudioEditorValidationResult> ValidateAsync(string documentId, JsonElement draft, CancellationToken cancellationToken)
        {
            ValidationStarted.TrySetResult();
            await ReleaseValidation.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new StudioEditorValidationResult([]);
        }

        public ValueTask<StudioEditorCommitResult> CommitAsync(string documentId, long expectedRevision, JsonElement draft, CancellationToken cancellationToken) =>
            ValueTask.FromResult(StudioEditorCommitResult.Committed);
    }
}
