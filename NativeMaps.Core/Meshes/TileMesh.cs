using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using NativeMaps.Core.Tessellation;
using NativeMaps.Core.Tiles;

namespace NativeMaps.Core.Meshes
{
	/// <summary>
	/// Everything needed to draw one tile, ready to copy into GPU buffers: fill triangles, line triangles, the list of
	/// draws in style order, and the labels the tile could show. Coordinates are tile units, 0 to <see cref="Extent"/>
	/// across the tile.
	/// </summary>
	public sealed class TileMesh
	{
		/// <summary>Every mesh uses this extent; tile layers with another extent are rescaled while building.</summary>
		public const uint Extent = 4096;

		internal TileMesh(TileCoord tile, Vector2[] fillVertices, uint[] fillIndices, LineVertex[] lineVertices, uint[] lineIndices, TileMeshDraw[] draws, TileLabel[] labels)
		{
			Tile = tile;
			FillVertices = fillVertices;
			FillIndices = fillIndices;
			LineVertices = lineVertices;
			LineIndices = lineIndices;
			Draws = draws;
			Labels = labels;
		}

		public TileCoord Tile { get; }

		public ReadOnlyMemory<Vector2> FillVertices { get; }

		public ReadOnlyMemory<uint> FillIndices { get; }

		public ReadOnlyMemory<LineVertex> LineVertices { get; }

		public ReadOnlyMemory<uint> LineIndices { get; }

		public IReadOnlyList<TileMeshDraw> Draws { get; }

		/// <summary>The labels the tile could show, for its symbol style layers. Placement each frame picks which to draw.</summary>
		public IReadOnlyList<TileLabel> Labels { get; }

		public bool IsEmpty => Draws.Count == 0 && Labels.Count == 0;

		/// <summary>Roughly how much memory the mesh holds, for sizing caches.</summary>
		public long ByteSize =>
			(long)FillVertices.Length * Unsafe.SizeOf<Vector2>() + (long)LineVertices.Length * Unsafe.SizeOf<LineVertex>() +
			((long)FillIndices.Length + LineIndices.Length) * sizeof(uint) + Labels.Count * 64L;

		/// <summary>A mesh with nothing to draw: the archive has no such tile, or none of its features are styled.</summary>
		public static TileMesh Empty(TileCoord tile) => new(tile, [], [], [], [], [], []);
	}
}
