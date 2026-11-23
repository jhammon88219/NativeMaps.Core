using System.Runtime.InteropServices;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NativeMaps.Core.Cameras;
using NativeMaps.Core.Meshes;
using NativeMaps.Core.Pmtiles;
using NativeMaps.Core.Styles;
using NativeMaps.Core.Tiles;
using NativeMaps.WinUI.Rendering;
using Vortice.DXGI;
using ISwapChainPanelNative = Vortice.WinUI.ISwapChainPanelNative;

namespace NativeMaps.WinUI
{
	/// <summary>
	/// A vector map drawn with Direct3D from a local PMTiles archive. Drag to pan, scroll the mouse wheel to zoom
	/// toward the pointer. Call <see cref="OpenAsync"/> with a Protomaps basemap file to show it.
	/// </summary>
	/// <remarks>
	/// The map is drawn on demand: only when the view moves, resizes, or a tile finishes loading, never on a fixed
	/// timer, so an idle map costs no GPU time. A request to draw waits for the next screen refresh
	/// (CompositionTarget.Rendering), and many requests before then still draw once.
	/// </remarks>
	public sealed partial class MapView : UserControl
	{
		// One mouse-wheel notch (120 units) zooms by half a level.
		private const double ZoomPerWheelNotch = 0.5;

		private MapRenderer? _renderer;
		private PmtilesArchive? _archive;
		private TileMeshCache? _tiles;
		private bool _renderQueued;
		private Windows.Foundation.Point? _dragFrom;

		public MapView()
		{
			InitializeComponent();
		}

		/// <summary>Where the map looks. Change it, then call <see cref="Invalidate"/>.</summary>
		public MapCamera Camera { get; } = new();

		/// <summary>The look of the map. Takes effect for tiles loaded after it is set, so set it before <see cref="OpenAsync"/>.</summary>
		public MapStyle MapStyle { get; set; } = ProtomapsStarterStyle.Light;

		/// <summary>Raised when a tile cannot be read or decoded (it is left blank). Raised on a background thread.</summary>
		public event EventHandler<TileLoadFailedEventArgs>? TileFailed;

		/// <summary>Opens a PMTiles archive and moves the camera to the archive's own center and zoom.</summary>
		public async Task OpenAsync(string path)
		{
			var archive = await PmtilesArchive.OpenFileAsync(path);
			_archive?.Dispose();
			_archive = archive;

			_tiles = new TileMeshCache(archive, MapStyle);
			_tiles.TileLoaded += (_, _) => DispatcherQueue.TryEnqueue(Invalidate);
			_tiles.TileFailed += (_, e) => TileFailed?.Invoke(this, e);

			var header = archive.Header;
			Camera.Center = new GeoPoint(header.CenterLongitude, header.CenterLatitude);
			Camera.Zoom = header.CenterZoom;
			Invalidate();
		}

		/// <summary>Asks for the map to be drawn again at the next screen refresh.</summary>
		public void Invalidate()
		{
			if (_renderQueued)
				return;
			_renderQueued = true;
			CompositionTarget.Rendering += OnRendering;
		}

		private void OnRendering(object? sender, object e)
		{
			CompositionTarget.Rendering -= OnRendering;
			_renderQueued = false;
			if (_renderer == null)
				return;

			var header = _archive?.Header;
			var ok = _renderer.Render(Camera, MapStyle, _tiles, header?.MinZoom ?? 0, header?.MaxZoom ?? TileCoord.MaxZoom);
			if (!ok)
			{
				// The GPU was reset (driver update, sleep, docking). Start again with a fresh device.
				DestroyRenderer();
				CreateRenderer();
				Invalidate();
			}
		}

		private void OnLoaded(object sender, RoutedEventArgs e)
		{
			CreateRenderer();
			Invalidate();
		}

		private void OnUnloaded(object sender, RoutedEventArgs e)
		{
			if (_renderQueued)
			{
				CompositionTarget.Rendering -= OnRendering;
				_renderQueued = false;
			}
			DestroyRenderer();
		}

		private void CreateRenderer()
		{
			_renderer = new MapRenderer();
			var (width, height) = PixelSize();
			var swapChain = _renderer.GetSwapChain(width, height);
			_renderer.Resize(width, height, MapSwapChainPanel.CompositionScaleX, MapSwapChainPanel.CompositionScaleY);
			SetPanelSwapChain(swapChain);
			UpdateViewport();
		}

		private void DestroyRenderer()
		{
			if (_renderer == null)
				return;
			SetPanelSwapChain(null);
			_renderer.Dispose();
			_renderer = null;
		}

		// Code, not XAML, by necessity: a swap chain can only be attached to a SwapChainPanel through its native COM
		// interface (ISwapChainPanelNative), which XAML has no way to reach.
		private void SetPanelSwapChain(IDXGISwapChain1? swapChain)
		{
			var unknown = WinRT.MarshalInspectable<SwapChainPanel>.FromManaged(MapSwapChainPanel);
			try
			{
				Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, typeof(ISwapChainPanelNative).GUID, out var nativePointer));
				using var native = new ISwapChainPanelNative(nativePointer);
				native.SetSwapChain(swapChain!).CheckError();
			}
			finally
			{
				Marshal.Release(unknown);
			}
		}

		private void OnPanelSizeChanged(object sender, SizeChangedEventArgs e) => ResizeToPanel();

		private void OnPanelCompositionScaleChanged(SwapChainPanel sender, object args) => ResizeToPanel();

		private void ResizeToPanel()
		{
			UpdateViewport();
			if (_renderer != null)
			{
				var (width, height) = PixelSize();
				_renderer.Resize(width, height, MapSwapChainPanel.CompositionScaleX, MapSwapChainPanel.CompositionScaleY);
			}
			Invalidate();
		}

		private void UpdateViewport()
		{
			var width = MapSwapChainPanel.ActualWidth;
			var height = MapSwapChainPanel.ActualHeight;
			if (width > 0 && height > 0)
				Camera.SetViewport(width, height);
		}

		// The panel's size in physical pixels: its device-independent size times the display scale (1.5 at 150%).
		private (int Width, int Height) PixelSize() =>
			((int)Math.Ceiling(MapSwapChainPanel.ActualWidth * MapSwapChainPanel.CompositionScaleX),
			 (int)Math.Ceiling(MapSwapChainPanel.ActualHeight * MapSwapChainPanel.CompositionScaleY));

		private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
		{
			if (!e.GetCurrentPoint(MapSwapChainPanel).Properties.IsLeftButtonPressed && e.Pointer.PointerDeviceType == PointerDeviceType.Mouse)
				return;
			if (MapSwapChainPanel.CapturePointer(e.Pointer))
			{
				_dragFrom = e.GetCurrentPoint(MapSwapChainPanel).Position;
				e.Handled = true;
			}
		}

		private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
		{
			if (_dragFrom is not { } from)
				return;
			var to = e.GetCurrentPoint(MapSwapChainPanel).Position;
			Camera.PanBy(to.X - from.X, to.Y - from.Y);
			_dragFrom = to;
			Invalidate();
			e.Handled = true;
		}

		private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
		{
			if (_dragFrom == null)
				return;
			_dragFrom = null;
			MapSwapChainPanel.ReleasePointerCapture(e.Pointer);
			e.Handled = true;
		}

		private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
		{
			var point = e.GetCurrentPoint(MapSwapChainPanel);
			var notches = point.Properties.MouseWheelDelta / 120.0;
			Camera.ZoomAround(point.Position.X, point.Position.Y, notches * ZoomPerWheelNotch);
			Invalidate();
			e.Handled = true;
		}
	}
}
