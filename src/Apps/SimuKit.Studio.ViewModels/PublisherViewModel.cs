// -----------------------------------------------------------------------
//  <copyright file="PublisherViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Studio.Core;

namespace SimuKit.Studio.ViewModels;

/// <summary>Creates a portable folder copy from the current build without driver installation or elevation.</summary>
public partial class PublisherViewModel(IStudioPublisher publisher, IStudioDialogs dialogs) : ObservableObject
{
    /// <summary>Last publish operation status.</summary>
    [ObservableProperty]
    private string _status = "Portable output is a folder copy; MSI/installer signing is outside this phase.";

    /// <summary>Creates a portable deployment directory.</summary>
    [RelayCommand]
    private async Task PublishAsync(CancellationToken cancellationToken)
    {
        string? directory = dialogs.SelectDirectory(null);
        if (directory is null) return;
        try
        {
            string output = await publisher.PublishPortableAsync(directory, cancellationToken).ConfigureAwait(true);
            Status = $"Portable Studio copy created at {output}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException)
        {
            Status = exception.Message;
        }
    }
}
