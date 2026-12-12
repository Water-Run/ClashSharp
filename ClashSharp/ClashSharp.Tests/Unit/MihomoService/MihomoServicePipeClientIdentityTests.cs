using System.IO.Pipes;
using System.Security.Principal;
using ClashSharp.MihomoService;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Tests.Unit.MihomoService;

/// <summary>Verifies the service accepts commands only from processes of the configured Clash# package family.</summary>
public sealed class MihomoServicePipeClientIdentityTests
{
    private const string PackageFamily = "ClashSharp.App_0123456789abc";

    /// <summary>Verifies the optional family argument parses, stays optional, and only accepts canonical family names.</summary>
    [Fact]
    public void Parse_AcceptsAnOptionalCanonicalPackageFamily()
    {
        using MihomoServiceTemporaryDirectory temporaryDirectory = new();
        string[] required =
        [
            "--mihomo", Path.Combine(temporaryDirectory.Path, "mihomo.exe"),
            "--config", Path.Combine(temporaryDirectory.Path, "runtime.yaml"),
            "--pipe-name", MihomoServiceIpcProtocol.BuildPipeName(MihomoServiceTestSupport.TestUserSid.Value, MihomoServiceTestSupport.Token),
            "--ipc-token", MihomoServiceTestSupport.Token,
            "--allowed-sid", MihomoServiceTestSupport.TestUserSid.Value,
        ];

        Assert.Null(MihomoServiceOptions.Parse(required).AllowedPackageFamily);
        Assert.Equal(PackageFamily, MihomoServiceOptions.Parse([.. required, "--allowed-package-family", PackageFamily]).AllowedPackageFamily);
        foreach (string invalid in new[] { "ClashSharp", "ClashSharp_0123456789ABC", "Clash Sharp_0123456789abc", "..\\x_0123456789abc", "ab_0123456789abc", PackageFamily + "x" })
        {
            Assert.Throws<ArgumentException>(() => MihomoServiceOptions.Parse([.. required, "--allowed-package-family", invalid]));
        }

        Assert.Throws<ArgumentException>(() => MihomoServiceOptions.Parse(
            [.. required, "--allowed-package-family", PackageFamily, "--allowed-package-family", PackageFamily]));
    }

    /// <summary>
    /// Verifies a client without the configured package identity is disconnected before any command runs,
    /// while the same request from a matching client is answered.
    /// </summary>
    [Theory]
    [InlineData(null, false, false)]
    [InlineData("Other.App_0123456789abc", false, false)]
    [InlineData("clashsharp.app_0123456789ABC", false, true)]
    [InlineData(PackageFamily, false, true)]
    [InlineData(null, true, true)]
    [InlineData("Other.App_0123456789abc", true, true)]
    public async Task PipeServer_AnswersOnlyClientsOfTheConfiguredPackageFamilyOrElevatedAdministrators(
        string? clientFamily, bool elevated, bool answered)
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        SecurityIdentifier sid = identity.User ?? throw new InvalidOperationException("The test identity has no user SID.");
        if (sid.IsWellKnown(WellKnownSidType.LocalSystemSid))
        {
            return;
        }

