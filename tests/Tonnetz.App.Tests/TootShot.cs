using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Tonnetz.App.Controls;
using Xunit;

namespace Tonnetz.App.Tests;

public class TootShot
{
    [AvaloniaFact]
    public void Draw_every_mood()
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 10, Background = new SolidColorBrush(Color.Parse("#0E0F12")) };
        foreach (var m in Enum.GetValues<TootMood>()) row.Children.Add(new TootView { Mood = m, Width = 170, Height = 204 });
        row.Children.Add(new TootView { Color = TootColor.Red, Width = 170, Height = 204 });
        row.Children.Add(new TootView { Color = TootColor.Blue, Width = 170, Height = 204 });
        var w = new Window { Width = 1270, Height = 214, Content = row };
        w.Show();
        var dir = Environment.GetEnvironmentVariable("TONNETZ_SCREENSHOTS");
        if (dir is not null) { Directory.CreateDirectory(dir); w.CaptureRenderedFrame()?.Save(Path.Combine(dir, "toot.png")); }
        w.Close();
        var icon = new Window { Width = 1000, Height = 1200, Content = new TootView { Width = 1000, Height = 1200 }, Background = new SolidColorBrush(Color.Parse("#0E1014")) };
        icon.Show();
        if (dir is not null) icon.CaptureRenderedFrame()?.Save(Path.Combine(dir, "toot_icon.png"));
        icon.Close();
        foreach (var mood in new[] { TootMood.Idle, TootMood.Cheer, TootMood.Point })
        {
            // on the app's background colour, for the README banner and the social preview
            var big = new Window { Width = 400, Height = 480, Content = new TootView { Mood = mood, Width = 400, Height = 480 }, Background = new SolidColorBrush(Color.Parse("#0E1014")) };
            big.Show();
            if (dir is not null) big.CaptureRenderedFrame()?.Save(Path.Combine(dir, mood == TootMood.Idle ? "toot_big.png" : $"toot_big_{mood}.png".ToLowerInvariant()));
            big.Close();
        }
    }
}
