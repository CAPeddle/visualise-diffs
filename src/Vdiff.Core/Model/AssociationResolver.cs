using Vdiff.Core.Extraction;

namespace Vdiff.Core.Model;

/// <summary>
/// The one rule that turns a field into an association edge, for every language (D-11 as amended, D-13).
/// Only a member of kind <c>field</c> can produce one. An edge exists only when the field's type resolves
/// to a modelled type of the same language, and never to the type itself: <c>std::vector&lt;Formatter&gt;</c>,
/// <c>int</c> and <c>System::Object</c> (not modelled) give none. C++ and C++/CLI resolve the written type
/// with <see cref="BaseResolver"/>; C# takes the semantic extractor's resolved id and accepts it only when
/// that id is a modelled C# type, so the syntactic rule is never applied to C#.
/// </summary>
public static class AssociationResolver
{
    const string GcRoot = "gcroot<";
    const string MsclrGcRoot = "msclr::gcroot<";

    /// <summary>
    /// The model's types indexed once, so resolving a field costs a lookup instead of a scan over every
    /// type (T-04-15). It narrows the candidates by language and last name segment, which every match of
    /// <see cref="BaseResolver.Resolve"/> shares, so the answer equals a full scan.
    /// </summary>
    public sealed class CandidateIndex
    {
        static readonly IReadOnlyList<TypeModel> None = [];

        readonly Dictionary<(string Language, string Last), List<TypeModel>> _byLastSegment = [];
        readonly HashSet<(string Language, string Id)> _ids = [];

        public CandidateIndex(IReadOnlyList<TypeModel> types)
        {
            foreach (var type in types)
            {
                _ids.Add((type.Language, type.Id));
                var key = (type.Language, LastSegment(type.Fqn));
                if (!_byLastSegment.TryGetValue(key, out var list))
                {
                    _byLastSegment[key] = list = [];
                }

                list.Add(type);
            }
        }

        internal IReadOnlyList<TypeModel> Named(string language, string stripped) =>
            _byLastSegment.TryGetValue((language, LastSegment(stripped)), out var list) ? list : None;

        internal bool Has(string language, string id) => _ids.Contains((language, id));

        static string LastSegment(string name)
        {
            var at = name.LastIndexOf("::", StringComparison.Ordinal);
            return at < 0 ? name : name[(at + 2)..];
        }
    }

    /// <summary>
    /// The field's declared type as written, minus cv-qualifiers, <c>*</c>, <c>&amp;</c>, <c>^</c>, <c>%</c> and
    /// an outer <c>gcroot&lt;...&gt;</c>, whitespace collapsed. Template arguments stay as written, like a base's
    /// <c>to_name</c>.
    /// </summary>
    public static string ToName(string fieldType)
    {
        var name = string.Join(' ', fieldType.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        string previous;
        do
        {
            previous = name;
            name = TrimQualifiers(name);
            name = UnwrapGcRoot(name);
        }
        while (name != previous);

        return name;
    }

    /// <summary>
    /// The edge for <paramref name="member"/> of <paramref name="from"/>, or null. <paramref name="via"/> is the
    /// member's final key in the model (a repeated key carries its path suffix); it defaults to the member's own key.
    /// </summary>
    public static EdgeModel? Resolve(ExtractedMember member, TypeModel from, CandidateIndex candidates, string? via = null)
    {
        if (member.Kind != "field" || member.FieldType is null)
        {
            return null;
        }

        var toName = ToName(member.FieldType);
        if (toName.Length == 0)
        {
            return null;
        }

        TypeRef? target;
        if (from.Language == Languages.CSharp)
        {
            var id = member.FieldTypeResolvedId;
            target = id is not null && candidates.Has(Languages.CSharp, id) && !string.Equals(id, from.Id, StringComparison.Ordinal)
                ? new TypeRef(Languages.CSharp, id)
                : null;
        }
        else
        {
            target = BaseResolver.Resolve(toName, from, candidates.Named(from.Language, BaseResolver.Strip(toName)));
        }

        return target is null
            ? null
            : new EdgeModel(EdgeKinds.Association, new TypeRef(from.Language, from.Id), target, toName, via ?? member.Key);
    }

    /// <summary><see cref="Resolve(ExtractedMember, TypeModel, CandidateIndex, string?)"/> over a plain candidate list.</summary>
    public static EdgeModel? Resolve(ExtractedMember member, TypeModel from, IReadOnlyList<TypeModel> candidates, string? via = null) =>
        Resolve(member, from, new CandidateIndex(candidates), via);

    static string TrimQualifiers(string name)
    {
        var text = name.Trim();
        string previous;
        do
        {
            previous = text;
            text = TrimStartWord(TrimStartWord(text, "const"), "volatile");
            text = TrimEndWord(TrimEndWord(text, "const"), "volatile");
            text = text.TrimEnd('*', '&', '^', '%', ' ');
        }
        while (text != previous);

        return text;
    }

    static string TrimStartWord(string text, string word) =>
        text.StartsWith(word, StringComparison.Ordinal) && (text.Length == word.Length || !IsIdentifierChar(text[word.Length]))
            ? text[word.Length..].TrimStart()
            : text;

    static string TrimEndWord(string text, string word) =>
        text.EndsWith(word, StringComparison.Ordinal) && (text.Length == word.Length || !IsIdentifierChar(text[text.Length - word.Length - 1]))
            ? text[..^word.Length].TrimEnd()
            : text;

    static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>One outer <c>gcroot&lt;T&gt;</c> becomes <c>T</c>, when the closing bracket of the first <c>&lt;</c> is the last character.</summary>
    static string UnwrapGcRoot(string text)
    {
        var prefix = text.StartsWith(MsclrGcRoot, StringComparison.Ordinal) ? MsclrGcRoot
            : text.StartsWith(GcRoot, StringComparison.Ordinal) ? GcRoot
            : null;
        if (prefix is null || !text.EndsWith('>'))
        {
            return text;
        }

        var depth = 0;
        for (var i = prefix.Length - 1; i < text.Length; i++)
        {
            if (text[i] == '<')
            {
                depth++;
            }
            else if (text[i] == '>' && --depth == 0)
            {
                return i == text.Length - 1 ? text[prefix.Length..^1].Trim() : text;
            }
        }

        return text;
    }
}
