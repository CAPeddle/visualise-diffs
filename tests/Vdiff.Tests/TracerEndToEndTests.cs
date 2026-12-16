using System.Text.Json;
using Vdiff.Core.Cli;
using Vdiff.Core.Extraction;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Tests.Support;

namespace Vdiff.Tests;

/// <summary>
/// The tracer proof (D-09, synthetic repositories only): Fixture A is built by script, then
/// the pipeline is driven through the real sidecar.
/// </summary>
[Collection("sidecar")]
public class TracerEndToEndTests
{
    readonly SidecarFixture _sidecar;

    public TracerEndToEndTests(SidecarFixture sidecar) => _sidecar = sidecar;

    /// <summary>
    /// Fixture A. Base: class Gadget (public size() const and reset(), private count_), struct
    /// Legacy and a README. Head: size() returns long, reset() is gone, grow(int) is added,
    /// count_ is protected, Legacy is deleted, class Widget deriving from Gadget is added
    /// (constructor and destructor), the README is edited.
    /// </summary>
    static (string BaseId, string HeadId) BuildFixtureA(SyntheticRepo repo)
    {
        repo.Write("include/shop/gadget.h", """
            #pragma once
            namespace shop {
            class Gadget {
            public:
                int size() const;
                void reset();
            private:
                int count_;
            };
            }
            """.ReplaceLineEndings("\n") + "\n");
        repo.Write("include/shop/legacy.h", """
            #pragma once
            namespace shop {
            struct Legacy {
                int id;
            };
            }
            """.ReplaceLineEndings("\n") + "\n");
        repo.Write("README.md", "# Shop\n");
        var baseId = repo.Commit("base");

        repo.Write("include/shop/gadget.h", """
            #pragma once
            namespace shop {
            class Gadget {
            public:
                long size() const;
                void grow(int by);
            protected:
                int count_;
            };
            }
            """.ReplaceLineEndings("\n") + "\n");
        repo.Delete("include/shop/legacy.h");
        repo.Write("include/shop/widget.h", """
            #pragma once
            #include "gadget.h"
            namespace shop {
            class Widget : public Gadget {
            public:
                Widget();
                ~Widget();
            };
            }
            """.ReplaceLineEndings("\n") + "\n");
        repo.Write("README.md", "# Shop\n\nEdited.\n");
        var headId = repo.Commit("head");
        return (baseId, headId);
    }

    static void AssertFixtureADiff(DiffFile diff)
    {
        Assert.Equal("vdiff-diff/v1", diff.Schema);
        Assert.All(diff.Types, t => Assert.Equal("cpp", t.Language));
        Assert.Equal(
            ["class shop::Gadget", "class shop::Widget", "struct shop::Legacy"],
            diff.Types.Select(t => t.Id));

        var gadget = diff.Types[0];
        Assert.Equal("modified", gadget.State);
        Assert.Equal("include/shop/gadget.h", gadget.BaseFile);
        Assert.Equal("include/shop/gadget.h", gadget.HeadFile);
        Assert.Equal(["count_", "grow(int by)", "reset()", "size() const"], gadget.Members.Select(m => m.Key));
        Assert.Equal(["modified", "added", "removed", "modified"], gadget.Members.Select(m => m.State));
        Assert.Equal("private", gadget.Members[0].AccessBefore);
        Assert.Equal("protected", gadget.Members[0].AccessAfter);
        Assert.Equal("int size() const", gadget.Members[3].SignatureBefore);
        Assert.Equal("long size() const", gadget.Members[3].SignatureAfter);

        var widget = diff.Types[1];
        Assert.Equal("added", widget.State);
        Assert.Null(widget.BaseFile);
        Assert.Equal("include/shop/widget.h", widget.HeadFile);
        Assert.Equal(["Gadget"], widget.Bases.Added);
        Assert.Equal(["Widget()", "~Widget()"], widget.Members.Select(m => m.Key));
        Assert.All(widget.Members, m => Assert.Equal("added", m.State));

        var legacy = diff.Types[2];
        Assert.Equal("removed", legacy.State);
        Assert.Equal("include/shop/legacy.h", legacy.BaseFile);
        Assert.Null(legacy.HeadFile);
        Assert.Equal(["id"], legacy.Members.Select(m => m.Key));
        Assert.Equal("removed", legacy.Members[0].State);

        Assert.Equal(new TypeCounts(Added: 1, Removed: 1, Modified: 1, Renamed: 0, Unchanged: 0), diff.Summary.Types);
        Assert.Equal(new MemberCounts(Added: 3, Removed: 2, Modified: 2, Renamed: 0, BodyChanged: 0), diff.Summary.Members);
        Assert.Equal(new UnmodelledCounts(Base: 0, Head: 0), diff.Summary.Unmodelled);
        Assert.Empty(diff.Warnings);
    }

