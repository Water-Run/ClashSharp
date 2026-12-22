using System;
using System.Net;

namespace ClashSharp.Model;

/// <summary>Recognizes the short-lived LAN portal download route without resolving untrusted host names.</summary>
internal static class LanSubscription
{
    internal const int PortalPort = 26952;

    internal static bool IsTemporary(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && IsTemporary(uri);

    internal static bool IsTemporary(Uri uri) =>
        uri.Scheme is "http" or "https" && uri.Port == PortalPort && uri.UserInfo.Length == 0
        && uri.AbsolutePath.StartsWith("/sub/", StringComparison.Ordinal)
        && uri.AbsolutePath.Length > 5 && !uri.AbsolutePath.AsSpan(5).Contains('/')
        && IPAddress.TryParse(uri.Host, out IPAddress? host) && IsPrivateAddress(host);

    internal static bool IsPrivateAddress(IPAddress host) =>
        host.GetAddressBytes() is [10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _];
}
