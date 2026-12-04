using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace TKCode.Arc;

/// <summary>
/// Zero-readback WebAssembly presenter for <see cref="Viewport3D"/>: renders the 3D scene into an off-screen
/// <see cref="OffscreenFramebuffer"/> directly on Avalonia.Browser's own WebGL 2 context (discovered via
/// <see cref="ISkiaSharpApiLeaseFeature"/>), then wraps its RGBA8 <c>GL_TEXTURE_2D</c> attachment in a
/// <see cref="GRBackendTexture"/> / <see cref="SKImage"/> and composites it straight on the GPU — completely
/// eliminating <c>glReadPixels</c>, <see cref="Avalonia.Media.Imaging.WriteableBitmap"/> copies, and Skia re-uploads.
/// Falls back seamlessly to <see cref="BitmapPresenter"/> whenever Avalonia is not running on a GPU WebGL 2 context.
/// </summary>
internal sealed unsafe class BrowserSkiaGlPresenter : ViewportPresenter
{
    private const int GlDrawFramebufferBinding = 0x8CA6;
    private const int GlReadFramebufferBinding = 0x8CAA;
    private const int GlViewport = 0x0BA2;
    private const int GlDrawFramebuffer = 0x8CA9;
    private const int GlReadFramebuffer = 0x8CA8;
    private const int GlTexture2D = 0x0DE1;
    private const int GlRenderbuffer = 0x8D41;
    private const uint GlTexture2DUint = 0x0DE1u;
    private const uint GlRgba8Uint = 0x8058u;

    private static readonly SKSamplingOptions s_linearSampling = new(SKFilterMode.Linear);

    private readonly Action<TimeSpan> _onFrame;
    private delegate* unmanaged[Stdcall]<int, int*, void> _getIntegerv;
    private delegate* unmanaged[Stdcall]<int, uint, void> _bindFramebuffer;
    private delegate* unmanaged[Stdcall]<int, int, int, int, void> _viewport;
    private delegate* unmanaged[Stdcall]<int, uint, void> _bindRenderbuffer;
    private delegate* unmanaged[Stdcall]<int, uint, void> _bindTexture;

    private GRContext? _grContext;
    private int _avContextHandle;
    private OffscreenFramebuffer? _framebuffer;
    private GRBackendTexture? _backendTexture;
    private SKImage? _skImage;
    private PixelSize _size;
    private int _frameGeneration;
    private bool _attached;
    private bool _initialized;
    private bool _requested;
    private bool _fallbackPosted;

    public BrowserSkiaGlPresenter(Viewport3D owner)
        : base(owner, Viewport3DPresentation.SharedContext)
    {
        _onFrame = OnAnimationFrame;
    }

    public override void Attach()
    {
        _attached = true;
        _initialized = false;
        _fallbackPosted = false;
        // Trigger an initial Avalonia paint so DrawOp.Render can lease Avalonia's WebGL 2 GRContext and initialize.
        Owner.InvalidateVisual();
    }

    public override void Detach()
    {
        _attached = false;
        _requested = false;
        var handle = _avContextHandle;
        var contextLost = handle == 0 || BrowserGraphics3DInterop.IsHandleLost(handle);
        if (_initialized)
        {
            if (contextLost)
            {
                DisposeResources(contextLost: true);
            }
            else
            {
                var previous = BrowserGraphics3DInterop.MakeCurrent(handle);
                try
                {
                    _grContext?.Flush();
                    DisposeResources(contextLost: false);
                    _grContext?.ResetContext();
                }
                finally
                {
                    BrowserGraphics3DInterop.Restore(previous);
                }
            }
        }
        else
        {
            DisposeSkiaWrappers();
        }

        _grContext = null;
        _avContextHandle = 0;
        _initialized = false;
    }

    public override void RequestFrame()
    {
        if (!_attached)
        {
            return;
        }

        if (!_initialized)
        {
            Owner.InvalidateVisual();
            return;
        }

        if (!_requested && TopLevel.GetTopLevel(Owner) is { } top)
        {
            _requested = true;
            top.RequestAnimationFrame(_onFrame);
        }
    }

