using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.FileSystemGlobbing;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// What the minimal project reader found for one <c>.csproj</c>. <paramref name="ProjectPath"/> and every entry
/// of <paramref name="CompileItems"/> are repository-relative with forward slashes. <paramref name="FallbackReason"/>
/// is set when the evaluator met something outside the D-06 subset; the compile items are then what it could
/// evaluate (the SDK's default glob at least), so the project's types can be listed syntax-only, and
/// <paramref name="TargetFramework"/> may be null.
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
    readonly HashSet<string> _directories = new(StringComparer.OrdinalIgnoreCase);

    public PathIndex(IReadOnlyCollection<string> paths)
    {
        foreach (var path in paths)
        {
            _byAnyCase.TryAdd(path, path);
            for (var slash = path.IndexOf('/', StringComparison.Ordinal); slash >= 0; slash = path.IndexOf('/', slash + 1))
            {
                _directories.Add(path[..slash]);
            }
        }

        CSharpFiles = [.. paths.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)];
    }

    /// <summary>The <c>.cs</c> paths of the tree in ordinal order.</summary>
    public IReadOnlyList<string> CSharpFiles { get; }

    /// <summary>The exported spelling of <paramref name="path"/>, compared without case; false when the tree does not hold it.</summary>
    public bool TryFind(string path, out string actual) => _byAnyCase.TryGetValue(path, out actual!);

    /// <summary>Whether some exported path lies under the folder <paramref name="path"/> (compared without case).</summary>
    public bool HasDirectory(string path) => _directories.Contains(path);
}

/// <summary>
/// An evaluator for the D-06 subset of project files (research Pattern 6), with no MSBuild: the project and the nearest
/// <c>Directory.Build.props</c> are read as XML data only (DTD processing prohibited, no resolver, 1 MiB cap), so nothing
/// in them is executed, expanded or fetched (T-04-17, T-04-24). Properties are evaluated in document order, the
/// props file's before the project's, then items in the same order over the final properties, for
/// <c>Configuration=Debug</c> and <c>Platform=AnyCPU</c>. It handles <c>PropertyGroup</c> and <c>ItemGroup</c> with
/// <c>Compile</c> (<c>Include</c>, <c>Exclude</c>, <c>Remove</c>, <c>Update</c>) and <c>Using</c> items, the SDK's default
/// compile items, conditions made of <c>==</c>, <c>!=</c>, <c>And</c>, <c>Or</c>, <c>!</c>, parentheses and
/// <c>Exists()</c>, and <c>$(Property)</c> expansion over the properties it knows. Anything else (an <c>Import</c>, a
/// <c>Target</c>, a property function, an item or metadata reference, an unknown property in a condition or a path, an SDK
/// other than <c>Microsoft.NET.Sdk</c>) gives a fallback reason and is never guessed at: <c>unsupported-sdk</c>,
/// <c>unsupported-import</c>, <c>unsupported-target</c>, <c>unsupported-condition</c>, <c>unsupported-property</c>,
/// <c>unsupported-item</c> or <c>project-too-large</c> (the spellings are constants of <see cref="CSharpExtractor"/>),
/// the first one met in evaluation order. Every path is resolved against
/// the list of exported paths and confined to the tree, so a file outside the export is never read.
/// </summary>
public static class CsprojEvaluator
{
    /// <summary>The most bytes of a project or props file the reader accepts (T-04-18).</summary>
    public const long MaxProjectBytes = 1024 * 1024;

    /// <summary>The most projects of one side the extractor evaluates (T-04-23); later ones, in path order, are not read.</summary>
    public const int MaxProjects = 512;

    /// <summary>The most compile items one project may hold (T-04-23); a project over it is reported <c>project-too-large</c> and keeps the first of them.</summary>
    public const int MaxCompileItems = 20_000;

    /// <summary>The most glob items (an <c>Include</c> with a wildcard) one project may hold (T-04-23).</summary>
    public const int MaxGlobItems = 64;

    /// <summary>The deepest nesting of <c>!</c> and parentheses a condition may have (T-04-18); a deeper one is outside the subset and reads as <c>unsupported-condition</c>, never a stack overflow.</summary>
    public const int MaxConditionNesting = 64;

    /// <summary>The most characters <c>$(Name)</c> expansion may substitute over one project's evaluation (T-04-23); a substitution past it reads as a property that cannot be evaluated.</summary>
    public const int MaxExpandedChars = 1024 * 1024;

    /// <summary>The symbols every Debug build defines.</summary>
    static readonly string[] ConfigurationDefines = ["DEBUG", "TRACE"];

