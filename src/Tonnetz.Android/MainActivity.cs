using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace Tonnetz.Android;

[Activity(
    Label = "Tootnote",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // the phone's volume keys control the media volume (our stream) even when nothing is playing
        VolumeControlStream = global::Android.Media.Stream.Music;
    }

    protected override void OnPause()
    {
        Tonnetz.App.Audio.SoundService.Shared.Suspend();
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        Tonnetz.App.Audio.SoundService.Shared.Resume();
    }
}
