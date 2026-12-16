using System.Text;
using Vdiff.Core.Model;

namespace Vdiff.Core.Diff;

internal sealed record MemberRenameMatch(MemberModel Before, MemberModel After);

internal static class MemberRenameMatcher
{
    internal static IReadOnlyDictionary<string, MemberRenameMatch> Match(
        string language, IReadOnlyDictionary<string, MemberModel> before, IReadOnlyDictionary<string, MemberModel> after)
    {
        var matches = new Dictionary<string, MemberRenameMatch>(StringComparer.Ordinal);
        if (before.Count == 0 || after.Count == 0)
        {
            return matches;
        }

        var oldGroups = Groups(language, before, after);
        var newGroups = Groups(language, after, before);
        foreach (var group in oldGroups)
        {
            if (group.Value is { } old && newGroups.TryGetValue(group.Key, out var next) && next is not null
                && !string.Equals(old.Name, next.Name, StringComparison.Ordinal))
            {
                matches.Add(next.Key, new MemberRenameMatch(old, next));
            }
        }

        return matches;
    }

    static Dictionary<SignatureShape, MemberModel?> Groups(
        string language, IReadOnlyDictionary<string, MemberModel> side, IReadOnlyDictionary<string, MemberModel> other)
    {
        var groups = new Dictionary<SignatureShape, MemberModel?>();
        foreach (var (key, member) in side)
        {
            if (!other.ContainsKey(key) && SignatureShape.Create(language, member) is { } shape && !groups.TryAdd(shape, member))
            {
                groups[shape] = null;
            }
        }

        return groups;
    }
}

