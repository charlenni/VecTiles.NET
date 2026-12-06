using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Renderers.Skia.Extensions;

namespace VecTiles.Renderers.Skia.Mesh.Primitives;

/// <summary>
/// Mesh shader for fill layers, the SKMesh counterpart of the fill runtime
/// effect shader (see FillShader of the Vertices pipeline). One shared
/// SKMeshSpecification serves solid color and atlas sprite patterns; the mode
/// is selected per Update call without re-uploading any vertex data: the
/// tile's MeshBuffer is only referenced, the per-frame data are the uniforms.
/// </summary>
public sealed class MeshFillShader : IDisposable
{
    // Shared 1x1 white fallback shader so the child slot is always bound,
    // even for solid fills (an unbound child would sample as transparent).
    private static readonly Lazy<SKShader> _whiteShader =
        new(() => CreateWhiteShader(), LazyThreadSafetyMode.ExecutionAndPublication);

    // Cache the child shader per sprite: ToShader() allocates a new GPU
    // object on every call -- do not create it per frame.
    private ISprite? _lastSprite;
    private SKShader? _spriteShader;

    /// <summary>
    /// Creates the shader.
    /// </summary>
    public static MeshFillShader Create()
    {
        return new MeshFillShader();
    }

    /// <summary>
    /// Disposes the shared white shader and the shared mesh specification when
    /// they were created, e.g. on application shutdown. Do not call it from
    /// instance Dispose(): other instances still use them.
    /// </summary>
    public static void DisposeSharedResources()
    {
        if (_whiteShader.IsValueCreated) _whiteShader.Value.Dispose();
        MeshSpecifications.DisposeSharedResources();
    }

    /// <summary>Solid color fill.</summary>
    /// <returns>The mesh to draw (dispose after the draw), or null for an empty buffer.</returns>
    public SKMesh? Update(MeshBuffer buffer, SKColor color, float alpha = 1f)
    {
        return BuildMesh(buffer, uniforms =>
        {
            uniforms["uUseTexture"] = 0f;
            uniforms["uColor"] = new[] { color.Red / 255f, color.Green / 255f, color.Blue / 255f, color.Alpha / 255f };
            uniforms["uAlpha"] = alpha;
        }, children =>
        {
            children["uTexture"] = _whiteShader.Value;   // bound but unused in solid mode
        });
    }

    /// <summary>Textured fill from an atlas sprite.</summary>
    /// <param name="patternScale">
    ///   Multiplier for the pattern period in tile px: the tile px per
    ///   screen px of the draw context, so a tile drawn scaled (e.g. an
    ///   overzoom ancestor tile) keeps the pattern's screen size.
    /// </param>
    /// <param name="patternWidthWorldPx">
    ///   Pattern period in world px (tile px). Default: the sprite at its
    ///   native atlas size (one sprite per tile, sampled 1:1).
    /// </param>
    /// <param name="patternHeightWorldPx">
    ///   Vertical period; -1 means "same as patternWidthWorldPx".
    /// </param>
    /// <returns>The mesh to draw (dispose after the draw), or null for an empty buffer.</returns>
    public SKMesh? Update(MeshBuffer buffer, ISprite sprite, bool repeat, float alpha = 1f,
        float patternScale = 1f,
        float patternWidthWorldPx = -1f,
        float patternHeightWorldPx = -1f)
    {
        // Vector sprites (SVG patterns) are rasterized at their display size,
        // raster sprites are decoded and cut out of their atlas
        var image = sprite.GetImage();
        if (image == null)
        {
            // Sprite cannot be drawn: keep sampling the white shader
            return Update(buffer, SKColors.White, alpha);
        }

        if (!ReferenceEquals(sprite, _lastSprite))
        {
            // Sprite changed: rebuild the cached child shader. The image is
            // owned by the sprite, so do not dispose it here -- only the
            // shader wrapper is ours.
            _spriteShader?.Dispose();
            _spriteShader = image.ToShader(
                SKShaderTileMode.Repeat, SKShaderTileMode.Repeat,
                new SKSamplingOptions(SKFilterMode.Linear));
            _lastSprite = sprite;
        }

        // Default: one sprite per tile at native size, scaled with the
        // pattern scale of the draw context (see patternScale).
        float pw = patternWidthWorldPx > 0 ? patternWidthWorldPx : sprite.Width * patternScale;
        float ph = patternHeightWorldPx > 0 ? patternHeightWorldPx : sprite.Height * patternScale;

        return BuildMesh(buffer, uniforms =>
        {
            uniforms["uUseTexture"] = 1f;
            uniforms["uSprite"] = new[] { (float)sprite.Width, (float)sprite.Height };
            uniforms["uPattern"] = new[] { pw, ph };
            uniforms["uRepeat"] = repeat ? 1f : 0f;
            uniforms["uAlpha"] = alpha;
        }, children =>
        {
            // No scale matrix: uPattern fully controls the world size.
            children["uTexture"] = _spriteShader!;
        });
    }

    /// <summary>
    /// Disposes the cached sprite shader. Sprite images themselves are owned
    /// by their sprites, not by this shader.
    /// </summary>
    public void Dispose()
    {
        _spriteShader?.Dispose();
    }

    private SKMesh? BuildMesh(MeshBuffer buffer,
        Action<SKRuntimeEffectUniforms> setUniforms,
        Action<SKRuntimeEffectChildren> setChildren)
    {
        if (buffer.IsEmpty || buffer.Buffer is null)
        {
            return null;
        }

        var specification = MeshSpecifications.Fill;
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

    private static SKShader CreateWhiteShader()
    {
        var info = new SKImageInfo(1, 1, SKColorType.Rgba8888);
        using var bmp = new SKBitmap(info);
        bmp.Erase(SKColors.White);
        return SKImage.FromBitmap(bmp).ToShader(SKShaderTileMode.Repeat,
            SKShaderTileMode.Repeat,
            new SKSamplingOptions(SKFilterMode.Linear));
    }
}
