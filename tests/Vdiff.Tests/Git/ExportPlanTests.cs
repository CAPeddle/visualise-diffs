using Vdiff.Core.Git;

namespace Vdiff.Tests.Git;

/// <summary>
/// The pure export plan (D-07, D-08, R-23): which entries of a hand-built listing are written, in which
/// order, and which are skipped and why. No repository and no disk. Reasons are named through
/// <see cref="ExportReasons"/>, never as literals.
/// </summary>
[Trait("Category", "Git")]
public class ExportPlanTests
{
    static readonly IReadOnlySet<string> NoPriority = new HashSet<string>(StringComparer.Ordinal);

    static TreeEntry File(string path, long size) => new(path, "100644", "blob", new string('a', 40), size, true);

    static TreeListing Listing(params TreeEntry[] entries) => new(new string('c', 40), entries);

    static IReadOnlySet<string> Priority(params string[] paths) => new HashSet<string>(paths, StringComparer.Ordinal);

    static ExportPlan Plan(TreeListing listing, ExportLimits limits, IReadOnlySet<string>? priority = null) =>
        TreeExporter.Plan(listing, priority ?? NoPriority, limits, isWindows: false);

    static ExportLimits Limits(long total = ExportLimits.DefaultTotalBytesPerSide, int files = ExportLimits.DefaultFilesPerSide) =>
        new(MaxFileBytes: 1000, MaxTotalBytes: total, MaxFiles: files);

    [Fact]
    public void Changed_paths_are_written_first_then_source_files_then_the_rest_and_the_budget_runs_out_on_the_last()
    {
        var listing = Listing(File("a.txt", 60), File("b.h", 30), File("z.cpp", 30));

        var plan = Plan(listing, Limits(total: 100), Priority("z.cpp"));

        Assert.Equal(["z.cpp", "b.h"], plan.ToWrite.Select(e => e.Path));
        Assert.Equal([new ExportSkip("a.txt", ExportReasons.TotalTooLarge)], plan.Skipped);
    }

    [Fact]
    public void The_first_entry_that_would_pass_the_byte_budget_and_every_later_one_are_skipped_even_when_a_later_one_would_fit()
    {
        var listing = Listing(File("x1.txt", 60), File("x2.txt", 60), File("x3.txt", 10));

        var plan = Plan(listing, Limits(total: 100));

        Assert.Equal(["x1.txt"], plan.ToWrite.Select(e => e.Path));
        Assert.Equal(
            [new ExportSkip("x2.txt", ExportReasons.TotalTooLarge), new ExportSkip("x3.txt", ExportReasons.TotalTooLarge)],
            plan.Skipped);
    }

    [Fact]
    public void A_file_count_limit_writes_exactly_the_first_entries_in_tier_order()
    {
        var listing = Listing(File("p1.txt", 1), File("p2.txt", 1), File("p3.txt", 1), File("p4.txt", 1), File("p5.txt", 1));

        var plan = Plan(listing, Limits(files: 2));

        Assert.Equal(["p1.txt", "p2.txt"], plan.ToWrite.Select(e => e.Path));
        Assert.Equal(
            ["p3.txt", "p4.txt", "p5.txt"],
            plan.Skipped.Select(s => s.Path));
        Assert.All(plan.Skipped, s => Assert.Equal(ExportReasons.TotalTooLarge, s.Reason));
    }

    [Fact]
    public void A_total_exactly_at_the_limit_is_written_and_the_next_byte_is_not()
    {
        var listing = Listing(File("a.txt", 50), File("b.txt", 50), File("c.txt", 1));

        var plan = Plan(listing, Limits(total: 100));

        Assert.Equal(["a.txt", "b.txt"], plan.ToWrite.Select(e => e.Path));
        Assert.Equal([new ExportSkip("c.txt", ExportReasons.TotalTooLarge)], plan.Skipped);
    }

    [Fact]
    public void Tier_one_is_the_source_and_project_extensions_in_any_letter_case_and_packages_config()
    {
        var listing = Listing(
            File("docs/readme.md", 1), File("Foo.CPP", 1), File("app.vcxproj", 1), File("nuget/packages.config", 1),
            File("other.config", 1), File("img/a.png", 1));

        var plan = Plan(listing, Limits(files: 4));

        Assert.Equal(
            ["Foo.CPP", "app.vcxproj", "nuget/packages.config", "docs/readme.md"],
            plan.ToWrite.Select(e => e.Path));
        Assert.Equal(["img/a.png", "other.config"], plan.Skipped.Select(s => s.Path));
    }

    [Fact]
    public void Equal_tiers_are_written_in_ordinal_path_order()
    {
        var listing = Listing(File("b/two.h", 1), File("B/one.h", 1), File("a/three.h", 1));

        var plan = Plan(listing, Limits());

        Assert.Equal(["B/one.h", "a/three.h", "b/two.h"], plan.ToWrite.Select(e => e.Path));
    }

    [Fact]
    public void The_same_listing_and_limits_give_the_same_plan_twice_whatever_the_listing_order()
    {
        var entries = new[] { File("s/b.txt", 7), File("s/a.h", 9), File("t/c.cpp", 3), File("u/d.md", 5), File("v/e.bin", 11) };
        var limits = Limits(total: 20);
        var priority = Priority("u/d.md");

        var first = Plan(Listing(entries), limits, priority);
        var second = Plan(Listing(entries.Reverse().ToArray()), limits, priority);

        Assert.Equal(first.ToWrite, second.ToWrite);
        Assert.Equal(first.Skipped, second.Skipped);
    }

    [Fact]
    public void An_empty_listing_gives_an_empty_plan()
    {
        var plan = Plan(Listing(), Limits());

        Assert.Empty(plan.ToWrite);
        Assert.Empty(plan.Skipped);
    }

    [Fact]
    public void Per_entry_reasons_are_decided_before_the_budget_and_a_skipped_entry_consumes_none()
    {
        var listing = Listing(
            File("big.h", 5000),
            new TreeEntry("link.h", "120000", "blob", new string('b', 40), 4, true),
            new TreeEntry("lib", "160000", "commit", new string('d', 40), null, true),
            File("../escape.h", 3),
            File("Dup.h", 3),
            File("dup.h", 3),
            File("ok.h", 10));

        var plan = Plan(listing, Limits(total: 13));

        Assert.Equal(["Dup.h", "ok.h"], plan.ToWrite.Select(e => e.Path));
        Assert.Equal(
            [
                new ExportSkip("../escape.h", ExportReasons.PathUnsafe),
                new ExportSkip("big.h", ExportReasons.TooLarge),
                new ExportSkip("dup.h", ExportReasons.CaseCollision),
                new ExportSkip("lib", ExportReasons.Submodule),
                new ExportSkip("link.h", ExportReasons.Symlink),
            ],
            plan.Skipped);
    }

    [Fact]
    public void The_default_limits_are_four_MiB_per_file_one_GiB_and_two_hundred_thousand_files()
    {
        Assert.Equal(4L * 1024 * 1024, ExportLimits.Default.MaxFileBytes);
        Assert.Equal(1L << 30, ExportLimits.Default.MaxTotalBytes);
        Assert.Equal(200_000, ExportLimits.Default.MaxFiles);
        Assert.Equal(ExportLimits.DefaultTotalBytesPerSide, new ExportLimits(MaxFileBytes: 10).MaxTotalBytes);
    }
}
