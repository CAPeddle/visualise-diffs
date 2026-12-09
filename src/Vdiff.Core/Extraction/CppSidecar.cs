using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vdiff.Core.Process;

namespace Vdiff.Core.Extraction;

/// <summary>How to start the sidecar: an executable and any leading arguments (for example a runtime and a dll).</summary>
public sealed record SidecarCommand(string File, IReadOnlyList<string> LeadingArgs);

/// <summary>Limits for one sidecar run (T-01-05, T-01-32).</summary>
public sealed record SidecarLimits(TimeSpan Timeout, long MaxStdoutBytes, long MaxStderrBytes, TimeSpan ParseBudget)
{
    static readonly SidecarLimits BuiltIn =
        new(TimeSpan.FromSeconds(120), 64L * 1024 * 1024, 1024 * 1024, TimeSpan.FromSeconds(10));

    /// <summary>The built-in limits with the operational overrides of the process environment applied.</summary>
    public static SidecarLimits Default => FromEnvironment(Environment.GetEnvironmentVariable);

    /// <summary>
    /// The built-in limits, with <c>VDIFF_SIDECAR_TIMEOUT_SECONDS</c> (integer 1 to 1200) and
    /// <c>VDIFF_PARSE_BUDGET_MS</c> (integer 1 to 600000) overriding the 120 s timeout and the 10 s
    /// per-file parse budget so both can be exercised in a test. Anything else is ignored. The
    /// output and stderr caps cannot be overridden.
    /// </summary>
    public static SidecarLimits FromEnvironment(Func<string, string?> getEnvironmentVariable)
    {
        var seconds = ReadInteger(getEnvironmentVariable(CppSidecar.TimeoutVariable), 1, 1200);
        var milliseconds = ReadInteger(getEnvironmentVariable(CppSidecar.ParseBudgetVariable), 1, 600_000);
        return BuiltIn with
        {
            Timeout = seconds is { } s ? TimeSpan.FromSeconds(s) : BuiltIn.Timeout,
            ParseBudget = milliseconds is { } ms ? TimeSpan.FromMilliseconds(ms) : BuiltIn.ParseBudget,
        };
    }

    static int? ReadInteger(string? text, int min, int max) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
        && value >= min && value <= max
            ? value
            : null;
}

/// <summary>One file handed to the sidecar: a label path and the raw bytes.</summary>
public sealed record SidecarInput(string Path, byte[] Bytes);

public sealed record SidecarMember
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Access { get; init; } = "";
    public string Key { get; init; } = "";
    public string Signature { get; init; } = "";

    /// <summary>The declared type of a member of kind <c>field</c>; absent for any other member.</summary>
    public string? FieldType { get; init; }
    public int StartByte { get; init; }
    public int EndByte { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
}

public sealed record SidecarType
{
    public string Kind { get; init; } = "";
    public string Name { get; init; } = "";
    public string Scope { get; init; } = "";
    public IReadOnlyList<string> Bases { get; init; } = [];

    /// <summary>The C++/CLI lane marker (<c>ref</c>, <c>value</c>, <c>interface</c>, <c>enum</c>, <c>native-with-managed-members</c>); absent for a native type.</summary>
    public string? Managed { get; init; }
    public int StartByte { get; init; }
    public int EndByte { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
    public IReadOnlyList<SidecarMember> Members { get; init; } = [];
}

public sealed record SidecarFile
{
    public string Path { get; init; } = "";
    public string Status { get; init; } = "";
    public int ErrorNodes { get; init; }
    public IReadOnlyList<SidecarType> Types { get; init; } = [];
}

public sealed record SidecarResponse
{
    public string Schema { get; init; } = "";
    public string TreeSitter { get; init; } = "";
    public string TreeSitterCpp { get; init; } = "";
    public IReadOnlyList<string> MacrosBlanked { get; init; } = [];
    public IReadOnlyList<SidecarFile>? Files { get; init; }

    /// <summary>What the sidecar can do beyond the v0 baseline (<c>clr</c>); absent from an older sidecar.</summary>
    public IReadOnlyList<string>? Features { get; init; }
}

/// <summary>
/// Client of the Rust tree-sitter sidecar (ADR-001): builds the stdin manifest, runs the
/// sidecar as a bounded child process, and parses and checks its one JSON answer. Every
/// failure is a <see cref="VdiffException"/> that carries at most a stderr tail and never
/// file content, and the client fails closed: a bad exit, empty output, bad JSON, a wrong
/// schema or an unknown file status is an error, never a silently empty model.
/// </summary>
public static class CppSidecar
{
    public const string RequestSchema = "vdiff-cpp-ts-request/v0";
    public const string ResponseSchema = "vdiff-cpp-ts/v0";

