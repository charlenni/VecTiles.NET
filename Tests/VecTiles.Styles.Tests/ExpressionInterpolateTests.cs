using System.Text.Json.Nodes;
using VecTiles.Common.Primitives;
using VecTiles.Styles.MapLibre.Expressions;

namespace VecTiles.Styles.MapboxTests;

/// <summary>
/// Tests for the "interpolate" expression, especially the ["linear", base]
/// interpolation type emitted by some style generators.
/// </summary>
public class ExpressionInterpolateTests
{
    /// <summary>
    /// Verifies that ["linear", 1] is accepted and interpolates like ["linear"].
    /// </summary>
    [Fact]
    public void LinearWithBaseOneIsAcceptedTest()
    {
        var expression = ExpressionParser.ParseExpression(
            JsonNode.Parse("""["interpolate", ["linear", 1], ["zoom"], 7, 1, 11, 2]"""));

        Assert.NotNull(expression);

        // Zoom 7: first stop output
        Assert.Equal(1d, expression!.Evaluate(new EvaluationContext(7)));
        // Zoom 9: middle between the stops 7 and 11
        Assert.Equal(1.5d, expression!.Evaluate(new EvaluationContext(9)));
        // Zoom 11: second stop output
        Assert.Equal(2d, expression!.Evaluate(new EvaluationContext(11)));
        // Zoom 14: above the last stop: nearest output
        Assert.Equal(2d, expression!.Evaluate(new EvaluationContext(14)));
    }

    /// <summary>
    /// Verifies that ["linear", base] with a base other than 1 is accepted
    /// and interpolates exponentially.
    /// </summary>
    [Fact]
    public void LinearWithBaseGreaterThanOneIsAcceptedTest()
    {
        var expression = ExpressionParser.ParseExpression(
            JsonNode.Parse("""["interpolate", ["linear", 2], ["zoom"], 0, 0, 1, 1]"""));

        Assert.NotNull(expression);

        // Base 2 between stops 0 and 1: fraction = (2^0.5 - 1) / (2^1 - 1)
        var expected = (Math.Sqrt(2) - 1) / (Math.Pow(2, 1) - 1);

        Assert.Equal(expected, expression!.Evaluate(new EvaluationContext(0.5f)));
    }

    /// <summary>
    /// Verifies that ["linear"] without a base still parses and interpolates linearly.
    /// </summary>
    [Fact]
    public void PlainLinearIsAcceptedTest()
    {
        var expression = ExpressionParser.ParseExpression(
            JsonNode.Parse("""["interpolate", ["linear"], ["zoom"], 0, 0, 1, 1]"""));

        Assert.NotNull(expression);
        Assert.Equal(0.25d, expression!.Evaluate(new EvaluationContext(0.25f)));
    }

    /// <summary>
    /// Verifies that ["linear"] with a non-numeric base is rejected.
    /// </summary>
    [Fact]
    public void LinearWithNonNumericBaseIsRejectedTest()
    {
        var expression = ExpressionParser.ParseExpression(
            JsonNode.Parse("""["interpolate", ["linear", "x"], ["zoom"], 0, 0, 1, 1]"""));

        Assert.Null(expression);
    }
}
