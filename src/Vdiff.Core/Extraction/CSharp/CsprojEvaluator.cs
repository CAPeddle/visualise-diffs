using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// What the minimal project reader found for one <c>.csproj</c>. <paramref name="ProjectPath"/> and every entry
/// of <paramref name="CompileItems"/> are repository-relative with forward slashes. <paramref name="FallbackReason"/>
/// is set when the reader declined to evaluate the project; the compile items are then still the SDK's default
/// glob, so the project's types can be listed syntax-only, and <paramref name="TargetFramework"/> may be null.
/// <see cref="ImportedProps"/> holds the repository-relative path of the nearest <c>Directory.Build.props</c> the
/// project imports (none when no exported directory from the project's up to the tree root holds one).
/// </summary>
public sealed record CsprojResult(
    string ProjectPath,
    string? TargetFramework,
    IReadOnlyList<string> CompileItems,
    IReadOnlyList<string> Defines,
    string? FallbackReason)
{
    /// <summary>The synthesised global usings (<c>System</c>, <c>System.Linq</c> and so on) of an SDK project, none for a project that gets none.</summary>
    public IReadOnlyList<string> GlobalUsings { get; init; } = [];

    /// <summary>The <c>LangVersion</c> the project sets, as written; null for the compiler's default.</summary>
    public string? LangVersion { get; init; }

    /// <summary>The <c>Nullable</c> value the project sets, as written; null when unset.</summary>
    public string? Nullable { get; init; }

    /// <summary>The nearest <c>Directory.Build.props</c> the project imports, repository-relative; empty when there is none.</summary>
    public IReadOnlyList<string> ImportedProps { get; init; } = [];
}

/// <summary>
/// The paths of one exported tree, indexed once so evaluating many projects does not rescan the tree: the exact
/// spellings, a case-insensitive lookup (MSBuild on Windows and macOS compares paths without case) and the
/// <c>.cs</c> files in ordinal order. Every path the evaluator resolves is looked up here, never on disk, so a
/// path that is not in the export cannot be read.
/// </summary>
internal sealed class PathIndex
{
    readonly Dictionary<string, string> _byAnyCase = new(StringComparer.OrdinalIgnoreCase);

    public PathIndex(IReadOnlyCollection<string> paths)
    {
        foreach (var path in paths)
        {
            _byAnyCase.TryAdd(path, path);
        }

        CSharpFiles = [.. paths.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)];
    }

    /// <summary>The <c>.cs</c> paths of the tree in ordinal order.</summary>
    public IReadOnlyList<string> CSharpFiles { get; }

    /// <summary>The exported spelling of <paramref name="path"/>, compared without case; false when the tree does not hold it.</summary>
    public bool TryFind(string path, out string actual) => _byAnyCase.TryGetValue(path, out actual!);
}

/// <summary>
/// A minimal reader for SDK-style project files (D-06, research Pattern 6). The file is read as XML data only:
/// DTD processing is prohibited and there is no resolver, so nothing in it is executed, expanded or fetched (T-04-17).
/// It handles <c>Project Sdk="Microsoft.NET.Sdk"</c> with one literal <c>TargetFramework</c> of the form
/// <c>netN.M</c> and the SDK's default compile items; anything else gets a fallback reason instead of a guess.
/// </summary>
public static class CsprojEvaluator
{
    /// <summary>The most bytes of a project file the reader accepts (T-04-18).</summary>
    public const long MaxProjectBytes = 1024 * 1024;

    /// <summary>The most projects of one side the extractor evaluates (T-04-23); later ones, in path order, are not read.</summary>
    public const int MaxProjects = 512;

    /// <summary>The most compile items one project may hold (T-04-23); a project over it is reported <c>project-too-large</c>.</summary>
    public const int MaxCompileItems = 20_000;

    /// <summary>The most glob items (an <c>Include</c> with a wildcard) one project may hold (T-04-23).</summary>
    public const int MaxGlobItems = 64;

    const string SupportedSdk = "Microsoft.NET.Sdk";

    const string PropsFileName = "Directory.Build.props";

    // The project properties this reader would have to evaluate to give the right compile items or defines;
    // a project that sets one is declined until 04-10 completes the subset.
    static readonly HashSet<string> UnsupportedProperties = new(StringComparer.Ordinal)
    {
        "TargetFrameworks",
        "DefineConstants",
        "EnableDefaultItems",
        "EnableDefaultCompileItems",
    };