    /// <summary>The <see cref="SidecarResponse.Features"/> entry that says the sidecar can scan C++/CLI files.</summary>
    public const string ClrFeature = "clr";

    /// <summary>
    /// The failure for a request that sent a C++/CLI file to a sidecar whose answer lacks the <see cref="ClrFeature"/>
    /// entry: an older sidecar ignores the per-file <c>clr</c> key and would return a lossy native parse.
    /// </summary>
    public const string MissingClrFeatureMessage =
        "the C++ sidecar cannot scan C++/CLI files (its response lacks the clr feature); rebuild vdiff-cpp-ts or point VDIFF_CPP_TS at a current build";

    const string EnvironmentVariable = "VDIFF_CPP_TS";
    public const string TimeoutVariable = "VDIFF_SIDECAR_TIMEOUT_SECONDS";
    public const string ParseBudgetVariable = "VDIFF_PARSE_BUDGET_MS";
    const string CargoCommand = "cargo build --release --locked --manifest-path extractors/cpp-ts/Cargo.toml";
    const int StderrInMessage = 1000;

    static readonly string BinaryName = "vdiff-cpp-ts" + (OperatingSystem.IsWindows() ? ".exe" : "");

    // Unknown JSON properties are ignored (the default), so the sidecar can add fields
    // without breaking this client.
    static readonly JsonSerializerOptions ResponseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    static readonly JsonSerializerOptions RequestOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Locates the sidecar from the app directory and the process environment.</summary>
    public static SidecarCommand Locate() =>
        Locate(AppContext.BaseDirectory, Environment.GetEnvironmentVariable);

    /// <summary>
    /// In order: the file named by the VDIFF_CPP_TS variable (set by the invoking user on their
    /// own machine, the same trust as PATH, T-01-09); the binary beside the app; the binary in
    /// <c>extractors/cpp-ts</c> beside the app; the cargo release build under the first folder
    /// found by walking up that holds <c>extractors/cpp-ts/Cargo.toml</c>.
    /// </summary>
    public static SidecarCommand Locate(string startDirectory, Func<string, string?> getEnvironmentVariable)
    {
        var fromVariable = getEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrEmpty(fromVariable))
        {
            if (File.Exists(fromVariable))
            {
                return new SidecarCommand(fromVariable, []);
            }

            throw new VdiffException(
                $"the {EnvironmentVariable} variable names a file that does not exist; unset it or point it at the vdiff-cpp-ts binary");
        }

        var beside = Path.Combine(startDirectory, BinaryName);
        if (File.Exists(beside))
        {
            return new SidecarCommand(beside, []);
        }

        var nested = Path.Combine(startDirectory, "extractors", "cpp-ts", BinaryName);
        if (File.Exists(nested))
        {
            return new SidecarCommand(nested, []);
        }

        for (var dir = Path.GetFullPath(startDirectory); dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (File.Exists(Path.Combine(dir, "extractors", "cpp-ts", "Cargo.toml")))
            {
                var built = Path.Combine(dir, "extractors", "cpp-ts", "target", "release", BinaryName);
                if (File.Exists(built))
                {
                    return new SidecarCommand(built, []);
                }

                break;
            }
        }

        throw new VdiffException(
            $"the C++ sidecar (vdiff-cpp-ts) was not found; build it with `{CargoCommand}` " +
            $"or set the {EnvironmentVariable} variable to the path of the binary " +
            $"(operational settings: {TimeoutVariable} 1-1200 s, default 120; {ParseBudgetVariable} 1-600000 ms, default 10000)");
    }

    /// <summary>
    /// The stdin manifest (protocol v0): one JSON header line ended by a line feed, then the
    /// raw bytes of each file back to back. Lengths are byte lengths of the content.
    /// </summary>
    public static byte[] BuildRequest(IReadOnlyList<SidecarInput> files, IReadOnlyList<string> blank, TimeSpan parseBudget) =>
        BuildRequest(files, blank, parseBudget, new HashSet<string>());

    /// <summary>One header entry of the request; <c>clr</c> is written only for a C++/CLI candidate, so a request without one is unchanged from v0.</summary>
    sealed record RequestFile(string Path, int Len, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Clr);

