using System.Text.Json;
using NativeMaps.Core.Mvt;
using NativeMaps.Core.Pmtiles;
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
