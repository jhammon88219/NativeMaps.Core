using System.Numerics;
using System.Text.Json;
using NativeMaps.Core.Meshes;
using NativeMaps.Core.Mvt;
using NativeMaps.Core.Pmtiles;
using NativeMaps.Core.Styles;
using NativeMaps.Core.Tessellation;
using NativeMaps.Core.Tiles;

namespace NativeMaps.Tests.RealData
{
	/// <summary>
	/// A test that runs only when the environment variable <see cref="Variable"/> names a real Protomaps basemap
	/// .pmtiles file, and is reported as skipped otherwise. Real files catch spec misreadings that the synthetic
	/// fixtures cannot, because the fixtures and the reader were written by the same hand.
	/// </summary>
	public sealed class RealDataFactAttribute : FactAttribute
	{
		public const string Variable = "NATIVEMAPS_TEST_PMTILES";

		public RealDataFactAttribute()
		{
			if (ArchivePath is null)
				Skip = $"Set {Variable} to a Protomaps basemap .pmtiles file to run the real-data tests.";
		}

		public static string? ArchivePath
		{
			get
			{
				var path = Environment.GetEnvironmentVariable(Variable);
				return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
			}
		}
	}

	public class ProtomapsExtractTests
	{
		// Layer names of the Protomaps basemap schema; low-zoom tiles always have at least the first two.
		private static readonly string[] ProtomapsLayers = ["earth", "water", "landcover", "landuse", "roads", "boundaries", "places", "pois", "buildings", "transit"];

		[RealDataFact]
		public async Task HeaderAndMetadataDescribeAProtomapsVectorBasemap()
		{
			using var archive = await PmtilesArchive.OpenFileAsync(RealDataFactAttribute.ArchivePath!);

			Assert.Equal(PmtilesTileType.Mvt, archive.Header.TileType);
			Assert.True(archive.Header.MinZoom <= archive.Header.MaxZoom);
			Assert.True(archive.Header.MinLongitude < archive.Header.MaxLongitude);
			Assert.True(archive.Header.MinLatitude < archive.Header.MaxLatitude);

			using var metadata = JsonDocument.Parse(await archive.ReadMetadataAsync());
			Assert.True(metadata.RootElement.TryGetProperty("vector_layers", out var layers));
			var names = layers.EnumerateArray().Select(l => l.GetProperty("id").GetString()).ToArray();
			Assert.Contains("earth", names);
			Assert.Contains("water", names);
		}

		[RealDataFact]
		public async Task TilesAlongTheCenterDecodeCompletely()
		{
			using var archive = await PmtilesArchive.OpenFileAsync(RealDataFactAttribute.ArchivePath!);
			var header = archive.Header;
			var buffer = new MvtGeometryBuffer();
			var decodedTiles = 0;

			// One tile per zoom, all containing the archive's center point, from its shallowest zoom to its deepest.
			for (int z = header.MinZoom; z <= header.MaxZoom; z++)
			{
				var tile = TileAt(header.CenterLongitude, header.CenterLatitude, z);
				var bytes = await archive.GetTileAsync(tile);
				if (bytes is null)
					continue;

				var mvt = MvtTile.Parse(bytes);
				Assert.All(mvt.Layers, layer => Assert.Contains(layer.Name, ProtomapsLayers));
				foreach (var layer in mvt.Layers)
				{
					var extent = (int)layer.Extent;
					foreach (var feature in layer.Features)
					{
						foreach (var _ in feature.Properties)
						{
						}
						feature.DecodeGeometry(buffer);
						foreach (var point in buffer.Points)
						{
							// Shapes may spill a buffer past the tile edge, but never far.
							Assert.InRange(point.X, -extent, extent * 2);
							Assert.InRange(point.Y, -extent, extent * 2);
						}
						if (feature.GeometryType == MvtGeometryType.Polygon && buffer.PartCount > 0)
							Assert.True(MvtGeometryBuffer.TwiceSignedArea(buffer.GetPart(0)) > 0, $"{tile} {layer.Name}: a polygon's first ring must be an outer ring.");
					}
				}
				decodedTiles++;
			}

			Assert.True(decodedTiles > 0, "The archive had no tiles at its own center point.");
		}

