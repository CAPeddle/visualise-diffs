using Vdiff.Core.Config;
using Vdiff.Core.Git;
using Vdiff.Core.Model;

namespace Vdiff.Core.Diff;

internal sealed record TypeRenameMatch(TypeModel Before, TypeModel After, RenameScore Score);

internal static class TypeRenameMatcher
{
    // Bound candidate pairs and the set probes they entail, without returning partial matches.
    const long MaxComparisonWork = 25_000_000;

    internal static IReadOnlyList<TypeRenameMatch> Match(
        IReadOnlyDictionary<string, TypeModel> before,
        IReadOnlyDictionary<string, TypeModel> after,
        IReadOnlyDictionary<(string Language, string TypeId), string>? beforeNamespaces,
        IReadOnlyDictionary<(string Language, string TypeId), string>? afterNamespaces,
        IReadOnlyList<RenamePair> gitRenames,
        TypeRenameProfile profile)
    {
        var matches = new List<TypeRenameMatch>();
        var added = after.Where(t => !before.ContainsKey(t.Key)).Select(t => t.Value).ToLookup(Partition);
        if (added.Count == 0)
        {
            return matches;
        }

        var remainingWork = MaxComparisonWork;
        void Spend(long work)
        {
            remainingWork -= work;
            if (remainingWork < 0)
            {
                throw new VdiffException("type rename comparison exceeded its work limit");
            }
        }

        var removed = before.Where(t => !after.ContainsKey(t.Key)).Select(t => t.Value).ToLookup(Partition);
        if (removed.Count == 0)
        {
            return matches;
        }

        var renamePaths = gitRenames.ToLookup(pair => pair.OldPath, pair => pair.NewPath, StringComparer.Ordinal);
        var beforeNamespace = NamespaceResolver(before.Values, beforeNamespaces, Spend);
        var afterNamespace = NamespaceResolver(after.Values, afterNamespaces, Spend);
        foreach (var group in removed)
        {
            if (!added.Contains(group.Key))
            {
                continue;
            }

            var oldTypes = group.Select(type => new Features(type, beforeNamespace(type), renamePaths)).ToArray();
            var newTypes = added[group.Key].Select(type => new Features(type, afterNamespace(type), null)).ToArray();
            Spend((long)oldTypes.Length * newTypes.Length);
            var oldBest = new Best?[oldTypes.Length];
            var newBest = new Best?[newTypes.Length];

            for (var i = 0; i < oldTypes.Length; i++)
            {
                var left = oldTypes[i];
                for (var j = 0; j < newTypes.Length; j++)
                {
                    var right = newTypes[j];
                    var smallerNames = Smaller(left.MemberNames, right.MemberNames);
                    var smallerFiles = Smaller(left.Paths, right.Paths);
                    Spend((long)smallerNames.Count + smallerFiles.Count
                        + (left.Bases.Count == right.Bases.Count ? left.Bases.Count : 0));

                    var biggerNames = ReferenceEquals(smallerNames, left.MemberNames) ? right.MemberNames : left.MemberNames;
                    var biggerFiles = ReferenceEquals(smallerFiles, left.Paths) ? right.Paths : left.Paths;
                    var shared = 0;
                    foreach (var name in smallerNames)
                    {
                        if (biggerNames.Contains(name))
                        {
                            shared++;
                        }
                    }

                    var total = checked(biggerNames.Count + (smallerNames.Count - shared));
                    var sameFile = biggerFiles.Overlaps(smallerFiles);
                    var sameNamespace = string.Equals(left.Namespace, right.Namespace, StringComparison.Ordinal);
                    var sameBases = left.Bases.SetEquals(right.Bases);
                    var score = ScoreMilli(profile, shared, total, sameFile, sameNamespace, sameBases);
                    if (score >= profile.ThresholdMilli)
                    {
                        var evidence = new Evidence(score, shared, total, sameFile, sameNamespace, sameBases);
                        Consider(ref oldBest[i], j, evidence);
                        Consider(ref newBest[j], i, evidence);
                    }
                }
            }

            for (var i = 0; i < oldBest.Length; i++)
            {
                if (oldBest[i] is { Tied: false } best
                    && newBest[best.Partner] is { Tied: false } reciprocal && reciprocal.Partner == i)
                {
                    var score = best.Score;
                    matches.Add(new TypeRenameMatch(oldTypes[i].Type, newTypes[best.Partner].Type,
                        new RenameScore(score.Milli, new MemberJaccard(score.Shared, score.Total),
                            score.SameFile, score.SameNamespace, score.SameBases)));
                }
            }
        }

        return matches;
    }

