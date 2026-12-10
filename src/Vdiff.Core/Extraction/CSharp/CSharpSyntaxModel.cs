using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Vdiff.Core.Model;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// The one place C# ids, keys, signatures, access and spans come from (research Pattern 3). It walks the syntax
/// tree only, so a project that changes extraction mode between base and head cannot change any of them, and the
/// accessor methods, backing fields and implicit members a symbol walk would return never appear (Pitfall 5).
/// This plan covers class, struct, interface and enum declarations with method, constructor, field and property
/// members; 04-09 adds the other declaration kinds.
/// </summary>
public static class CSharpSyntaxModel
{
    /// <summary>
    /// The types declared in <paramref name="tree"/>, nested types included, with every base as written (no
    /// <c>ResolvedId</c>). <paramref name="path"/> is the repository-relative path the model reports and
    /// <paramref name="offsets"/> the table built from the file's raw bytes that every span is cut through.
    /// </summary>
    public static IReadOnlyList<ExtractedType> Walk(SyntaxTree tree, string path, Utf8Offsets offsets) =>
        [.. WalkDeclarations(tree, path, offsets).Select(w => w.Type)];

    /// <summary>
    /// <see cref="Walk"/> with the declaration each type came from, so the semantic pass enriches exactly the
    /// types the walker emitted and adds none of its own (research Pattern 3).
    /// </summary>
    internal static IReadOnlyList<WalkedType> WalkDeclarations(SyntaxTree tree, string path, Utf8Offsets offsets)
    {
        var walker = new Walker(path, offsets);
        walker.Visit(tree.GetRoot());
        return walker.Walked;
    }

    /// <summary>A type the walker emitted and the declaration it was read from.</summary>
    internal sealed record WalkedType(ExtractedType Type, BaseTypeDeclarationSyntax Declaration);

    /// <summary>
    /// The project's walked types as the extractor outputs them: the parts of each partial type merged into one
    /// (README, Type access and partial types), every other type unchanged so <c>ModelBuilder</c> applies its repeat
    /// suffixes. Parts are grouped by (kind, scope, name), so <c>Foo</c> and <c>Foo&lt;&gt;</c> stay two types and a
    /// non-partial declaration of the same id is never merged into a partial one. A merged type takes the place of its
    /// first part in the list, and the result does not depend on the order the parts arrive in.
    /// </summary>
    public static IReadOnlyList<ExtractedType> Finish(IReadOnlyList<ExtractedType> types)
    {
        if (!types.Any(t => t.Partial))
        {
            return types;
        }

        var enclosingKinds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in types)
        {
            enclosingKinds.TryAdd(Fqn(type), type.Kind);
        }

        var groups = types
            .Where(t => t.Partial)
            .GroupBy(t => (t.Kind, t.Scope, t.Name))
            .ToDictionary(g => g.Key, g => g.ToList());
        var finished = new List<ExtractedType>(types.Count);
        var merged = new HashSet<(string, string, string)>();
        foreach (var type in types)
        {
            if (!type.Partial)
            {
                finished.Add(type);
            }
            else if (merged.Add((type.Kind, type.Scope, type.Name)))
            {
                finished.Add(Merge(groups[(type.Kind, type.Scope, type.Name)], enclosingKinds));
            }
        }

