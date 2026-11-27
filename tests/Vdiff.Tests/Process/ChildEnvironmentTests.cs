using Vdiff.Core.Extraction;
using Vdiff.Core.Process;
using Vdiff.Tests.Support;

// The namespace is not Vdiff.Tests.Process: that name would shadow System.Diagnostics.Process
// for every other test class under Vdiff.Tests.
namespace Vdiff.Tests.ChildProcesses;

/// <summary>
/// No child process the tool starts inherits the access token, and git runs in the C locale so
/// the rename-limit warning is read in English (T-03-08, T-03-09, T-03-10). The real-process test
/// puts the token in the process environment on purpose: proving a child never sees it needs it
/// there, so the class runs in the <c>sidecar</c> collection and restores every variable.
/// </summary>
[Collection("sidecar")]
public class ChildEnvironmentTests
{
    static readonly string FakeSidecarPath = Path.Combine(
        AppContext.BaseDirectory, "Vdiff.FakeSidecar" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    static Dictionary<string, string?> Inherited() => new(StringComparer.Ordinal)
    {
        ["SYSTEM_ACCESSTOKEN"] = "secret-token-value",
        ["azure_devops_ext_pat"] = "secret-pat-value",
        ["LANGUAGE"] = "de",
        ["LC_ALL"] = "de_DE.UTF-8",
        ["GIT_DIR"] = "/elsewhere",
        ["FAKE_SIDECAR_MODE"] = "ok-empty",
        ["PATH"] = "/usr/bin",
    };

    [Fact]
    public void Git_environment_has_no_secret_variable_whatever_its_letter_case()
    {
        var env = GitCommand.BuildEnvironment(Inherited());

        Assert.DoesNotContain(env.Keys, k => k.Equals("SYSTEM_ACCESSTOKEN", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(env.Keys, k => k.Equals("AZURE_DEVOPS_EXT_PAT", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("secret-token-value", env.Values);
        Assert.DoesNotContain("secret-pat-value", env.Values);
    }

    [Fact]
    public void Git_environment_runs_in_the_c_locale_without_language()
    {
        var env = GitCommand.BuildEnvironment(Inherited());

        Assert.Equal("C", env["LC_ALL"]);
        Assert.False(env.ContainsKey("LANGUAGE"));
    }

    [Fact]
    public void Git_environment_keeps_the_existing_hardening()
    {
        var env = GitCommand.BuildEnvironment(Inherited());

        Assert.Equal("1", env["GIT_NO_LAZY_FETCH"]);
        Assert.Equal("0", env["GIT_OPTIONAL_LOCKS"]);
        Assert.Equal("0", env["GIT_TERMINAL_PROMPT"]);
        Assert.False(env.ContainsKey("GIT_DIR"));
        Assert.Equal("/usr/bin", env["PATH"]);
    }

    [Fact]
    public void Inherited_drops_both_secrets_and_keeps_everything_else()
    {
        var env = ChildEnvironment.Inherited(Inherited());

        Assert.DoesNotContain(env.Keys, k => k.Equals("SYSTEM_ACCESSTOKEN", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(env.Keys, k => k.Equals("AZURE_DEVOPS_EXT_PAT", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("ok-empty", env["FAKE_SIDECAR_MODE"]);
        Assert.Equal("de_DE.UTF-8", env["LC_ALL"]);
        Assert.Equal("/usr/bin", env["PATH"]);
    }

    [Fact]
    public void Sidecar_child_never_receives_the_access_token()
    {
        var marker = "token-" + Guid.NewGuid().ToString("N");
        var dumpFile = Path.Combine(Path.GetTempPath(), "vdiff-fake-env-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var scope = new EnvironmentScope(new Dictionary<string, string?>
            {
                ["SYSTEM_ACCESSTOKEN"] = marker,
                ["FAKE_SIDECAR_MODE"] = "dump-env",
                ["FAKE_SIDECAR_ENV_FILE"] = dumpFile,
            });
            var limits = new SidecarLimits(TimeSpan.FromSeconds(60), 1024 * 1024, 64 * 1024, TimeSpan.FromSeconds(10));

            var response = CppSidecar.Extract([], [], new SidecarCommand(FakeSidecarPath, []), limits);

            Assert.NotNull(response.Files);
            Assert.Empty(response.Files);
            var dump = File.ReadAllText(dumpFile);
            Assert.DoesNotContain("SYSTEM_ACCESSTOKEN", dump, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(marker, dump, StringComparison.Ordinal);
            Assert.Contains("FAKE_SIDECAR_MODE=dump-env", dump, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(dumpFile);
        }
    }
}
