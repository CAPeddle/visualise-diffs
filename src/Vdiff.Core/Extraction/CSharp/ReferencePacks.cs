using System.IO.Compression;
using System.Net;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// One supported target framework and the reference pack it compiles against (D-07, research Pattern 7).
/// <paramref name="Sha512"/> is the pinned base64 hash of the package file (a download is checked against it before
/// anything is extracted); <paramref name="Folder"/> is the folder of the package whose assemblies are the references,
/// with forward slashes and a trailing slash.
/// </summary>
public sealed record PackPin(string Tfm, string PackageId, string Version, string Sha512, string Folder);

/// <summary>The caps of one restore. The production values are the constants of <see cref="ReferencePacks"/>; tests shorten them.</summary>
internal sealed record RestoreLimits(long MaxDownloadBytes, int MaxEntries, long MaxExtractedBytes, TimeSpan RequestTimeout)
{
    internal static RestoreLimits Default { get; } = new(
        ReferencePacks.MaxDownloadBytes, ReferencePacks.MaxEntries, ReferencePacks.MaxExtractedBytes, ReferencePacks.RequestTimeout);
}

/// <summary>
/// The local cache of reference packs and the pin table that says which pack each target framework uses. A
/// semantic C# extraction compiles against a pack's assemblies as metadata references only (R-06, D-14), so
/// nothing from a pack is ever loaded for execution: <see cref="PEReader"/> reads headers to tell managed
/// assemblies from native files (research Pitfall 6) and Roslyn reads metadata from the same files.
/// A missing pack is restored from one fixed host (D-07): the package file is downloaded over HTTPS, its SHA-512 is
/// compared with the pin, only the pin's DLL folder is extracted into a staging directory, and that directory is
/// moved into the cache in one step. There is no NuGet client, no <c>nuget.config</c> read, no credential and no
/// redirect. Any failure leaves the cache as it was and gives <see cref="CSharpExtractor.ReasonReferencePackUnavailable"/>;
/// so does a miss once the run's soft budget has passed.
/// </summary>
public sealed class ReferencePacks
{
    /// <summary>The cache root; when unset, <c>vdiff/refpacks</c> under the per-user local application data folder.</summary>
    public const string CacheVariable = "VDIFF_REFPACK_CACHE";

    /// <summary><c>1</c> forbids downloads; tests set it so none ever runs.</summary>
    public const string OfflineVariable = "VDIFF_REFPACK_OFFLINE";

    /// <summary>The file a cache entry carries once it holds a whole pack.</summary>
    public const string CompleteMarker = ".complete";

    /// <summary>The only host a restore contacts.</summary>
    public const string Host = "api.nuget.org";

    /// <summary>The most bytes one package download may deliver (T-04-26).</summary>
    public const long MaxDownloadBytes = 256L * 1024 * 1024;

    /// <summary>The most entries a package archive may hold.</summary>
    public const int MaxEntries = 5000;

    /// <summary>The most bytes one restore may extract.</summary>
    public const long MaxExtractedBytes = 512L * 1024 * 1024;

    /// <summary>The time one request may take, headers and body together. One attempt, no retry.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(100);

