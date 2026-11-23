using System;
using System.Collections.Generic;
using System.Numerics;
using NativeMaps.Core.Tiles;

namespace NativeMaps.Core.Cameras
{
	/// <summary>
	/// Where the map is looking: a center point, a zoom level and the size of the view in pixels. It converts between
	/// screen pixels and world positions, applies pan and zoom gestures, and says which tiles cover the view.
	/// </summary>
	/// <remarks>
	/// Zoom follows the MapLibre convention: at zoom z the whole world is <see cref="TileSize"/> * 2^z pixels across, so
	/// each step of zoom doubles the scale. This version is flat and north-up; rotation and tilt come in step 3.
	/// Pixels are device-independent (DIPs); the view scales them for high-DPI screens.
	/// </remarks>
	public sealed class MapCamera
	{
		/// <summary>How many pixels one tile spans when the map's zoom equals the tile's zoom. Protomaps tiles are drawn at 512.</summary>
		public const double TileSize = 512;

		private WorldPoint _center = new(0.5, 0.5);
		private double _zoom;
		private double _minZoom;
		private double _maxZoom = 22;

		public double ViewportWidth { get; private set; } = 1;

		public double ViewportHeight { get; private set; } = 1;

		public double MinZoom
		{
			get => _minZoom;
			set
			{
				_minZoom = value;
				Zoom = _zoom;
			}
		}

		public double MaxZoom
		{
			get => _maxZoom;
			set
			{
				_maxZoom = value;
				Zoom = _zoom;
			}
		}

		/// <summary>The zoom level, kept between <see cref="MinZoom"/> and <see cref="MaxZoom"/>.</summary>
		public double Zoom
		{
			get => _zoom;
			set => _zoom = Math.Clamp(value, _minZoom, _maxZoom);
		}

		/// <summary>The world position at the middle of the view. X wraps around the world; Y stops at the top and bottom edges.</summary>
		public WorldPoint CenterWorld
		{
			get => _center;
			set => _center = new WorldPoint(Wrap(value.X), Math.Clamp(value.Y, 0.0, 1.0));
		}

		/// <summary>The place at the middle of the view.</summary>
		public GeoPoint Center
		{
			get => WebMercator.ToGeo(_center);
			set => CenterWorld = WebMercator.ToWorld(value);
		}

		/// <summary>How many pixels the whole world spans at the current zoom.</summary>
		public double WorldSize => TileSize * Math.Pow(2.0, _zoom);

		public void SetViewport(double width, double height)
		{
			if (!(width > 0) || !(height > 0))
				throw new ArgumentOutOfRangeException(nameof(width), "The view must have a positive width and height.");
			ViewportWidth = width;
			ViewportHeight = height;
		}

		public WorldPoint ScreenToWorld(double screenX, double screenY)
		{
			var worldSize = WorldSize;
			return new WorldPoint(
				_center.X + (screenX - ViewportWidth / 2.0) / worldSize,
				_center.Y + (screenY - ViewportHeight / 2.0) / worldSize);
		}

		/// <summary>Where a world position lands on screen. X is not wrapped: pass X + 1 to place the next world copy east.</summary>
		public (double X, double Y) WorldToScreen(WorldPoint point)
		{
			var worldSize = WorldSize;
			return ((point.X - _center.X) * worldSize + ViewportWidth / 2.0, (point.Y - _center.Y) * worldSize + ViewportHeight / 2.0);
		}

		/// <summary>Moves the map with a drag: the content follows the pointer by (<paramref name="deltaX"/>, <paramref name="deltaY"/>) pixels.</summary>
		public void PanBy(double deltaX, double deltaY)
		{
			var worldSize = WorldSize;
			CenterWorld = new WorldPoint(_center.X - deltaX / worldSize, _center.Y - deltaY / worldSize);
		}

		/// <summary>Zooms by <paramref name="zoomDelta"/> while keeping the place under (<paramref name="screenX"/>, <paramref name="screenY"/>) still, as a mouse-wheel zoom should.</summary>
		public void ZoomAround(double screenX, double screenY, double zoomDelta)
		{
			var anchor = ScreenToWorld(screenX, screenY);
			Zoom = _zoom + zoomDelta;
			var worldSize = WorldSize;
			CenterWorld = new WorldPoint(
				anchor.X - (screenX - ViewportWidth / 2.0) / worldSize,
				anchor.Y - (screenY - ViewportHeight / 2.0) / worldSize);
		}