    static readonly Regex FrameworkPattern = new(@"^net(?<major>\d+)\.(?<minor>\d+)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    /// <summary>The symbols every Debug build defines.</summary>
    static readonly string[] ConfigurationDefines = ["DEBUG", "TRACE"];

    /// <summary>The lowest .NET (5.0 and later) version whose symbols are generated, and the .NET Core versions below it.</summary>
    static readonly string[] CoreVersions = ["1_0", "1_1", "2_0", "2_1", "2_2", "3_0", "3_1"];

    /// <param name="treeRoot">The exported tree the project is read from.</param>
    /// <param name="projectPath">The repository-relative path of the <c>.csproj</c>.</param>
    /// <param name="exportedPaths">Every path of the exported tree; the compile items are the <c>.cs</c> files among them under the project directory.</param>
    public static CsprojResult Evaluate(string treeRoot, string projectPath, IReadOnlyCollection<string> exportedPaths) =>
        Evaluate(treeRoot, projectPath, new PathIndex(exportedPaths));

    /// <summary>The same evaluation over an index built once for the whole tree.</summary>
    internal static CsprojResult Evaluate(string treeRoot, string projectPath, PathIndex index)
    {
        var compileItems = DefaultCompileItems(projectPath, index);
        var read = Read(treeRoot, projectPath, index);
        var items = compileItems.Concat(read.ExplicitItems).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        return new CsprojResult(
            projectPath,
            read.Framework,
            items,
            read.Framework is null ? ConfigurationDefines : Defines(read.Framework),
            read.Reason)
        {
            ImportedProps = NearestProps(projectPath, index),
        };
    }

    /// <summary>
    /// The nearest <c>Directory.Build.props</c> from the project's directory up to the tree root, the way MSBuild
    /// walks, looked up in the exported paths only: nothing above the root exists for the evaluator.
    /// </summary>
    static List<string> NearestProps(string projectPath, PathIndex index)
    {
        var directory = DirectoryOf(projectPath);
        while (true)
        {
            if (index.TryFind(directory + PropsFileName, out var props))
            {
                return [props];
            }

            if (directory.Length == 0)
            {
                return [];
            }

            var cut = directory.LastIndexOf('/', directory.Length - 2);
            directory = cut < 0 ? "" : directory[..(cut + 1)];
        }
    }

    /// <summary>The project's directory with a trailing slash, or the empty string for the tree root.</summary>
    static string DirectoryOf(string projectPath)
    {
        var slash = projectPath.LastIndexOf('/');
        return slash < 0 ? "" : projectPath[..(slash + 1)];
    }

    /// <summary>
    /// <paramref name="relative"/> resolved against <paramref name="directory"/> (repository-relative, trailing
    /// slash) with <c>\</c> read as <c>/</c> and <c>.</c> and <c>..</c> collapsed; null when it is absolute or
    /// climbs above the tree root, so every path the evaluator keeps lies inside the exported tree.
    /// </summary>
    static string? Confine(string directory, string relative)
    {
        var path = relative.Replace('\\', '/');
        if (path.StartsWith('/') || (path.Length > 1 && path[1] == ':'))
        {
            return null;
        }

        var segments = new List<string>();
        foreach (var segment in (directory + path).Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return string.Join('/', segments);
    }

    /// <summary>
    /// The SDK's default <c>Compile</c> items: every <c>.cs</c> file under the project directory except below
    /// <c>bin/</c> or <c>obj/</c> directly under it and inside a dot folder, ordinal-sorted.
    /// </summary>
    static List<string> DefaultCompileItems(string projectPath, PathIndex index)
    {
        var directory = DirectoryOf(projectPath);
        var items = new List<string>();
        foreach (var path in index.CSharpFiles)
        {
            if (!path.StartsWith(directory, StringComparison.Ordinal))
            {
                continue;
            }

            var relative = path[directory.Length..];
            if (relative.StartsWith("bin/", StringComparison.Ordinal)
                || relative.StartsWith("obj/", StringComparison.Ordinal)
                || relative.Split('/')[..^1].Any(segment => segment.StartsWith('.')))
            {
                continue;
            }

            items.Add(path);
        }

        items.Sort(StringComparer.Ordinal);
        return items;
    }

    /// <summary>What reading a project file gave: the framework, the reason it was declined (or null), and the literal <c>Compile Include</c> items.</summary>
    sealed record ReadResult(string? Framework, string? Reason, IReadOnlyList<string> ExplicitItems)
    {
        public static ReadResult Declined(string reason) => new(null, reason, []);
    }

    /// <summary>The target framework the project names, the explicit compile items and, when the reader declines the project, why.</summary>
    static ReadResult Read(string treeRoot, string projectPath, PathIndex index)
    {
        var full = Path.Combine(treeRoot, projectPath.Replace('/', Path.DirectorySeparatorChar));
        XDocument document;
        try
        {
            if (new FileInfo(full).Length > MaxProjectBytes)
            {
                return ReadResult.Declined(CSharpExtractor.ReasonUnsupportedProject);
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
            return ReadResult.Declined(CSharpExtractor.ReasonUnsupportedProject);
        }

        var root = document.Root;
        if (root is null || root.Name.NamespaceName.Length > 0 || root.Name.LocalName != "Project")
        {
            return ReadResult.Declined(CSharpExtractor.ReasonUnsupportedProject);
        }

        var sdk = root.Attribute("Sdk")?.Value;
        if (sdk is null)
        {
            return ReadResult.Declined(CSharpExtractor.ReasonUnsupportedProject);
        }

        if (!string.Equals(sdk, SupportedSdk, StringComparison.Ordinal))
        {
            return ReadResult.Declined(CSharpExtractor.ReasonUnsupportedSdk);
        }

        var directory = DirectoryOf(projectPath);
        var explicitItems = new List<string>();
        string? framework = null;
        string? reason = null;
        foreach (var element in root.Descendants())
        {
            if (element.Attribute("Condition") is not null)
            {
                reason ??= CSharpExtractor.ReasonUnsupportedProject;
            }
        }

        foreach (var child in root.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "PropertyGroup":
                    foreach (var property in child.Elements())
                    {
                        var name = property.Name.LocalName;
                        if (UnsupportedProperties.Contains(name) || property.Value.Contains("$(", StringComparison.Ordinal))
                        {
                            reason ??= CSharpExtractor.ReasonUnsupportedProject;
                        }
                        else if (name == "TargetFramework")
                        {
                            framework = property.Value.Trim();
                        }
                    }

                    break;
                case "ItemGroup":
                    // Other items (package and project references and so on) do not change the compile set.
                    foreach (var item in child.Elements().Where(i => i.Name.LocalName == "Compile"))
                    {
                        reason ??= ReadCompileItem(item, directory, index, explicitItems);
                    }

                    break;
                default:
                    // Import, Target, UsingTask and anything else this reader does not evaluate.
                    reason ??= CSharpExtractor.ReasonUnsupportedProject;
                    break;
            }
        }

        if (framework is null || !FrameworkPattern.IsMatch(framework) || Version(framework).Major < 5)
        {
            return new ReadResult(null, reason ?? CSharpExtractor.ReasonUnsupportedProject, explicitItems);
        }

        return new ReadResult(framework, reason, explicitItems);
    }

    /// <summary>
    /// One literal <c>Compile Include</c>: each <c>;</c>-separated path is resolved against the project directory,
    /// confined to the tree and kept when the export holds it. Anything else on the item (a wildcard, a property,
    /// <c>Remove</c>, <c>Update</c>, <c>Exclude</c>, metadata references) or a path that leaves the tree is the
    /// <c>unsupported-item</c> reason, and the offending path is dropped.
    /// </summary>
    static string? ReadCompileItem(XElement item, string directory, PathIndex index, List<string> items)
    {
        var include = item.Attribute("Include")?.Value;
        if (include is null || item.Attributes().Any(a => a.Name.LocalName != "Include"))
        {
            return CSharpExtractor.ReasonUnsupportedItem;
        }

        string? reason = null;
        foreach (var entry in include.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (entry.IndexOfAny(['*', '?', '$', '%', '@']) >= 0)
            {
                reason ??= CSharpExtractor.ReasonUnsupportedItem;
                continue;
            }

            var path = Confine(directory, entry);
            if (path is null)
            {
                reason ??= CSharpExtractor.ReasonUnsupportedItem;
            }
            else if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && index.TryFind(path, out var actual))
            {
                items.Add(actual);
            }
        }

        return reason;
    }

    static (int Major, int Minor) Version(string framework)
    {
        var match = FrameworkPattern.Match(framework);
        return (
            int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["minor"].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The preprocessor symbols of a Debug build for <c>netN.M</c> (N at least 5): <c>DEBUG</c>, <c>TRACE</c>,
    /// <c>NET</c>, <c>NETN_M</c>, every <c>_OR_GREATER</c> symbol up to it, and the .NET Core family.
    /// </summary>
    static List<string> Defines(string framework)
    {
        var (major, minor) = Version(framework);
        var defines = new List<string>(ConfigurationDefines) { "NET", $"NET{major}_{minor}" };
        for (var m = 5; m <= major; m++)
        {
            for (var n = 0; n <= (m == major ? minor : 0); n++)
            {
                defines.Add($"NET{m}_{n}_OR_GREATER");
            }
        }

        defines.Add("NETCOREAPP");
        defines.AddRange(CoreVersions.Select(v => $"NETCOREAPP{v}_OR_GREATER"));
        return defines;
    }

    /// <summary>The symbols used to parse a file no project owns: a Debug build and nothing else.</summary>
    public static IReadOnlyList<string> NoProjectDefines => ConfigurationDefines;
}
