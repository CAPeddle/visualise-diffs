using System.Globalization;
using System.Text;
using Microsoft.Extensions.FileSystemGlobbing;

namespace Vdiff.Core.Config;

/// <summary>
/// The built-in default exclusions (R-03) and the <c>exclude</c> globs, applied at the scope step. Every rule
/// reads the repository-relative path only; the content markers (a C# file's <c>&lt;auto-generated&gt;</c>
/// comment) belong to the C# extractor, which reads the file anyway. All members are pure: the decision for a
/// path depends on the path, the switches and the globs, and nothing else.
/// </summary>
public static class DefaultExclusions
{
    /// <summary>The rule names, in the order the rules are evaluated and counted (the first match wins).</summary>
    public static class Rules
    {
        public const string Tests = "tests";
        public const string Designer = "designer";
        public const string Generated = "generated";
        public const string BuildOutput = "build-output";
        public const string Vendored = "vendored";
        public const string ConfigExclude = "config-exclude";

        /// <summary>Every rule name in evaluation order.</summary>
        public static readonly IReadOnlyList<string> All = [Tests, Designer, Generated, BuildOutput, Vendored, ConfigExclude];
    }

    static readonly string[] BuildOutputSegments = ["bin", "obj", "Debug", "Release", "x64", "Win32"];

    static readonly string[] VendoredSegments = ["vendor", "third_party", "thirdparty", "node_modules", "dist", "external"];

    // The C# suffixes are Roslyn's GeneratedCodeUtilities: the file name without its extension ends with one of these.
    static readonly string[] GeneratedStemSuffixes = [".designer", ".generated", ".g", ".g.i"];

    /// <summary>
    /// The rule that excludes <paramref name="path"/>, or null when none does. The rules are the five switchable
    /// ones, in the order of <see cref="Rules.All"/>, then the <paramref name="exclude"/> globs.
    /// </summary>
    public static string? Classify(string path, DefaultExclusionSet set, IReadOnlyList<string> exclude) =>
        Classify(path, set, CreateExcludeMatcher(exclude));

    /// <summary>The same decision with the exclude globs already compiled by <see cref="CreateExcludeMatcher"/>.</summary>
    internal static string? Classify(string path, DefaultExclusionSet set, Matcher? excludeMatcher)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var segments = path.Split('/');
        var directories = segments.AsSpan(0, segments.Length - 1);
        var fileName = segments[^1];

        if (set.Tests && AnyDirectory(directories, IsTestDirectory))
        {
            return Rules.Tests;
        }

        if (set.Designer && fileName.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase))
        {
            return Rules.Designer;
        }

        if (set.Generated && IsGeneratedName(fileName))
        {
            return Rules.Generated;
        }

        if (set.BuildOutput && AnyDirectory(directories, d => BuildOutputSegments.Contains(d, StringComparer.OrdinalIgnoreCase)))
        {
            return Rules.BuildOutput;
        }

        if (set.Vendored && AnyDirectory(directories, d => VendoredSegments.Contains(d, StringComparer.OrdinalIgnoreCase)))
        {
            return Rules.Vendored;
        }

        if (excludeMatcher is not null && excludeMatcher.Match(path).HasMatches)
        {
            return Rules.ConfigExclude;
        }

        return null;
    }

    /// <summary>
    /// Compiles the <c>exclude</c> globs with the options the include globs use (ordinal, case-sensitive,
    /// <c>/</c> separators); null when there are none, because a matcher with no pattern matches nothing.
    /// </summary>
    internal static Matcher? CreateExcludeMatcher(IReadOnlyList<string>? exclude)
    {
        if (exclude is not { Count: > 0 })
        {
            return null;
        }

        var matcher = new Matcher(StringComparison.Ordinal);
        foreach (var glob in exclude)
        {
            matcher.AddInclude(Scope.ScopeFilter.Normalise(glob));
        }

        return matcher;
    }

    /// <summary>
    /// The one stdout line for the excluded changed files: counts per rule in the order of <see cref="Rules.All"/>,
    /// zero rules omitted, no path, LF-terminated. Empty when nothing was excluded.
    /// </summary>
    public static string ExclusionLine(IReadOnlyDictionary<string, int> counts)
    {
        var parts = new List<string>();
        var total = 0;
        foreach (var rule in Rules.All)
        {
            if (counts.TryGetValue(rule, out var count) && count > 0)
            {
                total += count;
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{rule} {count}"));
            }
        }

        if (total == 0)
        {
            return "";
        }

        return new StringBuilder("vdiff: ")
            .Append(total.ToString(CultureInfo.InvariantCulture))
            .Append(" changed file(s) excluded by scope rules (")
            .Append(string.Join(", ", parts))
            .Append(")\n")
            .ToString();
    }

    static bool AnyDirectory(ReadOnlySpan<string> directories, Func<string, bool> test)
    {
        foreach (var directory in directories)
        {
            if (test(directory))
            {
                return true;
            }
        }

        return false;
    }

    // A segment equal to test or tests (any case), or one spelled the way a test project or folder is:
    // PascalCase "...Tests" (UnitTests) or dotted ".Test" / ".Tests" (Foo.Tests). "contest" and "latest" are not tests.
    static bool IsTestDirectory(string segment) =>
        segment.Equals("test", StringComparison.OrdinalIgnoreCase)
        || segment.Equals("tests", StringComparison.OrdinalIgnoreCase)
        || segment.EndsWith("Tests", StringComparison.Ordinal)
        || segment.EndsWith(".Test", StringComparison.OrdinalIgnoreCase)
        || segment.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase);

    static bool IsGeneratedName(string fileName)
    {
        if (fileName.StartsWith("TemporaryGeneratedFile_", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (GeneratedStemSuffixes.Any(s => stem.EndsWith(s, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return fileName.EndsWith(".pb.h", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".pb.cc", StringComparison.OrdinalIgnoreCase)
            || (fileName.StartsWith("moc_", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".cpp", StringComparison.OrdinalIgnoreCase))
            || fileName.EndsWith("_generated.h", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".generated.h", StringComparison.OrdinalIgnoreCase);
    }
}
