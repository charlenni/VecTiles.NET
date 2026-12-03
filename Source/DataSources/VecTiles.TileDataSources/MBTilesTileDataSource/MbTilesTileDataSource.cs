using System.Globalization;
using BruTile;
using BruTile.Predefined;
using SQLite;
using VecTiles.Common.Compression;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.DataSources.MbTiles.Tables;

namespace VecTiles.DataSources.MbTiles;

/// <summary>
/// An <see cref="ITileDataSource"/> implementation for Mapbox SQLite database files
/// </summary>
public class MbTilesTileDataSource : ITileDataSource
{
    private readonly SQLiteConnectionString _connectionString;
    private readonly Dictionary<int, Common.Primitives.TileRange>? _tileRange;

    ///  <summary>
    /// 
    ///  </summary>
    ///  <param name="connectionString">The connection string to the mbtiles file</param>
    ///  <param name="schema">The TileSchema of the mbtiles file. If this parameter is set the schema information
    ///  within the mbtiles file will be ignored. </param>
    ///  <param name="type">BaseLayer or Overlay</param>
    ///  <param name="determineZoomLevelsFromTilesTable">When 'determineZoomLevelsFromTilesTable' is true the zoom levels
    ///  will be determined from the available tiles in the 'tiles' table. This operation can take long if there are many tiles in
    ///  the 'tiles' table. When 'determineZoomLevelsFromTilesTable' is false the zoom levels will be read from the metadata table
    /// (by reading 'zoomMin' and 'zoomMax'). If there are no zoom levels specified in the metadata table the GlobalSphericalMercator
    /// default levels are assumed. This parameter will have no effect if the schema is passed in as argument. The default is false.</param>
    ///  <param name="determineTileRangeFromTilesTable">In some cases not all tiles specified by the schema are present in each
    ///  level. When 'determineTileRangeFromTilesTable' is 'true' the range of tiles available for each level is determined
    ///  by the tiles present for each level in the 'tiles' table. The advantage is that requests can be faster because they do not have to
    ///  go to the database if they are outside the TileRange. The downside is that for large files it can take long to read the TileRange
    ///  from the tiles table. The default is false.</param>
    ///  <param name="styleKind">The style to use for the rendering</param>
    ///  <param name="styleProviderName">the name of the style's provider name</param>
    public MbTilesTileDataSource(SQLiteConnectionString connectionString,
        ITileSchema? schema = null,
        MbTilesType type = MbTilesType.None,
        bool determineZoomLevelsFromTilesTable = false,
        bool determineTileRangeFromTilesTable = false)
    {
        if (!File.Exists(connectionString.DatabasePath))
            throw new FileNotFoundException($"The mbtiles file does not exist: '{connectionString.DatabasePath}'", connectionString.DatabasePath);

        _connectionString = connectionString;

        using var connection = new SQLiteConnection(connectionString);

        Schema = schema ?? ReadSchemaFromDatabase(connection, determineZoomLevelsFromTilesTable);
        Scheme = Schema.YAxis == YAxis.OSM ? Scheme.Xyz : Scheme.Tms;

        // If we have Pbf or Mlt as format, then we have a vector source type. In all other cases 
        // it is a raster source type.
        if (Enum.TryParse<MbTilesFormat>(Schema.Format, true, out var format))
        {
            Format = format;
            SourceType = format is MbTilesFormat.Pbf or MbTilesFormat.Mlt ? SourceType.Vector : SourceType.Raster;
        }
        else
        {
            Format = MbTilesFormat.Png;
            SourceType = SourceType.Raster;
        }
        
        MinZoom = Schema.Resolutions.Keys.Min();
        MaxZoom = Schema.Resolutions.Keys.Max();
        Type = type == MbTilesType.None ? ReadType(connection) : type;
        Version = ReadString(connection, "version");
        Attribution = ReadString(connection, "attribution");
        Description = ReadString(connection, "description");
        Name = ReadString(connection, "name");
        Json = ReadString(connection, "json");
        Compression = ReadString(connection, "compression");
        Center = ReadCenter(connection, out var centerZoom);
        CenterZoom = centerZoom;

        if (determineTileRangeFromTilesTable)
        {
            // The tile range should be based on the tiles actually present.
            var zoomLevelsFromDatabase = Schema.Resolutions.Select(r => r.Key);
            _tileRange = ReadTileRangeForEachLevelFromTilesTable(connection, zoomLevelsFromDatabase);
        }
    }

