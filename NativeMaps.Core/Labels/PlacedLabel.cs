using NativeMaps.Core.Styles.StyleLayers;
using NativeMaps.Core.Text;

namespace NativeMaps.Core.Labels
{
	/// <summary>A label that won its place this frame, in screen pixels: draw it.</summary>
	/// <param name="Layer">The style layer, for colour and halo.</param>
	/// <param name="Text">The shaped text.</param>
	/// <param name="OriginX">Where the text starts, in pixels from the view's left edge.</param>
	/// <param name="BaselineY">Where its baseline sits, in pixels from the view's top edge.</param>
	/// <param name="Size">The text size in pixels per em.</param>
	public readonly record struct PlacedLabel(SymbolStyleLayer Layer, ShapedText Text, float OriginX, float BaselineY, float Size);
}
