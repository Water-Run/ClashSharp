extern alias ClashSharpUi;

using System.Text;
using ClashSharp.ApplicationModel.Processes;
using ClashSharp.Infrastructure.Processes;
using ClashSharp.MihomoService;
using ClashSharp.Model;
using ClashSharp.Tests.Unit.MihomoService;
using Xunit.Abstractions;
using RuntimeConfigurationBuilder = ClashSharpUi::ClashSharp.Service.MihomoRuntimeConfigurationBuilder;

namespace ClashSharp.Tests.Integration;

/// <summary>
/// Differential checks between Clash#'s view of a configuration and what the pinned bundled core does with it.
/// </summary>
/// <remarks>
/// Each case hides a key behind a YAML spelling and gives it a value the core rejects only when it reads that key.
/// Clash# must either refuse the document or produce text the core accepts; a document that Clash# accepts and the
/// core rejects means the key reached mihomo without Clash# seeing it. The core runs with -t, which parses and
/// validates without opening listeners, changing routes or contacting the network.
/// </remarks>
public sealed class ConfigurationDifferentialNativeTests(ITestOutputHelper output)
{
    private const string ControllerSecret = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Body = "proxies: []\nproxy-groups: []\nrules:\n  - MATCH,DIRECT\n";

    /// <summary>Gets spellings of the application-owned root key <c>mode</c> carrying a value the core refuses.</summary>
    public static TheoryData<string, string> SmuggledModeDocuments => new()
    {
        { "plain", Body + "mode: poisonmode\n" },
        { "single-quoted", Body + "'mode': poisonmode\n" },
        { "double-quoted", Body + "\"mode\": poisonmode\n" },
        { "hex-escape", Body + "\"\\x6dode\": poisonmode\n" },
        { "unicode-escape", Body + "\"\\u006dode\": poisonmode\n" },
        { "escaped-line-break", Body + "\"mo\\\n  de\": poisonmode\n" },
        { "space-before-colon", Body + "mode : poisonmode\n" },
        { "explicit-key", Body + "? mode\n: poisonmode\n" },
        { "explicit-tagged-key", Body + "? !!str mode\n: poisonmode\n" },
        { "str-tag", Body + "!!str mode: poisonmode\n" },
        { "non-specific-tag", Body + "! mode: poisonmode\n" },
        { "binary-tag", Body + "!!binary bW9kZQ==: poisonmode\n" },
        { "verbatim-binary-tag", Body + "!<tag:yaml.org,2002:binary> bW9kZQ==: poisonmode\n" },
        { "tag-directive-binary", "%TAG !e! tag:yaml.org,2002:\n---\n" + Body + "!e!binary bW9kZQ==: poisonmode\n" },
        { "anchored-key-alias", Body + "x-name: &k mode\n*k : poisonmode\n" },
        { "anchored-value", Body + "x-value: &v poisonmode\nmode: *v\n" },
        { "flow-root", "{proxies: [], proxy-groups: [], rules: ['MATCH,DIRECT'], mode: poisonmode}\n" },
        { "yaml-directive", "%YAML 1.1\n---\n" + Body + "mode: poisonmode\n" },
        { "document-markers", "---\n" + Body + "mode: poisonmode\n...\n" },
        { "byte-order-mark", "\uFEFF" + Body + "mode: poisonmode\n" },
        { "crlf", (Body + "mode: poisonmode\n").Replace("\n", "\r\n", StringComparison.Ordinal) },
        { "root-merge", Body + "<<: {mode: poisonmode}\n" },
        { "root-merge-alias", Body + "x-base: &b {mode: poisonmode}\n<<: *b\n" },
        { "tagged-merge", Body + "!!merge <<: {mode: poisonmode}\n" },
        { "duplicate", Body + "mode: rule\nmode: poisonmode\n" },
        { "case-variant", Body + "Mode: poisonmode\n" },
        { "underscore-variant", Body + "log_level: poisonlevel\n" },
    };