    static void AssertExtractionMetadata(ModelFile model, params string[] files)
    {
        Assert.Equal("vdiff-model/v1", model.Schema);
        var language = Assert.Single(model.Extraction.Languages);
        Assert.Equal("cpp", language.Language);
        Assert.Equal("cpp-ts", language.Extractor);
        Assert.Equal("syntax-only", language.Mode);
        Assert.Empty(language.MacrosBlanked);
        Assert.Equal(files, model.Files.Select(f => f.Path));
        Assert.All(model.Files, f => Assert.Equal(("cpp", "syntax-only"), (f.Language, f.Mode)));
        Assert.All(model.Files, f => Assert.Equal(0, f.ErrorNodes));
        Assert.Empty(model.Unmodelled);
    }

    [Fact]
    public void Pipeline_on_fixture_A_returns_the_expected_diff_through_the_real_sidecar()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildFixtureA(repo);
        var reader = new GitObjectReader(repo.RepoDir);
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);

        var result = TracerPipeline.Run(
            reader,
            new TreeExporter(repo.RepoDir),
            reader.ResolveCommit(baseId),
            reader.ResolveCommit(headId),
            workspace.Roots,
            [],
            [],
            [new CppExtractor(_sidecar.Command, SidecarLimits.Default)]);

        AssertFixtureADiff(result.Diff);
        AssertExtractionMetadata(result.Base, "include/shop/gadget.h", "include/shop/legacy.h");
        AssertExtractionMetadata(result.Head, "include/shop/gadget.h", "include/shop/widget.h");
        Assert.Equal(
            [new EdgeModel(
                EdgeKinds.Base, new TypeRef("cpp", "class shop::Widget"), new TypeRef("cpp", "class shop::Gadget"), "Gadget", null)],
            result.Head.Edges);
        Assert.Empty(result.Base.Edges);
        Assert.Equal(baseId, result.Meta.BaseCommit);
        Assert.Equal(headId, result.Meta.HeadCommit);
    }

    static void AssertRunMeta(RunMeta meta, string baseId, string headId)
    {
        Assert.Equal("vdiff-run-meta/v1", meta.Schema);
        Assert.Equal(baseId, meta.BaseCommit);
        Assert.Equal(headId, meta.HeadCommit);
        Assert.False(string.IsNullOrEmpty(meta.VdiffVersion));
        Assert.DoesNotContain('+', meta.VdiffVersion);
        // Every registered extractor is recorded, in registration order, whether or not a file reached it.
        Assert.Equal(["cpp-ts", "roslyn"], meta.Extractors.Select(e => e.Name));
        Assert.Equal(
            [new ToolVersion("tree-sitter", "0.27.0"), new ToolVersion("tree-sitter-cpp", "0.23.4")],
            meta.Extractors[0].Tools);
        var roslyn = Assert.Single(meta.Extractors[1].Tools);
        Assert.Equal("Microsoft.CodeAnalysis.CSharp", roslyn.Tool);
        Assert.False(string.IsNullOrEmpty(roslyn.Version));
    }

    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    static T ReadJson<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOptions)!;

    static int RunCli(string[] args, out string stdout, out string stderr, CliHooks? hooks = null)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var exit = CliApp.Run(args, outWriter, errWriter, hooks);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    [Fact]
    public void Cli_run_on_fixture_A_writes_every_output_file_and_leaves_the_repository_untouched()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildFixtureA(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunCli(
            ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir],
            out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(
            OutputWriter.FileNames.Order(StringComparer.Ordinal),
            Directory.GetFiles(repo.OutDir).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        // Written as UTF-8 without a byte-order mark and with LF line ends only.
        foreach (var file in Directory.GetFiles(repo.OutDir))
        {
            var bytes = File.ReadAllBytes(file);
            Assert.DoesNotContain((byte)'\r', bytes);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, file);
            Assert.Equal((byte)'\n', bytes[^1]);
        }

        var diff = ReadJson<DiffFile>(Path.Combine(repo.OutDir, "diff.json"));
        AssertFixtureADiff(diff);
        using (var diffJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo.OutDir, "diff.json"))))
        {
            Assert.False(diffJson.RootElement.TryGetProperty("base", out _));
            Assert.False(diffJson.RootElement.TryGetProperty("head", out _));
            Assert.Equal("vdiff-diff/v1", diffJson.RootElement.GetProperty("schema").GetString());
            Assert.All(diffJson.RootElement.GetProperty("types").EnumerateArray(), t => Assert.Equal("cpp", t.GetProperty("language").GetString()));
            Assert.Equal(0, diffJson.RootElement.GetProperty("packages").GetArrayLength());
            var edge = Assert.Single(diffJson.RootElement.GetProperty("edges").EnumerateArray());
            Assert.Equal(EdgeKinds.Base, edge.GetProperty("kind").GetString());
            Assert.Equal(States.Added, edge.GetProperty("state").GetString());
            Assert.Equal("Gadget", edge.GetProperty("to_name").GetString());
            Assert.Equal(new TypeRef("cpp", "class shop::Widget"), edge.GetProperty("from").Deserialize<TypeRef>(ReadOptions));
            Assert.Equal(new TypeRef("cpp", "class shop::Gadget"), edge.GetProperty("to").Deserialize<TypeRef>(ReadOptions));
            Assert.False(edge.TryGetProperty("to_before", out _));
            Assert.False(edge.TryGetProperty("to_after", out _));
            Assert.False(edge.TryGetProperty("via", out _));
            var edgeCounts = diffJson.RootElement.GetProperty("summary").GetProperty("edges");
            Assert.Equal(1, edgeCounts.GetProperty("added").GetInt32());
            foreach (var state in new[] { States.Removed, States.Modified, States.Renamed, States.Unchanged })
            {
                Assert.Equal(0, edgeCounts.GetProperty(state).GetInt32());
            }
        }

        var head = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "head.model.json"));
        AssertExtractionMetadata(head, "include/shop/gadget.h", "include/shop/widget.h");
        var baseModel = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "base.model.json"));
        AssertExtractionMetadata(baseModel, "include/shop/gadget.h", "include/shop/legacy.h");

        // The model holds no commit id and no tool version (D-04), and the tracer omits what it cannot
        // fill at type level (D-19): partial is false, access and files are absent.
        foreach (var name in new[] { "base.model.json", "head.model.json" })
        {
            using var modelJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo.OutDir, name)));
            var root = modelJson.RootElement;
            Assert.Equal("vdiff-model/v1", root.GetProperty("schema").GetString());
            Assert.False(root.TryGetProperty("commit", out _));
            var extraction = root.GetProperty("extraction");
            Assert.False(extraction.TryGetProperty("tree_sitter", out _));
            Assert.False(extraction.TryGetProperty("tree_sitter_cpp", out _));
            var types = root.GetProperty("types").EnumerateArray().ToList();
            Assert.NotEmpty(types);
            foreach (var type in types)
            {
                Assert.False(type.GetProperty("partial").GetBoolean());
                Assert.False(type.TryGetProperty("access", out _));
                Assert.False(type.TryGetProperty("files", out _));
            }
        }

        AssertRunMeta(ReadJson<RunMeta>(Path.Combine(repo.OutDir, OutputWriter.MetaFile)), baseId, headId);
        using (var meta = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo.OutDir, OutputWriter.MetaFile))))
        {
            Assert.False(meta.RootElement.TryGetProperty("edges", out _));
            Assert.False(meta.RootElement.TryGetProperty("summary", out _));
        }

        var mermaid = File.ReadAllText(Path.Combine(repo.OutDir, "summary.mmd"));
        Assert.StartsWith("classDiagram", mermaid);
        Assert.Contains(":::added", mermaid);
        Assert.Contains(":::removed", mermaid);
        Assert.Contains(":::modified", mermaid);
        Assert.Equal(3, mermaid.Split('\n').Count(l => l.TrimStart().StartsWith("classDef ", StringComparison.Ordinal)));
        Assert.Contains("[added]", mermaid);
        Assert.Contains("[removed]", mermaid);
        Assert.Contains("[modified]", mermaid);

        var html = File.ReadAllText(Path.Combine(repo.OutDir, "report.html"));
        Assert.Contains("shop::Widget", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http", html, StringComparison.OrdinalIgnoreCase);

        // The whole sandbox (work tree and .git) and every git-visible state are as they were.
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }

    [Fact]
    public void Phase5_member_rename_real_pipeline()
    {
        const string path = "value.cpp";
        var original = """
            struct Value {
                int read(int value) const {
                    return value;
                }
                int read(double value) const {
                    return static_cast<int>(value);
                }
                void reset();
            };
            """.ReplaceLineEndings("\n") + "\n";

        using var repo = new SyntheticRepo();
        repo.Write(path, original);
        var baseId = repo.Commit("base");
        repo.Write(path, original.Replace("int read(int value)", "int view(int value)", StringComparison.Ordinal));
        var headId = repo.Commit("head");

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);
        var entry = Assert.Single(changes.Entries);
        Assert.Equal(new Hunk(2, 1, 2, 1), Assert.Single(changes.HunksFor(entry)));
        Assert.Equal(0, RunCli(["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], out _, out var stderr));
        Assert.Empty(stderr);

        var diff = ReadJson<DiffFile>(Path.Combine(repo.OutDir, "diff.json"));
        Assert.Equal(new MemberCounts(0, 0, 0, 1, 0), diff.Summary.Members);
        var type = Assert.Single(diff.Types);
        Assert.Equal(("struct Value", States.Modified), (type.Id, type.State));
        var member = Assert.Single(type.Members);
        Assert.Equal(("view(int value) const", States.Renamed, "read(int value) const"),
            (member.Key, member.State, member.RenamedFromKey));
        Assert.Equal("int read(int value) const", member.SignatureBefore);
        Assert.Equal("int view(int value) const", member.SignatureAfter);
    }

    [Fact]
    public void Phase5_edge_real_resolution_change()
    {
        using var repo = new SyntheticRepo();
        const string path = "types.h";
        const string source = "namespace one { struct Base {}; }\nstruct Carrier : Base {};\n";
        repo.Write(path, source);
        var baseId = repo.Commit("base");
        repo.Write(path, source + "namespace two { struct Base {}; }\n");
        var headId = repo.Commit("head");

        Assert.Equal(0, RunCli(["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], out _, out var stderr));
        Assert.Empty(stderr);

        var oldTarget = new TypeRef(Languages.Cpp, "struct one::Base");
        var owner = new TypeRef(Languages.Cpp, "struct Carrier");
        var before = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "base.model.json"));
        var after = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "head.model.json"));
        Assert.Contains(before.Types, t => (t.Language, t.Id) == (oldTarget.Language, oldTarget.Id));
        Assert.Equal(new EdgeModel(EdgeKinds.Base, owner, oldTarget, "Base", null), Assert.Single(before.Edges));
        Assert.Equal(new EdgeModel(EdgeKinds.Base, owner, null, "Base", null), Assert.Single(after.Edges));
        Assert.Equal(["struct Carrier", "struct one::Base", "struct two::Base"], after.Types.Select(t => t.Id));

        var diff = ReadJson<DiffFile>(Path.Combine(repo.OutDir, "diff.json"));
        Assert.Equal(new EdgeCounts(0, 0, 1, 0, 0), diff.Summary.Edges);
        Assert.Equal(new EdgeDiff(EdgeKinds.Base, owner, null, oldTarget, null, "Base", null, States.Modified), Assert.Single(diff.Edges));
        Assert.Equal(new TypeCounts(1, 0, 0, 0, 2), diff.Summary.Types);
        Assert.Equal("struct two::Base", Assert.Single(diff.Types).Id);

        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo.OutDir, "diff.json")));
        var wire = Assert.Single(document.RootElement.GetProperty("edges").EnumerateArray());
        Assert.False(wire.TryGetProperty("to", out _));
        Assert.False(wire.TryGetProperty("to_after", out _));
        Assert.Equal(oldTarget, wire.GetProperty("to_before").Deserialize<TypeRef>(ReadOptions));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Phase5_body_cpp_inline_comment(bool insideMember)
    {
        const string path = "value.cpp";
        const string original = """
            // Outside before
            struct Value {
                int read() const {
                    // Inside before
                    return 1;
                }
                int other() const {
                    return 2;
                }
            };
            """;

        using var repo = new SyntheticRepo();
        repo.Write(path, original.ReplaceLineEndings("\n") + "\n");
        var baseId = repo.Commit("base");
        var marker = insideMember ? "Inside" : "Outside";
        repo.Write(path, original.ReplaceLineEndings("\n").Replace($"{marker} before", $"{marker} after", StringComparison.Ordinal) + "\n");
        var headId = repo.Commit("head");

        var exit = RunCli(["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], out _, out var stderr);
        Assert.True(exit == 0, stderr);
        Assert.Equal("", stderr);

        var before = Assert.Single(ReadJson<ModelFile>(Path.Combine(repo.OutDir, "base.model.json")).Types);
        var after = Assert.Single(ReadJson<ModelFile>(Path.Combine(repo.OutDir, "head.model.json")).Types);
        Assert.Equal("struct Value", before.Id);
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(["other() const", "read() const"], before.Members.Select(m => m.Key));
        Assert.Equal(before.Members.Select(m => m.Key), after.Members.Select(m => m.Key));

        var diff = ReadJson<DiffFile>(Path.Combine(repo.OutDir, "diff.json"));
        Assert.Equal(insideMember ? 1 : 0, diff.Summary.Members.BodyChanged);
        Assert.Equal(insideMember ? 0 : 1, diff.Summary.Types.Unchanged);
        if (!insideMember)
        {
            Assert.Empty(diff.Types);
            return;
        }

        var type = Assert.Single(diff.Types);
        Assert.Equal((after.Id, "modified", path, path), (type.Id, type.State, type.BaseFile, type.HeadFile));
        Assert.Equal(1, diff.Summary.Types.Modified);
        var member = Assert.Single(type.Members);
        Assert.Equal(("read() const", "body-changed"), (member.Key, member.State));
        Assert.Equal(before.Members[1].Access, member.AccessBefore);
        Assert.Equal(after.Members[1].Access, member.AccessAfter);
        Assert.Equal(before.Members[1].Signature, member.SignatureBefore);
        Assert.Equal(after.Members[1].Signature, member.SignatureAfter);
        Assert.Equal(member.SignatureBefore, member.SignatureAfter);
        Assert.Equal(before.Members[1].Modifiers, member.ModifiersBefore);
        Assert.Equal(after.Members[1].Modifiers, member.ModifiersAfter);
    }

    [Theory]
    [InlineData("comment", 4, 1, 4, 1, true)]
    [InlineData("insert", 4, 0, 5, 1, true)]
    [InlineData("delete", 5, 1, 4, 0, true)]
    [InlineData("move", 4, 1, 4, 1, true)]
    [InlineData("whitespace", 0, 0, 0, 0, false)]
    [InlineData("out-of-line", 2, 1, 2, 1, false)]
    public void Phase5_body_git_controls(string edit, int oldStart, int oldCount, int newStart, int newCount, bool overlaps)
    {
        const string header = "include/value.h";
        const string source = "native/value.cpp";
        const string body = """
            struct Value {
                int before;
                int read() const {
                    // before
                    return 1;
                }
                int after;
            };
            """;

        var original = body.ReplaceLineEndings("\n") + "\n";
        var inserted = original.Replace("// before\n", "// before\n        // inserted\n", StringComparison.Ordinal);
        using var repo = new SyntheticRepo();
        if (edit == "out-of-line")
        {
            repo.Write(header, "struct Value { int read() const; };\n");
            repo.Write(source, "#include \"value.h\"\nint Value::read() const { return 1; }\n");
        }
        else
        {
            repo.Write(header, edit == "delete" ? inserted : original);
        }

        var baseId = repo.Commit("base");
        var oldPath = edit == "out-of-line" ? source : header;
        var newPath = edit == "move" ? "moved/value.h" : oldPath;
        if (edit == "move")
        {
            repo.Delete(oldPath);
        }

        repo.Write(newPath, edit switch
        {
            "comment" or "move" => original.Replace("// before", "// after", StringComparison.Ordinal),
            "insert" => inserted,
            "delete" => original,
            "whitespace" => original.Replace("        return 1;", "            return 1;", StringComparison.Ordinal),
            "out-of-line" => "#include \"value.h\"\nint Value::read() const { return 2; }\n",
            _ => throw new ArgumentOutOfRangeException(nameof(edit)),
        });
        var headId = repo.Commit("head");
        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);
        var entry = Assert.Single(changes.Entries);
        Assert.Equal((oldPath, newPath), (entry.BasePath, entry.Path));
        Assert.Equal((SideKind.Regular, SideKind.Regular), (entry.BaseKind, entry.HeadKind));
        Assert.NotNull(entry.BaseOid);
        Assert.NotNull(entry.HeadOid);
        Assert.NotEqual(entry.BaseOid, entry.HeadOid);
        if (oldCount == 0 && newCount == 0)
        {
            Assert.Empty(changes.Hunks);
        }
        else
        {
            var file = Assert.Single(changes.Hunks);
            Assert.Equal((entry.BaseOid, entry.HeadOid), (file.BaseOid, file.HeadOid));
            Assert.Equal([new Hunk(oldStart, oldCount, newStart, newCount)], file.Hunks);
        }

        var exit = RunCli(["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], out _, out var stderr);
        Assert.Equal((0, ""), (exit, stderr));
        var diff = ReadJson<DiffFile>(Path.Combine(repo.OutDir, "diff.json"));
        Assert.Equal(new MemberCounts(0, 0, 0, 0, overlaps ? 1 : 0), diff.Summary.Members);
        if (!overlaps)
        {
            Assert.Empty(diff.Types);
            Assert.Equal(edit == "whitespace" ? 1 : 0, diff.Summary.Types.Unchanged);
            return;
        }

        var changed = Assert.Single(diff.Types);
        Assert.Equal(("struct Value", States.Modified, oldPath, newPath), (changed.Id, changed.State, changed.BaseFile, changed.HeadFile));
        var member = Assert.Single(changed.Members);
        Assert.Equal(("read() const", States.BodyChanged), (member.Key, member.State));
    }

    [Theory]
    [InlineData(false, Modes.Semantic)]
    [InlineData(true, Modes.SyntaxOnly)]
    public void Phase5_body_csharp_partial_declarations(bool forceSyntaxOnly, string mode)
    {
        const string primaryPath = "src/Split/A.cs";
        const string implementationPath = "src/Split/B.cs";
        const string primary = """
            // Base context outside declarations
            namespace Demo;
            partial class Split
            {
                partial void Update();
                int Keep()
                {
                    return 2;
                }
            }
            """;
        const string implementation = """
            namespace Demo;
            partial class Split
            {
                async partial void Update()
                {
                    // Before update
                    await System.Threading.Tasks.Task.Yield();
                }
                int Duplicate() { return 1; }
                int Duplicate()
                {
                    // Before second declaration
                    return 2;
                }
            }
            """;

        using var repo = new SyntheticRepo();
        repo.Write("src/Split/Split.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
            </Project>
            """);
        repo.Write(primaryPath, primary.ReplaceLineEndings("\n") + "\n");
        repo.Write(implementationPath, implementation.ReplaceLineEndings("\n") + "\n");
        var baseId = repo.Commit("base");
        // The harmless primary-file edit keeps both parts in scope even when only changed files are walked.
        repo.Write(primaryPath, primary.ReplaceLineEndings("\n").Replace("Base context", "Head context", StringComparison.Ordinal) + "\n");
        repo.Write(implementationPath, "// Head-only line\n" +
            implementation.ReplaceLineEndings("\n").Replace("Before ", "After ", StringComparison.Ordinal) + "\n");
        var headId = repo.Commit("head");
        var hooks = new CliHooks(GetEnvironmentVariable: name => name == BudgetSettings.SoftVariable && forceSyntaxOnly
            ? "0"
            : Environment.GetEnvironmentVariable(name));

        var exit = RunCli(["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], out _, out var stderr, hooks);
        Assert.True(exit == 0, stderr);
        Assert.Equal("", stderr);

        foreach (var modelFile in new[] { "base.model.json", "head.model.json" })
        {
            var path = Path.Combine(repo.OutDir, modelFile);
            var model = ReadJson<ModelFile>(path);
            Assert.Equal([primaryPath, implementationPath], model.Files.Select(f => f.Path));
            Assert.All(model.Files, f => Assert.Equal(mode, f.Mode));
            var type = Assert.Single(model.Types);
            Assert.Equal(("class Demo.Split", primaryPath, true), (type.Id, type.File, type.Partial));
            Assert.Equal([primaryPath, implementationPath], type.Files);
            Assert.Equal([$"Duplicate()#{primaryPath}", $"Duplicate()#{primaryPath}@2", "Keep()", "Update()"], type.Members.Select(m => m.Key));
            var member = type.Members.Single(m => m.Key == "Update()");
            var memberStart = primary.ReplaceLineEndings("\n").IndexOf("partial void Update();", StringComparison.Ordinal);
            Assert.Equal(new SourceSpan(memberStart, memberStart + "partial void Update();".Length, 5, 5), member.Span);
            Assert.Equal("void Update()", member.Signature);
            Assert.Equal(["async", "partial"], member.Modifiers);
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var members = json.RootElement.GetProperty("types")[0].GetProperty("members");
            Assert.All(members.EnumerateArray(), m => Assert.Equal(
                ["access", "key", "kind", "modifiers", "name", "signature", "span"],
                m.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
        }

        var diff = ReadJson<DiffFile>(Path.Combine(repo.OutDir, "diff.json"));
        Assert.Equal(new MemberCounts(0, 0, 0, 0, 2), diff.Summary.Members);
        var changed = Assert.Single(diff.Types);
        Assert.Equal(("class Demo.Split", "modified", primaryPath, primaryPath), (changed.Id, changed.State, changed.BaseFile, changed.HeadFile));
        Assert.Equal([($"Duplicate()#{primaryPath}@2", "body-changed"), ("Update()", "body-changed")], changed.Members.Select(m => (m.Key, m.State)));
    }

    [Fact]
    public void Cli_refuses_an_out_directory_inside_the_repository()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildFixtureA(repo);
        var before = RepoSnapshot.Take(repo.Root);

        foreach (var inside in new[] { Path.Combine(repo.RepoDir, "results"), Path.Combine(repo.RepoDir, ".git", "vdiff"), repo.RepoDir })
        {
            var exit = RunCli(
                ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", inside],
                out _, out var stderr);

            Assert.Equal(1, exit);
            Assert.StartsWith("vdiff: ", stderr);
            Assert.Contains("--out must not lie inside the analysed repository", stderr);
        }

        Assert.False(Directory.Exists(Path.Combine(repo.RepoDir, "results")));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root));
    }

    [Fact]
    public void The_canonical_files_hold_neither_commit_id_nor_a_tool_version()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildFixtureA(repo);

        var exit = RunCli(
            ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir],
            out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(4, OutputWriter.CanonicalFileNames.Count);
        foreach (var name in OutputWriter.CanonicalFileNames)
        {
            var text = File.ReadAllText(Path.Combine(repo.OutDir, name));
            Assert.DoesNotContain(baseId, text, StringComparison.Ordinal);
            Assert.DoesNotContain(headId, text, StringComparison.Ordinal);
            Assert.DoesNotContain("0.27.0", text, StringComparison.Ordinal);
        }
    }
}
