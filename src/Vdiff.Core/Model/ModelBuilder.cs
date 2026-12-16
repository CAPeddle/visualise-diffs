using System.Globalization;
using Vdiff.Core.Extraction;
using Vdiff.Core.Git;

namespace Vdiff.Core.Model;

internal sealed record MemberDeclaration(string Path, SourceSpan Span);

internal sealed record BuiltModel(
    ModelFile Model,
    IReadOnlyDictionary<(string Language, string TypeId, string MemberKey), IReadOnlyList<MemberDeclaration>> MemberLocations,
    IReadOnlyDictionary<(string Language, string TypeId), string> Namespaces);

/// <summary>
/// Turns what the extractors returned for one side into a model file. It is the one place that computes
/// type ids, repeat suffixes and edges, for every language. The result is returned in canonical order
/// (<see cref="Canonical"/>), so the same input always gives the same bytes (C39, C22). The
/// ordering inside this class is only the source order that decides which repeated definition
/// takes <c>@2</c>.
/// </summary>
public static class ModelBuilder
{
    // The values live with the extractor that emits them; these stay for the existing readers.
    public const string ReasonParseTimeout = CppExtractor.ReasonParseTimeout;
    public const string ReasonParseError = CppExtractor.ReasonParseError;

    /// <summary>The C++ sidecar's answer as a model; a one-line adapter over <see cref="Build(IReadOnlyList{ExtractorOutput}, IReadOnlyList{UnmodelledEntry})"/>.</summary>
    /// <param name="response">The sidecar's checked answer for that commit's in-scope files.</param>
    /// <param name="unmodelled">Files the read side could not model (too large, missing object and so on).</param>
    /// <param name="macros">The macro names requested for blanking; recorded together with what the sidecar reports.</param>
    public static ModelFile Build(
        SidecarResponse response, IReadOnlyList<UnmodelledFile> unmodelled, IReadOnlyList<string> macros) =>
        Build([CppExtractor.Map(response, macros)], [.. unmodelled.Select(u => new UnmodelledEntry(u.Path, u.Reason))]);

    /// <param name="parts">What each registered extractor returned for this side.</param>
    /// <param name="unmodelled">Files the read side could not model (too large, missing object and so on).</param>
    public static ModelFile Build(IReadOnlyList<ExtractorOutput> parts, IReadOnlyList<UnmodelledEntry> unmodelled) =>
        BuildWithEvidence(parts, unmodelled).Model;