    /// <summary>
    /// One row per supported target framework. Any other target framework (<c>-windows</c> and ASP.NET Core shared
    /// frameworks included) is <c>unsupported-target-framework</c>. Each hash was computed from the downloaded package and
    /// matched against the nuget.org catalog <c>packageHash</c> when the row was added, and the folder was read from
    /// the package listing (04-11); a version change is a new pin with a new check.
    /// </summary>
    public static IReadOnlyList<PackPin> Pins { get; } =
    [
        new PackPin(
            "net10.0",
            "Microsoft.NETCore.App.Ref",
            "10.0.15",
            "fS+R/OlE7AEqsnQ5FzHYUAR5dw4l3jF4eXpmk8dCCas0BFRd4LNlpzZ4BYcLoOOY3IM7JuEoF/1gwdgr8rfF8Q==",
            "ref/net10.0/"),
        new PackPin(
            "net9.0",
            "Microsoft.NETCore.App.Ref",
            "9.0.23",
            "+Ry23+CwUQr6X/qIST4CXk5gqyvHInI/MSX1oqWAF0cwHcxiZN8uJqBYwgD3JytVDw4ToAqkV4G3FwXTe55YwA==",
            "ref/net9.0/"),
        new PackPin(
            "net8.0",
            "Microsoft.NETCore.App.Ref",
            "8.0.34",
            "QLps42KPNzKF1BPqXDJmCsUlImQbvXOs4J9ZaKJPAOGaH3Js0MCalnq213Hu93+meiiIu1GnajfDJb9EYOkBZg==",
            "ref/net8.0/"),

        // .NET Framework packs keep the assemblies under build/.NETFramework/<version>/ with the facades beneath it.
        new PackPin(
            "net481",
            "Microsoft.NETFramework.ReferenceAssemblies.net481",
            "1.0.3",
            "7q2vMYIMeNF2TU1/z8ZStlyALlfQjPRa3eCLwTT+6ErueWvXZsKF6MkjPXU0vglvjCP/5iXxhTMPzvuWRKJ1Ew==",
            "build/.NETFramework/v4.8.1/"),
        new PackPin(
            "net48",
            "Microsoft.NETFramework.ReferenceAssemblies.net48",
            "1.0.3",
            "XWKgyeNadNcTQaIVvQB8BrdCNrEar6fo/de1OdQRZ9HFy0jcBSaM8IV5q64ZampsSnC8AlTsACaGZUuoFw41RA==",
            "build/.NETFramework/v4.8/"),
        new PackPin(
            "net472",
            "Microsoft.NETFramework.ReferenceAssemblies.net472",
            "1.0.3",
            "PvZKpFbtsxtJBi6hJyzt/iaK71qGdu9mNVpJT43+i1Wp23ym57YVuQI+BEnO/99K2pxPMEgYtz62n7yZFEgi2A==",
            "build/.NETFramework/v4.7.2/"),
        new PackPin(
            "net471",
            "Microsoft.NETFramework.ReferenceAssemblies.net471",
            "1.0.3",
            "Vxmc1FxJLU4hA0b2mcELn4O5S6P3AfxtlFHjg1Gw6oMaBPL8gMRt9XT+IODkzDWeJ9bX/yYN4EPiJMz9Zh/2hQ==",
            "build/.NETFramework/v4.7.1/"),
        new PackPin(
            "net47",
            "Microsoft.NETFramework.ReferenceAssemblies.net47",
            "1.0.3",
            "x2ENtw+CyAOV9EO1V5okeMkPkR8LGWW8F6xG+ndxwEq3GMlNmDo0CDBZtI690PP/0jMHTwlPwyQTvYBhUpGiZA==",
            "build/.NETFramework/v4.7/"),
        new PackPin(
            "net462",
            "Microsoft.NETFramework.ReferenceAssemblies.net462",
            "1.0.3",
            "HMn0QQmPYcJsVuKet9WA8IQbBweZvc7US88N39itSRqcn/1XOT/Kao1QiiykxU+vx8k7/zim11cVmKtunju4MA==",
            "build/.NETFramework/v4.6.2/"),
        new PackPin(
            "net461",
            "Microsoft.NETFramework.ReferenceAssemblies.net461",
            "1.0.3",
            "txfcwV2rUr4Dxr0r2jU637Dsx4W9Wo1PxHI5oTJPRsSsGHWV2QLS75DGm7vJ2e7sl9BMZZn174/ro3SDO/oBxg==",
            "build/.NETFramework/v4.6.1/"),

        new PackPin(
            "netstandard2.1",
            "NETStandard.Library.Ref",
            "2.1.0",
            "Jr0OqnqkaJJGEVq3w9oNQrIEteD/4QBNg3YOh1cvRjydzwop07+5aWjO/SfEYu6CwBn+dSBKXj8niEvTNy2brA==",
            "ref/netstandard2.1/"),
        new PackPin(
            "netstandard2.0",
            "NETStandard.Library",
            "2.0.3",
            "548M6mnBSJWxsIlkQHfbzoYxpiYFXZZSL00p4GHYv8PkiqFBnnT68mW5mGEsA/ch9fDO9GkPgkFQpWiXZN7mAQ==",
            "build/netstandard2.0/ref/"),
    ];