		/// <summary>
		/// Which zoom of tiles to draw: the whole part of the current zoom, limited to the zooms the tile source has.
		/// Past the source's deepest zoom its deepest tiles are simply drawn larger ("overzoom").
		/// </summary>
		public int GetTileZoom(int sourceMinZoom, int sourceMaxZoom)
		{
			// The small nudge stops 2.9999999 from rounding down after floating-point zoom arithmetic.
			var zoom = (int)Math.Floor(_zoom + 1e-9);
			return Math.Clamp(zoom, sourceMinZoom, Math.Min(sourceMaxZoom, TileCoord.MaxZoom));
		}

		/// <summary>The tiles of zoom <paramref name="tileZoom"/> that cover the view, nearest the center first (load those first).</summary>
		public IReadOnlyList<VisibleTile> GetVisibleTiles(int tileZoom)
		{
			if (tileZoom < 0 || tileZoom > TileCoord.MaxZoom)
				throw new ArgumentOutOfRangeException(nameof(tileZoom));

			var tilesPerSide = 1L << tileZoom;
			var topLeft = ScreenToWorld(0, 0);
			var bottomRight = ScreenToWorld(ViewportWidth, ViewportHeight);

			// A tiny inset keeps a view edge that lies exactly on a tile edge from pulling in the next row or column.
			const double edge = 1e-12;
			var minX = (long)Math.Floor(topLeft.X * tilesPerSide);
			var maxX = (long)Math.Floor(bottomRight.X * tilesPerSide - edge);
			var minY = Math.Max(0, (long)Math.Floor(topLeft.Y * tilesPerSide));
			var maxY = Math.Min(tilesPerSide - 1, (long)Math.Floor(bottomRight.Y * tilesPerSide - edge));

			var tiles = new List<VisibleTile>();
			for (var y = minY; y <= maxY; y++)
			{
				for (var x = minX; x <= maxX; x++)
				{
					var copy = (int)Math.Floor((double)x / tilesPerSide);
					var column = x - copy * tilesPerSide;
					tiles.Add(new VisibleTile(new TileCoord(tileZoom, (int)column, (int)y), copy));
				}
			}

			var centerX = _center.X * tilesPerSide;
			var centerY = _center.Y * tilesPerSide;
			tiles.Sort((a, b) => DistanceSquared(a).CompareTo(DistanceSquared(b)));
			return tiles;

			double DistanceSquared(VisibleTile tile)
			{
				var dx = tile.Tile.X + (double)tile.WorldCopy * tilesPerSide + 0.5 - centerX;
				var dy = tile.Tile.Y + 0.5 - centerY;
				return dx * dx + dy * dy;
			}
		}

		/// <summary>
		/// How tile coordinates (0 to <paramref name="extent"/> across the tile) map to screen pixels:
		/// screen = offset + coordinate * scale. Worked out in double precision relative to the view, so it stays exact
		/// at deep zooms where world positions in single precision would wobble.
		/// </summary>
		public (double Scale, double OffsetX, double OffsetY) GetTileToScreen(VisibleTile tile, uint extent)
		{
			var tilesPerSide = (double)(1L << tile.Tile.Z);
			var origin = new WorldPoint((tile.Tile.X + tile.WorldCopy * tilesPerSide) / tilesPerSide, tile.Tile.Y / tilesPerSide);
			var (offsetX, offsetY) = WorldToScreen(origin);
			return (WorldSize / tilesPerSide / extent, offsetX, offsetY);
		}

		/// <summary>
		/// The same mapping, but to Direct3D clip space (-1..1 across the view, y up), as a matrix a shader can apply to a
		/// vertex in tile coordinates. System.Numerics convention: row vectors, position * matrix.
		/// </summary>
		public Matrix4x4 GetTileToClip(VisibleTile tile, uint extent)
		{
			var (scale, offsetX, offsetY) = GetTileToScreen(tile, extent);
			var matrix = Matrix4x4.Identity;
			matrix.M11 = (float)(2.0 * scale / ViewportWidth);
			matrix.M22 = (float)(-2.0 * scale / ViewportHeight);
			matrix.M41 = (float)(2.0 * offsetX / ViewportWidth - 1.0);
			matrix.M42 = (float)(1.0 - 2.0 * offsetY / ViewportHeight);
			return matrix;
		}

		private static double Wrap(double x)
		{
			var wrapped = x - Math.Floor(x);
			return wrapped >= 1.0 ? 0.0 : wrapped;
		}
	}
}
