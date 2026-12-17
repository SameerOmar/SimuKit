namespace SimuKit.Studio.ViewModels;

/// <summary>A stable display item for simulator selectors across immutable runtime snapshot refreshes.</summary>
public sealed record StudioRuntimeSimulatorOption(string Id, string Name);
