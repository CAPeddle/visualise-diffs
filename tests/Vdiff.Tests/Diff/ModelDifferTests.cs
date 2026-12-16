using Vdiff.Core;
using Vdiff.Core.Config;
using Vdiff.Core.Diff;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;

namespace Vdiff.Tests.Diff;

/// <summary>The differ on hand-built models: no repository, no sidecar, no process (D-07, TRC-02).</summary>
public class ModelDifferTests
{
    static MemberModel M(string key, string access = "public", string? signature = null, int start = 0, string[]? modifiers = null)
    {
        var name = key.Contains('(') ? key[..key.IndexOf('(', StringComparison.Ordinal)] : key;
        return new MemberModel(key, name, key.Contains('(') ? "method" : "field", access, modifiers ?? [], signature ?? "int " + key,
            new SourceSpan(start, start + 5, 1, 1));
    }

    static TypeModel T(string fqn, string kind = "class", string file = "a.h", int start = 0, string[]? bases = null, IReadOnlyList<MemberModel>? members = null,
        string language = Languages.Cpp)
    {
        var cut = fqn.LastIndexOf("::", StringComparison.Ordinal);
        return new TypeModel(
            language, kind + " " + fqn, fqn, kind, cut < 0 ? fqn : fqn[(cut + 2)..], cut < 0 ? "" : fqn[..cut],
            null, false, file, null, [], bases ?? [], new SourceSpan(start, start + 100, 1, 9), members ?? []);
    }

    static ModelFileEntry Entry(string path, int errorNodes) =>
        new(path, Languages.Cpp, Modes.SyntaxOnly, null, errorNodes);

    static ModelFile Model(IEnumerable<TypeModel> types, IReadOnlyList<UnmodelledEntry>? unmodelled = null,
        IReadOnlyList<ModelFileEntry>? files = null, IReadOnlyList<string>? duplicates = null) =>
        new(
            ModelFile.SchemaName,
            new ExtractionInfo([new LanguageExtraction(Languages.Cpp, "cpp-ts", Modes.SyntaxOnly, null, null, [])]),
            files ?? [], unmodelled ?? [], [.. types], [], duplicates ?? []);

    static DiffFile Diff(IEnumerable<TypeModel> before, IEnumerable<TypeModel> after) =>
        ModelDiffer.Diff(Model(before), Model(after));

    static MemberModel Declaration(string name, string key, string kind, string signature) =>
        M(key, signature: signature) with { Name = name, Kind = kind };