    /// <summary>The symbols used to parse a file no project owns: a Debug build and nothing else.</summary>
    public static IReadOnlyList<string> NoProjectDefines => ConfigurationDefines;

    /// <param name="treeRoot">The exported tree the project is read from.</param>
    /// <param name="projectPath">The repository-relative path of the <c>.csproj</c>.</param>
    /// <param name="exportedPaths">Every path of the exported tree; compile items, imports and <c>Exists()</c> are resolved against this list.</param>
    public static CsprojResult Evaluate(string treeRoot, string projectPath, IReadOnlyCollection<string> exportedPaths) =>
        Evaluate(treeRoot, projectPath, new PathIndex(exportedPaths));

    /// <summary>The same evaluation over an index built once for the whole tree.</summary>
    internal static CsprojResult Evaluate(string treeRoot, string projectPath, PathIndex index) =>
        new ProjectEvaluation(treeRoot, projectPath, index).Run();

    /// <summary>The project's directory with a trailing slash, or the empty string for the tree root.</summary>
    static string DirectoryOf(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? "" : path[..(slash + 1)];
    }

    /// <summary>
    /// The preprocessor symbols the SDK generates for a target framework moniker: <c>NET</c> and its version series for
    /// <c>netN.M</c> (N at least 5) with the .NET Core family, <c>NETCOREAPP</c> and its series, <c>NETSTANDARD</c> and
    /// its series, or <c>NETFRAMEWORK</c> and its series for <c>net48</c> and the like. A platform suffix adds the
    /// platform's name. A moniker of another shape, including one with more than two digits in a version part, gives none.
    /// </summary>
    static List<string> FrameworkDefines(string framework)
    {
        var defines = new List<string>();
        var moniker = framework.ToLowerInvariant();
        var dash = moniker.IndexOf('-', StringComparison.Ordinal);
        string? platform = null;
        if (dash >= 0)
        {
            platform = new string([.. moniker[(dash + 1)..].TakeWhile(char.IsLetter)]);
            moniker = moniker[..dash];
        }

        var dotted = DottedMoniker.Match(moniker);
        if (dotted.Success)
        {
            var family = dotted.Groups["family"].Value;
            var major = int.Parse(dotted.Groups["major"].Value, CultureInfo.InvariantCulture);
            var minor = int.Parse(dotted.Groups["minor"].Value, CultureInfo.InvariantCulture);
            if (family == "net" && major >= 5)
            {
                defines.Add("NET");
                defines.Add($"NET{major}_{minor}");
                for (var m = 5; m <= major; m++)
                {
                    for (var n = 0; n <= (m == major ? minor : 0); n++)
                    {
                        defines.Add($"NET{m}_{n}_OR_GREATER");
                    }
                }

                defines.Add("NETCOREAPP");
                defines.AddRange(CoreVersions.Select(v => $"NETCOREAPP{v}_OR_GREATER"));
            }
            else if (family == "netcoreapp")
            {
                defines.Add("NETCOREAPP");
                defines.Add($"NETCOREAPP{major}_{minor}");
                defines.AddRange(CoreVersions.Where(v => VersionAtMost(v, major, minor)).Select(v => $"NETCOREAPP{v}_OR_GREATER"));
            }
            else if (family == "netstandard")
            {
                defines.Add("NETSTANDARD");
                defines.Add($"NETSTANDARD{major}_{minor}");
                defines.AddRange(StandardVersions.Where(v => VersionAtMost(v, major, minor)).Select(v => $"NETSTANDARD{v}_OR_GREATER"));
            }
        }
        else if (FrameworkMoniker.Match(moniker) is { Success: true } classic)
        {
            var digits = classic.Groups["digits"].Value;
            defines.Add("NETFRAMEWORK");
            defines.Add("NET" + digits);
            var at = Array.IndexOf(FrameworkVersions, digits);
            defines.AddRange(at < 0
                ? [$"NET{digits}_OR_GREATER"]
                : FrameworkVersions.Take(at + 1).Select(v => $"NET{v}_OR_GREATER"));
        }

        if (!string.IsNullOrEmpty(platform))
        {
            defines.Add(platform.ToUpperInvariant());
        }

        return defines;
    }

    static bool VersionAtMost(string underscored, int major, int minor)
    {
        var parts = underscored.Split('_');
        var m = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var n = int.Parse(parts[1], CultureInfo.InvariantCulture);
        return m < major || (m == major && n <= minor);
    }

