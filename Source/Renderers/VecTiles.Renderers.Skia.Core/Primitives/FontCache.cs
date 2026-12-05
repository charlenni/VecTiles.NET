using System.Collections.Concurrent;
using SkiaSharp;
using Topten.RichTextKit;
using VecTiles.Common.Exceptions;
using VecTiles.DataSources;

namespace VecTiles.Renderers.Skia.Primitives;

/// <summary>
/// Resolves the font names of a style file to styles for RichTextKit.
///
/// Resolution order per font name ("Noto Sans Bold"):
/// 1. a name resolver set via <see cref="SetFontNameResolver"/> renames the
///    font name before it is resolved (the style attributes of the target
///    name are parsed afterwards); when a label language is set via
///    <see cref="SetLabelLanguage"/>, the renamed name is additionally
///    resolved to an installed family that covers the script of the label
///    language (see <see cref="SetLabelLanguage"/>),
/// 2. font files registered via <see cref="RegisterFontFile"/> or
///    <see cref="RegisterFontDirectory"/>,
/// 3. font files found in the directories added via <see cref="AddFontSearchPath"/>
///    (each directory is scanned once, lazily on first need),
/// 4. font files loaded for a missing font via the source resolver set by
///    <see cref="SetFontSourceResolver"/> (each font name is attempted once),
/// 5. fonts installed on the system,
/// 6. the system default family as last resort.
///
/// <see cref="GetMissingFonts"/> reports the font names of a style file that
/// resolve to the fallback (3), so the user can install them or register
/// matching font files before the map is displayed.
/// </summary>
public static class FontCache
{
    private static readonly Dictionary<(string, string, bool), Topten.RichTextKit.Style> TextStyles = new();
    private static readonly object TextStylesLock = new();

    // Font families registered from font files, keyed by family name
    private static readonly Dictionary<string, List<SKTypeface>> CustomTypefaces = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object CustomTypefacesLock = new();
    private static readonly string[] FontFileExtensions = [".ttf", ".otf", ".ttc"];

    // Directories to search for font files on first need
    private static readonly List<(string Path, bool Recursive)> FontSearchPaths = new();
    private static readonly HashSet<string> ScannedFontSearchPaths = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object FontSearchPathsLock = new();

    // Optional resolver that renames a font name of a style file before it
    // is resolved (e.g. "noto_sans_regular" to "Noto Sans Regular")
    private static Func<string, string?>? FontNameResolver;
    private static readonly object FontNameResolverLock = new();

    // Optional resolver that maps a font name to a source (URL notation of
    // ByteDataSource) from which the font file is loaded on first need
    private static Func<string, string?>? FontSourceResolver;
    private static readonly HashSet<string> AttemptedResolverFonts = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object FontSourceResolverLock = new();

    // Language of the map labels (see SetLabelLanguage); when set, font names
    // are resolved to an installed family that covers the script
    private static string? LabelLanguage;
    private static readonly object LabelLanguageLock = new();

    // Covering family per (label language, family of the style), see
    // FindCoveringFamily
    private static readonly ConcurrentDictionary<(string Language, string Family), string?> CoveringFamilyCache = new();

    /// <summary>
    /// Sets an optional resolver that renames a font name of a style file
    /// (e.g. "noto_sans_regular") to another font name (e.g. "Noto Sans
    /// Regular") before it is resolved. The target name goes through the
    /// usual resolution (registered files, search paths, font source
    /// resolver, system fonts, system default), and its style attributes
    /// (weight, width, italic) are parsed from it, so they must be part of
    /// the target name ("Noto Sans" would lose the bold of "noto_sans_bold").
    /// Returning null or an empty string, or having no resolver set, leaves
    /// the name unchanged. Call with null to remove the resolver again.
    /// </summary>
    public static void SetFontNameResolver(Func<string, string?>? fontNameResolver)
    {
        lock (FontNameResolverLock)
        {
            FontNameResolver = fontNameResolver;
        }

        // Styles already resolved with the previous names must be recalculated
        lock (TextStylesLock)
        {
            TextStyles.Clear();
        }
    }

