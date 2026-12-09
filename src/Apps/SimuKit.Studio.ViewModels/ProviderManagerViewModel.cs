// -----------------------------------------------------------------------
//  <copyright file="ProviderManagerViewModel.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Studio.ViewModels;

/// <summary>Checks virtual-port provider capability and availability without installing tools or acquiring ports.</summary>
public partial class ProviderManagerViewModel(IExtensionResolver resolver) : ObservableObject
{
    /// <summary>Provider statuses from the latest availability check.</summary>
    public ObservableCollection<ProviderStatusViewModel> Providers { get; } = [];
    /// <summary>Summary from the last non-invasive provider doctor run.</summary>
    [ObservableProperty]
    private string _status = "Provider checks never install tools, alter driver state or acquire endpoints.";

    /// <summary>Checks every registered provider using its default configuration.</summary>
    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        Providers.Clear();
        IReadOnlyList<ExtensionDescriptor> descriptors = resolver.Describe<IVirtualSerialPortProvider>();
        foreach (ExtensionDescriptor descriptor in descriptors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using JsonDocument settings = JsonDocument.Parse("{}");
                IVirtualSerialPortProvider provider = resolver.Create<IVirtualSerialPortProvider>(descriptor.Id, settings.RootElement,
                    new ExtensionContext(resolver, TimeProvider.System, _ => { }));
                ProviderAvailability availability = await provider.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(true);
                Providers.Add(new ProviderStatusViewModel(descriptor.Id, descriptor.Name,
                    string.Join(", ", descriptor.Capabilities.Keys.Order(StringComparer.Ordinal)), availability.IsAvailable,
                    availability.Reason ?? (availability.IsAvailable ? "Available" : "Not available")));
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or NotSupportedException)
            {
                Providers.Add(new ProviderStatusViewModel(descriptor.Id, descriptor.Name,
                    string.Join(", ", descriptor.Capabilities.Keys.Order(StringComparer.Ordinal)), false, exception.Message));
            }
        }
        Status = $"Checked {Providers.Count} registered provider(s). No provider leases were acquired.";
    }
}
