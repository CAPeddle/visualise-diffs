using System.Globalization;
using System.Text;
using Vdiff.Core.Git;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Vdiff.Core.Config;

/// <summary>What <see cref="ConfigLoader.Load"/> found: the settings of the run and the stdout note to print, if any.</summary>
/// <param name="Note">A fixed, LF-terminated stdout line, or null when there is nothing to say.</param>
public sealed record ConfigLoadResult(EffectiveConfig Config, string? Note);

/// <summary>
/// Reads <c>.visualise-diffs.yml</c> from the base commit's exported tree and nowhere else (D-03): a PR must
/// not change how its own diff is drawn, so the head tree and the working tree never reach the settings.
/// The file is parsed strictly into <see cref="VdiffConfig"/>: an unknown key, a wrong value type or
/// malformed YAML exits 1 with a fixed message (D-04). Messages carry a category and a position, or a key
/// name for a value rule, and never a key text or value from the file, nor the parser's own message
/// (T-04-03). The command line's lists extend the file's (D-05).
/// </summary>
public static class ConfigLoader
{
    /// <summary>The path of the config file at the root of the base tree.</summary>
    public const string FileName = ".visualise-diffs.yml";

    /// <summary>The largest config file read, in bytes (T-04-02).</summary>
    public const int MaxConfigBytes = 65536;

    /// <summary>The unresolved-share limit used when the config gives none (research A2).</summary>
    public const decimal DefaultMaxUnresolvedShare = 0.25m;

    /// <summary>Printed on stdout when the base commit has no config file. Fixed text; LF-terminated.</summary>
    public const string NoConfigLine =
        "vdiff: config: no .visualise-diffs.yml in the base commit, built-in defaults applied\n";

    static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    // No IgnoreUnmatchedProperties: an unknown key fails. Typed deserialisation into VdiffConfig only, so no
    // tag in the file can instantiate another type (T-04-02).
    static readonly IDeserializer Yaml = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .Build();

    /// <summary>
    /// The settings of a run: the config file of the base tree (read from <paramref name="baseExport"/>'s root)
    /// merged with the command line's lists. A tree without the file gives the defaults and
    /// <see cref="NoConfigLine"/>. A file that is in the tree but was not exported is an error, never a
    /// silent fall back to defaults (D-04).
    /// </summary>
    public static ConfigLoadResult Load(
        TreeListing baseListing,
        ExportResult baseExport,
        IReadOnlyList<string> cliInclude,
        IReadOnlyList<string> cliBlank)
    {
        var listed = baseListing.Entries.Any(e => string.Equals(e.Path, FileName, StringComparison.Ordinal));
        if (!listed)
        {
            return new ConfigLoadResult(Merge(null, cliInclude, cliBlank), NoConfigLine);
        }

        if (!baseExport.Written.ContainsKey(FileName))
        {
            throw new VdiffException(
                FileName + " in the base commit could not be exported (" + baseExport.ReasonFor(FileName) + "); fix or remove it");
        }

        var bytes = File.ReadAllBytes(Path.Combine(baseExport.Root, FileName));
        return new ConfigLoadResult(Merge(Parse(bytes), cliInclude, cliBlank), null);
    }

    /// <summary>
    /// Parses the file's bytes. An empty or comment-only document is the same as an empty mapping.
    /// </summary>
    /// <exception cref="VdiffException">Too large, not UTF-8, not valid YAML, an unknown key or a wrong value type.</exception>
    public static VdiffConfig Parse(byte[] bytes)
    {
        if (bytes.Length > MaxConfigBytes)
        {
            throw new VdiffException(FileName + " in the base commit is larger than 64 KiB");
        }

        // One leading UTF-8 byte-order mark is dropped; any other invalid UTF-8 is an error.
        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        string text;
        try
        {
            text = StrictUtf8.GetString(bytes, start, bytes.Length - start);
        }
        catch (DecoderFallbackException)
        {
            throw new VdiffException(FileName + " in the base commit is not valid UTF-8");
        }

        try
        {
            return Yaml.Deserialize<VdiffConfig?>(text) ?? new VdiffConfig();
        }
        catch (YamlException e)
        {
            // The parser's own message can carry key names and scalar values, so it is only classified, never shown.
            throw new VdiffException(string.Create(
                CultureInfo.InvariantCulture,
                $"{FileName} in the base commit is not valid at line {e.Start.Line}, column {e.Start.Column}: {Category(e)}"));
        }
    }

    /// <summary>
    /// One of four fixed categories. Syntax and semantic errors are subclasses of <see cref="YamlException"/>;
    /// the object deserialiser throws the plain type for an unknown property (no inner exception, a message
    /// that names the property) and for a scalar or node of the wrong shape.
    /// </summary>
    static string Category(YamlException e)
    {
        if (e.GetType() != typeof(YamlException))
        {
            return "invalid YAML";
        }

        if (e.InnerException is null
            && e.Message.StartsWith("Property '", StringComparison.Ordinal)
            && e.Message.Contains("' not found on type '", StringComparison.Ordinal))
        {
            return "unknown key";
        }

        return "wrong value type";
    }

    /// <summary>
    /// Merges the file's values (null when the base has no file) with the command line's: for <c>include</c>
    /// and <c>blank</c> the file's values in file order, then the command line's not already present, in command
    /// line order, each name once (D-05, R-02). The other keys have no flag and are copied as given.
    /// </summary>
    public static EffectiveConfig Merge(VdiffConfig? file, IReadOnlyList<string> cliInclude, IReadOnlyList<string> cliBlank)
    {
        if (file is null)
        {
            return EffectiveConfig.Defaults with { Include = Union([], cliInclude), Blank = Union([], cliBlank) };
        }

        return new EffectiveConfig(
            Union(file.Include, cliInclude),
            Copy(file.Exclude),
            Union(file.Blank, cliBlank),
            new DefaultExclusionSet(
                file.DefaultExclusions?.Tests ?? true,
                file.DefaultExclusions?.Designer ?? true,
                file.DefaultExclusions?.Generated ?? true,
                file.DefaultExclusions?.BuildOutput ?? true,
                file.DefaultExclusions?.Vendored ?? true),
            Copy(file.Csharp?.Projects),
            file.Csharp?.MaxUnresolvedShare ?? DefaultMaxUnresolvedShare,
            Copy(file.CppCli?.Include),
            Copy(file.CppCli?.Exclude),
            FromFile: true);
    }

    static List<string> Copy(List<string>? values) => values is null ? [] : [.. values.Where(v => v is not null)];

    /// <summary>The file values then the command line values, ordinal, each once, in first-seen order.</summary>
    static List<string> Union(IEnumerable<string?>? file, IEnumerable<string> cli)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var value in (file ?? []).Concat(cli))
        {
            if (value is not null && seen.Add(value))
            {
                result.Add(value);
            }
        }

        return result;
    }
}
