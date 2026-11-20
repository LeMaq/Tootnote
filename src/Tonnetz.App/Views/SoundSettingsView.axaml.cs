using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Tonnetz.App.ViewModels;

namespace Tonnetz.App.Views;

/// <summary>Sound settings (in the top bar's flyout). File pickers work on Windows and on Android (system picker).</summary>
public partial class SoundSettingsView : UserControl
{
    public SoundSettingsView() => InitializeComponent();

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void Say(string text)
    {
        ActionText.Text = text;
        ActionText.IsVisible = true;
    }

    private async void OnLoadSoundFont(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a SoundFont",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("SoundFont 2") { Patterns = new[] { "*.sf2" }, MimeTypes = new[] { "audio/x-soundfont", "application/octet-stream" } } },
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            await vm.LoadSoundFontAsync(stream, files[0].Name);
        }
        catch (Exception ex)
        {
            Say($"Could not open that file: {ex.Message}");
        }
    }

    private async void OnExportMidi(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export the progression as MIDI",
            SuggestedFileName = "Tonnetz progression.mid",
            DefaultExtension = "mid",
            FileTypeChoices = new[] { new FilePickerFileType("MIDI file") { Patterns = new[] { "*.mid" }, MimeTypes = new[] { "audio/midi" } } },
        });
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            var bytes = vm.ExportMidi();
            await stream.WriteAsync(bytes);
            Say($"Saved {file.Name} ({bytes.Length:N0} bytes)");
        }
        catch (Exception ex)
        {
            Say($"Could not save: {ex.Message}");
        }
    }
}
