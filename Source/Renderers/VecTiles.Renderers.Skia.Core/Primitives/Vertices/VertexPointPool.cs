using System.Collections.Concurrent;
using SkiaSharp;

namespace VecTiles.Renderers.Skia.Primitives.Vertices;

/// <summary>
/// Pool for the SKPoint arrays of the tessellation: the vertex builders rent
/// their arrays here, and the buffers built from the geometry (see
/// VertexBuffer / MeshBuffer) return the arrays after their native storage
/// has received a copy. Pooled arrays are reused across tiles, so a warm pool
/// makes the tessellation allocate (almost) no per-tile heap garbage.
/// Arrays are pooled per exact length: the builders pre-size their arrays to
/// the estimated vertex count, so recurring tile/layer combinations hit the
/// same lengths again and again. Thread-safe: fetch threads render tiles in
/// parallel. The pool keeps at most <see cref="MaxArraysPerLength"/> arrays
/// per length and <see cref="MaxTotalBytes"/> bytes overall; everything above
/// is left to the garbage collector.
/// </summary>
public static class VertexPointPool
{
    /// <summary>Arrays shorter than this are not worth pooling.</summary>
    private const int MinLength = 64;

    /// <summary>Arrays kept per length.</summary>
    private const int MaxArraysPerLength = 4;

    /// <summary>Overall budget of the pool in bytes.</summary>
    private const long MaxTotalBytes = 64L * 1024 * 1024;

    private static readonly ConcurrentDictionary<int, ConcurrentStack<SKPoint[]>> Pool = new();

    private static long _pooledBytes;

    /// <summary>
    /// Returns an array with exactly the given length, from the pool when one
    /// is available, otherwise freshly allocated. The contents are undefined.
    /// </summary>
    public static SKPoint[] Rent(int length)
    {
        if (length <= 0)
        {
            return [];
        }

        if (length >= MinLength && Pool.TryGetValue(length, out var stack) && stack.TryPop(out var array))
        {
            Interlocked.Add(ref _pooledBytes, -(long)length * sizeof(float) * 2);
            return array;
        }

        return new SKPoint[length];
    }

    /// <summary>
    /// Returns an array to the pool. The caller must not use the array
    /// afterwards. Arrays below <see cref="MinLength"/> are dropped.
    /// </summary>
    public static void Return(SKPoint[] array)
    {
        var length = array.Length;
        if (length < MinLength)
        {
            return;
        }

        if (Volatile.Read(ref _pooledBytes) + (long)length * sizeof(float) * 2 > MaxTotalBytes)
        {
            return;
        }

        var stack = Pool.GetOrAdd(length, _ => new ConcurrentStack<SKPoint[]>());
        if (stack.Count >= MaxArraysPerLength)
        {
            return;
        }

        stack.Push(array);
        Interlocked.Add(ref _pooledBytes, (long)length * sizeof(float) * 2);
    }
}