    /// <summary>
    /// Sets an optional resolver that maps a font name to a source in URL
    /// notation (see <see cref="ByteDataSource.GetBytesAsync"/>), from which
    /// the font file is loaded when the font is neither registered nor
    /// installed on the system. Returning null or an empty string, or having
    /// no resolver set, leaves the font to the usual resolution order
    /// (registered files, search paths, system fonts, system default).
    /// Call with null to remove the resolver again. The resolver should be
    /// free of side effects: it is also consulted by
    /// <see cref="GetMissingFonts"/> to decide whether a font counts as
    /// missing.
    /// </summary>
    public static void SetFontSourceResolver(Func<string, string?>? fontSourceResolver)
    {
        lock (FontSourceResolverLock)
        {
            FontSourceResolver = fontSourceResolver;
            AttemptedResolverFonts.Clear();
        }

        // Styles already resolved to the system default must be recalculated,
        // so fonts loaded through the resolver are taken into account
        lock (TextStylesLock)
        {
            TextStyles.Clear();
        }
    }

    /// <summary>
    /// Sets the language of the map labels, e.g. "ar" or "zh-cn", and so
    /// activates the script-aware font resolution: every font name is then
    /// resolved to an installed family that really covers the script of the
    /// language. The renderer has no per-glyph font fallback, so a label
    /// whose font misses the glyphs renders as tofu — the font must be
    /// chosen by the script of the label language up front.
    ///
    /// The family of the style is kept if it covers a sample text of the
    /// language and a Latin fallback (the localized text fields fall back to
    /// the plain "name" attribute, which is a Latin name for most of the
    /// world). If the family is installed but cannot show the characters, the
    /// first covering family is picked, preferring the regional CJK variant
    /// of the language code (zh-cn → SC, zh-tw → TC, ja → JP, ko → KR), whose
    /// coverage probe cannot tell the variants apart. If the family isn't
    /// installed at all (e.g. a glyph server fontstack name, or a font
    /// provided by the font source resolver), the name is returned unchanged
    /// so the usual resolution applies. Bold is preserved via the name;
    /// italic is dropped, because CJK and Arabic fonts have no italic faces
    /// and their oblique fallbacks often miss the glyphs of the script.
    ///
    /// The language is held globally (like the resolvers set via
    /// <see cref="SetFontNameResolver"/>/<see cref="SetFontSourceResolver"/>);
    /// the language of the last created tile source wins. Call with null to
    /// deactivate the script-aware resolution again.
    /// </summary>
    public static void SetLabelLanguage(string? languageCode)
    {
        lock (LabelLanguageLock)
        {
            LabelLanguage = languageCode;
        }

        CoveringFamilyCache.Clear();

        // Styles already resolved with the previous names must be recalculated
        lock (TextStylesLock)
        {
            TextStyles.Clear();
        }
    }

    /// <summary>
    /// Creates a text style with the first font of the given font name list
    /// that can be resolved, in the order given. Only if none of the names
    /// resolves to a font, the system default family is used as last resort
    /// (see the resolution order in the class description).
    /// </summary>
    /// <param name="styleName">Name of the style, used for error messages.</param>
    /// <param name="names">Font family names to try, in order.</param>
    /// <returns>The created text style.</returns>
    /// <exception cref="FontNotFoundException">No font of the list could be resolved.</exception>
    public static Style? CreateFonts(string styleName, string[] names)
    {
        if (names == null || names.Length == 0)
        {
            throw new FontNotFoundException($"Style '{styleName}': no font name given");
        }

        foreach (var name in names)
        {
            var textStyle = CreateFont(styleName, name, allowSystemDefaultFallback: false);

            if (textStyle != null)
            {
                return textStyle;
            }
        }

        // None of the candidates resolved: fall back to the system default,
        // so labels stay visible even without the styled fonts installed
        var fallbackName = names.FirstOrDefault(name => !string.IsNullOrEmpty(name));

        if (fallbackName == null)
        {
            throw new FontNotFoundException($"Style '{styleName}': no font name given");
        }

        Console.WriteLine(
            $"Style '{styleName}': font(s) '{string.Join("', '", names.Where(name => !string.IsNullOrEmpty(name)).Distinct(StringComparer.OrdinalIgnoreCase))}' not found, " +
            $"labels are drawn with the system default font '{SKTypeface.Default.FamilyName}' instead. " +
            "Install the fonts or register font files via FontCache.AddFontSearchPath/RegisterFontFile/RegisterFontDirectory.");

        return CreateFont(styleName, fallbackName, allowSystemDefaultFallback: true);
    }

