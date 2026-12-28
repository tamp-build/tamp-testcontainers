using System.Diagnostics;
using Tamp;
using Xunit;
using Xunit.Abstractions;

namespace Tamp.Testcontainers.V4.Tests;

/// <summary>
/// What <c>docker info --format "{{.ServerVersion}}"</c> really returns, version by version, and what the probe makes of
/// it. Every triple below was recorded on 2026-12-28: the Linux ones from the official <c>docker:VERSION-cli</c> images,
/// the Windows ones from the static builds at download.docker.com and Docker Desktop's CLI. The server errors come from
/// a fake daemon that answers <c>/info</c> with HTTP 500.
/// </summary>
[Collection(DockerCliCollection.Name)]
public sealed class DockerInfoVerdictTests(ITestOutputHelper output)
{
    private const string LinuxTcp = "Cannot connect to the Docker daemon at tcp://127.0.0.1:1. Is the docker daemon running?\n";
    private const string LinuxSocket = "Cannot connect to the Docker daemon at unix:///var/run/nothing.sock. Is the docker daemon running?\n";
    private const string LinuxSocket29 = "failed to connect to the docker API at unix:///var/run/nothing.sock; check if the path is correct and if the daemon is running: dial unix /var/run/nothing.sock: connect: no such file or directory\n";
    private const string WindowsPipe = "error during connect: Get \"http://%2F%2F.%2Fpipe%2Fnone/v1.48/info\": open //./pipe/none: The system cannot find the file specified.\n";
    private const string ServerError = "Error response from daemon: made-up server error\n";
    private const string Template2010 = "template: :1:2: executing \"\" at <.ServerVersion>: reflect: indirection through nil pointer to embedded struct field Info\n";

    public static TheoryData<string, int, string, string> NoDaemon => new()
    {
        { "20.10 linux, nothing listens", 1, "\n", Template2010 },
        { "23.0 linux, nothing listens", 0, "\n", LinuxTcp },
        { "23.0 linux, no socket", 0, "\n", LinuxSocket },
        { "27.5.1 linux, nothing listens", 0, "\n", LinuxTcp },
        { "28.0.4 linux, nothing listens", 0, "\n", LinuxTcp },
        { "28.0.4 windows, no pipe", 0, "\n", WindowsPipe },
        { "28.1 linux, nothing listens", 1, "\n", LinuxTcp },
        { "29.8 linux, no socket", 1, "\n", LinuxSocket29 },
        { "23.0.6 windows, server error", 0, "\n", ServerError },
        { "28.1.0 windows, server error", 0, "\n", ServerError },
        { "29.8.0 windows, server error", 0, "\n", ServerError },
    };

    private static DockerCapability Probe(int exit, string stdout, string stderr) => Testcontainers.ProbeCore(
        fileExists: p => p == "/var/run/docker.sock",
        envGet: _ => null,
        runDockerInfo: () => (exit, stdout, stderr));

    [Theory]
    [MemberData(nameof(NoDaemon))]
    public void Without_A_Daemon_That_Answers_Docker_Is_Unavailable_And_The_Reason_Is_The_Clis_Own(string cli, int exit, string stdout, string stderr)
    {
        var cap = Probe(exit, stdout, stderr);

        Assert.False(cap.IsAvailable, cli);
        var firstLine = stderr.TrimEnd('\n');
        Assert.Contains(firstLine, cap.UnavailableReason);
        Assert.Contains($"exited {exit}", cap.UnavailableReason);
        Assert.Equal(firstLine, cap.DockerInfoOutput);

        var ex = Assert.Throws<TestcontainersUnavailableException>(() => Testcontainers.ThrowIfUnavailable(cap, "needs Postgres"));
        Assert.Same(cap, ex.Capability);
        Assert.Contains(firstLine, ex.Message);
        Assert.Contains("needs Postgres", ex.Message);
    }

