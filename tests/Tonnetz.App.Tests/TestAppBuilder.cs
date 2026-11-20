using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(Tonnetz.App.Tests.TestAppBuilder))]

namespace Tonnetz.App.Tests;

/// <summary>Real Skia rendering (not the stub renderer), so text is measured with the real fonts.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}
