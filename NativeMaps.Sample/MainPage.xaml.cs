using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace NativeMaps.Sample;

/// <summary>
/// The sample's only page: a full-window map of a local Protomaps basemap.
/// </summary>
public sealed partial class MainPage : Page
{
    public MainPage()
    {
        InitializeComponent();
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
            await MapView.OpenAsync(path);
        }
        catch (Exception exception)
        {
            ShowMessage($"Could not open {path}:\n{exception.Message}");
        }
    }

    private void ShowMessage(string message)
    {
        MapFileMessageTextBlock.Text = message;
        MapFileMessageTextBlock.Visibility = Visibility.Visible;
    }
}