    static readonly Regex DottedMoniker = new(@"^(?<family>netcoreapp|netstandard|net)(?<major>[0-9]{1,2})\.(?<minor>[0-9]{1,2})$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    static readonly Regex FrameworkMoniker = new(@"^net(?<digits>\d{2,3})$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    /// <summary>The .NET Core versions below 5.0 whose <c>_OR_GREATER</c> symbols the SDK generates.</summary>
    static readonly string[] CoreVersions = ["1_0", "1_1", "2_0", "2_1", "2_2", "3_0", "3_1"];

    static readonly string[] StandardVersions = ["1_0", "1_1", "1_2", "1_3", "1_4", "1_5", "1_6", "2_0", "2_1"];

    /// <summary>The .NET Framework versions, oldest first, as the digits of their symbols.</summary>
    static readonly string[] FrameworkVersions = ["20", "35", "40", "45", "451", "452", "46", "461", "462", "47", "471", "472", "48", "481"];

    static readonly Regex DottedName = new(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$", RegexOptions.CultureInvariant);

    static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

    /// <summary>One evaluation of one project file; a fresh instance per project.</summary>
    sealed class ProjectEvaluation
    {
        const string MsbuildNamespace = "http://schemas.microsoft.com/developer/msbuild/2003";

        // MSBuild's own directory properties are absolute paths. Here they are paths under this virtual root, so a
        // property that holds one resolves back into the tree and a path that is absolute for any other reason does not.
        const string VirtualRoot = "/vdiff-tree/";

        const string SupportedSdk = "Microsoft.NET.Sdk";

        const string PropsFileName = "Directory.Build.props";

        /// <summary>Properties that are empty when never set, because the SDK or this evaluator reads them: reading one is never a guess.</summary>
        static readonly string[] EmptyByDefault =
        [
            "DefineConstants", "ImplicitUsings", "Nullable", "LangVersion", "TargetFramework", "TargetFrameworks",
            "TargetFrameworkVersion", "EnableDefaultItems", "EnableDefaultCompileItems", "DefaultItemExcludes",
        ];

        static readonly string[] ImplicitUsings =
            ["System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks"];

        readonly string _treeRoot;
        readonly string _projectPath;
        readonly string _directory;
        readonly PathIndex _index;

        // A null value is a property whose value could not be evaluated; reading it gives a reason, never an empty string.
        readonly Dictionary<string, string?> _properties = new(StringComparer.OrdinalIgnoreCase);

        readonly List<string> _compile = [];
        readonly HashSet<string> _compileSet = new(StringComparer.Ordinal);
        readonly List<(string Include, string Directive)> _usings = [];
        string? _reason;
        string? _pinnedFramework;
        bool _sdk;
        int _globs;
        int _expanded;

        public ProjectEvaluation(string treeRoot, string projectPath, PathIndex index)
        {
            _treeRoot = treeRoot;
            _projectPath = projectPath;
            _directory = DirectoryOf(projectPath);
            _index = index;
        }

        void Fail(string reason) => _reason ??= reason;

        public CsprojResult Run()
        {
            var imported = NearestProps();
            var project = Load(_projectPath, CSharpExtractor.ReasonUnsupportedProject);
            if (project is not null && !IsProject(project))
            {
                Fail(CSharpExtractor.ReasonUnsupportedProject);
                project = null;
            }

            if (project is null)
            {
                return Declined(imported);
            }

            var sdk = project.Attribute("Sdk")?.Value;
            if (sdk is not null && !string.Equals(sdk, SupportedSdk, StringComparison.Ordinal))
            {
                Fail(CSharpExtractor.ReasonUnsupportedSdk);
                return Declined(imported);
            }

            _sdk = sdk is not null;

            // Properties: the props file's first, so the project overrides them.
            var files = new List<(XElement Root, string Directory)>();
            if (imported.Count > 0 && Load(imported[0], CSharpExtractor.ReasonUnsupportedImport) is { } props)
            {
                files.Add((props, DirectoryOf(imported[0])));
            }

            files.Add((project, _directory));
            var loaded = _reason;
            ReadAllProperties(files);

            // A multi-targeted project is evaluated once per framework with TargetFramework a global property from the
            // start (MSBuild's inner build), so a condition on it anywhere in the project sees it. With only the plural
            // form set, the first listed framework is pinned (research A8) and the properties are read again with it.
            if (_sdk && Value("TargetFramework").Length == 0
                && Value("TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() is { } first)
            {
                _pinnedFramework = first;
                _reason = loaded;
                ReadAllProperties(files);
            }

            var framework = ResolveFramework();
            _properties["TargetFramework"] = framework ?? "";

            // Items: the SDK's default compile items come first, as in the SDK's props file, so a Remove in the project reaches them.
            if (_sdk && EnabledByDefault("EnableDefaultItems") && EnabledByDefault("EnableDefaultCompileItems"))
            {
                AddDefaultCompileItems();
            }

            var implicitUsings = _sdk ? Value("ImplicitUsings") : "";
            if (IsTrue(implicitUsings) || implicitUsings.Equals("enable", StringComparison.OrdinalIgnoreCase))
            {
                var framework4 = framework is not null && FrameworkMoniker.IsMatch(framework.ToLowerInvariant());
                foreach (var name in ImplicitUsings.Where(n => !(framework4 && n == "System.Net.Http")))
                {
                    _usings.Add((name, name));
                }
            }

            foreach (var (root, directory) in files)
            {
                _properties["MSBuildThisFileDirectory"] = VirtualRoot + directory;
                ReadItems(root);
            }

            if (_compile.Count > MaxCompileItems)
            {
                Fail(CSharpExtractor.ReasonProjectTooLarge);
            }

            var items = _compile.Order(StringComparer.Ordinal).Take(MaxCompileItems).ToList();
            var defines = new List<string>(ConfigurationDefines);
            if (_sdk && framework is not null)
            {
                defines.AddRange(FrameworkDefines(framework));
            }

            defines.AddRange(Value("DefineConstants").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(d => Identifier.IsMatch(d)));
            return new CsprojResult(_projectPath, framework, items, [.. defines.Distinct(StringComparer.Ordinal)], _reason)
            {
                GlobalUsings = _sdk ? [.. _usings.Select(u => u.Directive).Distinct(StringComparer.Ordinal)] : [],
                LangVersion = NullIfEmpty(Value("LangVersion")),
                Nullable = NullIfEmpty(Value("Nullable")),
                ImportedProps = imported,
            };
        }

        static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

        static bool IsTrue(string value) => value.Equals("true", StringComparison.OrdinalIgnoreCase);

        static bool IsProject(XElement root) =>
            root.Name.LocalName == "Project" && (root.Name.NamespaceName.Length == 0 || root.Name.NamespaceName == MsbuildNamespace);

        /// <summary>A project the evaluator will not read further: the SDK's default compile items stand, so its types can still be listed syntax-only.</summary>
        CsprojResult Declined(IReadOnlyList<string> imported)
        {
            _sdk = true;
            SeedProperties();
            AddDefaultCompileItems();
            return new CsprojResult(_projectPath, null, [.. _compile.Order(StringComparer.Ordinal).Take(MaxCompileItems)], ConfigurationDefines, _reason)
            {
                ImportedProps = imported,
            };
        }

        void ReadAllProperties(List<(XElement Root, string Directory)> files)
        {
            _properties.Clear();
            SeedProperties();
            if (_pinnedFramework is not null)
            {
                _properties["TargetFramework"] = _pinnedFramework;
            }

            foreach (var (root, directory) in files)
            {
                _properties["MSBuildThisFileDirectory"] = VirtualRoot + directory;
                ReadProperties(root);
            }
        }

        void SeedProperties()
        {
            foreach (var name in EmptyByDefault)
            {
                _properties[name] = "";
            }

            _properties["Configuration"] = "Debug";
            _properties["Platform"] = "AnyCPU";
            _properties["BaseOutputPath"] = "bin/";
            _properties["BaseIntermediateOutputPath"] = "obj/";
            _properties["MSBuildProjectName"] = Path.GetFileNameWithoutExtension(_projectPath);
            _properties["MSBuildProjectFile"] = _projectPath[(_projectPath.LastIndexOf('/') + 1)..];
            _properties["MSBuildProjectDirectory"] = (VirtualRoot + _directory).TrimEnd('/');
            _properties["MSBuildThisFileDirectory"] = VirtualRoot + _directory;
        }

        /// <summary>The nearest <c>Directory.Build.props</c>, from the project's directory up to the tree root; only exported paths exist.</summary>
        List<string> NearestProps()
        {
            var directory = _directory;
            while (true)
            {
                if (_index.TryFind(directory + PropsFileName, out var props))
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

        XElement? Load(string repoPath, string unreadable)
        {
            var full = Path.Combine(_treeRoot, repoPath.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                if (new FileInfo(full).Length > MaxProjectBytes)
                {
                    Fail(CSharpExtractor.ReasonProjectTooLarge);
                    return null;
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
                return XDocument.Load(reader, LoadOptions.None).Root;
            }
            catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
            {
                Fail(unreadable);
                return null;
            }
        }

        // ---- properties ----

        void ReadProperties(XElement root)
        {
            foreach (var child in root.Elements())
            {
                switch (child.Name.LocalName)
                {
                    case "PropertyGroup":
                        ReadPropertyGroup(child);
                        break;
                    case "ItemGroup" or "ItemDefinitionGroup" or "ProjectExtensions":
                        break;
                    case "Import" or "ImportGroup":
                        Fail(CSharpExtractor.ReasonUnsupportedImport);
                        break;
                    case "Target" or "UsingTask":
                        Fail(CSharpExtractor.ReasonUnsupportedTarget);
                        break;
                    case "Choose":
                        Fail(CSharpExtractor.ReasonUnsupportedCondition);
                        break;
                    case "Sdk":
                        Fail(CSharpExtractor.ReasonUnsupportedSdk);
                        break;
                    default:
                        Fail(CSharpExtractor.ReasonUnsupportedItem);
                        break;
                }
            }
        }

        void ReadPropertyGroup(XElement group)
        {
            if (!Holds(group))
            {
                return;
            }

            foreach (var property in group.Elements())
            {
                var name = property.Name.LocalName;
                if (!Holds(property)
                    || name.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase)
                    || (_pinnedFramework is not null && name.Equals("TargetFramework", StringComparison.OrdinalIgnoreCase)))
                {
                    // A global property, which the inner build's TargetFramework is, cannot be set from the project.
                    continue;
                }

                var (value, issue) = Expand(VcxprojReader.OwnText(property).Trim());
                _properties[name] = issue == Issue.None ? value : null;
            }
        }

        /// <summary>The value of a property the evaluator reads; one that could not be evaluated is a reason and reads as empty.</summary>
        string Value(string name)
        {
            if (_properties.TryGetValue(name, out var value) && value is not null)
            {
                return value;
            }

            if (value is null && _properties.ContainsKey(name))
            {
                Fail(CSharpExtractor.ReasonUnsupportedProperty);
            }

            return "";
        }

        bool EnabledByDefault(string name) => !Value(name).Equals("false", StringComparison.OrdinalIgnoreCase);

        string? ResolveFramework()
        {
            var framework = Value("TargetFramework");
            if (framework.Length == 0)
            {
                framework = Value("TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
            }

            if (framework.Length == 0 && !_sdk)
            {
                framework = LegacyFramework(Value("TargetFrameworkVersion"));
            }

            if (framework.Length == 0)
            {
                if (_sdk)
                {
                    Fail(CSharpExtractor.ReasonUnsupportedProperty);
                }

                return null;
            }

            return framework;
        }

        /// <summary><c>v4.8</c> as <c>net48</c>; an empty string for anything else.</summary>
        static string LegacyFramework(string version)
        {
            var digits = version.TrimStart('v', 'V').Replace(".", "", StringComparison.Ordinal);
            return digits.Length is >= 2 and <= 3 && digits.All(char.IsAsciiDigit) ? "net" + digits : "";
        }

        // ---- expansion and conditions ----

        enum Issue
        {
            None,
            UnknownProperty,
            ItemOrMetadata,
        }

        /// <summary>
        /// <paramref name="text"/> with every <c>$(Name)</c> replaced from the known properties. An item or metadata
        /// reference, a property function, an unknown property or one whose value could not be evaluated is an issue, and
        /// so is a substitution that would take the evaluation past <see cref="MaxExpandedChars"/> substituted characters.
        /// </summary>
        (string Value, Issue Issue) Expand(string text)
        {
            if (text.Contains("@(", StringComparison.Ordinal) || text.Contains("%(", StringComparison.Ordinal))
            {
                return (text, Issue.ItemOrMetadata);
            }

            var builder = new StringBuilder();
            var issue = Issue.None;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] != '$' || i + 1 >= text.Length || text[i + 1] != '(')
                {
                    builder.Append(text[i]);
                    continue;
                }

                var close = text.IndexOf(')', i + 2);
                var name = close < 0 ? "" : text[(i + 2)..close];
                if (close < 0 || !PropertyName.IsMatch(name) || !_properties.TryGetValue(name, out var value) || value is null)
                {
                    issue = Issue.UnknownProperty;
                    close = close < 0 ? text.Length - 1 : close;
                }
                else if (value.Length > MaxExpandedChars - _expanded)
                {
                    return (text, Issue.UnknownProperty);
                }
                else
                {
                    _expanded += value.Length;
                    builder.Append(value);
                }

                i = close;
            }

            return (builder.ToString(), issue);
        }

        static readonly Regex PropertyName = new(@"^[A-Za-z_][A-Za-z0-9_.\-]*$", RegexOptions.CultureInvariant);

        /// <summary>Whether the element's <c>Condition</c> holds (true without one). A condition outside the subset is a reason, and does not hold.</summary>
        bool Holds(XElement element)
        {
            var condition = element.Attribute("Condition")?.Value;
            if (condition is null)
            {
                return true;
            }

            var result = new ConditionParser(condition, text =>
            {
                var (value, issue) = Expand(text);
                return issue == Issue.None ? value : null;
            }, ExistsOnExport).Evaluate();
            if (result is null)
            {
                Fail(CSharpExtractor.ReasonUnsupportedCondition);
                return false;
            }

            return result.Value;
        }

        /// <summary><c>Exists()</c> over the exported paths: a file, or a folder that holds one; null for a path that leaves the tree.</summary>
        bool? ExistsOnExport(string path)
        {
            var confined = Confine(_directory, path);
            return confined is null ? null : confined.Length == 0 || _index.TryFind(confined, out _) || _index.HasDirectory(confined);
        }

        /// <summary>
        /// <paramref name="relative"/> resolved against <paramref name="directory"/> (repository-relative, trailing
        /// slash) with <c>\</c> read as <c>/</c> and <c>.</c> and <c>..</c> collapsed; a path under the virtual root
        /// of the directory properties resolves from the tree root. Null when it is absolute or climbs above the tree
        /// root, so every path the evaluator keeps lies inside the exported tree.
        /// </summary>
        static string? Confine(string directory, string relative)
        {
            var path = relative.Replace('\\', '/');
            if (path.StartsWith(VirtualRoot, StringComparison.OrdinalIgnoreCase))
            {
                directory = "";
                path = path[VirtualRoot.Length..];
            }
            else if (path.Equals(VirtualRoot.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                return "";
            }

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

        // ---- items ----

        void ReadItems(XElement root)
        {
            foreach (var group in root.Elements().Where(e => e.Name.LocalName == "ItemGroup"))
            {
                if (!Holds(group))
                {
                    continue;
                }

                foreach (var item in group.Elements())
                {
                    switch (item.Name.LocalName)
                    {
                        case "Compile":
                            ReadCompile(item);
                            break;
                        case "Using" when _sdk:
                            ReadUsing(item);
                            break;
                    }
                }
            }
        }

        /// <summary>The <c>;</c>-separated entries of an attribute, expanded; an item or property that cannot be evaluated is a reason and gives none.</summary>
        List<string> Entries(string? attribute)
        {
            if (attribute is null)
            {
                return [];
            }

            var (value, issue) = Expand(attribute);
            if (issue != Issue.None)
            {
                Fail(issue == Issue.ItemOrMetadata ? CSharpExtractor.ReasonUnsupportedItem : CSharpExtractor.ReasonUnsupportedProperty);
                return [];
            }

            return [.. value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        }

        static bool IsGlob(string entry) => entry.IndexOfAny(['*', '?']) >= 0;

        void ReadCompile(XElement item)
        {
            if (!Holds(item))
            {
                return;
            }

            if (item.Attribute("Include") is { } include)
            {
                Include(Entries(include.Value), Entries(item.Attribute("Exclude")?.Value));
            }
            else if (item.Attribute("Remove") is { } remove)
            {
                Remove(Entries(remove.Value));
            }
            else
            {
                // Update changes an item's metadata and nothing in the set; its paths must still be evaluable.
                _ = Entries(item.Attribute("Update")?.Value);
            }
        }

        void Include(List<string> entries, List<string> excludes)
        {
            Matcher? excluded = null;
            if (excludes.Count > 0)
            {
                excluded = new Matcher(StringComparison.OrdinalIgnoreCase);
                foreach (var pattern in excludes.Select(e => Confine(_directory, e)))
                {
                    if (pattern is null)
                    {
                        Fail(CSharpExtractor.ReasonUnsupportedItem);
                    }
                    else
                    {
                        excluded.AddInclude(pattern);
                    }
                }
            }

            foreach (var entry in entries)
            {
                var pattern = Confine(_directory, entry);
                if (pattern is null)
                {
                    Fail(CSharpExtractor.ReasonUnsupportedItem);
                    continue;
                }

                IEnumerable<string> found;
                if (IsGlob(entry))
                {
                    if (++_globs > MaxGlobItems)
                    {
                        Fail(CSharpExtractor.ReasonProjectTooLarge);
                        continue;
                    }

                    var matcher = new Matcher(StringComparison.OrdinalIgnoreCase);
                    matcher.AddInclude(pattern);
                    found = ExportedPaths(matcher.Match(_index.CSharpFiles));
                }
                else
                {
                    found = pattern.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && _index.TryFind(pattern, out var actual) ? [actual] : [];
                }

                foreach (var path in found.Where(p => excluded is null || !excluded.Match(p).HasMatches))
                {
                    AddCompile(path);
                }
            }
        }

        void AddCompile(string path)
        {
            if (_compile.Count <= MaxCompileItems && _compileSet.Add(path))
            {
                _compile.Add(path);
            }
            else if (_compile.Count > MaxCompileItems)
            {
                Fail(CSharpExtractor.ReasonProjectTooLarge);
            }
        }

        void Remove(List<string> entries)
        {
            var matcher = new Matcher(StringComparison.OrdinalIgnoreCase);
            var any = false;
            foreach (var pattern in entries.Select(e => Confine(_directory, e)))
            {
                if (pattern is null)
                {
                    Fail(CSharpExtractor.ReasonUnsupportedItem);
                }
                else
                {
                    matcher.AddInclude(pattern);
                    any = true;
                }
            }

            if (!any)
            {
                return;
            }

            var removed = matcher.Match(_compile).Files.Select(f => f.Path.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _compile.RemoveAll(removed.Contains);
            _compileSet.RemoveWhere(removed.Contains);
        }

        /// <summary>The exported spellings of the paths a match returned, whatever separators the matcher reports them with.</summary>
        IEnumerable<string> ExportedPaths(PatternMatchingResult result) =>
            result.Files
                .Select(f => _index.TryFind(f.Path.Replace('\\', '/'), out var actual) ? actual : null)
                .OfType<string>();

        /// <summary>The SDK's default <c>Compile</c> items: every <c>.cs</c> file under the project folder except below the output and intermediate folders, the user's <c>DefaultItemExcludes</c> and any dot folder.</summary>
        void AddDefaultCompileItems()
        {
            var excluded = new Matcher(StringComparison.OrdinalIgnoreCase);
            foreach (var pattern in new[] { Value("BaseOutputPath").TrimEnd('/', '\\') + "/**", Value("BaseIntermediateOutputPath").TrimEnd('/', '\\') + "/**" }
                         .Concat(Value("DefaultItemExcludes").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
            {
                if (Confine("", pattern) is { Length: > 0 } relative)
                {
                    excluded.AddInclude(relative);
                }
            }

            foreach (var path in _index.CSharpFiles)
            {
                if (!path.StartsWith(_directory, StringComparison.Ordinal))
                {
                    continue;
                }

                var relative = path[_directory.Length..];
                if (relative.Split('/')[..^1].Any(segment => segment.StartsWith('.')) || excluded.Match(relative).HasMatches)
                {
                    continue;
                }

                AddCompile(path);
            }
        }

        void ReadUsing(XElement item)
        {
            if (!Holds(item))
            {
                return;
            }

            if (item.Attribute("Include") is { } include)
            {
                var alias = item.Attribute("Alias") is { } a ? Entries(a.Value).FirstOrDefault() : null;
                var isStatic = item.Attribute("Static") is { } s && IsTrue(s.Value.Trim());
                foreach (var name in Entries(include.Value))
                {
                    if (!DottedName.IsMatch(name) || (alias is not null && (!Identifier.IsMatch(alias) || isStatic)))
                    {
                        // The text goes into a generated source file, so only a plain namespace or type name may.
                        Fail(CSharpExtractor.ReasonUnsupportedItem);
                        continue;
                    }

                    _usings.Add((name, alias is not null ? $"{alias} = {name}" : isStatic ? $"static {name}" : name));
                }
            }
            else if (item.Attribute("Remove") is { } remove)
            {
                var names = Entries(remove.Value).ToHashSet(StringComparer.Ordinal);
                _usings.RemoveAll(u => names.Contains(u.Include));
            }
        }
    }

    /// <summary>
    /// The condition grammar of the subset: <c>==</c> and <c>!=</c> between quoted strings (compared without case),
    /// <c>And</c>, <c>Or</c>, <c>!</c>, parentheses, <c>Exists('path')</c> and the literals <c>true</c> and <c>false</c>.
    /// Anything else, including an operand that could not be expanded or a nesting of <c>!</c> and parentheses deeper than
    /// <see cref="MaxConditionNesting"/>, makes the whole condition unsupported.
    /// </summary>
    sealed class ConditionParser
    {
        enum Kind
        {
            Open,
            Close,
            Not,
            Equal,
            NotEqual,
            And,
            Or,
            Exists,
            Text,
            Word,
        }

        sealed class UnsupportedException : Exception;

        readonly List<(Kind Kind, string Text)> _tokens = [];
        readonly Func<string, string?> _expand;
        readonly Func<string, bool?> _exists;
        int _position;
        int _depth;

        public ConditionParser(string condition, Func<string, string?> expand, Func<string, bool?> exists)
        {
            _expand = expand;
            _exists = exists;
            try
            {
                Tokenise(condition);
            }
            catch (UnsupportedException)
            {
                _tokens.Clear();
            }
        }

        /// <summary>The condition's value, or null when it is outside the subset.</summary>
        public bool? Evaluate()
        {
            try
            {
                if (_tokens.Count == 0)
                {
                    return null;
                }

                var value = Or();
                return _position == _tokens.Count ? value : null;
            }
            catch (UnsupportedException)
            {
                return null;
            }
        }

        void Tokenise(string text)
        {
            var i = 0;
            while (i < text.Length)
            {
                var c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                }
                else if (c == '(')
                {
                    _tokens.Add((Kind.Open, "("));
                    i++;
                }
                else if (c == ')')
                {
                    _tokens.Add((Kind.Close, ")"));
                    i++;
                }
                else if (c == '!' && i + 1 < text.Length && text[i + 1] == '=')
                {
                    _tokens.Add((Kind.NotEqual, "!="));
                    i += 2;
                }
                else if (c == '!')
                {
                    _tokens.Add((Kind.Not, "!"));
                    i++;
                }
                else if (c == '=' && i + 1 < text.Length && text[i + 1] == '=')
                {
                    _tokens.Add((Kind.Equal, "=="));
                    i += 2;
                }
                else if (c is '\'' or '"')
                {
                    var end = text.IndexOf(c, i + 1);
                    if (end < 0)
                    {
                        throw new UnsupportedException();
                    }

                    _tokens.Add((Kind.Text, text[(i + 1)..end]));
                    i = end + 1;
                }
                else if (c == '$' && i + 1 < text.Length && text[i + 1] == '(')
                {
                    var end = text.IndexOf(')', i + 2);
                    if (end < 0)
                    {
                        throw new UnsupportedException();
                    }

                    _tokens.Add((Kind.Text, text[i..(end + 1)]));
                    i = end + 1;
                }
                else if (char.IsAsciiLetterOrDigit(c) || c is '_' or '.')
                {
                    var start = i;
                    while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '_' or '.' or '-'))
                    {
                        i++;
                    }

                    var word = text[start..i];
                    _tokens.Add(word.ToLowerInvariant() switch
                    {
                        "and" => (Kind.And, word),
                        "or" => (Kind.Or, word),
                        "exists" => (Kind.Exists, word),
                        _ => (Kind.Word, word),
                    });
                }
                else
                {
                    throw new UnsupportedException();
                }
            }
        }

        bool Peek(Kind kind) => _position < _tokens.Count && _tokens[_position].Kind == kind;

        void Expect(Kind kind)
        {
            if (!Peek(kind))
            {
                throw new UnsupportedException();
            }

            _position++;
        }

        bool Or()
        {
            var value = And();
            while (Peek(Kind.Or))
            {
                _position++;
                value |= And();
            }

            return value;
        }

        bool And()
        {
            var value = Not();
            while (Peek(Kind.And))
            {
                _position++;
                value &= Not();
            }

            return value;
        }

        /// <summary>Enters one level of <c>!</c> or parentheses; past <see cref="MaxConditionNesting"/> the condition is outside the subset.</summary>
        void Descend()
        {
            if (++_depth > MaxConditionNesting)
            {
                throw new UnsupportedException();
            }
        }

        bool Not()
        {
            if (Peek(Kind.Not))
            {
                _position++;
                Descend();
                var inner = !Not();
                _depth--;
                return inner;
            }

            return Primary();
        }

        bool Primary()
        {
            if (Peek(Kind.Open))
            {
                _position++;
                Descend();
                var inner = Or();
                Expect(Kind.Close);
                _depth--;
                return inner;
            }

            if (Peek(Kind.Exists))
            {
                _position++;
                Expect(Kind.Open);
                var path = Operand();
                Expect(Kind.Close);
                return _exists(path) ?? throw new UnsupportedException();
            }

            var left = Operand();
            if (Peek(Kind.Equal) || Peek(Kind.NotEqual))
            {
                var equal = _tokens[_position++].Kind == Kind.Equal;
                var right = Operand();
                return string.Equals(left, right, StringComparison.OrdinalIgnoreCase) == equal;
            }

            if (left.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return left.Equals("false", StringComparison.OrdinalIgnoreCase) ? false : throw new UnsupportedException();
        }

        string Operand()
        {
            if (_position >= _tokens.Count || _tokens[_position].Kind is not (Kind.Text or Kind.Word))
            {
                throw new UnsupportedException();
            }

            return _expand(_tokens[_position++].Text) ?? throw new UnsupportedException();
        }
    }
}
