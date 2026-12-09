using Microsoft.Extensions.FileSystemGlobbing;
using Vdiff.Core.Extraction;

namespace Vdiff.Core.Scope;

/// <summary>
/// Decides which changed paths are in scope (D-10): an extension one of the registered extractors claims
/// (ordinal, case-insensitive; the C++ header and source extensions when none are given), and, when include
/// globs are given, a match against at least one of them (ordinal, case-sensitive, <c>/</c> separators, the
/// way git reports paths). The caller (the command line) has already bounded the number and length of the globs.
/// </summary>
public sealed class ScopeFilter
{
    /// <summary>The C++ header and source extensions, the scope when no other extension set is given.</summary>
    public static readonly IReadOnlyList<string> CppExtensions = [".h", ".hpp", ".hh", ".hxx", ".cpp", ".cc", ".cxx"];

    readonly HashSet<string> _extensions;

    // Null when there are no globs: a Matcher with no include pattern matches nothing, so the
    // "no --include" case must never consult it.
    readonly Matcher? _matcher;

    /// <param name="includeGlobs">Include globs; none means every path with a claimed extension.</param>
    /// <param name="extensions">The claimed extensions; null means <see cref="CppExtensions"/>.</param>
    /// <exception cref="VdiffException">A glob is empty (or only <c>./</c>).</exception>
    public ScopeFilter(IEnumerable<string>? includeGlobs = null, IReadOnlyCollection<string>? extensions = null)
    {
        _extensions = new HashSet<string>(extensions ?? CppExtensions, StringComparer.OrdinalIgnoreCase);
        var globs = includeGlobs?.ToList();
        if (globs is not { Count: > 0 })
        {
            return;
        }

        // One matcher per filter. The default Matcher is case-insensitive; globs here are
        // case-sensitive, so the comparison is stated explicitly (C37).
        _matcher = new Matcher(StringComparison.Ordinal);
        foreach (var glob in globs)
        {
            _matcher.AddInclude(Normalise(glob));
        }
    }

    public bool IsInScope(string path)
    {
        if (string.IsNullOrEmpty(path) || !_extensions.Contains(Path.GetExtension(path)))
        {
            return false;
        }

        return _matcher is null || _matcher.Match(path).HasMatches;
    }

    /// <summary>Whether <paramref name="extractor"/> claims the extension of <paramref name="path"/> (ordinal, case-insensitive).</summary>
    public static bool Claims(IExtractor extractor, string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Length > 0 && extractor.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Drops any leading <c>./</c>, so <c>./src/**</c> means <c>src/**</c>; rejects what is then empty.</summary>
    static string Normalise(string glob)
    {
        var pattern = glob;
        while (pattern.StartsWith("./", StringComparison.Ordinal))
        {
            pattern = pattern[2..];
        }

        if (pattern.Length == 0 || pattern.All(c => c == '/'))
        {
            throw new VdiffException("an --include glob must not be empty");
        }

        return pattern;
    }
}
