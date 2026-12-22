using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Checks known LAN portal addresses without sending subscription paths, cookies or credentials.</summary>
internal static class LanPortalDiscovery
{
    internal static IEnumerable<Uri> KnownPortals(IEnumerable<ProfileSubscriptionLink> links, string? configuredAddress)
    {
        if (IPAddress.TryParse(configuredAddress, out IPAddress? configured) && LanSubscription.IsPrivateAddress(configured))
        {
            yield return new UriBuilder("http", configured.ToString(), LanSubscription.PortalPort).Uri;
        }
        foreach (ProfileSubscriptionLink link in links)
        {
            if (Uri.TryCreate(link.Uri, UriKind.Absolute, out Uri? uri) && LanSubscription.IsTemporary(uri))
            {
                yield return new Uri(uri, "/");
            }
        }
    }

    internal static async Task<bool> CheckAsync(HttpClient client, Uri portal, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            using HttpResponseMessage response = await client.GetAsync(new Uri(portal, "/healthz"), timeout.Token)
                .ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK
                || !response.Headers.Server.Any(item => item.Product?.Name == "yy-lan-vpn-web")
                || response.Content.Headers.ContentType?.MediaType != "application/json")
            {
                return false;
            }
            using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false));
            return body.RootElement.ValueKind == JsonValueKind.Object
                && body.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.ValueKind == JsonValueKind.True
                && body.RootElement.TryGetProperty("uptime", out JsonElement uptime) && uptime.ValueKind == JsonValueKind.Number;
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException or IOException
            || failure is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static async Task<Uri?> FindAsync(HttpClient client, IProfileCatalog profiles, CancellationToken cancellationToken)
    {
        string? configured = Environment.GetEnvironmentVariable("CLASHSHARP_LAN_PORTAL");
        foreach (Uri portal in KnownPortals(profiles.GetSubscriptionLinks(), configured).Distinct().Take(4))
        {
            if (await CheckAsync(client, portal, cancellationToken).ConfigureAwait(false)) { return portal; }
        }

        // Only resolve the well-known name, never enumerate subnet hosts.
        IPAddress[] addresses = await Dns.GetHostAddressesAsync("yy-lan-vpn.local", AddressFamily.InterNetwork, cancellationToken)
            .ConfigureAwait(false);
        foreach (IPAddress address in addresses.Where(LanSubscription.IsPrivateAddress).Take(2))
        {
            Uri portal = new UriBuilder("http", address.ToString(), LanSubscription.PortalPort).Uri;
            if (await CheckAsync(client, portal, cancellationToken).ConfigureAwait(false)) { return portal; }
        }
        return null;
    }

    /// <summary>One shell-owned loop coalesces network changes and releases its event on shutdown.</summary>
    internal static async Task MonitorAsync(IProfileCatalog profiles, Action<Uri?> publish, CancellationToken cancellationToken)
    {
        Channel<bool> changes = Channel.CreateBounded<bool>(1);
        void Changed(object? sender, EventArgs args) => changes.Writer.TryWrite(true);
        using HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false })
        {
            MaxResponseContentBufferSize = 4096,
        };
        NetworkChange.NetworkAddressChanged += Changed;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                Uri? portal = null;
                using (CancellationTokenSource scan = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    scan.CancelAfter(TimeSpan.FromSeconds(6));
                    try { portal = await FindAsync(client, profiles, scan.Token).ConfigureAwait(false); }
                    catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure)
                        && failure is OperationCanceledException or SocketException or IOException
                            or InvalidOperationException or UnauthorizedAccessException or JsonException)
                    {
                        // Offline, unknown networks and retired catalogs cannot block startup.
                    }
                }
                cancellationToken.ThrowIfCancellationRequested();
                publish(portal);
                using CancellationTokenSource wake = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                wake.CancelAfter(TimeSpan.FromMinutes(3));
                try
                {
                    await changes.Reader.ReadAsync(wake.Token).ConfigureAwait(false);
                    await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
                    _ = changes.Reader.TryRead(out _);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
            }
        }
        finally { NetworkChange.NetworkAddressChanged -= Changed; }
    }
}
