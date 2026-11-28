using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Tonnetz.App.Views;

/// <summary>
/// On Windows the app's top bar is the title bar (no separate grey caption strip): the window's own
/// minimize / maximize / close buttons sit at the right end of it, and the bar's empty space drags the window.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Width kept free at the right of the top bar for the three Windows caption buttons.</summary>
    public const double CaptionButtonsWidth = 140;
    public const double TitleBarHeight = 52;

    public MainWindow()
    {
        InitializeComponent();
        // TOOTNOTE_DRAWN_TITLEBAR=1 turns the same title bar on elsewhere (Linux), to check it without Windows
        if (OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("TOOTNOTE_DRAWN_TITLEBAR") == "1")
        {
            ExtendClientAreaTitleBarHeightHint = TitleBarHeight;
            ExtendClientAreaToDecorationsHint = true;
        }
        UpdateChrome();
        Opened += (_, _) => Dispatcher.UIThread.Post(HideDrawnTitle, DispatcherPriority.Loaded);
    }

    private static readonly HashSet<string> DrawnTitleParts = new() { "PART_TitlePresenter", "PART_TitleTextPanel", "PART_Icon", "PART_FullScreenButton" };

    /// <summary>
    /// Belt and braces for the App.axaml styles: find the drawn title bar's title, icon and full-screen button
    /// wherever Avalonia hosts them (above the window) and hide them. Runs again when the window state changes,
    /// because the decorations are rebuilt then.
    /// </summary>
    private void HideDrawnTitle()
    {
        Visual? top = this;
        while (top.GetVisualParent() is { } parent) top = parent;
        foreach (var v in top.GetVisualDescendants())
            if (v is Control c && c.Name is { } name && DrawnTitleParts.Contains(name) && c.IsVisible) c.IsVisible = false;
    }

    private WindowState _beforeFullScreen = WindowState.Normal;

    /// <summary>F11 toggles full screen; Esc leaves it.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            if (WindowState == WindowState.FullScreen) ExitFullScreen();
            else { _beforeFullScreen = WindowState; WindowState = WindowState.FullScreen; }
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && WindowState == WindowState.FullScreen)
        {
            ExitFullScreen();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    public void ExitFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
            WindowState = _beforeFullScreen == WindowState.FullScreen ? WindowState.Normal : _beforeFullScreen;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsExtendedIntoWindowDecorationsProperty || change.Property == WindowStateProperty
            || change.Property == OffScreenMarginProperty)
        {
            UpdateChrome();
            Dispatcher.UIThread.Post(HideDrawnTitle, DispatcherPriority.Loaded);
        }
    }

    private void UpdateChrome()
    {
        if (View is null) return;
        bool full = WindowState == WindowState.FullScreen;
        if (!full && WindowState != WindowState.Minimized) _beforeFullScreen = WindowState;
        View.SetFullScreen(full);
        // in full screen the caption buttons are hidden: the same corner holds our "Exit" button instead
        View.SetCaptionReserve(IsExtendedIntoWindowDecorations || full ? CaptionButtonsWidth : 0);
        // a maximized window on Windows hangs a few pixels off every screen edge: keep the content on screen
        Padding = WindowState == WindowState.Maximized ? OffScreenMargin : default;
    }
}