    [Fact]
    public void Phase5_member_rename_matching_reports_both_sides_of_a_unique_field()
    {
        var old = T("A", members: [M("drop", access: "private", modifiers: ["static"])]);
        var next = T("A", members: [M("add", modifiers: ["const"])]);

        var diff = Diff([old], [next]);

        var type = Assert.Single(diff.Types);
        Assert.Equal(States.Modified, type.State);
        Assert.Equal(new MemberCounts(0, 0, 0, 1, 0), diff.Summary.Members);
        var member = Assert.Single(type.Members);
        Assert.Equal(("add", "add", States.Renamed, "drop"), (member.Key, member.Name, member.State, member.RenamedFromKey));
        Assert.Equal(("private", "public", "int drop", "int add"),
            (member.AccessBefore, member.AccessAfter, member.SignatureBefore, member.SignatureAfter));
        Assert.Equal(["static"], member.ModifiersBefore);
        Assert.Equal(["const"], member.ModifiersAfter);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Phase5_member_rename_matching_does_not_guess_ambiguous_pairs(bool beforeAmbiguous)
    {
        var before = T("A", members: beforeAmbiguous ? [M("old"), M("other_old")] : [M("old")]);
        var after = T("A", members: beforeAmbiguous ? [M("next")] : [M("next"), M("other_next")]);

        var diff = Diff([before], [after]);

        Assert.Equal(new MemberCounts(after.Members.Count, before.Members.Count, 0, 0, 0), diff.Summary.Members);
        Assert.Equal(OutputWriter.Serialize(diff), OutputWriter.Serialize(Diff(
            [before with { Members = [.. before.Members.Reverse()] }], [after with { Members = [.. after.Members.Reverse()] }])));
    }

    [Fact]
    public void Phase5_member_rename_matching_consumes_exact_keys_and_never_trades_across_owners()
    {
        var old = T("A", members: [M("keep"), M("old")]);
        var next = T("A", members: [M("keep", signature: "long keep"), M("next")]);

        var diff = Diff([old, T("B", members: [M("from_b")]), T("C")],
            [next, T("B"), T("C", members: [M("to_c")])]);

        Assert.Equal(new MemberCounts(1, 1, 1, 1, 0), diff.Summary.Members);
        Assert.Equal([("keep", States.Modified), ("next", States.Renamed)], diff.Types[0].Members.Select(m => (m.Key, m.State)));
        Assert.Equal(States.Removed, Assert.Single(diff.Types[1].Members).State);
        Assert.Equal(States.Added, Assert.Single(diff.Types[2].Members).State);
    }

    [Theory]
    [InlineData("int Next(int value)", "Next(int value)", true)]
    [InlineData("long Next(int value)", "Next(int value)", false)]
    [InlineData("int Next(long value)", "Next(long value)", false)]
    [InlineData("int Next(int value) const", "Next(int value) const", false)]
    [InlineData("Next", "Next(int value)", false)]
    public void Phase5_member_rename_matching_preserves_native_signature_compatibility(string signature, string key, bool same)
    {
        var before = T("A", members: [Declaration("Old", "Old(int value)", "method", "int Old(int value)")]);
        var after = T("A", members: [Declaration("Next", key, "method", signature)]);

        Assert.Equal(same ? new MemberCounts(0, 0, 0, 1, 0) : new MemberCounts(1, 1, 0, 0, 0),
            Diff([before], [after]).Summary.Members);
    }

    [Theory]
    [InlineData("IBox", "<,>", "<T, U>", true)]
    [InlineData("IBox", "<>", "<T>", false)]
    [InlineData("IElse", "<,>", "<T, U>", false)]
    public void Phase5_member_rename_matching_respects_csharp_arity_and_explicit_interface(
        string interfaceName, string arity, string parameters, bool same)
    {
        var before = T("A", language: Languages.CSharp, members:
            [Declaration("IBox.Old", "IBox.Old<,>(int i)", "method", "string IBox.Old<T, U>(int i)")]);
        var after = T("A", language: Languages.CSharp, members:
            [Declaration(interfaceName + ".Next", $"{interfaceName}.Next{arity}(int i)", "method", $"string {interfaceName}.Next{parameters}(int i)")]);

        Assert.Equal(same ? new MemberCounts(0, 0, 0, 1, 0) : new MemberCounts(1, 1, 0, 0, 0),
            Diff([before], [after]).Summary.Members);
    }

    [Fact]
    public void Phase5_member_rename_matching_handles_cpp_constructors_and_nested_parameter_literals()
    {
        const string args = """(Arg x = wrap(read(")"), std::array<int, 2>{1, 2}))""";
        var before = T("Old", members:
        [
            Declaration("Old", "Old(int value)", "constructor", "explicit Old(int value)"),
            Declaration("read", "read" + args + " const", "method", "template <class T> auto read" + args + " const -> Old*"),
            M("keep"),
        ]);
        var after = T("Next", members:
        [
            Declaration("Next", "Next(int value)", "constructor", "explicit Next(int value)"),
            Declaration("view", "view" + args + " const", "method", "template <class T> auto view" + args + " const -> Old*"),
            M("keep"),
        ]);

        var diff = ModelDiffer.Diff(WithLocations([before]), WithLocations([after]), new ChangeSet([], [], [], false, []),
            TypeRenameProfile.Default with { ThresholdMilli = 600 });

        var type = Assert.Single(diff.Types);
        Assert.Equal(States.Renamed, type.State);
        Assert.Equal(600, type.Rename?.ScoreMilli);
        Assert.Equal([("Next(int value)", "Old(int value)"), ("view" + args + " const", "read" + args + " const")],
            type.Members.Select(m => (m.Key, m.RenamedFromKey)));
        Assert.All(type.Members, m => Assert.Equal(States.Renamed, m.State));
    }

    [Theory]
    [InlineData(199, false)]
    [InlineData(200, true)]
    [InlineData(201, true)]
    public void Phase5_type_rename_matching_threshold_boundaries(int shared, bool accepted)
    {
        var members = Enumerable.Range(0, 500).Select(i => M($"m{i}")).ToArray();
        var before = T("ns::Old", bases: ["OldBase"], members: members);
        var after = T("ns::New", bases: ["NewBase"], members: members[..shared]);

        var diff = Diff([before], [after]);

        if (!accepted)
        {
            Assert.Equal(new TypeCounts(1, 1, 0, 0, 0), diff.Summary.Types);
            return;
        }

        var rename = Assert.Single(diff.Types);
        Assert.Equal(new TypeCounts(0, 0, 0, 1, 0), diff.Summary.Types);
        Assert.Equal((after.Id, after.Fqn, States.Renamed, before.File, after.File),
            (rename.Id, rename.Fqn, rename.State, rename.BaseFile, rename.HeadFile));
        Assert.Equal(new RenameSource(before.Id, before.Fqn), rename.RenamedFrom);
        Assert.Equal(new RenameScore(400 + shared, new MemberJaccard(shared, 500), true, true, false), rename.Rename);
        Assert.Equal(["OldBase"], rename.Bases.Removed);
        Assert.Equal(["NewBase"], rename.Bases.Added);
        Assert.Equal(500 - shared, diff.Summary.Members.Removed);
    }

    [Fact]
    public void Phase5_type_rename_matching_compares_distinct_ordinals_and_floors_the_fraction()
    {
        var before = T("ns::Old", bases: ["A", "B", "A"], members: [M("x()"), M("x(int)"), M("Y")]);
        var after = T("ns::New", bases: ["B", "A"], members: [M("x(double)"), M("y")]);

        var rename = Assert.Single(Diff([before], [after]).Types);

        Assert.Equal(new RenameScore(666, new MemberJaccard(1, 3), true, true, true), rename.Rename);
        Assert.Empty(rename.Bases.Removed);
        Assert.Empty(rename.Bases.Added);
        var zeroUnion = ModelDiffer.Diff(WithLocations([before with { Members = [] }]),
            WithLocations([after with { Members = [] }]), new ChangeSet([], [], [], false, []),
            TypeRenameProfile.Default with { ThresholdMilli = 500 });
        Assert.Equal(new RenameScore(500, new MemberJaccard(0, 0), true, true, true), Assert.Single(zeroUnion.Types).Rename);
        Assert.Equal(499, TypeRenameMatcher.ScoreMilli(TypeRenameProfile.Default, int.MaxValue - 1, int.MaxValue,
            sameFile: false, sameNamespace: false, sameBases: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Phase5_type_rename_matching_rejects_ties_from_either_side(bool beforeTie)
    {
        var old = T("Old", members: [M("x")]);
        var next = T("New", members: [M("x")]);
        TypeModel[] before = beforeTie ? [old] : [old, old with { Id = "class OtherOld", Fqn = "OtherOld" }];
        TypeModel[] after = beforeTie ? [next, next with { Id = "class OtherNew", Fqn = "OtherNew" }] : [next];

        Assert.Equal(new TypeCounts(after.Length, before.Length, 0, 0, 0), Diff(before, after).Summary.Types);
    }

    [Fact]
    public void Phase5_type_rename_matching_uses_mutual_bests_without_retry_or_input_order()
    {
        TypeModel[] before = [T("OldBest", members: [M("a"), M("b"), M("c")]), T("OldOther", members: [M("b"), M("c")])];
        TypeModel[] after = [T("NewBest", members: [M("a"), M("b"), M("c")]), T("NewOther", members: [M("a"), M("c")])];

        var diff = Diff(before, after);

        var rename = Assert.Single(diff.Types, t => t.State == States.Renamed);
        Assert.Equal(("NewBest", "OldBest", 1000), (rename.Fqn, rename.RenamedFrom?.Fqn, rename.Rename?.ScoreMilli));
        Assert.Equal(new TypeCounts(1, 1, 0, 1, 0), diff.Summary.Types);
        Assert.Equal(OutputWriter.Serialize(diff), OutputWriter.Serialize(Diff(before.Reverse(), after.Reverse())));
    }

    [Fact]
    public void Phase5_type_rename_matching_handles_a_large_unmatched_pool_and_fails_closed_over_budget()
    {
        static IEnumerable<TypeModel> Candidates(string prefix, int count) =>
            Enumerable.Range(0, count).Select(i => T($"{prefix}{i}", members: [M(i == 0 ? "shared" : $"{prefix}{i}")]));

        var diff = Diff(Candidates("Old", 512), Candidates("New", 512));

        Assert.Equal(new TypeCounts(511, 511, 0, 1, 0), diff.Summary.Types);
        Assert.Equal("New0", Assert.Single(diff.Types, t => t.State == States.Renamed).Fqn);
        var failure = Assert.Throws<VdiffException>(() => Diff(Candidates("Old", 6000), Candidates("New", 6000)));
        Assert.Equal("type rename comparison exceeded its work limit", failure.Message);
    }

    [Fact]
    public void Phase5_type_rename_matching_reserves_exact_keys_and_separates_language_and_kind()
    {
        var exact = T("Exact", members: [M("q")]);
        var old = T("Old", members: [M("x")]);
        var replacement = exact with { Members = old.Members };
        var otherLanguage = T("NewManaged", language: Languages.CSharp, members: old.Members);
        var otherKind = T("NewStruct", kind: "struct", members: old.Members);

        var diff = Diff([exact, old], [replacement, otherLanguage, otherKind]);

        Assert.Equal(new TypeCounts(2, 1, 1, 0, 0), diff.Summary.Types);
        Assert.Contains(diff.Types, t => t.Id == exact.Id && t.State == States.Modified);
    }

    [Theory]
    [InlineData("a.h", 20, true)]
    [InlineData("b.h", 20, false)]
    [InlineData("a.h", 150, false)]
    public void Phase5_type_rename_matching_native_scope_requires_a_containing_declaration(
        string oldOwnerFile, int oldInnerStart, bool sameNamespace)
    {
        var oldOwner = T("ns::A", file: oldOwnerFile);
        var newOwner = T("ns::B", start: 200);
        var old = T("ns::A::Old", start: oldInnerStart, members: [M("x")]) with
        {
            Span = new SourceSpan(oldInnerStart, oldInnerStart + 10, 3, 5),
        };
        var next = T("ns::B::New", start: 220, members: [M("x")]) with { Span = new SourceSpan(220, 230, 3, 5) };

        var rename = Assert.Single(Diff([oldOwner, newOwner, old], [oldOwner, newOwner, next]).Types);

        Assert.Equal(new RenameScore(sameNamespace ? 1000 : 800, new MemberJaccard(1, 1), true, sameNamespace, true), rename.Rename);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void Phase5_type_rename_matching_uses_actual_namespaces_and_nonprimary_file_evidence(
        bool sameFile, bool reversedPair, bool expectedFileMatch)
    {
        var old = T("ns.A.Old", file: "a.cs", language: Languages.CSharp, members: [M("x")]) with
        {
            Scope = "ns.A", Partial = true, Files = ["a.cs", "old-part.cs"],
        };
        var next = T("ns.B.New", file: "b.cs", language: Languages.CSharp, members: [M("x")]) with
        {
            Scope = "ns.B", Partial = true, Files = ["b.cs", sameFile ? "old-part.cs" : "new-part.cs"],
        };
        var before = WithLocations([old]) with
        {
            Namespaces = new Dictionary<(string, string), string> { [(Languages.CSharp, old.Id)] = "ns" },
        };
        var after = WithLocations([next]) with
        {
            Namespaces = new Dictionary<(string, string), string> { [(Languages.CSharp, next.Id)] = "ns" },
        };
        RenamePair[] pairs = sameFile ? [] :
            [reversedPair ? new("new-part.cs", "old-part.cs", 100) : new("old-part.cs", "new-part.cs", 51)];

        var rename = Assert.Single(ModelDiffer.Diff(before, after, new ChangeSet([], pairs, [], false, [])).Types);

        Assert.Equal(new RenameScore(expectedFileMatch ? 1000 : 800, new MemberJaccard(1, 1), expectedFileMatch, true, true), rename.Rename);
        Assert.Equal(("a.cs", "b.cs"), (rename.BaseFile, rename.HeadFile));
    }

    static BuiltModel WithLocations(IEnumerable<TypeModel> types)
    {
        var model = Model(types);
        var locations = model.Types
            .SelectMany(t => t.Members.Select(m => (Key: (t.Language, t.Id, m.Key), Value: new MemberDeclaration(t.File, m.Span))))
            .ToDictionary(e => e.Key, e => (IReadOnlyList<MemberDeclaration>)new[] { e.Value });
        return new BuiltModel(model, locations, new Dictionary<(string Language, string TypeId), string>());
    }

    sealed class CountedHunkList(IReadOnlyList<FileHunks> records) : IReadOnlyList<FileHunks>
    {
        public int Visits { get; private set; }
        public int Count => records.Count;

        public FileHunks this[int index]
        {
            get
            {
                Visits++;
                return records[index];
            }
        }

        public IEnumerator<FileHunks> GetEnumerator()
        {
            for (var index = 0; index < records.Count; index++)
            {
                yield return this[index];
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void Phase5_body_hunk_index_is_single_pass()
    {
        static ChangeEntry Entry(string path, string? before, string? after, string? oldPath = null) =>
            new(path, oldPath, before is null ? SideKind.Absent : SideKind.Regular,
                after is null ? SideKind.Absent : SideKind.Regular, before, after, null);

        static TypeModel At(string name, string file, int line) =>
            T(name, file: file, members: [M("f()") with { Span = new SourceSpan(0, 5, line, line) }]);

        var witnesses = new (string Name, string Base, string Head, int OldLine, int NewLine)[]
        {
            ("Moved", "old.cpp", "new.cpp", 2, 8),
            ("TwoPaths", "shared.cpp", "shared.cpp", 8, 5),
            ("Union", "union.cpp", "union.cpp", 12, 12),
            ("DeletedLines", "deleted.cpp", "other.cpp", 10, 7),
            ("InsertedLines", "other.cpp", "inserted.cpp", 7, 10),
            ("WideRange", "wide.cpp", "wide.cpp", int.MaxValue, 7),
            ("LaterDuplicate", "old.cpp", "new.cpp", 9, 9),
            ("EmptyFirst", "empty.cpp", "empty.cpp", 1, 1),
            ("ReversedPair", "reverse.cpp", "reverse.cpp", 2, 5),
            ("PartialPair", "partial.cpp", "partial.cpp", 2, 5),
            ("WrongPathCase", "SHARED.cpp", "SHARED.cpp", 2, 5),
            ("ZeroSide", "inserted.cpp", "other.cpp", 7, 7),
        };
        var before = WithLocations(witnesses.Select(w => At(w.Name, w.Base, w.OldLine)));
        var after = WithLocations(witnesses.Select(w => At(w.Name, w.Head, w.NewLine)));

        var entries = Enumerable.Range(0, 256)
            .SelectMany(i => new[] { Entry($"late{i}.cpp", "a", "b"), Entry($"missing{i}.cpp", "a", $"absent{i}") })
            .Concat([
                Entry("new.cpp", "a", "b", "old.cpp"), Entry("shared.cpp", "a", "b"),
                Entry("union.cpp", "a", "b"), Entry("union.cpp", "c", "d"),
                Entry("empty.cpp", "e", "f"), Entry("reverse.cpp", "b", "a"), Entry("partial.cpp", "a", "x"),
                Entry("deleted.cpp", "removed", null), Entry("inserted.cpp", null, "added"),
                Entry("wide.cpp", "g", "h"),
            ]).ToArray();
        var records = Enumerable.Range(0, 128)
            .Select(i => new FileHunks($"old{i}", $"new{i}", [new Hunk(1, 1, 1, 1)]))
            .Concat([
                new FileHunks("e", "f", []),
                new FileHunks("e", "f", [new Hunk(1, 1, 1, 1)]),
                new FileHunks("removed", null, [new Hunk(10, 1, 7, 0)]),
                new FileHunks(null, "added", [new Hunk(7, 0, 10, 1)]),
                new FileHunks("c", "d", [new Hunk(12, 1, 12, 1)]),
                new FileHunks("g", "h", [new Hunk(int.MaxValue - 1, 4, 7, 0)]),
                new FileHunks("a", "b", [new Hunk(2, 1, 5, 1)]),
                new FileHunks("a", "b", [new Hunk(9, 1, 9, 1)]),
            ]).ToArray();

        var counted = new CountedHunkList(records);
        var changes = new ChangeSet(entries, [], [], false, counted);
        var diff = ModelDiffer.Diff(before, after, changes);
        Assert.Equal(records.Length, counted.Visits);
        Assert.Equal(["DeletedLines", "InsertedLines", "Moved", "TwoPaths", "Union", "WideRange"], diff.Types.Select(t => t.Fqn));
        Assert.All(diff.Types, t =>
        {
            Assert.Equal(States.Modified, t.State);
            var member = Assert.Single(t.Members);
            Assert.Equal(("f()", States.BodyChanged), (member.Key, member.State));
        });
        Assert.Equal(new TypeCounts(0, 0, 6, 0, 6), diff.Summary.Types);
        Assert.Equal(new MemberCounts(0, 0, 0, 0, 6), diff.Summary.Members);

        var shuffled = new CountedHunkList(records.GroupBy(r => (r.BaseOid, r.HeadOid)).Reverse().SelectMany(g => g).ToArray());
        var permuted = changes with { Entries = [.. entries.Reverse()], Hunks = shuffled };
        Assert.Equal(OutputWriter.Serialize(diff), OutputWriter.Serialize(ModelDiffer.Diff(before, after, permuted)));
        Assert.Equal(records.Length, shuffled.Visits);

        var repeatedScan = new CountedHunkList(records);
        var previousLookup = changes with { Hunks = repeatedScan };
        foreach (var entry in entries)
        {
            _ = previousLookup.HunksFor(entry);
        }
        Assert.True(repeatedScan.Visits > records.Length);
    }

    [Fact]
    public void Phase5_body_ranges_and_precedence()
    {
        static MemberModel At(string key, int start, int end) =>
            M(key) with { Span = new SourceSpan(0, 5, start, end) };

        var oldType = T("Moved", file: "old.h", members:
        [
            At("deletedLine()", 6, 8), At("insertedLine()", 13, 14),
            At("zeroCounts()", 12, 12), At("outside()", 9, 10),
            At("signature()", 8, 8), At("access()", 8, 8), At("kind()", 8, 8), At("modifiers()", 8, 8), At("oldKey()", 8, 8),
        ]);
        var newType = T("Moved", file: "new.h", members:
        [
            At("deletedLine()", 13, 14), At("insertedLine()", 17, 19),
            At("zeroCounts()", 15, 15), At("outside()", 16, 17),
            At("signature()", 19, 19) with { Signature = "long signature()" },
            At("access()", 19, 19) with { Access = "private" },
            At("kind()", 19, 19) with { Kind = "field" },
            At("modifiers()", 19, 19) with { Modifiers = ["static"] },
            At("newKey()", 19, 19) with { Signature = "bool newKey()" },
        ]);
        var metadata = T("Metadata", file: "meta.h") with { Access = "public" };
        var before = WithLocations([oldType, metadata]);
        before = before with { Model = before.Model with { Files = [Entry("old.h", 1)] } };
        var after = WithLocations([newType, metadata with
        {
            Access = "private", Modifiers = ["sealed"], Partial = true, File = "other.h", Files = ["other.h"],
        }]);
        after = after with { Model = after.Model with { Unmodelled = [new UnmodelledEntry("skip.h", "too-large")] } };
        var changes = new ChangeSet(
            [new ChangeEntry("new.h", "old.h", SideKind.Regular, SideKind.Regular, "old", "new", 60)],
            [], [], false,
            [new FileHunks("old", "new", [new Hunk(8, 1, 15, 0), new Hunk(12, 0, 19, 1)])]);

        var diff = ModelDiffer.Diff(before, after, changes);

        Assert.Equal(new TypeCounts(0, 0, 1, 0, 1), diff.Summary.Types);
        Assert.Equal(new MemberCounts(1, 1, 4, 0, 2), diff.Summary.Members);
        Assert.Equal(["base: 1 file(s) with parse errors", "head: 1 file(s) not modelled"], diff.Warnings);
        var changed = Assert.Single(diff.Types);
        Assert.Equal(("class Moved", States.Modified, "old.h", "new.h"), (changed.Id, changed.State, changed.BaseFile, changed.HeadFile));
        Assert.Equal(
            [
                ("access()", States.Modified), ("deletedLine()", States.BodyChanged),
                ("insertedLine()", States.BodyChanged), ("kind()", States.Modified),
                ("modifiers()", States.Modified), ("newKey()", States.Added),
                ("oldKey()", States.Removed), ("signature()", States.Modified),
            ],
            changed.Members.Select(m => (m.Key, m.State)));
    }

    static IEnumerable<IReadOnlyList<T>> Permutations<T>(IReadOnlyList<T> items)
    {
        if (items.Count <= 1)
        {
            yield return items;
            yield break;
        }

        for (var i = 0; i < items.Count; i++)
        {
            var rest = items.Where((_, index) => index != i).ToList();
            foreach (var tail in Permutations(rest))
            {
                yield return [items[i], .. tail];
            }
        }
    }

    [Fact]
    public void A_changed_signature_is_a_modified_member_with_both_signatures()
    {
        var diff = Diff(
            [T("ns::A", members: [M("size() const", signature: "int size() const")])],
            [T("ns::A", members: [M("size() const", signature: "long size() const")])]);

        var member = Assert.Single(Assert.Single(diff.Types).Members);
        Assert.Equal("modified", member.State);
        Assert.Equal("int size() const", member.SignatureBefore);
        Assert.Equal("long size() const", member.SignatureAfter);
        Assert.Equal(member.AccessBefore, member.AccessAfter);
    }

    [Fact]
    public void A_changed_access_alone_is_a_modified_member_with_both_accesses()
    {
        var diff = Diff(
            [T("ns::A", members: [M("count_", access: "private")])],
            [T("ns::A", members: [M("count_", access: "protected")])]);

        var member = Assert.Single(Assert.Single(diff.Types).Members);
        Assert.Equal("modified", member.State);
        Assert.Equal("private", member.AccessBefore);
        Assert.Equal("protected", member.AccessAfter);
        Assert.Equal(member.SignatureBefore, member.SignatureAfter);
    }

    [Fact]
    public void A_member_with_both_access_and_signature_changed_lists_both_pairs()
    {
        var diff = Diff(
            [T("ns::A", members: [M("v", access: "public", signature: "int v")])],
            [T("ns::A", members: [M("v", access: "private", signature: "long v")])]);

        var member = Assert.Single(Assert.Single(diff.Types).Members);
        Assert.Equal("modified", member.State);
        Assert.Equal(("public", "private"), (member.AccessBefore, member.AccessAfter));
        Assert.Equal(("int v", "long v"), (member.SignatureBefore, member.SignatureAfter));
    }

    [Fact]
    public void Overloads_are_different_members_so_dropping_one_removes_only_that_one()
    {
        var diff = Diff(
            [T("ns::A", members: [M("f(int)", signature: "void f(int)"), M("f(long)", signature: "void f(long)")])],
            [T("ns::A", members: [M("f(int)", signature: "void f(int)")])]);

        var member = Assert.Single(Assert.Single(diff.Types).Members);
        Assert.Equal(("f(long)", "removed"), (member.Key, member.State));
    }

    [Fact]
    public void A_const_qualifier_makes_a_different_member()
    {
        var diff = Diff(
            [T("ns::A", members: [M("f()", signature: "int f()")])],
            [T("ns::A", members: [M("f() const", signature: "int f() const")])]);

        var members = Assert.Single(diff.Types).Members;
        Assert.Equal([("f()", "removed"), ("f() const", "added")], members.Select(m => (m.Key, m.State)));
    }

    [Fact]
    public void A_changed_parameter_list_is_a_removed_member_plus_an_added_member()
    {
        var diff = Diff(
            [T("ns::A", members: [M("f(int a)", signature: "void f(int a)")])],
            [T("ns::A", members: [M("f(int b)", signature: "void f(int b)")])]);

        var members = Assert.Single(diff.Types).Members;
        Assert.Equal([("f(int a)", "removed"), ("f(int b)", "added")], members.Select(m => (m.Key, m.State)));
        Assert.Equal(new MemberCounts(Added: 1, Removed: 1, Modified: 0, Renamed: 0, BodyChanged: 0), diff.Summary.Members);
    }

    [Fact]
    public void A_changed_base_list_modifies_the_type_with_sorted_added_and_removed_bases_and_untouched_members()
    {
        var diff = Diff(
            [T("ns::A", bases: ["Zed", "Old", "Keep"], members: [M("x")])],
            [T("ns::A", bases: ["Keep", "New2", "New1"], members: [M("x")])]);

        var type = Assert.Single(diff.Types);
        Assert.Equal("modified", type.State);
        Assert.Equal(["New1", "New2"], type.Bases.Added);
        Assert.Equal(["Old", "Zed"], type.Bases.Removed);
        Assert.Empty(type.Members);
    }

    [Fact]
    public void An_enum_underlying_type_change_behaves_like_a_base_list_change()
    {
        var diff = Diff(
            [T("ns::Mode", kind: "enum", bases: ["int"])],
            [T("ns::Mode", kind: "enum", bases: ["unsigned char"])]);

        var type = Assert.Single(diff.Types);
        Assert.Equal("modified", type.State);
        Assert.Equal(["unsigned char"], type.Bases.Added);
        Assert.Equal(["int"], type.Bases.Removed);
    }

    [Fact]
    public void An_unchanged_type_is_counted_but_not_listed_and_summary_counts_match_the_listed_entries()
    {
        var same = T("ns::Same", members: [M("a"), M("b")]);
        var diff = Diff(
            [same, T("ns::Gone", members: [M("g")]), T("ns::Edit", members: [M("keep"), M("drop")])],
            [same, T("ns::New", members: [M("n1"), M("n2")]), T("ns::Edit", members: [M("keep"), M("add", signature: "bool add")])]);

        Assert.Equal(["class ns::Edit", "class ns::Gone", "class ns::New"], diff.Types.Select(t => t.Id));
        Assert.Equal(new TypeCounts(Added: 1, Removed: 1, Modified: 1, Renamed: 0, Unchanged: 1), diff.Summary.Types);
        var edit = Assert.Single(diff.Types, t => t.Id == "class ns::Edit");
        Assert.Equal([("add", States.Added), ("drop", States.Removed)], edit.Members.Select(m => (m.Key, m.State)));
        var members = diff.Types.SelectMany(t => t.Members).ToList();
        Assert.Equal(
            new MemberCounts(
                members.Count(m => m.State == "added"), members.Count(m => m.State == "removed"), members.Count(m => m.State == "modified"), 0, 0),
            diff.Summary.Members);
        // The unchanged member `keep` is not listed.
        Assert.DoesNotContain(members, m => m.Key == "keep");
    }

    [Fact]
    public void The_same_name_with_a_different_kind_is_one_removed_and_one_added_type()
    {
        var diff = Diff([T("ns::A", kind: "class", members: [M("x")])], [T("ns::A", kind: "struct", members: [M("x")])]);

        Assert.Equal([("class ns::A", "removed"), ("struct ns::A", "added")], diff.Types.Select(t => (t.Id, t.State)));
        Assert.Equal(new TypeCounts(Added: 1, Removed: 1, Modified: 0, Renamed: 0, Unchanged: 0), diff.Summary.Types);
    }

    [Fact]
    public void A_type_moved_between_files_shows_both_files_when_modified()
    {
        var diff = Diff(
            [T("ns::A", file: "old/a.h", members: [M("x", signature: "int x")])],
            [T("ns::A", file: "new/a.h", members: [M("x", signature: "long x")])]);

        var type = Assert.Single(diff.Types);
        Assert.Equal("old/a.h", type.BaseFile);
        Assert.Equal("new/a.h", type.HeadFile);
    }

    [Fact]
    public void Identical_content_in_different_files_is_still_unchanged()
    {
        var diff = Diff(
            [T("ns::A", file: "old/a.h", start: 10, members: [M("x")])],
            [T("ns::A", file: "new/a.h", start: 90, members: [M("x")])]);

        Assert.Empty(diff.Types);
        Assert.Equal(new TypeCounts(0, 0, 0, 0, Unchanged: 1), diff.Summary.Types);
    }

    [Fact]
    public void Two_empty_models_give_zero_counts_and_no_types()
    {
        var diff = ModelDiffer.Diff(Model([]), Model([]));

        Assert.Empty(diff.Types);
        Assert.Empty(diff.Warnings);
        Assert.Equal(new TypeCounts(0, 0, 0, 0, 0), diff.Summary.Types);
        Assert.Equal(new MemberCounts(0, 0, 0, 0, 0), diff.Summary.Members);
        Assert.Equal(new UnmodelledCounts(0, 0), diff.Summary.Unmodelled);
    }

    [Fact]
    public void Shuffling_the_types_and_members_of_either_model_never_changes_the_diff()
    {
        var baseTypes = new List<TypeModel>
        {
            T("ns::A", members: [M("a"), M("b", signature: "int b"), M("c(int)", signature: "void c(int)"), M("d")]),
            T("ns::B", kind: "struct", members: [M("x"), M("y")]),
            T("ns::Gone", members: [M("g1"), M("g2"), M("g3")]),
            T("ns::Same", members: [M("s")]),
        };
        var headTypes = new List<TypeModel>
        {
            T("ns::A", members: [M("a", access: "private"), M("b", signature: "long b"), M("c(long)", signature: "void c(long)"), M("e")]),
            T("ns::B", kind: "struct", bases: ["Q", "P"], members: [M("x"), M("y")]),
            T("ns::New", members: [M("n3"), M("n1"), M("n2")]),
            T("ns::Same", members: [M("s")]),
        };
        var expected = OutputWriter.Serialize(Diff(baseTypes, headTypes));

        var random = new Random(20260601);
        for (var round = 0; round < 25; round++)
        {
            TypeModel Shuffled(TypeModel t) => t with { Members = [.. t.Members.OrderBy(_ => random.Next())] };
            var shuffledBase = baseTypes.Select(Shuffled).OrderBy(_ => random.Next()).ToList();
            var shuffledHead = headTypes.Select(Shuffled).OrderBy(_ => random.Next()).ToList();

            Assert.Equal(expected, OutputWriter.Serialize(Diff(shuffledBase, shuffledHead)));
        }
    }

    [Fact]
    public void Types_and_members_that_share_an_id_or_key_are_ordered_totally_so_every_input_order_gives_one_diff()
    {
        // Hand-built input that the builder would have suffixed: the differ must still be input-order independent (C39).
        var first = T("ns::A", file: "a.h", start: 10, members: [M("m", signature: "int m"), M("m", signature: "long m", start: 40)]);
        var second = T("ns::A", file: "b.h", start: 10, members: [M("only_b")]);
        var third = T("ns::A", file: "b.h", start: 200, members: [M("only_c")]);
        var head = T("ns::A", file: "a.h", start: 10, members: [M("m", signature: "int m")]);

        var results = new HashSet<string>(StringComparer.Ordinal);
        foreach (var order in Permutations<TypeModel>([first, second, third]))
        {
            results.Add(OutputWriter.Serialize(Diff(order, [head])));
        }

        Assert.Single(results);
    }

    [Fact]
    public void Members_of_added_and_removed_types_come_out_in_ordinal_key_order()
    {
        var diff = Diff(
            [T("ns::Gone", members: [M("z"), M("B"), M("a")])],
            [T("ns::New", members: [M("y"), M("_c"), M("b")])]);

        Assert.Equal(["B", "a", "z"], diff.Types.Single(t => t.State == "removed").Members.Select(m => m.Key));
        Assert.Equal(["_c", "b", "y"], diff.Types.Single(t => t.State == "added").Members.Select(m => m.Key));
    }

    [Fact]
    public void Ordering_is_ordinal_and_a_soft_hyphen_in_a_name_makes_a_distinct_name()
    {
        var plain = T("ns::Ab");
        var hyphenated = T("ns::A­b");
        var lower = T("ns::a");
        var diff = Diff([], [plain, hyphenated, lower]);

        Assert.Equal(["class ns::Ab", "class ns::A­b", "class ns::a"], diff.Types.Select(t => t.Id));
        Assert.Equal(3, diff.Summary.Types.Added);
    }

    [Fact]
    public void No_warning_is_written_when_every_count_is_zero()
    {
        var diff = ModelDiffer.Diff(
            Model([], files: [Entry("a.h", 0)]),
            Model([], files: [Entry("a.h", 0)]));

        Assert.Empty(diff.Warnings);
    }

    [Fact]
    public void Parse_errors_and_unmodelled_files_are_separate_warnings_prefixed_by_side()
    {
        var baseModel = Model([], files: [Entry("a.h", 2), Entry("b.h", 0), Entry("c.h", 1)]);
        var headModel = Model([], unmodelled: [new UnmodelledEntry("d.h", "too-large")]);

        var diff = ModelDiffer.Diff(baseModel, headModel);

        Assert.Equal(["base: 2 file(s) with parse errors", "head: 1 file(s) not modelled"], diff.Warnings);
    }

    [Fact]
    public void Each_duplicates_entry_becomes_a_warning_on_its_side()
    {
        var baseModel = Model([], duplicates: ["class shop::X (2 definitions)", "member f() of class shop::Y (3 definitions)"]);
        var headModel = Model([], duplicates: ["class shop::Z (2 definitions)"]);

        var diff = ModelDiffer.Diff(baseModel, headModel);

        Assert.Equal(
            [
                "base: duplicate class shop::X (2 definitions)",
                "base: duplicate member f() of class shop::Y (3 definitions)",
                "head: duplicate class shop::Z (2 definitions)",
            ],
            diff.Warnings);
    }

    /// <summary>The six reasons a model can carry: five side-coded ones, among them the parse failures (D-11, 999.2), and the path-level one without a side.</summary>
    public static TheoryData<string> UnmodelledReasons() => new()
    {
        "head-parse-timeout",
        "both-parse-error",
        ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.TooLarge),
        ExclusionReasons.Code(ExclusionReasons.Both, ExportReasons.TotalTooLarge),
        ExclusionReasons.Code(ExclusionReasons.Base, ExportReasons.Symlink),
        ExportReasons.NonUtf8Path,
    };

    [Theory]
    [MemberData(nameof(UnmodelledReasons))]
    public void Every_unmodelled_reason_is_counted_on_its_side(string reason)
    {
        var entries = new[] { new UnmodelledEntry("a.h", reason), new UnmodelledEntry("b.h", reason) };
        var diff = ModelDiffer.Diff(Model([], unmodelled: entries), Model([], unmodelled: [entries[0]]));

        Assert.Equal(new UnmodelledCounts(Base: 2, Head: 1), diff.Summary.Unmodelled);
        Assert.Contains("base: 2 file(s) not modelled", diff.Warnings);
        Assert.Contains("head: 1 file(s) not modelled", diff.Warnings);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void A_side_coded_reason_on_either_side_adds_the_excluded_files_warning_exactly_once(bool onBase, bool onHead)
    {
        UnmodelledEntry[] coded = [new("a.h", ExclusionReasons.Code(ExclusionReasons.Both, ExportReasons.CaseCollision))];

        var diff = ModelDiffer.Diff(Model([], unmodelled: onBase ? coded : []), Model([], unmodelled: onHead ? coded : []));

        Assert.Single(diff.Warnings, ModelDiffer.ExcludedFilesWarning);
    }

    [Fact]
    public void Reasons_without_a_side_do_not_add_the_excluded_files_warning()
    {
        UnmodelledEntry[] uncoded =
        [
            new("a.h", ModelBuilder.ReasonParseError),
            new("b.h", ModelBuilder.ReasonParseTimeout),
            new("c.h", ExportReasons.NonUtf8Path),
        ];

        var diff = ModelDiffer.Diff(Model([], unmodelled: uncoded), Model([], unmodelled: uncoded));

        Assert.DoesNotContain(ModelDiffer.ExcludedFilesWarning, diff.Warnings);
        Assert.Contains("base: 3 file(s) not modelled", diff.Warnings);
    }

    [Theory]
    [InlineData("head-symlink", true)]
    [InlineData("base-too-large", true)]
    [InlineData("both-case-collision", true)]
    [InlineData("header-too-large", false)]
    [InlineData("heading-x", false)]
    [InlineData("non-utf8-path", false)]
    [InlineData("parse-error", false)]
    public void IsSideCoded_is_true_only_for_a_base_head_or_both_prefix(string reason, bool expected)
    {
        Assert.Equal(expected, ExclusionReasons.IsSideCoded(reason));
    }

    [Fact]
    public void A_cpp_and_a_csharp_type_with_the_same_id_are_two_types_and_changing_one_leaves_the_other_unchanged()
    {
        // D-17, R-10 adjacency edge: the type key is (language, id).
        var diff = Diff(
            [
                T("ns::Foo", members: [M("x", signature: "int x")], language: Languages.Cpp),
                T("ns::Foo", members: [M("x", signature: "int x")], language: Languages.CSharp),
            ],
            [
                T("ns::Foo", members: [M("x", signature: "int x")], language: Languages.Cpp),
                T("ns::Foo", members: [M("x", signature: "long x")], language: Languages.CSharp),
            ]);

        using var json = System.Text.Json.JsonDocument.Parse(OutputWriter.Serialize(diff));
        var listed = json.RootElement.GetProperty("types");
        Assert.Equal(1, listed.GetArrayLength());
        Assert.True(listed[0].TryGetProperty("language", out var language));
        Assert.Equal("csharp", language.GetString());
        Assert.Equal(1, diff.Summary.Types.Unchanged);
        Assert.Equal(1, diff.Summary.Types.Modified);
    }

    [Fact]
    public void A_member_whose_only_change_is_its_modifiers_is_modified()
    {
        var diff = Diff(
            [T("ns::A", members: [M("f()", signature: "int f()", modifiers: [])])],
            [T("ns::A", members: [M("f()", signature: "int f()", modifiers: ["static"])])]);

        var member = Assert.Single(Assert.Single(diff.Types).Members);
        Assert.Equal(("f()", "modified"), (member.Key, member.State));
    }

    [Fact]
    public void A_csharp_member_that_drops_static_is_modified_with_modifiers_before_and_after()
    {
        var diff = Diff(
            [T("N.C", members: [M("Count()", signature: "int Count()", modifiers: ["static"])], language: Languages.CSharp)],
            [T("N.C", members: [M("Count()", signature: "int Count()", modifiers: [])], language: Languages.CSharp)]);

        var type = Assert.Single(diff.Types);
        Assert.Equal(States.Modified, type.State);
        var member = Assert.Single(type.Members);
        Assert.Equal(States.Modified, member.State);
        Assert.Equal(["static"], member.ModifiersBefore);
        Assert.Equal([], member.ModifiersAfter);
        Assert.Equal(member.SignatureBefore, member.SignatureAfter);
        Assert.Equal(member.AccessBefore, member.AccessAfter);
    }

    [Fact]
    public void Warnings_come_out_in_ordinal_order_across_both_sides_and_all_kinds()
    {
        var baseModel = Model([], files: [Entry("a.h", 2)], unmodelled: [new UnmodelledEntry("b.h", "too-large")]);
        var headModel = Model([], duplicates: ["class shop::Z (2 definitions)"]);

        var diff = ModelDiffer.Diff(baseModel, headModel);

        Assert.Equal(
            [
                "base: 1 file(s) not modelled",
                "base: 1 file(s) with parse errors",
                "head: duplicate class shop::Z (2 definitions)",
            ],
            diff.Warnings);
    }

    [Fact]
    public void An_added_member_has_only_after_fields_a_removed_one_only_before_fields_and_a_modified_one_all_six()
    {
        var diff = Diff(
            [T("ns::A", members: [M("gone", signature: "int gone", modifiers: ["static"]), M("edit", signature: "int edit", modifiers: [])])],
            [T("ns::A", members: [M("new", signature: "bool new", modifiers: ["virtual"]), M("edit", access: "private", signature: "int edit", modifiers: ["static", "const"])])]);

        var members = Assert.Single(diff.Types).Members.ToDictionary(m => m.Key);
        Assert.Equal(3, members.Count);
        var added = members["new"];
        Assert.Equal(("added", null, "public", null, "bool new", null), (added.State, added.AccessBefore, added.AccessAfter, added.SignatureBefore, added.SignatureAfter, added.ModifiersBefore));
        Assert.Equal(["virtual"], added.ModifiersAfter);
        var removed = members["gone"];
        Assert.Equal(("removed", "public", null, "int gone", null, null), (removed.State, removed.AccessBefore, removed.AccessAfter, removed.SignatureBefore, removed.SignatureAfter, removed.ModifiersAfter));
        Assert.Equal(["static"], removed.ModifiersBefore);
        var edited = members["edit"];
        Assert.Equal(("modified", "public", "private", "int edit", "int edit"), (edited.State, edited.AccessBefore, edited.AccessAfter, edited.SignatureBefore, edited.SignatureAfter));
        Assert.Equal([], edited.ModifiersBefore);
        Assert.Equal(["const", "static"], edited.ModifiersAfter);
        Assert.All(members.Values, m => Assert.Null(m.RenamedFromKey));
    }

    [Fact]
    public void A_type_whose_only_change_is_its_access_or_modifiers_or_partial_files_stays_unchanged_and_unlisted()
    {
        // D-20: the v1 diff reports no type-level attribute change; D-19's model fields stay and are not compared.
        var members = new[] { M("x") };
        var baseType = T("ns::A", members: members, language: Languages.CSharp) with { Access = "public" };
        var accessOnly = baseType with { Access = "internal" };
        var modifiersOnly = baseType with { Modifiers = ["sealed"] };
        var partialOnly = baseType with { Partial = true, Files = ["a.h", "b.h"] };

        foreach (var head in new[] { accessOnly, modifiersOnly, partialOnly })
        {
            var diff = Diff([baseType], [head]);

            Assert.Empty(diff.Types);
            Assert.Equal(new TypeCounts(0, 0, 0, 0, Unchanged: 1), diff.Summary.Types);
        }
    }

    [Fact]
    public void A_type_whose_access_and_a_member_both_change_is_modified_because_of_the_member_and_lists_no_type_level_attribute()
    {
        var baseType = T("ns::A", members: [M("x", signature: "int x")], language: Languages.CSharp) with { Access = "public" };
        var head = T("ns::A", members: [M("x", signature: "long x")], language: Languages.CSharp) with { Access = "internal", Modifiers = ["sealed"] };

        var diff = Diff([baseType], [head]);

        var type = Assert.Single(diff.Types);
        Assert.Equal("modified", type.State);
        using var json = System.Text.Json.JsonDocument.Parse(OutputWriter.Serialize(diff));
        var listed = json.RootElement.GetProperty("types")[0];
        foreach (var name in new[] { "access", "modifiers", "partial", "files", "access_before", "access_after", "modifiers_before", "modifiers_after" })
        {
            Assert.False(listed.TryGetProperty(name, out _), name);
        }
    }

    [Fact]
    public void Without_edge_or_package_inputs_their_diff_sections_are_empty()
    {
        var diff = Diff([T("ns::A", members: [M("x")])], [T("ns::A", members: [M("x", signature: "long x")]), T("ns::B")]);

        Assert.Equal("vdiff-diff/v1", diff.Schema);
        Assert.Empty(diff.Packages);
        Assert.Empty(diff.Edges);
        Assert.Equal(new EdgeCounts(0, 0, 0, 0, 0), diff.Summary.Edges);
        Assert.Equal(0, diff.Summary.Types.Renamed);
        Assert.Equal(0, diff.Summary.Members.Renamed);
        Assert.Equal(0, diff.Summary.Members.BodyChanged);
        Assert.All(diff.Types, t =>
        {
            Assert.Null(t.RenamedFrom);
            Assert.Null(t.Rename);
            Assert.Equal(Languages.Cpp, t.Language);
        });
    }

    [Fact]
    public void Phase5_edge_state_matrix_uses_full_identity_and_canonical_representatives()
    {
        static TypeRef Id(string name, string language = Languages.Cpp) => new(language, "class " + name);
        static EdgeModel E(string written, TypeRef? to, string from = "Owner", string? via = null) =>
            new(via is null ? EdgeKinds.Base : EdgeKinds.Association, Id(from), to, written, via);

        var old = T("Old", members: [M("same")]);
        var next = T("New", members: [M("same")]);
        TypeModel[] shared = [T("Owner"), T("A"), T("B"), T("Old", language: Languages.CSharp)];
        var before = Model([old, .. shared]) with
        {
            Edges =
            [
                E("FromMoved", Id("A"), "Old"), E("ToMoved", Id("Old"), via: "same"),
                E("Precedence", Id("A"), "Old"), E("MappedRemoved", Id("Old"), "Old"),
                E("Gain", null), E("Loss", Id("A")), E("Retarget", Id("A")), E("Same", null),
                E("WrittenOld", Id("A")), E("Via", Id("B"), via: "oldKey"),
                E("Duplicate", Id("B")), E("Duplicate", Id("A")),
                E("Collision", Id("B"), "Old"), E("Collision", Id("A"), "New"),
                E("CollisionEqual", Id("A"), "New"), E("CollisionEqual", Id("A"), "Old"),
                E("OtherLanguage", Id("Old", Languages.CSharp)),
            ],
        };
        var after = Model([next, .. shared]) with
        {
            Edges =
            [
                E("FromMoved", Id("A"), "New"), E("ToMoved", Id("New"), via: "same"),
                E("Precedence", Id("B"), "New"), E("Added", Id("B"), "New"),
                E("Gain", Id("A")), E("Loss", null), E("Retarget", Id("B")), E("Same", null),
                E("WrittenNew", Id("A")), E("Via", Id("B"), via: "newKey"),
                E("Duplicate", Id("A")), E("Collision", Id("A"), "New"), E("CollisionEqual", Id("A"), "New"),
                E("OtherLanguage", Id("Old", Languages.CSharp)),
            ],
        };

        var diff = ModelDiffer.Diff(before, after);

        Assert.Equal(new TypeCounts(0, 0, 0, 1, 4), diff.Summary.Types);
        Assert.Equal(new EdgeCounts(3, 3, 4, 3, 4), diff.Summary.Edges);
        Assert.Equal(13, diff.Edges.Count);
        Assert.DoesNotContain(diff.Edges, e => e.ToName is "Same" or "Duplicate" or "Collision" or "OtherLanguage");
        var edges = diff.Edges.ToDictionary(e => (e.ToName, e.Via));
        Assert.Equal(new EdgeDiff(EdgeKinds.Base, Id("New"), Id("A"), null, null, "FromMoved", null, States.Renamed), edges[("FromMoved", null)]);
        Assert.Equal(new EdgeDiff(EdgeKinds.Association, Id("Owner"), Id("New"), null, null, "ToMoved", "same", States.Renamed),
            edges[("ToMoved", "same")]);
        Assert.Equal(new EdgeDiff(EdgeKinds.Base, Id("New"), null, Id("A"), Id("B"), "Precedence", null, States.Modified),
            edges[("Precedence", null)]);
        Assert.Equal(new EdgeDiff(EdgeKinds.Base, Id("New"), Id("New"), null, null, "MappedRemoved", null, States.Removed),
            edges[("MappedRemoved", null)]);
        Assert.Equal(new EdgeDiff(EdgeKinds.Base, Id("New"), Id("B"), null, null, "Added", null, States.Added), edges[("Added", null)]);
        Assert.Equal((States.Modified, null, null, Id("A")), Values(edges[("Gain", null)]));
        Assert.Equal((States.Modified, null, Id("A"), null), Values(edges[("Loss", null)]));
        Assert.Equal((States.Modified, null, Id("A"), Id("B")), Values(edges[("Retarget", null)]));
        Assert.Equal(States.Renamed, edges[("CollisionEqual", null)].State);
        Assert.Equal(States.Added, edges[("Via", "newKey")].State);
        Assert.Equal(States.Removed, edges[("Via", "oldKey")].State);
        Assert.Equal(States.Added, edges[("WrittenNew", null)].State);
        Assert.Equal(States.Removed, edges[("WrittenOld", null)].State);

        var serialized = OutputWriter.Serialize(diff);
        for (var seed = 0; seed < 4; seed++)
        {
            var rng = new Random(seed);
            Assert.Equal(serialized, OutputWriter.Serialize(ModelDiffer.Diff(
                before with { Edges = before.Edges.OrderBy(_ => rng.Next()).ToArray(), Types = before.Types.Reverse().ToArray() },
                after with { Edges = after.Edges.OrderBy(_ => rng.Next()).ToArray(), Types = after.Types.Reverse().ToArray() })));
        }

        static (string State, TypeRef? To, TypeRef? Before, TypeRef? After) Values(EdgeDiff edge) =>
            (edge.State, edge.To, edge.ToBefore, edge.ToAfter);
    }

    static IReadOnlyList<T> Rev<T>(bool reversed, params T[] forward) => reversed ? [.. forward.Reverse()] : forward;

    /// <summary>One diff holding every collection the canonical order covers; <paramref name="reversed"/> lists each one backwards.</summary>
    static DiffFile HandBuiltDiff(bool reversed)
    {
        MemberDiff Member(string key, string state) =>
            new(key, key, state, "public", "private", "int " + key, "long " + key, Rev(reversed, "static", "const"), Rev(reversed, "virtual", "final"), null);

        TypeDiff Type(string language, string id) =>
            new(language, id, id, "class", "modified", "a.h", "a.h", null, null,
                new BaseChanges(Rev(reversed, "Zed", "Alpha"), Rev(reversed, "Yak", "Beta")),
                Rev(reversed, Member("b", "modified"), Member("a", "modified"), Member("c", "added")));

        EdgeDiff Edge(string kind, string toName, string? via, string state, TypeRef? to, TypeRef? before = null, TypeRef? after = null) =>
            new(kind, new TypeRef(Languages.Cpp, "class A"), to, before, after, toName, via, state);

        return new DiffFile(
            DiffFile.SchemaName,
            new DiffSummary(new TypeCounts(0, 0, 3, 0, 0), new MemberCounts(0, 0, 0, 0, 0), new EdgeCounts(1, 1, 1, 0, 0), new UnmodelledCounts(0, 0)),
            Rev(reversed, "head: 1 file(s) not modelled", "base: 1 file(s) with parse errors", "base: 1 file(s) not modelled"),
            Rev(reversed,
                new PackageDiff("zlib", "updated", "1.0", "1.1"),
                new PackageDiff("abc", "removed", "2.0", null),
                new PackageDiff("abc", "added", null, "3.0")),
            Rev(reversed, Type(Languages.CSharp, "class A"), Type(Languages.Cpp, "class B"), Type(Languages.Cpp, "class A")),
            Rev(reversed,
                Edge(EdgeKinds.Association, "X", "f()", "added", new TypeRef(Languages.Cpp, "class C")),
                Edge(EdgeKinds.Base, "X", null, "removed", new TypeRef(Languages.Cpp, "class D")),
                Edge(EdgeKinds.Base, "X", null, "added", new TypeRef(Languages.Cpp, "class C")),
                Edge(EdgeKinds.Base, "X", null, "modified", null, new TypeRef(Languages.Cpp, "class B"), null)));
    }

    [Fact]
    public void Canonicalising_a_reverse_ordered_diff_gives_the_bytes_of_the_forward_ordered_one_and_orders_each_collection()
    {
        var forward = Canonical.Canonicalise(HandBuiltDiff(reversed: false));
        var backward = Canonical.Canonicalise(HandBuiltDiff(reversed: true));

        Assert.Equal(OutputWriter.Serialize(forward), OutputWriter.Serialize(backward));
        Assert.Equal(
            [("cpp", "class A"), ("cpp", "class B"), ("csharp", "class A")],
            backward.Types.Select(t => (t.Language, t.Id)));
        Assert.Equal(["a", "b", "c"], backward.Types[0].Members.Select(m => m.Key));
        Assert.Equal(["Alpha", "Zed"], backward.Types[0].Bases.Added);
        Assert.Equal(["Beta", "Yak"], backward.Types[0].Bases.Removed);
        Assert.Equal(["const", "static"], backward.Types[0].Members[0].ModifiersBefore);
        Assert.Equal(["final", "virtual"], backward.Types[0].Members[0].ModifiersAfter);
        Assert.Equal([("abc", "added"), ("abc", "removed"), ("zlib", "updated")], backward.Packages.Select(p => (p.Name, p.State)));
        Assert.Equal(
            ["base: 1 file(s) not modelled", "base: 1 file(s) with parse errors", "head: 1 file(s) not modelled"],
            backward.Warnings);
        Assert.Equal(
            [(EdgeKinds.Association, "added"), (EdgeKinds.Base, "modified"), (EdgeKinds.Base, "added"), (EdgeKinds.Base, "removed")],
            backward.Edges.Select(e => (e.Kind, e.State)));
    }
}
