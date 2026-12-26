using System;

namespace ClashSharp.Model;

/// <summary>Local resources must be selected with their profile, never fetched by following an untrusted path.</summary>
internal sealed class ProfileDependencyException(bool canAddFiles = false)
    : InvalidOperationException("Select one profile and its referenced YAML provider files together.")
{
    /// <summary>Only a missing relative dependency can be completed by choosing additional files.</summary>
    internal bool CanAddFiles { get; } = canAddFiles;
}
