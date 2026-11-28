using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Tonnetz.App.ViewModels;

namespace Tonnetz.App.Views;

public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize);
    }

    private LibraryViewModel? Vm => DataContext as LibraryViewModel;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!double.IsInfinity(availableSize.Width)) ApplyLayout(availableSize);
        return base.MeasureOverride(availableSize);
    }

    private void ApplyLayout(Size size)
    {
        bool compact = size.Width < 600;
        LibHeader.Padding = compact ? new Thickness(16, 10) : new Thickness(20, 12);
        LibBody.Margin = compact ? new Thickness(16, 10) : new Thickness(20, 12);
    }

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clip) return;
        await clip.SetTextAsync(vm.CopyText());
    }

    private async void OnPaste(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clip) return;
        vm.PasteText(await clip.TryGetTextAsync());
    }
}
