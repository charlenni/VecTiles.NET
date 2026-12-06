using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Renderers.Skia.Extensions;
using VecTiles.Renderers.Skia.Primitives;

namespace VecTiles.Renderers.Skia.Mesh.Primitives;

/// <summary>
/// Mesh shader for line layers, the SKMesh counterpart of the line runtime
/// effect shader (see LineShader of the Vertices pipeline). Renders the
/// stroke from the expanded line mesh and applies dash patterns (via a 1D
/// coverage texture) or sprite patterns, both changeable at draw time without
/// re-uploading any vertex data: the tile's MeshBuffer is only referenced,
/// the per-frame data are the uniforms.
/// </summary>
public sealed class MeshLineShader : IDisposable
{
    private readonly float _maxHalfWidth;
    private float[] _dashArray = [];
    private SKImage? _dashImage;
    private float _dashTexelWidth;
    private SKShader? _dashShader;

    // Pattern child shader cached per sprite: ToShader() allocates a new GPU
    // object on every call -- do not create it per frame. The subset image is
    // owned by the sprite (see MeshFillShader), so only the shader wrapper is ours.
    private ISprite? _lastPattern;
    private SKShader? _patternShader;

    // 1x1 white dummy image shader as the solid fallback for the child
    // shaders. Lazy: created on first access, thread-safe.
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

    private MeshLineShader(float maxWidth)
    {
        _maxHalfWidth = maxWidth / 2f;
    }

    /// <summary>
    /// Creates the shader. The width must match the width the line geometry
    /// was expanded for (maxStrokeWidth of the tessellation): the shader cuts
    /// out the CURRENT width from the reserved geometry.
    /// </summary>
    public static MeshLineShader Create(float maxWidth)
    {
        return new MeshLineShader(maxWidth);
    }

    /// <summary>
    /// Disposes the dash and pattern shaders created by this instance and the
    /// dash texture image. The shared white shader and the shared mesh
    /// specification stay alive for other instances.
    /// </summary>
    public void Dispose()
    {
        // Dispose the pattern shader only if it is instance-owned.
        // The shared WhiteShader must stay alive for other instances.
        if (_dashShader is not null && !ReferenceEquals(_dashShader, WhiteShader))
            _dashShader.Dispose();
        _dashImage?.Dispose();   // only if this instance created it (see Update)
        _patternShader?.Dispose();
    }

    /// <summary>
    /// Disposes the shared static white shader and the shared mesh
    /// specification when they were created (e.g. in tests). Do not call it
    /// from instance Dispose(): other instances still use them.
    /// </summary>
    public static void DisposeSharedResources()
    {
        if (_whiteShader.IsValueCreated)
            _whiteShader.Value.Dispose();
        MeshSpecifications.DisposeSharedResources();
    }

    /// <param name="strokeWidth">
    ///     Current width in tile px (drives the stroke).
    /// </param>
    /// <param name="color">Color for line</param>
    /// <param name="aaWidth">
    ///     Half of the anti-aliasing transition at the stroke edge, in tile px
    ///     (half a screen px = 0.5 * the tile px per screen px of the draw
    ///     context, so the transition stays one screen px wide when the tile
    ///     is drawn scaled, e.g. an overzoom ancestor tile).
    /// </param>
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
    /// <param name="patternScaleFactor">
    ///     Multiplier for the pattern scale (atlas px per tile px): the
    ///     screen px per tile px of the draw context, so a tile drawn scaled
    ///     (e.g. an overzoom ancestor tile) keeps the pattern's screen size.
    /// </param>
    /// <returns>The mesh to draw (dispose after the draw), or null for an empty buffer.</returns>
    public SKMesh? Update(MeshBuffer buffer,
        float strokeWidth,
        SKColor color,
        float aaWidth = 0.5f,
        float[]? dashArray = null,
        ISprite? pattern = null,
        float patternScaleFactor = 1f)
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
            patternScaleX = spriteW / periodW * patternScaleFactor;
            patternScaleY = spriteH / periodH * patternScaleFactor;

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
                (_dashImage, _dashTexelWidth) = DashPatternTexture.Create(dashArray);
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

        return BuildMesh(buffer, uniforms =>
        {
            uniforms["uMaxHalfWidth"] = _maxHalfWidth;
            uniforms["uHalfWidth"] = strokeWidth / 2f;
            uniforms["uAa"] = MathF.Max(aaWidth, 1e-3f);
            uniforms["uColor"] = new[] { color.Red / 255f, color.Green / 255f, color.Blue / 255f, color.Alpha / 255f };
            uniforms["uDashTexelsPerWorldPx"] = dashTexelsPerWorldPx;
            uniforms["uSprite"] = new[] { spriteW, spriteH };
            uniforms["uPatternScale"] = new[] { patternScaleX, patternScaleY };
            uniforms["uUsePattern"] = pattern is not null ? 1f : 0f;
        }, children =>
        {
            children["uDashPattern"] = _dashShader ?? WhiteShader;
            children["uPattern"] = _patternShader ?? WhiteShader;
        });
    }

    private SKMesh? BuildMesh(MeshBuffer buffer,
        Action<SKRuntimeEffectUniforms> setUniforms,
        Action<SKRuntimeEffectChildren> setChildren)
    {
        if (buffer.IsEmpty || buffer.Buffer is null)
        {
            return null;
        }

        var specification = MeshSpecifications.Line;
        using var uniforms = new SKRuntimeEffectUniforms(specification);
        using var children = new SKRuntimeEffectChildren(specification);
        setUniforms(uniforms);
        setChildren(children);

        var mesh = specification.ToMesh(SKMeshMode.Triangles, buffer.Buffer, buffer.VertexCount, 0,
            uniforms, children, buffer.Bounds, out var error);
        if (mesh is null)
        {
            throw new InvalidOperationException($"SkMesh build error: {error}");
        }

        return mesh;
    }
}