    /// <summary>
    /// Clears all cached styles, registered font files, font search paths,
    /// the font name resolver, attempted font source resolutions and the
    /// font source resolver itself, so that fonts registered after a style
    /// was loaded are taken into account on the next style creation.
    /// </summary>
    public static void Reset()
    {
        lock (TextStylesLock)
        {
            TextStyles.Clear();
        }

        lock (CustomTypefacesLock)
        {
            CustomTypefaces.Clear();
        }

        lock (FontSearchPathsLock)
        {
            FontSearchPaths.Clear();
            ScannedFontSearchPaths.Clear();
        }

        lock (FontNameResolverLock)
        {
            FontNameResolver = null;
        }

        lock (FontSourceResolverLock)
        {
            FontSourceResolver = null;
            AttemptedResolverFonts.Clear();
        }

        lock (LabelLanguageLock)
        {
            LabelLanguage = null;
        }

        CoveringFamilyCache.Clear();
    }

    /// <summary>
    /// Registers a single font file (*.ttf, *.otf, *.ttc), so that its family
    /// can be resolved even if it is not installed on the system.
    /// </summary>
    public static void RegisterFontFile(string path)
    {
        var typeface = SKTypeface.FromFile(path)
            ?? throw new FontNotFoundException($"Font file '{path}' could not be loaded");

        AddCustomTypeface(typeface);
    }

    /// <summary>
    /// Registers a font from its file content (*.ttf, *.otf, *.ttc), so that
    /// its family can be resolved even if it is not installed on the system.
    /// </summary>
    public static void RegisterFontData(byte[] data)
    {
        var typeface = SKTypeface.FromStream(new MemoryStream(data))
            ?? throw new FontNotFoundException($"Font data ({data.Length} bytes) could not be loaded");

        AddCustomTypeface(typeface);
    }

    /// <summary>
    /// Registers all font files (*.ttf, *.otf, *.ttc) of a directory, so that
    /// their families can be resolved even if they are not installed on the
    /// system.
    /// </summary>
    /// <returns>The number of registered font files.</returns>
    public static int RegisterFontDirectory(string path, bool searchSubDirectories = true)
    {
        var searchOption = searchSubDirectories ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

        var files = FontFileExtensions
            .SelectMany(extension => Directory.EnumerateFiles(path, $"*{extension}", searchOption))
            .Distinct();

        var count = 0;

        foreach (var file in files)
        {
            try
            {
                RegisterFontFile(file);
                count++;
            }
            catch (FontNotFoundException)
            {
                // Unreadable file: skip it, the remaining files still register
            }
        }

        return count;
    }

    /// <summary>
    /// Adds a directory that is searched for font files (*.ttf, *.otf, *.ttc)
    /// on first need, so that their families can be resolved even if they are
    /// not installed on the system. The directory is scanned once, lazily when
    /// the first font family is missing; already registered families stay
    /// untouched.
    /// </summary>
    public static void AddFontSearchPath(string path, bool searchSubDirectories = true)
    {
        lock (FontSearchPathsLock)
        {
            if (!ScannedFontSearchPaths.Contains(path))
            {
                FontSearchPaths.Add((path, searchSubDirectories));
            }
        }
    }