        return finished;
    }

    static string Fqn(ExtractedType type) => type.Scope.Length == 0 ? type.Name : type.Scope + "." + type.Name;

    /// <summary>
    /// One type from the parts of a partial type. <c>file</c> is the ordinally first file that holds a part and the
    /// span is the earliest part's in it; members follow in file order, then source order. A member of the same kind
    /// and key in two parts is a partial method or property declared in one part and implemented in the other, so it
    /// is one member, the first in that order.
    /// </summary>
    static ExtractedType Merge(List<ExtractedType> parts, IReadOnlyDictionary<string, string> enclosingKinds)
    {
        var ordered = parts
            .OrderBy(p => p.File, StringComparer.Ordinal)
            .ThenBy(p => p.Span.StartByte)
            .ThenBy(p => p.Span.EndByte)
            .ToList();
        var first = ordered[0];

        // A part that names no access gets the language default, so the declared access is the one that differs from it.
        var access = ordered.Select(p => p.Access).FirstOrDefault(a => a != DefaultAccess(first, enclosingKinds)) ?? first.Access;

        var members = new List<ExtractedMember>();
        var owner = new Dictionary<(string Kind, string Key), int>();
        for (var part = 0; part < ordered.Count; part++)
        {
            foreach (var member in ordered[part].Members)
            {
                if (owner.TryGetValue((member.Kind, member.Key), out var earlier) && earlier != part)
                {
                    continue;
                }

                owner[(member.Kind, member.Key)] = part;
                members.Add(member);
            }
        }

        var bases = ordered
            .SelectMany(p => p.Bases)
            .GroupBy(b => b.Written, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new ExtractedBase(g.Key, g.Select(b => b.ResolvedId).FirstOrDefault(id => id is not null)))
            .ToList();

        return first with
        {
            Access = access,
            Files = [.. ordered.Select(p => p.File).Distinct(StringComparer.Ordinal)],
            Modifiers = [.. ordered.SelectMany(p => p.Modifiers).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            Bases = bases,
            Members = members,
        };
    }

    /// <summary>The access a C# type has when its declaration names none (README Identity, csharp).</summary>
    static string DefaultAccess(ExtractedType type, IReadOnlyDictionary<string, string> enclosingKinds) =>
        type.Scope.Length > 0 && enclosingKinds.TryGetValue(type.Scope, out var kind)
            ? kind == "interface" ? "public" : "private"
            : "internal";

    /// <summary>
    /// The tokens of <paramref name="node"/> as written, with each run of whitespace, comments or line ends
    /// between two tokens collapsed to one space and none where the tokens touch.
    /// </summary>
    internal static string Collapse(SyntaxNode node)
    {
        var text = new StringBuilder();
        SyntaxToken previous = default;
        foreach (var token in node.DescendantTokens())
        {
            if (previous != default && (previous.TrailingTrivia.Count > 0 || token.LeadingTrivia.Count > 0))
            {
                text.Append(' ');
            }

            text.Append(token.Text);
            previous = token;
        }

        return text.ToString();
    }

    /// <summary>The unbound form of a type or method parameter list: nothing, or <c>&lt;&gt;</c>, <c>&lt;,&gt;</c> and so on.</summary>
    static string ArityMarker(TypeParameterListSyntax? parameters) =>
        parameters is null || parameters.Parameters.Count == 0 ? "" : "<" + new string(',', parameters.Parameters.Count - 1) + ">";

    sealed class Walker : CSharpSyntaxWalker
    {
        static readonly HashSet<string> AccessKeywords = new(StringComparer.Ordinal) { "public", "protected", "internal", "private" };

        readonly string _path;
        readonly Utf8Offsets _offsets;
        readonly List<WalkedType> _walked = [];

        // The enclosing namespaces joined by '.', or the enclosing type's fqn inside a type.
        string _scope = "";
        string? _enclosingKind;

        public Walker(string path, Utf8Offsets offsets)
        {
            _path = path;
            _offsets = offsets;
        }

        public IReadOnlyList<WalkedType> Walked => _walked;

        // Nothing below a type or namespace member list is walked unless it is overridden here: bodies, initialisers
        // and attribute arguments hold no type declarations.
        public override void DefaultVisit(SyntaxNode node)
        {
        }

        public override void VisitCompilationUnit(CompilationUnitSyntax node) => VisitMembers(node.Members);

        public override void VisitNamespaceDeclaration(NamespaceDeclarationSyntax node) => InNamespace(node);

        public override void VisitFileScopedNamespaceDeclaration(FileScopedNamespaceDeclarationSyntax node) => InNamespace(node);

        public override void VisitClassDeclaration(ClassDeclarationSyntax node) => AddType(node, "class", node.TypeParameterList, node.Members);

        public override void VisitStructDeclaration(StructDeclarationSyntax node) => AddType(node, "struct", node.TypeParameterList, node.Members);

        public override void VisitInterfaceDeclaration(InterfaceDeclarationSyntax node) => AddType(node, "interface", node.TypeParameterList, node.Members);

        public override void VisitEnumDeclaration(EnumDeclarationSyntax node) => AddType(node, "enum", null, default);

        void VisitMembers(SyntaxList<MemberDeclarationSyntax> members)
        {
            foreach (var member in members)
            {
                Visit(member);
            }
        }

        void InNamespace(BaseNamespaceDeclarationSyntax node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            var outer = _scope;
            var name = string.Concat(node.Name.DescendantTokens().Select(t => t.Text));
            _scope = outer.Length == 0 ? name : outer + "." + name;
            VisitMembers(node.Members);
            _scope = outer;
        }

        void AddType(
            BaseTypeDeclarationSyntax node,
            string kind,
            TypeParameterListSyntax? typeParameters,
            SyntaxList<MemberDeclarationSyntax> members)
        {
            // Hostile nesting must end this file's walk with an exception the extractor handles, never a stack overflow.
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.Identifier.IsMissing)
            {
                return;
            }

            var name = node.Identifier.ValueText + ArityMarker(typeParameters);
            var modifiers = node.Modifiers.Select(m => m.ValueText).ToList();
            var isPartial = modifiers.Contains("partial");
            var nested = _enclosingKind is not null;
            var access = DeclaredAccess(modifiers)
                ?? (nested ? (_enclosingKind == "interface" ? "public" : "private") : "internal");

            var bases = kind == "enum" || node.BaseList is null
                ? []
                : node.BaseList.Types.Select(b => Collapse(b.Type)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

            var memberModels = new List<ExtractedMember>();
            foreach (var member in members)
            {
                // A declaration with no name is a syntax error the file's error count already carries; it has no
                // identity to model. An explicit interface implementation is a shape the README does not list yet (04-09).
                switch (member)
                {
                    case MethodDeclarationSyntax { ExplicitInterfaceSpecifier: null, Identifier.IsMissing: false } method:
                        memberModels.Add(Method(method, kind));
                        break;
                    case ConstructorDeclarationSyntax { Identifier.IsMissing: false } constructor:
                        memberModels.Add(Constructor(constructor, kind));
                        break;
                    case FieldDeclarationSyntax field:
                        memberModels.AddRange(Fields(field, kind));
                        break;
                    case PropertyDeclarationSyntax { ExplicitInterfaceSpecifier: null, Identifier.IsMissing: false } property:
                        memberModels.Add(Property(property, kind));
                        break;
                }
            }

            var type = new ExtractedType(
                Languages.CSharp,
                kind,
                name,
                _scope,
                access,
                isPartial,
                _path,
                isPartial ? [_path] : null,
                [.. modifiers.Where(m => m != "partial" && !AccessKeywords.Contains(m)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                [.. bases.Select(written => new ExtractedBase(written, null))],
                Span(node),
                memberModels);
            _walked.Add(new WalkedType(type, node));

            // Nested types: their scope is this type's fqn, arity marker included (README Identity, csharp).
            var outerScope = _scope;
            var outerKind = _enclosingKind;
            _scope = outerScope.Length == 0 ? name : outerScope + "." + name;
            _enclosingKind = kind;
            VisitMembers(members);
            _scope = outerScope;
            _enclosingKind = outerKind;
        }

        ExtractedMember Method(MethodDeclarationSyntax node, string ownerKind)
        {
            var written = node.Identifier.ValueText;
            var parameters = Collapse(node.ParameterList);
            var typeParameters = node.TypeParameterList is null ? "" : Collapse(node.TypeParameterList);
            return new ExtractedMember(
                node.Identifier.ValueText,
                "method",
                MemberAccess(node.Modifiers, ownerKind),
                written + ArityMarker(node.TypeParameterList) + parameters,
                Collapse(node.ReturnType) + " " + written + typeParameters + parameters,
                Span(node),
                null,
                null);
        }

        ExtractedMember Constructor(ConstructorDeclarationSyntax node, string ownerKind)
        {
            var parameters = Collapse(node.ParameterList);
            return new ExtractedMember(
                node.Identifier.ValueText,
                "constructor",
                MemberAccess(node.Modifiers, ownerKind),
                node.Identifier.ValueText + parameters,
                node.Identifier.ValueText + parameters,
                Span(node),
                null,
                null);
        }

        IEnumerable<ExtractedMember> Fields(FieldDeclarationSyntax node, string ownerKind)
        {
            var type = Collapse(node.Declaration.Type);
            var access = MemberAccess(node.Modifiers, ownerKind);
            var span = Span(node);
            foreach (var declarator in node.Declaration.Variables.Where(v => !v.Identifier.IsMissing))
            {
                var name = declarator.Identifier.ValueText;
                yield return new ExtractedMember(name, "field", access, name, type + " " + name, span, null, null);
            }
        }

        ExtractedMember Property(PropertyDeclarationSyntax node, string ownerKind)
        {
            var written = node.Identifier.ValueText;
            return new ExtractedMember(
                written,
                "property",
                MemberAccess(node.Modifiers, ownerKind),
                written,
                Collapse(node.Type) + " " + written,
                Span(node),
                null,
                null);
        }

        SourceSpan Span(SyntaxNode node)
        {
            var span = node.Span;
            return new SourceSpan(
                _offsets.ByteOffset(span.Start),
                _offsets.ByteOffset(span.End),
                _offsets.Line(span.Start),
                _offsets.Line(span.End));
        }

        /// <summary>The declared accessibility, or null when the modifiers name none.</summary>
        static string? DeclaredAccess(IReadOnlyCollection<string> modifiers)
        {
            var isPublic = modifiers.Contains("public");
            var isProtected = modifiers.Contains("protected");
            var isInternal = modifiers.Contains("internal");
            var isPrivate = modifiers.Contains("private");
            return (isPublic, isProtected, isInternal, isPrivate) switch
            {
                (true, _, _, _) => "public",
                (_, true, true, _) => "protected-internal",
                (_, true, _, true) => "private-protected",
                (_, true, _, _) => "protected",
                (_, _, true, _) => "internal",
                (_, _, _, true) => "private",
                _ => null,
            };
        }

        /// <summary>The declared access, else the default of the enclosing type: <c>public</c> in an interface, <c>private</c> otherwise.</summary>
        static string MemberAccess(SyntaxTokenList modifiers, string ownerKind) =>
            DeclaredAccess([.. modifiers.Select(m => m.ValueText)]) ?? (ownerKind == "interface" ? "public" : "private");
    }
}
