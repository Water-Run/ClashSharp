using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Creates refreshable, actionable feedback without retaining exception messages or subscription addresses.</summary>
internal static class SubscriptionFailureText
{
    internal static Func<string> Create(Exception exception, Func<string, string> getString, string fallbackKey)
    {
        if (RuntimeFailureDiagnostics.TryExtractCode(exception, out string? code))
        {
            return () => RuntimeFailureDiagnostics.Format(code, getString, getString(fallbackKey));
        }

        if (exception is HttpRequestException { StatusCode: { } status })
        {
            string? key = status switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Subscription.Error.AccessDenied",
                HttpStatusCode.NotFound or HttpStatusCode.Gone => "Subscription.Error.LinkExpired",
                HttpStatusCode.TooManyRequests => "Subscription.Error.RateLimited",
                HttpStatusCode.ProxyAuthenticationRequired => "Subscription.Error.ProxyAuthentication",
                _ => null,
            };
            return key is not null ? () => getString(key)
                : () => string.Format(CultureInfo.CurrentCulture, getString("Profiles.Import.HttpFailed.Format"), (int)status);
        }
        if (MihomoConfigurationFailure.TryGetKind(exception, out MihomoConfigurationFailureKind configurationFailure))
        {
            string configurationKey = configurationFailure == MihomoConfigurationFailureKind.ProfileShape
                ? "Subscription.Error.InvalidProfile"
                : "Subscription.Error.UnsupportedYaml";
            return () => getString(configurationKey);
        }

        string messageKey = exception switch
        {
            SubscriptionRouteLossException => "Subscription.Error.RouteLoss",
            ProfileDependencyException => "Profiles.Dependency.Required",
            ProfileValidationException => "Subscription.Error.InvalidProfile",
            InvalidDataException { InnerException: DecoderFallbackException } => "Subscription.Error.Encoding",
            SubscriptionProxyUnavailableException => "Subscription.Error.LocalProxy",
            OperationCanceledException => "Profiles.Import.TimedOut",
            HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } => "Subscription.Error.SecureConnection",
            HttpRequestException => "Subscription.Error.Network",
            _ => fallbackKey,
        };
        return () => getString(messageKey);
    }
}
