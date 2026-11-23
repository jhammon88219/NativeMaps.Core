using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using NativeMaps.Core.Mvt;
using NativeMaps.Core.Sources;
using NativeMaps.Core.Styles;
using NativeMaps.Core.Tiles;

namespace NativeMaps.Core.Meshes
{
	/// <summary>
	/// Loads one source's tiles, builds their meshes for a style in the background and keeps the most recently used ones.
	/// </summary>
	/// <remarks>
	/// A renderer asks <see cref="TryGet"/> for each visible tile every frame. A miss starts a load (only one per tile,
	/// however often it is asked) and returns false; when the mesh is ready <see cref="TileLoaded"/> fires so the view can
	/// draw again. A tile the source does not have, or one that fails to decode, is stored as an empty mesh so it is not
	/// fetched again and again; failures also raise <see cref="TileFailed"/>. A cache serves one style: when the style
	/// changes, make a new cache.
	/// </remarks>
	public sealed class TileMeshCache
	{
		private readonly ITileSource _source;
		private readonly MapStyle _style;
		private readonly int _capacity;
		private readonly Lock _gate = new();
		private readonly Dictionary<TileCoord, LinkedListNode<TileMesh>> _meshes = new();
		private readonly LinkedList<TileMesh> _newestFirst = new();
		private readonly Dictionary<TileCoord, Task<TileMesh>> _loading = new();

		/// <param name="source">Where the tiles come from.</param>
		/// <param name="sourceName">The name the style's layers use for this source.</param>
		/// <param name="style">The style to build meshes for.</param>
		/// <param name="capacity">How many meshes to keep.</param>
		public TileMeshCache(ITileSource source, string sourceName, MapStyle style, int capacity = 256)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(sourceName);
			ArgumentNullException.ThrowIfNull(style);
			if (capacity < 1)
				throw new ArgumentOutOfRangeException(nameof(capacity));
			_source = source;
			SourceName = sourceName;
			_style = style;
			_capacity = capacity;
		}

		public ITileSource Source => _source;

		public string SourceName { get; }

		/// <summary>A tile's mesh is ready. Raised on a background thread.</summary>
		public event EventHandler<TileCoord>? TileLoaded;

		/// <summary>A tile could not be read or decoded; it is cached as empty. Raised on a background thread.</summary>
		public event EventHandler<TileLoadFailedEventArgs>? TileFailed;

		public MapStyle Style => _style;

		public int Count
		{
			get
			{
				lock (_gate)
					return _meshes.Count;
			}
		}

		/// <summary>The mesh if it is ready; otherwise starts loading it (once) and returns false.</summary>
		public bool TryGet(TileCoord tile, [NotNullWhen(true)] out TileMesh? mesh)
		{
			lock (_gate)
			{
				if (TryGetCached(tile, out mesh))
					return true;
				StartLoad(tile);
				return false;
			}
		}

		/// <summary>
		/// The mesh only if it is already loaded; never starts a load. Used to find a parent or child tile to show in
		/// place of one still loading, without fetching tiles nobody asked for.
		/// </summary>
		public bool TryPeek(TileCoord tile, [NotNullWhen(true)] out TileMesh? mesh)
		{
			lock (_gate)
				return TryGetCached(tile, out mesh);
		}

		/// <summary>The mesh, loading it if needed. A tile the archive lacks gives an empty mesh.</summary>
		public Task<TileMesh> GetAsync(TileCoord tile)
		{
			lock (_gate)
			{
				return TryGetCached(tile, out var mesh) ? Task.FromResult(mesh) : StartLoad(tile);
			}
		}

		// Call with the lock held.
		private bool TryGetCached(TileCoord tile, [NotNullWhen(true)] out TileMesh? mesh)
		{
			if (_meshes.TryGetValue(tile, out var node))
			{
				_newestFirst.Remove(node);
				_newestFirst.AddFirst(node);
				mesh = node.Value;
				return true;
			}
			mesh = null;
			return false;
		}

		// Call with the lock held.
		private Task<TileMesh> StartLoad(TileCoord tile)
		{
			if (_loading.TryGetValue(tile, out var running))
				return running;
			var task = Task.Run(() => LoadAsync(tile));
			_loading[tile] = task;
			return task;
		}

		private async Task<TileMesh> LoadAsync(TileCoord tile)
		{
			TileMesh mesh;
			Exception? failure = null;
			try
			{
				var bytes = await _source.GetTileAsync(tile).ConfigureAwait(false);
				mesh = bytes is null
					? TileMesh.Empty(tile)
					: new TileMeshBuilder(_style, SourceName).Build(tile, MvtTile.Parse(bytes));
			}
			catch (Exception exception)
			{
				failure = exception;
				mesh = TileMesh.Empty(tile);
			}

			lock (_gate)
			{
				_loading.Remove(tile);
				if (!_meshes.ContainsKey(tile))
				{
					_meshes[tile] = _newestFirst.AddFirst(mesh);
					while (_meshes.Count > _capacity)
					{
						var oldest = _newestFirst.Last!;
						_newestFirst.RemoveLast();
						_meshes.Remove(oldest.Value.Tile);
					}
				}
			}

			if (failure != null)
				TileFailed?.Invoke(this, new TileLoadFailedEventArgs(tile, failure));
			TileLoaded?.Invoke(this, tile);
			return mesh;
		}
	}
}
