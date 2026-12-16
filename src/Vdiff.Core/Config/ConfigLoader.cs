using System.Globalization;
using System.Text;
using Vdiff.Core.Cli;
using Vdiff.Core.Diff;
using Vdiff.Core.Git;
using Vdiff.Core.Scope;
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
    /// Validates the file's values, then merges them with the command line's: for <c>include</c> and
    /// <c>blank</c> the file's values in file order, then the command line's not already present, in command
    /// line order, each name once (D-05, R-02), and the caps hold for the union. The other keys have no flag and
    /// are copied as given. The command line's own values were checked by <see cref="Cli.CliOptions.Parse"/>.
    /// Messages name the key and never quote a value (T-04-03).
    /// </summary>
    /// <exception cref="VdiffException">A value breaks its rule, or a union is over its cap.</exception>
    public static EffectiveConfig Merge(VdiffConfig? file, IReadOnlyList<string> cliInclude, IReadOnlyList<string> cliBlank)
    {
        if (file is null)
        {
            return EffectiveConfig.Defaults with { Include = Union([], cliInclude), Blank = Union([], cliBlank) };
        }

        CheckGlobs("include", file.Include);
        CheckGlobs("exclude", file.Exclude);
        CheckGlobs("cpp_cli.include", file.CppCli?.Include);
        CheckGlobs("cpp_cli.exclude", file.CppCli?.Exclude);
        CheckGlobs("csharp.projects", file.Csharp?.Projects);
        CheckNames(file.Blank);
        if (file.Csharp?.MaxUnresolvedShare is < 0m or > 1m)
        {
            throw new VdiffException("csharp.max_unresolved_share in " + FileName + " must be between 0 and 1");
        }

        var include = Union(file.Include, cliInclude);
        if (include.Count > CliOptions.MaxIncludeGlobs)
        {
            throw new VdiffException(
                $"at most {CliOptions.MaxIncludeGlobs.ToString(CultureInfo.InvariantCulture)} include globs are allowed across {FileName} and --include");
        }

        var blank = Union(file.Blank, cliBlank);
        if (blank.Count > CliOptions.MaxBlankNames)
        {
            throw new VdiffException(
                $"at most {CliOptions.MaxBlankNames.ToString(CultureInfo.InvariantCulture)} macro names are allowed across {FileName} and --blank");
        }

        return new EffectiveConfig(
            include,
            Copy(file.Exclude),
            blank,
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
            FromFile: true)
        {
            RenameType = MergeRenameType(file.RenameType),
            PackageRules = MergePackages(file.Packages),
        };
    }

    static IReadOnlyList<PackageRule> MergePackages(List<PackageRuleSection?>? sections)
    {
        if (sections is null)
        {
            return [];
        }

        if (sections.Count > CliOptions.MaxIncludeGlobs)
        {
            throw new VdiffException($"packages in {FileName} must hold at most {CliOptions.MaxIncludeGlobs.ToString(CultureInfo.InvariantCulture)} rules");
        }

        const string invalidPath = $"packages.path in {FileName} must be a nonempty repository-relative glob";
        var rules = new List<PackageRule>();
        var seen = new HashSet<PackageRule>();
        foreach (var section in sections)
        {
            if (section is null)
            {
                throw new VdiffException($"packages in {FileName} must hold only kind and path mappings");
            }

            if (section.Kind is not { } kind || !PackagePinReader.IsKnownKind(kind))
            {
                throw new VdiffException($"packages.kind in {FileName} must be a supported manifest kind");
            }

            if (section.Path is not { } path || string.IsNullOrWhiteSpace(path) || path.Length > CliOptions.MaxGlobLength ||
                path.Any(c => char.IsControl(c) || c is ':' or '\\'))
            {
                throw new VdiffException(invalidPath);
            }

            string normalized;
            try
            {
                normalized = ScopeFilter.Normalise(path);
            }
            catch (VdiffException)
            {
                throw new VdiffException(invalidPath);
            }

            if (string.IsNullOrWhiteSpace(normalized) || normalized.Split('/').Any(part => part is "" or "." or ".."))
            {
                throw new VdiffException(invalidPath);
            }

            var rule = new PackageRule(kind, normalized);
            if (seen.Add(rule))
            {
                rules.Add(rule);
            }
        }

        return rules;
    }

    static TypeRenameProfile MergeRenameType(TypeRenameSection? section)
    {
        if (section is null)
        {
            return TypeRenameProfile.Default;
        }

        if (section.ThresholdMilli is not (int threshold and >= 0 and <= 1000))
        {
            throw new VdiffException($"rename_type.threshold_milli in {FileName} must be an integer between 0 and 1000");
        }

        if (!section.HasWeights)
        {
            return TypeRenameProfile.Default with { ThresholdMilli = threshold };
        }

        if (section.Weights is not
            {
                MemberJaccard: int members and >= 0,
                SameFileOrRenamePair: int file and >= 0,
                SameNamespace: int ns and >= 0,
                SameBases: int bases and >= 0,
            } || (long)members + file + ns + bases != 1000)
        {
            throw new VdiffException($"rename_type.weights in {FileName} must contain four nonnegative integers totaling 1000");
        }

        return new TypeRenameProfile(threshold, members, file, ns, bases);
    }

    /// <summary>
    /// A glob list holds at most <see cref="CliOptions.MaxIncludeGlobs"/> entries, each non-null, 1 to
    /// <see cref="CliOptions.MaxGlobLength"/> characters, no NUL, and not empty once <c>./</c> is dropped
    /// (the same rules as <c>--include</c> plus <see cref="ScopeFilter"/>'s own empty-glob check).
    /// </summary>
    static void CheckGlobs(string key, List<string>? globs)
    {
        if (globs is null)
        {
            return;
        }

        if (globs.Count > CliOptions.MaxIncludeGlobs)
        {
            throw new VdiffException(
                $"{key} in {FileName} must hold at most {CliOptions.MaxIncludeGlobs.ToString(CultureInfo.InvariantCulture)} globs");
        }

        foreach (var glob in globs)
        {
            if (glob is null || glob.Length == 0 || glob.Length > CliOptions.MaxGlobLength || glob.Contains('\0'))
            {
                throw new VdiffException(
                    $"{key} in {FileName} must hold only globs of 1 to {CliOptions.MaxGlobLength.ToString(CultureInfo.InvariantCulture)} characters without NUL characters");
            }

            try
            {
                // The scope filter owns the glob normalisation; building one is how a glob is checked against it.
                _ = new ScopeFilter([glob]);
            }
            catch (VdiffException)
            {
                throw new VdiffException($"{key} in {FileName} must not hold an empty glob");
            }
        }
    }

    /// <summary>The <c>blank</c> list: at most <see cref="CliOptions.MaxBlankNames"/> non-null names that pass <see cref="CliOptions.IsMacroName"/>.</summary>
    static void CheckNames(List<string>? names)
    {
        if (names is null)
        {
            return;
        }

        if (names.Count > CliOptions.MaxBlankNames)
        {
            throw new VdiffException(
                $"blank in {FileName} must hold at most {CliOptions.MaxBlankNames.ToString(CultureInfo.InvariantCulture)} names");
        }

        if (names.Any(n => n is null || !CliOptions.IsMacroName(n)))
        {
            throw new VdiffException(
                $"blank in {FileName} must hold only ASCII identifiers of at most {CliOptions.MaxBlankNameLength.ToString(CultureInfo.InvariantCulture)} characters (letters, digits and underscore, not starting with a digit)");
        }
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
