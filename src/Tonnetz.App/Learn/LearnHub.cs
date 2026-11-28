using CommunityToolkit.Mvvm.ComponentModel;

namespace Tonnetz.App.Learn;

/// <summary>
/// Shared learning state: whether the ? badges show (the Learn lens), and the requests to open a concept card.
/// Badges live deep in templates, so they talk to this instead of walking up to the view model.
/// </summary>
public sealed partial class LearnHub : ObservableObject
{
    public static LearnHub Instance { get; } = new();

    [ObservableProperty] public partial bool LensOn { get; set; }

    public event Action<string>? OpenRequested;

    public void Open(string conceptId) => OpenRequested?.Invoke(conceptId);
}
