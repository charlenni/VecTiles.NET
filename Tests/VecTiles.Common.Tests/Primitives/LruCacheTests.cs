using VecTiles.Common.Primitives;

namespace VecTiles.Common.Tests.Primitives
{
    /// <summary>
    /// Unit tests for the <see cref="LruCache{TKey,TValue}" /> primitive.
    /// </summary>
    public class LruCacheTests
    {
        /// <summary>
        /// A stored value is returned by <see cref="LruCache{TKey,TValue}.TryGet" />.
        /// </summary>
        [Fact]
        public void TryGet_ReturnsStoredValue()
        {
            var cache = new LruCache<string, int>(2);

            cache.Add("a", 1);

            Assert.True(cache.TryGet("a", out var value));
            Assert.Equal(1, value);
        }

        /// <summary>
        /// An unknown key is a miss.
        /// </summary>
        [Fact]
        public void TryGet_MissesUnknownKey()
        {
            var cache = new LruCache<string, int>(2);

            Assert.False(cache.TryGet("a", out var value));
            Assert.Equal(0, value);
        }

        /// <summary>
        /// Adding beyond the capacity evicts the least recently used entries. A hit
        /// refreshes the recency of the entry, so it survives while untouched entries
        /// are evicted first.
        /// </summary>
        [Fact]
        public void EvictsLeastRecentlyUsedEntries()
        {
            var cache = new LruCache<string, int>(2);

            cache.Add("a", 1);
            cache.Add("b", 2);

            // Touch 'a', so 'b' becomes the least recently used entry
            Assert.True(cache.TryGet("a", out _));

            cache.Add("c", 3);

            Assert.True(cache.TryGet("a", out var a));
            Assert.Equal(1, a);
            Assert.False(cache.TryGet("b", out _));
            Assert.True(cache.TryGet("c", out var c));
            Assert.Equal(3, c);
        }

        /// <summary>
        /// Replacing the value of an existing key refreshes its recency and keeps the
        /// new value.
        /// </summary>
        [Fact]
        public void Add_ReplacesValueOfExistingKey()
        {
            var cache = new LruCache<string, int>(2);

            cache.Add("a", 1);
            cache.Add("b", 2);
            cache.Add("a", 10);
            cache.Add("c", 3);   // evicts 'b', 'a' was refreshed by the replace

            Assert.False(cache.TryGet("b", out _));
            Assert.True(cache.TryGet("a", out var a));
            Assert.Equal(10, a);
        }

        /// <summary>
        /// A cached null value is a hit, not a miss, so negative results (e.g. tiles
        /// answered with 404) are served from the cache.
        /// </summary>
        [Fact]
        public void CachesNullValues()
        {
            var cache = new LruCache<string, int?>(2);

            cache.Add("missing", null);

            Assert.True(cache.TryGet("missing", out var value));
            Assert.Null(value);
        }

        /// <summary>
        /// <see cref="LruCache{TKey,TValue}.Clear" /> removes all entries.
        /// </summary>
        [Fact]
        public void Clear_RemovesAllEntries()
        {
            var cache = new LruCache<string, int>(2);

            cache.Add("a", 1);
            cache.Clear();

            Assert.False(cache.TryGet("a", out _));
        }
    }
}