    /// <summary>
    /// Scans all directories added via <see cref="AddFontSearchPath"/> once and
    /// registers every font file found.
    /// </summary>
    private static void EnsureFontSearchPathsScanned()
    {
        List<(string Path, bool Recursive)> paths;

        lock (FontSearchPathsLock)
        {
            if (FontSearchPaths.Count == 0)
            {
                return;
            }

            paths = new List<(string, bool)>(FontSearchPaths);
        }

        foreach (var (path, recursive) in paths)
        {
            lock (FontSearchPathsLock)
            {
                if (ScannedFontSearchPaths.Contains(path))
                {
                    continue;
                }

                // Marked as scanned before enumerating, so a concurrent call
                // does not scan the same directory twice
                ScannedFontSearchPaths.Add(path);
            }

            if (!Directory.Exists(path))
            {
                continue;
            }

            var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

            var files = FontFileExtensions
                .SelectMany(extension => Directory.EnumerateFiles(path, $"*{extension}", searchOption))
                .Distinct();

            foreach (var file in files)
            {
                try
                {
                    RegisterFontFile(file);
                }
                catch (FontNotFoundException)
                {
                    // Unreadable file: skip it, the remaining files still register
                }
            }
        }
    }

    /// <summary>
    /// Checks which of the given font names (as in the style file) resolve to
    /// a real font, either registered via <see cref="RegisterFontFile"/>/
    /// <see cref="RegisterFontDirectory"/> or installed on the system.
    /// </summary>
    /// <returns>The font names that fall back to the system default family.</returns>
    public static IReadOnlyList<string> GetMissingFonts(IEnumerable<string> fontNames)
    {
        var missing = new List<string>();

        foreach (var name in fontNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            // The resolved name decides whether the font is available; the
            // original name is reported, so it matches the style file. The
            // resolution includes the label language (see
            // ResolveFontNameForRendering), so a font replaced by a covering
            // family is not reported as missing
            var resolvedName = ResolveFontNameForRendering(name);

            var textStyle = new Topten.RichTextKit.Style();
            var family = resolvedName.CreateFontWidth(ref textStyle)
                .CreateFontWeight(ref textStyle)
                .CreateFontItalic(ref textStyle);

            // A font that the font source resolver can provide from a source
            // is loaded on first use and is therefore not missing
            if (!IsAvailable(family) && !CanResolveFontSource(resolvedName))
            {
                missing.Add(name);
            }
        }

        return missing;
    }

    /// <summary>
    /// Writes all missing font names to the console, so that the user knows
    /// which fonts to install or which font files to register.
    /// </summary>
    public static void ReportMissingFonts(string styleName, IEnumerable<string> fontNames)
    {
        var missing = GetMissingFonts(fontNames);

        if (missing.Count == 0)
        {
            return;
        }

        Console.WriteLine($"Style '{styleName}': font(s) not found, labels are drawn with the system default font instead:");
        foreach (var name in missing)
        {
            Console.WriteLine($"  {name}");
        }
        Console.WriteLine("Install the fonts or register font files via FontCache.AddFontSearchPath/RegisterFontFile/RegisterFontDirectory.");
    }

    /// <summary>
    /// Resolves a custom registered typeface for the given family and style
    /// attributes. Called by the font mapper before falling back to system
    /// fonts.
    /// </summary>
    internal static bool TryGetCustomTypeface(string? fontFamily, int fontWeight, bool fontItalic, out SKTypeface typeface)
    {
        typeface = null!;

        if (string.IsNullOrEmpty(fontFamily))
        {
            return false;
        }

        EnsureFontSearchPathsScanned();

        lock (CustomTypefacesLock)
        {
            if (!CustomTypefaces.TryGetValue(fontFamily, out var candidates))
            {
                return false;
            }

            typeface = SelectTypeface(candidates, fontWeight, fontItalic);
            return true;
        }
    }