        using MihomoServiceTemporaryDirectory temporaryDirectory = new();
        string token = Convert.ToHexString(Guid.NewGuid().ToByteArray()).PadRight(64, '0').ToLowerInvariant();
        MihomoServiceOptions template = MihomoServiceTestSupport.CreateOptions(temporaryDirectory.Path, sid, token);
        MihomoServiceOptions options = new(template.MihomoPath, template.ConfigPath, template.PipeName, token, sid,
            template.ServiceDataDirectory, PackageFamily);
        MihomoServiceLogBuffer logs = new(options);
        MihomoRuntimeLogBuffer runtimeLogs = new(logs);
        await using MihomoChildSupervisor supervisor = new(
            options,
            new MihomoGenerationStore(options, protectDirectory: false),
            new MihomoEffectiveConfigurationMaterializer(protectDirectory: false),
            new FakeMihomoChildProcessLauncher([]),
            new FakeMihomoControllerReadinessProbe(),
            logs,
            runtimeLogs,
            startupObservationDelay: TimeSpan.Zero,
            restartBackoffs: [TimeSpan.Zero],
            stopTimeout: TimeSpan.FromSeconds(1),
            serviceVersion: "identity-test");
        FixedClientIdentity clientIdentity = new(clientFamily, elevated);
        MihomoServicePipeServer server = new(
            options,
            new MihomoServiceCommandProcessor(options, supervisor, logs,
                new MihomoServiceControllerBroker(supervisor, new MihomoNamedPipeControllerTransportFactory(), runtimeLogs, logs)),
            logs,
            clientIdentity);
        using CancellationTokenSource stopping = new();
        Task serverTask = server.RunAsync(stopping.Token);
        try
        {
            await using NamedPipeClientStream client = new(".", options.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(5));
            await client.ConnectAsync(deadline.Token);
            Guid requestId = Guid.NewGuid();
            MihomoServiceIpcRequest request = new()
            {
                ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
                RequestId = requestId,
                AuthenticationToken = token,
                Command = MihomoServiceIpcCommand.Hello,
            };
            Task exchange = Exchange(client, request, requestId, deadline.Token);

            if (answered)
            {
                await exchange;
            }
            else
            {
                await Assert.ThrowsAnyAsync<Exception>(() => exchange);
                Assert.Contains(logs.ReadLatest(20), line => line.Contains("Pipe client rejected", StringComparison.Ordinal));
            }

            Assert.Equal(1, clientIdentity.Reads);
        }
        finally
        {
            stopping.Cancel();
            await serverTask.WaitAsync(TestTimeouts.Completion);
        }
    }

    /// <summary>
    /// Verifies the Windows identity reader resolves a real connected client: this unpackaged test process has
    /// no package family, so a service configured with one would reject it.
    /// </summary>
    [Fact]
    public async Task WindowsIdentity_ReportsNoPackageForAnUnpackagedClientProcess()
    {
        string name = "clashsharp-identity-" + Guid.NewGuid().ToString("N");
        await using NamedPipeServerStream server = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using NamedPipeClientStream client = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(5));
        Task connecting = server.WaitForConnectionAsync(deadline.Token);
        await client.ConnectAsync(deadline.Token);
        await connecting;

        Assert.Null(WindowsMihomoServicePipeClientIdentity.Instance.ReadPackageFamilyName(server));
    }

    /// <summary>
    /// Verifies the Windows reader reports the real elevation of a connected client: Setup checks the deployed
    /// service from an elevated process outside the package, and before this the service rejected it, so every
    /// installation with the service failed its readiness check in a Windows Sandbox run.
    /// </summary>
    [Fact]
    public async Task WindowsIdentity_ReportsTheElevationOfTheConnectedClient()
    {
        string name = "clashsharp-elevation-" + Guid.NewGuid().ToString("N");
        await using NamedPipeServerStream server = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using NamedPipeClientStream client = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(5));
        Task connecting = server.WaitForConnectionAsync(deadline.Token);
        await client.ConnectAsync(deadline.Token);
        await connecting;
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();

        bool expected = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);

        Assert.Equal(expected, WindowsMihomoServicePipeClientIdentity.Instance.IsElevated(server));
    }

    private static async Task Exchange(NamedPipeClientStream client, MihomoServiceIpcRequest request, Guid requestId, CancellationToken token)
    {
        await MihomoServiceIpcFrameCodec.WriteRequestAsync(client, request, token);
        MihomoServiceIpcResponse response = await MihomoServiceIpcFrameCodec.ReadResponseAsync(client, token);
        Assert.True(response.Succeeded);
        Assert.Equal(requestId, response.RequestId);
        Assert.Equal("identity-test", response.Snapshot?.ServiceVersion);
    }

    private sealed class FixedClientIdentity(string? family, bool elevated) : IMihomoServicePipeClientIdentity
    {
        public int Reads { get; private set; }

        public string? ReadPackageFamilyName(NamedPipeServerStream pipe)
        {
            Reads++;
            return family;
        }

        public bool IsElevated(NamedPipeServerStream pipe) => elevated;
    }
}
