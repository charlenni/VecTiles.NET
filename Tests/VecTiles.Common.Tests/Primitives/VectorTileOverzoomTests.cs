using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using VecTiles.Common.Primitives;

namespace VecTiles.Common.Tests.Primitives
{
    /// <summary>
    /// Unit tests for <see cref="VectorTileOverzoom.DeriveChild" />.
    /// </summary>
    public class VectorTileOverzoomTests
    {
        private static readonly GeometryFactory GeometryFactory = NetTopologySuite.Geometries.GeometryFactory.Default;

        /// <summary>
        /// The parent tile of the tests: the children used below are quarters of it.
        /// </summary>
        private static readonly Tile ParentTile = new(2, 1, 14);

        /// <summary>
        /// Builds a parent tile with a point, a line crossing the tile and their attributes.
        /// </summary>
        private static VectorTile BuildParentTile()
        {
            var attributes = new AttributesTable { { "kind", "test" } };

            var layer = new Layer(2)
            {
                Name = "test",
            };
            layer.Features.Add(new Feature
            {
                Geometry = GeometryFactory.CreatePoint(new Coordinate(128, 128)),
                Attributes = attributes,
            });
            layer.Features.Add(new Feature
            {
                // The line starts in the top-left quarter of the tile and ends outside of it
                Geometry = GeometryFactory.CreateLineString([new Coordinate(128, 128), new Coordinate(384, 128)]),
                Attributes = attributes,
            });

            var vectorTile = new VectorTile(1);
            vectorTile.Layers.Add(layer);
            return vectorTile;
        }

        /// <summary>
        /// A point of the parent tile is transformed into the 512-space of the top-left
        /// quarter (scale 2, no offset).
        /// </summary>
        [Fact]
        public void DerivesPointOfTopLeftQuarter()
        {
            var childTile = VectorTileOverzoom.DeriveChild(BuildParentTile(), new Tile(4, 2, 15), ParentTile);

            var layer = Assert.Single(childTile.Layers);
            Assert.Equal("test", layer.Name);
            var point = (Point)layer.Features[0].Geometry;
            Assert.Equal(256, point.Coordinate.X, 6);
            Assert.Equal(256, point.Coordinate.Y, 6);
        }

        /// <summary>
        /// The derived tile carries the tile id of the requested child tile.
        /// </summary>
        [Fact]
        public void DerivedTileCarriesTileIdOfRequestedTile()
        {
            var requested = new Tile(4, 2, 15);
            var childTile = VectorTileOverzoom.DeriveChild(BuildParentTile(), requested, ParentTile);

            Assert.Equal(requested.Id, childTile.TileId);
        }

        /// <summary>
        /// A point of the parent tile outside of the area of the child tile is dropped,
        /// while a line reaching into the child tile is kept with its full geometry
        /// (the parts outside of the tile are needed for clipping at the tile border).
        /// </summary>
        [Fact]
        public void DropsFeaturesOutsideOfChildWindowAndKeepsCrossingLines()
        {
            var childTile = VectorTileOverzoom.DeriveChild(BuildParentTile(), new Tile(4, 2, 15), ParentTile);

            var layer = Assert.Single(childTile.Layers);

            // The point is kept, the second feature is the crossing line
            Assert.Equal(2, layer.Features.Count);

            var line = (LineString)layer.Features[1].Geometry;
            Assert.Equal(2, line.NumPoints);
            Assert.Equal(256, line.Coordinates[0].X, 6);
            Assert.Equal(768, line.Coordinates[1].X, 6);
        }

        /// <summary>
        /// A feature of the parent tile outside of the area of the child tile is dropped.
        /// </summary>
        [Fact]
        public void DropsPointOutsideOfChildWindow()
        {
            var parentTile = new VectorTile(1);
            var layer = new Layer(1) { Name = "test" };

            // The point lies in the right half of the parent tile
            layer.Features.Add(new Feature
            {
                Geometry = GeometryFactory.CreatePoint(new Coordinate(384, 128)),
                Attributes = new AttributesTable(),
            });
            parentTile.Layers.Add(layer);

            var childTile = VectorTileOverzoom.DeriveChild(parentTile, new Tile(4, 2, 15), ParentTile);

            Assert.Empty(childTile.Layers[0].Features);
        }

        /// <summary>
        /// The offset of a child tile that is not the top-left quarter is applied: for the
        /// top-right quarter the point of the left half is dropped and the point of the
        /// right half is shifted by the offset.
        /// </summary>
        [Fact]
        public void AppliesOffsetOfNonTopLeftQuarter()
        {
            var parentTile = new VectorTile(1);
            var layer = new Layer(1) { Name = "test" };
            layer.Features.Add(new Feature
            {
                Geometry = GeometryFactory.CreatePoint(new Coordinate(384, 128)),
                Attributes = new AttributesTable(),
            });
            parentTile.Layers.Add(layer);

            // Top-right quarter: offset 512 in x
            var childTile = VectorTileOverzoom.DeriveChild(parentTile, new Tile(5, 2, 15), ParentTile);

            var point = (Point)Assert.Single(childTile.Layers[0].Features).Geometry;
            Assert.Equal(256, point.Coordinate.X, 6);
            Assert.Equal(256, point.Coordinate.Y, 6);
        }

        /// <summary>
        /// The derivation spans several zoom levels: a child two levels below the parent
        /// (scale 4) is derived in one step.
        /// </summary>
        [Fact]
        public void DerivesChildSeveralZoomLevelsBelow()
        {
            var parentTile = new VectorTile(1);
            var layer = new Layer(1) { Name = "test" };
            layer.Features.Add(new Feature
            {
                Geometry = GeometryFactory.CreatePoint(new Coordinate(32, 32)),
                Attributes = new AttributesTable(),
            });
            parentTile.Layers.Add(layer);

            // (8, 4) at zoom 16 is the top-left quarter of the top-left quarter of (2, 1)
            var childTile = VectorTileOverzoom.DeriveChild(parentTile, new Tile(8, 4, 16), ParentTile);

            var point = (Point)childTile.Layers[0].Features[0].Geometry;
            Assert.Equal(128, point.Coordinate.X, 6);
            Assert.Equal(128, point.Coordinate.Y, 6);
        }

        /// <summary>
        /// The attributes of a derived feature are shared with the feature of the parent
        /// tile, so the derivation allocates no attribute copies.
        /// </summary>
        [Fact]
        public void SharesAttributesWithParentFeature()
        {
            var parentTile = BuildParentTile();
            var childTile = VectorTileOverzoom.DeriveChild(parentTile, new Tile(4, 2, 15), ParentTile);

            Assert.Same(parentTile.Layers[0].Features[0].Attributes, childTile.Layers[0].Features[0].Attributes);
        }

        /// <summary>
        /// A requested tile that is not a child of the provided tile is rejected.
        /// </summary>
        [Fact]
        public void RejectsRequestedTileOutsideOfParentTile()
        {
            Assert.Throws<ArgumentException>(() =>
                VectorTileOverzoom.DeriveChild(BuildParentTile(), new Tile(8, 2, 15), ParentTile));
        }
    }
}
