using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using SysProcess = System.Diagnostics.Process;

namespace Vdiff.Core.Process;

/// <summary>Limits applied to one child process run.</summary>
public sealed record ProcessLimits(TimeSpan Timeout, long MaxStdoutBytes, long MaxStderrBytes);

/// <summary>Outcome of a child process that finished inside its limits.</summary>
/// <param name="StderrTail">The last bytes of stderr up to the stderr cap, decoded as UTF-8.</param>
public sealed record ProcessResult(int ExitCode, byte[] Stdout, string StderrTail)
{
    public string StdoutText => Encoding.UTF8.GetString(Stdout);
}

/// <summary>
/// Runs a child process with an argument array (never a shell), a timeout, a stdout cap and
/// a stderr cap. Both output streams are drained concurrently as raw bytes. A breach of the
/// timeout or of the stdout cap kills the whole process tree and fails with a
/// <see cref="VdiffException"/> (T-01-05).
/// </summary>
public static class BoundedProcess
{
    const int StderrInMessage = 1000;

    public static ProcessResult Run(
        string file,
        IReadOnlyList<string> args,
        ProcessLimits limits,
        byte[]? stdin = null,
        IReadOnlyDictionary<string, string?>? env = null,
        string? workingDirectory = null,
        string? displayName = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = file,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        if (workingDirectory is not null)
        {
            psi.WorkingDirectory = workingDirectory;
        }

        if (env is not null)
        {
            psi.Environment.Clear();
            foreach (var (key, value) in env)
            {
                if (value is not null)
                {
                    psi.Environment[key] = value;
                }
            }
        }

        var shown = displayName ?? file;
        SysProcess process;
        try
        {
            process = SysProcess.Start(psi) ?? throw new VdiffException($"could not start '{shown}'");
        }
        catch (Win32Exception e)
        {
            throw new VdiffException($"could not start '{shown}': {e.Message}", e);
        }

        using (process)
        {
            var stdoutBuffer = new MemoryStream();
            var overflow = 0;
            var stderrTail = new TailBuffer(limits.MaxStderrBytes);

            var stdinTask = Task.Run(() => WriteStdin(process, stdin));
            var stdoutTask = Task.Run(() => DrainStdout(process, stdoutBuffer, limits.MaxStdoutBytes, () => Interlocked.Exchange(ref overflow, 1)));
            var stderrTask = Task.Run(() => DrainStderr(process, stderrTail));

            var timedOut = false;
            if (!process.WaitForExit(limits.Timeout))
            {
                timedOut = true;
                KillTree(process);
                process.WaitForExit();
            }

            // After a normal exit the pipes close with the child. A grandchild that inherited
            // them could keep a drain open, so the wait is bounded and ends in a tree kill.
            if (!Task.WaitAll([stdoutTask, stderrTask, stdinTask], TimeSpan.FromSeconds(10)))
            {
                KillTree(process);
                Task.WaitAll([stdoutTask, stderrTask, stdinTask], TimeSpan.FromSeconds(10));
            }

            var tail = stderrTail.ToString();
            if (timedOut)
            {
                throw new VdiffException(
                    $"'{shown}' exceeded the time limit of {limits.Timeout.TotalSeconds:0.##} s and was stopped" + Suffix(tail));
            }

            if (Volatile.Read(ref overflow) != 0)
            {
                throw new VdiffException(
                    $"'{shown}' wrote more than {limits.MaxStdoutBytes} bytes to stdout and was stopped" + Suffix(tail));
            }

            return new ProcessResult(process.ExitCode, stdoutBuffer.ToArray(), tail);
        }
    }

    static string Suffix(string stderrTail)
    {
        if (stderrTail.Length == 0)
        {
            return ".";
        }

        var shown = stderrTail.Length > StderrInMessage ? stderrTail[^StderrInMessage..] : stderrTail;
        return "; stderr: " + shown.Trim();
    }

