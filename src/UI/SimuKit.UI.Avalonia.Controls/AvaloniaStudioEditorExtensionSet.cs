using System.Reflection;
using System.Runtime.Loader;
using SimuKit.Studio.Avalonia.Contracts;
using SimuKit.Studio.Extensions;

namespace SimuKit.UI.Avalonia.Controls;

/// <summary>Loaded, trusted editor contributions and presenters backed by collectible companion contexts.</summary>
public sealed class AvaloniaStudioEditorExtensionSet : IAsyncDisposable
{
    private IStudioEditorContribution[]? _contributions;
    private IAvaloniaStudioEditorPresenter[]? _presenters;
    private AssemblyLoadContext[]? _loadContexts;
    private readonly WeakReference[] _loadContextReferences;

    internal AvaloniaStudioEditorExtensionSet(IStudioEditorContribution[] contributions,
        IAvaloniaStudioEditorPresenter[] presenters, AssemblyLoadContext[] loadContexts)
    {
        _contributions = contributions;
        _presenters = presenters;
        _loadContexts = loadContexts;
        _loadContextReferences = loadContexts.Select(context => new WeakReference(context)).ToArray();
    }

    /// <summary>Gets the loaded editor contributions, in manifest discovery order.</summary>
    public IReadOnlyList<IStudioEditorContribution> Contributions =>
        Volatile.Read(ref _contributions) ?? throw new ObjectDisposedException(nameof(AvaloniaStudioEditorExtensionSet));

    /// <summary>Gets the loaded Avalonia presenters, in manifest discovery order.</summary>
    public IReadOnlyList<IAvaloniaStudioEditorPresenter> Presenters =>
        Volatile.Read(ref _presenters) ?? throw new ObjectDisposedException(nameof(AvaloniaStudioEditorExtensionSet));

    /// <summary>Gets weak diagnostics for the collectible contexts, useful for checking eventual unload.</summary>
    public IReadOnlyList<WeakReference> LoadContextReferences => Array.AsReadOnly(_loadContextReferences);

    /// <summary>Disposes extension instances and requests unload of their collectible assembly contexts.</summary>
    public async ValueTask DisposeAsync()
    {
        IStudioEditorContribution[]? contributions = Interlocked.Exchange(ref _contributions, null);
        IAvaloniaStudioEditorPresenter[]? presenters = Interlocked.Exchange(ref _presenters, null);
        AssemblyLoadContext[] contexts = Interlocked.Exchange(ref _loadContexts, null) ?? [];
        if (contributions is null && presenters is null) return;

        List<Exception>? failures = null;
        HashSet<object> disposed = new(ReferenceEqualityComparer.Instance);
        foreach (object instance in (presenters ?? []).Cast<object>().Concat((contributions ?? []).Cast<object>()).Reverse())
        {
            if (!disposed.Add(instance)) continue;
            try
            {
                if (instance is IAsyncDisposable asyncDisposable) await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                else if (instance is IDisposable disposable) disposable.Dispose();
            }
            catch (Exception exception) { (failures ??= []).Add(exception); }
        }

        foreach (AssemblyLoadContext context in contexts) context.Unload();
        if (failures is not null) throw new AggregateException("One or more Avalonia editor extensions failed during cleanup.", failures);
    }
}
