using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Skia;

[assembly: AvaloniaTestApplication(typeof(SimuKit.Studio.Desktop.Tests.AvaloniaTestAppBuilder))]

namespace SimuKit.Studio.Desktop.Tests;

/// <summary>Creates the production Avalonia application on the test framework's dispatcher thread.</summary>
public static class AvaloniaTestAppBuilder
{
    /// <summary>Builds the production app using the headless Skia backend.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SimuKit.Studio.App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
