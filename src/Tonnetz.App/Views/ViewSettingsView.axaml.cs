using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Tonnetz.App.Localization;

namespace Tonnetz.App.Views;

public partial class ViewSettingsView : UserControl
{
    public ViewSettingsView()
    {
        InitializeComponent();
        AboutTitle.Text = $"{AppInfo.Name} {AppInfo.Version}";
        UpdateTexts();
        // only while shown: a closed menu must not keep listening (it would leak, and be touched from other threads)
        AttachedToVisualTree += (_, _) => { Loc.Instance.LanguageChanged -= UpdateTexts; Loc.Instance.LanguageChanged += UpdateTexts; UpdateTexts(); };
        DetachedFromVisualTree += (_, _) => Loc.Instance.LanguageChanged -= UpdateTexts;
    }

    private void UpdateTexts()
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { Avalonia.Threading.Dispatcher.UIThread.Post(UpdateTexts); return; }
        AboutAuthor.Text = L.F("Made by {0}", AppInfo.Author);
        // the GPL's "appropriate legal notices": copyright, the licence, and that there is no warranty
        AboutLicense.Text = $"© {AppInfo.CopyrightYears} {AppInfo.Author} · {AppInfo.License} · " + L.T("no warranty");
    }

    private void OnSource(object? sender, RoutedEventArgs e) => Open(AppInfo.SourceUrl);
    private void OnNotices(object? sender, RoutedEventArgs e) => Open(AppInfo.NoticesUrl);
    private void OnSupport(object? sender, RoutedEventArgs e) => Open(AppInfo.SupportUrl);

    // Opens the system browser. On Android this is an ACTION_VIEW intent: no INTERNET permission needed.
    private void Open(string url)
    {
        if (url.Length == 0) return;
        _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(url));
    }
}
