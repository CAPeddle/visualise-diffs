using System.Reflection.PortableExecutable;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// One supported target framework and the reference pack it compiles against (D-07, research Pattern 7).
/// <paramref name="Sha512"/> is the pinned hash of the package file (04-11 verifies a download against it);
/// <paramref name="Folder"/> is the folder of the package whose assemblies are the references, with forward
/// slashes and a trailing slash.
/// </summary>
public sealed record PackPin(string Tfm, string PackageId, string Version, string Sha512, string Folder);

/// <summary>
/// The local cache of reference packs and the pin table that says which pack each target framework uses. A
/// semantic C# extraction compiles against a pack's assemblies as metadata references only (R-06, D-14), so
/// nothing from a pack is ever loaded for execution: <see cref="PEReader"/> reads headers to tell managed
/// assemblies from native files (research Pitfall 6) and Roslyn reads metadata from the same files.
/// This class only reads a complete cache entry; it never writes or downloads (04-11 adds that).
/// </summary>
public sealed class ReferencePacks
{
    /// <summary>The cache root; when unset, <c>vdiff/refpacks</c> under the per-user local application data folder.</summary>
    public const string CacheVariable = "VDIFF_REFPACK_CACHE";

    /// <summary><c>1</c> forbids downloads (04-11); tests set it so none ever runs.</summary>
    public const string OfflineVariable = "VDIFF_REFPACK_OFFLINE";

    /// <summary>The file a cache entry carries once it holds a whole pack.</summary>
    public const string CompleteMarker = ".complete";

    /// <summary>One row per supported target framework. Any other target framework is <c>unsupported-target-framework</c>.</summary>
    public static IReadOnlyList<PackPin> Pins { get; } =
    [
        new PackPin(
            "net10.0",
            "Microsoft.NETCore.App.Ref",
            "10.0.15",
            "fS+R/OlE7AEqsnQ5FzHYUAR5dw4l3jF4eXpmk8dCCas0BFRd4LNlpzZ4BYcLoOOY3IM7JuEoF/1gwdgr8rfF8Q==",
            "ref/net10.0/"),
    ];

    readonly Dictionary<string, (IReadOnlyList<string> Dlls, string? Reason)> _resolved = new(StringComparer.Ordinal);

    public ReferencePacks(string cacheRoot, bool offline)
    {
        CacheRoot = cacheRoot;
        Offline = offline;
    }

    public string CacheRoot { get; }

    public bool Offline { get; }

    /// <summary>The cache named by the environment (see <see cref="CacheVariable"/> and <see cref="OfflineVariable"/>).</summary>
    public static ReferencePacks FromEnvironment()
    {
        var configured = Environment.GetEnvironmentVariable(CacheVariable);
        string root;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            root = Path.GetFullPath(configured);
        }
        else
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            root = Path.Combine(local.Length == 0 ? Path.GetTempPath() : local, "vdiff", "refpacks");
        }

        return new ReferencePacks(root, Environment.GetEnvironmentVariable(OfflineVariable) == "1");
    }

    /// <summary>The cache entry directory of a pin: <c>&lt;cache&gt;/&lt;id-lower&gt;/&lt;version&gt;</c>.</summary>
    public static string EntryDirectory(string cacheRoot, PackPin pin) =>
        Path.Combine(cacheRoot, pin.PackageId.ToLowerInvariant(), pin.Version);

    /// <summary>
    /// The reference assemblies for <paramref name="targetFramework"/>: the managed DLLs of a complete cache entry,
    /// ordinal-sorted by path so a compilation is deterministic. On failure <paramref name="reason"/> is
    /// <see cref="CSharpExtractor.ReasonUnsupportedTargetFramework"/> (no pin row) or
    /// <see cref="CSharpExtractor.ReasonReferencePackUnavailable"/> (no complete entry or no managed assembly in it).
    /// Neither is a tool failure (R-07).
    /// </summary>
    public bool TryGetReferences(string targetFramework, out IReadOnlyList<string> dlls, out string? reason)
    {
        if (!_resolved.TryGetValue(targetFramework, out var found))
        {
            found = Resolve(targetFramework);
            _resolved[targetFramework] = found;
        }

        (dlls, reason) = found;
        return reason is null;
    }

    (IReadOnlyList<string> Dlls, string? Reason) Resolve(string targetFramework)
    {
        var pin = Pins.FirstOrDefault(p => string.Equals(p.Tfm, targetFramework, StringComparison.Ordinal));
        if (pin is null)
        {
            return ([], CSharpExtractor.ReasonUnsupportedTargetFramework);
        }

        var entry = EntryDirectory(CacheRoot, pin);
        var folder = Path.Combine(entry, pin.Folder.TrimEnd('/').Replace('/', Path.DirectorySeparatorChar));
        try
        {
            if (!File.Exists(Path.Combine(entry, CompleteMarker)) || !Directory.Exists(folder))
            {
                return ([], CSharpExtractor.ReasonReferencePackUnavailable);
            }

            var managed = Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories)
                .Where(HasMetadata)
                .Order(StringComparer.Ordinal)
                .ToList();
            if (managed.Count == 0)
            {
                return ([], CSharpExtractor.ReasonReferencePackUnavailable);
            }

            return (managed, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ([], CSharpExtractor.ReasonReferencePackUnavailable);
        }
    }

    /// <summary>True when the file is a managed assembly. Only headers are read; nothing is loaded or run.</summary>
    static bool HasMetadata(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new PEReader(stream);
            return reader.HasMetadata;
        }
        catch (Exception e) when (e is BadImageFormatException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
