using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Vdiff.Core;
using Vdiff.Core.Cli;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Fixtures;

/// <summary>
/// What a private run reports: the console lines (one per shape, or one refusal) and whether the run passed.
/// A line never carries more than a shape name, a verdict and a date (D-14).
/// </summary>
public sealed record PrivateRunResult(IReadOnlyList<string> Lines, bool Passed);

/// <summary>
/// Private mode (D-12, D-13, D-14, ACC-02): the golden-fixture harness run over fixture directories outside this
/// repository. A private fixture names a local clone and two commits instead of carrying source, and the CLI reads
/// the clone's git objects read-only, so nothing from the clone is checked out or copied. The comparison is the
/// harness's own <see cref="FixtureHarness.CliArguments"/>, <see cref="FixtureHarness.RunCli"/> and
/// <see cref="FixtureHarness.Evaluate"/>, so a private run tests exactly what CI tests. Everything that could carry
/// target content (diffs, CLI errors, exception text) goes to files under the private output directory; the console
/// gets the shape, PASS, FAIL or PENDING, and a date.
/// </summary>
public static class PrivateFixtures
{
    public const string FixturesDirVariable = "VDIFF_FIXTURES_DIR";
    public const string OutVariable = "VDIFF_PRIVATE_OUT";

    /// <summary>The refusal for a private fixture whose config holds a key that cannot travel as a flag (T-04-13).</summary>
    public const string ConfigRefusal =
        "a private fixture's config may hold only include and blank; other keys come from the clone's .visualise-diffs.yml";

    const string Pass = "PASS";
    const string Pending = "PENDING";
    const string Fail = "FAIL";

    /// <summary>FAIL when any output failed the ratchet, else PENDING when any output is RED, else PASS.</summary>
    public static string Aggregate(IReadOnlyList<FixtureOutcome> outcomes)
    {
        if (outcomes.Any(o => !o.Passed))
        {
            return Fail;
        }

        return outcomes.Any(o => string.Equals(o.Row.Status, "RED", StringComparison.Ordinal)) ? Pending : Pass;
    }

    /// <summary>
    /// Runs the CLI on one private fixture with this repository's root protected, so the CLI itself refuses an
    /// <c>--out</c> inside it, and judges the outputs. The caller must not log the outcomes' mismatch diffs.
    /// Only <c>include</c> and <c>blank</c> reach the run, as flags; a config that sets any other key is refused
    /// before the run starts, because the clone's own committed <c>.visualise-diffs.yml</c> supplies those.
    /// </summary>
    /// <exception cref="FixtureException">The config holds a key other than include and blank.</exception>
    public static (IReadOnlyList<FixtureOutcome> Outcomes, FixtureRun Run) RunShape(LoadedFixture f, string outDir, string repoRoot)
    {
        var (outcomes, run, _) = RunShapeTimed(f, outDir, repoRoot);
        return (outcomes, run);
    }

    /// <summary><see cref="RunShape"/> plus the wall time of the CLI run alone (D-09).</summary>
    static (IReadOnlyList<FixtureOutcome> Outcomes, FixtureRun Run, TimeSpan Wall) RunShapeTimed(
        LoadedFixture f, string outDir, string repoRoot)
    {
        if (f.File.Config is { Exclude: not null } or { DefaultExclusions: not null } or { Csharp: not null } or { CppCli: not null })
        {
            throw new FixtureException(ConfigRefusal, null);
        }

        var args = FixtureHarness.CliArguments(f, f.File.Repo!, f.File.Base!, f.File.Head!, outDir, configAsFlags: true);
        FixtureRun run;
        var clock = Stopwatch.StartNew();
        using (new EnvironmentScope(new Dictionary<string, string?> { [CliApp.ProtectedDirectoriesVariable] = repoRoot }))
        {
            run = FixtureHarness.RunCli(args, outDir);
        }

        clock.Stop();
        return (FixtureHarness.Evaluate(f, run), run, clock.Elapsed);
    }

    /// <summary>The per-shape metrics file name (D-09); it is written under the private output directory only (T-04-33).</summary>
    public const string MetricsFile = "metrics.txt";