    internal static BuiltModel BuildWithEvidence(IReadOnlyList<ExtractorOutput> parts, IReadOnlyList<UnmodelledEntry> unmodelled)
    {
        var skipped = unmodelled.Concat(parts.SelectMany(p => p.Unmodelled)).ToList();
        var extracted = parts.SelectMany(p => p.Types).ToList();

        // Repeated ids (D-21, T-01-17): a repeated definition never crashes a run. An id that occurs once
        // stays plain. Once it occurs more than once, every definition of it carries "#<path>", and the
        // second and later definitions inside one file add "@2", "@3" in source order. The suffix names a
        // file, never an ordinal counted across files, so adding an unrelated file renumbers nothing.
        // Identity is (language, id): a class Foo in C++ and one in C# are two plain ids (Pitfall 14).
        var typeIdCounts = new Dictionary<(string Language, string Plain), int>();
        foreach (var type in extracted)
        {
            var key = (type.Language, type.Kind + " " + Fqn(type));
            typeIdCounts[key] = typeIdCounts.GetValueOrDefault(key) + 1;
        }

        var memberDuplicates = new List<string>();
        var types = new List<TypeModel>();
        var written = new Dictionary<TypeModel, ExtractedType>(ReferenceEqualityComparer.Instance);
        var memberKeys = new Dictionary<ExtractedMember, string>(ReferenceEqualityComparer.Instance);
        var memberLocations = new Dictionary<(string Language, string TypeId, string MemberKey), IReadOnlyList<MemberDeclaration>>();
        var namespaces = new Dictionary<(string Language, string TypeId), string>();
        foreach (var inFile in extracted.GroupBy(t => t.File, StringComparer.Ordinal))
        {
            var seenInFile = new Dictionary<(string Language, string Plain), int>();
            foreach (var type in inFile
                         .OrderBy(t => t.Span.StartByte)
                         .ThenBy(t => t.Span.EndByte)
                         .ThenBy(t => t.Kind, StringComparer.Ordinal)
                         .ThenBy(t => t.Scope, StringComparer.Ordinal)
                         .ThenBy(t => t.Name, StringComparer.Ordinal))
            {
                var fqn = Fqn(type);
                var id = Suffixed(type.Kind + " " + fqn, (type.Language, type.Kind + " " + fqn), typeIdCounts, seenInFile, inFile.Key);
                var model = new TypeModel(
                    type.Language, id, fqn, type.Kind, type.Name, type.Scope, type.Access, type.Partial, type.File, type.Files,
                    type.Modifiers, [.. type.Bases.Select(b => b.Written)], type.Span,
                    BuildMembers(type, id, inFile.Key, memberDuplicates, memberKeys, memberLocations));
                types.Add(model);
                written[model] = type;
                if (type.DeclaredNamespace is { } declaredNamespace)
                {
                    namespaces.Add((type.Language, id), declaredNamespace);
                }
            }
        }

        var duplicates = typeIdCounts
            .Where(pair => pair.Value > 1)
            .Select(pair => Describe(pair.Key.Plain, pair.Value))
            .Concat(memberDuplicates)
            .ToList();

        // One base edge per written base (D-16). C++ and C++/CLI use the syntax-only rule;
        // C# validates semantic evidence against the identities that survived extraction.
        var csharpTargets = types.Where(t => t.Language == Languages.CSharp)
            .ToLookup(t => t.Kind + " " + t.Fqn, StringComparer.Ordinal);
        var edges = types
            .SelectMany(type => written[type].Bases.Select(b => new EdgeModel(
                EdgeKinds.Base,
                new TypeRef(type.Language, type.Id),
                type.Language == Languages.CSharp
                    ? ResolveCSharpBase(b, csharpTargets, written)
                    : BaseResolver.Resolve(b.Written, type, types),
                b.Written,
                null)))
            .ToList();

        // One association edge per field that resolves to a modelled type of the same language (D-13). The
        // member's final key (with any repeat suffix) is the edge's via, so it names a member of the model.
        var candidates = new AssociationResolver.CandidateIndex(types);
        edges.AddRange(types
            .SelectMany(type => written[type].Members.Select(member => AssociationResolver.Resolve(member, type, candidates, memberKeys[member])))
            .OfType<EdgeModel>());

        var file = Canonical.Canonicalise(new ModelFile(
            ModelFile.SchemaName,
            new ExtractionInfo(LanguageEntries(parts)),
            parts.SelectMany(p => p.Files)
                .Select(f => new ModelFileEntry(f.Path, f.Language, f.Mode, f.FallbackReason, f.ErrorNodes)).ToList(),
            skipped,
            types,
            edges,
            duplicates));
        return new BuiltModel(file, memberLocations, namespaces);
    }

    static TypeRef? ResolveCSharpBase(
        ExtractedBase @base, ILookup<string, TypeModel> targets, IReadOnlyDictionary<TypeModel, ExtractedType> written)
    {
        if (@base.ResolvedId is not { } id)
        {
            return null;
        }

        var declarations = @base.TargetDeclarations?.ToHashSet();
        TypeModel? match = null;
        foreach (var candidate in targets[id])
        {
            if (declarations is null
                ? !string.Equals(candidate.Id, id, StringComparison.Ordinal)
                : !written[candidate].TypeDeclarations.Any(declarations.Contains))
            {
                continue;
            }

            if (match is not null)
            {
                return null;
            }

            match = candidate;
        }

        return match is null ? null : new TypeRef(match.Language, match.Id);
    }

    /// <summary>
    /// One entry per language that has a file, and always a <c>cpp</c> one (R-09). A language never claims a
    /// stronger mode than its weakest file: the mode is the weakest of its files, the reason the ordinally
    /// first one among the files at that mode, and <c>unresolved_symbols</c> the sum over the files that
    /// report one (absent when none does). An extractor that has produced no <c>cpp</c> file still counts as
    /// the <c>cpp</c> producer when it is the C++ extractor, so its blanked macros are recorded; with no files at
    /// all the <c>cpp</c> entry is <c>syntax-only</c>.
    /// </summary>
    static List<LanguageExtraction> LanguageEntries(IReadOnlyList<ExtractorOutput> parts)
    {
        var languages = parts.SelectMany(p => p.Files).Select(f => f.Language).Append(Languages.Cpp).Distinct(StringComparer.Ordinal);
        var entries = new List<LanguageExtraction>();
        foreach (var language in languages)
        {
            var files = parts.SelectMany(p => p.Files).Where(f => f.Language == language).ToList();
            var producers = parts
                .Where(p => p.Files.Any(f => f.Language == language)
                            || (language == Languages.Cpp && p.Extractor == CppExtractor.ExtractorName))
                .ToList();

            var mode = files.Count == 0 ? Modes.SyntaxOnly : files.Select(f => f.Mode).MinBy(Strength)!;
            var reason = files
                .Where(f => f.Mode == mode && f.FallbackReason is not null)
                .Select(f => f.FallbackReason!)
                .Order(StringComparer.Ordinal)
                .FirstOrDefault();
            var reported = files.Where(f => f.UnresolvedSymbols is not null).ToList();

            entries.Add(new LanguageExtraction(
                language,
                producers.Count > 0 ? producers[0].Extractor : CppExtractor.ExtractorName,
                mode,
                reason,
                reported.Count == 0 ? null : reported.Sum(f => f.UnresolvedSymbols!.Value),
                [.. producers.SelectMany(p => p.MacrosBlanked).Distinct(StringComparer.Ordinal)]));
        }

        return entries;
    }