    [Theory]
    [InlineData("29.8.0\n")] // every CLI from 20.10 to 29.8, against a 29.8.0 daemon
    [InlineData("29.8.0\r\n")]
    [InlineData("29.8.0")]
    public void With_A_Server_Version_Docker_Is_Available(string stdout)
    {
        var cap = Probe(0, stdout, "");

        Assert.True(cap.IsAvailable);
        Assert.Null(cap.UnavailableReason);
        Assert.Equal("29.8.0", cap.DockerInfoOutput);
        Testcontainers.ThrowIfUnavailable(cap, hint: null);
    }

    [Fact]
    public void A_Warning_On_Stderr_Does_Not_Hide_A_Server_Version()
    {
        Assert.True(Probe(0, "29.8.0\n", "WARNING: something about the client configuration\n").IsAvailable);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\r\n")]
    [InlineData("  \n")]
    public void Exit_0_With_Nothing_At_All_Is_Unavailable(string stdout)
    {
        var cap = Probe(0, stdout, "");

        Assert.False(cap.IsAvailable);
        Assert.Contains("no server version", cap.UnavailableReason);
    }

    [Fact]
    public void Output_That_Arrives_After_The_Process_Has_Exited_Is_Still_Returned()
    {
        // The command ends at once and leaves its stdout to a child that writes a second later, so at the moment of the
        // exit the output is certainly not there yet. With a plain command that is a race the reads usually win.
        var (exe, args) = OperatingSystem.IsWindows()
            ? ("cmd.exe", "/d /c start /b cmd /d /c \"ping -n 2 127.0.0.1 >nul & echo 27.5.1\"")
            : ("/bin/sh", "-c \"(sleep 1; echo 27.5.1) &\"");
        var guard = TimeSpan.FromSeconds(180);

        var sw = Stopwatch.StartNew();
        var (exit, stdout, stderr) = Testcontainers.RunAndCapture(exe, args, guard, guard);
        output.WriteLine($"exit={exit} elapsed={sw.Elapsed} stdout=[{stdout}] stderr=[{stderr}]");

        Assert.Equal(0, exit);
        Assert.Equal("27.5.1", stdout.Trim());
    }

    // ---- the docker CLI on this machine, whatever its version ----

    [DockerCliTheory]
    [InlineData("tcp://127.0.0.1:1")]
    [InlineData("local")]
    public void The_Real_Cli_Without_A_Daemon_Is_Unavailable(string host)
    {
        // DOCKER_HOST of this process only: the daemon, its settings and its contexts are not touched.
        if (host == "local")
            host = OperatingSystem.IsWindows() ? "npipe:////./pipe/tamp-testcontainers-none" : "unix:///tmp/tamp-testcontainers-none.sock";
        var before = Environment.GetEnvironmentVariable("DOCKER_HOST");
        Environment.SetEnvironmentVariable("DOCKER_HOST", host);
        try
        {
            var sw = Stopwatch.StartNew();
            var cap = Testcontainers.Probe(TimeSpan.FromSeconds(180));
            output.WriteLine($"{ClientVersion()}: elapsed={sw.Elapsed} {cap}");

            Assert.False(cap.IsAvailable, cap.ToString());
            Assert.False(string.IsNullOrWhiteSpace(cap.DockerInfoOutput), cap.ToString());
            Assert.Throws<TestcontainersUnavailableException>(() => Testcontainers.RequireOrSkip());
        }
        finally
        {
            Environment.SetEnvironmentVariable("DOCKER_HOST", before);
        }
    }

    private static string ClientVersion()
    {
        var guard = TimeSpan.FromSeconds(180);
        return Testcontainers.RunAndCapture(Tool.TryFromPath("docker")!.Executable.Value, "--version", guard, guard).Stdout.Trim();
    }
}

/// <summary>The tests that read or set <c>DOCKER_HOST</c> run one after the other.</summary>
[CollectionDefinition(Name)]
public sealed class DockerCliCollection
{
    public const string Name = "docker CLI";
}

/// <summary>A theory that needs the docker CLI on PATH, but no daemon.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class DockerCliTheoryAttribute : TheoryAttribute
{
    public DockerCliTheoryAttribute()
    {
        if (Tool.TryFromPath("docker") is null) Skip = "The docker CLI is not on PATH.";
    }
}