internal readonly record struct SignatureShape(string Kind, string Prefix, string Qualifier, string Arity, string Tail)
{
    internal static SignatureShape? Create(string language, MemberModel member)
    {
        var csharp = language == Languages.CSharp;
        var callable = member.Kind is "method" or "constructor";
        if (!callable && member.Kind is not ("field" or "property" or "event" or "enumerator" or "alias"))
        {
            return null;
        }

        var name = member.Name;
        var qualifier = csharp ? name[..(name.LastIndexOf('.') + 1)] : "";
        var identifier = name.AsSpan(qualifier.Length);
        if (!IsIdentifier(identifier) || !member.Key.StartsWith(name, StringComparison.Ordinal))
        {
            return null;
        }

        var signature = member.Signature;
        // The native producer truncates signatures at 4096 UTF-8 bytes, on a scalar boundary.
        if (!csharp && signature.Length >= 1364 && Encoding.UTF8.GetByteCount(signature) >= 4093)
        {
            return null;
        }

        var keyTail = member.Key.AsSpan(name.Length);
        var arity = "";
        if (csharp && callable && keyTail.StartsWith("<"))
        {
            var close = keyTail.IndexOf('>');
            if (close < 1 || keyTail[1..close].ContainsAnyExcept(','))
            {
                return null;
            }

            arity = keyTail[..(close + 1)].ToString();
            keyTail = keyTail[(close + 1)..];
        }

        ReadOnlySpan<char> parameters = [];
        if (callable)
        {
            var end = ParameterEnd(member.Key, member.Key.Length - keyTail.Length, csharp);
            if (end < 0)
            {
                return null;
            }

            parameters = member.Key.AsSpan(member.Key.Length - keyTail.Length, end - (member.Key.Length - keyTail.Length));
        }
        else if (!keyTail.IsEmpty && keyTail[0] != '#')
        {
            // Indexers and other non-name declarators do not have a renameable identifier.
            return null;
        }

        SignatureShape? found = null;
        var nesting = new Stack<char>();
        for (var index = 0; index < signature.Length; index++)
        {
            if (nesting.Count == 0)
            {
                if (!callable && signature[index] is '=' or '{')
                {
                    break;
                }

                if ((index == 0 || !IdentifierPart(signature[index - 1]))
                    && signature.AsSpan(index).StartsWith(name, StringComparison.Ordinal)
                    && (index + name.Length == signature.Length || !IdentifierPart(signature[index + name.Length])))
                {
                    // Use the written parameter list from the key to anchor the declarator
                    // without changing occurrences of the name in types, defaults or qualifiers.
                    var tail = signature.AsSpan(index + name.Length).TrimStart();
                    if (TryTail(tail, callable, csharp, member.Kind, arity, parameters, out var shapeTail))
                    {
                        var prefix = DeclarationPrefix(signature[..index].TrimEnd(), csharp);
                        if (prefix.Length != 0 || member.Kind is "constructor" or "enumerator")
                        {
                            if (found is not null)
                            {
                                return null;
                            }

                            found = new SignatureShape(member.Kind, prefix, qualifier, arity, shapeTail.ToString());
                        }
                    }
                }
            }

            if (!Step(signature, ref index, nesting, csharp))
            {
                return null;
            }
        }

        return nesting.Count == 0 ? found : null;
    }

    static bool TryTail(ReadOnlySpan<char> tail, bool callable, bool csharp, string kind, string arity,
        scoped ReadOnlySpan<char> parameters, out ReadOnlySpan<char> shape)
    {
        shape = tail;
        if (callable)
        {
            if (arity.Length > 0)
            {
                var close = tail.IndexOf('>');
                if (close < 2 || tail[0] != '<')
                {
                    return false;
                }

                var names = tail[1..close].ToString().Split(',');
                if (names.Length != arity.Length - 1 || names.Any(n => !IsIdentifier(n.AsSpan().Trim().TrimStart('@'))))
                {
                    return false;
                }

                shape = tail[(close + 1)..].TrimStart();
            }

            return shape.StartsWith(parameters, StringComparison.Ordinal) && (!csharp || shape.Length == parameters.Length);
        }

        if (tail.IsEmpty)
        {
            return true;
        }

        if (tail[0] == '=' && kind is "alias" or "enumerator")
        {
            return true;
        }

        if (!csharp && tail[0] is '=' or '{')
        {
            shape = [];
            return true;
        }

        return !csharp && tail[0] is '[' or ':';
    }

    static string DeclarationPrefix(string prefix, bool csharp)
    {
        if (csharp)
        {
            return prefix;
        }

        while (prefix.IndexOf(' ') is var space && space > 0
            && prefix[..space] is "static" or "mutable" or "inline" or "virtual" or "constexpr" or "consteval")
        {
            prefix = prefix[(space + 1)..].TrimStart();
        }

        return prefix;
    }

    static int ParameterEnd(string key, int start, bool csharp)
    {
        if (start >= key.Length || key[start] != '(')
        {
            return -1;
        }

        var nesting = new Stack<char>();
        for (var index = start; index < key.Length; index++)
        {
            if (!Step(key, ref index, nesting, csharp))
            {
                return -1;
            }

            if (nesting.Count == 0)
            {
                return index + 1;
            }
        }

        return -1;
    }

    static bool Step(string text, ref int index, Stack<char> nesting, bool csharp)
    {
        var token = text[index];
        if (token is '\'' or '"')
        {
            return QuotedEnd(text, ref index, token, csharp);
        }

        if (token == '/' && index + 1 < text.Length)
        {
            if (text[index + 1] == '/')
            {
                // A collapsed line comment has no recoverable terminator.
                return false;
            }

            if (text[index + 1] == '*')
            {
                var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    return false;
                }

                index = close + 1;
                return true;
            }
        }

        switch (token)
        {
            case '(':
                nesting.Push(')');
                break;
            case '[':
                nesting.Push(']');
                break;
            case '{':
                nesting.Push('}');
                break;
            case ')':
            case ']':
            case '}':
                return nesting.TryPop(out var close) && token == close;
        }

        return true;
    }

    static bool QuotedEnd(string text, ref int index, char quote, bool csharp)
    {
        var verbatim = csharp && quote == '"' && index > 0 && text[index - 1] == '@';
        if (!csharp && quote == '"' && index > 0 && text[index - 1] == 'R')
        {
            var opening = text.IndexOf('(', index + 1);
            if (opening < 0 || opening - index > 17)
            {
                return false;
            }

            var delimiter = ")" + text[(index + 1)..opening] + "\"";
            var close = text.IndexOf(delimiter, opening + 1, StringComparison.Ordinal);
            if (close < 0)
            {
                return false;
            }

            index = close + delimiter.Length - 1;
            return true;
        }

        while (++index < text.Length)
        {
            if (!verbatim && text[index] == '\\')
            {
                index++;
            }
            else if (text[index] == quote)
            {
                if (!verbatim || index + 1 == text.Length || text[index + 1] != quote)
                {
                    return true;
                }

                index++;
            }
        }

        return false;
    }

    static bool IsIdentifier(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty || !(char.IsLetter(value[0]) || value[0] == '_'))
        {
            return false;
        }

        foreach (var character in value[1..])
        {
            if (!IdentifierPart(character))
            {
                return false;
            }
        }

        return true;
    }

    static bool IdentifierPart(char value) => char.IsLetterOrDigit(value) || value is '_' or '$';
}
