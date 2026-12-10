using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Vdiff.Core.Extraction;
using Vdiff.Core.Extraction.CSharp;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction.CSharp;

/// <summary>
/// Reference-pack restore (04-11, D-07). Every case answers from a handler the test owns, so no request leaves the
/// machine; the one real download is opt-in (<c>VDIFF_NETWORK_TESTS=1</c>).
/// </summary>
[Trait("Category", "Extractors")]
public class ReferencePackTests
{
    const string PackFolder = "ref/net10.0/";
    const string PackUrl = "https://api.nuget.org/v3-flatcontainer/test.pack/1.0.0/test.pack.1.0.0.nupkg";

    /// <summary>A temporary cache directory removed with the test.</summary>
    sealed class TempCache : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vdiff-refpack-test-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A temp directory that cannot be removed is left for the operating system to clean.
            }
        }
    }

    /// <summary>One request as the handler saw it.</summary>
    sealed record Recorded(HttpMethod Method, string? Uri, bool HasAuthorization);

    /// <summary>Answers from a factory that may be slow, and records every request; no test reaches a real host.</summary>
    sealed class RecordingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        readonly ConcurrentQueue<Recorded> _requests = new();

        public IReadOnlyList<Recorded> Requests => [.. _requests];

        public static RecordingHandler Serving(byte[] body) => new((_, _) => Task.FromResult(Ok(body)));

        public static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _requests.Enqueue(new Recorded(request.Method, request.RequestUri?.AbsoluteUri, request.Headers.Authorization is not null));
            return respond(request, cancellationToken);
        }
    }

    static PackPin PinFor(byte[] nupkg) =>
        new("net10.0", "Test.Pack", "1.0.0", Convert.ToBase64String(SHA512.HashData(nupkg)), PackFolder);

    static byte[] Nupkg(IEnumerable<(string Name, byte[] Content)> entries, CompressionLevel level = CompressionLevel.Fastest)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = zip.CreateEntry(name, level).Open();
                stream.Write(content);
            }
        }

        return memory.ToArray();
    }

    static bool IsManaged(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new PEReader(stream);
            return reader.HasMetadata;
        }
        catch (Exception e) when (e is BadImageFormatException or InvalidOperationException or IOException)
        {
            return false;
        }
    }

    static string RuntimeDll(string name) => Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), name);

    /// <summary>A package whose <c>ref/net10.0/</c> holds one managed assembly, one file without metadata, and files the restore must leave behind.</summary>
    static byte[] SmallPack() => Nupkg(
    [
        (PackFolder + "A.dll", File.ReadAllBytes(RuntimeDll("System.Runtime.dll"))),
        (PackFolder + "Native.dll", "this file has no managed metadata"u8.ToArray()),
        ("lib/x.dll", File.ReadAllBytes(RuntimeDll("System.Runtime.dll"))),
        ("build/x.targets", "<Project />"u8.ToArray()),
    ]);

    /// <summary>The running runtime's managed assemblies as a <c>ref/net10.0/</c> package (as <c>TestReferencePacks</c> does), built once.</summary>
    static readonly Lazy<(byte[] Bytes, PackPin Pin)> FullRuntimePack = new(() =>
    {
        var entries = Directory.EnumerateFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")
            .Where(IsManaged)
            .Select(path => (PackFolder + Path.GetFileName(path), File.ReadAllBytes(path)))
            .ToList();
        var bytes = Nupkg(entries, CompressionLevel.NoCompression);
        return (bytes, PinFor(bytes));
    });

    static string Project(string framework) =>
        $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n";

    [Fact]
    public void A_missing_pack_is_downloaded_verified_and_extracted_with_only_its_whitelisted_folder()
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var pin = PinFor(nupkg);
        var handler = RecordingHandler.Serving(nupkg);

        var packs = new ReferencePacks(cache.Path, offline: false, handler, [pin]);
        Assert.True(packs.TryGetReferences("net10.0", out var dlls, out var reason), reason);

        // Only the managed assembly is a reference; the file without metadata is on disk but never passed to Roslyn.
        var entry = ReferencePacks.EntryDirectory(cache.Path, pin);
        Assert.Equal(["A.dll"], dlls.Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(entry, ReferencePacks.CompleteMarker)));
        Assert.True(Directory.Exists(Path.Combine(entry, "ref", "net10.0")));
        Assert.False(Directory.Exists(Path.Combine(entry, "lib")));
        Assert.False(Directory.Exists(Path.Combine(entry, "build")));
        Assert.Equal([".complete", "ref"], Directory.EnumerateFileSystemEntries(entry).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(PackUrl, request.Uri);
        Assert.False(request.HasAuthorization);

        // Nothing is left beside the entry: the staging directory is gone.
        Assert.Equal(["test.pack"], Directory.EnumerateFileSystemEntries(cache.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void A_second_call_on_a_complete_cache_makes_no_request()
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var pin = PinFor(nupkg);
        var handler = RecordingHandler.Serving(nupkg);

        Assert.True(new ReferencePacks(cache.Path, offline: false, handler, [pin]).TryGetReferences("net10.0", out var first, out _));
        // A new instance has no memo, so this read proves the cache entry, not the object, answers.
        Assert.True(new ReferencePacks(cache.Path, offline: false, handler, [pin]).TryGetReferences("net10.0", out var second, out _));

        Assert.Equal(first, second);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void A_project_over_a_restored_pack_is_semantic()
    {
        using var repo = new SyntheticRepo();
        repo.Write("lib/Lib.csproj", Project("net10.0"));
        repo.Write("lib/A.cs", "namespace Synthetic.Lib;\n\npublic class A\n{\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("lib/B.cs", "namespace Synthetic.Lib;\n\npublic class B : A, System.IDisposable\n{\n    public void Dispose() { }\n}\n");
        var headId = repo.Commit("head");

        using var cache = new TempCache();
        var (nupkg, pin) = FullRuntimePack.Value;
        var handler = RecordingHandler.Serving(nupkg);
        var extractor = new CSharpExtractor(new ReferencePacks(cache.Path, offline: false, handler, [pin]));

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [extractor]);

        foreach (var model in new[] { result.Base, result.Head })
        {
            var files = model.Files.Where(f => f.Language == Languages.CSharp).ToList();
            Assert.NotEmpty(files);
            Assert.All(files, f => Assert.Equal((Modes.Semantic, null), (f.Mode, f.FallbackReason)));
            var language = Assert.Single(model.Extraction.Languages, l => l.Language == Languages.CSharp);
            Assert.Equal(Modes.Semantic, language.Mode);
        }

        Assert.Equal(0, Assert.Single(result.Head.Extraction.Languages, l => l.Language == Languages.CSharp).UnresolvedSymbols);
        Assert.Single(handler.Requests);
    }
}