    ///  <summary>
    ///  Initializes a new instance of the <see cref="MbTilesTileDataSource"/> class based on the specified database file.
    ///  </summary>
    ///  <param name="path">Path to the mbtiles file</param>
    ///  <param name="schema">The TileSchema of the mbtiles file. If this parameter is set the schema information
    ///  within the mbtiles file will be ignored.</param>
    ///  <param name="type">BaseLayer or Overlay</param>
    ///  <param name="determineZoomLevelsFromTilesTable">When 'determineZoomLevelsFromTilesTable' is true the zoom levels
    ///  will be determined from the available tiles in the 'tiles' table. This operation can take long if there are many tiles in
    ///  the 'tiles' table. When 'determineZoomLevelsFromTilesTable' is false the zoom levels will be read from the metadata table
    /// (by reading 'zoomMin' and 'zoomMax'). If there are no zoom levels specified in the metadata table the GlobalSphericalMercator
    /// default levels are assumed. This parameter will have no effect if the schema is passed in as argument. The default is false.</param>
    ///  <param name="determineTileRangeFromTilesTable">In some cases not all tiles specified by the schema are present in each
    ///  level. When 'determineTileRangeFromTilesTable' is 'true' the range of tiles available for each level is determined
    ///  by the tiles present for each level in the 'tiles' table. The advantage is that requests can be faster because they do not have to
    ///  go to the database if they are outside the TileRange. The downside is that for large files it can take long to read the TileRange
    ///  from the tiles table. The default is false.</param>
    public MbTilesTileDataSource(string path,
        ITileSchema? schema = null,
        MbTilesType type = MbTilesType.None,
        bool determineZoomLevelsFromTilesTable = false,
        bool determineTileRangeFromTilesTable = false) 
        : this(new SQLiteConnectionString(path, (SQLiteOpenFlags)1, false), schema, type, determineZoomLevelsFromTilesTable, determineTileRangeFromTilesTable)
    {
    }

    /// <summary>
    /// Checks whether the given first bytes of a source are the magic number of a
    /// SQLite database, the container format of MBTiles files, so the factory can
    /// detect the container format from the content of a source instead of its scheme
    /// </summary>
    /// <param name="header">The first bytes of the source</param>
    /// <returns>True when the bytes start with the SQLite magic number</returns>
    public static bool MatchesHeader(ReadOnlySpan<byte> header) =>
        header.Length >= 16 && header[..16].SequenceEqual("SQLite format 3\0"u8);

    /// <summary>
    /// Type of MBTiles file
    /// </summary>
    public MbTilesType Type { get; }

    /// <summary>
    /// Tile format of the MBTiles file (from the format entry of the metadata table)
    /// </summary>
    public MbTilesFormat Format { get; }

    /// <summary>
    /// Version of MBTiles files content
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Description for MBTiles file content
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// JSON string containing extra information about MBTiles file content
    /// </summary>
    public string Json { get; }

    /// <summary>
    /// Compression type of MBTiles file
    /// </summary>
    public string Compression { get; }

    /// <summary>
    /// TileSchema of MBTiles file content
    /// </summary>
    public ITileSchema Schema { get; }

    /// <summary>
    /// Name of MBTiles file content
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Attribution for MBTiles file content
    /// </summary>
    public string Attribution { get; set; }

    ///  <summary>
    ///  Minimum zoom level of the MBTiles file content
    ///  </summary>
    public int MinZoom { get; private set; }

    ///  <summary>
    ///  Maximum zoom level of the MBTiles file content
    ///  </summary>
    public int MaxZoom { get; private set; }

    ///  <summary>
    ///  Center of the MBTiles file content as longitude/latitude, read from the
    ///  'center' metadata entry or, if absent, derived from the 'bounds' metadata
    ///  entry. Empty if neither is available.
    ///  </summary>
    public float[] Center { get; private set; } = [];

    ///  <summary>
    ///  Zoom level of the MBTiles file content, read from the 'center' metadata
    ///  entry, null if not specified there.
    ///  </summary>
    public float? CenterZoom { get; private set; }

    ///  <summary>
    ///  Source type of the MBTiles file content, vector for Pbf format, raster otherwise
    ///  </summary>
    public SourceType SourceType { get; private set; }

    ///  <summary>
    ///  Tile scheme of the MBTiles file content, based on the Y axis of the schema
    ///  </summary>
    public Scheme Scheme { get; }

