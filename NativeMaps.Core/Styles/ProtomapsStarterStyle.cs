using NativeMaps.Core.Mvt;
using NativeMaps.Core.Styles.StyleLayers;
using static NativeMaps.Core.Styles.FeatureFilter;

namespace NativeMaps.Core.Styles
{
	/// <summary>
	/// A small light style for the Protomaps basemap schema, enough to see land, water, parks, the main roads, borders
	/// and place names while the renderer is built. Colours and road widths follow Anvil's light theme. Anvil's full themes are
	/// rebuilt later (roadmap step 6).
	/// </summary>
	public static class ProtomapsStarterStyle
	{
		private static readonly ColorRgba Water = ColorRgba.FromHex("#80deea");
		private static readonly ColorRgba Road = ColorRgba.FromHex("#ffffff");
		private static readonly ColorRgba Border = ColorRgba.FromHex("#adadad");

		private static readonly FeatureFilter NotTunnelOrBridge = All(Not(Has("is_tunnel")), Not(Has("is_bridge")));

		public static MapStyle Light { get; } = new("Protomaps starter (light)",
		[
			new BackgroundStyleLayer("background", Water),

			new FillStyleLayer("earth", "earth", ColorRgba.FromHex("#e2dfda"))
			{
				Filter = GeometryIs(MvtGeometryType.Polygon),
			},

			new FillStyleLayer("landuse_park", "landuse", ColorRgba.FromHex("#9cd3b4"))
			{
				Filter = IsAnyOf("kind", "national_park", "park", "cemetery", "protected_area", "nature_reserve", "forest",
					"golf_course", "wood", "scrub", "grassland", "grass"),
				Opacity = ZoomValue.Linear((6, 0), (11, 1)),
			},

			new FillStyleLayer("water", "water", Water)
			{
				Filter = GeometryIs(MvtGeometryType.Polygon),
			},

			new LineStyleLayer("water_river", "water", Water, ZoomValue.Exponential(1.6, (9, 0), (12, 1), (18, 6)))
			{
				Filter = Is("kind", "river"),
				MinZoom = 9,
			},

			new LineStyleLayer("roads_minor", "roads", Road, ZoomValue.Exponential(1.6, (11, 0), (12.5, 0.5), (15, 2), (18, 11)))
			{
				Filter = All(NotTunnelOrBridge, Is("kind", "minor_road")),
			},

			new LineStyleLayer("roads_major", "roads", Road, ZoomValue.Exponential(1.6, (6, 0), (12, 1.6), (15, 3), (18, 13)))
			{
				Filter = All(NotTunnelOrBridge, Is("kind", "major_road")),
			},

			new LineStyleLayer("roads_highway", "roads", Road, ZoomValue.Exponential(1.6, (3, 0), (6, 1.1), (12, 1.6), (15, 5), (18, 15)))
			{
				Filter = All(NotTunnelOrBridge, Is("kind", "highway"), Not(Has("is_link"))),
			},

			new LineStyleLayer("boundaries_country", "boundaries", Border, 0.7)
			{
				Filter = Compare("kind_detail", Comparison.LessOrEqual, 2),
			},

			new LineStyleLayer("boundaries", "boundaries", Border, 0.4)
			{
				Filter = Compare("kind_detail", Comparison.Greater, 2),
			},

			// Place labels. The last layer wins collisions, so the most important kinds come last.
			new SymbolStyleLayer("places_subplace", "places", "name", ZoomValue.Linear((11, 10), (16, 13)), ColorRgba.FromHex("#8f8f8f"))
			{
				Filter = IsAnyOf("kind", "neighbourhood", "macrohood"),
				HaloColor = ColorRgba.FromHex("#e0e0e0"),
				HaloWidth = 1,
				Uppercase = true,
				SortKey = "min_zoom",
				MinZoom = 11,
			},

			new SymbolStyleLayer("places_locality", "places", "name", ZoomValue.Linear((4, 10), (8, 12), (12, 15), (16, 18)), ColorRgba.FromHex("#5c5c5c"))
			{
				Filter = Is("kind", "locality"),
				HaloColor = ColorRgba.FromHex("#e0e0e0"),
				HaloWidth = 1,
				SortKey = "min_zoom",
			},

			new SymbolStyleLayer("places_region", "places", "name", ZoomValue.Linear((3, 11), (7, 16)), ColorRgba.FromHex("#b3b3b3"))
			{
				Filter = Is("kind", "region"),
				HaloColor = ColorRgba.FromHex("#e0e0e0"),
				HaloWidth = 1,
				Uppercase = true,
				SortKey = "min_zoom",
			},

			new SymbolStyleLayer("places_country", "places", "name", ZoomValue.Linear((2, 11), (6, 14), (8, 18)), ColorRgba.FromHex("#a3a3a3"))
			{
				Filter = Is("kind", "country"),
				Font = LabelFont.Medium,
				HaloColor = ColorRgba.FromHex("#e2dfda"),
				HaloWidth = 1,
				Uppercase = true,
				SortKey = "min_zoom",
			},
		]);
	}
}
