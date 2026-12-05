using BenchmarkDotNet.Running;
using VecTiles.Renderers.Benchmarks;

// The suite selection is done with "--suite <name>"; both arguments are removed
// before the remaining arguments are passed to BenchmarkDotNet.
int suiteIndex = Array.FindIndex(args, arg => arg == "--suite");
string suite = suiteIndex >= 0 && suiteIndex + 1 < args.Length ? args[suiteIndex + 1] : "drawtile";
var benchmarkArgs = args.Where((_, index) => index != suiteIndex && index != suiteIndex + 1).ToArray();

switch (suite)
{
    case "drawtile":
        BenchmarkRunner.Run<DrawTileBenchmarks>(args: benchmarkArgs);
        break;
    case "render":
        BenchmarkRunner.Run<RenderBenchmarks>(args: benchmarkArgs);
        break;
    case "overzoom":
        BenchmarkRunner.Run<OverzoomRenderBenchmarks>(args: benchmarkArgs);
        break;
    case "renderanddraw":
        BenchmarkRunner.Run<RenderAndDrawBenchmarks>(args: benchmarkArgs);
        break;
    case "linetessellation":
        BenchmarkRunner.Run<LineTessellationBenchmarks>(args: benchmarkArgs);
        break;
    case "polygontessellation":
        BenchmarkRunner.Run<PolygonTessellationBenchmarks>(args: benchmarkArgs);
        break;
    default:
        BenchmarkRunner.Run<DrawTileBenchmarks>(args: benchmarkArgs);
        break;
}
