using System.ComponentModel;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SimuKit.Studio.Extensions;
using SimuKit.Studio.Hosting;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Graphical serial profile editor built from the shared Studio workspace model and services.</summary>
public partial class SerialEditorView : UserControl, IAsyncDisposable
{
    private readonly TextBlock _editorSessionStatus;
    private WorkspaceViewModel? _workspace;
    private StudioEditorDocumentSession? _session;
    private SerialEditorDocumentSessionFactory? _sessionFactory;
    private string? _documentId;
    private bool _draftIsValid = true;
    private bool _applyingCommittedDraft;
    private readonly List<Task> _sessionDisposals = [];
    private Task? _saveOperation;

    /// <summary>Creates the serial editor view.</summary>
    public SerialEditorView()
    {
        AvaloniaXamlLoader.Load(this);
        _editorSessionStatus = this.FindControl<TextBlock>("EditorSessionStatus") ??
            throw new InvalidOperationException("Serial editor session status control was not loaded.");
    }

    internal SerialEditorView(StudioShellViewModel shell, IStudioEditorDocumentSession document,
        SerialEditorDocumentSessionFactory sessionFactory) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sessionFactory);
        _workspace = shell.Workspace;
        _sessionFactory = sessionFactory;
        _documentId = document.DocumentId;
        _session = document as StudioEditorDocumentSession ?? throw new ArgumentException(
            "The built-in Serial editor requires the host's disposable document session.", nameof(document));
        _workspace.PropertyChanged += WorkspacePropertyChanged;
        DataContext = shell;
        SetSessionStatus("Isolated profile draft is ready. Apply settings to update the draft, then validate and save.");
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        WorkspaceViewModel? nextWorkspace = (DataContext as StudioShellViewModel)?.Workspace;
        if (!ReferenceEquals(_workspace, nextWorkspace))
        {
            if (_workspace is not null) _workspace.PropertyChanged -= WorkspacePropertyChanged;
            _workspace = nextWorkspace;
            if (_workspace is not null) _workspace.PropertyChanged += WorkspacePropertyChanged;
        }

        if (_workspace is null)
        {
            CloseSession();
        }
        else if (_session is null || !StringComparer.Ordinal.Equals(_workspace.SelectedProfile?.FullPath, _documentId)) SelectDocument();
        else SynchronizeDraft();
        base.OnDataContextChanged(e);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (_workspace is not null) _workspace.PropertyChanged -= WorkspacePropertyChanged;
        _workspace = null;
        CloseSession();
        base.OnDetachedFromVisualTree(e);
    }

    private void WorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceViewModel.SelectedProfile)) SelectDocument();
        else if (e.PropertyName == nameof(WorkspaceViewModel.ProfileJson)) SynchronizeDraft();
    }

    private void SelectDocument()
    {
        if (_workspace?.SelectedProfile is not { } selected)
        {
            CloseSession();
            SetSessionStatus("Select a profile to open an isolated editor document.");
            return;
        }

        if (StringComparer.Ordinal.Equals(selected.FullPath, _documentId))
        {
            SynchronizeDraft();
            return;
        }

        CloseSession();
        if (_sessionFactory is null)
        {
            SetSessionStatus("The host did not provide a Serial document-session factory.");
            return;
        }
        try
        {
            _session = _sessionFactory.CreateForSelectedProfile();
            _documentId = _session.DocumentId;
            _draftIsValid = true;
            SetSessionStatus("Isolated profile draft is ready. Apply settings to update the draft, then validate and save.");
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            _draftIsValid = false;
            SetSessionStatus($"Could not open the profile editing session: {exception.Message}");
        }
    }

    private void SynchronizeDraft()
    {
        if (_applyingCommittedDraft || _session is null || _workspace is null) return;
        try
        {
            _draftIsValid = _session.TrySetDraft(_workspace.ProfileJson, out string? error);
            SetSessionStatus(_draftIsValid
                ? "Profile changes are held in an isolated draft until validation and save."
                : $"Draft is invalid and cannot be committed: {error}");
        }
        catch (ObjectDisposedException)
        {
            _draftIsValid = false;
            SetSessionStatus("The edit session is closed. Select the profile again to continue.");
        }
        catch (InvalidOperationException exception)
        {
            _draftIsValid = false;
            SetSessionStatus($"Draft synchronization paused: {exception.Message}");
        }
    }

    private void SaveProfile(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_saveOperation is { IsCompleted: false }) return;
        _saveOperation = SaveProfileAsync();
    }

    private async Task SaveProfileAsync()
    {
        if (_workspace is null || _session is null)
        {
            SetSessionStatus("Select a serial profile before saving.");
            return;
        }
        WorkspaceViewModel workspace = _workspace;
        if (!_draftIsValid)
        {
            SetSessionStatus("The current JSON draft is invalid. Correct it before saving; the last valid draft is preserved.");
            return;
        }

        try
        {
            // Fold the graphical fields into the portable JSON draft before validation. If the
            // advanced JSON box is invalid, the earlier guard preserves it without overwriting.
            if (!_workspace.TryApplySerialSettingsToDraft())
            {
                SetSessionStatus(_workspace.SerialDiagnosticsStatus);
                return;
            }
            if (!_draftIsValid)
            {
                SetSessionStatus("Serial settings were not applied. Correct the profile draft before saving.");
                return;
            }

            StudioEditorDocumentSession session = _session
                ?? throw new InvalidOperationException("The Serial editor session changed while applying settings. Reopen the profile before saving.");
            StudioEditorValidationResult validation = await session.ValidateAsync().ConfigureAwait(true);
            if (!validation.IsValid)
            {
                SetSessionStatus(string.Join(" ", validation.Diagnostics));
                return;
            }

            _applyingCommittedDraft = true;
            StudioEditorCommitResult result;
            try { result = await session.CommitAsync().ConfigureAwait(true); }
            finally { _applyingCommittedDraft = false; }
            if (result != StudioEditorCommitResult.Committed)
            {
                SetSessionStatus(result switch
                {
                    StudioEditorCommitResult.Invalid => "The profile failed validation and was not saved.",
                    StudioEditorCommitResult.Conflict => "The selected profile changed while it was being edited. Reopen the profile before saving.",
                    _ => "The profile editing session is closed. Reopen it before saving."
                });
                return;
            }

            // The committed draft becomes the workspace's pending profile snapshot. The existing
            // WorkspaceStore command remains the persistence boundary and performs atomic file replacement.
            SerialEditorDocumentSessionFactory sessionFactory = _sessionFactory
                ?? throw new InvalidOperationException("The Serial editor session factory is unavailable.");
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (ReferenceEquals(_session, session)) _session = null;
            });
            await session.DisposeAsync().ConfigureAwait(true);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_workspace is null || _session is not null) return;
                _session = sessionFactory.CreateForSelectedProfile();
                _documentId = _session.DocumentId;
                _draftIsValid = true;
            });
            Task? saveTask = null;
            await Dispatcher.UIThread.InvokeAsync(() => saveTask = workspace.SaveCommand.ExecuteAsync(null)).ConfigureAwait(true);
            if (saveTask is null) throw new InvalidOperationException("The workspace save command was not dispatched.");
            await saveTask.ConfigureAwait(false);
            SetSessionStatus(workspace.LastSaveSucceeded
                ? "Profile validated and saved atomically."
                : $"Profile draft was validated, but disk save failed: {workspace.Status}");
        }
        catch (OperationCanceledException)
        {
            SetSessionStatus("Profile validation or save was canceled.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException)
        {
            SetSessionStatus($"Profile was not saved: {exception.Message}");
        }
    }

    private void CloseSession()
    {
        if (_session is not null)
        {
            StudioEditorDocumentSession session = _session;
            _session = null;
            _sessionDisposals.Add(DiscardAndDisposeAsync(session));
        }
        _documentId = null;
        _draftIsValid = true;
    }

    /// <summary>Waits for document-session cleanup started during profile changes or visual detachment.</summary>
    public async ValueTask DisposeAsync()
    {
        CloseSession();
        await Task.WhenAll(_sessionDisposals).ConfigureAwait(false);
        if (_saveOperation is not null) await _saveOperation.ConfigureAwait(false);
    }

    private static async Task DiscardAndDisposeAsync(StudioEditorDocumentSession session)
    {
        session.Discard();
        await session.DisposeAsync().ConfigureAwait(false);
    }

    private void SetSessionStatus(string text)
    {
        if (Dispatcher.UIThread.CheckAccess()) _editorSessionStatus.Text = text;
        else Dispatcher.UIThread.Post(() => _editorSessionStatus.Text = text);
    }

}
