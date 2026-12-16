using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.FileSystemGlobbing;
using Vdiff.Core.Extraction;
using Vdiff.Core.Git;
using Vdiff.Core.Model;

namespace Vdiff.Core.Diff;

internal sealed record PackageRule(string Kind, string Path);

internal static class PackagePinReader
{
    const string NugetCentral = "nuget-central";
    const string NugetProject = "nuget-project";
    const string NugetLegacy = "nuget-packages-config";
    const string ConanPython = "conan-python";
    const string ConanText = "conan-text";
    const string IncompleteMessage = "package pin inventory is incomplete or inconsistent";
    static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    internal static bool IsKnownKind(string? kind) =>
        kind is NugetCentral or NugetProject or NugetLegacy or ConanPython or ConanText;

    internal static IReadOnlyList<PackageDiff> Compare(
        IReadOnlyList<PackageRule> rules, TreeListing baseListing, ExportResult baseExport,
        TreeListing headListing, ExportResult headExport)
    {
        if (rules.Count == 0)
        {
            return [];
        }

        var selectors = rules.GroupBy(r => r.Kind, StringComparer.Ordinal).Select(group =>
        {
            var matcher = new Matcher(StringComparison.Ordinal);
            foreach (var path in group.Select(rule => rule.Path).Distinct(StringComparer.Ordinal))
            {
                matcher.AddInclude(path);
            }

            return (Kind: group.Key, Matcher: matcher);
        }).ToArray();

        var before = Inventory(baseListing, baseExport, selectors);
        var after = Inventory(headListing, headExport, selectors);
        var diff = new List<PackageDiff>();
        foreach (var (name, oldVersion) in before)
        {
            if (!after.TryGetValue(name, out var newVersion))
            {
                diff.Add(new PackageDiff(name, "removed", oldVersion, null));
            }
            else if (!string.Equals(oldVersion, newVersion, StringComparison.Ordinal))
            {
                diff.Add(new PackageDiff(name, "updated", oldVersion, newVersion));
            }
        }

        foreach (var (name, newVersion) in after)
        {
            if (!before.ContainsKey(name))
            {
                diff.Add(new PackageDiff(name, "added", null, newVersion));
            }
        }

        return diff.OrderBy(pin => pin.Name, StringComparer.Ordinal).ToArray();
    }

