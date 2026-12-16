using Vdiff.Core.Diff;
using YamlDotNet.Serialization;

namespace Vdiff.Core.Config;

// The .visualise-diffs.yml document (R-02, D-03, D-04). These are plain mutable classes because YamlDotNet
// fills public setters. Every property carries an explicit alias: the underscore naming convention would
// spell CSharp as c_sharp, and an alias also keeps the schema independent of the C# property names. Every key
// may be absent, so each property is nullable; ConfigLoader.Merge turns this into an EffectiveConfig.

/// <summary>The supported keys in <c>.visualise-diffs.yml</c>.</summary>
public sealed class VdiffConfig
{
    /// <summary>Include globs for changed files of every analysed language; consumed by the scope filter now.</summary>
    [YamlMember(Alias = "include")]
    public List<string>? Include { get; set; }

    /// <summary>Exclude globs; consumed by plan 04-05.</summary>
    [YamlMember(Alias = "exclude")]
    public List<string>? Exclude { get; set; }

    /// <summary>Export macro names the C++ sidecar blanks before parsing; consumed by the sidecar call now.</summary>
    [YamlMember(Alias = "blank")]
    public List<string>? Blank { get; set; }

    /// <summary>Switches for the built-in default exclusions; consumed by plan 04-05.</summary>
    [YamlMember(Alias = "default_exclusions")]
    public DefaultExclusionsSection? DefaultExclusions { get; set; }

    /// <summary>C# settings; <c>projects</c> is consumed by plan 04-10, <c>max_unresolved_share</c> by plan 04-12.</summary>
    [YamlMember(Alias = "csharp")]
    public CsharpSection? Csharp { get; set; }

    /// <summary>C++/CLI file globs; consumed by plan 04-08.</summary>
    [YamlMember(Alias = "cpp_cli")]
    public CppCliSection? CppCli { get; set; }

    [YamlMember(Alias = "rename_type")]
    public TypeRenameSection? RenameType { get; set; }

    /// <summary>Manifest rules for declared package pins. A missing, null or empty list disables package comparison.</summary>
    [YamlMember(Alias = "packages")]
    public List<PackageRuleSection?>? Packages { get; set; }
}

public sealed class PackageRuleSection
{
    /// <summary><c>nuget-central</c>, <c>nuget-project</c>, <c>nuget-packages-config</c>, <c>conan-python</c> or <c>conan-text</c>.</summary>
    [YamlMember(Alias = "kind")]
    public string? Kind { get; set; }

    /// <summary>A case-sensitive repo-relative glob, with forward slashes.</summary>
    [YamlMember(Alias = "path")]
    public string? Path { get; set; }
}

/// <summary>The <c>default_exclusions</c> switches; an absent switch means on.</summary>
public sealed class DefaultExclusionsSection
{
    [YamlMember(Alias = "tests")]
    public bool? Tests { get; set; }

    [YamlMember(Alias = "designer")]
    public bool? Designer { get; set; }

    [YamlMember(Alias = "generated")]
    public bool? Generated { get; set; }

    [YamlMember(Alias = "build_output")]
    public bool? BuildOutput { get; set; }

    [YamlMember(Alias = "vendored")]
    public bool? Vendored { get; set; }
}

/// <summary>The <c>csharp</c> section.</summary>
public sealed class CsharpSection
{
    /// <summary>Project or solution globs to restrict the C# analysis to; consumed by plan 04-10.</summary>
    [YamlMember(Alias = "projects")]
    public List<string>? Projects { get; set; }

    /// <summary>The largest share of unresolved references, between 0 and 1, before a project falls back to syntax-only; consumed by plan 04-12.</summary>
    [YamlMember(Alias = "max_unresolved_share")]
    public decimal? MaxUnresolvedShare { get; set; }
}

/// <summary>The <c>cpp_cli</c> section: globs naming the C++/CLI files.</summary>
public sealed class CppCliSection
{
    [YamlMember(Alias = "include")]
    public List<string>? Include { get; set; }

    [YamlMember(Alias = "exclude")]
    public List<string>? Exclude { get; set; }
}

/// <summary>Overrides for structural type matching, not Git file rename detection.</summary>
public sealed class TypeRenameSection
{
    TypeRenameWeightsSection? weights;

    [YamlMember(Alias = "threshold_milli")]
    public int? ThresholdMilli { get; set; } = TypeRenameProfile.Default.ThresholdMilli;

    [YamlMember(Alias = "weights")]
    public TypeRenameWeightsSection? Weights
    {
        get => weights;
        set
        {
            weights = value;
            HasWeights = true;
        }
    }

    internal bool HasWeights { get; private set; }
}

public sealed class TypeRenameWeightsSection
{
    [YamlMember(Alias = "member_jaccard")]
    public int? MemberJaccard { get; set; }

    [YamlMember(Alias = "same_file_or_rename_pair")]
    public int? SameFileOrRenamePair { get; set; }

    [YamlMember(Alias = "same_namespace")]
    public int? SameNamespace { get; set; }

    [YamlMember(Alias = "same_bases")]
    public int? SameBases { get; set; }
}

public sealed record TypeRenameProfile(
    int ThresholdMilli, int MemberJaccard, int SameFileOrRenamePair, int SameNamespace, int SameBases)
{
    public static TypeRenameProfile Default { get; } = new(600, 500, 200, 200, 100);
}

/// <summary>The built-in default exclusions, all on unless the config turns one off.</summary>
public sealed record DefaultExclusionSet(bool Tests, bool Designer, bool Generated, bool BuildOutput, bool Vendored)
{
    public static DefaultExclusionSet AllOn { get; } = new(true, true, true, true, true);
}

/// <summary>
/// The settings one run uses: the base commit's config merged with the command line (D-05). The lists are in
/// effective order (the file's values in file order, then the command line's not already present).
/// <see cref="FromFile"/> is true when the base commit carried a config file.
/// </summary>
public sealed record EffectiveConfig(
    IReadOnlyList<string> Include,
    IReadOnlyList<string> Exclude,
    IReadOnlyList<string> Blank,
    DefaultExclusionSet DefaultExclusions,
    IReadOnlyList<string> CsharpProjects,
    decimal MaxUnresolvedShare,
    IReadOnlyList<string> CppCliInclude,
    IReadOnlyList<string> CppCliExclude,
    bool FromFile)
{
    public TypeRenameProfile RenameType { get; init; } = TypeRenameProfile.Default;
    internal IReadOnlyList<PackageRule> PackageRules { get; init; } = [];

    /// <summary>The built-in defaults: no globs, no macros, every default exclusion on.</summary>
    public static EffectiveConfig Defaults { get; } = new(
        [], [], [], DefaultExclusionSet.AllOn, [], ConfigLoader.DefaultMaxUnresolvedShare, [], [], FromFile: false);
}