    /// <summary>How much a mode claims: semantic over syntax-only over scanner, so the minimum is the weakest.</summary>
    static int Strength(string mode) => mode switch
    {
        Modes.Semantic => 2,
        Modes.SyntaxOnly => 1,
        _ => 0,
    };

    /// <summary>The scope, the language's separator and the name: <c>::</c> for C++ and C++/CLI, <c>.</c> for C#.</summary>
    static string Fqn(ExtractedType type) =>
        type.Scope.Length == 0 ? type.Name : type.Scope + (type.Language == Languages.CSharp ? "." : "::") + type.Name;

    static List<MemberModel> BuildMembers(
        ExtractedType type, string typeId, string file, List<string> duplicates,
        Dictionary<ExtractedMember, string> finalKeys,
        Dictionary<(string Language, string TypeId, string MemberKey), IReadOnlyList<MemberDeclaration>> locations)
    {
        // Repeat suffixes retain the type's primary path for identity; overlap uses the actual declaration paths.
        var keyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var member in type.Members)
        {
            keyCounts[member.Key] = keyCounts.GetValueOrDefault(member.Key) + 1;
        }

        var seenInFile = new Dictionary<string, int>(StringComparer.Ordinal);
        var members = new List<MemberModel>();
        // Total order, so two members that start at the same byte are never left to input order (C39).
        foreach (var member in type.Members
                     .OrderBy(m => m.Span.StartByte)
                     .ThenBy(m => m.Span.EndByte)
                     .ThenBy(m => m.Key, StringComparer.Ordinal)
                     .ThenBy(m => m.Signature, StringComparer.Ordinal)
                     .ThenBy(m => m.Kind, StringComparer.Ordinal)
                     .ThenBy(m => m.Access, StringComparer.Ordinal))
        {
            var key = Suffixed(member.Key, member.Key, keyCounts, seenInFile, file);
            finalKeys[member] = key;
            members.Add(new MemberModel(key, member.Name, member.Kind, member.Access, member.Modifiers, member.Signature, member.Span));
            if (member.Declarations.Count > 0)
            {
                locations.Add((type.Language, typeId, key), member.Declarations);
            }
            else if (type.Files is not { Count: > 1 })
            {
                locations.Add((type.Language, typeId, key), [new MemberDeclaration(file, member.Span)]);
            }
        }

        foreach (var (key, count) in keyCounts.Where(pair => pair.Value > 1))
        {
            duplicates.Add("member " + Describe(key, count, typeId));
        }

        return members;
    }

    /// <summary>One <c>duplicates</c> entry: <c>class shop::X (2 definitions)</c>, or a member of a named type.</summary>
    static string Describe(string name, int count, string? ownerId = null) =>
        (ownerId is null ? name : name + " of " + ownerId)
        + " (" + count.ToString(CultureInfo.InvariantCulture) + " definitions)";

    /// <summary>
    /// D-21: <paramref name="name"/> itself when it occurs once; otherwise <c>name#path</c>, with <c>@2</c>,
    /// <c>@3</c> added from the second occurrence inside the same file. <paramref name="key"/> is what is
    /// counted: the name, or for a type the language and the name.
    /// </summary>
    static string Suffixed<TKey>(string name, TKey key, Dictionary<TKey, int> counts, Dictionary<TKey, int> seenInFile, string file)
        where TKey : notnull
    {
        if (counts[key] == 1)
        {
            return name;
        }

        var n = seenInFile[key] = seenInFile.GetValueOrDefault(key) + 1;
        return name + "#" + file + (n == 1 ? "" : "@" + n.ToString(CultureInfo.InvariantCulture));
    }
}
