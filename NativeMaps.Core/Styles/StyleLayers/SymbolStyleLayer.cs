namespace NativeMaps.Core.Styles.StyleLayers
{
	/// <summary>
	/// Writes a text label at each point feature of one tile layer, such as town names from "places". Labels always face
	/// the screen and keep their size; ones that would overlap a more important label are left out.
	/// </summary>
	/// <param name="SourceLayer">The tile layer to draw from, such as "places".</param>
	/// <param name="TextField">The feature property holding the text, such as "name".</param>
	/// <param name="TextSize">The text size in pixels (the font's em size), which may change with zoom.</param>
	public sealed record SymbolStyleLayer(string Id, string SourceLayer, string TextField, ZoomValue TextSize, ColorRgba TextColor) : StyleLayer(Id)
	{
		/// <summary>Which features to label; null labels every point of the source layer.</summary>
		public FeatureFilter? Filter { get; init; }

		public LabelFont Font { get; init; } = LabelFont.Regular;

		/// <summary>The outline drawn around the letters to keep them readable over busy map detail.</summary>
		public ColorRgba HaloColor { get; init; }

		/// <summary>How far the halo reaches beyond the letters, in pixels; 0 for none.</summary>
		public double HaloWidth { get; init; }

		/// <summary>Writes the text in capitals, as maps do for countries and states.</summary>
		public bool Uppercase { get; init; }

		/// <summary>
		/// A numeric feature property ranking the labels of this layer: lower values are placed first and win when labels
		/// collide (Protomaps' "min_zoom", for example, is lower for bigger places). Null keeps tile order.
		/// </summary>
		public string? SortKey { get; init; }

		/// <summary>Space kept clear around the label, in pixels, so neighbouring labels do not touch.</summary>
		public double Padding { get; init; } = 2;
	}
}
