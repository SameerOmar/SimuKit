using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Avalonia.Views;

/// <summary>Production bounded trace inspection and export screen.</summary>
public partial class LogsTracesView : UserControl, IAsyncDisposable
{
    private readonly WorkspaceViewModel? _workspace;

    /// <summary>Creates the view for XAML loading.</summary>
    public LogsTracesView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the view bound to the production workspace trace snapshots.</summary>
    public LogsTracesView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
        _workspace = shell.Workspace;
        _workspace.PropertyChanged += WorkspacePropertyChanged;
    }

    private void WorkspacePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkspaceViewModel.VisibleTraffic) || _workspace?.TrafficAutoScroll != true) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (this.GetVisualDescendants().OfType<ListBox>().FirstOrDefault(list => list.Name == "TraceList") is ListBox { ItemsSource: System.Collections.IEnumerable items } list)
            {
                object? last = items.Cast<object>().LastOrDefault();
                if (last is not null) list.ScrollIntoView(last);
            }
        }, DispatcherPriority.Background);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (_workspace is not null) _workspace.PropertyChanged -= WorkspacePropertyChanged;
        return ValueTask.CompletedTask;
    }
}
