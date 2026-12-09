using Microsoft.Extensions.FileSystemGlobbing;
using Vdiff.Core.Config;
using Vdiff.Core.Extraction;

namespace Vdiff.Core.Scope;

/// <summary>The scope decision for one path: whether it is in scope and, when a default exclusion or an <c>exclude</c> glob took it out, that rule's name.</summary>
public sealed record ScopeDecision(bool InScope, string? Rule);

/// <summary>
/// Decides which changed paths are in scope (D-10): an extension one of the registered extractors claims
/// (ordinal, case-insensitive; the C++ header and source extensions when none are given), when include
/// globs are given, a match against at least one of them (ordinal, case-sensitive, <c>/</c> separators, the
/// way git reports paths), and then no default exclusion or <c>exclude</c> glob applies (R-03). The caller (the
/// command line) has already bounded the number and length of the globs. This is the one enforcement point for
/// every language; it holds no mutable state, so a decision depends only on the path and the construction inputs.
/// </summary>
public sealed class ScopeFilter
{
    /// <summary>The C++ header and source extensions, the scope when no other extension set is given.</summary>
    public static readonly IReadOnlyList<string> CppExtensions = [".h", ".hpp", ".hh", ".hxx", ".cpp", ".cc", ".cxx"];

    readonly HashSet<string> _extensions;

    // Null when there are no globs: a Matcher with no include pattern matches nothing, so the
    // "no --include" case must never consult it.
    readonly Matcher? _matcher;

    // Compiled once per filter; null when there are no exclude globs.
    readonly Matcher? _excludeMatcher;

    readonly DefaultExclusionSet _defaultExclusions = new(false, false, false, false, false);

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

    /// <summary>
    /// The scope for one run (R-03): the config's include globs, its default-exclusion switches and exclude
    /// globs, and the extensions the registered extractors claim.
    /// </summary>
    /// <exception cref="VdiffException">A glob is empty (or only <c>./</c>).</exception>
    public ScopeFilter(EffectiveConfig config, IReadOnlyCollection<string> extensions)
        : this(config.Include, extensions)
    {
        _defaultExclusions = config.DefaultExclusions;
        _excludeMatcher = DefaultExclusions.CreateExcludeMatcher(config.Exclude);
    }

    public bool IsInScope(string path) => Decide(path).InScope;

    /// <summary>
    /// A path no extractor claims, or that the include globs do not match, is out of scope with no rule (the
    /// run does not count it); otherwise a default exclusion or exclude glob that applies takes it out of scope
    /// under that rule's name. An include glob never overrides a rule; the rule's switch does.
    /// </summary>
    public ScopeDecision Decide(string path)
    {
        if (string.IsNullOrEmpty(path) || !_extensions.Contains(Path.GetExtension(path)))
        {
            return new ScopeDecision(false, null);
        }

        if (_matcher is not null && !_matcher.Match(path).HasMatches)
        {
            return new ScopeDecision(false, null);
        }

        var rule = DefaultExclusions.Classify(path, _defaultExclusions, _excludeMatcher);
        return rule is null ? new ScopeDecision(true, null) : new ScopeDecision(false, rule);
    }

    /// <summary>Whether <paramref name="extractor"/> claims the extension of <paramref name="path"/> (ordinal, case-insensitive).</summary>
    public static bool Claims(IExtractor extractor, string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Length > 0 && extractor.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Drops any leading <c>./</c>, so <c>./src/**</c> means <c>src/**</c>; rejects what is then empty.</summary>
    internal static string Normalise(string glob)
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
