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

    [Fact]
    public void A_restore_never_starts_once_the_soft_budget_has_passed_and_the_hard_budget_cancels_one_in_progress()
    {
        using var repo = new SyntheticRepo();
        repo.Write("lib/Lib.csproj", Project("net10.0"));
        repo.Write("lib/A.cs", "namespace Synthetic.Lib;\n\npublic class A\n{\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("lib/B.cs", "namespace Synthetic.Lib;\n\npublic class B : A\n{\n}\n");
        var headId = repo.Commit("head");
        var nupkg = SmallPack();
        var pin = PinFor(nupkg);

        // The handler serves only while its token is live, so an unlinked hard budget would publish the pack,
        // and a skipped restore makes no request.
        (RecordingHandler Handler, TempCache Cache, PipelineResult Result) Run(string trees, BudgetSettings settings)
        {
            var cache = new TempCache();
            var handler = new RecordingHandler((_, token) => token.IsCancellationRequested
                ? Task.FromCanceled<HttpResponseMessage>(token)
                : Task.FromResult(RecordingHandler.Ok(nupkg)));
            var extractor = new CSharpExtractor(new ReferencePacks(cache.Path, offline: false, handler, [pin]));
            using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, trees), _ => null);
            var result = TracerPipeline.Run(
                new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [extractor],
                budgetSettings: settings);
            return (handler, cache, result);
        }

        void AssertDegraded(PipelineResult result)
        {
            var files = result.Head.Files.Where(f => f.Language == Languages.CSharp).ToList();
            Assert.NotEmpty(files);
            Assert.All(files, f => Assert.Equal((Modes.SyntaxOnly, CSharpExtractor.ReasonTimeBudget), (f.Mode, f.FallbackReason)));
        }

        var (softHandler, softCache, soft) = Run("trees-soft", new BudgetSettings(TimeSpan.Zero, TimeSpan.FromMinutes(10)));
        using (softCache)
        {
            Assert.Empty(softHandler.Requests);
            Assert.Empty(Directory.Exists(softCache.Path) ? Directory.EnumerateFileSystemEntries(softCache.Path, "*", SearchOption.AllDirectories) : []);
            AssertDegraded(soft);
        }

        var (_, hardCache, hard) = Run("trees-hard", new BudgetSettings(TimeSpan.FromMinutes(10), TimeSpan.Zero));
        using (hardCache)
        {
            Assert.Empty(Directory.Exists(hardCache.Path) ? Directory.EnumerateFileSystemEntries(hardCache.Path, "*", SearchOption.AllDirectories) : []);
            AssertDegraded(hard);
        }
    }

    // ---- failure paths (T-04-25 to T-04-29, R-07) ------------------------------------------------------------

    /// <summary>A body with no declared length, so only the count of bytes read can stop it.</summary>
    sealed class UnsizedContent(byte[] body) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(body).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    static ReferencePacks Packs(TempCache cache, HttpMessageHandler handler, PackPin pin, RestoreLimits? limits = null, bool offline = false) =>
        new(cache.Path, offline, handler, [pin], limits ?? RestoreLimits.Default);

    /// <summary>The restore failed as a labelled fallback and left nothing behind: no entry, no staging directory.</summary>
    static void AssertUnavailableAndUntouched(TempCache cache, ReferencePacks packs)
    {
        Assert.False(packs.TryGetReferences("net10.0", out var dlls, out var reason));
        Assert.Equal("reference-pack-unavailable", reason);
        Assert.Empty(dlls);
        Assert.Empty(Directory.Exists(cache.Path) ? Directory.EnumerateFileSystemEntries(cache.Path, "*", SearchOption.AllDirectories) : []);
    }

    [Fact]
    public void A_body_whose_hash_differs_from_the_pin_is_refused_before_anything_is_extracted()
    {
        using var cache = new TempCache();
        var served = SmallPack();
        var pin = PinFor("some other package"u8.ToArray());
        var handler = RecordingHandler.Serving(served);

        AssertUnavailableAndUntouched(cache, Packs(cache, handler, pin));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public void A_redirect_is_not_followed_and_never_reaches_another_host()
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var handler = new RecordingHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://other.invalid/pack.nupkg");
            return Task.FromResult(response);
        });

        AssertUnavailableAndUntouched(cache, Packs(cache, handler, PinFor(nupkg)));

        Assert.Equal(PackUrl, Assert.Single(handler.Requests).Uri);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public void Any_status_but_200_is_unavailable_and_is_not_retried(HttpStatusCode status)
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var handler = new RecordingHandler((_, _) => Task.FromResult(new HttpResponseMessage(status)));

        AssertUnavailableAndUntouched(cache, Packs(cache, handler, PinFor(nupkg)));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public void A_handler_that_never_answers_is_stopped_by_the_request_timeout()
    {
        using var cache = new TempCache();
        var pin = PinFor(SmallPack());
        var handler = new RecordingHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var limits = RestoreLimits.Default with { RequestTimeout = TimeSpan.FromMilliseconds(200) };

        AssertUnavailableAndUntouched(cache, Packs(cache, handler, pin, limits));
    }

    [Fact]
    public void A_body_that_stalls_after_the_headers_is_stopped_by_the_request_timeout()
    {
        using var cache = new TempCache();
        var pin = PinFor(SmallPack());
        var handler = new RecordingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new StallingStream()),
        }));
        var limits = RestoreLimits.Default with { RequestTimeout = TimeSpan.FromMilliseconds(200) };

        AssertUnavailableAndUntouched(cache, Packs(cache, handler, pin, limits));
    }

    /// <summary>A stream that yields one byte and then waits for the read's token.</summary>
    sealed class StallingStream : Stream
    {
        bool _first = true;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_first)
            {
                _first = false;
                buffer.Span[0] = 1;
                return 1;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_body_longer_than_the_download_cap_is_stopped_whether_or_not_it_declares_a_length(bool declared)
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var pin = PinFor(nupkg);
        var handler = new RecordingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = declared ? new ByteArrayContent(nupkg) : new UnsizedContent(nupkg),
        }));
        // The pin matches the body, so only the cap can refuse it.
        var limits = RestoreLimits.Default with { MaxDownloadBytes = nupkg.Length - 1 };

        AssertUnavailableAndUntouched(cache, Packs(cache, handler, pin, limits));
    }

    [Fact]
    public void An_archive_entry_that_leaves_the_pack_folder_fails_the_whole_restore()
    {
        var evil = $"evil-{Guid.NewGuid():N}.dll";
        var good = File.ReadAllBytes(RuntimeDll("System.Runtime.dll"));
        foreach (var name in new[]
                 {
                     $"ref/net10.0/../../../{evil}",
                     $"ref/net10.0/../../../../../{evil}",
                     $"ref/net10.0/../other/{evil}",
                     $"ref/net10.0/sub\\..\\..\\..\\{evil}",
                     $"ref/net10.0/c:{evil}",
                 })
        {
            using var cache = new TempCache();
            // The good entry comes first, so a restore that skipped the bad one would publish a usable pack.
            var nupkg = Nupkg([(PackFolder + "A.dll", good), (name, good)]);

            AssertUnavailableAndUntouched(cache, Packs(cache, RecordingHandler.Serving(nupkg), PinFor(nupkg)));
        }

        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), evil)));
        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "..", evil)));
    }

    [Fact]
    public void An_archive_with_more_entries_than_the_cap_is_refused()
    {
        using var cache = new TempCache();
        var good = File.ReadAllBytes(RuntimeDll("System.Runtime.dll"));
        var nupkg = Nupkg(Enumerable.Range(0, 6).Select(i => (PackFolder + $"A{i}.dll", good)));
        var limits = RestoreLimits.Default with { MaxEntries = 5 };

        AssertUnavailableAndUntouched(cache, Packs(cache, RecordingHandler.Serving(nupkg), PinFor(nupkg), limits));
    }

    [Fact]
    public void An_archive_that_extracts_to_more_than_the_cap_is_refused()
    {
        using var cache = new TempCache();
        var good = File.ReadAllBytes(RuntimeDll("System.Runtime.dll"));
        var nupkg = Nupkg([(PackFolder + "A.dll", good), (PackFolder + "B.dll", good)]);
        var limits = RestoreLimits.Default with { MaxExtractedBytes = good.Length + good.Length / 2 };

        AssertUnavailableAndUntouched(cache, Packs(cache, RecordingHandler.Serving(nupkg), PinFor(nupkg), limits));
    }

    [Fact]
    public void A_body_that_is_not_an_archive_or_has_nothing_in_the_folder_is_refused()
    {
        using var notZip = new TempCache();
        var junk = "not a zip archive"u8.ToArray();
        AssertUnavailableAndUntouched(notZip, Packs(notZip, RecordingHandler.Serving(junk), PinFor(junk)));

        using var wrongLayout = new TempCache();
        var layout = Nupkg([("lib/net10.0/A.dll", File.ReadAllBytes(RuntimeDll("System.Runtime.dll")))]);
        AssertUnavailableAndUntouched(wrongLayout, Packs(wrongLayout, RecordingHandler.Serving(layout), PinFor(layout)));
    }

    [Fact]
    public void Offline_mode_makes_no_request_and_is_unavailable()
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var handler = RecordingHandler.Serving(nupkg);

        AssertUnavailableAndUntouched(cache, Packs(cache, handler, PinFor(nupkg), offline: true));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void A_target_framework_without_a_row_is_unsupported_and_makes_no_request()
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var handler = RecordingHandler.Serving(nupkg);

        Assert.False(Packs(cache, handler, PinFor(nupkg)).TryGetReferences("net5.0", out _, out var reason));

        Assert.Equal("unsupported-target-framework", reason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void A_pin_that_could_build_another_url_is_refused_without_a_request()
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var hash = Convert.ToBase64String(SHA512.HashData(nupkg));
        foreach (var pin in new[]
                 {
                     new PackPin("net10.0", "../evil", "1.0.0", hash, PackFolder),
                     new PackPin("net10.0", "Test.Pack", "1.0.0/../2", hash, PackFolder),
                     new PackPin("net10.0", "Test.Pack", "1.0.0", hash, "../ref/net10.0/"),
                     new PackPin("net10.0", "Test.Pack", "1.0.0", hash, "lib/net10.0/"),
                 })
        {
            var handler = RecordingHandler.Serving(nupkg);
            AssertUnavailableAndUntouched(cache, Packs(cache, handler, pin));
            Assert.Empty(handler.Requests);
        }
    }

    [Fact]
    public async Task Two_runs_restoring_the_same_pack_at_once_both_succeed_and_leave_one_complete_entry()
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var pin = PinFor(nupkg);
        var arrived = 0;
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new RecordingHandler(async (_, token) =>
        {
            // Neither answers until both have asked, so both restore the same empty cache.
            if (Interlocked.Increment(ref arrived) == 2)
            {
                both.TrySetResult();
            }

            await both.Task.WaitAsync(TimeSpan.FromSeconds(60), token);
            return RecordingHandler.Ok(nupkg);
        });

        (bool Ok, IReadOnlyList<string> Dlls) Run()
        {
            var ok = Packs(cache, handler, pin).TryGetReferences("net10.0", out var dlls, out _);
            return (ok, dlls);
        }

        var first = Task.Factory.StartNew(Run, TaskCreationOptions.LongRunning);
        var second = Task.Factory.StartNew(Run, TaskCreationOptions.LongRunning);
        var results = await Task.WhenAll(first, second);

        Assert.All(results, r => Assert.True(r.Ok));
        Assert.Equal(results[0].Dlls, results[1].Dlls);
        Assert.Equal(["A.dll"], results[0].Dlls.Select(Path.GetFileName));
        Assert.Equal(2, handler.Requests.Count);

        var entry = ReferencePacks.EntryDirectory(cache.Path, pin);
        Assert.Equal(["test.pack"], Directory.EnumerateFileSystemEntries(cache.Path).Select(Path.GetFileName));
        Assert.Equal(["1.0.0"], Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(entry)!).Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(entry, ReferencePacks.CompleteMarker)));
    }

    // ---- the pin table (D-07) ---------------------------------------------------------------------------------

    [Fact]
    public void Every_pin_row_is_well_formed_and_each_supported_framework_has_exactly_one()
    {
        Assert.Equal(
            [
                "net10.0", "net9.0", "net8.0", "net481", "net48", "net472", "net471", "net47", "net462", "net461",
                "netstandard2.1", "netstandard2.0",
            ],
            ReferencePacks.Pins.Select(p => p.Tfm));
        Assert.Equal(ReferencePacks.Pins.Count, ReferencePacks.Pins.Select(p => p.Tfm).Distinct(StringComparer.Ordinal).Count());

        foreach (var pin in ReferencePacks.Pins)
        {
            // A SHA-512 is 64 bytes, which is 88 base64 characters with padding.
            Assert.Equal(88, pin.Sha512.Length);
            Assert.Equal(64, Convert.FromBase64String(pin.Sha512).Length);
            Assert.Matches("^[A-Za-z0-9][A-Za-z0-9.]*$", pin.PackageId);
            Assert.Matches("^[a-z0-9.]+$", pin.PackageId.ToLowerInvariant());
            Assert.Matches(@"^\d+\.\d+\.\d+$", pin.Version);
            Assert.True(pin.Folder.StartsWith("ref/", StringComparison.Ordinal) || pin.Folder.StartsWith("build/", StringComparison.Ordinal), pin.Folder);
            Assert.EndsWith("/", pin.Folder);
            Assert.DoesNotContain("..", pin.Folder);
            Assert.DoesNotContain('\\', pin.Folder);
        }

        // The same package at the same version has the same hash wherever it is listed.
        Assert.All(
            ReferencePacks.Pins.GroupBy(p => (p.PackageId, p.Version)),
            g => Assert.Single(g.Select(p => p.Sha512).Distinct(StringComparer.Ordinal)));
    }

    [Fact]
    [Trait("Category", "Network")]
    public void The_real_net10_pack_restores_from_the_fixed_host_when_network_tests_are_enabled()
    {
        if (Environment.GetEnvironmentVariable("VDIFF_NETWORK_TESTS") != "1")
        {
            return;
        }

        using var cache = new TempCache();

        // No handler: the restore builds its own, and the pinned hash decides whether the real package is accepted.
        var packs = new ReferencePacks(cache.Path, offline: false);
        Assert.True(packs.TryGetReferences("net10.0", out var dlls, out var reason), reason);

        var pin = ReferencePacks.Pins.Single(p => p.Tfm == "net10.0");
        Assert.True(File.Exists(Path.Combine(ReferencePacks.EntryDirectory(cache.Path, pin), ReferencePacks.CompleteMarker)));
        Assert.Contains("System.Runtime.dll", dlls.Select(Path.GetFileName));
    }

    [Fact]
    public void An_entry_without_the_complete_marker_is_a_crashed_run_and_is_replaced()
    {
        using var cache = new TempCache();
        var nupkg = SmallPack();
        var pin = PinFor(nupkg);
        var entry = ReferencePacks.EntryDirectory(cache.Path, pin);
        Directory.CreateDirectory(Path.Combine(entry, "ref", "net10.0"));
        File.WriteAllText(Path.Combine(entry, "ref", "net10.0", "stale.txt"), "left by a run that crashed");
        var handler = RecordingHandler.Serving(nupkg);

        Assert.True(Packs(cache, handler, pin).TryGetReferences("net10.0", out var dlls, out var reason), reason);

        Assert.Equal(["A.dll"], dlls.Select(Path.GetFileName));
        Assert.False(File.Exists(Path.Combine(entry, "ref", "net10.0", "stale.txt")));
        Assert.True(File.Exists(Path.Combine(entry, ReferencePacks.CompleteMarker)));
        Assert.Single(handler.Requests);
    }
}
