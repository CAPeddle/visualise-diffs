using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Vdiff.Core.Model;
using static Vdiff.Core.Extraction.CSharp.CSharpSyntaxModel;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// What a semantic model adds to the walker's output, and nothing more (research Pattern 3): the full id of the type
/// each base resolves to, and the number of declaration-level type references that did not resolve. Ids, keys and
/// signatures never come from here, so a project that changes mode between runs keeps every one of them.
/// </summary>
static class CSharpSemantics
{
    /// <summary>The id of a walked type as ModelBuilder will compute it when it is not repeated: kind, space, fqn.</summary>
    internal static string WalkedId(ExtractedType type) =>
        type.Kind + " " + (type.Scope.Length == 0 ? type.Name : type.Scope + "." + type.Name);

    /// <summary>
    /// The walker's types with each base's <c>ResolvedId</c> and each field's <c>FieldTypeResolvedId</c> set, from
    /// <paramref name="model"/>. A base resolves only to a type that is in <paramref name="modelledIds"/>, the ids the
    /// walker emitted for this project, so a framework type or an error type gives no <c>to</c> and every <c>to</c>
    /// names a type of the model. A field's id is not narrowed to this project (<c>ModelBuilder</c> keeps only an id of
    /// a modelled <c>csharp</c> type, D-13); see <see cref="FieldTypeId"/> for what it names.
    /// </summary>
    internal static IReadOnlyList<ExtractedType> Resolve(
        SemanticModel model,
        IReadOnlyList<WalkedType> walked,
        IReadOnlySet<string> modelledIds,
        CancellationToken token)
    {
        var resolved = new List<ExtractedType>(walked.Count);
        foreach (var (type, declaration) in walked.Select(w => (w.Type, w.Declaration)))
        {
            token.ThrowIfCancellationRequested();

            // A delegate has no declaration to read (null), no bases and no fields.
            if (declaration is null)
            {
                resolved.Add(type);
                continue;
            }

            var members = type.Members;
            if (declaration is TypeDeclarationSyntax typeDeclaration && type.Members.Any(m => m.Kind == "field"))
            {
                var fieldIds = new Dictionary<string, string?>(StringComparer.Ordinal);
                foreach (var field in typeDeclaration.Members.OfType<FieldDeclarationSyntax>())
                {
                    var id = FieldTypeId(model.GetTypeInfo(field.Declaration.Type, token).Type);
                    foreach (var declarator in field.Declaration.Variables)
                    {
                        fieldIds.TryAdd(declarator.Identifier.ValueText, id);
                    }
                }

                members = [.. members.Select(m => m.Kind == "field" && fieldIds.TryGetValue(m.Name, out var id) ? m with { FieldTypeResolvedId = id } : m)];
            }

            var bases = type.Bases;
            if (declaration.BaseList is not null && type.Bases.Count > 0)
            {
                var byWritten = new Dictionary<string, string?>(StringComparer.Ordinal);
                foreach (var syntax in declaration.BaseList.Types)
                {
                    var written = Collapse(syntax.Type);
                    if (!byWritten.ContainsKey(written))
                    {
                        var id = IdOf(model.GetTypeInfo(syntax.Type, token).Type);
                        byWritten[written] = id is not null && modelledIds.Contains(id) ? id : null;
                    }
                }

                bases = [.. bases.Select(b => b with { ResolvedId = byWritten.GetValueOrDefault(b.Written) })];
            }

            resolved.Add(type with { Bases = bases, Members = members });
        }

        return resolved;
    }

    /// <summary>
    /// The id a field's declared type names for an association edge (D-13): the element type of an array (any rank,
    /// nested) and the type argument of <c>Nullable&lt;T&gt;</c>, then the id of a named type that is not a constructed
    /// generic. <c>List&lt;B&gt;</c> and <c>Box&lt;B&gt;</c> therefore give null whatever <c>B</c> is, and so do an
    /// unresolved type, a pointer, a type parameter and a tuple. The id is not checked against the model here: the
    /// builder keeps only one that names a modelled <c>csharp</c> type.
    /// </summary>
    static string? FieldTypeId(ITypeSymbol? symbol)
    {
        while (true)
        {
            switch (symbol)
            {
                case IArrayTypeSymbol array:
                    symbol = array.ElementType;
                    continue;
                case INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable when nullable.TypeArguments.Length == 1:
                    symbol = nullable.TypeArguments[0];
                    continue;
                case INamedTypeSymbol { IsGenericType: false } named:
                    return IdOf(named);
                default:
                    return null;
            }
        }
    }

