using System.Numerics;
using NativeMaps.Core.Cameras;
using NativeMaps.Core.Tiles;

namespace NativeMaps.Tests.Cameras
{
	public class MapCameraTests
	{
		private static MapCamera Camera(double zoom, double width = 800, double height = 600, GeoPoint? center = null)
		{
			var camera = new MapCamera { Zoom = zoom };
			camera.SetViewport(width, height);
			if (center is GeoPoint point)
				camera.Center = point;
			return camera;
		}

		[Fact]
		public void TheWorldDoublesInSizeWithEachZoom()
		{
			Assert.Equal(512, Camera(0).WorldSize);
			Assert.Equal(1024, Camera(1).WorldSize);
			Assert.Equal(512 * Math.Pow(2, 10.5), Camera(10.5).WorldSize, 6);
		}

		[Fact]
		public void TheCenterOfTheViewIsTheCameraCenter()
		{
			var camera = Camera(5, center: new GeoPoint(-97.5, 35.5));

			var world = camera.ScreenToWorld(400, 300);
			var (x, y) = camera.WorldToScreen(camera.CenterWorld);

			Assert.Equal(camera.CenterWorld.X, world.X, 12);
			Assert.Equal(camera.CenterWorld.Y, world.Y, 12);
			Assert.Equal(400, x, 9);
			Assert.Equal(300, y, 9);
		}

		[Fact]
		public void PanningMovesTheContentWithThePointer()
		{
			var camera = Camera(4);
			var grabbed = camera.ScreenToWorld(100, 100);

			camera.PanBy(50, -20);

			var (x, y) = camera.WorldToScreen(grabbed);
			Assert.Equal(150, x, 9);
			Assert.Equal(80, y, 9);
		}

		[Fact]
		public void ZoomingKeepsThePlaceUnderThePointerStill()
		{
			var camera = Camera(6, center: new GeoPoint(-97.5, 35.5));
			var under = camera.ScreenToWorld(620, 140);

			camera.ZoomAround(620, 140, 1.75);

			Assert.Equal(7.75, camera.Zoom, 12);
			var (x, y) = camera.WorldToScreen(under);
			Assert.Equal(620, x, 6);
			Assert.Equal(140, y, 6);
		}

		[Fact]
		public void ZoomStaysWithinItsLimits()
		{
			var camera = Camera(3);
			camera.MinZoom = 2;
			camera.MaxZoom = 10;

			camera.ZoomAround(0, 0, -5);
			Assert.Equal(2, camera.Zoom);
			camera.Zoom = 40;
			Assert.Equal(10, camera.Zoom);
		}

		[Fact]
		public void TheCenterWrapsEastWestAndStopsAtThePoles()
		{
			var camera = Camera(0);

			camera.CenterWorld = new WorldPoint(1.25, -3);
			Assert.Equal(new WorldPoint(0.25, 0), camera.CenterWorld);

			camera.CenterWorld = new WorldPoint(-0.25, 7);
			Assert.Equal(new WorldPoint(0.75, 1), camera.CenterWorld);
		}

		[Theory]
		[InlineData(0.0, 0)]
		[InlineData(3.0, 3)]
		[InlineData(3.99, 3)]
		[InlineData(17.5, 15)] // past the source's deepest zoom: overzoom its z15 tiles
		public void TileZoomIsTheWholeZoomWithinTheSource(double zoom, int expected)
		{
			Assert.Equal(expected, Camera(zoom).GetTileZoom(0, 15));
		}

		[Fact]
		public void VisibleTilesCoverTheViewExactly()
		{
			// At zoom 3 a tile is exactly 512 pixels. A 1024 x 512 view centred on the corner of tiles 3 and 4 spans
			// columns 3.0 to 5.0 (exactly columns 3 and 4, not 5) and rows 3.5 to 4.5 (rows 3 and 4).
			var camera = Camera(3, 1024, 512);
			camera.CenterWorld = new WorldPoint(4.0 / 8, 4.0 / 8);

			var tiles = camera.GetVisibleTiles(3);

			Assert.Equal(4, tiles.Count);
			Assert.All(tiles, t => Assert.Equal(0, t.WorldCopy));
			Assert.Equal(new[] { 3, 4 }, tiles.Select(t => t.Tile.X).Distinct().Order());
			Assert.Equal(new[] { 3, 4 }, tiles.Select(t => t.Tile.Y).Distinct().Order());
		}

		[Fact]
		public void VisibleTilesStartNearestTheCenter()
		{
			var camera = Camera(5, 1600, 1200, new GeoPoint(-97.5, 35.5));

			var tiles = camera.GetVisibleTiles(5);

			var center = camera.CenterWorld;
			var first = tiles[0].Tile;
			Assert.Equal((int)(center.X * 32), first.X);
			Assert.Equal((int)(center.Y * 32), first.Y);
		}

		[Fact]
		public void AcrossTheAntimeridianTilesComeFromTheNeighbouringWorldCopy()
		{
			var camera = Camera(2, 800, 400, new GeoPoint(179.9, 0));

			var tiles = camera.GetVisibleTiles(2);

			Assert.Contains(tiles, t => t.WorldCopy == 0 && t.Tile.X == 3);
			Assert.Contains(tiles, t => t.WorldCopy == 1 && t.Tile.X == 0);
		}

		[Fact]
		public void ZoomedFarOutTheWorldRepeats()
		{
			var camera = Camera(0, 2000, 400);

			var tiles = camera.GetVisibleTiles(0);

			Assert.All(tiles, t => Assert.Equal(new TileCoord(0, 0, 0), t.Tile));
			Assert.Equal(new[] { -2, -1, 0, 1, 2 }, tiles.Select(t => t.WorldCopy).Order());
		}

		[Fact]
		public void TileToScreenPutsTheTileWhereTheWorldSaysItIs()
		{
			var camera = Camera(4.5, 800, 600, new GeoPoint(-97.5, 35.5));
			var tile = camera.GetVisibleTiles(4)[0];

			var (scale, offsetX, offsetY) = camera.GetTileToScreen(tile, 4096);

			var topLeft = camera.WorldToScreen(new WorldPoint(tile.Tile.X / 16.0, tile.Tile.Y / 16.0));
			var bottomRight = camera.WorldToScreen(new WorldPoint((tile.Tile.X + 1) / 16.0, (tile.Tile.Y + 1) / 16.0));
			Assert.Equal(topLeft.X, offsetX, 6);
			Assert.Equal(topLeft.Y, offsetY, 6);
			Assert.Equal(bottomRight.X, offsetX + 4096 * scale, 6);
			Assert.Equal(bottomRight.Y, offsetY + 4096 * scale, 6);
		}

		[Fact]
		public void TileToClipMapsTheViewOntoMinusOneToOne()
		{
			// A single zoom-0 tile filling a 512 x 512 view exactly.
			var camera = Camera(0, 512, 512);
			var matrix = camera.GetTileToClip(new VisibleTile(new TileCoord(0, 0, 0), 0), 4096);

			var topLeft = Vector4.Transform(new Vector4(0, 0, 0, 1), matrix);
			var bottomRight = Vector4.Transform(new Vector4(4096, 4096, 0, 1), matrix);

			Assert.Equal(-1, topLeft.X, 5);
			Assert.Equal(1, topLeft.Y, 5);
			Assert.Equal(1, bottomRight.X, 5);
			Assert.Equal(-1, bottomRight.Y, 5);
		}

		[Fact]
		public void RejectsAnEmptyViewport()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new MapCamera().SetViewport(0, 100));
		}
	}
}