    /// <summary>
    /// Writes <c>metrics.txt</c> into <paramref name="shapeOut"/> when the run left both model files in
    /// <paramref name="outDir"/>. A model file that cannot be read leaves no metrics: the shape's own verdict is not
    /// affected, and nothing is printed, because an exception message could name a path.
    /// </summary>
    static void WriteMetrics(string shapeOut, string outDir, TimeSpan wall)
    {
        var basePath = Path.Combine(outDir, OutputWriter.BaseModelFile);
        var headPath = Path.Combine(outDir, OutputWriter.HeadModelFile);
        if (!File.Exists(basePath) || !File.Exists(headPath))
        {
            return;
        }

        try
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
            var baseModel = JsonSerializer.Deserialize<ModelFile>(File.ReadAllText(basePath), options);
            var headModel = JsonSerializer.Deserialize<ModelFile>(File.ReadAllText(headPath), options);
            if (baseModel is null || headModel is null)
            {
                return;
            }

            WriteText(Path.Combine(shapeOut, MetricsFile), RenderMetrics(baseModel, headModel, wall));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // best effort: metrics are a private extra, never a reason to fail the shape
        }
    }

    static readonly string[] MetricModes = [Modes.Semantic, Modes.SyntaxOnly, Modes.Scanner];

    /// <summary>
    /// The text of <c>metrics.txt</c>: for the base side then the head side, and for each language in ordinal order,
    /// the files, types and members per mode (a type and its members take the mode of the file that declares the
    /// type), the unresolved symbol count the extractor reported, each fallback reason with the number of files that
    /// carry it, and last the CLI wall time. The layout is fixed, numbers use the invariant culture, and the text
    /// carries counts only; it is private and stays under <c>VDIFF_PRIVATE_OUT</c>.
    /// </summary>
    public static string RenderMetrics(ModelFile baseModel, ModelFile headModel, TimeSpan wall)
    {
        var text = new StringBuilder();
        RenderSide(text, "base", baseModel);
        RenderSide(text, "head", headModel);
        text.Append(CultureInfo.InvariantCulture, $"wall_seconds: {wall.TotalSeconds:F3}\n");
        return text.ToString();
    }

    static void RenderSide(StringBuilder text, string side, ModelFile model)
    {
        text.Append($"side: {side}\n");
        var languages = model.Files.Select(f => f.Language)
            .Concat(model.Extraction.Languages.Select(l => l.Language))
            .Concat(model.Types.Select(t => t.Language))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(l => l, StringComparer.Ordinal);

        foreach (var language in languages)
        {
            text.Append($"language: {language}\n");
            var files = model.Files.Where(f => f.Language == language).ToList();
            var modeByFile = files.GroupBy(f => f.Path, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First().Mode, StringComparer.Ordinal);
            var types = model.Types.Where(t => t.Language == language).ToList();
            foreach (var mode in MetricModes)
            {
                var typesInMode = types.Where(t => modeByFile.TryGetValue(t.File, out var m) && m == mode).ToList();
                text.Append(CultureInfo.InvariantCulture,
                    $"  {mode}: files={files.Count(f => f.Mode == mode)} types={typesInMode.Count} members={typesInMode.Sum(t => t.Members.Count)}\n");
            }

            var reported = model.Extraction.Languages.Where(l => l.Language == language).ToList();
            var unresolved = reported.Any(l => l.UnresolvedSymbols is not null)
                ? reported.Sum(l => l.UnresolvedSymbols ?? 0).ToString(CultureInfo.InvariantCulture)
                : "none reported";
            text.Append($"  unresolved_symbols: {unresolved}\n");

            var reasons = files.Where(f => f.FallbackReason is not null)
                .GroupBy(f => f.FallbackReason!, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToList();
            if (reasons.Count == 0)
            {
                text.Append("  fallback_reasons: none\n");
            }

            foreach (var reason in reasons)
            {
                text.Append(CultureInfo.InvariantCulture, $"  fallback_reason {reason.Key}: files={reason.Count()}\n");
            }

            foreach (var languageReason in reported.Where(l => l.FallbackReason is not null)
                .Select(l => l.FallbackReason!).Distinct(StringComparer.Ordinal).OrderBy(r => r, StringComparer.Ordinal))
            {
                text.Append($"  language_fallback_reason: {languageReason}\n");
            }
        }
    }

    /// <summary>
    /// Null when the run may start; otherwise the first applicable fixed reason it must not (D-06, D-14). Nothing
    /// from a private fixture is echoed: not a directory name, not a path.
    /// </summary>
    public static string? Refusal(
        string fixturesDir, string privateOut, string repoRoot, Func<string, string?> getEnvironmentVariable)
    {
        if (!string.IsNullOrEmpty(getEnvironmentVariable(AcceptMode.Variable)))
        {
            return "accept mode is synthetic-only; unset VDIFF_FIXTURE_ACCEPT for a private run";
        }

        if (string.IsNullOrEmpty(fixturesDir) || !Directory.Exists(fixturesDir))
        {
            return "VDIFF_FIXTURES_DIR must name an existing directory";
        }

        if (IsInside(fixturesDir, repoRoot))
        {
            return "VDIFF_FIXTURES_DIR must be outside this repository";
        }

        if (string.IsNullOrEmpty(privateOut) || IsInside(privateOut, repoRoot))
        {
            return "VDIFF_PRIVATE_OUT must name a directory outside this repository";
        }

        List<string> names;
        try
        {
            names = Directory.EnumerateDirectories(fixturesDir).Select(d => Path.GetFileName(d)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "VDIFF_FIXTURES_DIR must name an existing directory";
        }

        if (names.Any(name => !Shapes.IsShape(name)))
        {
            return "VDIFF_FIXTURES_DIR may hold only directories named after the five shapes";
        }

        return names.Count == 0 ? "VDIFF_FIXTURES_DIR holds no shape directory" : null;
    }

    /// <summary>
    /// True when <paramref name="path"/> is <paramref name="root"/> or below it after both are taken through
    /// <see cref="FinalPath.Resolve"/>, so a link into the repository counts. The nearest existing ancestor is
    /// resolved and the missing rest appended, so an output directory that does not exist yet can be judged. A
    /// path that cannot be resolved counts as inside (fail closed).
    /// </summary>
    static bool IsInside(string path, string root)
    {
        try
        {
            return CliApp.IsSameOrUnder(FinalPath.Resolve(path), FinalPath.Resolve(root));
        }
        catch (VdiffException)
        {
            return true;
        }
    }

    /// <summary>
    /// Runs every shape directory under <paramref name="fixturesDir"/> in ordinal order and writes the details
    /// under <paramref name="privateOut"/>. A refusal is the only line and writes nothing.
    /// </summary>
    public static PrivateRunResult Run(
        string fixturesDir, string privateOut, string repoRoot, DateOnly date, Func<string, string?> getEnvironmentVariable)
    {
        if (Refusal(fixturesDir, privateOut, repoRoot, getEnvironmentVariable) is { } refusal)
        {
            return new PrivateRunResult([refusal], false);
        }

        try
        {
            return RunShapes(fixturesDir, privateOut, repoRoot, date);
        }
        catch (Exception)
        {
            // An exception from reading the fixtures or writing the results names a path, and an unhandled one
            // would reach the test output: the console gets one fixed line instead (T-02-28).
            return new PrivateRunResult([RunFailure], false);
        }
    }

    const string RunFailure = "the private run could not read or write its files; check VDIFF_FIXTURES_DIR and VDIFF_PRIVATE_OUT";

    static PrivateRunResult RunShapes(string fixturesDir, string privateOut, string repoRoot, DateOnly date)
    {
        Directory.CreateDirectory(privateOut);
        var stamp = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var lines = new List<string>();
        var rows = new List<ReportRow>();
        var failed = false;

        foreach (var directory in Directory.EnumerateDirectories(fixturesDir)
            .Where(d => Shapes.IsShape(Path.GetFileName(d)))
            .OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal))
        {
            var shape = Path.GetFileName(directory);
            var shapeOut = Path.Combine(privateOut, shape);
            Directory.CreateDirectory(shapeOut);

            string verdict;
            try
            {
                var loaded = FixtureLoader.Load(directory, FixtureKind.Private);
                var (outcomes, run, wall) = RunShapeTimed(loaded, Path.Combine(shapeOut, "out"), repoRoot);
                WriteMetrics(shapeOut, run.OutDir, wall);
                foreach (var outcome in outcomes.Where(o => o.MismatchDiff is not null))
                {
                    WriteText(Path.Combine(shapeOut, outcome.Row.Output + ".diff"), outcome.MismatchDiff!);
                }

                if (run.Stderr.Length > 0)
                {
                    WriteText(Path.Combine(shapeOut, "cli-stderr.txt"), run.Stderr);
                }

                rows.AddRange(outcomes.Select(o => o.Row));
                verdict = Aggregate(outcomes);
            }
            catch (Exception e)
            {
                // The text may hold a path or a name from the target: it goes to a file, never to a line.
                WriteText(Path.Combine(shapeOut, "error.txt"), e.ToString());
                rows.Add(new ReportRow(shape, "-", Fail, null, "the shape could not be run"));
                verdict = Fail;
            }

            failed |= string.Equals(verdict, Fail, StringComparison.Ordinal);
            lines.Add($"{shape}: {verdict} {stamp}");
        }

        WriteText(Path.Combine(privateOut, "fixture-report.md"), FixtureReport.Render(rows));
        WriteText(Path.Combine(privateOut, "private-run.txt"), string.Concat(lines.Select(l => l + "\n")));
        return new PrivateRunResult(lines, !failed);
    }

    /// <summary>
    /// The run the environment asks for, or null when <see cref="FixturesDirVariable"/> is unset or empty: an
    /// ordinary run, and CI, have no private fixtures and pass by design.
    /// </summary>
    public static PrivateRunResult? RunFromEnvironment(Func<string, string?> getEnvironmentVariable, string repoRoot, DateOnly date)
    {
        var fixturesDir = getEnvironmentVariable(FixturesDirVariable);
        if (string.IsNullOrEmpty(fixturesDir))
        {
            return null;
        }

        return Run(fixturesDir, getEnvironmentVariable(OutVariable) ?? "", repoRoot, date, getEnvironmentVariable);
    }

    static void WriteText(string path, string text) => File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));
}
