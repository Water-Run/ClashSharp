using System;
using System.Net.Http;

namespace ClashSharp.Model;

/// <summary>Identifies a refused local proxy followed by an unsuccessful direct subscription request.</summary>
internal sealed class SubscriptionProxyUnavailableException(Exception proxyFailure, Exception directFailure)
    : HttpRequestException("The local subscription proxy and the direct recovery request were unavailable.",
        new AggregateException(proxyFailure, directFailure));
