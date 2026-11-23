using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NativeMaps.Core.Pmtiles;
using NativeMaps.Core.Themes.Protomaps;

namespace NativeMaps.Sample;

/// <summary>
/// The sample's only page: a full-window map of a local Protomaps basemap, with a map settings pane (the theme list)
/// that slides in from the right.
/// </summary>
public sealed partial class MainPage : Page
{
    private PmtilesArchive? _archive;

    public MainPage()
    {
        InitializeComponent();
        Unloaded += (_, _) => _archive?.Dispose();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var path = SampleMapFile.Find();
        if (path == null)
        {
            ShowMessage(SampleMapFile.NotFoundMessage);
            return;
        }

        try
        {
            _archive = await PmtilesArchive.OpenFileAsync(path);
        }
        catch (Exception exception)
        {
            ShowMessage($"Could not open {path}:\n{exception.Message}");
            return;
        }

        // The Protomaps themes read from a source with this name; the camera starts where the file says its map is centred.
        MapView.AddSource(ProtomapsTheme.SourceName, _archive);
        var header = _archive.Header;
        MapView.CenterLatitude = header.CenterLatitude;
        MapView.CenterLongitude = header.CenterLongitude;
        MapView.Zoom = header.CenterZoom;
    }

    private void OnMapSettingsClick(object sender, RoutedEventArgs e) => MapSettingsSplitView.IsPaneOpen = true;

    private void OnMapSettingsCloseRequested(object? sender, EventArgs e) => MapSettingsSplitView.IsPaneOpen = false;

    private void ShowMessage(string message)
    {
        MapFileMessageTextBlock.Text = message;
        MapFileMessageTextBlock.Visibility = Visibility.Visible;
    }
}
