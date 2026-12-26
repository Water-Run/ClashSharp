using System.IO.Pipes;
using System.Security.Principal;
using ClashSharp.MihomoService;
using ClashSharp.ServiceProtocol;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Tests.Unit.MihomoService;

/// <summary>Simulates the user's own processes racing the LocalSystem service while it copies a local provider.</summary>
/// <remarks>
/// The provider tree belongs to the user. The service checks the path by name and then copies as SYSTEM, so a
/// swap between the two would let the user choose what SYSTEM reads. The copy must follow what was opened.
/// </remarks>
public sealed class ProviderStagingRaceTests
{
    private const string Payload = "payload: [example.com]\n";
    private const string Configuration = "rule-providers:\n  local:\n    type: file\n    behavior: domain\n    path: rules/local.yaml\n";

    [Fact]
    public async Task DirectorySwappedForALinkAfterItsChecks_IsRefusedAndNothingIsCopied()
    {
        using MihomoServiceTemporaryDirectory temporaryDirectory = new();
        string source = Path.Combine(temporaryDirectory.Path, "source");
        string rules = Path.Combine(source, "rules");
        Directory.CreateDirectory(rules);
        await File.WriteAllTextAsync(Path.Combine(rules, "local.yaml"), Payload);
        string outside = Path.Combine(temporaryDirectory.Path, "outside");
        Directory.CreateDirectory(outside);
        // Same length, so only the handle check, not the length check, can refuse it.
        await File.WriteAllTextAsync(Path.Combine(outside, "local.yaml"), new string('s', Payload.Length));
        string runtime = Path.Combine(temporaryDirectory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        MihomoRuntimeAssetStager stager = new(geoDataDirectory: null, sourceAssetRoot: source, protectDirectory: false)
        {
            ProviderPathChecked = checkedPath =>
            {
                Directory.Delete(rules, recursive: true);
                _ = Directory.CreateSymbolicLink(rules, outside);
            },
        };

        MihomoRuntimeAssetException failure = await Assert.ThrowsAsync<MihomoRuntimeAssetException>(() =>
            stager.PrepareAsync(Load(Configuration), Path.Combine(source, "config.yaml"), runtime, CancellationToken.None));

        Assert.Equal("provider.path_invalid", failure.ErrorCode);
        Assert.Empty(Directory.GetFiles(runtime, "*", SearchOption.AllDirectories));
    }

    /// <summary>A linked ancestor is refused, as the service already refuses it for the configuration file itself.</summary>
    [Fact]
    public async Task ConfigurationRootUnderALinkedAncestor_IsRefused()
    {
        using MihomoServiceTemporaryDirectory temporaryDirectory = new();
        string realParent = Path.Combine(temporaryDirectory.Path, "moved-app-data");
        string rules = Path.Combine(realParent, "source", "rules");
        Directory.CreateDirectory(rules);
        await File.WriteAllTextAsync(Path.Combine(rules, "local.yaml"), Payload);
        string linkedParent = Path.Combine(temporaryDirectory.Path, "app-data");
        _ = Directory.CreateSymbolicLink(linkedParent, realParent);
        string source = Path.Combine(linkedParent, "source");
        string runtime = Path.Combine(temporaryDirectory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        MihomoRuntimeAssetStager stager = new(geoDataDirectory: null, sourceAssetRoot: source, protectDirectory: false);

        MihomoRuntimeAssetException failure = await Assert.ThrowsAsync<MihomoRuntimeAssetException>(() =>
            stager.PrepareAsync(Load(Configuration), Path.Combine(source, "config.yaml"), runtime, CancellationToken.None));

        Assert.Equal("provider.path_invalid", failure.ErrorCode);
        Assert.Empty(Directory.GetFiles(runtime, "*", SearchOption.AllDirectories));
    }

    /// <summary>Swaps an ancestor of the configuration root for a link to a look-alike tree while providers are staged.</summary>
    /// <remarks>Whether Windows lets the swap happen or not, SYSTEM must never copy the look-alike's content.</remarks>
    [Fact]
    public async Task AncestorSwappedDuringStaging_NeverCopiesOutsideContent()
    {
        using MihomoServiceTemporaryDirectory temporaryDirectory = new();
        string parent = Path.Combine(temporaryDirectory.Path, "generation");
        string source = Path.Combine(parent, "mihomo");
        Directory.CreateDirectory(Path.Combine(source, "rules"));
        await File.WriteAllTextAsync(Path.Combine(source, "rules", "local.yaml"), Payload);
        string lookAlike = Path.Combine(temporaryDirectory.Path, "look-alike");
        Directory.CreateDirectory(Path.Combine(lookAlike, "mihomo", "rules"));
        string outsideContent = new('s', Payload.Length);
        await File.WriteAllTextAsync(Path.Combine(lookAlike, "mihomo", "rules", "local.yaml"), outsideContent);
        string runtime = Path.Combine(temporaryDirectory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        bool moved = false;
        MihomoRuntimeAssetStager stager = new(geoDataDirectory: null, sourceAssetRoot: source, protectDirectory: false)
        {
            ProviderPathChecked = checkedPath =>
            {
                try
                {
                    Directory.Move(parent, parent + "-moved");
                    moved = true;
                    _ = Directory.CreateSymbolicLink(parent, lookAlike);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The pinned root may keep its ancestors from being renamed; that also defeats the swap.
                }
            },
        };

        Exception? failure = await Record.ExceptionAsync(() =>
            stager.PrepareAsync(Load(Configuration), Path.Combine(source, "config.yaml"), runtime, CancellationToken.None));

        foreach (string copy in Directory.GetFiles(runtime, "*.yaml", SearchOption.AllDirectories))
        {
            Assert.NotEqual(outsideContent, await File.ReadAllTextAsync(copy));
        }

        // Once the original tree moved away, staging must fail; while it stayed, staging must succeed.
        if (moved)
        {
            Assert.NotNull(failure);
        }
        else
        {
            Assert.Null(failure);
        }
    }

    [Fact]
    public async Task StagingRejectsOversizedConfigurationBeforeHashComparison()
    {
        using MihomoServiceTemporaryDirectory temp = new();
        var options = MihomoServiceTestSupport.CreateOptions(temp.Path);
        await using (FileStream file = File.Create(options.ConfigPath))
        {
            file.SetLength(8 * 1024 * 1024 + 1);
        }
        MihomoGenerationStore store = new(options, protectDirectory: false);
        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            store.StageAsync(1, MihomoServiceTestSupport.ComputeHash("different"), default));
        Assert.Empty(Directory.EnumerateFiles(options.ServiceDataDirectory));
    }

    [Fact]
    public async Task PipeReloadRejectsALinkedSourceWithACorrelatedReplyAndKeepsTheLastChild()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        SecurityIdentifier user = Assert.IsType<SecurityIdentifier>(identity.User);
        if (user.IsWellKnown(WellKnownSidType.LocalSystemSid)) { return; }

        await using MihomoChildSupervisorTestContext context = new([new("first", 123), new("replacement", 124)]);
        string token = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var endpoint = MihomoServiceTestSupport.CreateOptions(Path.GetDirectoryName(context.Options.ConfigPath)!, user, token);
        MihomoServiceCommandProcessor processor = new(endpoint, context.Supervisor, context.Logs, context.ControllerBroker);
        MihomoServicePipeServer server = new(endpoint, processor, context.Logs);
        using CancellationTokenSource stopping = new(TestTimeouts.Completion);
        Task run = server.RunAsync(stopping.Token);
        try
        {
            MihomoServiceIpcResponse hello = await ExchangeAsync(MihomoServiceIpcCommand.Hello);
            string original = context.WriteConfiguration("mixed-port: 7801\n");
            Assert.True((await ExchangeAsync(MihomoServiceIpcCommand.Start, 1, original)).Succeeded);

            string update = context.WriteConfiguration("mixed-port: 7802\n");
            string link = context.Options.ConfigPath + ".second-name";
            Assert.True(CreateHardLink(link, context.Options.ConfigPath, 0));
            var rejected = await ExchangeAsync(MihomoServiceIpcCommand.Reload, 2, update);
            Assert.False(rejected.Succeeded);
            Assert.Equal("service.child.configuration_untrusted", rejected.ErrorCode);
            var current = await ExchangeAsync(MihomoServiceIpcCommand.Status);
            Assert.Equal(hello.Snapshot!.SessionId, current.Snapshot!.SessionId);
            Assert.Equal(1, current.Snapshot.ActiveGeneration);
            Assert.Equal(original, current.Snapshot.ActiveConfigurationHash);
            Assert.Single(context.Launcher.Requests);

            File.Delete(link);
            var accepted = await ExchangeAsync(MihomoServiceIpcCommand.Reload, 2, update);
            Assert.True(accepted.Succeeded);
            Assert.Equal(2, accepted.Snapshot!.ActiveGeneration);
            Assert.True((await ExchangeAsync(MihomoServiceIpcCommand.Stop)).Succeeded);
        }
        finally
        {
            stopping.Cancel();
            await run.WaitAsync(TestTimeouts.Completion);
        }

        async Task<MihomoServiceIpcResponse> ExchangeAsync(MihomoServiceIpcCommand command, long? generation = null, string? hash = null)
        {
            using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(10));
            await using NamedPipeClientStream pipe = new(".", endpoint.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(deadline.Token);
            MihomoServiceIpcRequest request = new()
            {
                ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
                AuthenticationToken = token,
                RequestId = Guid.NewGuid(),
                Command = command,
                Generation = generation,
                ConfigurationHash = hash,
            };
            await MihomoServiceIpcFrameCodec.WriteRequestAsync(pipe, request, deadline.Token);
            var response = await MihomoServiceIpcFrameCodec.ReadResponseAsync(pipe, deadline.Token);
            Assert.Null(response.ValidateFor(request));
            return response;
        }
    }

    [Fact]
    public async Task StagingRejectsHardLinkedConfigurations()
    {
        using MihomoServiceTemporaryDirectory temp = new();
        var options = MihomoServiceTestSupport.CreateOptions(temp.Path);
        string original = Path.Combine(temp.Path, "original.yaml");
        string text = MihomoServiceTestSupport.BuildManagedServiceConfiguration("mixed-port: 7890\n");
        await File.WriteAllTextAsync(original, text);
        Assert.True(CreateHardLink(options.ConfigPath, original, 0));
        MihomoGenerationStore store = new(options, protectDirectory: false);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.StageAsync(1, MihomoServiceTestSupport.ComputeHash(text), default));
        Assert.Empty(Directory.EnumerateFiles(options.ServiceDataDirectory));
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", ExactSpelling = true,
        CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
    private static extern bool CreateHardLink(string link, string existing, nint securityAttributes);

    [Theory]
    [InlineData("proxies: [{name: Test, type: ssh, private-key: file}]")]
    [InlineData("proxies: [{name: Test, type: tailscale, State_Dir: file}]")]
    [InlineData("proxies: [{name: Test, type: easytier, listeners: []}]")]
    [InlineData("proxies: [{name: Test, type: ss, cert-file: file}]")]
    [InlineData("proxies: [{name: Test, type: ss, <<: {udp: true}}]")]
    [InlineData("proxies: [plain]")]
    [InlineData("not-a-proxy-document")]
    public async Task LocalProviderIsValidatedBeforeAnyCopy(string payload)
    {
        using MihomoServiceTemporaryDirectory temp = new();
        string runtime = Directory.CreateDirectory(Path.Combine(temp.Path, "runtime")).FullName;
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "nodes.yaml"), payload);
        MihomoRuntimeAssetStager stager = new(null, temp.Path, false);
        var source = Load("proxy-providers: {p: {Type: File, Path: nodes.yaml}}");
        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            stager.PrepareAsync(source, Path.Combine(temp.Path, "config.yaml"), runtime, default));
        Assert.Empty(Directory.EnumerateFiles(runtime, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task LocalProviderPublishesOnlyCheckedInlineEntries()
    {
        using MihomoServiceTemporaryDirectory temp = new();
        string runtime = Directory.CreateDirectory(Path.Combine(temp.Path, "runtime")).FullName;
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "nodes.yaml"), "proxies: [{name: Exit, type: http, server: example.invalid, port: 80}]");
        MihomoRuntimeAssetStager stager = new(null, temp.Path, false);
        var source = Load("proxy-providers: {p: {Type: File, Path: nodes.yaml}}");
        Assert.Empty(await stager.PrepareAsync(source, Path.Combine(temp.Path, "config.yaml"), runtime, default));
        var provider = Assert.IsType<YamlMappingNode>(source["proxy-providers"]["p"]);
        Assert.Equal("inline", provider["type"].ToString());
        Assert.Equal("Exit", provider["payload"][0]["name"].ToString());
        Assert.False(provider.Children.ContainsKey("Path"));
        Assert.False(provider.Children.ContainsKey("path"));
    }

    private static YamlMappingNode Load(string text)
    {
        YamlStream stream = new();
        stream.Load(new StringReader(text));
        return (YamlMappingNode)stream.Documents[0].RootNode;
    }
}