    static Dictionary<string, string> Inventory(TreeListing listing, ExportResult export, (string Kind, Matcher Matcher)[] selectors)
    {
        var pins = new Dictionary<string, string>(StringComparer.Ordinal);
        var remainingBytes = ExportLimits.Default.MaxTotalBytes;
        foreach (var entry in listing.Entries)
        {
            if (string.Equals(entry.Path[(entry.Path.LastIndexOf('/') + 1)..], "conan.lock", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? text = null;
            foreach (var (kind, matcher) in selectors)
            {
                if (!matcher.Match(entry.Path).HasMatches)
                {
                    continue;
                }

                text ??= Read(entry, export, ref remainingBytes);
                switch (kind)
                {
                    case NugetCentral or NugetProject or NugetLegacy:
                        ReadNuget(text, kind, pins);
                        break;
                    case ConanPython:
                        ReadPython(text, pins);
                        break;
                    case ConanText:
                        ReadConanText(text, pins);
                        break;
                    default:
                        throw Incomplete();
                }
            }
        }

        return pins;
    }

    static string Read(TreeEntry entry, ExportResult export, ref long remainingBytes)
    {
        if (!entry.PathIsUtf8 || PathRules.Check(entry.Path, OperatingSystem.IsWindows()) is not null ||
            entry.ObjectType != "blob" || entry.Mode is not ("100644" or "100755") ||
            !export.Written.TryGetValue(entry.Path, out var size) || entry.Size != size ||
            size < 0 || size > ExportLimits.Default.MaxFileBytes || size > remainingBytes)
        {
            throw Incomplete();
        }

        try
        {
            using var stream = File.OpenRead(Path.Combine(export.Root, entry.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (stream.Length != size)
            {
                throw Incomplete();
            }

            var bytes = new byte[(int)size];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1)
            {
                throw Incomplete();
            }

            remainingBytes -= size;
            var start = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
            var text = StrictUtf8.GetString(bytes, start, bytes.Length - start);
            return text.Contains('\0') ? throw Incomplete() : text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            throw Incomplete();
        }
    }

    static void ReadNuget(string text, string kind, Dictionary<string, string> pins)
    {
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = ExportLimits.Default.MaxFileBytes,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            });
            document = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            throw Incomplete();
        }

        var legacy = kind == NugetLegacy;
        var root = document.Root;
        if (root is null || root.Name.LocalName != (legacy ? "packages" : "Project"))
        {
            throw Incomplete();
        }

        var ns = root.Name.Namespace;
        var items = legacy
            ? root.Elements(ns + "package")
            : root.Elements(ns + "ItemGroup").SelectMany(g => g.Elements(ns + (kind == NugetProject ? "PackageReference" : "PackageVersion")));
        foreach (var item in items)
        {
            var name = item.Attribute(legacy ? "id" : "Include")?.Value.Trim();
            if (name is null || !IsPackageName(name))
            {
                continue;
            }

            void ReadVersion(string? value)
            {
                var version = value?.Trim();
                if (!string.IsNullOrEmpty(version) && !version.Contains("$(", StringComparison.Ordinal) &&
                    !version.Contains("@(", StringComparison.Ordinal) && !version.Contains("%(", StringComparison.Ordinal))
                {
                    AddPin(pins, name, version);
                }
            }

            ReadVersion(item.Attribute(legacy ? "version" : "Version")?.Value);
            if (kind == NugetProject)
            {
                foreach (var version in item.Elements(ns + "Version").Where(v => !v.HasElements))
                {
                    ReadVersion(VcxprojReader.OwnText(version));
                }
            }
        }
    }

    static void ReadConanText(string text, Dictionary<string, string> pins)
    {
        using var reader = new StringReader(text);
        var inRequires = false;
        while (reader.ReadLine() is { } line)
        {
            var value = line.AsSpan().Trim();
            if (value.IsEmpty || value[0] is '#' or ';')
            {
                continue;
            }

            if (value[0] == '[')
            {
                var end = value.IndexOf(']');
                if (end < 0 || !IsTextTrivia(value[(end + 1)..]))
                {
                    throw Incomplete();
                }

                inRequires = value[1..end].SequenceEqual("requires");
            }
            else if (inRequires)
            {
                if (value[0] is '\'' or '"')
                {
                    var end = value[1..].IndexOf(value[0]) + 1;
                    if (end == 0 || !IsTextTrivia(value[(end + 1)..]))
                    {
                        throw Incomplete();
                    }

                    value = value[1..end];
                }
                else
                {
                    for (var i = 1; i < value.Length; i++)
                    {
                        if (value[i] is '#' or ';' && char.IsWhiteSpace(value[i - 1]))
                        {
                            value = value[..i].TrimEnd();
                            break;
                        }
                    }
                }

                AddConanPin(pins, value);
            }
        }
    }

    static bool IsTextTrivia(ReadOnlySpan<char> tail)
    {
        tail = tail.TrimStart();
        return tail.IsEmpty || tail[0] is '#' or ';';
    }

    static void AddConanPin(Dictionary<string, string> pins, ReadOnlySpan<char> pin)
    {
        var separator = pin.IndexOf('/');
        if (separator <= 0 || !IsPackageName(pin[..separator]))
        {
            return;
        }

        var version = pin[(separator + 1)..];
        var revision = version.IndexOf('#');
        if (revision >= 0)
        {
            version = version[..revision];
        }

        if (!version.IsEmpty && version.SequenceEqual(version.Trim()) && version.IndexOfAny("{}$\t\r\n") < 0)
        {
            AddPin(pins, pin[..separator].ToString(), version.ToString());
        }
    }