    /// <summary>Verifies no spelling of an application-owned root key survives the overlay into the core.</summary>
    [Theory]
    [MemberData(nameof(SmuggledModeDocuments))]
    public async Task AppOverlay_NeverLetsTheCoreReadAKeyClashSharpOwns(string spelling, string document)
    {
        string? managed;
        try
        {
            managed = RuntimeConfigurationBuilder.OverrideRuntimeKeys(
                document, 17999, ClashSharpMode.RuleTakeover, false, ControllerSecret);
        }
        catch (Exception refusal) when (refusal is ArgumentException or InvalidOperationException)
        {
            output.WriteLine($"{spelling}: refused by Clash# ({refusal.GetType().Name}: {refusal.Message})");
            return;
        }

        CoreVerdict verdict = await TestWithBundledCoreAsync(managed);
        output.WriteLine($"{spelling}: Clash# accepted; core exit {verdict.ExitCode}{Environment.NewLine}{verdict.Diagnostic}");
        Assert.True(
            verdict.Accepted,
            $"'{spelling}' passed the Clash# overlay but the core rejected the result, so it read a key Clash# owns.{Environment.NewLine}{verdict.Diagnostic}");
    }

    /// <summary>Verifies the core reads case and underscore variants of proxy fields, the premise of the service rule.</summary>
    [Theory]
    [InlineData("Private_Key")]
    [InlineData("PRIVATE-KEY")]
    [InlineData("private_key")]
    public async Task BundledCore_ReadsProxyFieldsThroughCaseAndUnderscoreVariants(string key)
    {
        string document = "mixed-port: 17999\nproxies:\n  - {name: s, type: ssh, server: 192.0.2.1, port: 22, username: u, "
            + key + ": C:/clashsharp-differential-missing/id_rsa}\nrules:\n  - MATCH,DIRECT\n";

        CoreVerdict verdict = await TestWithBundledCoreAsync(document);

        Assert.False(verdict.Accepted, verdict.Diagnostic);
        Assert.Contains("clashsharp-differential-missing", verdict.Diagnostic, StringComparison.Ordinal);
    }

    /// <summary>Verifies the LocalSystem policy refuses every spelling of a credential field that the core would read.</summary>
    [Theory]
    [InlineData("type: ssh, Private_Key: id_rsa")]
    [InlineData("type: ssh, PRIVATE-KEY: id_rsa")]
    [InlineData("type: ssh, private_key: id_rsa")]
    [InlineData("type: ss, Private_Key_Path: id_rsa")]
    [InlineData("type: ss, CLIENT_CERT: cert.pem")]
    [InlineData("type: ss, Key_File: key.pem")]
    [InlineData("type: ss, State_Dir: state")]
    public void ServicePolicy_RefusesCaseAndUnderscoreVariantsOfFileFields(string fields)
    {
        string text = MihomoServiceTestSupport.BuildManagedServiceConfiguration(
            "mixed-port: 7890\nproxies:\n  - {name: n, server: example.invalid, port: 1, " + fields + "}\n");

        Assert.Throws<MihomoServiceConfigurationTrustException>(
            () => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(text));
    }

    private static async Task<CoreVerdict> TestWithBundledCoreAsync(string configuration)
    {
        string assemblyDirectory = Path.GetDirectoryName(typeof(RuntimeConfigurationBuilder).Assembly.Location)!;
        string binaryPath = Path.Combine(assemblyDirectory, "Binaries", "mihomo.exe");
        Assert.True(File.Exists(binaryPath), $"Required bundled core is missing: {binaryPath}");
        string directory = Path.Combine(Path.GetTempPath(), "clashsharp-differential-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "config.yaml");
            await File.WriteAllTextAsync(path, configuration, new UTF8Encoding(false));
            ProcessRequest request = new(binaryPath, ["-t", "-d", directory, "-f", path],
                TimeSpan.FromSeconds(30), workingDirectory: directory);
            ProcessRunResult result = await new WindowsProcessRunner().RunAsync(request, CancellationToken.None);
            string diagnostic = $"Outcome={result.Outcome}; ExitCode={result.ExitCode}; Failure={result.FailureMessage}"
                + $"{Environment.NewLine}stdout: {result.StandardOutput}{Environment.NewLine}stderr: {result.StandardError}";
            Assert.Equal(ProcessRunOutcome.Completed, result.Outcome);
            return new(result.ExitCode == 0, result.ExitCode, diagnostic);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed record CoreVerdict(bool Accepted, int? ExitCode, string Diagnostic);
}
