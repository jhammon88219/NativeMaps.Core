using System;
using System.Collections.Generic;
using NativeMaps.Core.Cameras;
using NativeMaps.Core.Meshes;
using NativeMaps.Core.Styles;
using NativeMaps.Core.Styles.StyleLayers;
using NativeMaps.Core.Text;

namespace NativeMaps.Core.Labels
{
	/// <summary>
	/// Decides, every frame, which labels to show and where: it projects each tile's label points onto the screen, sizes
	/// the text, and keeps a label only if its box does not overlap one already placed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Order decides who wins: symbol style layers go from the top of the style down (so a style lists its most
	/// important labels last, as MapLibre does), and within a layer by the layer's sort key, lowest first, then by
	/// distance from the view's center. The same view therefore always gives the same labels.
	/// </para>
	/// <para>
	/// A label is only taken from the tile whose square contains its point. Tiles repeat nearby features in a margin past
	/// their edges, and stand-in parent tiles overlap their children, so this keeps one copy of each label. Shaped text
	/// is cached, since the same names appear frame after frame. Not thread-safe: use it from the render thread.
	/// </para>
	/// </remarks>
	public sealed class LabelPlacer
	{
		// More shaped strings than any view needs; past this the cache starts again.
		private const int MaxCachedShapes = 8192;

		private readonly ITextEngine _engine;
		private readonly Dictionary<(string Text, string Font), ShapedText> _shapes = new();
		private readonly CollisionGrid _grid = new();
		private readonly List<Candidate> _candidates = new();
		private readonly List<PlacedLabel> _placed = new();

		public LabelPlacer(ITextEngine engine)
		{
			ArgumentNullException.ThrowIfNull(engine);
			_engine = engine;
		}

		/// <summary>Forgets cached text measurements; call it when a font changes.</summary>
		public void ClearCache() => _shapes.Clear();

		/// <summary>The labels to draw this frame, most important first.</summary>
		public IReadOnlyList<PlacedLabel> Place(MapCamera camera, MapStyle style, IEnumerable<(VisibleTile Tile, TileMesh Mesh)> tiles)
		{
			ArgumentNullException.ThrowIfNull(camera);
			ArgumentNullException.ThrowIfNull(style);
			ArgumentNullException.ThrowIfNull(tiles);

			_placed.Clear();
			_grid.Reset(camera.ViewportWidth, camera.ViewportHeight);
			var zoom = camera.Zoom;

			var tileList = tiles as IReadOnlyCollection<(VisibleTile Tile, TileMesh Mesh)> ?? new List<(VisibleTile, TileMesh)>(tiles);
			for (var styleIndex = style.Layers.Count - 1; styleIndex >= 0; styleIndex--)
			{
				if (style.Layers[styleIndex] is not SymbolStyleLayer symbol || !symbol.IsVisibleAt(zoom))
					continue;
				var size = symbol.TextSize.Evaluate(zoom);
				if (size <= 0)
					continue;

				CollectCandidates(camera, tileList, styleIndex, symbol, size);
				foreach (var candidate in _candidates)
				{
					if (_grid.TryInsert(candidate.Box))
						_placed.Add(candidate.Label);
				}
			}
			return _placed;
		}

		private void CollectCandidates(MapCamera camera, IReadOnlyCollection<(VisibleTile Tile, TileMesh Mesh)> tiles, int styleIndex, SymbolStyleLayer symbol, double size)
		{
			_candidates.Clear();
			var width = camera.ViewportWidth;
			var height = camera.ViewportHeight;
			var centerX = width / 2;
			var centerY = height / 2;
			var margin = symbol.Padding + symbol.HaloWidth;

			foreach (var (visible, mesh) in tiles)
			{
				var tilesPerSide = (double)(1L << visible.Tile.Z);
				foreach (var label in mesh.Labels)
				{
					if (label.StyleLayerIndex != styleIndex)
						continue;
					// Only the tile that owns the point labels it: drops margin copies and stand-in duplicates.
					if (label.Position.X < 0 || label.Position.Y < 0 || label.Position.X >= TileMesh.Extent || label.Position.Y >= TileMesh.Extent)
						continue;

					var world = new WorldPoint(
						(visible.Tile.X + visible.WorldCopy * tilesPerSide + label.Position.X / TileMesh.Extent) / tilesPerSide,
						(visible.Tile.Y + label.Position.Y / TileMesh.Extent) / tilesPerSide);
					if (!camera.TryWorldToScreen(world, out var x, out var y))
						continue;

					var shaped = Shape(label.Text, symbol.Font);
					var textWidth = shaped.Width * size;
					var textHeight = (shaped.Ascent + shaped.Descent) * size;
					var box = new ScreenBox(x - textWidth / 2 - margin, y - textHeight / 2 - margin, x + textWidth / 2 + margin, y + textHeight / 2 + margin);
					if (box.Right < 0 || box.Bottom < 0 || box.Left > width || box.Top > height)
						continue;

					// Centred on the point: the text box's middle sits on it, so the baseline is the box top plus the ascent.
					var baseline = y - textHeight / 2 + shaped.Ascent * size;
					var placed = new PlacedLabel(symbol, shaped, (float)(x - textWidth / 2), (float)baseline, (float)size);
					var distance = (x - centerX) * (x - centerX) + (y - centerY) * (y - centerY);
					_candidates.Add(new Candidate(placed, box, label.SortKey, distance));
				}
			}

			_candidates.Sort(static (a, b) =>
			{
				var bySortKey = a.SortKey.CompareTo(b.SortKey);
				return bySortKey != 0 ? bySortKey : a.Distance.CompareTo(b.Distance);
			});
		}

		private ShapedText Shape(string text, string font)
		{
			if (_shapes.TryGetValue((text, font), out var shaped))
				return shaped;
			if (_shapes.Count >= MaxCachedShapes)
				_shapes.Clear();
			shaped = _engine.Shape(text, font);
			_shapes[(text, font)] = shaped;
			return shaped;
		}

		private readonly record struct Candidate(PlacedLabel Label, ScreenBox Box, double SortKey, double Distance);
	}
}
