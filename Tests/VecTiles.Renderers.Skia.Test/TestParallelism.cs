using Xunit;

// The test classes of this assembly share global state: the FontCache holds
// the font resolvers, the label language and the resolved style cache, and
// FontCacheTests switch exactly that state while other collections render
// text in parallel — the golden comparisons of the text tests then flip with
// the execution order (Roboto renders with a throwing name resolver or a CJK
// label language). With parallelization disabled the collections run one
// after another, so a class that switches the global font state cannot
// interfere with a class that renders with it.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
