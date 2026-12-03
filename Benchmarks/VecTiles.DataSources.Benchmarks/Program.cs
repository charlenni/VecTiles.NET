using BenchmarkDotNet.Running;
using VecTiles.DataSources.Benchmarks;

// The suite selection is done with "--suite <name>"; both arguments are removed
// before the remaining arguments are passed to BenchmarkDotNet.
int suiteIndex = Array.FindIndex(args, arg => arg == "--suite");
string suite = suiteIndex >= 0 && suiteIndex + 1 < args.Length ? args[suiteIndex + 1] : "datasources";
var benchmarkArgs = args.Where((_, index) => index != suiteIndex && index != suiteIndex + 1).ToArray();

switch (suite)
{
    default:
        BenchmarkRunner.Run<TileDataSourceBenchmarks>(args: benchmarkArgs);
        BenchmarkRunner.Run<TileDataSourceBatchBenchmarks>(args: benchmarkArgs);
        break;
}
