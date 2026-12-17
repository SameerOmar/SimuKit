using System.Windows.Controls;
using System.Windows;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Views;

/// <summary>Production PluginsView screen using the existing Studio view models.</summary>
public partial class PluginsView : UserControl
{
    /// <summary>Loads the production screen visual tree.</summary>
    public PluginsView() => InitializeComponent();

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
