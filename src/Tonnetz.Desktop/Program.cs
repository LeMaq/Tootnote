using System;
using Avalonia;

namespace Tonnetz.Desktop;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (OperatingSystem.IsWindows())
        {
            Tonnetz.App.Audio.AudioPlatform.CreateOutput = () => new WasapiAudioOutput();
            Tonnetz.App.Audio.MidiPlatform.Create = () => new WindowsMidiInput();
        }
        else
        {
            Tonnetz.App.Audio.AudioPlatform.CreateOutput = () => new SdlAudioOutput();
            if (OperatingSystem.IsLinux()) Tonnetz.App.Audio.MidiPlatform.Create = () => new LinuxMidiInput();
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App.App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
