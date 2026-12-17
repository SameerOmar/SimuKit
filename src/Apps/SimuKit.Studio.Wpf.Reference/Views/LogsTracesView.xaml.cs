using System.Windows.Controls;
using System.ComponentModel;
using System.Windows;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Views;

/// <summary>Production LogsTracesView screen using the existing Studio view models.</summary>
public partial class LogsTracesView : UserControl
{
    private WorkspaceViewModel? _workspace;

    /// <summary>Loads the production screen visual tree.</summary>
    public LogsTracesView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Unloaded += (_, _) => AttachWorkspace(null);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) => AttachWorkspace((e.NewValue as StudioShellViewModel)?.Workspace);

    private void AttachWorkspace(WorkspaceViewModel? workspace)
    {
        if (_workspace is not null) _workspace.PropertyChanged -= WorkspaceOnPropertyChanged;
        _workspace = workspace;
        if (_workspace is not null) _workspace.PropertyChanged += WorkspaceOnPropertyChanged;
    }

    private void WorkspaceOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkspaceViewModel.VisibleTraffic) || _workspace?.TrafficAutoScroll != true) return;
        if (TraceGrid.Items.Count > 0 && TraceGrid.Items[^1] is object last) TraceGrid.ScrollIntoView(last);
    }
}
