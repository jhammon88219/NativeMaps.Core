namespace NativeMaps.Core.Styles.StyleLayers
{
	/// <summary>
	/// Strokes the lines of one tile layer (roads, rivers, borders). Polygon features are stroked along their rings.
	/// </summary>
	/// <param name="SourceLayer">The tile layer to draw from, such as "roads".</param>
	/// <param name="Width">The full line width in pixels, which may change with zoom.</param>
	public sealed record LineStyleLayer(string Id, string SourceLayer, ColorRgba Color, ZoomValue Width) : StyleLayer(Id)
	{
		/// <summary>Which features to draw; null draws every line of the source layer.</summary>
		public FeatureFilter? Filter { get; init; }

		public ZoomValue Opacity { get; init; } = 1;
	}
}
