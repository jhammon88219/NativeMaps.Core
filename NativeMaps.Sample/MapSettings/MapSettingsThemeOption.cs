using NativeMaps.Core.Styles;
using NativeMaps.Core.Themes.Protomaps;

namespace NativeMaps.Sample.MapSettings;

/// <summary>
/// One choice in the map settings pane's theme list: the theme to draw, its palette (for the little preview), and a
/// line saying what it is for.
/// </summary>
public sealed record MapSettingsThemeOption(string Name, string Description, ProtomapsPalette Palette, MapStyle Style)
{
    /// <summary>The built-in Protomaps themes, in the order the pane lists them.</summary>
    public static IReadOnlyList<MapSettingsThemeOption> All { get; } = (MapSettingsThemeOption[])
    [
        new("Light", "Everyday map", ProtomapsPalette.Light, ProtomapsTheme.Light),
        new("Dark", "Everyday map, dark", ProtomapsPalette.Dark, ProtomapsTheme.Dark),
        new("Data viz light", "Quiet grey base for overlays", ProtomapsPalette.DataVizLight, ProtomapsTheme.DataVizLight),
        new("Data viz black", "Black base; Interstates and counties stand out", ProtomapsPalette.DataVizBlack, ProtomapsTheme.DataVizBlack),
        new("Grayscale", "Mid-grey base for overlays", ProtomapsPalette.Grayscale, ProtomapsTheme.Grayscale),
    ];

    /// <summary>The preview's road colour: Interstates where the palette picks them out, else highways.</summary>
    public ColorRgba PreviewRoad => Palette.Interstate ?? Palette.Highway;
}
