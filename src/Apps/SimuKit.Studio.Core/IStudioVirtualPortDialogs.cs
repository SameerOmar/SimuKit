namespace SimuKit.Studio.Core;

/// <summary>Optional asynchronous confirmation capability for desktop virtual-port cleanup.</summary>
public interface IStudioVirtualPortDialogs
{
    /// <summary>Confirms deleting a virtual pair owned by the current Studio process.</summary>
    ValueTask<bool> ConfirmDeleteOwnedVirtualPairAsync(string clientPort, string simulatorPort, CancellationToken cancellationToken = default);
}
