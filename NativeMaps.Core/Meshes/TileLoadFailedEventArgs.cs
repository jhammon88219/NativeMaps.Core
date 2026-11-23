using System;
using NativeMaps.Core.Tiles;

namespace NativeMaps.Core.Meshes
{
	/// <summary>Which tile <see cref="TileMeshCache"/> could not load, and why.</summary>
	public sealed class TileLoadFailedEventArgs(TileCoord tile, Exception exception) : EventArgs
	{
		public TileCoord Tile { get; } = tile;

		public Exception Exception { get; } = exception;
	}
}
