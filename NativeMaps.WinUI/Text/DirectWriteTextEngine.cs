using System.Reflection;
using System.Text;
using NativeMaps.Core.Styles;
using NativeMaps.Core.Text;
using Vortice.DCommon;
using Vortice.DirectWrite;

namespace NativeMaps.WinUI.Text
{
	/// <summary>
	/// The label text engine on Windows: DirectWrite, with the Noto Sans faces that ship inside this assembly.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Shaping here is the simple kind: each character maps to the font's glyph for it, and glyphs advance by their
	/// widths. That gives the right letters for Latin, Greek and Cyrillic, the scripts Noto Sans covers, but not kerning:
	/// Noto keeps its kerning (the tightening of pairs such as "AV") in the OpenType GPOS table, which only DirectWrite's
	/// text analyzer applies; the legacy kerning call below finds nothing in Noto and is kept for fonts that have one.
	/// The text analyzer would also bring scripts that need full shaping (Arabic joining, Devanagari reordering). It can
	/// replace <see cref="Shape"/> later without changing anything else.
	/// </para>
	/// <para>
	/// The font files are embedded resources. DirectWrite reads fonts from files, so the first engine in a process
	/// writes them to a NativeMaps folder under the user's temporary files (once; later runs reuse them).
	/// </para>
	/// </remarks>
	internal sealed class DirectWriteTextEngine : ITextEngine, IDisposable
	{
		private readonly IDWriteFactory _factory;
		private readonly Dictionary<LabelFont, Face> _faces = new();

		public DirectWriteTextEngine()
		{
			_factory = DWrite.DWriteCreateFactory<IDWriteFactory>(FactoryType.Isolated);
			var folder = ExtractFonts();
			foreach (var (font, file) in new[] { (LabelFont.Regular, "NotoSans-Regular.ttf"), (LabelFont.Medium, "NotoSans-Medium.ttf"), (LabelFont.Italic, "NotoSans-Italic.ttf") })
			{
				using var fontFile = _factory.CreateFontFileReference(Path.Combine(folder, file), null);
				var face = _factory.CreateFontFace(FontFaceType.Truetype, [fontFile], 0, FontSimulations.None)
					?? throw new InvalidOperationException($"DirectWrite could not open the font {file}.");
				_faces[font] = new Face(face, face.QueryInterface<IDWriteFontFace1>(), face.Metrics);
			}
		}

		public ShapedText Shape(string text, LabelFont font)
		{
			ArgumentNullException.ThrowIfNull(text);
			var face = _faces[font];
			var unitsPerEm = (float)face.Metrics.DesignUnitsPerEm;

			var codePoints = new List<uint>(text.Length);
			foreach (var rune in text.EnumerateRunes())
				codePoints.Add((uint)rune.Value);
			var indices = face.FontFace.GetGlyphIndices(codePoints.ToArray());

			var metrics = new GlyphMetrics[indices.Length];
			face.FontFace.GetDesignGlyphMetrics(indices, metrics, false);

			// Kerning adjusts each glyph's advance by a little, for pairs that look too far apart (such as "AV").
			var kerning = new int[indices.Length];
			if (indices.Length > 1 && face.FontFace1.HasKerningPairs())
				face.FontFace1.GetKerningPairAdjustments((uint)indices.Length, indices, kerning);

			var glyphs = new ShapedGlyph[indices.Length];
			var x = 0f;
			for (var i = 0; i < indices.Length; i++)
			{
				glyphs[i] = new ShapedGlyph(new GlyphKey(font, indices[i]), x);
				x += (metrics[i].AdvanceWidth + kerning[i]) / unitsPerEm;
			}
			return new ShapedText(glyphs, x, face.Metrics.Ascent / unitsPerEm, face.Metrics.Descent / unitsPerEm);
		}

		public GlyphBitmap? Rasterize(GlyphKey glyph, float pixelSize)
		{
			var face = _faces[glyph.Font];
			var run = new GlyphRun
			{
				FontFace = face.FontFace,
				FontEmSize = pixelSize,
				Indices = [glyph.GlyphIndex],
				Advances = [0f],
				Offsets = [default],
			};

			// Natural rendering gives smooth, anti-aliased edges; DirectWrite then hands them out as ClearType's three
			// samples per pixel, which are averaged back to one coverage value.
			using var analysis = _factory.CreateGlyphRunAnalysis(run, 1f, null, RenderingMode.Natural, MeasuringMode.Natural, 0, 0);
			var bounds = analysis.GetAlphaTextureBounds(TextureType.Cleartype3x1);
			var width = bounds.Right - bounds.Left;
			var height = bounds.Bottom - bounds.Top;
			if (width <= 0 || height <= 0)
				return null;

			var samples = new byte[width * height * 3];
			analysis.CreateAlphaTexture(TextureType.Cleartype3x1, bounds, samples, (uint)samples.Length);
			var coverage = new byte[width * height];
			for (var i = 0; i < coverage.Length; i++)
				coverage[i] = (byte)((samples[i * 3] + samples[i * 3 + 1] + samples[i * 3 + 2]) / 3);
			return new GlyphBitmap(width, height, bounds.Left, bounds.Top, coverage);
		}

		public void Dispose()
		{
			foreach (var face in _faces.Values)
			{
				face.FontFace1.Dispose();
				face.FontFace.Dispose();
			}
			_faces.Clear();
			_factory.Dispose();
		}

		// Writes the embedded fonts to disk once, keyed by assembly version so an update brings new files.
		private static string ExtractFonts()
		{
			var assembly = Assembly.GetExecutingAssembly();
			var version = assembly.GetName().Version?.ToString() ?? "0";
			var folder = Path.Combine(Path.GetTempPath(), "NativeMaps", "Fonts", version);
			Directory.CreateDirectory(folder);
			foreach (var file in new[] { "NotoSans-Regular.ttf", "NotoSans-Medium.ttf", "NotoSans-Italic.ttf" })
			{
				var path = Path.Combine(folder, file);
				if (File.Exists(path))
					continue;
				var resource = "NativeMaps.WinUI.Fonts." + file;
				using var stream = assembly.GetManifestResourceStream(resource)
					?? throw new InvalidOperationException($"The font resource {resource} is missing from the assembly.");
				// Written under a temporary name and then renamed, so a half-written file is never picked up.
				var partial = path + "." + Guid.NewGuid().ToString("N") + ".partial";
				using (var output = File.Create(partial))
					stream.CopyTo(output);
				try
				{
					File.Move(partial, path);
				}
				catch (IOException) when (File.Exists(path))
				{
					File.Delete(partial); // another map view got there first
				}
			}
			return folder;
		}

		private sealed record Face(IDWriteFontFace FontFace, IDWriteFontFace1 FontFace1, FontMetrics Metrics);
	}
}
