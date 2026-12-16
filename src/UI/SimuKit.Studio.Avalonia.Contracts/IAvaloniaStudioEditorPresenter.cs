using Avalonia.Controls;
using SimuKit.Studio.Extensions;

namespace SimuKit.Studio.Avalonia.Contracts;

/// <summary>Platform-specific presentation adapter for a platform-neutral Studio editor contribution.</summary>
public interface IAvaloniaStudioEditorPresenter
{
    /// <summary>Gets the editor ID paired with the contribution's descriptor.</summary>
    string EditorId { get; }

    /// <summary>Creates a view bound only to the host-provided isolated document session.</summary>
    /// <remarks>Views with asynchronous cleanup should implement <see cref="IAsyncDisposable"/>. The Studio host awaits view cleanup after detachment and before disposing host services.</remarks>
    Control CreateView(IStudioEditorDocumentSession document);
}
