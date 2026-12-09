// -----------------------------------------------------------------------
//  <copyright file="MainWindow.xaml.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Studio.ViewModels;
using System.Windows.Controls;
using System.Windows;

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
    }

    /// <summary>Current application shell state.</summary>
    public StudioShellViewModel ViewModel { get; }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void SettingsPasswordLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox { DataContext: SettingsFieldViewModel field } passwordBox && passwordBox.Password != field.Value)
            passwordBox.Password = field.Value;
    }

    private void SettingsPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox { DataContext: SettingsFieldViewModel field } passwordBox && passwordBox.Password != field.Value)
            field.Value = passwordBox.Password;
    }
}