    /// <summary>
    /// The same manifest with <c>"clr":true</c> on the header entry of every file whose path is in
    /// <paramref name="clrPaths"/>, the candidates for the C++/CLI scanner (D-10).
    /// </summary>
    public static byte[] BuildRequest(
        IReadOnlyList<SidecarInput> files, IReadOnlyList<string> blank, TimeSpan parseBudget, IReadOnlySet<string> clrPaths)
    {
        // The sidecar accepts 1 to 600000 ms and refuses anything else with exit 2.
        var budgetMs = (long)parseBudget.TotalMilliseconds;
        if (budgetMs is < 1 or > 600_000)
        {
            throw new VdiffException("the per-file parse budget must be between 1 ms and 600000 ms");
        }

        var header = new
        {
            Schema = RequestSchema,
            Blank = blank,
            ParseBudgetMs = budgetMs,
            Files = files.Select(f => new RequestFile(f.Path, f.Bytes.Length, clrPaths.Contains(f.Path) ? true : null)).ToList(),
        };

        using var stream = new MemoryStream();
        stream.Write(JsonSerializer.SerializeToUtf8Bytes(header, RequestOptions));
        stream.WriteByte((byte)'\n');
        foreach (var file in files)
        {
            stream.Write(file.Bytes);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Parses and checks the sidecar's answer. A file with status "timeout" or "error" is
    /// returned with that status, never dropped (D-11); anything else is rejected.
    /// </summary>
    public static SidecarResponse ParseResponse(byte[] stdout, long maxBytes)
    {
        if (stdout.Length == 0)
        {
            throw new VdiffException("the sidecar produced no output");
        }

        if (stdout.Length > maxBytes)
        {
            throw new VdiffException($"the sidecar response is larger than the limit of {maxBytes} bytes");
        }

        SidecarResponse? response;
        try
        {
            response = JsonSerializer.Deserialize<SidecarResponse>(stdout, ResponseOptions);
        }
        catch (JsonException)
        {
            // The exception text can quote input, so it is not passed on.
            throw new VdiffException("the sidecar response is not valid JSON of the expected shape");
        }

        if (response is null)
        {
            throw new VdiffException("the sidecar response is not valid JSON of the expected shape");
        }

        if (!string.Equals(response.Schema, ResponseSchema, StringComparison.Ordinal))
        {
            throw new VdiffException($"the sidecar response has an unexpected schema (expected {ResponseSchema})");
        }

        if (response.Files is null)
        {
            throw new VdiffException("the sidecar response has no files list");
        }

        foreach (var file in response.Files)
        {
            if (file is null || file.Status is not ("ok" or "timeout" or "error"))
            {
                throw new VdiffException("the sidecar response has a file with a missing or unknown status (expected ok, timeout or error)");
            }
        }

        return response;
    }

    /// <summary>
    /// Runs the sidecar once, even with zero files so the version metadata is always present
    /// (ADR-001), through <see cref="BoundedProcess"/>.
    /// </summary>
    public static SidecarResponse Extract(
        IReadOnlyList<SidecarInput> files, IReadOnlyList<string> blank, SidecarCommand command, SidecarLimits limits) =>
        Extract(files, blank, command, limits, new HashSet<string>());

    /// <summary>
    /// As above, sending the files in <paramref name="clrPaths"/> with <c>clr</c>. When any file was sent that way
    /// and the answer lacks the <see cref="ClrFeature"/> entry the run fails with <see cref="MissingClrFeatureMessage"/>:
    /// a sidecar that ignores the key would return a lossy native parse (T-04-20).
    /// </summary>
    public static SidecarResponse Extract(
        IReadOnlyList<SidecarInput> files, IReadOnlyList<string> blank, SidecarCommand command, SidecarLimits limits,
        IReadOnlySet<string> clrPaths)
    {
        var request = BuildRequest(files, blank, limits.ParseBudget, clrPaths);
        var processLimits = new ProcessLimits(limits.Timeout, limits.MaxStdoutBytes, limits.MaxStderrBytes);
        var result = BoundedProcess.Run(command.File, command.LeadingArgs, processLimits, request, ChildEnvironment.Inherited());

        if (result.ExitCode != 0)
        {
            throw new VdiffException($"the sidecar exited with code {result.ExitCode}" + StderrSuffix(result));
        }

        if (result.Stdout.Length == 0)
        {
            throw new VdiffException("the sidecar produced no output" + StderrSuffix(result));
        }

        var response = ParseResponse(result.Stdout, limits.MaxStdoutBytes);
        if (files.Any(f => clrPaths.Contains(f.Path))
            && response.Features?.Contains(ClrFeature, StringComparer.Ordinal) != true)
        {
            throw new VdiffException(MissingClrFeatureMessage);
        }

        return response;
    }

    static string StderrSuffix(ProcessResult result)
    {
        var tail = result.StderrTail.Trim();
        if (tail.Length > StderrInMessage)
        {
            tail = tail[^StderrInMessage..];
        }

        return tail.Length > 0 ? ": " + tail : ".";
    }
}

