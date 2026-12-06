using Xunit;

// The test classes of this assembly share global state: the FontCache holds
// the font resolvers, the label language and the resolved style cache.
// FontCacheTests switch exactly that state; while they run, no other
// collection may render text, so their golden comparisons would flip with
// the execution order (Roboto renders with a throwing name resolver or a CJK
// label language). This collection definition takes FontCacheTests out of
// the parallel scheduling: xunit runs it after the parallel collections, one
// test at a time, while the rest of the assembly stays parallel.
[CollectionDefinition("FontCacheSequential", DisableParallelization = true)]
public partial class FontCacheSequentialCollection
{
}
