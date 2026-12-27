using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Decodes an explicitly pasted install link into an editable draft. It never fetches or saves the target.</summary>
internal sealed class SubscriptionInstallLink
{
    private SubscriptionInstallLink(string address, string? name, Uri target)
    {
        Address = address;
        SuggestedName = name;
        Origin = target.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
    }

    internal string Address { get; }
    internal string? SuggestedName { get; }
    private string Origin { get; }

    // Only the origin may be captured by a live localization callback.
    internal Func<string> CreateReviewText(Func<string, string> getString)
    {
        string origin = Origin;
        return () => string.Format(CultureInfo.CurrentCulture, getString("Subscription.InstallLink.Review.Format"), origin);
    }

    internal static bool TryDecode(string input, [NotNullWhen(true)] out SubscriptionInstallLink? link)
    {
        link = null;
        if (input.Length > 32768) { return false; }
        string text = input.Trim();
        int colon = text.IndexOf(':');
        int question = text.IndexOf('?');
        if (colon <= 0 || question <= colon || text.Contains('#')
            || text[..colon].ToLowerInvariant() is not ("clash" or "clash-verge" or "clash-nyanpasu")
            || text[(colon + 1)..question].ToLowerInvariant() is not ("/install-config" or "//install-config" or "//install-config/"))
        {
            return false;
        }

        string query = text[(question + 1)..];
        string? rawName = null;
        if (query.StartsWith("name=", StringComparison.Ordinal))
        {
            int separator = query.IndexOf('&');
            if (separator < 0) { return false; }
            rawName = query[5..separator];
            query = query[(separator + 1)..];
        }
        if (!query.StartsWith("url=", StringComparison.Ordinal)) { return false; }
        string address = query[4..];
        // Raw HTTP URLs own their whole query, including literal '+', '&name=' and escaped
        // separators. Only a fully wrapped address admits a trailing outer name.
        int ampersand = address.IndexOf('&');
        if (ampersand >= 0 && address.AsSpan(ampersand).StartsWith("&url=", StringComparison.Ordinal)
            && !address.AsSpan(0, ampersand).Contains('?')) { return false; }
        if (ampersand >= 0 && !address.AsSpan(0, ampersand).ContainsAny('/', '?'))
        {
            if (rawName is not null || !address.AsSpan(ampersand).StartsWith("&name=", StringComparison.Ordinal)) { return false; }
            rawName = address[(ampersand + 6)..];
            if (rawName.Contains('&')) { return false; }
            address = address[..ampersand];
        }
        for (int layer = 0; layer < 2 && !HasHttpPrefix(address); layer++)
        {
            string decoded = Uri.UnescapeDataString(address);
            if (decoded == address) { return false; }
            address = decoded;
        }
        if (!HasHttpPrefix(address) || address.Contains('\\') || address.Any(char.IsWhiteSpace)
            || ProfileSubscriptionLink.ContainsDisplayControls(address) || !Uri.TryCreate(address, UriKind.Absolute, out Uri? target)
            || string.IsNullOrEmpty(target.Host) || target.UserInfo.Length != 0)
        {
            return false;
        }

        string? name = rawName is null ? null : Uri.UnescapeDataString(rawName.Replace('+', ' '));
        if (name is not null && (name.Length > 128 || ProfileSubscriptionLink.ContainsDisplayControls(name) || name.Contains("://", StringComparison.Ordinal)))
        {
            return false;
        }
        link = new(address, string.IsNullOrWhiteSpace(name) ? null : name.Trim(), target);
        return true;
    }

    private static bool HasHttpPrefix(string value) =>
        value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
}
