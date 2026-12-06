using SkiaSharp;

namespace VecTiles.Renderers.Skia.Mesh.Primitives;

/// <summary>
/// The two shared SKMeshSpecifications of the mesh pipeline (fill and line).
/// One specification per purpose, created lazily and shared between all mesh
/// shaders; the specification only describes attributes, varyings and the
/// SkSL programs, all data flows in via uniforms, children and the vertex
/// buffer at mesh build time.
///
/// The vertex program is a passthrough for both: the tessellation already
/// expanded the geometry on the CPU, the shader only forwards position and uv
/// into the varyings. The fragment programs carry the actual shading (solid
/// color, sprite pattern, dash pattern) and write the premultiplied color.
/// </summary>
internal static class MeshSpecifications
{
    /// <summary>
    /// Shared passthrough vertex program: forwards position and uv. The
    /// "position" varying is implicitly added by the mesh specification and
    /// defines the vertex position in local (tile) coordinates.
    /// </summary>
    public const string VertexSkSl = """
        Varyings main(const Attributes a) {
            Varyings v;
            v.position = a.position;
            v.uv = a.uv;
            return v;
        }
        """;

    /// <summary>
    /// Fill fragment program. Solid color OR atlas sprite via a child shader;
    /// uUseTexture selects the path. Mirrors the fill runtime effect shader of
    /// the Vertices pipeline (see FillShader.SkSl), but writes the color
    /// directly instead of being sampled as a paint shader.
    /// </summary>
    public const string FillFragmentSkSl = """
        uniform shader uTexture;   // child: sprite image (or 1x1 white fallback)
        uniform float4 uColor;     // solid fill color (premultiplied in shader)
        uniform float2 uSprite;    // sprite size in atlas pixels
        uniform float2 uPattern;   // size of ONE tile in world units
        uniform float  uRepeat;    // 1: tile infinitely, 0: stretch once
        uniform float  uAlpha;     // global opacity 0..1
        uniform float  uUseTexture; // 1: sample sprite, 0: solid uColor

        float2 main(const Varyings v, out half4 color) {
            // p = world position (the fill mesh emits u = x, v = y)
            float2 p = v.position;
            if (uUseTexture > 0.5) {
                float2 t = p / uPattern;
                if (uRepeat < 0.5) {
                    t = clamp(t, 0.0, 1.0);          // single stretch
                }
                // No fract(), no half-texel inset: the child shader wraps
                // via SKShaderTileMode.Repeat and samples full texels, so
                // tiles stay seamless and uncompressed.
                float2 uv = t * uSprite;

                color = uTexture.eval(uv) * uAlpha; // Premultiplied
                return p;
            }
            // Solid path: premultiply on the fly.
            color = half4(uColor.rgb * uColor.a, uColor.a) * uAlpha; // Not premultiplied
            return p;
        }
        """;

    /// <summary>
    /// Line fragment program. Renders the stroke from the expanded line mesh
    /// and applies dash patterns (via a 1D coverage texture) or sprite
    /// patterns. Mirrors the line runtime effect shader of the Vertices
    /// pipeline (see LineShader), with the uv varying (signed distance,
    /// arc length) instead of the runtime effect coordinate.
    /// </summary>
    public const string LineFragmentSkSl = """
        uniform shader uDashPattern;  // 1D dash coverage texture (R channel)
        uniform shader uPattern;      // 2D sprite pattern (pattern mode)
        uniform float uMaxHalfWidth;
        uniform float uHalfWidth;
        uniform float uAa;            // half of the AA transition, in tile px
        uniform float4 uColor;
        uniform float uDashTexelsPerWorldPx;
        uniform float2 uSprite;       // sprite size in atlas px
        uniform float2 uPatternScale; // atlas px per world px (u: along, v: across)
        uniform float uUsePattern;

        float2 main(const Varyings v, out half4 color) {
            // Sample the dash pattern at the arc length. Linear filtering
            // gives the 1px AA transition at every dash boundary for free.
            // +0.5 px shift so a line starting at a dash boundary sits fully
            // inside the dash (same trick as before).
            float dist = abs(v.uv.x) * uMaxHalfWidth;
            float coverage = 1.0 - smoothstep(uHalfWidth - uAa, uHalfWidth + uAa, dist);
            if (coverage <= 0.0) {
                color = half4(0.0);
                return v.position;
            }

            if (uUsePattern > 0.5) {
                // Pattern anchored in TILE space: along the line one repeat
                // covers uPatternScale-reciprocal world px, across the line the
                // sprite tiles at its native atlas size with its vertical
                // center on the stroke centerline. Zooming scales the pattern
                // with the geometry -- nothing crawls.
                float2 uv = float2(v.uv.y, v.uv.x * uMaxHalfWidth + uSprite.y * 0.5)
                          * uPatternScale;
                color = uPattern.eval(uv) * coverage;   // premultiplied
                return v.position;
            }

            float dashCoverage = uDashPattern.eval(float2(v.uv.y * uDashTexelsPerWorldPx, 0.5)).r;
            coverage *= dashCoverage;
            if (coverage <= 0.0) {
                color = half4(0.0);
                return v.position;
            }
            color = half4(uColor.rgb * uColor.a, uColor.a) * coverage;
            return v.position;
        }
        """;

