namespace NativeMaps.Core.Styles.StyleLayers
{
	/// <summary>Fills the polygons of one tile layer (water, parks, land) with a colour.</summary>
	/// <param name="SourceLayer">The tile layer to draw from, such as "water".</param>
	public sealed record FillStyleLayer(string Id, string SourceLayer, ColorRgba Color) : StyleLayer(Id)
	{
		/// <summary>Which features to draw; null draws every polygon of the source layer.</summary>
		public FeatureFilter? Filter { get; init; }

		public ZoomValue Opacity { get; init; } = 1;
	}
}
