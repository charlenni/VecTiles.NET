using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Renderers.Skia.Extensions;

namespace VecTiles.Renderers.Skia.Primitives.Vertices;

/// <summary>
/// Runtime effect shader for line layers. Renders the stroke from the
/// expanded line mesh and applies dash patterns (via a 1D coverage texture)
/// or sprite patterns, both changeable at draw time without re-tessellating.
/// </summary>
public class LineShader(SKRuntimeEffect effect, float maxWidth) : IDisposable
{
    private readonly SKRuntimeEffect _effect = effect;
    private readonly float _maxHalfWidth = maxWidth / 2f;
    private float[] _dashArray = [];
    private SKImage? _dashImage;
    private float _dashTexelWidth;
    private SKShader? _dashShader;

    // Pattern child shader cached per sprite: ToShader() allocates a new GPU
    // object on every call -- do not create it per frame. The subset image is
    // owned by the sprite (see FillShader), so only the shader wrapper is ours.
    private ISprite? _lastPattern;
    private SKShader? _patternShader;

    private const string SkSl = """
                                uniform shader uDashPattern;  // 1D dash coverage texture (R channel)
                                uniform shader uPattern;      // 2D sprite pattern (pattern mode)
                                uniform float uMaxHalfWidth;
                                uniform float uHalfWidth;
                                uniform float4 uColor;
                                uniform float uDashTexelsPerWorldPx;
                                uniform float2 uSprite;       // sprite size in atlas px
                                uniform float2 uPatternScale; // atlas px per world px (u: along, v: across)
                                uniform float uUsePattern;

                                half4 main(float2 p) {
                                    // Sample the dash pattern at the arc length. Linear filtering
                                    // gives the 1px AA transition at every dash boundary for free.
                                    // +0.5 px shift so a line starting at a dash boundary sits fully
                                    // inside the dash (same trick as before).
                                    // Dash pattern sampled in texel space. One repeat =
                                    // uDashPeriodTexels / uDashTexelsPerUnit pattern units, scaled into
                                    // tile px by the caller via uDashPeriodTexels. Anchored in tile
                                    // space: zooming scales geometry and pattern together, nothing crawls.
                                    float dist = abs(p.x) * uMaxHalfWidth;
                                    float coverage = 1.0 - smoothstep(uHalfWidth - 0.5, uHalfWidth + 0.5, dist);
                                    if (coverage <= 0.0) return half4(0.0);

                                    if (uUsePattern > 0.5) {
                                        // Pattern anchored in TILE space: along the line one repeat
                                        // covers uPatternScale-reciprocal world px, across the line the
                                        // sprite tiles at its native atlas size with its vertical
                                        // center on the stroke centerline. Zooming scales the pattern
                                        // with the geometry -- nothing crawls.
                                        float2 uv = float2(p.y, p.x * uMaxHalfWidth + uSprite.y * 0.5)
                                                  * uPatternScale;
                                        return uPattern.eval(uv) * coverage;   // premultiplied
                                    }

                                    float dashCoverage = uDashPattern.eval(float2(p.y * uDashTexelsPerWorldPx, 0.5)).r;
                                    coverage *= dashCoverage;
                                    if (coverage <= 0.0) return half4(0.0);
                                    return half4(uColor.rgb * uColor.a, uColor.a) * coverage;
                                }
                                """;
    
    // 1x1 white dummy image shader as the solid fallback for the dash child
    // shader. Lazy: created on first access, thread-safe.
    private static readonly Lazy<SKShader> _whiteShader =
        new(CreateWhiteShader, LazyThreadSafetyMode.ExecutionAndPublication);

    private static SKShader WhiteShader => _whiteShader.Value;

    private static SKShader CreateWhiteShader()
    {
        var info = new SKImageInfo(1, 1, SKColorType.Rgba8888);
        using var bmp = new SKBitmap(info);
        bmp.Erase(SKColors.White);
        return SKImage.FromBitmap(bmp).ToShader(SKShaderTileMode.Repeat,
            SKShaderTileMode.Clamp,
            new SKSamplingOptions(SKFilterMode.Linear));
    }