    static void WriteStdin(SysProcess process, byte[]? stdin)
    {
        // A child that exits before reading all of stdin closes the pipe: the IOException is
        // expected (C18) and the exit code and stderr decide the result.
        try
        {
            var stream = process.StandardInput.BaseStream;
            if (stdin is { Length: > 0 })
            {
                stream.Write(stdin, 0, stdin.Length);
            }

            stream.Flush();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
        {
        }
        finally
        {
            try
            {
                process.StandardInput.Close();
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }
    }

    static void DrainStdout(SysProcess process, MemoryStream buffer, long cap, Action markOverflow)
    {
        var stream = process.StandardOutput.BaseStream;
        var chunk = new byte[81920];
        try
        {
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + read > cap)
                {
                    markOverflow();
                    KillTree(process);
                    return;
                }

                buffer.Write(chunk, 0, read);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
        }
    }

    static void DrainStderr(SysProcess process, TailBuffer tail)
    {
        var stream = process.StandardError.BaseStream;
        var chunk = new byte[8192];
        try
        {
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                tail.Append(chunk, read);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
        }
    }

    static void KillTree(SysProcess process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // already exited
        }
    }

    /// <summary>Keeps only the last <c>cap</c> bytes written; everything before is discarded.</summary>
    sealed class TailBuffer(long cap)
    {
        readonly MemoryStream _data = new();
        readonly object _lock = new();

        public void Append(byte[] chunk, int count)
        {
            lock (_lock)
            {
                _data.Write(chunk, 0, count);
                if (_data.Length > 2 * Math.Max(cap, 1))
                {
                    Trim();
                }
            }
        }

        void Trim()
        {
            var bytes = _data.ToArray();
            var keep = (int)Math.Min(cap, bytes.Length);
            _data.SetLength(0);
            _data.Write(bytes, bytes.Length - keep, keep);
        }

        public override string ToString()
        {
            lock (_lock)
            {
                Trim();
                return Encoding.UTF8.GetString(_data.ToArray());
            }
        }
    }
}

/// <summary>
/// The environment for any child the tool starts. The access token is never passed on: a git
/// or sidecar child has no use for it, and a child that logs its environment would leak it
/// (T-03-08, T-03-09).
/// </summary>
public static class ChildEnvironment
{
    /// <summary>Variables that carry a credential and are removed from every child environment.</summary>
    public static IReadOnlyList<string> SecretVariables { get; } = Array.AsReadOnly(["SYSTEM_ACCESSTOKEN", "AZURE_DEVOPS_EXT_PAT"]);

    /// <summary>
    /// The inherited environment (this process's own when <paramref name="inherited"/> is null),
    /// keyed case-insensitively, without the <see cref="SecretVariables"/>.
    /// </summary>
    public static Dictionary<string, string?> Inherited(IReadOnlyDictionary<string, string?>? inherited = null)
    {
        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (inherited is not null)
        {
            foreach (var (key, value) in inherited)
            {
                env[key] = value;
            }
        }
        else
        {
            foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
            {
                env[(string)entry.Key] = (string?)entry.Value;
            }
        }

        foreach (var name in SecretVariables)
        {
            env.Remove(name);
        }

        return env;
    }
}

/// <summary>
/// The single definition of the read-only git argument prefix and child environment. Production
/// code and the test snapshot helper both use it, so no git call can run a repository's
/// configured fsmonitor (which can execute a command or start a daemon that writes into
/// .git, T-01-30) or refresh the index. Production code never sets GIT_CONFIG_NOSYSTEM or
/// GIT_CONFIG_GLOBAL: the machine's global configuration may carry safe.directory entries.
/// Git is started by the absolute path resolved from the fully qualified entries of PATH, never
/// by its bare name, so a git file in the current directory, which in a pull-request build is the
/// pull request's checkout, is never started (review WR-05).
/// </summary>
public static class GitCommand
{
    static readonly string[] PrefixArguments = ["-c", "core.fsmonitor=false", "--no-optional-locks"];

    static readonly string[] RemovedVariables =
    [
        "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_NAMESPACE", "GIT_EXTERNAL_DIFF",
    ];

    /// <summary><c>-c core.fsmonitor=false --no-optional-locks</c>, placed before every git verb.</summary>
    public static IReadOnlyList<string> Prefix { get; } = Array.AsReadOnly(PrefixArguments);

    /// <summary>The full argument list for one git call against a repository.</summary>
    public static IReadOnlyList<string> Build(string repoPath, IEnumerable<string> verbArguments)
    {
        var args = new List<string>(PrefixArguments) { "-C", repoPath };
        args.AddRange(verbArguments);
        return args;
    }

