using System.Runtime.InteropServices;
using SkiaSharp;

namespace VecTiles.Renderers.Benchmarks;

/// <summary>
/// Headless OpenGL ES context for GPU-backed benchmark canvases: creates an
/// EGL display with a 1x1 pbuffer surface, binds the context and wraps it in
/// a Skia GRContext. The GPU surfaces of the benchmarks render into frame
/// buffer objects of this context, so no window system is needed (Linux with
/// Mesa; a real driver, llvmpipe or another software GL all work).
/// </summary>
internal sealed class HeadlessGpuContext : IDisposable
{
    private const int EGLSurfaceType = 0x3033;
    private const int EGLPbufferBit = 0x0001;
    private const int EGLRedSize = 0x3024;
    private const int EGLGreenSize = 0x3023;
    private const int EGLBlueSize = 0x3022;
    private const int EGLAlphaSize = 0x3021;
    private const int EGLDepthSize = 0x3025;
    private const int EGLStencilSize = 0x3026;
    private const int EGLRenderableType = 0x3040;
    private const int EGLGles2Bit = 0x0004;
    private const int EGLGles3Bit = 0x0040;
    private const int EGLNone = 0x3038;
    private const int EGLOpenGlesApi = 0x30A0;
    private const int EGLContextClientVersion = 0x3098;
    private const int EGLWidth = 0x3057;
    private const int EGLHeight = 0x3056;

    private readonly IntPtr _display;
    private readonly IntPtr _context;
    private readonly IntPtr _pbuffer;

    public GRContext Context { get; }

    private HeadlessGpuContext(IntPtr display, IntPtr context, IntPtr pbuffer, GRContext grContext)
    {
        _display = display;
        _context = context;
        _pbuffer = pbuffer;
        Context = grContext;
    }

    /// <summary>
    /// Creates the EGL context and the Skia GRContext. Throws when no EGL
    /// display or config is available (e.g. on Windows or without Mesa).
    /// </summary>
    public static HeadlessGpuContext Create()
    {
        var display = Egl.eglGetDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero || !Egl.eglInitialize(display, out _, out _))
        {
            throw new InvalidOperationException("No EGL display available - GPU benchmarks need EGL (Mesa or a real driver)");
        }

        var configAttribs = new[]
        {
            EGLSurfaceType, EGLPbufferBit,
            EGLRedSize, 8, EGLGreenSize, 8, EGLBlueSize, 8, EGLAlphaSize, 8,
            EGLDepthSize, 0, EGLStencilSize, 8,
            EGLRenderableType, EGLGles3Bit | EGLGles2Bit,
            EGLNone,
        };
        if (!Egl.eglChooseConfig(display, configAttribs, out var config, 1, out var numConfigs) || numConfigs == 0)
        {
            Egl.eglTerminate(display);
            throw new InvalidOperationException("No EGL pbuffer config available");
        }

        Egl.eglBindAPI(EGLOpenGlesApi);
        var context = Egl.eglCreateContext(display, config, IntPtr.Zero,
            [EGLContextClientVersion, 3, EGLNone]);
        var pbuffer = Egl.eglCreatePbufferSurface(display, config, [EGLWidth, 1, EGLHeight, 1, EGLNone]);
        if (context == IntPtr.Zero || pbuffer == IntPtr.Zero
            || !Egl.eglMakeCurrent(display, pbuffer, pbuffer, context))
        {
            Egl.eglTerminate(display);
            throw new InvalidOperationException("EGL context or pbuffer surface creation failed");
        }

        var glInterface = GRGlInterface.CreateGles(name => Egl.eglGetProcAddress(name));
        if (glInterface == null || !glInterface.Validate())
        {
            Egl.eglTerminate(display);
            throw new InvalidOperationException("The GRGlInterface of the EGL context is invalid");
        }

        var grContext = GRContext.CreateGl(glInterface)
            ?? throw new InvalidOperationException("GRContext creation failed");

        // Release the context from this thread right away: the setup and the
        // workload of a benchmark may run on different threads, and a context
        // left current here would strand on this (possibly short-lived) thread
        Egl.eglMakeCurrent(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

        return new HeadlessGpuContext(display, context, pbuffer, grContext);
    }

    /// <summary>
    /// Binds the EGL context to the calling thread: GL calls only work where
    /// the context is current, and the benchmark workload may run on another
    /// thread than the setup. A context can be current on one thread at a
    /// time, so <see cref="ReleaseCurrent"/> must run on that thread before
    /// another thread can take over.
    /// </summary>
    public void EnsureCurrent()
    {
        if (Egl.eglGetCurrentContext() == _context)
        {
            return;
        }
        if (!Egl.eglMakeCurrent(_display, _pbuffer, _pbuffer, _context))
        {
            throw new InvalidOperationException("EGL make current failed");
        }
    }

    /// <summary>Releases the EGL context from the calling thread.</summary>
    public void ReleaseCurrent()
    {
        if (Egl.eglGetCurrentContext() != _context)
        {
            return;
        }
        Egl.eglMakeCurrent(_display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// Creates an offscreen GPU surface: the drawing goes into a frame buffer
    /// object of the GRContext, the pixels stay on the GPU until a readback.
    /// </summary>
    public SKSurface CreateSurface(int width, int height)
    {
        EnsureCurrent();
        return SKSurface.Create(Context, true,
            new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("GPU surface creation failed");
    }

    /// <summary>Submits the pending GPU work of all benchmark surfaces.</summary>
    public void Flush()
    {
        EnsureCurrent();
        Context.Flush();
    }

    public void Dispose()
    {
        Context.Dispose();
        ReleaseCurrent();
        Egl.eglTerminate(_display);
    }

    private static class Egl
    {
        [DllImport("libEGL.so.1")]
        internal static extern IntPtr eglGetDisplay(IntPtr displayId);

        [DllImport("libEGL.so.1")]
        internal static extern bool eglInitialize(IntPtr dpy, out int major, out int minor);

        [DllImport("libEGL.so.1")]
        internal static extern bool eglChooseConfig(IntPtr dpy, int[] attribList,
            out IntPtr config, int maxConfigs, out int numConfigs);

        [DllImport("libEGL.so.1")]
        internal static extern bool eglBindAPI(int api);

        [DllImport("libEGL.so.1")]
        internal static extern IntPtr eglCreateContext(IntPtr dpy, IntPtr config,
            IntPtr shareContext, int[] attribList);

        [DllImport("libEGL.so.1")]
        internal static extern IntPtr eglCreatePbufferSurface(IntPtr dpy, IntPtr config, int[] attribList);

        [DllImport("libEGL.so.1")]
        internal static extern bool eglMakeCurrent(IntPtr dpy, IntPtr draw, IntPtr read, IntPtr ctx);

        [DllImport("libEGL.so.1")]
        internal static extern IntPtr eglGetCurrentContext();

        [DllImport("libEGL.so.1")]
        internal static extern IntPtr eglGetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name);

        [DllImport("libEGL.so.1")]
        internal static extern bool eglTerminate(IntPtr dpy);
    }
}