    public override void Draw(DrawingContext context, Size size)
    {
        if (!_attached || _fallbackPosted || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        context.Custom(new DirectGlDrawOperation(this, new Rect(size), _frameGeneration));
    }

    public override void BeforeSceneDraw()
    {
        if (!_attached || !_initialized || _grContext is null || _avContextHandle == 0)
        {
            return;
        }

        // If FrameRendering rasterized a Skia RenderTargetBitmap on the shared WebGL 2 context, flush Skia and ensure
        // Avalonia's context stays current before Renderer.Render submits 3D GL commands.
        _ = BrowserGraphics3DInterop.MakeCurrent(_avContextHandle);
        _grContext.Flush();
    }

    private void OnAnimationFrame(TimeSpan time)
    {
        _requested = false;
        if (!_attached || !_initialized || _fallbackPosted || _framebuffer is null || _grContext is null || !Owner.IsEffectivelyVisible)
        {
            return;
        }

        var size = Owner.PixelSize;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        if (BrowserGraphics3DInterop.IsHandleLost(_avContextHandle))
        {
            Owner.ReplaceLostPresenter(this);
            return;
        }

        var previous = BrowserGraphics3DInterop.MakeCurrent(_avContextHandle);
        var prevDrawFbo = 0;
        var prevReadFbo = 0;
        var prevViewport = stackalloc int[4];
        try
        {
            // Flush any previous Avalonia Skia draw that sampled _skImage before overwriting _framebuffer's texture.
            _grContext.Flush();
            SaveHostBindings(out prevDrawFbo, out prevReadFbo, prevViewport);

            if (size != _size)
            {
                DisposeSkiaWrappers();
                _framebuffer.Resize(size.Width, size.Height);
                _size = size;
            }

            Owner.RenderFrame((int)_framebuffer.Id, size);

            RestoreHostBindings(prevDrawFbo, prevReadFbo, prevViewport);
            _grContext.ResetContext();

            if (_skImage is null)
            {
                var glInfo = new GRGlTextureInfo(GlTexture2DUint, _framebuffer.TextureId, GlRgba8Uint);
                _backendTexture = new GRBackendTexture(size.Width, size.Height, mipmapped: false, glInfo);
                _skImage = SKImage.FromTexture(_grContext, _backendTexture, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888, SKAlphaType.Premul);
                if (_skImage is null)
                {
                    TriggerFallback();
                    return;
                }
            }

            _frameGeneration++;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            RestoreHostBindings(prevDrawFbo, prevReadFbo, prevViewport);
            _grContext?.ResetContext();
            TriggerFallback();
            return;
        }
        finally
        {
            BrowserGraphics3DInterop.Restore(previous);
        }

        Owner.InvalidateVisual();
    }

    private void RenderInSkiaLease(ImmediateDrawingContext context, Rect bounds)
    {
        if (!_attached || _fallbackPosted)
        {
            return;
        }

        if (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature feature)
        {
            TriggerFallback();
            return;
        }

        using var lease = feature.Lease();
        var grContext = lease.GrContext;
        if (grContext is null)
        {
            // Avalonia is rendering in 2D software mode: fall back to the off-screen WebGL 2 bitmap presenter.
            TriggerFallback();
            return;
        }

        if (!_initialized)
        {
            if (!TryInitializeOnCurrentContext(grContext))
            {
                TriggerFallback();
                return;
            }

            // Kick off the first 3D frame on the next animation frame (cleanly outside ISkiaSharpApiLease).
            RequestFrame();
            return;
        }

        if (!ReferenceEquals(grContext, _grContext))
        {
            // Avalonia recreated its GRContext (e.g. WebGL context reset).
            Dispatcher.UIThread.Post(() => Owner.ReplaceLostPresenter(this));
            return;
        }

        if (_skImage is { } image)
        {
            var dest = new SKRect((float)bounds.X, (float)bounds.Y, (float)bounds.Right, (float)bounds.Bottom);
            var opacity = lease.CurrentOpacity;
            if (opacity < 1.0)
            {
                using var paint = new SKPaint
                {
                    Color = new SKColor(255, 255, 255, (byte)Math.Round(Math.Clamp(opacity, 0.0, 1.0) * 255.0)),
                };
                lease.SkCanvas.DrawImage(image, dest, s_linearSampling, paint);
            }
            else
            {
                lease.SkCanvas.DrawImage(image, dest, s_linearSampling, null);
            }
        }
    }

    private bool TryInitializeOnCurrentContext(GRContext grContext)
    {
        var handle = BrowserGraphics3DInterop.Current();
        if (handle == 0 || BrowserGraphics3DInterop.IsHandleLost(handle))
        {
            return false;
        }

        var getIntegerv = GetProcAddress("glGetIntegerv");
        var bindFramebuffer = GetProcAddress("glBindFramebuffer");
        var viewport = GetProcAddress("glViewport");
        var bindRenderbuffer = GetProcAddress("glBindRenderbuffer");
        var bindTexture = GetProcAddress("glBindTexture");
        if (getIntegerv == 0 || bindFramebuffer == 0 || viewport == 0 || bindRenderbuffer == 0 || bindTexture == 0)
        {
            return false;
        }

        _getIntegerv = (delegate* unmanaged[Stdcall]<int, int*, void>)getIntegerv;
        _bindFramebuffer = (delegate* unmanaged[Stdcall]<int, uint, void>)bindFramebuffer;
        _viewport = (delegate* unmanaged[Stdcall]<int, int, int, int, void>)viewport;
        _bindRenderbuffer = (delegate* unmanaged[Stdcall]<int, uint, void>)bindRenderbuffer;
        _bindTexture = (delegate* unmanaged[Stdcall]<int, uint, void>)bindTexture;

        var prevDrawFbo = 0;
        var prevReadFbo = 0;
        var prevViewport = stackalloc int[4];
        try
        {
            grContext.Flush();
            SaveHostBindings(out prevDrawFbo, out prevReadFbo, prevViewport);

            if (!Owner.InitRenderer(GetProcAddress))
            {
                RestoreHostBindings(prevDrawFbo, prevReadFbo, prevViewport);
                grContext.ResetContext();
                return false;
            }

            _framebuffer = new OffscreenFramebuffer(GetProcAddress);
            RestoreHostBindings(prevDrawFbo, prevReadFbo, prevViewport);
            grContext.ResetContext();

            _grContext = grContext;
            _avContextHandle = handle;
            _initialized = true;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            RestoreHostBindings(prevDrawFbo, prevReadFbo, prevViewport);
            grContext.ResetContext();
            DisposeResources(contextLost: false);
            return false;
        }
    }

    private void SaveHostBindings(out int drawFbo, out int readFbo, int* viewport)
    {
        var d = 0;
        var r = 0;
        _getIntegerv(GlDrawFramebufferBinding, &d);
        _getIntegerv(GlReadFramebufferBinding, &r);
        _getIntegerv(GlViewport, viewport);
        drawFbo = d;
        readFbo = r;
    }

    private void RestoreHostBindings(int drawFbo, int readFbo, int* viewport)
    {
        if (_bindFramebuffer is null)
        {
            return;
        }

        _bindTexture(GlTexture2D, 0);
        _bindRenderbuffer(GlRenderbuffer, 0);
        _bindFramebuffer(GlDrawFramebuffer, (uint)drawFbo);
        _bindFramebuffer(GlReadFramebuffer, (uint)readFbo);
        _viewport(viewport[0], viewport[1], viewport[2], viewport[3]);
    }

    private void TriggerFallback()
    {
        if (_fallbackPosted)
        {
            return;
        }

        _fallbackPosted = true;
        Dispatcher.UIThread.Post(() => Owner.FallbackToBitmapPresenter(this));
    }

    private void DisposeSkiaWrappers()
    {
        _skImage?.Dispose();
        _skImage = null;
        _backendTexture?.Dispose();
        _backendTexture = null;
    }

    private void DisposeResources(bool contextLost)
    {
        DisposeSkiaWrappers();
        Owner.DisposeRenderer(contextLost);
        if (!contextLost)
        {
            _framebuffer?.Dispose();
        }

        _framebuffer = null;
        _size = default;
    }

    private static nint GetProcAddress(string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* p = bytes)
        {
            return BrowserGraphics3DInterop.GetProcAddress(p);
        }
    }

    private sealed class DirectGlDrawOperation(BrowserSkiaGlPresenter presenter, Rect bounds, int frameGeneration) : ICustomDrawOperation
    {
        private readonly BrowserSkiaGlPresenter _presenter = presenter;
        private readonly int _frameGeneration = frameGeneration;

        public Rect Bounds { get; } = bounds;

        public bool HitTest(Point p) => Bounds.Contains(p);

        public bool Equals(ICustomDrawOperation? other) =>
            other is DirectGlDrawOperation op
            && ReferenceEquals(op._presenter, _presenter)
            && op._frameGeneration == _frameGeneration
            && op.Bounds == Bounds;

        public void Render(ImmediateDrawingContext context) => _presenter.RenderInSkiaLease(context, Bounds);

        public void Dispose()
        {
        }
    }
}
