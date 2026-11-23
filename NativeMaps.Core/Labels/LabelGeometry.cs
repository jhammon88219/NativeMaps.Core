using System;
using System.Collections.Generic;
using System.Numerics;
using NativeMaps.Core.Styles;
using NativeMaps.Core.Text;

namespace NativeMaps.Core.Labels
{
	/// <summary>
	/// Turns placed labels into quads for the GPU: one textured rectangle per glyph, cut from the glyph atlas and scaled
	/// from the atlas's size to the label's.
	/// </summary>
	public static class LabelGeometry
	{
		/// <summary>
		/// Appends four vertices and six indices for each glyph with ink. Returns false if the atlas ran out of room part
		/// way; the caller should clear the atlas, empty the lists and build again.
		/// </summary>
		public static bool Build(IReadOnlyList<PlacedLabel> labels, GlyphAtlas atlas, ITextEngine engine, List<TextVertex> vertices, List<uint> indices)
		{
			ArgumentNullException.ThrowIfNull(labels);
			ArgumentNullException.ThrowIfNull(atlas);
			foreach (var label in labels)
			{
				var layer = label.Layer;
				var scale = label.Size / GlyphAtlas.SdfFontSize;
				// One screen pixel spans 1 / scale atlas pixels, and the stored value drops by 1 over Radius atlas pixels.
				var fieldPerPixel = 1 / (scale * GlyphAtlas.Radius);
				var color = ToVector(layer.TextColor);
				var halo = ToVector(layer.HaloColor);
				var haloWidth = (float)Math.Max(0, layer.HaloWidth);

				foreach (var shaped in label.Text.Glyphs)
				{
					if (!atlas.TryGet(shaped.Glyph, engine, out var glyph))
						return false;
					if (glyph.IsEmpty)
						continue;

					var left = label.OriginX + shaped.X * label.Size + glyph.Left * scale;
					var top = label.BaselineY + glyph.Top * scale;
					var right = left + glyph.Width * scale;
					var bottom = top + glyph.Height * scale;
					var u0 = (float)glyph.X / atlas.Width;
					var v0 = (float)glyph.Y / atlas.Height;
					var u1 = (float)(glyph.X + glyph.Width) / atlas.Width;
					var v1 = (float)(glyph.Y + glyph.Height) / atlas.Height;

					var first = (uint)vertices.Count;
					vertices.Add(new TextVertex(new Vector2(left, top), new Vector2(u0, v0), color, halo, fieldPerPixel, haloWidth));
					vertices.Add(new TextVertex(new Vector2(right, top), new Vector2(u1, v0), color, halo, fieldPerPixel, haloWidth));
					vertices.Add(new TextVertex(new Vector2(right, bottom), new Vector2(u1, v1), color, halo, fieldPerPixel, haloWidth));
					vertices.Add(new TextVertex(new Vector2(left, bottom), new Vector2(u0, v1), color, halo, fieldPerPixel, haloWidth));
					indices.Add(first);
					indices.Add(first + 1);
					indices.Add(first + 2);
					indices.Add(first);
					indices.Add(first + 2);
					indices.Add(first + 3);
				}
			}
			return true;
		}

		private static Vector4 ToVector(ColorRgba color) => new(color.R, color.G, color.B, color.A);
	}
}
