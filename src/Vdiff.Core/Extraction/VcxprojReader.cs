using System.Xml;
using System.Xml.Linq;

namespace Vdiff.Core.Extraction;

/// <summary>
/// The C++/CLI candidate files of one side: <see cref="Paths"/> are exported paths (with <c>/</c>) to send to
/// the sidecar with <c>clr</c>; <see cref="SkippedItems"/> counts the project items and project files that could
/// not be resolved (outside the tree, a property or a wildcard item, an unreadable project).
/// </summary>
public sealed record CandidateSet(IReadOnlySet<string> Paths, int SkippedItems);

/// <summary>
/// Reads which files a Visual C++ project builds as C++/CLI (D-10, research A15 and Pattern 4). A file is a
/// candidate when a <c>.vcxproj</c> of the same exported tree lists it as <c>ClInclude</c> or <c>ClCompile</c> and
/// the project sets <c>CLRSupport</c> to <c>true</c> or <c>NetCore</c> in any property group, or the item itself sets
/// <c>CompileAsManaged</c> to <c>true</c>. <c>Pure</c>, <c>Safe</c>, <c>OldSyntax</c> and <c>false</c> are not candidates.
/// The project files are repository content and may be hostile (T-04-21): each is capped at
/// <see cref="MaxProjectBytes"/>, parsed with DTD processing prohibited and no resolver, never expanded (a <c>$(...)</c>
/// item is skipped), and an item is kept only when it resolves to a path of the exported tree.
/// </summary>
public static class VcxprojReader
{
    /// <summary>The largest project file read; a larger one is skipped and counted.</summary>
    public const long MaxProjectBytes = 1024 * 1024;

    const string ProjectExtension = ".vcxproj";

    /// <param name="treeRoot">The directory one side was exported into.</param>
    /// <param name="exportedPaths">Every path the export wrote, relative to <paramref name="treeRoot"/> with <c>/</c> separators.</param>
    public static CandidateSet ReadCandidates(string treeRoot, IReadOnlyCollection<string> exportedPaths)
    {
        var exported = exportedPaths as ISet<string> ?? new HashSet<string>(exportedPaths, StringComparer.Ordinal);
        var candidates = new HashSet<string>(StringComparer.Ordinal);
        var skipped = 0;

        // Ordinal order, so the count never depends on enumeration order.
        foreach (var project in exportedPaths
                     .Where(p => p.EndsWith(ProjectExtension, StringComparison.OrdinalIgnoreCase))
                     .Order(StringComparer.Ordinal))
        {
            skipped += ReadProject(treeRoot, project, exported, candidates);
        }

        return new CandidateSet(candidates, skipped);
    }

    /// <summary>Adds one project's candidates and returns how many of its items (or the project itself) were skipped.</summary>
    static int ReadProject(string treeRoot, string project, ISet<string> exported, HashSet<string> candidates)
    {
        XDocument document;
        try
        {
            var full = Path.Combine(treeRoot, project.Replace('/', Path.DirectorySeparatorChar));
            if (new FileInfo(full).Length > MaxProjectBytes)
            {
                return 1;
            }

            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxProjectBytes,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            };
            using var stream = File.OpenRead(full);
            using var reader = XmlReader.Create(stream, settings);
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
        {
            return 1;
        }

        var projectDirectory = project.Contains('/') ? project[..project.LastIndexOf('/')] : "";
        var isClr = document.Descendants()
            .Where(e => e.Name.LocalName == "PropertyGroup")
            .SelectMany(g => g.Elements())
            .Any(e => e.Name.LocalName == "CLRSupport" && IsClrSupport(OwnText(e)));

        var skipped = 0;
        foreach (var item in document.Descendants().Where(e => e.Name.LocalName is "ClInclude" or "ClCompile"))
        {
            var include = item.Attribute("Include")?.Value;
            if (include is null)
            {
                continue;
            }

            var managed = isClr || item.Elements().Any(e => e.Name.LocalName == "CompileAsManaged"
                && string.Equals(OwnText(e).Trim(), "true", StringComparison.OrdinalIgnoreCase));
            foreach (var entry in include.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var resolved = Resolve(projectDirectory, entry);
                if (resolved is null)
                {
                    skipped++;
                }
                else if (managed && exported.Contains(resolved))
                {
                    candidates.Add(resolved);
                }
            }
        }

        return skipped;
    }

    /// <summary>
    /// The text directly inside an element. <see cref="XElement.Value"/> concatenates the text of every descendant by
    /// recursion, so a project of deeply nested elements (well under the size cap) would overflow the stack; an
    /// element that holds child elements is not a plain value in any case.
    /// </summary>
    internal static string OwnText(XElement element) => string.Concat(element.Nodes().OfType<XText>().Select(t => t.Value));

    static bool IsClrSupport(string value)
    {
        var text = value.Trim();
        return string.Equals(text, "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "NetCore", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The tree-relative path of a project item, or null when the item cannot be used: it holds a property
    /// reference or a wildcard, is rooted or names a drive, or climbs out of the tree. Properties are never expanded.
    /// </summary>
    static string? Resolve(string projectDirectory, string item)
    {
        if (item.Contains("$(", StringComparison.Ordinal) || item.Contains('*') || item.Contains('?')
            || item.Contains(':') || item.StartsWith('\\') || item.StartsWith('/'))
        {
            return null;
        }

        var segments = new List<string>();
        foreach (var part in (projectDirectory + "/" + item.Replace('\\', '/')).Split('/'))
        {
            switch (part)
            {
                case "" or ".":
                    break;
                case "..":
                    if (segments.Count == 0)
                    {
                        return null;
                    }

                    segments.RemoveAt(segments.Count - 1);
                    break;
                default:
                    segments.Add(part);
                    break;
            }
        }

        return segments.Count == 0 ? null : string.Join('/', segments);
    }
}