    /// <summary>
    /// The environment for a git child: the inherited one, minus the variables that can
    /// redirect git to another repository, plus GIT_OPTIONAL_LOCKS=0, GIT_TERMINAL_PROMPT=0
    /// and GIT_NO_LAZY_FETCH=1 (a missing object in a partial clone then fails offline
    /// instead of being fetched into .git, T-01-08). The access token is removed
    /// (<see cref="ChildEnvironment"/>), and LC_ALL=C with LANGUAGE removed makes git's messages
    /// English, because the rename-limit warning is read from stderr (T-03-10).
    /// </summary>
    public static Dictionary<string, string?> BuildEnvironment(IReadOnlyDictionary<string, string?>? inherited = null)
    {
        var env = ChildEnvironment.Inherited(inherited);

        foreach (var name in RemovedVariables)
        {
            env.Remove(name);
        }

        env.Remove("LANGUAGE");
        env["LC_ALL"] = "C";
        env["GIT_OPTIONAL_LOCKS"] = "0";
        env["GIT_TERMINAL_PROMPT"] = "0";
        env["GIT_NO_LAZY_FETCH"] = "1";
        return env;
    }

    /// <summary>Runs git against a repository through <see cref="Start"/>.</summary>
    public static ProcessResult Run(string repoPath, IEnumerable<string> verbArguments, ProcessLimits limits, byte[]? stdin = null) =>
        Start(Build(repoPath, verbArguments), limits, stdin);

    /// <summary>Shown when PATH holds no usable git; the current directory is never searched.</summary>
    public const string GitNotFoundMessage =
        "git was not found in any absolute directory on the PATH; vdiff never starts git from the current directory";

    static readonly Lazy<string> ResolvedExecutable = new(
        () => FindExecutable(Environment.GetEnvironmentVariable("PATH"), Directory.GetCurrentDirectory(), IsExecutableFile)
              ?? throw new VdiffException(GitNotFoundMessage),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// The absolute path of the git every child is started from, resolved once from the process's
    /// PATH. Throws a <see cref="VdiffException"/> carrying <see cref="GitNotFoundMessage"/> when
    /// PATH holds no usable git.
    /// </summary>
    public static string Executable => ResolvedExecutable.Value;

    /// <summary>
    /// The first git in the fully qualified entries of <paramref name="pathValue"/>, or null. An
    /// empty entry, a relative entry (which covers <c>.</c>) and an entry equal to
    /// <paramref name="currentDirectory"/> are skipped, and the probe is only ever asked about a
    /// fully qualified path, so the current directory is never searched.
    /// </summary>
    internal static string? FindExecutable(string? pathValue, string currentDirectory, Func<string, bool> isExecutableFile)
    {
        if (string.IsNullOrEmpty(pathValue))
        {
            return null;
        }

        var windows = OperatingSystem.IsWindows();
        var name = windows ? "git.exe" : "git";
        var comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(currentDirectory));

        foreach (var raw in pathValue.Split(Path.PathSeparator))
        {
            var entry = windows ? Unquote(raw.Trim()) : raw;
            if (entry.Length == 0 || !Path.IsPathFullyQualified(entry))
            {
                continue;
            }

            if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(entry)), current, comparison))
            {
                continue;
            }

            var candidate = Path.GetFullPath(Path.Join(entry, name));
            if (isExecutableFile(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>An existing file; off Windows also one with an execute bit, as execvp would run it.</summary>
    internal static bool IsExecutableFile(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            return true;
        }

        const UnixFileMode anyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        return (File.GetUnixFileMode(path) & anyExecute) != 0;
    }

    /// <summary>
    /// Runs git, started from <see cref="Executable"/> and never by its bare name, with the
    /// <see cref="BuildEnvironment"/> environment. Messages name the program <c>git</c>, not its
    /// install path.
    /// </summary>
    public static ProcessResult Start(IReadOnlyList<string> arguments, ProcessLimits limits, byte[]? stdin = null) =>
        BoundedProcess.Run(Executable, arguments, limits, stdin, BuildEnvironment(), displayName: "git");

    static string Unquote(string entry) =>
        entry.Length >= 2 && entry[0] == '"' && entry[^1] == '"' ? entry[1..^1] : entry;
}
