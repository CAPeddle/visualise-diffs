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
/// </summary>
public sealed record CsprojResult(
    string ProjectPath,
    string? TargetFramework,
    IReadOnlyList<string> CompileItems,
    IReadOnlyList<string> Defines,
    string? FallbackReason);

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

    const string SupportedSdk = "Microsoft.NET.Sdk";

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
    public static CsprojResult Evaluate(string treeRoot, string projectPath, IReadOnlyCollection<string> exportedPaths)
    {
        var compileItems = DefaultCompileItems(projectPath, exportedPaths);
        var (framework, reason) = Read(treeRoot, projectPath);
        return new CsprojResult(
            projectPath,
            framework,
            compileItems,
            framework is null ? ConfigurationDefines : Defines(framework),
            reason);
    }

    /// <summary>
    /// The SDK's default <c>Compile</c> items: every <c>.cs</c> file under the project directory except below
    /// <c>bin/</c> or <c>obj/</c> directly under it and inside a dot folder, ordinal-sorted.
    /// </summary>
    static List<string> DefaultCompileItems(string projectPath, IReadOnlyCollection<string> exportedPaths)
    {
        var slash = projectPath.LastIndexOf('/');
        var directory = slash < 0 ? "" : projectPath[..(slash + 1)];
        var items = new List<string>();
        foreach (var path in exportedPaths)
        {
            if (!path.StartsWith(directory, StringComparison.Ordinal)
                || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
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

    /// <summary>The target framework the project names and, when the reader declines the project, why.</summary>
    static (string? Framework, string? Reason) Read(string treeRoot, string projectPath)
    {
        var full = Path.Combine(treeRoot, projectPath.Replace('/', Path.DirectorySeparatorChar));
        XDocument document;
        try
        {
            if (new FileInfo(full).Length > MaxProjectBytes)
            {
                return (null, CSharpExtractor.ReasonUnsupportedProject);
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
            return (null, CSharpExtractor.ReasonUnsupportedProject);
        }

        var root = document.Root;
        if (root is null || root.Name.NamespaceName.Length > 0 || root.Name.LocalName != "Project")
        {
            return (null, CSharpExtractor.ReasonUnsupportedProject);
        }

        var sdk = root.Attribute("Sdk")?.Value;
        if (sdk is null)
        {
            return (null, CSharpExtractor.ReasonUnsupportedProject);
        }

        if (!string.Equals(sdk, SupportedSdk, StringComparison.Ordinal))
        {
            return (null, CSharpExtractor.ReasonUnsupportedSdk);
        }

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
                    if (child.Elements().Any(item => item.Name.LocalName == "Compile"))
                    {
                        reason ??= CSharpExtractor.ReasonUnsupportedProject;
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
            return (null, reason ?? CSharpExtractor.ReasonUnsupportedProject);
        }

        return (framework, reason);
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
