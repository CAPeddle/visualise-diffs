using YamlDotNet.Serialization;

namespace Vdiff.Core.Config;

// The .visualise-diffs.yml document (R-02, D-03, D-04). These are plain mutable classes because YamlDotNet
// fills public setters. Every property carries an explicit alias: the underscore naming convention would
// spell CSharp as c_sharp, and an alias also keeps the schema independent of the C# property names. Every key
// may be absent, so each property is nullable; ConfigLoader.Merge turns this into an EffectiveConfig.

/// <summary>The whole <c>.visualise-diffs.yml</c>. Every Phase 4 key is accepted and validated; the comments say which plan consumes it.</summary>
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
    /// <summary>The built-in defaults: no globs, no macros, every default exclusion on.</summary>
    public static EffectiveConfig Defaults { get; } = new(
        [], [], [], DefaultExclusionSet.AllOn, [], ConfigLoader.DefaultMaxUnresolvedShare, [], [], FromFile: false);
}
