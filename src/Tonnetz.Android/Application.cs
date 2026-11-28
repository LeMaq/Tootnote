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
        Tonnetz.App.Audio.MidiPlatform.Create = () => new AndroidMidiInput(this);
        Tonnetz.App.Services.SharePlatform.ShareText = (title, text) =>
        {
            // the system share sheet (messages, mail, notes, Drive …)
            var send = new global::Android.Content.Intent(global::Android.Content.Intent.ActionSend);
            send.SetType("text/plain");
            send.PutExtra(global::Android.Content.Intent.ExtraSubject, title);
            send.PutExtra(global::Android.Content.Intent.ExtraText, text);
            var chooser = global::Android.Content.Intent.CreateChooser(send, title)!;
            chooser.AddFlags(global::Android.Content.ActivityFlags.NewTask);
            StartActivity(chooser);
        };
        base.OnCreate();
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).WithInterFont();
}
