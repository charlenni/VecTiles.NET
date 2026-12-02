using VecTiles.Common.Enums;
using VecTiles.Common.Primitives;

namespace VecTiles.Common.Tests.Primitives;

/// <summary>
/// Tests for stretchable (9-sliced) images: fitting an icon around a text box
/// (icon-text-fit) and cutting a sprite with stretchable regions into the
/// pieces of a target rectangle.
/// </summary>
public class StretchableImageTests
{
    public class GetFittedSizeTests
    {
        [Fact]
        public void BothFitsWidthAndHeightWithPadding()
        {
            var (width, height) = StretchableImage.GetFittedSize(IconTextFit.Both, [4, 4, 4, 4],
                100, 20, 15, 15);

            Assert.Equal(108, width);
            Assert.Equal(28, height);
        }

        [Fact]
        public void WidthKeepsNaturalHeight()
        {
            var (width, height) = StretchableImage.GetFittedSize(IconTextFit.Width, [2, 6, 2, 6],
                100, 20, 15, 15);

            Assert.Equal(112, width);
            Assert.Equal(15, height);
        }

        [Fact]
        public void HeightKeepsNaturalWidth()
        {
            var (width, height) = StretchableImage.GetFittedSize(IconTextFit.Height, [2, 6, 2, 6],
                100, 20, 15, 15);

            Assert.Equal(15, width);
            Assert.Equal(24, height);
        }

        [Fact]
        public void NoneKeepsNaturalSize()
        {
            var (width, height) = StretchableImage.GetFittedSize(IconTextFit.None, [4, 4, 4, 4],
                100, 20, 15, 15);

            Assert.Equal(15, width);
            Assert.Equal(15, height);
        }

        [Theory]
        [InlineData(new float[] { 4 }, 108, 28)]
        [InlineData(new float[] { 4, 6 }, 112, 28)]
        public void CssShorthandPaddingIsExpanded(float[] padding, float expectedWidth, float expectedHeight)
        {
            var (width, height) = StretchableImage.GetFittedSize(IconTextFit.Both, padding,
                100, 20, 15, 15);

            Assert.Equal(expectedWidth, width);
            Assert.Equal(expectedHeight, height);
        }

        [Fact]
        public void MissingPaddingIsZero()
        {
            var (width, height) = StretchableImage.GetFittedSize(IconTextFit.Both, null,
                100, 20, 15, 15);

            Assert.Equal(100, width);
            Assert.Equal(20, height);
        }
    }

    public class SliceTests
    {
        private const float Precision = 0.0001f;

        /// <summary>
        /// The pieces cover the target rectangle completely and without overlap.
        /// </summary>
        [Theory]
        [InlineData(15, 15, 60, 30)]
        [InlineData(15, 15, 8, 8)]
        [InlineData(16, 11, 200, 11)]
        public void PiecesTileTheTargetRectangle(float width, float height, float targetWidth, float targetHeight)
        {
            var slices = StretchableImage.Slice(width, height, [[2f, 13f]], [[2f, 13f]],
                targetWidth, targetHeight);

            Assert.NotEmpty(slices);

            // Every piece lies within the target rectangle
            foreach (var slice in slices)
            {
                Assert.InRange(slice.TargetX, 0, targetWidth);
                Assert.InRange(slice.TargetY, 0, targetHeight);
                Assert.InRange(slice.TargetX + slice.TargetWidth, 0, targetWidth + Precision);
                Assert.InRange(slice.TargetY + slice.TargetHeight, 0, targetHeight + Precision);
            }

            // Total target area equals the piece area sum (no gaps, no overlaps)
            var area = slices.Sum(s => (double)s.TargetWidth * s.TargetHeight);

            Assert.Equal(targetWidth * targetHeight, area, 3);
        }

