using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;

namespace Tonnetz.Android;

[Application]
public class Application : AvaloniaAndroidApplication<App.App>
{
    protected Application(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }

    public override void OnCreate()
    {
        // before base.OnCreate(): that is where the Avalonia app (and its sound service) starts
        Tonnetz.App.Audio.AudioPlatform.CreateOutput = () => new AndroidAudioOutput(this);
        base.OnCreate();
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).WithInterFont();
}