    // Optional: release the shared static image (e.g. in tests).
    // Do NOT call this from instance Dispose() -- other instances
    // would break.
    /// <summary>
    /// Disposes the dash and pattern shaders created by this instance and the
    /// dash texture image. The shared white shader and the shared runtime
    /// effect stay alive for other instances.
    /// </summary>
    public void Dispose()
    {
        // Dispose the pattern shader only if it is instance-owned.
        // The shared WhiteShader must stay alive for other instances.
        if (_dashShader is not null && !ReferenceEquals(_dashShader, WhiteShader))
            _dashShader.Dispose();
        _dashImage?.Dispose();   // only if this instance created it (see below)
        _patternShader?.Dispose();
        // The runtime effect is shared between all instances (see _sharedEffect)
        // and disposed via DisposeSharedResources() only.
    }

    /// <summary>
    /// Disposes the shared static white shader image and the shared runtime
    /// effect when they were created (e.g. in tests). Do not call it from
    /// instance Dispose(): other instances still use them.
    /// </summary>
    public static void DisposeSharedResources()
    {
        if (_whiteShader.IsValueCreated)
            _whiteShader.Value.Dispose();
        if (_sharedEffect.IsValueCreated)
            _sharedEffect.Value.Dispose();
    }
    
    // One shared SKRuntimeEffect for all line shaders. SkiaSharp keeps a managed
    // copy of every uniform name per effect (created by native marshaling, not
    // interned), so an effect per renderer instance would duplicate every
    // uniform name for every rendered tile. The effect is immutable after
    // creation; creating shaders from it is safe from concurrent renderers.
    private static readonly Lazy<SKRuntimeEffect> _sharedEffect =
        new(() => SKRuntimeEffect.CreateShader(SkSl, out string? err)
                  ?? throw new InvalidOperationException($"SkSL error: {err}"),
            LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Creates the shader. Pass dashOn &lt;= 0 (or leave at 0) for a solid
    /// line; otherwise dashOn/dashOff/phase are the dash pattern in pixels,
    /// changeable at runtime WITHOUT re-tessellating the mesh.
    /// </summary>
    public static LineShader Create(float maxWidth)
    {
        var shader = new LineShader(_sharedEffect.Value, maxWidth);

        return shader;
    }

    /// <param name="strokeWidth">
    ///     Current width in tile px (drives the stroke).
    /// </param>
    /// <param name="color">Color for line</param>
    /// <param name="dashArray">
    ///     Array of dash and gap lengths in tile-space px, or null/empty for a
    ///     solid line. The converters scale their style units themselves.
    /// </param>
    /// <param name="pattern">
    ///     Sprite from the atlas for a patterned line. A pattern disables the
    ///     dash array (Mapbox spec: dasharray is disabled by line-pattern) and
    ///     the line color; the sprite is drawn at its native sprite size
    ///     (Width/PixelRatio world px per repeat along the line), tiled along
    ///     the line and clamped across it.
    /// </param>
    public SKShader Update(float strokeWidth,
        SKColor color,
        float[]? dashArray = null,
        ISprite? pattern = null)
    {
        var dashTexelsPerWorldPx = 0f;
        var spriteW = 1f;
        var spriteH = 1f;
        var patternScaleX = 0f;
        var patternScaleY = 0f;

        if (pattern is not null)
        {
            // Pattern mode: the dash child stays bound but must not cut
            // (WhiteShader returns 1 everywhere -> set the dash scale to 0).
            _dashShader = null;
            _dashArray = [];
            dashTexelsPerWorldPx = 0f;

            var periodW = MathF.Max(pattern.Width / MathF.Max(pattern.PixelRatio, 1e-6f), 1f);
            var periodH = MathF.Max(pattern.Height / MathF.Max(pattern.PixelRatio, 1e-6f), 1f);
            spriteW = pattern.Width;
            spriteH = pattern.Height;
            // World px -> atlas px along (tile Repeat wraps) and across.
            patternScaleX = spriteW / periodW;
            patternScaleY = spriteH / periodH;

            if (!ReferenceEquals(pattern, _lastPattern))
            {
                // Vector sprites (SVG patterns) are rasterized at their
                // display size, raster sprites are decoded and cut out of
                // their atlas
                var image = pattern.GetImage();

                if (image != null)
                {
                    _patternShader?.Dispose();
                    _patternShader = image.ToShader(
                        SKShaderTileMode.Repeat, SKShaderTileMode.Clamp,
                        new SKSamplingOptions(SKFilterMode.Linear));
                    _lastPattern = pattern;
                }
            }
        }
        else
        {
            if (dashArray is null || dashArray.Length < 2)
            {
                // Solid: no pattern. WhiteShader returns 1 everywhere, so the
                // sampling coordinate is irrelevant -- set it to 0.
                _dashImage = null;
                _dashShader = null;
                _dashTexelWidth = 1f;
                _dashArray = [];
                dashTexelsPerWorldPx = 0f;
            }
            else if (!dashArray.AsSpan().SequenceEqual(_dashArray))
            {
                // Create new dash pattern
                _dashShader?.Dispose();
                _dashImage?.Dispose();
                _dashArray = (float[])dashArray.Clone();  // caller may mutate it
                (_dashImage, _dashTexelWidth) = CreateDashPatternImage(dashArray);
                if (_dashImage is not null)
                {
                    _dashShader = _dashImage.ToShader(SKShaderTileMode.Repeat,
                        SKShaderTileMode.Clamp,
                        new SKSamplingOptions(SKFilterMode.Linear));
                }
            }

            if (_dashShader is not null)
            {
                // Dash and gap lengths are absolute tile-space px (the
                // converters scale their style units themselves -- mapsforge
                // dash arrays do not scale with the stroke width, Mapbox dash
                // arrays arrive pre-multiplied by the line width). One pattern
                // repeat covers `total` world px.
                float total = 0f;
                foreach (var v in _dashArray) total += MathF.Max(v, 0f);

                dashTexelsPerWorldPx = total > 0f ? _dashTexelWidth / total : 0f;
            }
        }

        var uniforms = new SKRuntimeEffectUniforms(_effect)
        {
            ["uMaxHalfWidth"] = _maxHalfWidth,
            ["uHalfWidth"]    = strokeWidth / 2f,
            ["uColor"]        = new[] { color.Red / 255f, color.Green / 255f, color.Blue / 255f, color.Alpha / 255f },
            ["uDashTexelsPerWorldPx"] = dashTexelsPerWorldPx,
            ["uSprite"]       = new[] { spriteW, spriteH },
            ["uPatternScale"] = new[] { patternScaleX, patternScaleY },
            ["uUsePattern"]   = pattern is not null ? 1f : 0f,
        };

        var children = new SKRuntimeEffectChildren(_effect)
        {
            ["uDashPattern"] = _dashShader ?? WhiteShader,
            ["uPattern"]     = _patternShader ?? WhiteShader,
        };

        return RuntimeEffectShader.Create(_effect, uniforms, children);
    }
    
    // Build the pattern texture in PATTERN UNITS (not pixels).
    // Resolution factor k controls edge quality (e.g. k = 4 texels per unit).
    private static (SKImage?, float) CreateDashPatternImage(float[] pattern, int texelsPerUnit = 4)
    {
        float dashLength = 0f;
        foreach (var v in pattern) 
            dashLength += MathF.Max(v, 0f);
        if (pattern.Length < 2 || dashLength <= 0f)
            return (null, 1);

        int width = Math.Max(1, (int)MathF.Ceiling(dashLength * texelsPerUnit));
        var info = new SKImageInfo(width, 1, SKColorType.Rgba8888);
        using var bmp = new SKBitmap(info);

        for (int x = 0; x < width; x++)
        {
            // We set the coverage directly in texel space!
            // pos is between 0 and width (texel units)
            float pos = x + 0.5f; 
            float t = pos;
            bool on = true;
            float currentCoverage = 0f;

            foreach (var len in pattern)
            {
                // Convert interval lenght into texel
                float l = MathF.Max(len, 0f) * texelsPerUnit; 
                if (t < l)
                {
                    // Smooth edge of exact 1 texel width (0.5 texel radius)
                    float distToEdge = MathF.Min(t, l - t);
                    float edgeFactor = Math.Clamp(distToEdge + 0.5f, 0f, 1f);
                    currentCoverage = on ? edgeFactor : (1f - edgeFactor);
                    break;
                }
                t -= l;
                on = !on;
            }

            byte c = (byte)(currentCoverage * 255f);
            bmp.SetPixel(x, 0, new SKColor(c, c, c, 255));
        }

        // Important: We have to tell the shader the real pixel width!
        return (SKImage.FromBitmap(bmp), width);
    }
}
