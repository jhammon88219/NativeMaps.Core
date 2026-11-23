using System.Numerics;
using NativeMaps.Core.Meshes;
using NativeMaps.Core.Mvt;
using NativeMaps.Core.Pmtiles;
using NativeMaps.Core.Pmtiles.RangeSources;
using NativeMaps.Core.Sources;
using NativeMaps.Core.Styles;
using NativeMaps.Core.Styles.StyleLayers;
using NativeMaps.Core.Tiles;
using NativeMaps.Tests.Fixtures;
using static NativeMaps.Core.Styles.FeatureFilter;

namespace NativeMaps.Tests.Meshes
{
	public class TileMeshBuilderTests
	{
		private static readonly ColorRgba Blue = ColorRgba.FromHex("#00f");
		private static readonly ColorRgba White = ColorRgba.FromHex("#fff");

		private const string Basemap = "basemap";

		private static readonly MapStyle Style = new("test",
		[
			new BackgroundStyleLayer("background", Blue),
			new FillStyleLayer("water", Basemap, "water", Blue),
			new LineStyleLayer("highways", Basemap, "roads", White, 2) { Filter = Is("kind", "highway") },
			new LineStyleLayer("water_outline", Basemap, "water", White, 1),
			new FillStyleLayer("nothing_here", Basemap, "buildings", White),
		]);

		private static readonly TileCoord Tile = new(10, 246, 408);

		private static TileMesh Build(byte[] tile) => new TileMeshBuilder(Style, Basemap).Build(Tile, MvtTile.Parse(tile));

		[Fact]
		public void OnlyLayersOfTheTilesOwnSourceAreBuilt()
		{
			var tile = new MvtTileBuilder();
			tile.Layer("water").Feature(MvtGeometryType.Polygon, GeometryCommands.Polygon(new[] { (0, 0), (10, 0), (10, 10), (0, 10) }));
			var style = new MapStyle("two sources",
			[
				new FillStyleLayer("basemap_water", Basemap, "water", Blue),
				new FillStyleLayer("overlay_water", "overlay", "water", White),
			]);

			var basemapMesh = new TileMeshBuilder(style, Basemap).Build(Tile, MvtTile.Parse(tile.Build()));
			var overlayMesh = new TileMeshBuilder(style, "overlay").Build(Tile, MvtTile.Parse(tile.Build()));

			Assert.Equal(0, Assert.Single(basemapMesh.Draws).StyleLayerIndex);
			Assert.Equal(1, Assert.Single(overlayMesh.Draws).StyleLayerIndex);
		}

		[Fact]
		public void DrawsFollowTheStyleOrder_AndSkipEmptyLayers()
		{
			var tile = new MvtTileBuilder();
			tile.Layer("roads")
				.Feature(MvtGeometryType.LineString, GeometryCommands.Line((0, 0), (100, 0)), 1, ("kind", "highway"))
				.Feature(MvtGeometryType.LineString, GeometryCommands.Line((0, 50), (100, 50)), 2, ("kind", "minor_road"));
			tile.Layer("water").Feature(MvtGeometryType.Polygon, GeometryCommands.Polygon(new[] { (0, 0), (10, 0), (10, 10), (0, 10) }));

			var mesh = Build(tile.Build());

			Assert.Equal(Tile, mesh.Tile);
			Assert.Equal(new[] { 1, 2, 3 }, mesh.Draws.Select(d => d.StyleLayerIndex));
			Assert.Equal(new[] { TileMeshDrawKind.Fill, TileMeshDrawKind.Line, TileMeshDrawKind.Line }, mesh.Draws.Select(d => d.Kind));

			// Water: a square, two triangles.
			Assert.Equal(new TileMeshDraw(1, TileMeshDrawKind.Fill, 0, 6), mesh.Draws[0]);
			// Highways: only the one road, one quad.
			Assert.Equal(new TileMeshDraw(2, TileMeshDrawKind.Line, 0, 6), mesh.Draws[1]);
			// The water outline is a closed ring of 4 sides, after the highway's indexes.
			Assert.Equal(new TileMeshDraw(3, TileMeshDrawKind.Line, 6, 24), mesh.Draws[2]);
			Assert.Equal(6, mesh.FillIndices.Length);
			Assert.Equal(30, mesh.LineIndices.Length);
		}