    static bool IsPackageName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty)
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsLetterOrDigit(c) && c is not ('.' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    static void AddPin(Dictionary<string, string> pins, string name, string version)
    {
        if (!pins.TryAdd(name, version) && !string.Equals(pins[name], version, StringComparison.Ordinal))
        {
            throw Incomplete();
        }
    }

    static VdiffException Incomplete() => new(IncompleteMessage);

    static void ReadPython(string text, Dictionary<string, string> pins)
    {
        var lexer = new PythonLexer(text);
        var closers = new Stack<char>();
        var statementStart = true;
        char previous = '\0';
        while (lexer.Next() is { Kind: not '\0' } token)
        {
            if (statementStart && token.Kind == 'r')
            {
                ReadRequiresAssignment(lexer, pins);
            }
            else if (token.Kind == 's' && previous != '.')
            {
                var ahead = lexer;
                var insideGroup = closers.Count > 0;
                if (ahead.Next(insideGroup).Kind == '.' && ahead.Next(insideGroup).Kind == 'r' &&
                    ahead.Next(insideGroup).Kind == '(')
                {
                    var arg = ahead.NextNonLine();
                    if (arg.Kind == '"' && ahead.NextNonLine().Kind is ',' or ')')
                    {
                        AddConanPin(pins, lexer.Text(arg));
                    }
                }
            }

            switch (token.Kind)
            {
                case '(': closers.Push(')'); break;
                case '[': closers.Push(']'); break;
                case '{': closers.Push('}'); break;
                case ')' or ']' or '}':
                    if (!closers.TryPop(out var close) || close != token.Kind)
                    {
                        throw Incomplete();
                    }
                    break;
            }

            statementStart = closers.Count == 0 && token.Kind is '\n' or ';';
            if (token.Kind != '\n' || statementStart)
            {
                previous = token.Kind;
            }
        }

        if (closers.Count > 0)
        {
            throw Incomplete();
        }
    }

    static void ReadRequiresAssignment(PythonLexer lexer, Dictionary<string, string> pins)
    {
        if (lexer.Next().Kind != '=')
        {
            return;
        }

        var value = lexer.Next();
        var close = value.Kind switch { '(' => ')', '[' => ']', _ => '\0' };
        var grouped = close != '\0';
        if (!grouped && value.Kind != '"')
        {
            return;
        }

        var literals = new List<PythonToken>();
        var next = grouped ? lexer.NextNonLine() : value;
        while (next.Kind == '"')
        {
            literals.Add(next);
            next = lexer.Next(grouped);
            if (next.Kind != ',')
            {
                break;
            }

            next = lexer.Next(grouped);
        }

        if (grouped && next.Kind == close)
        {
            next = lexer.Next();
        }
        else if (grouped)
        {
            return;
        }

        if (next.Kind is '\n' or ';' or '\0')
        {
            foreach (var literal in literals)
            {
                AddConanPin(pins, lexer.Text(literal));
            }
        }

    }

    // The small lexical vocabulary keeps comments, identifiers and opaque strings from impersonating pin syntax.
    readonly record struct PythonToken(char Kind, int Start = 0, int Length = 0);

    struct PythonLexer(string source)
    {
        int cursor;

        internal readonly ReadOnlySpan<char> Text(PythonToken token) => source.AsSpan(token.Start, token.Length);

        internal PythonToken Next(bool acrossLines) => acrossLines ? NextNonLine() : Next();

        internal PythonToken NextNonLine()
        {
            PythonToken token;
            do
            {
                token = Next();
            }
            while (token.Kind == '\n');
            return token;
        }

        internal PythonToken Next()
        {
            while (cursor < source.Length)
            {
                var start = cursor;
                var c = source[cursor++];
                switch (c)
                {
                    case ' ' or '\t' or '\f':
                        continue;
                    case '#':
                        SkipComment();
                        continue;
                    case '\\' when Peek() is '\r' or '\n':
                        SkipNewline();
                        continue;
                    case '\r' or '\n':
                        if (c == '\r' && Peek() == '\n')
                        {
                            cursor++;
                        }
                        return new PythonToken('\n');
                    case '"' or '\'':
                        cursor--;
                        return ReadString(formatted: false, depth: 0);
                    case '.' or '=' or ',' or ':' or ';' or '(' or ')' or '[' or ']' or '{' or '}':
                        return new PythonToken(c);
                }

                if (!IsIdentifierPart(c))
                {
                    return new PythonToken('?');
                }

                var word = ReadWord(start);
                if (Peek() is '\'' or '"')
                {
                    ReadString(IsInterpolated(word), depth: 0);
                    return new PythonToken('?');
                }

                return new PythonToken(word.SequenceEqual("requires") ? 'r' : word.SequenceEqual("self") ? 's' : '?');
            }

            return new PythonToken('\0');
        }

        PythonToken ReadString(bool formatted, int depth)
        {
            if (depth > 64)
            {
                throw Incomplete();
            }

            var quote = source[cursor++];
            var triple = Peek() == quote && Peek(1) == quote;
            if (triple)
            {
                cursor += 2;
            }

            var start = cursor;
            var plain = !triple && !formatted;
            while (cursor < source.Length)
            {
                var c = source[cursor++];
                if (c == quote && (!triple || Peek() == quote && Peek(1) == quote))
                {
                    if (triple)
                    {
                        cursor += 2;
                    }
                    return plain ? new PythonToken('"', start, cursor - start - 1) : new PythonToken('?');
                }

                if (c == '\\' && cursor < source.Length)
                {
                    plain = false;
                    if (Peek() is '\r' or '\n')
                    {
                        SkipNewline();
                    }
                    else if (!formatted || Peek() is not ('{' or '}'))
                    {
                        cursor++;
                    }
                }
                else if (formatted && c == '{')
                {
                    if (Peek() == '{')
                    {
                        cursor++;
                    }
                    else
                    {
                        SkipInterpolation(depth + 1);
                    }
                }
                else if (!triple && c is '\r' or '\n')
                {
                    throw Incomplete();
                }
            }

            throw Incomplete();
        }

        void SkipInterpolation(int depth)
        {
            if (depth > 64)
            {
                throw Incomplete();
            }

            var nesting = 0;
            while (cursor < source.Length)
            {
                var start = cursor;
                var c = source[cursor++];
                switch (c)
                {
                    case '}' when nesting == 0:
                        return;
                    case ':' when nesting == 0:
                        SkipFormat(depth);
                        return;
                    case '(' or '[' or '{':
                        nesting++;
                        break;
                    case ')' or ']' or '}':
                        nesting--;
                        break;
                    case '#':
                        SkipComment();
                        break;
                    case '\'' or '"':
                        cursor--;
                        ReadString(formatted: false, depth);
                        break;
                    default:
                        if (IsIdentifierPart(c))
                        {
                            var word = ReadWord(start);
                            if (Peek() is '\'' or '"')
                            {
                                ReadString(IsInterpolated(word), depth + 1);
                            }
                        }
                        break;
                }
            }

            throw Incomplete();
        }

        void SkipFormat(int depth)
        {
            while (cursor < source.Length)
            {
                switch (source[cursor++])
                {
                    case '}': return;
                    case '{': SkipInterpolation(depth + 1); break;
                }
            }

            throw Incomplete();
        }

        void SkipComment()
        {
            while (cursor < source.Length && Peek() is not ('\r' or '\n'))
            {
                cursor++;
            }
        }

        void SkipNewline()
        {
            var c = source[cursor++];
            if (c == '\r' && Peek() == '\n')
            {
                cursor++;
            }
        }

        ReadOnlySpan<char> ReadWord(int start)
        {
            while (IsIdentifierPart(Peek()))
            {
                cursor++;
            }

            return source.AsSpan(start, cursor - start);
        }

        readonly char Peek(int offset = 0) => cursor + offset < source.Length ? source[cursor + offset] : '\0';

        static bool IsIdentifierPart(char c) => char.IsAsciiLetterOrDigit(c) || c == '_' || c >= 128;

        static bool IsInterpolated(ReadOnlySpan<char> word) =>
            word.Length is 1 or 2 && word.IndexOfAny("fFtT") >= 0;
    }
}
