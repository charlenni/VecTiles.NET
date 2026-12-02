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

    public class ContentSliceTests
    {
        private const float Precision = 0.0001f;

        /// <summary>
        /// The content box is mapped onto the target rectangle; the sprite parts
        /// outside the content box are drawn beyond it at their natural size.
        /// </summary>
        [Fact]
        public void ContentBoxMapsToTheTargetRectangle()
        {
            // 16x16 sprite with a 2px border, stretchable 12px interior, content
            // box equal to the interior; target 40x30
            var slices = StretchableImage.Slice(16, 16, [[2f, 14f]], [[2f, 14f]],
                40, 30, [2f, 2f, 14f, 14f]);

            // The content box maps exactly onto the target
            var content = slices.Single(s =>
                s.SourceX == 2 && s.SourceY == 2 && s.SourceWidth == 12 && s.SourceHeight == 12);

            Assert.Equal(0, content.TargetX, Precision);
            Assert.Equal(0, content.TargetY, Precision);
            Assert.Equal(40, content.TargetWidth, Precision);
            Assert.Equal(30, content.TargetHeight, Precision);

            // The border pieces keep their 2px size and hang beyond the target
            var topLeft = slices.Single(s => s.SourceX == 0 && s.SourceY == 0);

            Assert.Equal(2, topLeft.TargetWidth, Precision);
            Assert.Equal(2, topLeft.TargetHeight, Precision);
            Assert.Equal(-2, topLeft.TargetX, Precision);
            Assert.Equal(-2, topLeft.TargetY, Precision);

            var bottomRight = slices.Single(s => s.SourceX == 14 && s.SourceY == 14);

            Assert.Equal(42, bottomRight.TargetX + bottomRight.TargetWidth, Precision);
            Assert.Equal(32, bottomRight.TargetY + bottomRight.TargetHeight, Precision);
        }

        /// <summary>
        /// Fixed parts within the content box keep their natural size while the
        /// stretchable ranges share the target length (the layout of the MapLibre
        /// icon quads: em offset for the stretchable position, px offset for the
        /// fixed pixels).
        /// </summary>
        [Fact]
        public void FixedPartsWithinTheContentBoxKeepTheirSize()
        {
            // 100px wide sprite, stretchable ranges 10..20 and 30..40, content
            // box 0..90 (70px fixed within, 10px sprite margin outside); the
            // content box maps to a 190px target: the fixed 70px keep their size,
            // the two 10px stretchable ranges share the remaining 120px
            var slices = StretchableImage.Slice(100, 10, [[10f, 20f], [30f, 40f]], null,
                190, 10, [0f, 0f, 90f, 10f]);

            Assert.Equal(10, slices.Single(s => s.SourceX == 0).TargetWidth, Precision);
            Assert.Equal(60, slices.Single(s => s.SourceX == 10).TargetWidth, Precision);
            Assert.Equal(10, slices.Single(s => s.SourceX == 20).TargetWidth, Precision);
            Assert.Equal(60, slices.Single(s => s.SourceX == 30).TargetWidth, Precision);
            Assert.Equal(60, slices.Single(s => s.SourceX == 40).TargetWidth, Precision);

            // The pieces tile the drawn icon: content box 0..190 plus the 10px
            // sprite margin beyond
            Assert.Equal(0, slices.Single(s => s.SourceX == 0).TargetX, Precision);
            Assert.Equal(10, slices.Single(s => s.SourceX == 10).TargetX, Precision);
            Assert.Equal(70, slices.Single(s => s.SourceX == 20).TargetX, Precision);
            Assert.Equal(80, slices.Single(s => s.SourceX == 30).TargetX, Precision);
            Assert.Equal(140, slices.Single(s => s.SourceX == 40).TargetX, Precision);
            Assert.Equal(200, slices.Single(s => s.SourceX == 40).TargetX + slices.Single(s => s.SourceX == 40).TargetWidth, Precision);
        }

        /// <summary>
        /// Without stretchable ranges the whole axis stretches, so the sprite
        /// parts outside the content box scale proportionally with it (the
        /// MapLibre default of absent stretch ranges).
        /// </summary>
        [Fact]
        public void WithoutStretchRangesThePartsOutsideTheContentScaleProportionally()
        {
            // 15px wide sprite, content box 5..10 (5px), target 45px for the
            // content box: the whole sprite scales by 9, so the 5px margins
            // grow to 45px beyond the content box on both sides
            var slices = StretchableImage.Slice(15, 10, null, null, 45, 10, [5f, 0f, 10f, 10f]);

            var slice = Assert.Single(slices);

            Assert.Equal(0, slice.SourceX);
            Assert.Equal(15, slice.SourceWidth);
            Assert.Equal(-45, slice.TargetX, Precision);
            Assert.Equal(135, slice.TargetWidth, Precision);
        }

        /// <summary>
        /// An invalid content area is ignored: the sprite slices like without it.
        /// </summary>
        [Fact]
        public void InvalidContentAreaIsIgnored()
        {
            var slices = StretchableImage.Slice(15, 15, [[2f, 13f]], [[2f, 13f]],
                45, 25, [13f, 2f, 2f, 13f]);

            var withoutContent = StretchableImage.Slice(15, 15, [[2f, 13f]], [[2f, 13f]], 45, 25);

            Assert.Equal(withoutContent.Count, slices.Count);

            foreach (var (slice, expected) in slices.Zip(withoutContent))
            {
                Assert.Equal(expected.SourceX, slice.SourceX);
                Assert.Equal(expected.SourceY, slice.SourceY);
                Assert.Equal(expected.TargetX, slice.TargetX, Precision);
                Assert.Equal(expected.TargetY, slice.TargetY, Precision);
                Assert.Equal(expected.TargetWidth, slice.TargetWidth, Precision);
                Assert.Equal(expected.TargetHeight, slice.TargetHeight, Precision);
            }
        }
    }

    public class ApplyTextFitSizeTests
    {
        private const float Precision = 0.0001f;

        /// <summary>
        /// The numbers of the applyTextFit tests of MapLibre: a 100x20 sprite with
        /// a 5,5,95,15 content box (aspect ratio 9:1) fitted to a 14x14 box.
        /// </summary>
        [Fact]
        public void WithoutTextFitModesTheSizeIsKept()
        {
            var (width, height) = StretchableImage.ApplyTextFitSize(14, 14,
                [5f, 5f, 95f, 15f], null, null);

            Assert.Equal(14, width, Precision);
            Assert.Equal(14, height, Precision);
        }

        [Fact]
        public void StretchOnlyWidthAndProportionalHeightPushTheWidthToTheContentAspect()
        {
            var (width, height) = StretchableImage.ApplyTextFitSize(14, 14,
                [5f, 5f, 95f, 15f], SpriteTextFit.StretchOnly, SpriteTextFit.Proportional);

            Assert.Equal(126, width, Precision);
            Assert.Equal(14, height, Precision);
        }

        [Fact]
        public void StretchOnlyWidthAndProportionalHeightKeepASufficientWidth()
        {
            // The width is only pushed out when it falls below the content
            // aspect ratio; a 126x14 box already matches the 9:1 content
            var (width, height) = StretchableImage.ApplyTextFitSize(126, 14,
                [5f, 5f, 95f, 15f], SpriteTextFit.StretchOnly, SpriteTextFit.Proportional);

            Assert.Equal(126, width, Precision);
            Assert.Equal(14, height, Precision);
        }

        [Fact]
        public void ProportionalWidthAndStretchOnlyHeightPushTheHeightToTheContentAspect()
        {
            // The vertical case of the MapLibre tests: a 20x100 sprite with a
            // 5,5,15,95 content box (aspect ratio 1:9) fitted to a 14x14 box
            var (width, height) = StretchableImage.ApplyTextFitSize(14, 14,
                [5f, 5f, 15f, 95f], SpriteTextFit.Proportional, SpriteTextFit.StretchOnly);

            Assert.Equal(14, width, Precision);
            Assert.Equal(126, height, Precision);
        }

        [Fact]
        public void WithoutAContentAreaTheSizeIsKept()
        {
            var (width, height) = StretchableImage.ApplyTextFitSize(14, 14,
                null, SpriteTextFit.Proportional, SpriteTextFit.Proportional);

            Assert.Equal(14, width, Precision);
            Assert.Equal(14, height, Precision);
        }
    }
}