        [Fact]
        public void CornersKeepTheirSize()
        {
            // 15x15 sprite with 2px corners, stretched to 45x25: each corner
            // keeps its 2x2 source size (the sample sprite of the MapLibre
            // stretchable image example)
            var slices = StretchableImage.Slice(15, 15, [[2f, 13f]], [[2f, 13f]], 45, 25);

            var topLeft = slices.Single(s =>
                s.SourceX == 0 && s.SourceY == 0);

            Assert.Equal(2, topLeft.SourceWidth);
            Assert.Equal(2, topLeft.SourceHeight);
            Assert.Equal(2, topLeft.TargetWidth);
            Assert.Equal(2, topLeft.TargetHeight);
            Assert.Equal(0, topLeft.TargetX);
            Assert.Equal(0, topLeft.TargetY);

            var bottomRight = slices.Single(s =>
                s.SourceX == 13 && s.SourceY == 13);

            Assert.Equal(2, bottomRight.TargetWidth);
            Assert.Equal(2, bottomRight.TargetHeight);
            Assert.Equal(43, bottomRight.TargetX);
            Assert.Equal(23, bottomRight.TargetY);
        }

        [Fact]
        public void StretchableCenterAbsorbsTheSizeDifference()
        {
            // 15px wide sprite, 11px stretchable (2..13), target 48px:
            // the fixed 4px keep their size, the stretchable 11px grow to 44px
            var slices = StretchableImage.Slice(15, 15, [[2f, 13f]], [[2f, 13f]], 48, 15);

            var center = slices.Single(s => s.SourceX == 2 && s.SourceWidth == 11 && s.SourceY == 2);

            Assert.Equal(44, center.TargetWidth, Precision);
            Assert.Equal(2, center.TargetX, Precision);
        }

        [Fact]
        public void WithoutStretchRangesTheWholeSpriteStretches()
        {
            var slices = StretchableImage.Slice(15, 15, null, null, 45, 30);

            var slice = Assert.Single(slices);

            Assert.Equal(0, slice.SourceX);
            Assert.Equal(0, slice.SourceY);
            Assert.Equal(15, slice.SourceWidth);
            Assert.Equal(15, slice.SourceHeight);
            Assert.Equal(0, slice.TargetX);
            Assert.Equal(0, slice.TargetY);
            Assert.Equal(45, slice.TargetWidth);
            Assert.Equal(30, slice.TargetHeight);
        }

        [Fact]
        public void NullSpriteRangesStretchLikeMapLibreDefaults()
        {
            // The sprite JSON may carry null ranges; the slice must not throw
            // and behaves like the whole-sprite stretch
            var slices = StretchableImage.Slice(16, 11, [], [], 32, 22);

            var slice = Assert.Single(slices);

            Assert.Equal(32, slice.TargetWidth);
            Assert.Equal(22, slice.TargetHeight);
        }

        [Fact]
        public void TargetSmallerThanTheFixedContentCollapsesTheStretchableParts()
        {
            // Target 3px < fixed 4px: no negative piece sizes
            var slices = StretchableImage.Slice(15, 15, [[2f, 13f]], [[2f, 13f]], 3, 3);

            Assert.All(slices, s => Assert.True(s.TargetWidth >= 0 && s.TargetHeight >= 0));
        }

        [Fact]
        public void MultipleStretchRangesShareTheDifferenceProportionally()
        {
            // 20px wide sprite with two 5px stretchable ranges (2..7, 12..17),
            // fixed 10px; target 30px leaves 20px for the stretchable ranges,
            // each grows from 5px to 10px
            var slices = StretchableImage.Slice(20, 10, [[2f, 7f], [12f, 17f]], null, 30, 10);

            var first = slices.Single(s => s.SourceX == 2);
            var second = slices.Single(s => s.SourceX == 12);

            Assert.Equal(5, first.SourceWidth);
            Assert.Equal(10, first.TargetWidth, Precision);
            Assert.Equal(2, first.TargetX, Precision);

            Assert.Equal(10, second.TargetWidth, Precision);
            Assert.Equal(17, second.TargetX, Precision);
        }
    }
}
