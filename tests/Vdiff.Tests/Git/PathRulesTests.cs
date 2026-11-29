using Vdiff.Core.Git;

namespace Vdiff.Tests.Git;

/// <summary>
/// The per-component path rules of the tree export (D-07, T-03-14): what is unusable on every OS, and what
/// only Windows refuses. Reasons are named through <see cref="ExportReasons"/>, never as literals. Pure: no
/// repository, no disk.
/// </summary>
[Trait("Category", "Git")]
public class PathRulesTests
{
    static readonly string[] UnsafeEverywhere =
    [
        "", "/a.h", "a//b.h", ".", "..", "a/../b.h",
        ".git", ".GIT/config", "x/.Git/hooks/pre-commit", ".git./x", ".git /x", ".g‌it/x",
        "git~1/config", "GIT~1", ".git::$INDEX_ALLOCATION/x",
    ];

    static readonly string[] InvalidOnWindowsOnly =
    [
        "CON", "con.h", "include/aux.cpp", "COM1.txt", "lpt9",
        "a:b.h", "a<b.h", "a|b", "a?b", "a*b", "a\"b", "a\\b.h",
        "name.", "dir /x.h", "tab\there",
    ];

    static readonly string[] AcceptedEverywhere =
    [
        "include/a.h", "src/-dash.h", "café テスト.h", ".gitignore", ".github/workflows/ci.yml",
        "a.git", "git~2", "console.h", "com10.h",
    ];

    static IEnumerable<object[]> BothOs(IEnumerable<string> paths) =>
        paths.SelectMany(p => new[] { new object[] { p, true }, new object[] { p, false } });

    public static IEnumerable<object[]> UnsafeRows() => BothOs(UnsafeEverywhere);

    public static IEnumerable<object[]> AcceptedRows() => BothOs(AcceptedEverywhere);

    public static IEnumerable<object[]> InvalidRows() =>
        InvalidOnWindowsOnly.Select(p => new object[] { p });

    [Theory]
    [MemberData(nameof(UnsafeRows))]
    public void A_path_that_is_unusable_anywhere_is_unsafe_on_both_rule_sets(string path, bool isWindows)
    {
        Assert.Equal(ExportReasons.PathUnsafe, PathRules.Check(path, isWindows));
    }

    [Theory]
    [MemberData(nameof(InvalidRows))]
    public void A_name_only_Windows_refuses_is_invalid_on_Windows(string path)
    {
        Assert.Equal(ExportReasons.PathInvalidOnOs, PathRules.Check(path, isWindows: true));
    }

    [Theory]
    [MemberData(nameof(InvalidRows))]
    public void A_name_only_Windows_refuses_is_accepted_elsewhere(string path)
    {
        Assert.Null(PathRules.Check(path, isWindows: false));
    }

    [Theory]
    [MemberData(nameof(AcceptedRows))]
    public void An_ordinary_name_is_accepted_on_both_rule_sets(string path, bool isWindows)
    {
        Assert.Null(PathRules.Check(path, isWindows));
    }

    [Fact]
    public void The_reason_never_echoes_the_path()
    {
        foreach (var path in UnsafeEverywhere.Concat(InvalidOnWindowsOnly))
        {
            var reason = PathRules.Check(path, isWindows: true);

            Assert.NotNull(reason);
            Assert.DoesNotContain(path.Length == 0 ? "\0" : path, reason);
        }
    }

    [Fact]
    public void An_unsafe_component_wins_over_a_Windows_only_rule_in_an_earlier_component()
    {
        // "con" alone is only invalid on Windows, but the traversal after it makes the whole path unsafe.
        Assert.Equal(ExportReasons.PathUnsafe, PathRules.Check("con/../x.h", isWindows: true));
    }
}