    internal static int ScoreMilli(TypeRenameProfile profile, int shared, int total, bool sameFile, bool sameNamespace, bool sameBases) =>
        (total == 0 ? 0 : (int)((long)profile.MemberJaccard * shared / total))
        + (sameFile ? profile.SameFileOrRenamePair : 0)
        + (sameNamespace ? profile.SameNamespace : 0)
        + (sameBases ? profile.SameBases : 0);

    static (string Language, string Kind) Partition(TypeModel type) => (type.Language, type.Kind);

    static HashSet<string> Smaller(HashSet<string> left, HashSet<string> right) =>
        left.Count <= right.Count ? left : right;

    static void Consider(ref Best? best, int partner, Evidence evidence)
    {
        if (best is not { } current || evidence.Milli > current.Score.Milli)
        {
            best = new Best(partner, evidence, Tied: false);
        }
        else if (evidence.Milli == current.Score.Milli)
        {
            best = current with { Tied = true };
        }
    }

    static Func<TypeModel, string> NamespaceResolver(
        IEnumerable<TypeModel> types,
        IReadOnlyDictionary<(string Language, string TypeId), string>? declaredNamespaces,
        Action<long> spend)
    {
        var nativeOwners = types.Where(t => t.Language != Languages.CSharp).ToLookup(t => (t.Language, t.File, t.Fqn));
        var resolved = new Dictionary<(string Language, string TypeId), string>();
        return type =>
        {
            if (type.Language == Languages.CSharp)
            {
                return declaredNamespaces?.GetValueOrDefault((type.Language, type.Id)) ?? type.Scope;
            }

            var current = type;
            List<TypeModel>? enclosed = null;
            while (!resolved.ContainsKey((current.Language, current.Id)))
            {
                TypeModel? parent = null;
                foreach (var candidate in nativeOwners[(current.Language, current.File, current.Scope)])
                {
                    spend(1);
                    if (Contains(candidate.Span, current.Span)
                        && (parent is null || Contains(parent.Span, candidate.Span)))
                    {
                        parent = candidate;
                    }
                }

                if (parent is null)
                {
                    resolved.Add((current.Language, current.Id), current.Scope);
                    break;
                }

                (enclosed ??= []).Add(current);
                current = parent;
            }

            var result = resolved[(current.Language, current.Id)];
            if (enclosed is not null)
            {
                foreach (var child in enclosed)
                {
                    resolved.Add((child.Language, child.Id), result);
                }
            }

            return result;
        };
    }

    static bool Contains(SourceSpan outer, SourceSpan inner) =>
        outer.StartByte <= inner.StartByte && outer.EndByte >= inner.EndByte
        && (outer.StartByte != inner.StartByte || outer.EndByte != inner.EndByte);

    sealed class Features(TypeModel type, string ns, ILookup<string, string>? renamePaths)
    {
        public TypeModel Type { get; } = type;
        public string Namespace { get; } = ns;
        public HashSet<string> MemberNames { get; } = type.Members.Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        public HashSet<string> Bases { get; } = type.Bases.ToHashSet(StringComparer.Ordinal);
        public HashSet<string> Paths { get; } = CandidatePaths(type, renamePaths);

        static HashSet<string> CandidatePaths(TypeModel type, ILookup<string, string>? renamePaths)
        {
            var declared = type.Files ?? [type.File];
            var paths = declared.ToHashSet(StringComparer.Ordinal);
            if (renamePaths is not null)
            {
                paths.UnionWith(declared.SelectMany(path => renamePaths[path]));
            }

            return paths;
        }
    }

    readonly record struct Evidence(int Milli, int Shared, int Total, bool SameFile, bool SameNamespace, bool SameBases);
    readonly record struct Best(int Partner, Evidence Score, bool Tied);
}
