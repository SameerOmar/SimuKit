// -----------------------------------------------------------------------
//  <copyright file="MainWindow.xaml.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Studio.ViewModels;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Data;

namespace SimuKit.Studio;

/// <summary>Accessible WPF shell and keyboard navigation host for the Studio modules.</summary>
public partial class MainWindow : Window
{
    /// <summary>Initializes the main Studio window.</summary>
    /// <param name="viewModel">The shell view model.</param>
    public MainWindow(StudioShellViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        ICollectionView navigationView = CollectionViewSource.GetDefaultView(ViewModel.NavigationModules);
        navigationView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(StudioModuleViewModel.NavigationGroup)));
        NavigationList.ItemsSource = navigationView;
    }

    /// <summary>Current application shell state.</summary>
    public StudioShellViewModel ViewModel { get; }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleWindowState();
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleWindowState();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleWindowState() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

}
