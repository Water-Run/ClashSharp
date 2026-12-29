namespace ClashSharp.Model;

/// <summary>Reports the outcome of activating a profile along with an optional stable diagnostic code.</summary>
/// <param name="Succeeded">Whether the profile became the verified active runtime configuration.</param>
/// <param name="DiagnosticCode">Optional bounded nonlocalized support code explaining why activation failed.</param>
public readonly record struct ProfileActivationResult(
    bool Succeeded,
    string? DiagnosticCode = null);