    static readonly Regex SafeSegment = new("^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    readonly Dictionary<string, (IReadOnlyList<string> Dlls, string? Reason)> _resolved = new(StringComparer.Ordinal);
    readonly HttpMessageHandler? _handler;
    readonly IReadOnlyList<PackPin> _pins;
    readonly RestoreLimits _limits;

    /// <param name="cacheRoot">The cache directory.</param>
    /// <param name="offline">True forbids every download; a miss is then <c>reference-pack-unavailable</c>.</param>
    /// <param name="handler">Test seam: the handler every request goes through. When null, a handler that follows no redirect and sends no credential is built per download.</param>
    /// <param name="pins">Test seam: the pin table to use instead of <see cref="Pins"/>.</param>
    public ReferencePacks(string cacheRoot, bool offline, HttpMessageHandler? handler = null, IReadOnlyList<PackPin>? pins = null)
        : this(cacheRoot, offline, handler, pins, RestoreLimits.Default)
    {
    }

    internal ReferencePacks(string cacheRoot, bool offline, HttpMessageHandler? handler, IReadOnlyList<PackPin>? pins, RestoreLimits limits)
    {
        CacheRoot = cacheRoot;
        Offline = offline;
        _handler = handler;
        _pins = pins ?? Pins;
        _limits = limits;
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
    /// ordinal-sorted by path so a compilation is deterministic. A missing entry is restored first, unless the cache is
    /// offline or the <paramref name="budget"/>'s soft limit has passed; the budget's hard token cancels a restore in
    /// progress. On failure <paramref name="reason"/> is
    /// <see cref="CSharpExtractor.ReasonUnsupportedTargetFramework"/> (no pin row) or
    /// <see cref="CSharpExtractor.ReasonReferencePackUnavailable"/> (no complete entry, offline, a failed restore, or
    /// no managed assembly in the entry). Neither is a tool failure (R-07).
    /// </summary>
    /// <param name="budget">The run's budget (D-02); null means none. It is asked only when the entry is missing from an online cache.</param>
    public bool TryGetReferences(string targetFramework, out IReadOnlyList<string> dlls, out string? reason, ExtractionBudget? budget = null)
    {
        if (!_resolved.TryGetValue(targetFramework, out var found))
        {
            found = Resolve(targetFramework, budget ?? ExtractionBudget.None);
            _resolved[targetFramework] = found;
        }

        (dlls, reason) = found;
        return reason is null;
    }

    (IReadOnlyList<string> Dlls, string? Reason) Resolve(string targetFramework, ExtractionBudget budget)
    {
        var pin = _pins.FirstOrDefault(p => string.Equals(p.Tfm, targetFramework, StringComparison.Ordinal));
        if (pin is null)
        {
            return ([], CSharpExtractor.ReasonUnsupportedTargetFramework);
        }

        var entry = EntryDirectory(CacheRoot, pin);
        try
        {
            // A run that lost a race to another run that published a complete entry counts as success (R-06).
            if (!IsComplete(entry, pin) && (Offline || budget.SoftExpired() || !Restore(pin, entry, budget.Hard)) && !IsComplete(entry, pin))
            {
                return ([], CSharpExtractor.ReasonReferencePackUnavailable);
            }

            var managed = Directory.EnumerateFiles(FolderOf(entry, pin), "*.dll", SearchOption.AllDirectories)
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

    static string FolderOf(string entry, PackPin pin) =>
        Path.Combine(entry, pin.Folder.TrimEnd('/').Replace('/', Path.DirectorySeparatorChar));

    static bool IsComplete(string entry, PackPin pin) =>
        File.Exists(Path.Combine(entry, CompleteMarker)) && Directory.Exists(FolderOf(entry, pin));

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

    // ---- restore (D-07) ---------------------------------------------------------------------------------------

    /// <summary>
    /// Downloads, verifies, extracts and publishes one pack. Everything is staged in a sibling directory of the cache
    /// root and removed afterwards, so a failure leaves the cache as it was. The false return is the only failure
    /// signal; nothing here throws to the caller. <paramref name="hard"/> cancels a restore in progress.
    /// </summary>
    bool Restore(PackPin pin, string entry, CancellationToken hard)
    {
        if (!SafeSegment.IsMatch(pin.PackageId) || !SafeSegment.IsMatch(pin.Version) || !IsWhitelistedFolder(pin.Folder))
        {
            return false;
        }

        try
        {
            // The restore is async because HttpClient bounds a body read only through a token; running it on the pool
            // keeps a caller's synchronization context out of the wait.
            return Task.Run(() => RestoreAsync(pin, entry, hard)).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException
                                      or OperationCanceledException or InvalidOperationException or NotSupportedException
                                      or FormatException or CryptographicException)
        {
            return false;
        }
    }

    /// <summary>A pin folder is repository-independent data, but it is still checked: under <c>ref/</c> or <c>build/</c>, no traversal.</summary>
    static bool IsWhitelistedFolder(string folder) =>
        (folder.StartsWith("ref/", StringComparison.Ordinal) || folder.StartsWith("build/", StringComparison.Ordinal))
        && folder.EndsWith('/')
        && !folder.Contains('\\')
        && !folder.Split('/').Contains("..", StringComparer.Ordinal);

    async Task<bool> RestoreAsync(PackPin pin, string entry, CancellationToken hard)
    {
        var stage = Path.Combine(CacheRoot, ".stage-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(stage);
            var package = Path.Combine(stage, "package.nupkg");
            if (!await DownloadAsync(pin, package, hard).ConfigureAwait(false))
            {
                return false;
            }

            var staged = Path.Combine(stage, "entry");
            if (!Extract(pin, package, staged))
            {
                return false;
            }

            File.WriteAllBytes(Path.Combine(staged, CompleteMarker), []);
            return Publish(staged, entry);
        }
        finally
        {
            try
            {
                Directory.Delete(stage, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A staging directory that cannot be removed is never read as a cache entry (its name starts with a dot).
            }
        }
    }

    /// <summary>
    /// One GET to the flat-container URL built from the pin alone. Streams into <paramref name="path"/> while hashing,
    /// stopping at the byte cap, and returns true only for a 200 whose SHA-512 equals the pin. The request timeout and
    /// <paramref name="hard"/> (the run's hard budget) both cancel it.
    /// </summary>
    async Task<bool> DownloadAsync(PackPin pin, string path, CancellationToken hard)
    {
        var expected = Convert.FromBase64String(pin.Sha512);
        if (expected.Length != SHA512.HashSizeInBytes)
        {
            return false;
        }

        var id = pin.PackageId.ToLowerInvariant();
        var version = pin.Version.ToLowerInvariant();
        var uri = new Uri($"https://{Host}/v3-flatcontainer/{id}/{version}/{id}.{version}.nupkg");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(hard);
        timeout.CancelAfter(_limits.RequestTimeout);
        var token = timeout.Token;
        var ownHandler = _handler is null;
        var handler = _handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            Credentials = null,
            DefaultProxyCredentials = null,
            PreAuthenticate = false,
        };
        try
        {
            // The token, not HttpClient.Timeout, bounds the whole request including the body read.
            using var client = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return false;
            }

            if (response.Content.Headers.ContentLength is { } declared && declared > _limits.MaxDownloadBytes)
            {
                return false;
            }

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
            var total = 0L;
            var buffer = new byte[81920];
            await using (var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length, useAsync: true))
            {
                int read;
                while ((read = await body.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > _limits.MaxDownloadBytes)
                    {
                        return false;
                    }

                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                }
            }

            return CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), expected);
        }
        finally
        {
            if (ownHandler)
            {
                handler.Dispose();
            }
        }
    }