		[Fact]
		public void PolygonsWithHolesAndSeveralOuterRingsAreGroupedCorrectly()
		{
			var tile = new MvtTileBuilder();
			tile.Layer("water").Feature(MvtGeometryType.Polygon, GeometryCommands.Polygon(
				new[] { (0, 0), (100, 0), (100, 100), (0, 100) },
				new[] { (20, 20), (20, 80), (80, 80), (80, 20) },
				new[] { (200, 0), (300, 0), (300, 100), (200, 100) }));

			var mesh = Build(tile.Build());

			// Square with a hole: 8 triangles. Second square: 2 triangles.
			Assert.Equal((8 + 2) * 3, mesh.FillIndices.Length);
			Assert.Equal(12, mesh.FillVertices.Length);
			var area = 0.0;
			var vertices = mesh.FillVertices.Span;
			var indices = mesh.FillIndices.Span;
			for (var i = 0; i < indices.Length; i += 3)
			{
				var (a, b, c) = (vertices[(int)indices[i]], vertices[(int)indices[i + 1]], vertices[(int)indices[i + 2]]);
				area += Math.Abs((double)(b.X - a.X) * (c.Y - a.Y) - (double)(c.X - a.X) * (b.Y - a.Y)) / 2;
			}
			Assert.Equal(100 * 100 - 60 * 60 + 100 * 100, area, 3);
		}

		[Fact]
		public void LayersWithAnotherExtentAreRescaledTo4096()
		{
			var tile = new MvtTileBuilder();
			var water = tile.Layer("water");
			water.Extent = 512;
			water.Feature(MvtGeometryType.Polygon, GeometryCommands.Polygon(new[] { (0, 0), (512, 0), (512, 512), (0, 512) }));

			var mesh = Build(tile.Build());

			Assert.Contains(new Vector2(4096, 4096), mesh.FillVertices.ToArray());
		}

		[Fact]
		public void FillLayersIgnoreLinesAndPoints()
		{
			var tile = new MvtTileBuilder();
			tile.Layer("water")
				.Feature(MvtGeometryType.LineString, GeometryCommands.Line((0, 0), (10, 10)))
				.Feature(MvtGeometryType.Point, GeometryCommands.Point(5, 5));

			var mesh = Build(tile.Build());

			Assert.Empty(mesh.FillIndices.ToArray());
			// The line still gets the water outline style.
			Assert.Single(mesh.Draws);
		}

		[Fact]
		public void ATileWithNothingStyledIsEmpty()
		{
			var tile = new MvtTileBuilder();
			tile.Layer("places").Feature(MvtGeometryType.Point, GeometryCommands.Point(1, 1));

			var mesh = Build(tile.Build());

			Assert.True(mesh.IsEmpty);
			Assert.Equal(0, mesh.ByteSize);
		}
	}

	public class TileMeshCacheTests
	{
		private const string Source = "basemap";

		private static readonly MapStyle Style = new("test",
		[
			new FillStyleLayer("water", Source, "water", ColorRgba.FromHex("#00f")),
		]);

		private static TileMeshCache Cache(ITileSource source, int capacity = 256) => new(source, Source, Style, capacity);

		private static byte[] WaterTile()
		{
			var tile = new MvtTileBuilder();
			tile.Layer("water").Feature(MvtGeometryType.Polygon, GeometryCommands.Polygon(new[] { (0, 0), (10, 0), (10, 10), (0, 10) }));
			return tile.Build();
		}

		private static async Task<PmtilesArchive> Archive(params TileCoord[] tiles)
		{
			var builder = new PmtilesArchiveBuilder();
			foreach (var tile in tiles)
				builder.AddTile(tile.Z, tile.X, tile.Y, WaterTile());
			return await PmtilesArchive.OpenAsync(new MemoryRangeSource(builder.Build()));
		}

		[Fact]
		public async Task AMissStartsALoad_AndTheMeshIsThereAfterwards()
		{
			var tile = new TileCoord(2, 1, 1);
			using var archive = await Archive(tile);
			var cache = Cache(archive);
			var loaded = new TaskCompletionSource<TileCoord>();
			cache.TileLoaded += (_, t) => loaded.TrySetResult(t);

			Assert.False(cache.TryGet(tile, out _));
			Assert.Equal(tile, await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10)));

