using NativeMaps.Core.Mvt;
using NativeMaps.Core.Styles.StyleLayers;
using static NativeMaps.Core.Styles.FeatureFilter;

namespace NativeMaps.Core.Styles
{
	/// <summary>
	/// A small light style for the Protomaps basemap schema (the open Protomaps / OpenStreetMap tiles), enough to see land,
	/// water, parks, the main roads, borders and place names. Colours and road widths follow Anvil's light theme.
	/// </summary>
	/// <remarks>
	/// Every layer reads from the source named <see cref="SourceName"/>, so add a Protomaps tile source to the map under
	/// that name, or call <see cref="Light(string)"/> with the name you used.
	/// </remarks>
	public static class ProtomapsStarterStyle
	{
		/// <summary>The source name the default style expects the Protomaps basemap under.</summary>
		public const string SourceName = "protomaps";

		private static readonly ColorRgba Water = ColorRgba.FromHex("#80deea");
		private static readonly ColorRgba Road = ColorRgba.FromHex("#ffffff");
		private static readonly ColorRgba Border = ColorRgba.FromHex("#adadad");

		private static readonly FeatureFilter NotTunnelOrBridge = All(Not(Has("is_tunnel")), Not(Has("is_bridge")));

		/// <summary>The style, reading from a source named <see cref="SourceName"/>.</summary>
		public static MapStyle Light { get; } = Create(SourceName);

		/// <summary>The style, reading from a Protomaps source added under <paramref name="source"/>.</summary>
		public static MapStyle Create(string source) => new("Protomaps starter (light)",
		[
			new BackgroundStyleLayer("background", Water),

			new FillStyleLayer("earth", source, "earth", ColorRgba.FromHex("#e2dfda"))
			{
				Filter = GeometryIs(MvtGeometryType.Polygon),
			},

			new FillStyleLayer("landuse_park", source, "landuse", ColorRgba.FromHex("#9cd3b4"))
			{
				Filter = IsAnyOf("kind", "national_park", "park", "cemetery", "protected_area", "nature_reserve", "forest",
					"golf_course", "wood", "scrub", "grassland", "grass"),
				Opacity = ZoomValue.Linear((6, 0), (11, 1)),
			},

			new FillStyleLayer("water", source, "water", Water)
			{
				Filter = GeometryIs(MvtGeometryType.Polygon),
			},

			new LineStyleLayer("water_river", source, "water", Water, ZoomValue.Exponential(1.6, (9, 0), (12, 1), (18, 6)))
			{
				Filter = Is("kind", "river"),
				MinZoom = 9,
			},

			new LineStyleLayer("roads_minor", source, "roads", Road, ZoomValue.Exponential(1.6, (11, 0), (12.5, 0.5), (15, 2), (18, 11)))
			{
				Filter = All(NotTunnelOrBridge, Is("kind", "minor_road")),
			},

			new LineStyleLayer("roads_major", source, "roads", Road, ZoomValue.Exponential(1.6, (6, 0), (12, 1.6), (15, 3), (18, 13)))
			{
				Filter = All(NotTunnelOrBridge, Is("kind", "major_road")),
			},

			new LineStyleLayer("roads_highway", source, "roads", Road, ZoomValue.Exponential(1.6, (3, 0), (6, 1.1), (12, 1.6), (15, 5), (18, 15)))
			{
				Filter = All(NotTunnelOrBridge, Is("kind", "highway"), Not(Has("is_link"))),
			},

			new LineStyleLayer("boundaries_country", source, "boundaries", Border, 0.7)
			{
				Filter = Compare("kind_detail", Comparison.LessOrEqual, 2),
			},

			new LineStyleLayer("boundaries", source, "boundaries", Border, 0.4)
			{
				Filter = Compare("kind_detail", Comparison.Greater, 2),
			},

			// Road names along the roads. Listed before the place labels, so town names win where they collide.
			new SymbolStyleLayer("roads_labels_minor", source, "roads", "name", 12, ColorRgba.FromHex("#91888b"))
			{
				Filter = IsAnyOf("kind", "minor_road", "other", "path"),
				Placement = SymbolPlacement.Line,
				HaloColor = ColorRgba.FromHex("#ffffff"),
				HaloWidth = 1,
				SortKey = "min_zoom",
				MinZoom = 15,
			},

			new SymbolStyleLayer("roads_labels_major", source, "roads", "name", 12, ColorRgba.FromHex("#938a8d"))
			{
				Filter = IsAnyOf("kind", "highway", "major_road"),
				Placement = SymbolPlacement.Line,
				HaloColor = ColorRgba.FromHex("#ffffff"),
				HaloWidth = 1,
				SortKey = "min_zoom",
				MinZoom = 11,
			},

			// Place labels. The last layer wins collisions, so the most important kinds come last.
			new SymbolStyleLayer("places_subplace", source, "places", "name", ZoomValue.Linear((11, 10), (16, 13)), ColorRgba.FromHex("#8f8f8f"))
			{
				Filter = IsAnyOf("kind", "neighbourhood", "macrohood"),
				HaloColor = ColorRgba.FromHex("#e0e0e0"),
				HaloWidth = 1,
				Uppercase = true,
				SortKey = "min_zoom",
				MinZoom = 11,
			},

			new SymbolStyleLayer("places_locality", source, "places", "name", ZoomValue.Linear((4, 10), (8, 12), (12, 15), (16, 18)), ColorRgba.FromHex("#5c5c5c"))
			{
				Filter = Is("kind", "locality"),
				HaloColor = ColorRgba.FromHex("#e0e0e0"),
				HaloWidth = 1,
				SortKey = "min_zoom",
			},

			new SymbolStyleLayer("places_region", source, "places", "name", ZoomValue.Linear((3, 11), (7, 16)), ColorRgba.FromHex("#b3b3b3"))
			{
				Filter = Is("kind", "region"),
				HaloColor = ColorRgba.FromHex("#e0e0e0"),
				HaloWidth = 1,
				Uppercase = true,
				SortKey = "min_zoom",
			},

			new SymbolStyleLayer("places_country", source, "places", "name", ZoomValue.Linear((2, 11), (6, 14), (8, 18)), ColorRgba.FromHex("#a3a3a3"))
			{
				Filter = Is("kind", "country"),
				Font = LabelFonts.NotoSansMedium,
				HaloColor = ColorRgba.FromHex("#e2dfda"),
				HaloWidth = 1,
				Uppercase = true,
				SortKey = "min_zoom",
			},
		]);
	}
}
