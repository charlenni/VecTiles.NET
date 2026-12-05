using System.Reflection;
using SkiaSharp;

namespace VecTiles.Renderers.Skia.Primitives;

/// <summary>
/// Creates runtime-effect shaders without leaking SKData wrappers. Two SKData
/// objects are allocated per SKRuntimeEffectUniforms/ToShader cycle and
/// SkiaSharp never disposes them by itself:
/// <list type="bullet">
/// <item>the internal uniform buffer that the SKRuntimeEffectUniforms
/// constructor allocates via SKData.Create(UniformSize) -- freed by
/// uniforms.Dispose(), which no caller does,</item>
/// <item>the copy that ToShader creates via uniforms.ToData() and drops
/// undisposed -- freed here explicitly, right after the shader creation (the
/// native shader holds its own reference to the uniform data).</item>
/// </list>
/// Without this, every shader creation finalizes one or two small SKData
/// objects (~44-48 bytes) later in the GC -- visible in memory profilers as
/// finalized objects.
/// </summary>
internal static class RuntimeEffectShader
{
    private static readonly MethodInfo? MakeShader = typeof(SKRuntimeEffect).GetMethod(
        "ToShader",
        BindingFlags.NonPublic | BindingFlags.Instance,
        [typeof(SKData), typeof(SKObject[]), typeof(SKMatrix*)]);

    public static SKShader Create(SKRuntimeEffect effect, SKRuntimeEffectUniforms uniforms,
        SKRuntimeEffectChildren children)
    {
        try
        {
            if (MakeShader is null)
            {
                // Fallback: the public overload (leaks the ToData copy per
                // call, but only if the SkiaSharp internals ever change).
                return effect.ToShader(uniforms, children);
            }

            var uniformsData = uniforms.ToData();
            try
            {
                return (SKShader)MakeShader.Invoke(effect, [uniformsData, children.ToArray(), null])!;
            }
            finally
            {
                // SKData.Empty is a shared instance and must not be disposed.
                if (!ReferenceEquals(uniformsData, SKData.Empty))
                {
                    uniformsData.Dispose();
                }
            }
        }
        finally
        {
            // Frees the internal uniform buffer of the uniforms collection;
            // the created shader references its own copy of the data.
            uniforms.Dispose();
        }
    }
}