		[RealDataFact]
		public async Task CenterTilesBuildMeshesWhosePolygonsAreFullyCovered()
		{
			using var archive = await PmtilesArchive.OpenFileAsync(RealDataFactAttribute.ArchivePath!);
			var header = archive.Header;
			var builder = new TileMeshBuilder(ProtomapsStarterStyle.Light, ProtomapsStarterStyle.SourceName);
			var geometry = new MvtGeometryBuffer();
			int polygons = 0, mismatches = 0, meshesWithDraws = 0;

			for (int z = header.MinZoom; z <= header.MaxZoom; z++)
			{
				var tile = TileAt(header.CenterLongitude, header.CenterLatitude, z);
				var bytes = await archive.GetTileAsync(tile);
				if (bytes is null)
					continue;
				var mvt = MvtTile.Parse(bytes);

				var mesh = builder.Build(tile, mvt);
				if (!mesh.IsEmpty)
					meshesWithDraws++;
				Assert.All(mesh.FillIndices.ToArray(), i => Assert.True(i < mesh.FillVertices.Length));
				Assert.All(mesh.LineIndices.ToArray(), i => Assert.True(i < mesh.LineVertices.Length));

				// For every water and earth polygon: the triangles' area must equal outer ring minus holes.
				foreach (var layerName in new[] { "earth", "water" })
				{
					var layer = mvt.GetLayer(layerName);
					if (layer == null)
						continue;
					foreach (var feature in layer.Features)
					{
						if (feature.GeometryType != MvtGeometryType.Polygon)
							continue;
						feature.DecodeGeometry(geometry);
						foreach (var (points, holes) in GroupPolygons(geometry))
						{
							polygons++;
							var indices = new List<uint>();
							PolygonTriangulator.Triangulate(points, holes, indices);
							var expected = Math.Abs(TwiceArea(points, 0, holes.Length > 0 ? holes[0] : points.Length));
							for (var h = 0; h < holes.Length; h++)
								expected -= Math.Abs(TwiceArea(points, holes[h], h + 1 < holes.Length ? holes[h + 1] : points.Length));
							double actual = 0;
							for (var i = 0; i < indices.Count; i += 3)
								actual += Math.Abs(TwiceArea([points[(int)indices[i]], points[(int)indices[i + 1]], points[(int)indices[i + 2]]], 0, 3));
							if (Math.Abs(actual - expected) > Math.Max(2, expected * 1e-6))
								mismatches++;
						}
					}
				}
			}

			Assert.True(meshesWithDraws > 0, "No center tile produced anything to draw.");
			Assert.True(polygons > 0);
			// Real map data has the odd self-touching polygon that no triangulation covers exactly; allow very few.
			Assert.True(mismatches <= polygons / 200, $"{mismatches} of {polygons} polygons were not covered exactly.");
		}

		[RealDataFact]
		public async Task CenterTilesCarryPlaceLabels()
		{
			using var archive = await PmtilesArchive.OpenFileAsync(RealDataFactAttribute.ArchivePath!);
			var header = archive.Header;
			var builder = new TileMeshBuilder(ProtomapsStarterStyle.Light, ProtomapsStarterStyle.SourceName);
			var labels = new List<string>();

			for (var z = Math.Max(4, (int)header.MinZoom); z <= Math.Min(10, (int)header.MaxZoom); z++)
			{
				var tile = TileAt(header.CenterLongitude, header.CenterLatitude, z);
				var bytes = await archive.GetTileAsync(tile);
				if (bytes is null)
					continue;
				var mesh = builder.Build(tile, MvtTile.Parse(bytes));
				foreach (var label in mesh.Labels)
				{
					Assert.False(string.IsNullOrWhiteSpace(label.Text));
					var layer = ProtomapsStarterStyle.Light.Layers[label.StyleLayerIndex];
					Assert.IsType<NativeMaps.Core.Styles.StyleLayers.SymbolStyleLayer>(layer);
					labels.Add(label.Text);
				}
			}

			Assert.NotEmpty(labels);
		}

		private static IEnumerable<(Vector2[] Points, int[] Holes)> GroupPolygons(MvtGeometryBuffer geometry)
		{
			var points = new List<Vector2>();
			var holes = new List<int>();
			for (var part = 0; part < geometry.PartCount; part++)
			{
				var ring = geometry.GetPart(part);
				var area = MvtGeometryBuffer.TwiceSignedArea(ring);
				if (area == 0 || ring.Length < 3)
					continue;
				if (area > 0 && points.Count > 0)
				{
					yield return (points.ToArray(), holes.ToArray());
					points.Clear();
					holes.Clear();
				}
				else if (area < 0)
				{
					if (points.Count == 0)
						continue;
					holes.Add(points.Count);
				}
				foreach (var p in geometry.GetPart(part))
					points.Add(new Vector2(p.X, p.Y));
			}
			if (points.Count > 0)
				yield return (points.ToArray(), holes.ToArray());
		}

		private static double TwiceArea(ReadOnlySpan<Vector2> points, int start, int end)
		{
			double sum = 0;
			for (int i = start, j = end - 1; i < end; j = i++)
				sum += (double)points[j].X * points[i].Y - (double)points[i].X * points[j].Y;
			return sum;
		}

		// Web Mercator: longitude maps linearly to x; latitude goes through the Mercator projection to y.
		private static TileCoord TileAt(double longitude, double latitude, int z)
		{
			var n = 1 << z;
			var x = (int)Math.Floor((longitude + 180.0) / 360.0 * n);
			var latitudeRadians = latitude * Math.PI / 180.0;
			var y = (int)Math.Floor((1.0 - Math.Log(Math.Tan(latitudeRadians) + 1.0 / Math.Cos(latitudeRadians)) / Math.PI) / 2.0 * n);
			return new TileCoord(z, Math.Clamp(x, 0, n - 1), Math.Clamp(y, 0, n - 1));
		}
	}
}