    private static readonly Lazy<SKMeshSpecification> _fill = new(CreateFill,
        LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<SKMeshSpecification> _line = new(CreateLine,
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Gets the shared fill mesh specification (stride 16: position, uv).
    /// </summary>
    public static SKMeshSpecification Fill => _fill.Value;

    /// <summary>
    /// Gets the shared line mesh specification (stride 16: position, uv).
    /// </summary>
    public static SKMeshSpecification Line => _line.Value;

    /// <summary>
    /// Disposes the shared specifications when they were created (e.g. on
    /// application shutdown or in tests). Do not call it from instance
    /// Dispose(): other instances still use them.
    /// </summary>
    public static void DisposeSharedResources()
    {
        if (_fill.IsValueCreated) _fill.Value.Dispose();
        if (_line.IsValueCreated) _line.Value.Dispose();
    }

    private static SKMeshSpecification CreateFill()
    {
        // uTexture is a child slot, not a uniform (it appears in Children).
        return Create(FillFragmentSkSl, ["uTexture"],
            "uColor", "uSprite", "uPattern", "uRepeat", "uAlpha", "uUseTexture");
    }

    private static SKMeshSpecification CreateLine()
    {
        // uDashPattern and uPattern are child slots, not uniforms.
        return Create(LineFragmentSkSl, ["uDashPattern", "uPattern"],
            "uMaxHalfWidth", "uHalfWidth", "uAa", "uColor", "uDashTexelsPerWorldPx", "uSprite", "uPatternScale", "uUsePattern");
    }

    private static SKMeshSpecification Create(string fragmentSkSl, string[] childNames, params string[] uniformNames)
    {
        var builder = new SKMeshSpecificationBuilder(VertexSkSl, fragmentSkSl);
        builder.AddAttribute("position", SKMeshSpecificationAttributeType.Float2, 0);
        builder.AddAttribute("uv", SKMeshSpecificationAttributeType.Float2, 8);
        builder.AddVarying("uv", SKMeshSpecificationVaryingType.Float2);
        // "position" (float2) is implicitly added to the varyings.
        builder.VertexStride = MeshBuffer.Stride;
        // The fragment programs write the color via "out half4 color"; a
        // specification that outputs a color requires an explicit color space.
        builder.ColorSpace = SKColorSpace.CreateSrgb();

        var specification = builder.Build(out var error);
        if (specification is null)
        {
            throw new InvalidOperationException(
                $"SkMesh specification error: {error}");
        }

        // Fail fast on a SkSL typo in a shader program: the compile error
        // would otherwise only surface at the first draw as a null mesh.
        if (specification.Uniforms.Count != uniformNames.Length)
        {
            throw new InvalidOperationException(
                $"SkSL error: expected uniforms [{string.Join(", ", uniformNames)}], " +
                $"got [{string.Join(", ", specification.Uniforms)}]");
        }

        if (specification.Children.Count != childNames.Length)
        {
            throw new InvalidOperationException(
                $"SkSL error: expected child slots [{string.Join(", ", childNames)}], " +
                $"got [{string.Join(", ", specification.Children)}]");
        }

        return specification;
    }
}
