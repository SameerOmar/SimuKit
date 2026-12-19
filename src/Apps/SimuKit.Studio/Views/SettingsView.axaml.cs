using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SimuKit.Studio.ViewModels;

namespace SimuKit.Studio.Views;

/// <summary>Production preference editor for versioned per-user Studio settings.</summary>
public partial class SettingsView : UserControl, IAsyncDisposable
{
    private readonly StudioSettingsViewModel? _settings;

    /// <summary>Creates the view for XAML loading.</summary>
    public SettingsView() => AvaloniaXamlLoader.Load(this);

    /// <summary>Creates the Settings route bound to persisted application preferences.</summary>
    public SettingsView(StudioShellViewModel shell) : this()
    {
        ArgumentNullException.ThrowIfNull(shell);
        DataContext = shell;
        _settings = shell.Settings;
        _settings.PropertyChanged += SettingsPropertyChanged;
        App.ApplyAppearance(_settings.Theme, _settings.HighContrast, _settings.FontScalePercent);
    }

    private void SettingsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(StudioSettingsViewModel.Theme) or nameof(StudioSettingsViewModel.HighContrast) or nameof(StudioSettingsViewModel.FontScalePercent))
            App.ApplyAppearance(_settings?.Theme ?? "Dark", _settings?.HighContrast ?? false, _settings?.FontScalePercent ?? 100);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (_settings is not null) _settings.PropertyChanged -= SettingsPropertyChanged;
        return ValueTask.CompletedTask;
    }
}