    /// <summary>
    /// Extracts only the DLL entries under the pin's folder into <c>staged</c>. An entry whose full path leaves that
    /// folder (zip-slip), a count or size over the caps, or a pack with no DLL in the folder fails the whole restore.
    /// </summary>
    bool Extract(PackPin pin, string package, string staged)
    {
        var root = Path.GetFullPath(staged);
        var folder = Path.GetFullPath(Path.Combine(root, pin.Folder.TrimEnd('/')));
        var folderPrefix = folder + Path.DirectorySeparatorChar;

        using var stream = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        if (archive.Entries.Count > _limits.MaxEntries)
        {
            return false;
        }

        Directory.CreateDirectory(root);
        var extracted = 0L;
        var files = 0;
        var buffer = new byte[81920];
        foreach (var zipEntry in archive.Entries)
        {
            var name = zipEntry.FullName;
            if (!name.StartsWith(pin.Folder, StringComparison.Ordinal) || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (name.Contains('\\') || name.Contains(':'))
            {
                return false;
            }

            var destination = Path.GetFullPath(Path.Combine(root, name));
            if (!destination.StartsWith(folderPrefix, StringComparison.Ordinal))
            {
                return false;
            }

            if (zipEntry.Length > _limits.MaxExtractedBytes - extracted)
            {
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var source = zipEntry.Open();
            using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                extracted += read;
                if (extracted > _limits.MaxExtractedBytes)
                {
                    return false;
                }

                target.Write(buffer, 0, read);
            }

            files++;
        }

        return files > 0;
    }

    /// <summary>
    /// Moves the staged entry into place in one step. A destination that is already complete means another run won
    /// the race and counts as success; one without the marker is a crashed run's leftover and is replaced.
    /// </summary>
    static bool Publish(string staged, string entry)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(entry)!);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                Directory.Move(staged, entry);
                return true;
            }
            catch (IOException) when (Directory.Exists(entry))
            {
                if (File.Exists(Path.Combine(entry, CompleteMarker)))
                {
                    return true;
                }

                Directory.Delete(entry, recursive: true);
            }
        }

        return false;
    }
}
