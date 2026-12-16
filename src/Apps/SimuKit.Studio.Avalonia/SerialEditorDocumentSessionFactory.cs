using System.Text.Json;
using Avalonia.Threading;
using SimuKit.Studio.Core;
using SimuKit.Studio.Extensions;
using SimuKit.Studio.Hosting;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia;

/// <summary>Creates host-controlled Serial editor sessions for the currently selected workspace profile.</summary>
public sealed class SerialEditorDocumentSessionFactory
{
    private readonly WorkspaceViewModel _workspace;
    private long _revision;

    /// <summary>Creates a session factory over the shared production workspace view model.</summary>
    public SerialEditorDocumentSessionFactory(WorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        _workspace = workspace;
    }

    /// <summary>Gets the latest host revision used to reject stale Serial editor commits.</summary>
    public long CurrentRevision => Interlocked.Read(ref _revision);

    /// <summary>Opens an isolated session from the currently selected profile snapshot.</summary>
    public StudioEditorDocumentSession CreateForSelectedProfile()
    {
        WorkspaceProfileDocument profile = _workspace.SelectedProfile ?? throw new InvalidOperationException("Select a profile before opening the Serial editor.");
        using JsonDocument source = JsonDocument.Parse(_workspace.ProfileJson);
        long revision = Interlocked.Increment(ref _revision);
        return new StudioEditorDocumentSession(profile.FullPath, revision, source.RootElement,
            new SerialDocumentHost(this, _workspace, profile.FullPath, revision));
    }

    private sealed class SerialDocumentHost(
        SerialEditorDocumentSessionFactory owner,
        WorkspaceViewModel workspace,
        string documentId,
        long revision) : IStudioEditorDocumentHost
    {
        public async ValueTask<StudioEditorValidationResult> ValidateAsync(string requestedDocumentId, JsonElement draft, CancellationToken cancellationToken)
        {
            return await Dispatcher.UIThread.InvokeAsync(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!StringComparer.Ordinal.Equals(requestedDocumentId, documentId) ||
                    !StringComparer.Ordinal.Equals(workspace.SelectedProfile?.FullPath, documentId))
                    return new StudioEditorValidationResult(["The edited profile is no longer selected."]);
                if (owner.CurrentRevision != revision)
                    return new StudioEditorValidationResult(["A newer Serial editing session replaced this draft."]);
                return new StudioEditorValidationResult(workspace.ValidateSerialEditorDraft(draft));
            }, DispatcherPriority.Normal, cancellationToken);
        }

        public async ValueTask<StudioEditorCommitResult> CommitAsync(string requestedDocumentId, long expectedRevision, JsonElement draft, CancellationToken cancellationToken)
        {
            StudioEditorCommitResult result = StudioEditorCommitResult.Closed;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!StringComparer.Ordinal.Equals(requestedDocumentId, documentId) ||
                    !StringComparer.Ordinal.Equals(workspace.SelectedProfile?.FullPath, documentId)) return;
                if (expectedRevision != revision || owner.CurrentRevision != revision)
                {
                    result = StudioEditorCommitResult.Conflict;
                    return;
                }

                workspace.SetProfileJson(draft.GetRawText());
                result = StudioEditorCommitResult.Committed;
            }, DispatcherPriority.Normal, cancellationToken);
            return result;
        }
    }
}
