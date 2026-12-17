using Avalonia;
using Avalonia.Headless;
using BadBox.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace BadBox.App.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}
