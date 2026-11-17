extern alias Product;

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    /// <summary>Optionally validates an explicitly selected saved subscription without retaining private content.</summary>
    private async Task CheckLiveSubscriptionAsync()
    {
        string? catalogPath = Environment.GetEnvironmentVariable("CLASHSHARP_VALIDATION_CATALOG_PATH");
        if (catalogPath is null) { return; }
        string binary = Environment.GetEnvironmentVariable("CLASHSHARP_VALIDATION_CORE_PATH")
            ?? throw new InvalidOperationException("live-validation-core-not-specified");
        string assets = Environment.GetEnvironmentVariable("CLASHSHARP_VALIDATION_ASSETS_PATH")
            ?? throw new InvalidOperationException("live-validation-assets-not-specified");
        string scratch = Directory.CreateTempSubdirectory("clashsharp-live-import-").FullName;
        try
        {
            byte[] original = await File.ReadAllBytesAsync(catalogPath);
            using JsonDocument catalog = JsonDocument.Parse(original);
            Uri uri = new(catalog.RootElement.GetProperty("Links")[0].GetProperty("Uri").GetString()!);
            using TcpListener closed = new(IPAddress.Loopback, 0);
            closed.Start();
            int port = ((IPEndPoint)closed.LocalEndpoint).Port;
            closed.Stop();
            WebProxy proxy = new($"http://127.0.0.1:{port}", false);
            using Product::ClashSharp.Service.SubscriptionHttpTransport transport = new(
                new HttpClientHandler { Proxy = proxy }, new HttpClientHandler { UseProxy = false }, proxy);
            using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(30));
            using HttpResponseMessage response = await transport.SendAsync(HttpMethod.Get, uri, deadline.Token);
            response.EnsureSuccessStatusCode();
            await using Stream input = await response.Content.ReadAsStreamAsync(deadline.Token);
            using MemoryStream bytes = new();
            byte[] buffer = new byte[8192];
            int read;
            while ((read = await input.ReadAsync(buffer, deadline.Token)) > 0)
            {
                Require(bytes.Length + read <= 4 * 1024 * 1024, "live-validation-size-limit");
                bytes.Write(buffer, 0, read);
            }
            string source = new UTF8Encoding(false, true).GetString(bytes.ToArray());
            Product::ClashSharp.Service.MihomoProfileShapeValidator.Validate(source);
            int nodes = Product::ClashSharp.Service.MihomoProfilePreviewParser.ParseNodes(source, static _ => new("ZZ", "Unknown", "zz")).Count;
            int rules = Product::ClashSharp.Service.MihomoProfilePreviewParser.ParseRules(source, static key => key).Count;
            string candidate = Product::ClashSharp.Service.MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                source, 17890, ClashSharp.Model.ClashSharpMode.RuleTakeover, false, new string('1', 64));
            string path = Path.Combine(scratch, "candidate.yaml");
            await File.WriteAllTextAsync(path, candidate, new UTF8Encoding(false), deadline.Token);
            await new Product::ClashSharp.Service.CoreConfigurationValidator(binary, assets).ValidateAsync(scratch, path, deadline.Token);
            byte[] current = await File.ReadAllBytesAsync(catalogPath, deadline.Token);
            Require(original.SequenceEqual(current), "live-validation-catalog-changed");
            _results.Add(new
            {
                name = "explicit-live-subscription",
                passed = true,
                bytes = bytes.Length,
                nodes,
                rules,
                refusedLocalProxy = true,
                productionRuntimeOverlay = true,
                nativeValidation = true,
                catalogUnchanged = true,
                privateContentRetained = false,
                productionAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(typeof(Product::ClashSharp.ViewModel.ProfilesViewModel).Assembly.Location, deadline.Token)))
            });
        }
        catch (Exception exception)
        {
            // Reports may leave the private desktop: never serialize an exception containing a live URL or YAML.
            throw new InvalidOperationException("live-subscription-validation-failed:" + exception.GetType().Name);
        }
        finally { Directory.Delete(scratch, recursive: true); }
    }
}
