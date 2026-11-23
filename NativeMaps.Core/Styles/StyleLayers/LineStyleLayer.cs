namespace NativeMaps.Core.Styles.StyleLayers
{
	/// <summary>
	/// Strokes the lines of one tile layer (roads, rivers, borders). Polygon features are stroked along their rings.
	/// </summary>
	/// <param name="Width">The full line width in pixels, which may change with zoom.</param>
	public sealed record LineStyleLayer(string Id, string Source, string SourceLayer, ColorRgba Color, ZoomValue Width) : SourceStyleLayer(Id, Source, SourceLayer)
	{
		public ZoomValue Opacity { get; init; } = 1;
	}
}
