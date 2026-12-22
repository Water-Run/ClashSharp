using System;

namespace ClashSharp.Model;

/// <summary>Applying a downloaded replacement would remove the last usable route.</summary>
internal sealed class SubscriptionRouteLossException()
    : InvalidOperationException("The subscription no longer supplies the required proxy routes.");
