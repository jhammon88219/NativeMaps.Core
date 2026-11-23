using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace NativeMaps.Sample.MapSettings;

/// <summary>
/// The map settings side pane: for now, the theme list. The page binds the map's style to
/// <see cref="SelectedThemeOption"/> and closes the pane on <see cref="CloseRequested"/>.
/// </summary>
public sealed partial class MapSettingsPane : UserControl
{
    public static readonly DependencyProperty SelectedThemeOptionProperty = DependencyProperty.Register(
        nameof(SelectedThemeOption), typeof(MapSettingsThemeOption), typeof(MapSettingsPane),
        new PropertyMetadata(MapSettingsThemeOption.All[0]));

    public MapSettingsPane()
    {
        InitializeComponent();
    }

    /// <summary>Raised when the pane's close button is clicked.</summary>
    public event EventHandler? CloseRequested;

    public IReadOnlyList<MapSettingsThemeOption> ThemeOptions => MapSettingsThemeOption.All;

    /// <summary>The theme picked in the list; the first (Light) to begin with, matching the map's default.</summary>
    public MapSettingsThemeOption SelectedThemeOption
    {
        get => (MapSettingsThemeOption)GetValue(SelectedThemeOptionProperty);
        set => SetValue(SelectedThemeOptionProperty, value);
    }

    private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MapSettingsPaneThemeRadioButtons.SelectedItem is MapSettingsThemeOption option)
            SelectedThemeOption = option;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);
}