    /// <summary>
    /// Get binary data for tile from database
    /// </summary>
    /// <param name="tileInfo">Tile to get binary data for</param>
    /// <returns>Task which returns binary data</returns>
    public async Task<byte[]?> GetTileAsync(Tile tile)
    {
        tile = Schema.YAxis == YAxis.OSM ? tile : tile.InvertY();

        if (!IsTileIndexValid(tile))
            return null;

        byte[] result;

        try
        {
            var cn = new SQLiteAsyncConnection(_connectionString);
            {
                var sql = "SELECT tile_data FROM tiles WHERE zoom_level=? AND tile_row=? AND tile_column=?;";
                result = await cn.ExecuteScalarAsync<byte[]>(sql, tile.Zoom, tile.Y, tile.X).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
            return null;
        }

        // Compression is a responsibility of the container, so gzipped tiles are decompressed
        // here and the tile converters always receive uncompressed data
        return result == null || result.Length == 0 ? null : GZip.DecompressIfGZipped(result);
    }

    private static ITileSchema ReadSchemaFromDatabase(SQLiteConnection connection, bool determineZoomLevelsFromTilesTable)
    {
        // ReadZoomLevels can return null. This is no problem. GlobalSphericalMercator will initialize with default values
        var zoomLevels = ReadZoomLevels(connection);
        var format = ReadFormat(connection);
        var extent = ReadExtent(connection);
        var yaxis = ReadYAxis(connection);

        if (determineZoomLevelsFromTilesTable)
            zoomLevels = ReadZoomLevelsFromTilesTable(connection);

        return new GlobalSphericalMercator(format.ToString(), yaxis, zoomLevels, extent: extent);
    }

    private static int[]? ReadZoomLevels(SQLiteConnection connection)
    {
        var zoomMin = ReadInt(connection, "minzoom");
        if (zoomMin == null)
            return null;
        var zoomMax = ReadInt(connection, "maxzoom");
        if (zoomMax == null)
            return null;

        var length = zoomMax.Value - zoomMin.Value + 1;
        var levels = new int[length];
        for (var i = 0; i < length; i++)
            levels[i] = i + zoomMin.Value;

        return levels;
    }

    private static string ReadString(SQLiteConnection connection, string name)
    {
        const string sql = "SELECT value FROM metadata WHERE name=?;";

        try
        {
            return connection.ExecuteScalar<string>(sql, name);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static int? ReadInt(SQLiteConnection connection, string name)
    {
        const string sql = "SELECT value FROM metadata WHERE name=?;";

        try
        {
            return connection.ExecuteScalar<int?>(sql, name);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static YAxis ReadYAxis(SQLiteConnection connection)
    {
        const string sql = "SELECT value FROM metadata WHERE name=?;";

        try
        {
            var schemeString = connection.ExecuteScalar<string>(sql, "scheme");

            if (schemeString.Equals("XYZ", StringComparison.CurrentCultureIgnoreCase))
                return YAxis.OSM;

            return YAxis.TMS;
        }
        catch (Exception)
        {
            return YAxis.TMS;
        }
    }
    
    private static Extent ReadExtent(SQLiteConnection connection)
    {
        const string sql = "SELECT value FROM metadata WHERE name=?;";

        try
        {
            var extentString = connection.ExecuteScalar<string>(sql, "bounds");
            var components = extentString.Split(',');
            var extent = new Extent(
                double.Parse(components[0], NumberFormatInfo.InvariantInfo),
                double.Parse(components[1], NumberFormatInfo.InvariantInfo),
                double.Parse(components[2], NumberFormatInfo.InvariantInfo),
                double.Parse(components[3], NumberFormatInfo.InvariantInfo)
                );

            return ToMercator(extent);

        }
        catch (Exception)
        {
            return new Extent(-20037508.342789, -20037508.342789, 20037508.342789, 20037508.342789);
        }
    }

    private static float[] ReadCenter(SQLiteConnection connection, out float? centerZoom)
    {
        centerZoom = null;

        var centerString = ReadString(connection, "center");
        if (!string.IsNullOrEmpty(centerString))
        {
            var components = centerString.Split(',');
            if (components.Length >= 2)
            {
                if (components.Length >= 3 && float.TryParse(components[2], NumberStyles.Float, NumberFormatInfo.InvariantInfo, out var zoom))
                    centerZoom = zoom;

                if (TryParseCoordinate(components[0], out var lon) && TryParseCoordinate(components[1], out var lat))
                    return [lon, lat];
            }
        }

        // No or unusable center: derive it from the midpoint of the bounds
        var boundsString = ReadString(connection, "bounds");
        var bounds = boundsString.Split(',');
        if (bounds.Length == 4 &&
            TryParseCoordinate(bounds[0], out var minX) && TryParseCoordinate(bounds[1], out var minY) &&
            TryParseCoordinate(bounds[2], out var maxX) && TryParseCoordinate(bounds[3], out var maxY))
        {
            return [(minX + maxX) / 2f, (minY + maxY) / 2f];
        }

        return [];
    }

    private static bool TryParseCoordinate(string component, out float value)
    {
        return float.TryParse(component.Trim(), NumberStyles.Float, NumberFormatInfo.InvariantInfo, out value);
    }

    private static int[] ReadZoomLevelsFromTilesTable(SQLiteConnection connection)
    {
        // Note: This can be slow
        var sql = "SELECT DISTINCT zoom_level AS level FROM tiles";
        var zoomLevelsObjects = connection.Query<ZoomLevel>(sql);
        var zoomLevels = zoomLevelsObjects.Select(z => z.Level).ToArray();

        return zoomLevels;
    }

    private static Dictionary<int, Common.Primitives.TileRange> ReadTileRangeForEachLevelFromTilesTable(SQLiteConnection connection, IEnumerable<int> zoomLevels)
    {
        var tableName = "tiles";
        var tileRange = new Dictionary<int, Common.Primitives.TileRange>();

        foreach (var zoomLevel in zoomLevels)
        {
            var sql = $"SELECT MIN(tile_column) AS tc_min, max(tile_column) AS tc_max, min(tile_row) AS tr_min, max(tile_row) AS tr_max FROM {tableName} WHERE zoom_level = {zoomLevel};";
            var rangeForLevel = connection.Query<ZoomLevelMinMax>(sql).First();
            tileRange.Add(zoomLevel, rangeForLevel.ToTileRange(zoomLevel));
        }

        return tileRange;
    }

    private static MbTilesFormat ReadFormat(SQLiteConnection connection)
    {
        var sql = "SELECT value FROM metadata WHERE name='format';";
        var formatString = connection.ExecuteScalar<string>(sql);

        if (Enum.TryParse<MbTilesFormat>(formatString, true, out var format))
            return format;

        // MLT files use the mime type 'application/vnd.maplibre-tile' as their format
        if (string.Equals(formatString, "application/vnd.maplibre-tile", StringComparison.OrdinalIgnoreCase))
            return MbTilesFormat.Mlt;

        return MbTilesFormat.Png;
    }

    private static MbTilesType ReadType(SQLiteConnection connection)
    {
        var sql = "SELECT value FROM metadata WHERE name='type';";
        var typeString = connection.ExecuteScalar<string>(sql);

        if (Enum.TryParse<MbTilesType>(typeString, true, out var type))
            return type;

        return MbTilesType.BaseLayer;
    }

    private static Extent ToMercator(Extent extent)
    {
        var minX = extent.MinX;
        var minY = extent.MinY;
        ToMercator(ref minX, ref minY);

        var maxX = extent.MaxX;
        var maxY = extent.MaxY;
        ToMercator(ref maxX, ref maxY);

        return new Extent(minX, minY, maxX, maxY);
    }

    private static void ToMercator(ref double mercatorXLon, ref double mercatorYLat)
    {
        if (Math.Abs(mercatorXLon) > 180 || Math.Abs(mercatorYLat) > 90)
            return;

        var num = mercatorXLon * 0.017453292519943295;
        var x = 6378137.0 * num;
        var a = mercatorYLat * 0.017453292519943295;

        mercatorXLon = x;
        mercatorYLat = 3189068.5 * Math.Log((1.0 + Math.Sin(a)) / (1.0 - Math.Sin(a)));
    }

    private bool IsTileIndexValid(Tile tile)
    {
        if (_tileRange == null)
            return true;

        // This is an optimization that makes use of an additional 'map' table which is not part of the spec
        if (_tileRange.TryGetValue(tile.Zoom, out var tileRange))
            return tileRange.XMin <= tile.X && tile.X <= tileRange.XMax &&
                tileRange.YMin <= tile.Y && tile.Y <= tileRange.YMax;

        return false;
    }

    ///  <summary>
    ///  Get binary data for a non-tiled source in URL notation. Not supported for this data source.
    ///  </summary>
    ///  <param name="source">Source as URL string</param>
    ///  <returns>Task which returns binary data</returns>
    ///  <exception cref="NotImplementedException">Always thrown, because this data source does not provide this method</exception>
    public Task<byte[]?> GetBytesAsync(string source)
    {
        throw new NotImplementedException();
    }
}
