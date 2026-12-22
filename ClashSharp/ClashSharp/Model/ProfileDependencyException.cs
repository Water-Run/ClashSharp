using System;

namespace ClashSharp.Model;

/// <summary>Local resources must be selected with their profile, never fetched by following an untrusted path.</summary>
internal sealed class ProfileDependencyException()
    : InvalidOperationException("Select one profile and its referenced YAML provider files together.");