			Assert.True(cache.TryGet(tile, out var mesh));
			Assert.Equal(6, mesh.FillIndices.Length);
		}

		[Fact]
		public async Task AnyTileSourceWorks_NotJustPmtiles()
		{
			var tile = new TileCoord(3, 2, 2);
			var source = new DictionaryTileSource(new Dictionary<TileCoord, byte[]> { [tile] = WaterTile() });
			var cache = Cache(source);

			var mesh = await cache.GetAsync(tile);

			Assert.Equal(6, mesh.FillIndices.Length);
			Assert.True((await cache.GetAsync(new TileCoord(3, 0, 0))).IsEmpty);
		}

		// Tiles an app makes itself, straight from memory: the smallest possible ITileSource.
		private sealed class DictionaryTileSource(Dictionary<TileCoord, byte[]> tiles) : ITileSource
		{
			public int MinZoom => 0;

			public int MaxZoom => 14;

			public ValueTask<byte[]?> GetTileAsync(TileCoord tile, CancellationToken cancellationToken = default) =>
				ValueTask.FromResult(tiles.TryGetValue(tile, out var bytes) ? bytes : null);
		}

		[Fact]
		public async Task PeekingNeverStartsALoad()
		{
			var tile = new TileCoord(2, 1, 1);
			using var archive = await Archive(tile);
			var cache = Cache(archive);
			var loads = 0;
			cache.TileLoaded += (_, _) => Interlocked.Increment(ref loads);

			Assert.False(cache.TryPeek(tile, out _));
			await Task.Delay(200);
			Assert.Equal(0, loads);
			Assert.Equal(0, cache.Count);

			await cache.GetAsync(tile);
			Assert.True(cache.TryPeek(tile, out var mesh));
			Assert.Equal(6, mesh.FillIndices.Length);
		}

		[Fact]
		public async Task ManyRequestsForOneTileLoadItOnce()
		{
			var tile = new TileCoord(2, 1, 1);
			using var archive = await Archive(tile);
			var cache = Cache(archive);
			var loads = 0;
			cache.TileLoaded += (_, _) => Interlocked.Increment(ref loads);

			var meshes = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => cache.GetAsync(tile)));

			Assert.Equal(1, loads);
			Assert.All(meshes, m => Assert.Same(meshes[0], m));
		}

		[Fact]
		public async Task AMissingTileIsAnEmptyMesh()
		{
			using var archive = await Archive(new TileCoord(2, 1, 1));
			var cache = Cache(archive);

			var mesh = await cache.GetAsync(new TileCoord(5, 0, 0));

			Assert.True(mesh.IsEmpty);
		}

		[Fact]
		public async Task ACorruptTileIsReportedAndCachedAsEmpty()
		{
			var builder = new PmtilesArchiveBuilder();
			builder.AddTile(1, 0, 0, [0xFF, 0xFF, 0xFF]);
			using var archive = await PmtilesArchive.OpenAsync(new MemoryRangeSource(builder.Build()));
			var cache = Cache(archive);
			TileLoadFailedEventArgs? failure = null;
			cache.TileFailed += (_, e) => failure = e;

			var mesh = await cache.GetAsync(new TileCoord(1, 0, 0));

			Assert.True(mesh.IsEmpty);
			Assert.NotNull(failure);
			Assert.IsType<InvalidDataException>(failure!.Exception);
		}

		[Fact]
		public async Task TheLeastRecentlyUsedMeshIsDroppedWhenFull()
		{
			var a = new TileCoord(1, 0, 0);
			var b = new TileCoord(1, 1, 0);
			var c = new TileCoord(1, 0, 1);
			using var archive = await Archive(a, b, c);
			var cache = Cache(archive, capacity: 2);

			await cache.GetAsync(a);
			await cache.GetAsync(b);
			Assert.True(cache.TryGet(a, out _)); // a is now the most recently used
			await cache.GetAsync(c);              // so b goes

			Assert.Equal(2, cache.Count);
			Assert.True(cache.TryGet(a, out _));
			Assert.True(cache.TryGet(c, out _));
			Assert.False(cache.TryGet(b, out _));
		}
	}
}
