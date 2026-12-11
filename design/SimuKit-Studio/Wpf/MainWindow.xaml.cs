using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SimuKit.Studio.Mockup.Views;

namespace SimuKit.Studio.Mockup;

public partial class MainWindow : Window
{
    private static readonly Dictionary<string, Func<UserControl>> Routes = new(StringComparer.Ordinal)
    {
        ["Dashboard"] = () => new DashboardView(),
        ["Devices"] = () => new DevicesView(),
        ["Profiles"] = () => new ProfilesView(),
        ["SerialEditor"] = () => new SerialEditorView(),
        ["HttpEditor"] = () => new HttpEditorView(),
        ["ProtocolDesigner"] = () => new ProtocolDesignerView(),
        ["Rules"] = () => new RulesView(),
        ["StatesEvents"] = () => new StatesEventsView(),
        ["LiveControls"] = () => new LiveControlsView(),
        ["FaultInjection"] = () => new FaultInjectionView(),
        ["Scenarios"] = () => new ScenariosView(),
        ["Plugins"] = () => new PluginsView(),
        ["VirtualPorts"] = () => new VirtualPortsView(),
        ["TestSessions"] = () => new TestSessionsView(),
        ["LogsTraces"] = () => new LogsTracesView(),
        ["Settings"] = () => new SettingsView()
    };

    public MainWindow()
    {
        InitializeComponent();
        Navigation.SelectedIndex = 0;
    }

    private void Navigation_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ScreenHost is null || Navigation.SelectedItem is not ListBoxItem { Tag: string route } || !Routes.TryGetValue(route, out var createView))
            return;
        ScreenHost.Content = createView();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) ToggleMaximized();
        else if (e.ButtonState == MouseButtonState.Pressed && WindowState == WindowState.Normal) DragMove();
    }
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximized();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void ToggleMaximized() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
