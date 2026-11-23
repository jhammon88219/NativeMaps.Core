using System.Numerics;
using System.Reflection;
using NativeMaps.Core.Cameras;
using NativeMaps.Core.Meshes;
using NativeMaps.Core.Styles;
using NativeMaps.Core.Styles.StyleLayers;
using NativeMaps.Core.Tiles;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace NativeMaps.WinUI.Rendering
{
	/// <summary>
	/// Draws the map with Direct3D 11 into a swap chain that a XAML SwapChainPanel shows.
	/// </summary>
	/// <remarks>
	/// Each frame: clear to the background colour, then for every style layer in order, draw that layer's part of every
	/// visible tile. Going layer by layer (not tile by tile) keeps a road in one tile above the water in the next.
	/// Each tile is clipped to its own square with a scissor rectangle, because tiles carry a little geometry past
	/// their edges, and overlapping see-through fills would otherwise show darker seams.
	/// Edges are smoothed with 4x multisampling: the frame is drawn into a multisampled texture and then "resolved"
	/// (averaged) into the swap chain, because flip-model swap chains cannot be multisampled themselves.
	/// Everything here must run on one thread, the UI thread.
	/// </remarks>
	internal sealed class MapRenderer : IDisposable
	{
		private const Format BackBufferFormat = Format.B8G8R8A8_UNorm;
		private const int MaxGpuTiles = 384;

		private readonly ID3D11Device _device;
		private readonly ID3D11DeviceContext _context;
		private readonly ID3D11VertexShader _fillShader;
		private readonly ID3D11VertexShader _lineShader;
		private readonly ID3D11PixelShader _colorShader;
		private readonly ID3D11InputLayout _fillLayout;
		private readonly ID3D11InputLayout _lineLayout;
		private readonly ID3D11Buffer _constants;
		private readonly ID3D11BlendState _blend;
		private readonly ID3D11RasterizerState _rasterizer;
		private readonly int _sampleCount;
		private readonly Dictionary<TileCoord, GpuTile> _gpuTiles = new();
		private readonly List<(VisibleTile Visible, GpuTile Gpu)> _frameTiles = new();

		private IDXGISwapChain1? _swapChain;
		private ID3D11Texture2D? _target;
		private ID3D11RenderTargetView? _targetView;
		private int _pixelWidth;
		private int _pixelHeight;
		private long _frame;

		public MapRenderer()
		{
			(_device, _context) = CreateDevice();

			var source = ReadShaderSource();
			var fillCode = Compiler.Compile(source, "FillVS", "Map.hlsl", "vs_5_0");
			var lineCode = Compiler.Compile(source, "LineVS", "Map.hlsl", "vs_5_0");
			var colorCode = Compiler.Compile(source, "ColorPS", "Map.hlsl", "ps_5_0");
			_fillShader = _device.CreateVertexShader(fillCode.Span);
			_lineShader = _device.CreateVertexShader(lineCode.Span);
			_colorShader = _device.CreatePixelShader(colorCode.Span);

			_fillLayout = _device.CreateInputLayout(
				[new InputElementDescription("POSITION", 0, Format.R32G32_Float, 0, 0)],
				fillCode.Span);
			_lineLayout = _device.CreateInputLayout(
				[
					new InputElementDescription("POSITION", 0, Format.R32G32_Float, 0, 0),
					new InputElementDescription("EXTRUSION", 0, Format.R32G32_Float, 8, 0),
				],
				lineCode.Span);

			_constants = _device.CreateBuffer(new BufferDescription(
				(uint)System.Runtime.CompilerServices.Unsafe.SizeOf<DrawConstants>(), BindFlags.ConstantBuffer));

			// Premultiplied alpha: the pixel shader outputs colour already multiplied by alpha.
			var blend = new BlendDescription(Blend.One, Blend.InverseSourceAlpha);
			_blend = _device.CreateBlendState(blend);

			_rasterizer = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid)
			{
				ScissorEnable = true,
				MultisampleEnable = true,
			});

			_sampleCount = _device.CheckMultisampleQualityLevels(BackBufferFormat, 4) > 0 ? 4 : 1;
		}

		/// <summary>The swap chain to hand to the SwapChainPanel. Created on the first call.</summary>
		public IDXGISwapChain1 GetSwapChain(int pixelWidth, int pixelHeight)
		{
			if (_swapChain != null)
				return _swapChain;

			_pixelWidth = Math.Max(1, pixelWidth);
			_pixelHeight = Math.Max(1, pixelHeight);
			using var dxgiDevice = _device.QueryInterface<IDXGIDevice>();
			using var adapter = dxgiDevice.GetAdapter();
			using var factory = adapter.GetParent<IDXGIFactory2>();
			var description = new SwapChainDescription1
			{
				Width = (uint)_pixelWidth,
				Height = (uint)_pixelHeight,
				Format = BackBufferFormat,
				BufferCount = 2,
				BufferUsage = Usage.RenderTargetOutput,
				SampleDescription = new SampleDescription(1, 0),
				Scaling = Scaling.Stretch,
				SwapEffect = SwapEffect.FlipSequential,
				AlphaMode = AlphaMode.Ignore,
			};
			_swapChain = factory.CreateSwapChainForComposition(_device, description);
			CreateTarget();
			return _swapChain;
		}

		/// <summary>
		/// Matches the swap chain to the panel: <paramref name="pixelWidth"/> by <paramref name="pixelHeight"/> physical pixels,
		/// shown at 1 / <paramref name="scaleX"/> so it lines up with the panel's device-independent size on high-DPI screens.
		/// </summary>
		public void Resize(int pixelWidth, int pixelHeight, float scaleX, float scaleY)
		{
			if (_swapChain == null)
				return;
			pixelWidth = Math.Max(1, pixelWidth);
			pixelHeight = Math.Max(1, pixelHeight);
			if (pixelWidth != _pixelWidth || pixelHeight != _pixelHeight)
			{
				_targetView?.Dispose();
				_target?.Dispose();
				_context.ClearState();
				_context.Flush();
				_swapChain.ResizeBuffers(2, (uint)pixelWidth, (uint)pixelHeight, BackBufferFormat, SwapChainFlags.None).CheckError();
				_pixelWidth = pixelWidth;
				_pixelHeight = pixelHeight;
				CreateTarget();
			}
			using var swapChain2 = _swapChain.QueryInterface<IDXGISwapChain2>();
			swapChain2.MatrixTransform = Matrix3x2.CreateScale(1f / scaleX, 1f / scaleY);
		}

		/// <summary>Draws one frame. Returns false if the GPU was lost (driver update, sleep) and the renderer must be recreated.</summary>
		public bool Render(MapCamera camera, MapStyle style, TileMeshCache? tiles, int sourceMinZoom, int sourceMaxZoom)
		{
			if (_swapChain == null || _targetView == null || _target == null)
				return true;
			_frame++;

			var zoom = camera.Zoom;
			_context.OMSetRenderTargets(_targetView);
			_context.ClearRenderTargetView(_targetView, BackgroundColor(style, zoom));

			if (tiles != null)
			{
				CollectTiles(camera, tiles, sourceMinZoom, sourceMaxZoom);
				DrawLayers(camera, style);
				TrimGpuTiles();
			}

			using (var backBuffer = _swapChain.GetBuffer<ID3D11Texture2D>(0))
			{
				if (_sampleCount > 1)
					_context.ResolveSubresource(backBuffer, 0, _target, 0, BackBufferFormat);
				else
					_context.CopyResource(backBuffer, _target);
			}

			var result = _swapChain.Present(1, PresentFlags.None);
			return result.Success;
		}

		public void Dispose()
		{
			foreach (var tile in _gpuTiles.Values)
				tile.Dispose();
			_gpuTiles.Clear();
			_targetView?.Dispose();
			_target?.Dispose();
			_swapChain?.Dispose();
			_rasterizer.Dispose();
			_blend.Dispose();
			_constants.Dispose();
			_lineLayout.Dispose();
			_fillLayout.Dispose();
			_colorShader.Dispose();
			_lineShader.Dispose();
			_fillShader.Dispose();
			_context.ClearState();
			_context.Flush();
			_context.Dispose();
			_device.Dispose();
		}

		private static (ID3D11Device, ID3D11DeviceContext) CreateDevice()
		{
			FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0];
			// BGRA support lets the device share surfaces with the Windows compositor. If no GPU driver can be used,
			// WARP (Microsoft's software rasterizer) still draws the map, slowly.
			foreach (var driver in new[] { DriverType.Hardware, DriverType.Warp })
			{
				var result = D3D11.D3D11CreateDevice(null, driver, DeviceCreationFlags.BgraSupport, levels, out var device, out _, out var context);
				if (result.Success && device != null && context != null)
					return (device, context);
			}
			throw new InvalidOperationException("Direct3D 11 is not available on this computer.");
		}

		private static string ReadShaderSource()
		{
			const string name = "NativeMaps.WinUI.Rendering.Shaders.Map.hlsl";
			using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
				?? throw new InvalidOperationException($"The shader resource {name} is missing from the assembly.");
			using var reader = new StreamReader(stream);
			return reader.ReadToEnd();
		}

		private void CreateTarget()
		{
			_target = _device.CreateTexture2D(new Texture2DDescription(
				BackBufferFormat, (uint)_pixelWidth, (uint)_pixelHeight, 1, 1, BindFlags.RenderTarget,
				ResourceUsage.Default, CpuAccessFlags.None, (uint)_sampleCount, 0));
			_targetView = _device.CreateRenderTargetView(_target);
		}

		private static Color4 BackgroundColor(MapStyle style, double zoom)
		{
			foreach (var layer in style.Layers)
			{
				if (layer is BackgroundStyleLayer background && background.IsVisibleAt(zoom))
				{
					var c = background.Color;
					return new Color4(c.R, c.G, c.B, 1);
				}
			}
			return new Color4(0.9f, 0.9f, 0.9f, 1);
		}

		// Finds the visible tiles that are ready, uploading any new meshes. Asking the cache also starts loading the rest.
		private void CollectTiles(MapCamera camera, TileMeshCache tiles, int sourceMinZoom, int sourceMaxZoom)
		{
			_frameTiles.Clear();
			var tileZoom = camera.GetTileZoom(sourceMinZoom, sourceMaxZoom);
			foreach (var visible in camera.GetVisibleTiles(tileZoom))
			{
				if (!tiles.TryGet(visible.Tile, out var mesh) || mesh.IsEmpty)
					continue;
				if (!_gpuTiles.TryGetValue(visible.Tile, out var gpu) || !ReferenceEquals(gpu.Mesh, mesh))
				{
					gpu?.Dispose();
					gpu = new GpuTile(_device, mesh);
					_gpuTiles[visible.Tile] = gpu;
				}
				gpu.LastUsedFrame = _frame;
				_frameTiles.Add((visible, gpu));
			}
		}

		private void DrawLayers(MapCamera camera, MapStyle style)
		{
			_context.RSSetViewport(new Viewport(_pixelWidth, _pixelHeight));
			_context.RSSetState(_rasterizer);
			_context.OMSetBlendState(_blend);
			_context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
			_context.VSSetConstantBuffer(0, _constants);
			_context.PSSetConstantBuffer(0, _constants);
			_context.PSSetShader(_colorShader);

			var pixelScaleX = _pixelWidth / camera.ViewportWidth;
			var pixelScaleY = _pixelHeight / camera.ViewportHeight;
			var zoom = camera.Zoom;
			var constants = new DrawConstants
			{
				PixelToClip = new Vector2((float)(2 / camera.ViewportWidth), (float)(-2 / camera.ViewportHeight)),
			};

			for (var styleIndex = 0; styleIndex < style.Layers.Count; styleIndex++)
			{
				var layer = style.Layers[styleIndex];
				if (!layer.IsVisibleAt(zoom))
					continue;

				TileMeshDrawKind kind;
				switch (layer)
				{
					case FillStyleLayer fill:
						kind = TileMeshDrawKind.Fill;
						constants.Color = ToVector(fill.Color, fill.Opacity.Evaluate(zoom));
						constants.HalfWidth = 0;
						_context.VSSetShader(_fillShader);
						_context.IASetInputLayout(_fillLayout);
						break;
					case LineStyleLayer line:
						kind = TileMeshDrawKind.Line;
						constants.Color = ToVector(line.Color, line.Opacity.Evaluate(zoom));
						constants.HalfWidth = (float)(line.Width.Evaluate(zoom) / 2);
						_context.VSSetShader(_lineShader);
						_context.IASetInputLayout(_lineLayout);
						break;
					default:
						continue;
				}
				if (constants.Color.W <= 0 || (kind == TileMeshDrawKind.Line && constants.HalfWidth <= 0))
					continue;

				foreach (var (visible, gpu) in _frameTiles)
				{
					if (!TryFindDraw(gpu.Mesh, styleIndex, out var draw))
						continue;

					var (scale, offsetX, offsetY) = camera.GetTileToScreen(visible, TileMesh.Extent);
					var size = scale * TileMesh.Extent;
					var left = (int)Math.Floor(offsetX * pixelScaleX);
					var top = (int)Math.Floor(offsetY * pixelScaleY);
					var right = (int)Math.Ceiling((offsetX + size) * pixelScaleX);
					var bottom = (int)Math.Ceiling((offsetY + size) * pixelScaleY);
					_context.RSSetScissorRect(Math.Max(0, left), Math.Max(0, top),
						Math.Max(0, Math.Min(_pixelWidth, right) - Math.Max(0, left)),
						Math.Max(0, Math.Min(_pixelHeight, bottom) - Math.Max(0, top)));

					constants.TileToClip = camera.GetTileToClip(visible, TileMesh.Extent);
					_context.UpdateSubresource(constants, _constants);

					if (kind == TileMeshDrawKind.Fill)
					{
						_context.IASetVertexBuffer(0, gpu.FillVertices!, (uint)System.Runtime.CompilerServices.Unsafe.SizeOf<Vector2>());
						_context.IASetIndexBuffer(gpu.FillIndices!, Format.R32_UInt, 0);
					}
					else
					{
						_context.IASetVertexBuffer(0, gpu.LineVertices!, (uint)GpuTile.LineVertexStride);
						_context.IASetIndexBuffer(gpu.LineIndices!, Format.R32_UInt, 0);
					}
					_context.DrawIndexed((uint)draw.IndexCount, (uint)draw.IndexStart, 0);
				}
			}
		}

		private static bool TryFindDraw(TileMesh mesh, int styleIndex, out TileMeshDraw draw)
		{
			foreach (var candidate in mesh.Draws)
			{
				if (candidate.StyleLayerIndex == styleIndex)
				{
					draw = candidate;
					return true;
				}
			}
			draw = default;
			return false;
		}

		private static Vector4 ToVector(ColorRgba color, double opacity) =>
			new(color.R, color.G, color.B, (float)(color.A * Math.Clamp(opacity, 0, 1)));

		// Releases the GPU buffers of the tiles drawn least recently once there are too many.
		private void TrimGpuTiles()
		{
			if (_gpuTiles.Count <= MaxGpuTiles)
				return;
			foreach (var (tile, gpu) in _gpuTiles.OrderBy(pair => pair.Value.LastUsedFrame).Take(_gpuTiles.Count - MaxGpuTiles).ToList())
			{
				if (gpu.LastUsedFrame == _frame)
					break;
				gpu.Dispose();
				_gpuTiles.Remove(tile);
			}
		}
	}
}
