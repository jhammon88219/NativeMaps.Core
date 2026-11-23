using System.Collections.Generic;
using NativeMaps.Core.Styles;

namespace NativeMaps.Core.Text
{
	/// <summary>One glyph of one font face: what the glyph atlas stores and looks up.</summary>
	public readonly record struct GlyphKey(LabelFont Font, ushort GlyphIndex);

	/// <summary>A glyph placed along a line of text: <see cref="X"/> is its pen position from the start, in ems.</summary>
	public readonly record struct ShapedGlyph(GlyphKey Glyph, float X);

	/// <summary>
	/// A line of text turned into positioned glyphs. All lengths are in ems (multiples of the font size), so one shaping
	/// serves every text size: multiply by the size in pixels to get pixels.
	/// </summary>
	/// <param name="Width">The advance width of the whole line.</param>
	/// <param name="Ascent">How far the font reaches above the baseline.</param>
	/// <param name="Descent">How far the font reaches below the baseline (positive).</param>
	public sealed record ShapedText(IReadOnlyList<ShapedGlyph> Glyphs, float Width, float Ascent, float Descent);

	/// <summary>
	/// A glyph drawn as coverage (0 = empty, 255 = fully inside), at a given pixel size. <see cref="Left"/> and
	/// <see cref="Top"/> place the bitmap's top-left corner relative to the pen on the baseline, in pixels, y down
	/// (so <see cref="Top"/> is negative for letters that rise above the baseline).
	/// </summary>
	public sealed record GlyphBitmap(int Width, int Height, int Left, int Top, byte[] Coverage);

	/// <summary>
	/// The platform's font machinery, as label drawing needs it: turning text into glyphs, and drawing one glyph.
	/// NativeMaps.WinUI implements it with DirectWrite; Core stays free of Windows, and tests can use a fake.
	/// </summary>
	public interface ITextEngine
	{
		/// <summary>Turns <paramref name="text"/> into positioned glyphs of <paramref name="font"/>.</summary>
		ShapedText Shape(string text, LabelFont font);

		/// <summary>Draws one glyph at <paramref name="pixelSize"/> pixels per em; null when the glyph has no ink (a space).</summary>
		GlyphBitmap? Rasterize(GlyphKey glyph, float pixelSize);
	}
}
