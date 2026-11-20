using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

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
        if (OperatingSystem.IsWindows())
        {
            ExtendClientAreaTitleBarHeightHint = TitleBarHeight;
            ExtendClientAreaToDecorationsHint = true;
        }
        UpdateChrome();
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
            UpdateChrome();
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
