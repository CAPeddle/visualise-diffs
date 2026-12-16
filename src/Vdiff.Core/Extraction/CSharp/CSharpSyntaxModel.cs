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
/// Every declaration shape it emits is spelled in the README Identity <c>csharp</c> section: class, struct, interface,
/// enum, record and delegate types, and method, constructor, finalizer, field, property, indexer, event, operator,
/// conversion and enumerator members.
/// </summary>
public static class CSharpSyntaxModel
{
    /// <summary>
    /// The deepest nesting of namespaces and types the walker follows. Hostile input beyond it ends the file's walk
    /// with an <see cref="InsufficientExecutionStackException"/>, as running out of stack does, so a deep file reads as
    /// partial and never crashes the run (T-04-22). The count does not depend on the machine's stack size.
    /// </summary>
    public const int MaxNesting = 64;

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
    internal sealed record WalkedType(ExtractedType Type, MemberDeclarationSyntax Declaration);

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
    /// is one member, the first in that order, with the union of both declarations' modifiers.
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
        var kept = new Dictionary<(string Kind, string Key), int>();
        for (var part = 0; part < ordered.Count; part++)
        {
            foreach (var member in ordered[part].Members)
            {
                if (owner.TryGetValue((member.Kind, member.Key), out var earlier) && earlier != part)
                {
                    // The other declaration of a partial member adds its modifiers (`async` is written on one only).
                    var index = kept[(member.Kind, member.Key)];
                    members[index] = members[index] with
                    {
                        Modifiers = [.. members[index].Modifiers.Concat(member.Modifiers).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                        Declarations = [.. members[index].Declarations.Concat(member.Declarations).Distinct()],
                    };
                    continue;
                }

                owner[(member.Kind, member.Key)] = part;
                kept.TryAdd((member.Kind, member.Key), members.Count);
                members.Add(member);
            }
        }

        var bases = ordered
            .SelectMany(p => p.Bases)
            .GroupBy(b => b.Written, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(MergeBase)
            .ToList();

        return first with
        {
            Access = access,
            Files = [.. ordered.Select(p => p.File).Distinct(StringComparer.Ordinal)],
            Modifiers = [.. ordered.SelectMany(p => p.Modifiers).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            Bases = bases,
            Members = members,
            TypeDeclarations = [.. ordered.SelectMany(p => p.TypeDeclarations).Distinct()],
        };
    }

    static ExtractedBase MergeBase(IGrouping<string, ExtractedBase> parts)
    {
        var unresolved = new ExtractedBase(parts.Key, null);
        ExtractedBase? bound = null;
        HashSet<MemberDeclaration>? locations = null;
        foreach (var part in parts.Where(p => p.ResolvedId is not null))
        {
            if (bound is not null && !string.Equals(bound.ResolvedId, part.ResolvedId, StringComparison.Ordinal))
            {
                return unresolved;
            }

            bound ??= part;
            if (part.TargetDeclarations is not { } declarations)
            {
                continue;
            }

            if (locations is null)
            {
                locations = declarations.ToHashSet();
            }
            else if (locations.Overlaps(declarations))
            {
                locations.UnionWith(declarations);
            }
            else
            {
                return unresolved;
            }
        }

        return bound is null ? unresolved
            : bound with { TargetDeclarations = locations is null ? null : [.. locations] };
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
        string _declaredNamespace = "";
        string? _enclosingKind;
        int _depth;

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

        // A `record` and a `record struct` are one syntax node type; the keyword after `record` tells them apart.
        public override void VisitRecordDeclaration(RecordDeclarationSyntax node) => AddType(node, "record", node.TypeParameterList, node.Members);

        public override void VisitDelegateDeclaration(DelegateDeclarationSyntax node) => AddDelegate(node);

        void VisitMembers(SyntaxList<MemberDeclarationSyntax> members)
        {
            foreach (var member in members)
            {
                Visit(member);
            }
        }

        /// <summary>Counts one level of nesting; a file nested deeper than <see cref="MaxNesting"/> ends the walk (T-04-22).</summary>
        void Descend()
        {
            // Hostile nesting must end this file's walk with an exception the extractor handles, never a stack overflow.
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (++_depth > MaxNesting)
            {
                throw new InsufficientExecutionStackException("Declarations are nested deeper than " + MaxNesting + " levels.");
            }
        }

        void InNamespace(BaseNamespaceDeclarationSyntax node)
        {
            Descend();
            var outer = _scope;
            var outerNamespace = _declaredNamespace;
            var name = string.Concat(node.Name.DescendantTokens().Select(t => t.Text));
            _scope = outer.Length == 0 ? name : outer + "." + name;
            _declaredNamespace = outerNamespace.Length == 0 ? name : outerNamespace + "." + name;
            VisitMembers(node.Members);
            _declaredNamespace = outerNamespace;
            _scope = outer;
            _depth--;
        }

        /// <summary>The access of a type declared with <paramref name="modifiers"/>: the declared one, else the language default.</summary>
        string TypeAccess(IReadOnlyCollection<string> modifiers) =>
            DeclaredAccess(modifiers) ?? (_enclosingKind is null ? "internal" : _enclosingKind == "interface" ? "public" : "private");

        void AddType(
            BaseTypeDeclarationSyntax node,
            string kind,
            TypeParameterListSyntax? typeParameters,
            SyntaxList<MemberDeclarationSyntax> members)
        {
            Descend();
            if (node.Identifier.IsMissing)
            {
                _depth--;
                return;
            }

            var name = node.Identifier.ValueText + ArityMarker(typeParameters);
            var modifiers = node.Modifiers.Select(m => m.ValueText).ToList();
            var isPartial = modifiers.Contains("partial");
            var access = TypeAccess(modifiers);

            var bases = kind == "enum" || node.BaseList is null
                ? []
                : node.BaseList.Types.Select(b => Collapse(b.Type)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

            // A record struct is kind `record` with the modifier `struct`; the keyword is not a modifier token of the node.
            var kept = modifiers.Where(m => m != "partial" && !AccessKeywords.Contains(m));
            if (node is RecordDeclarationSyntax record && record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword))
            {
                kept = kept.Append("struct");
            }

            var memberModels = new List<ExtractedMember>();
            foreach (var member in members)
            {
                memberModels.AddRange(Members(member, kind).Select(WithDeclaration));
            }

            if (node is EnumDeclarationSyntax enumeration)
            {
                memberModels.AddRange(Enumerators(enumeration).Select(WithDeclaration));
            }

            var span = Span(node);
            var type = new ExtractedType(
                Languages.CSharp,
                kind,
                name,
                _scope,
                access,
                isPartial,
                _path,
                isPartial ? [_path] : null,
                [.. kept.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                [.. bases.Select(written => new ExtractedBase(written, null))],
                span,
                memberModels)
            {
                DeclaredNamespace = _declaredNamespace,
                TypeDeclarations = [new MemberDeclaration(_path, span)],
            };
            _walked.Add(new WalkedType(type, node));

            // Nested types: their scope is this type's fqn, arity marker included (README Identity, csharp).
            var outerScope = _scope;
            var outerKind = _enclosingKind;
            _scope = outerScope.Length == 0 ? name : outerScope + "." + name;
            _enclosingKind = kind;
            VisitMembers(members);
            _scope = outerScope;
            _enclosingKind = outerKind;
            _depth--;
        }

        /// <summary>
        /// A delegate is a type of kind <c>delegate</c> with one member of kind <c>method</c> named for it, whose
        /// signature is the declaration (README Identity, csharp): the type has no signature field, and without the
        /// member a change to the delegate's parameters or return type would leave no trace in the model.
        /// </summary>
        void AddDelegate(DelegateDeclarationSyntax node)
        {
            if (node.Identifier.IsMissing)
            {
                return;
            }

            var name = node.Identifier.ValueText + ArityMarker(node.TypeParameterList);
            var modifiers = node.Modifiers.Select(m => m.ValueText).ToList();
            var access = TypeAccess(modifiers);
            var parameters = Collapse(node.ParameterList);
            var typeParameters = node.TypeParameterList is null ? "" : Collapse(node.TypeParameterList);
            var span = Span(node);
            var invoke = new ExtractedMember(
                node.Identifier.ValueText,
                "method",
                access,
                WrittenModifiers(node.Modifiers),
                name + parameters,
                Collapse(node.ReturnType) + " " + node.Identifier.ValueText + typeParameters + parameters,
                span,
                null,
                null);

            var type = new ExtractedType(
                Languages.CSharp,
                "delegate",
                name,
                _scope,
                access,
                false,
                _path,
                null,
                [.. modifiers.Where(m => !AccessKeywords.Contains(m)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                [],
                span,
                [WithDeclaration(invoke)])
            {
                DeclaredNamespace = _declaredNamespace,
                TypeDeclarations = [new MemberDeclaration(_path, span)],
            };
            _walked.Add(new WalkedType(type, node));
        }

        ExtractedMember WithDeclaration(ExtractedMember member) =>
            member with { Declarations = [new MemberDeclaration(_path, member.Span)] };

        /// <summary>
        /// The members one declaration contributes. A declaration with no name is a syntax error the file's error count
        /// already carries and has no identity to model, so it gives none. Accessors, backing fields and the members a
        /// compiler adds to a record or a class never appear, because only declarations are read (Pitfall 5).
        /// </summary>
        IEnumerable<ExtractedMember> Members(MemberDeclarationSyntax member, string ownerKind)
        {
            switch (member)
            {
                case MethodDeclarationSyntax { Identifier.IsMissing: false } method:
                    yield return Method(method, ownerKind);
                    break;
                case ConstructorDeclarationSyntax { Identifier.IsMissing: false } constructor:
                    yield return Constructor(constructor, ownerKind);
                    break;
                case DestructorDeclarationSyntax { Identifier.IsMissing: false } finalizer:
                    yield return Finalizer(finalizer, ownerKind);
                    break;
                case FieldDeclarationSyntax field:
                    foreach (var model in Fields(field, ownerKind))
                    {
                        yield return model;
                    }

                    break;
                case PropertyDeclarationSyntax { Identifier.IsMissing: false } property:
                    yield return Property(property, ownerKind);
                    break;
                case IndexerDeclarationSyntax indexer:
                    yield return Indexer(indexer, ownerKind);
                    break;
                case EventFieldDeclarationSyntax eventField:
                    foreach (var model in EventFields(eventField, ownerKind))
                    {
                        yield return model;
                    }

                    break;
                case EventDeclarationSyntax { Identifier.IsMissing: false } eventDeclaration:
                    yield return Event(eventDeclaration, ownerKind);
                    break;
                case OperatorDeclarationSyntax { OperatorToken.IsMissing: false } operatorDeclaration:
                    yield return Operator(operatorDeclaration, ownerKind);
                    break;
                case ConversionOperatorDeclarationSyntax { Type.IsMissing: false } conversion:
                    yield return Conversion(conversion, ownerKind);
                    break;
            }
        }

        /// <summary>The interface a member implements explicitly, as written, with its dot (<c>IFoo.</c>); empty otherwise.</summary>
        static string ExplicitPrefix(ExplicitInterfaceSpecifierSyntax? specifier) =>
            specifier is null ? "" : Collapse(specifier.Name) + ".";

        ExtractedMember Method(MethodDeclarationSyntax node, string ownerKind)
        {
            var written = ExplicitPrefix(node.ExplicitInterfaceSpecifier) + node.Identifier.ValueText;
            var parameters = Collapse(node.ParameterList);
            var typeParameters = node.TypeParameterList is null ? "" : Collapse(node.TypeParameterList);
            return new ExtractedMember(
                written,
                "method",
                MemberAccess(node.Modifiers, ownerKind, node.ExplicitInterfaceSpecifier),
                WrittenModifiers(node.Modifiers),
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
                WrittenModifiers(node.Modifiers),
                node.Identifier.ValueText + parameters,
                node.Identifier.ValueText + parameters,
                Span(node),
                null,
                null);
        }

        ExtractedMember Finalizer(DestructorDeclarationSyntax node, string ownerKind)
        {
            var written = "~" + node.Identifier.ValueText;
            var parameters = Collapse(node.ParameterList);
            return new ExtractedMember(
                written,
                "method",
                MemberAccess(node.Modifiers, ownerKind),
                WrittenModifiers(node.Modifiers),
                written + parameters,
                written + parameters,
                Span(node),
                null,
                null);
        }

        /// <summary>
        /// A field member per declarator. <c>FieldType</c> is the declared type as written with a trailing <c>?</c> and
        /// the array rank specifiers removed (D-13), so <c>B?</c>, <c>B[]</c> and <c>B</c> all read <c>B</c>; the
        /// signature keeps the type exactly as written. An auto-property is not a field and carries no field type.
        /// </summary>
        IEnumerable<ExtractedMember> Fields(FieldDeclarationSyntax node, string ownerKind)
        {
            var type = Collapse(node.Declaration.Type);
            var fieldType = Collapse(ElementType(node.Declaration.Type));
            var access = MemberAccess(node.Modifiers, ownerKind);
            var modifiers = WrittenModifiers(node.Modifiers);
            var span = Span(node);
            foreach (var declarator in node.Declaration.Variables.Where(v => !v.Identifier.IsMissing))
            {
                var name = declarator.Identifier.ValueText;
                yield return new ExtractedMember(name, "field", access, modifiers, name, type + " " + name, span, fieldType, null);
            }
        }

        /// <summary>The type inside any number of array and nullable annotations: <c>B?[,][]</c> gives <c>B</c>.</summary>
        static TypeSyntax ElementType(TypeSyntax type)
        {
            while (true)
            {
                switch (type)
                {
                    case ArrayTypeSyntax array:
                        type = array.ElementType;
                        break;
                    case NullableTypeSyntax nullable:
                        type = nullable.ElementType;
                        break;
                    default:
                        return type;
                }
            }
        }

        ExtractedMember Property(PropertyDeclarationSyntax node, string ownerKind)
        {
            var written = ExplicitPrefix(node.ExplicitInterfaceSpecifier) + node.Identifier.ValueText;
            return new ExtractedMember(
                written,
                "property",
                MemberAccess(node.Modifiers, ownerKind, node.ExplicitInterfaceSpecifier),
                WrittenModifiers(node.Modifiers),
                written,
                Collapse(node.Type) + " " + written,
                Span(node),
                null,
                null);
        }

        /// <summary>An indexer is a <c>property</c> named <c>this</c>, keyed by its parameter types only (<c>this[int, string]</c>).</summary>
        ExtractedMember Indexer(IndexerDeclarationSyntax node, string ownerKind)
        {
            var written = ExplicitPrefix(node.ExplicitInterfaceSpecifier) + "this";
            var types = string.Join(
                ", ",
                node.ParameterList.Parameters.Select(p => string.Join(' ', p.Modifiers.Select(m => m.Text).Append(p.Type is null ? "" : Collapse(p.Type)))));
            return new ExtractedMember(
                written,
                "property",
                MemberAccess(node.Modifiers, ownerKind, node.ExplicitInterfaceSpecifier),
                WrittenModifiers(node.Modifiers),
                written + "[" + types + "]",
                Collapse(node.Type) + " " + written + Collapse(node.ParameterList),
                Span(node),
                null,
                null);
        }

        IEnumerable<ExtractedMember> EventFields(EventFieldDeclarationSyntax node, string ownerKind)
        {
            var type = Collapse(node.Declaration.Type);
            var access = MemberAccess(node.Modifiers, ownerKind);
            var modifiers = WrittenModifiers(node.Modifiers);
            var span = Span(node);
            foreach (var declarator in node.Declaration.Variables.Where(v => !v.Identifier.IsMissing))
            {
                var name = declarator.Identifier.ValueText;
                yield return new ExtractedMember(name, "event", access, modifiers, name, "event " + type + " " + name, span, null, null);
            }
        }

        ExtractedMember Event(EventDeclarationSyntax node, string ownerKind)
        {
            var written = ExplicitPrefix(node.ExplicitInterfaceSpecifier) + node.Identifier.ValueText;
            return new ExtractedMember(
                written,
                "event",
                MemberAccess(node.Modifiers, ownerKind, node.ExplicitInterfaceSpecifier),
                WrittenModifiers(node.Modifiers),
                written,
                "event " + Collapse(node.Type) + " " + written,
                Span(node),
                null,
                null);
        }

        /// <summary>An operator is a <c>method</c> named <c>operator +</c> (or <c>operator checked +</c>), as for C++.</summary>
        ExtractedMember Operator(OperatorDeclarationSyntax node, string ownerKind)
        {
            var written = ExplicitPrefix(node.ExplicitInterfaceSpecifier)
                + "operator " + (node.CheckedKeyword.IsKind(SyntaxKind.CheckedKeyword) ? "checked " : "") + node.OperatorToken.Text;
            var parameters = Collapse(node.ParameterList);
            return new ExtractedMember(
                written,
                "method",
                MemberAccess(node.Modifiers, ownerKind, node.ExplicitInterfaceSpecifier),
                WrittenModifiers(node.Modifiers),
                written + parameters,
                Collapse(node.ReturnType) + " " + written + parameters,
                Span(node),
                null,
                null);
        }

        /// <summary>A conversion is a <c>method</c> named for its target type (<c>operator int</c>); its signature starts with <c>implicit</c> or <c>explicit</c>.</summary>
        ExtractedMember Conversion(ConversionOperatorDeclarationSyntax node, string ownerKind)
        {
            var written = ExplicitPrefix(node.ExplicitInterfaceSpecifier)
                + "operator " + (node.CheckedKeyword.IsKind(SyntaxKind.CheckedKeyword) ? "checked " : "") + Collapse(node.Type);
            var parameters = Collapse(node.ParameterList);
            return new ExtractedMember(
                written,
                "method",
                MemberAccess(node.Modifiers, ownerKind, node.ExplicitInterfaceSpecifier),
                WrittenModifiers(node.Modifiers),
                written + parameters,
                node.ImplicitOrExplicitKeyword.Text + " " + written + parameters,
                Span(node),
                null,
                null);
        }

        /// <summary>An enum's members are <c>enumerator</c>s with access <c>none</c>, as for C++; the signature keeps the value as written.</summary>
        IEnumerable<ExtractedMember> Enumerators(EnumDeclarationSyntax node)
        {
            foreach (var member in node.Members.Where(m => !m.Identifier.IsMissing))
            {
                var name = member.Identifier.ValueText;
                var signature = member.EqualsValue is null ? name : name + " " + Collapse(member.EqualsValue);
                yield return new ExtractedMember(name, "enumerator", "none", [], name, signature, Span(member), null, null);
            }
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

        /// <summary>
        /// The declared access, else the default of the enclosing type: <c>public</c> in an interface, <c>private</c>
        /// otherwise. An explicit interface implementation has no declared access and is <c>private</c> wherever it is.
        /// </summary>
        static string MemberAccess(SyntaxTokenList modifiers, string ownerKind, ExplicitInterfaceSpecifierSyntax? implemented = null) =>
            implemented is not null
                ? "private"
                : DeclaredAccess([.. modifiers.Select(m => m.ValueText)]) ?? (ownerKind == "interface" ? "public" : "private");

        /// <summary>
        /// The modifiers as written, without the access keywords, each once, in ordinal order (README Identity, csharp).
        /// Nothing implied is added: a <c>const</c> field is not also <c>static</c>.
        /// </summary>
        static IReadOnlyList<string> WrittenModifiers(SyntaxTokenList modifiers) =>
            [.. modifiers.Select(m => m.ValueText).Where(m => !AccessKeywords.Contains(m)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }
}