    /// <summary>
    /// The declaration-level type references in <paramref name="root"/>, all of them and those whose type is an error
    /// type: bases, field, property, event and indexer types, method, operator and delegate return types, and
    /// parameter types. Bodies are never bound, and raw diagnostics are not counted because a missing core library
    /// alone gives many (research Pitfall 11). The unresolved count is what a file reports as
    /// <c>unresolved_symbols</c> and the numerator of the threshold; the total is its denominator.
    /// </summary>
    internal static (int Total, int Unresolved) CountReferences(SemanticModel model, CompilationUnitSyntax root, CancellationToken token)
    {
        var total = 0;
        var unresolved = 0;
        foreach (var syntax in DeclarationTypes(root.Members))
        {
            token.ThrowIfCancellationRequested();
            total++;
            var type = model.GetTypeInfo(syntax, token).Type;
            if (type is null || type.TypeKind == TypeKind.Error)
            {
                unresolved++;
            }
        }

        return (total, unresolved);
    }

    /// <summary>
    /// The full id (<c>class Synthetic.Orders.Document</c>) of the named type behind <paramref name="symbol"/>, from its
    /// original definition so <c>Base&lt;int&gt;</c> reads as <c>class Ns.Base&lt;&gt;</c>, with the arity marker the
    /// README Identity rules give a generic type. Null for an error type, an array, a type parameter or any other
    /// type kind the model has no id for.
    /// </summary>
    static string? IdOf(ITypeSymbol? symbol)
    {
        if (symbol is not INamedTypeSymbol named || named.TypeKind == TypeKind.Error)
        {
            return null;
        }

        var definition = named.OriginalDefinition;
        var kind = definition.TypeKind switch
        {
            TypeKind.Class => definition.IsRecord ? "record" : "class",
            TypeKind.Struct => definition.IsRecord ? "record" : "struct",
            TypeKind.Interface => "interface",
            TypeKind.Enum => "enum",
            TypeKind.Delegate => "delegate",
            _ => null,
        };
        if (kind is null)
        {
            return null;
        }

        var parts = new List<string>();
        for (var type = definition; type is not null; type = type.ContainingType)
        {
            parts.Add(type.Name + (type.Arity == 0 ? "" : "<" + new string(',', type.Arity - 1) + ">"));
        }

        for (var ns = definition.ContainingNamespace; ns is { IsGlobalNamespace: false }; ns = ns.ContainingNamespace)
        {
            parts.Add(ns.Name);
        }

        parts.Reverse();
        return kind + " " + string.Join('.', parts);
    }

    static IEnumerable<TypeSyntax> DeclarationTypes(SyntaxList<MemberDeclarationSyntax> members)
    {
        foreach (var member in members)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (member)
            {
                case BaseNamespaceDeclarationSyntax ns:
                    foreach (var type in DeclarationTypes(ns.Members))
                    {
                        yield return type;
                    }

                    break;
                case TypeDeclarationSyntax declaration:
                    if (declaration.BaseList is { } baseList)
                    {
                        foreach (var b in baseList.Types)
                        {
                            yield return b.Type;
                        }
                    }

                    foreach (var type in Parameters(declaration.ParameterList))
                    {
                        yield return type;
                    }

                    foreach (var type in DeclarationTypes(declaration.Members))
                    {
                        yield return type;
                    }

                    break;
                case DelegateDeclarationSyntax delegateDeclaration:
                    yield return delegateDeclaration.ReturnType;
                    foreach (var type in Parameters(delegateDeclaration.ParameterList))
                    {
                        yield return type;
                    }

                    break;
                case FieldDeclarationSyntax field:
                    yield return field.Declaration.Type;
                    break;
                case EventFieldDeclarationSyntax eventField:
                    yield return eventField.Declaration.Type;
                    break;
                case EventDeclarationSyntax eventDeclaration:
                    yield return eventDeclaration.Type;
                    break;
                case PropertyDeclarationSyntax property:
                    yield return property.Type;
                    break;
                case IndexerDeclarationSyntax indexer:
                    yield return indexer.Type;
                    foreach (var type in Parameters(indexer.ParameterList))
                    {
                        yield return type;
                    }

                    break;
                case MethodDeclarationSyntax method:
                    yield return method.ReturnType;
                    foreach (var type in Parameters(method.ParameterList))
                    {
                        yield return type;
                    }

                    break;
                case OperatorDeclarationSyntax operatorDeclaration:
                    yield return operatorDeclaration.ReturnType;
                    foreach (var type in Parameters(operatorDeclaration.ParameterList))
                    {
                        yield return type;
                    }

                    break;
                case ConversionOperatorDeclarationSyntax conversion:
                    yield return conversion.Type;
                    foreach (var type in Parameters(conversion.ParameterList))
                    {
                        yield return type;
                    }

                    break;
                case ConstructorDeclarationSyntax constructor:
                    foreach (var type in Parameters(constructor.ParameterList))
                    {
                        yield return type;
                    }

                    break;
            }
        }
    }

    static IEnumerable<TypeSyntax> Parameters(BaseParameterListSyntax? list) =>
        list is null ? [] : list.Parameters.Select(p => p.Type).OfType<TypeSyntax>();
}