    private static void AddCustomTypeface(SKTypeface typeface)
    {
        lock (CustomTypefacesLock)
        {
            if (!CustomTypefaces.TryGetValue(typeface.FamilyName, out var list))
            {
                list = new List<SKTypeface>();
                CustomTypefaces[typeface.FamilyName] = list;
            }

            // Multiple files of the same family may be registered (e.g. all
            // weights of Noto Sans); keep each face only once
            if (!list.Any(t => t.FontWeight == typeface.FontWeight
                && t.FontWidth == typeface.FontWidth
                && t.FontSlant == typeface.FontSlant))
            {
                list.Add(typeface);
            }
        }
    }

    private static bool IsAvailable(string family)
    {
        // Font search paths are scanned on first need, so that font files of
        // added directories are found before falling back to the system fonts
        EnsureFontSearchPathsScanned();

        lock (CustomTypefacesLock)
        {
            if (CustomTypefaces.ContainsKey(family))
            {
                return true;
            }
        }

        var typeface = SKFontManager.Default.MatchFamily(family);
        return typeface != null && typeface.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase);
    }

    private static SKTypeface SelectTypeface(List<SKTypeface> candidates, int fontWeight, bool fontItalic)
    {
        var slant = fontItalic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;

        // Exact match of weight and slant
        var match = candidates.FirstOrDefault(t => t.FontWeight == fontWeight && t.FontSlant == slant);

        // Any face with the requested slant, closest in weight
        match ??= candidates
            .Where(t => t.FontSlant == slant)
            .OrderBy(t => Math.Abs(t.FontWeight - fontWeight))
            .FirstOrDefault();

        // Any face at all, closest in weight
        match ??= candidates.OrderBy(t => Math.Abs(t.FontWeight - fontWeight)).First();

        return match;
    }

    private static Topten.RichTextKit.Style? CreateFont(string styleName, string fontName,
        bool allowSystemDefaultFallback = true)
    {
        if (string.IsNullOrEmpty(fontName))
        {
            return null;
        }

        fontName = ResolveFontNameForRendering(fontName);

        var key = (styleName, fontName, allowSystemDefaultFallback);

        lock (TextStylesLock)
        {
            if (TextStyles.TryGetValue(key, out var textStyle))
            {
                return textStyle;
            }
        }

        // A font that is neither registered nor installed may be loadable via
        // the font source resolver before it is resolved to the system default
        TryLoadFontFromResolver(fontName);

        lock (TextStylesLock)
        {
            if (TextStyles.TryGetValue(key, out var textStyle))
            {
                return textStyle;
            }

            textStyle = new Topten.RichTextKit.Style();

            var fontFamilyName = fontName.CreateFontWidth(ref textStyle)
                .CreateFontWeight(ref textStyle)
                .CreateFontItalic(ref textStyle);

            // Since registered font files are resolved by the font mapper, the
            // family name is kept as is; unknown families return null here, so
            // the next candidate of the font name list can be tried. Only the
            // last resort (see CreateFonts) falls back to the system default,
            // so labels stay visible even without the styled fonts installed
            if (!IsAvailable(fontFamilyName))
            {
                if (!allowSystemDefaultFallback)
                {
                    return null;
                }

                fontFamilyName = SKTypeface.Default.FamilyName;
            }

            textStyle.FontFamily = fontFamilyName;

            TextStyles.Add(key, textStyle);

            return textStyle;
        }
    }

    /// <summary>
    /// Returns the renamed font name for the given name, or the name itself
    /// if no name resolver is set, it returns null or an empty string, or it
    /// fails (see <see cref="SetFontNameResolver"/>).
    /// </summary>
    private static string ResolveFontName(string fontName)
    {
        Func<string, string?>? nameResolver;

        lock (FontNameResolverLock)
        {
            nameResolver = FontNameResolver;
        }

        if (nameResolver is null)
        {
            return fontName;
        }

        try
        {
            var resolvedName = nameResolver(fontName);
            return string.IsNullOrWhiteSpace(resolvedName) ? fontName : resolvedName;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Could not rename the font name '{fontName}': {ex.Message}");
            return fontName;
        }
    }

    /// <summary>
    /// Returns the font name renamed by the name resolver (see
    /// <see cref="ResolveFontName"/>) and, when a label language is set (see
    /// <see cref="SetLabelLanguage"/>), resolved to an installed family that
    /// covers the script of the label language (see
    /// <see cref="FindCoveringFamily"/>). Used for rendering and for the
    /// missing font check, so both decide on the same font.
    /// </summary>
    private static string ResolveFontNameForRendering(string fontName)
    {
        fontName = ResolveFontName(fontName);

        string? languageCode;

        lock (LabelLanguageLock)
        {
            languageCode = LabelLanguage;
        }

        if (languageCode is null)
        {
            return fontName;
        }

        var sample = SampleFor(languageCode);

        if (sample is null)
        {
            return fontName;
        }

        // Bold is preserved via the name, so the weight parsing of the
        // resolved name keeps the bold of the style
        var bold = fontName.Contains("Bold", StringComparison.OrdinalIgnoreCase);
        var family = FontFamilyOfName(fontName);

        var covering = CoveringFamilyCache.GetOrAdd((languageCode, family), _ =>
            FindCoveringFamily(family, sample, VariantFamilies(languageCode)));

        if (covering is null)
        {
            return fontName;
        }

        return bold ? $"{covering} Bold" : covering;
    }

    /// <summary>
    /// Sample text per language code, used to probe installed fonts for
    /// coverage of the script. Languages without an entry keep the fonts of
    /// the style unchanged (Latin scripts are covered by any map label font).
    /// </summary>
    private static readonly Dictionary<string, string> LanguageSamples = new()
    {
        ["ar"] = "مسجد",
        ["he"] = "שלום",
        ["ja"] = "日本の地名",
        ["ko"] = "한국의 지명",
        ["zh"] = "中文地名",
        ["ru"] = "Москва",
        ["el"] = "Αθήνα",
        ["th"] = "กรุงเทพ",
        ["hi"] = "दिल्ली",
    };

    /// <summary>
    /// The text fields fall back to the plain "name" attribute when the
    /// localized name is missing, which is a Latin name for most of the
    /// world. The resolved font must cover Latin too, so the coverage probe
    /// includes this text as well.
    /// </summary>
    private const string LatinSample = "Zürich";

    /// <summary>
    /// Families that are commonly installed and cover a non-Latin script;
    /// probed in this order before all remaining installed families.
    /// </summary>
    private static readonly string[] KnownFamilies =
    [
        "Noto Sans CJK JP",
        "Noto Sans CJK SC",
        "Noto Sans CJK TC",
        "Noto Sans CJK KR",
        "Noto Sans Arabic",
        "Noto Sans Hebrew",
        "Noto Sans Thai",
        "Noto Sans Devanagari",
        "DejaVu Sans",
        "Droid Sans Fallback",
    ];

    /// <summary>
    /// Returns the sample text of the language, falling back from a regional
    /// code ("zh-cn") to its primary subtag ("zh").
    /// </summary>
    private static string? SampleFor(string languageCode)
    {
        if (LanguageSamples.TryGetValue(languageCode, out var sample))
        {
            return sample;
        }

        return LanguageSamples.GetValueOrDefault(languageCode.Split('-')[0].ToLowerInvariant());
    }

    /// <summary>
    /// The CJK fonts cover each other's code points to a large extent, so the
    /// coverage probe cannot tell the regional variants apart — but their
    /// glyph shapes differ and a Japanese font misses some simplified
    /// characters (e.g. 门). For Chinese labels the subtag of the language
    /// code therefore decides which CJK family is tried before the family of
    /// the style, so a style font of the wrong variant is replaced.
    /// </summary>
    private static string[] VariantFamilies(string languageCode)
    {
        var parts = languageCode.ToLowerInvariant().Split('-');
        if (parts[0] != "zh")
        {
            return [];
        }

        var traditional = parts.Any(part => part is "hant" or "tw" or "hk" or "mo");
        return [traditional ? "Noto Sans CJK TC" : "Noto Sans CJK SC"];
    }

    /// <summary>
    /// Strips the style attributes from a font name (e.g. "Noto Sans Bold"
    /// or "noto_sans_regular") to get the family name for the coverage probe.
    /// </summary>
    private static string FontFamilyOfName(string fontName)
    {
        var style = new Topten.RichTextKit.Style();
        var family = fontName.Replace('_', ' ');

        return family.CreateFontWidth(ref style)
            .CreateFontWeight(ref style)
            .CreateFontItalic(ref style);
    }

    /// <summary>
    /// Returns the first installed family that covers the sample text and the
    /// Latin fallback, preferring the variant families of the language, then
    /// the given family, then the known families, then all installed
    /// families. Returns null if the given family isn't installed at all (so
    /// the usual font resolution of the renderer applies) or if no installed
    /// family covers the texts.
    /// </summary>
    private static string? FindCoveringFamily(string preferredFamily, string sample, string[] variantFamilies)
    {
        // SKTypeface.FromFamilyName returns the system default for unknown
        // families, so "installed" is detected against the families of the
        // font manager. The comparison ignores the case, so glyph server
        // fontstack names ("noto_sans_regular") count as their installed
        // family ("Noto Sans") instead of falling through to the system
        // default, which may not cover the script
        if (!SKFontManager.Default.GetFontFamilies()
                .Any(f => string.Equals(f, preferredFamily, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        foreach (var family in CandidateFamilies(preferredFamily, variantFamilies))
        {
            using var typeface = SKTypeface.FromFamilyName(family);

            if (!string.Equals(typeface.FamilyName, family, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using var font = new SKFont(typeface, 12f);

            if (font.ContainsGlyphs(sample) && font.ContainsGlyphs(LatinSample))
            {
                return typeface.FamilyName;
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateFamilies(string preferredFamily, string[] variantFamilies)
    {
        foreach (var family in variantFamilies)
        {
            yield return family;
        }

        yield return preferredFamily;

        foreach (var family in KnownFamilies)
        {
            yield return family;
        }

        foreach (var family in SKFontManager.Default.GetFontFamilies())
        {
            yield return family;
        }
    }

    /// <summary>
    /// Checks whether the font source resolver (see
    /// <see cref="SetFontSourceResolver"/>) can provide a source for the
    /// given font name. Only the source is asked for; the font itself is
    /// loaded on first use (see <see cref="TryLoadFontFromResolver"/>).
    /// </summary>
    private static bool CanResolveFontSource(string fontName)
    {
        Func<string, string?>? resolver;

        lock (FontSourceResolverLock)
        {
            resolver = FontSourceResolver;
        }

        if (resolver is null || string.IsNullOrWhiteSpace(fontName))
        {
            return false;
        }

        try
        {
            return !string.IsNullOrWhiteSpace(resolver(fontName));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Could not resolve a source for font '{fontName}': {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Loads a font file via the font source resolver, if a resolver is set,
    /// the font was not attempted before and it is still missing after the
    /// usual resolution. A failure of the resolver or of the download is
    /// reported to the console and leaves the font to the system default, so
    /// labels stay visible even if the font cannot be loaded.
    /// </summary>
    private static void TryLoadFontFromResolver(string fontName)
    {
        Func<string, string?>? resolver;

        lock (FontSourceResolverLock)
        {
            resolver = FontSourceResolver;
        }

        if (resolver is null || string.IsNullOrWhiteSpace(fontName))
        {
            return;
        }

        // Font search paths are scanned on first need, so font files of added
        // directories are found before consulting the resolver
        EnsureFontSearchPathsScanned();

        // The resolver receives the font name as renamed via
        // SetFontNameResolver, if a name resolver is set, or as in the style
        // file (e.g. "Noto Sans Bold"); the family without style attributes
        // decides whether the font is really missing
        var probeStyle = new Topten.RichTextKit.Style();
        var family = fontName.CreateFontWidth(ref probeStyle)
            .CreateFontWeight(ref probeStyle)
            .CreateFontItalic(ref probeStyle);

        if (IsAvailable(family))
        {
            return;
        }

        lock (FontSourceResolverLock)
        {
            // Only one attempt per font name, even if it stays unsuccessful
            if (!AttemptedResolverFonts.Add(fontName))
            {
                return;
            }
        }

        string? source;

        try
        {
            source = resolver(fontName);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Could not resolve a source for font '{fontName}': {ex.Message}");
            return;
        }

        if (string.IsNullOrWhiteSpace(source))
        {
            return;
        }

        try
        {
            var bytes = ByteDataSource.GetBytesAsync(source).GetAwaiter().GetResult();
            RegisterFontData(bytes);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Could not load font '{fontName}' from '{source}': {ex.Message}");
        }
    }

    private static string CreateFontWidth(this string fontName, ref Style textStyle)
    {
        fontName = fontName.CheckForFontWidth(ref textStyle, SKFontStyleWidth.UltraCondensed)
            .CheckForFontWidth(ref textStyle, SKFontStyleWidth.ExtraCondensed)
            .CheckForFontWidth(ref textStyle, SKFontStyleWidth.Condensed)
            .CheckForFontWidth(ref textStyle, SKFontStyleWidth.SemiCondensed)
            .CheckForFontWidth(ref textStyle, SKFontStyleWidth.Normal)
            .CheckForFontWidth(ref textStyle, SKFontStyleWidth.SemiExpanded)
            .CheckForFontWidth(ref textStyle, SKFontStyleWidth.Expanded)
            .CheckForFontWidth(ref textStyle, SKFontStyleWidth.ExtraExpanded)
            .CheckForFontWidth(ref textStyle, SKFontStyleWidth.UltraExpanded);

        return fontName.Replace("  ", " ").Trim();
    }

    private static string CheckForFontWidth(this string fontName, ref Style textStyle, SKFontStyleWidth width)
    {
        if (fontName.Contains(width.ToString(), System.StringComparison.InvariantCultureIgnoreCase))
        {
            textStyle.FontWidth = width;
            fontName = fontName.Replace(width.ToString(), "", System.StringComparison.InvariantCultureIgnoreCase);
        }

        return fontName;
    }

    private static string CreateFontWeight(this string fontName, ref Style textStyle)
    {
        fontName = fontName.CheckForFontWeight(ref textStyle, "regular", 400)
            .CheckForFontWeight(ref textStyle, "invisible", 0)
            .CheckForFontWeight(ref textStyle, "thin", 100)
            .CheckForFontWeight(ref textStyle, "extralight", 200)
            .CheckForFontWeight(ref textStyle, "light", 300)
            .CheckForFontWeight(ref textStyle, "normal", 400)
            .CheckForFontWeight(ref textStyle, "medium", 500)
            .CheckForFontWeight(ref textStyle, "semibold", 600)
            .CheckForFontWeight(ref textStyle, "bold", 700)
            .CheckForFontWeight(ref textStyle, "textrabold", 800)
            .CheckForFontWeight(ref textStyle, "black", 900)
            .CheckForFontWeight(ref textStyle, "extrablack", 1000);

        return fontName.Replace("  ", " ").Trim();
    }

    private static string CheckForFontWeight(this string fontName, ref Style textStyle, string name, int weight)
    {
        if (fontName.Contains(name, System.StringComparison.InvariantCultureIgnoreCase))
        {
            textStyle.FontWeight = weight;
            fontName = fontName.Replace(name, "", System.StringComparison.InvariantCultureIgnoreCase);
        }

        return fontName;
    }

    private static string CreateFontItalic(this string fontName, ref Style textStyle)
    {
        if (fontName.Contains("italic", System.StringComparison.InvariantCultureIgnoreCase))
        {
            textStyle.FontItalic = true;
            fontName = fontName.Replace("italic", "", System.StringComparison.InvariantCultureIgnoreCase);
        }

        return fontName.Replace("  ", " ").Trim();
    }
}
